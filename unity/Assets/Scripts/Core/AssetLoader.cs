using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using PetTower.Data;
using UnityEngine;
using UnityEngine.Networking;

namespace PetTower.Core
{
    /// <summary>
    /// 统一资源加载器（首包 Resources/Art -> 编辑器 ArtCdn / ../minigame 零拷贝直读 -> 线上 CloudBase CDN 异步拉取）。
    /// 对齐 src/config/Assets.ts 的全部路径映射、雪碧图切片、皮肤立绘与技能图标解析。
    /// </summary>
    public static class AssetLoader
    {
        private static readonly Dictionary<string, Sprite> SpriteCache = new Dictionary<string, Sprite>();
        private static readonly Dictionary<string, Sprite> SliceCache = new Dictionary<string, Sprite>();
        private static readonly Dictionary<string, Texture2D> DynamicTextures = new Dictionary<string, Texture2D>();
        private static readonly LinkedList<string> DynamicLru = new LinkedList<string>();
        private static readonly Dictionary<string, LinkedListNode<string>> DynamicLruNodes = new Dictionary<string, LinkedListNode<string>>();
        private static readonly HashSet<string> BattleScopedKeys = new HashSet<string>();
        private static readonly Dictionary<string, List<Action<Sprite>>> InflightSprites = new Dictionary<string, List<Action<Sprite>>>();
        private static readonly HashSet<string> KnownNotInResources = new HashSet<string>(StringComparer.Ordinal);
        private static readonly LinkedList<DownloadRequest> SpriteDownloadQueue = new LinkedList<DownloadRequest>();
        private static int _activeSpriteDownloads;
        private static int _lastDecodeFrame = -1;
        private static int _decodesInCurrentFrame;
        private const int MaxConcurrentSpriteDownloads = 6;
        private const int MaxTextureDecodesPerFrame = 2;

        private struct DownloadRequest
        {
            public string NormPath;
            public bool BattleScoped;
        }

        private static readonly Queue<PrewarmItem> PrewarmQueue = new Queue<PrewarmItem>();
        private static readonly HashSet<string> PrewarmQueuedKeys = new HashSet<string>();
        private static int _activePrewarmDownloads;
        private static bool _prewarmResPumpRunning;
        private const int MaxConcurrentPrewarms = 2;

        private struct PrewarmItem
        {
            public string NormPath;
            public bool BattleScoped;
        }
        private static readonly Dictionary<string, AudioClip> AudioCache = new Dictionary<string, AudioClip>();
        private static readonly Dictionary<string, List<Action<AudioClip>>> InflightAudio = new Dictionary<string, List<Action<AudioClip>>>();
        private static readonly Dictionary<string, Sprite> RemoteAvatarCache = new Dictionary<string, Sprite>();
        private static readonly Dictionary<string, Texture2D> RemoteAvatarTextures = new Dictionary<string, Texture2D>();
        private static readonly LinkedList<string> RemoteAvatarLru = new LinkedList<string>();
        private static readonly Dictionary<string, List<Action<Sprite>>> InflightRemoteAvatars = new Dictionary<string, List<Action<Sprite>>>();
        private static HashSet<string> _awakenedPetSet;
        private static Font _wxFallbackFont;

        // 单屏图鉴最多同时展示 ~100 只灵宠卡，须高于单页峰值防止同屏自淘汰变白块；切页仍由 TrimSceneDynamicTextures(36) 回收
        private const int MaxNonBattleDynamicTextures = 160;
        private const int MaxRemoteAvatars = 24;

        private static string _cdnBaseUrl = "https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la";
        private static string _cdnPrefix = "petTower/assets_cdn";
        // 全量修复灵宠立绘与头像零裁切零白边（v2.9.0）：附轻量缓存穿透参数确保线上老客户端立刻拉取新图
        private const string PetArtCdnRev = "290";

        public static Font WxFallbackFont => _wxFallbackFont;

        public static void SetWxFallbackFont(Font f)
        {
            if (f != null) _wxFallbackFont = f;
        }

        public static string GetCdnUrl(string logicalPath)
        {
            if (string.IsNullOrEmpty(logicalPath)) return "";
            if (logicalPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || logicalPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return logicalPath;
            }
            string norm = NormalizePath(logicalPath);
            string url = $"{_cdnBaseUrl}/{_cdnPrefix}/{norm}";
            if (norm.StartsWith("subpackages/pkg-enemy", StringComparison.Ordinal)
                || norm.StartsWith("subpackages/pkg-pet/", StringComparison.Ordinal))
            {
                url += $"?v={PetArtCdnRev}";
            }
            return url;
        }

        public static string ResolveShareImageUrl(string imagePath)
        {
            string target = string.IsNullOrEmpty(imagePath) ? "images/share/share_default.jpg" : imagePath;
            return GetCdnUrl(target);
        }

        public static void ConfigureCdn(string baseUrl, string prefix)
        {
            if (!string.IsNullOrEmpty(baseUrl)) _cdnBaseUrl = baseUrl.TrimEnd('/');
            if (!string.IsNullOrEmpty(prefix)) _cdnPrefix = prefix.Trim('/');
        }

        private static bool IsCdnOnlyLogicalPath(string norm) =>
            norm.StartsWith("subpackages/pkg-enemy", StringComparison.Ordinal)
            || norm.StartsWith("subpackages/pkg-pet/", StringComparison.Ordinal);

        public static Sprite LoadSpriteSync(string logicalPath, bool battleScoped = false)
        {
            if (string.IsNullOrEmpty(logicalPath)) return null;
            string norm = NormalizePath(logicalPath);
            if (SpriteCache.TryGetValue(norm, out var cached) && cached != null)
            {
                TouchDynamicLru(norm);
                return cached;
            }

            // 1. 首包 Resources/Art/<path without ext>（对 100% 位于 CDN 的灵宠/敌人路径与已知未命中键直接短路，省去数百次无效 C++ 哈希查找！）
            if (!IsCdnOnlyLogicalPath(norm) && !KnownNotInResources.Contains(norm))
            {
                string resKey = "Art/" + StripExtension(norm);
                var sp = Resources.Load<Sprite>(resKey);
                if (sp != null)
                {
                    SpriteCache[norm] = sp;
                    return sp;
                }
                var tex = Resources.Load<Texture2D>(resKey);
                if (tex != null)
                {
                    sp = CreateSprite(tex);
                    SpriteCache[norm] = sp;
                    return sp;
                }
                KnownNotInResources.Add(norm);
            }

#if UNITY_EDITOR
            // 2. Unity Editor: Assets/ArtCdn/<logicalPath>
            string cdnAssetPath = "Assets/ArtCdn/" + norm;
            var edSp = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(cdnAssetPath);
            if (edSp != null)
            {
                SpriteCache[norm] = edSp;
                if (battleScoped) BattleScopedKeys.Add(norm);
                return edSp;
            }
            var edTex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(cdnAssetPath);
            if (edTex != null)
            {
                edSp = CreateSprite(edTex);
                SpriteCache[norm] = edSp;
                if (battleScoped) BattleScopedKeys.Add(norm);
                return edSp;
            }

            // 3. Unity Editor / 本地开发：直接读取同仓 ../minigame/<logicalPath> 底稿
            string diskPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "minigame", norm));
            if (File.Exists(diskPath))
            {
                var raw = File.ReadAllBytes(diskPath);
                var loadedTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (loadedTex.LoadImage(raw, false))
                {
                    loadedTex.wrapMode = TextureWrapMode.Clamp;
                    loadedTex.filterMode = FilterMode.Bilinear;
                    edSp = CreateSprite(loadedTex);
                    SpriteCache[norm] = edSp;
                    DynamicTextures[norm] = loadedTex;
                    if (battleScoped) BattleScopedKeys.Add(norm);
                    return edSp;
                }
                UnityEngine.Object.DestroyImmediate(loadedTex);
            }
#endif
            return null;
        }

        /// <summary>横向均分雪碧图切片（如 nodes_sheet 3 列、elite_nodes_sheet 4 列）。</summary>
        public static Sprite LoadHorizontalSliceSync(string logicalPath, int cols, int colIndex)
        {
            if (string.IsNullOrEmpty(logicalPath) || cols <= 0) return null;
            int idx = Mathf.Clamp(colIndex, 0, cols - 1);
            string cacheKey = $"{NormalizePath(logicalPath)}#{cols}:{idx}";
            if (SliceCache.TryGetValue(cacheKey, out var cached) && cached != null)
                return cached;

            var baseSp = LoadSpriteSync(logicalPath);
            if (baseSp == null || baseSp.texture == null) return null;

            Rect full = baseSp.textureRect;
            float fw = Mathf.Floor(full.width / cols);
            var subRect = new Rect(full.x + idx * fw, full.y, fw, full.height);
            var sliced = Sprite.Create(baseSp.texture, subRect, new Vector2(0.5f, 0.5f), baseSp.pixelsPerUnit);
            sliced.hideFlags = HideFlags.HideAndDontSave;
            SliceCache[cacheKey] = sliced;
            return sliced;
        }

        public static void LoadSpriteAsync(string logicalPath, Action<Sprite> onLoaded, bool battleScoped = false, bool highPriority = true)
        {
            if (string.IsNullOrEmpty(logicalPath))
            {
                onLoaded?.Invoke(null);
                return;
            }
            var sync = LoadSpriteSync(logicalPath, battleScoped);
            if (sync != null)
            {
                onLoaded?.Invoke(sync);
                return;
            }

            string norm = NormalizePath(logicalPath);
            if (InflightSprites.TryGetValue(norm, out var waiters))
            {
                if (onLoaded != null) waiters.Add(onLoaded);
                return;
            }

            var list = new List<Action<Sprite>>();
            if (onLoaded != null) list.Add(onLoaded);
            InflightSprites[norm] = list;

            var req = new DownloadRequest { NormPath = norm, BattleScoped = battleScoped };
            if (highPriority) SpriteDownloadQueue.AddFirst(req);
            else SpriteDownloadQueue.AddLast(req);
            PumpSpriteDownloadQueue();
        }

        private static void PumpSpriteDownloadQueue()
        {
            while (_activeSpriteDownloads < MaxConcurrentSpriteDownloads && SpriteDownloadQueue.Count > 0)
            {
                var item = SpriteDownloadQueue.First.Value;
                SpriteDownloadQueue.RemoveFirst();
                _activeSpriteDownloads++;
                GameCoroutineRunner.Run(DownloadSpriteRoutine(item.NormPath, item.BattleScoped));
            }
        }

        private static IEnumerator DownloadSpriteRoutine(string norm, bool battleScoped)
        {
            string ver = string.IsNullOrEmpty(Application.version) ? "0" : UnityWebRequest.EscapeURL(Application.version);
            string url = $"{_cdnBaseUrl}/{_cdnPrefix}/{norm}?v={ver}";
            Sprite result = null;
            using (var req = UnityWebRequestTexture.GetTexture(url))
            {
                req.timeout = 20;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    // 单线程 WebGL WASM 纹理上传/解码分帧预算：每帧最多解 2 张，杜绝多图同帧回包冻屏！
                    while (Time.frameCount == _lastDecodeFrame && _decodesInCurrentFrame >= MaxTextureDecodesPerFrame)
                    {
                        yield return null;
                    }
                    if (Time.frameCount != _lastDecodeFrame)
                    {
                        _lastDecodeFrame = Time.frameCount;
                        _decodesInCurrentFrame = 0;
                    }
                    _decodesInCurrentFrame++;

                    var tex = DownloadHandlerTexture.GetContent(req);
                    if (tex != null)
                    {
                        tex.wrapMode = TextureWrapMode.Clamp;
                        result = CreateSprite(tex);
                        SpriteCache[norm] = result;
                        DynamicTextures[norm] = tex;
                        if (battleScoped) BattleScopedKeys.Add(norm);
                        else
                        {
                            TouchDynamicLru(norm);
                            EvictDynamicLruIfNeeded(MaxNonBattleDynamicTextures);
                        }
                    }
                }
                else
                {
                    Debug.LogWarning($"[AssetLoader] CDN image failed: {url} err={req.error}");
                }
            }

            _activeSpriteDownloads = Mathf.Max(0, _activeSpriteDownloads - 1);
            if (InflightSprites.TryGetValue(norm, out var callbacks))
            {
                InflightSprites.Remove(norm);
                for (int i = 0; i < callbacks.Count; i++)
                {
                    callbacks[i]?.Invoke(result);
                }
            }
            PumpSpriteDownloadQueue();
        }

        public static AudioClip LoadAudioSync(string logicalPath)
        {
            if (string.IsNullOrEmpty(logicalPath)) return null;
            string norm = NormalizePath(logicalPath);
            if (AudioCache.TryGetValue(norm, out var cached) && cached != null) return cached;

            string resKey = "Art/" + StripExtension(norm);
            var clip = Resources.Load<AudioClip>(resKey);
            if (clip != null)
            {
                AudioCache[norm] = clip;
                return clip;
            }
#if UNITY_EDITOR
            clip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/ArtCdn/" + norm);
            if (clip != null)
            {
                AudioCache[norm] = clip;
                return clip;
            }
#endif
            return null;
        }

        /// <summary>异步加载音频（优先本地 Resources/Editor，WebGL/小游戏自动走 CDN MP3 下载并缓存）。</summary>
        public static void LoadAudioAsync(string logicalPath, Action<AudioClip> onLoaded)
        {
            if (string.IsNullOrEmpty(logicalPath))
            {
                onLoaded?.Invoke(null);
                return;
            }
            var sync = LoadAudioSync(logicalPath);
            if (sync != null)
            {
                onLoaded?.Invoke(sync);
                return;
            }

            string norm = NormalizePath(logicalPath);
            if (InflightAudio.TryGetValue(norm, out var waiters))
            {
                if (onLoaded != null) waiters.Add(onLoaded);
                return;
            }
            var list = new List<Action<AudioClip>>();
            if (onLoaded != null) list.Add(onLoaded);
            InflightAudio[norm] = list;
            GameCoroutineRunner.Run(DownloadAudioRoutine(norm));
        }

        private static IEnumerator DownloadAudioRoutine(string norm)
        {
            string url = GetCdnUrl(norm);
            AudioClip result = null;
            using (var req = UnityWebRequestMultimedia.GetAudioClip(url, AudioType.MPEG))
            {
                req.timeout = 25;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    result = DownloadHandlerAudioClip.GetContent(req);
                    if (result != null) AudioCache[norm] = result;
                }
                else
                {
                    Debug.LogWarning($"[AssetLoader] CDN audio failed: {url} err={req.error}");
                }
            }

            if (InflightAudio.TryGetValue(norm, out var callbacks))
            {
                InflightAudio.Remove(norm);
                for (int i = 0; i < callbacks.Count; i++)
                {
                    callbacks[i]?.Invoke(result);
                }
            }
        }

        /// <summary>异步加载远程玩家头像（微信/抖音头像 HTTPS URL），带 LRU 上限缓存。</summary>
        public static void LoadRemoteAvatarAsync(string url, Action<Sprite> onLoaded)
        {
            if (string.IsNullOrEmpty(url) || (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
            {
                onLoaded?.Invoke(null);
                return;
            }
            if (RemoteAvatarCache.TryGetValue(url, out var cached) && cached != null)
            {
                onLoaded?.Invoke(cached);
                return;
            }
            if (InflightRemoteAvatars.TryGetValue(url, out var waiters))
            {
                if (onLoaded != null) waiters.Add(onLoaded);
                return;
            }
            var list = new List<Action<Sprite>>();
            if (onLoaded != null) list.Add(onLoaded);
            InflightRemoteAvatars[url] = list;
            GameCoroutineRunner.Run(DownloadRemoteAvatarRoutine(url));
        }

        private static IEnumerator DownloadRemoteAvatarRoutine(string url)
        {
            Sprite result = null;
            using (var req = UnityWebRequestTexture.GetTexture(url))
            {
                req.timeout = 12;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    var tex = DownloadHandlerTexture.GetContent(req);
                    if (tex != null)
                    {
                        tex.wrapMode = TextureWrapMode.Clamp;
                        result = CreateSprite(tex);
                        RemoteAvatarCache[url] = result;
                        RemoteAvatarTextures[url] = tex;
                        RemoteAvatarLru.AddLast(url);
                        while (RemoteAvatarLru.Count > MaxRemoteAvatars)
                        {
                            string oldUrl = RemoteAvatarLru.First.Value;
                            RemoteAvatarLru.RemoveFirst();
                            if (RemoteAvatarCache.TryGetValue(oldUrl, out var oldSp) && oldSp != null)
                                UnityEngine.Object.Destroy(oldSp);
                            RemoteAvatarCache.Remove(oldUrl);
                            if (RemoteAvatarTextures.TryGetValue(oldUrl, out var oldTex) && oldTex != null)
                                UnityEngine.Object.Destroy(oldTex);
                            RemoteAvatarTextures.Remove(oldUrl);
                        }
                    }
                }
            }

            if (InflightRemoteAvatars.TryGetValue(url, out var callbacks))
            {
                InflightRemoteAvatars.Remove(url);
                for (int i = 0; i < callbacks.Count; i++)
                {
                    callbacks[i]?.Invoke(result);
                }
            }
        }

        private static void TouchDynamicLru(string key)
        {
            if (BattleScopedKeys.Contains(key) || !DynamicTextures.ContainsKey(key)) return;
            if (DynamicLruNodes.TryGetValue(key, out var existing))
            {
                DynamicLru.Remove(existing);
                DynamicLru.AddLast(existing);
            }
            else
            {
                var node = DynamicLru.AddLast(key);
                DynamicLruNodes[key] = node;
            }
        }

        private static void EvictDynamicLruIfNeeded(int maxCount)
        {
            while (DynamicLru.Count > maxCount)
            {
                string oldest = DynamicLru.First.Value;
                DynamicLru.RemoveFirst();
                DynamicLruNodes.Remove(oldest);
                if (BattleScopedKeys.Contains(oldest)) continue;
                if (SpriteCache.TryGetValue(oldest, out var sp) && sp != null && DynamicTextures.ContainsKey(oldest))
                    UnityEngine.Object.Destroy(sp);
                SpriteCache.Remove(oldest);
                if (DynamicTextures.TryGetValue(oldest, out var tex))
                {
                    if (tex != null) UnityEngine.Object.Destroy(tex);
                    DynamicTextures.Remove(oldest);
                }
            }
        }

        /// <summary>切页时按 LRU 裁剪非战斗 CDN 动态贴图，避免 iOS 微信小游戏 RGBA32 显存暴涨 OOM。</summary>
        public static void TrimSceneDynamicTextures(int keepMax = 64)
        {
            EvictDynamicLruIfNeeded(Mathf.Max(16, keepMax));
        }

        /// <summary>
        /// 业界顶级无感前瞻预热（Lookahead Prefetch）：
        /// - 严禁同步循环调用 Resources.Load 阻塞主线程（旧版在首页首帧同步上传 9 张 1080×1920 巨型底图导致点击卡顿 1~2s！）
        /// - 对 Resources/Art 资产统一走 Resources.LoadAsync 每帧 1 张异步渐进上传，对 CDN 资产限 2 并发低优预拉，
        ///   让玩家停留首页期间丝滑预热全场景底图与编队立绘，实现 0ms 瞬开零卡顿零闪白。
        /// </summary>
        public static void PrewarmSprites(IEnumerable<string> logicalPaths, bool battleScoped = false, bool highPriority = false)
        {
            if (logicalPaths == null) return;
            var toEnqueue = new List<PrewarmItem>();
            foreach (var raw in logicalPaths)
            {
                if (string.IsNullOrEmpty(raw)) continue;
                string norm = NormalizePath(raw);
                if (SpriteCache.TryGetValue(norm, out var cached) && cached != null)
                {
                    TouchDynamicLru(norm);
                    continue;
                }
                if (InflightSprites.ContainsKey(norm)) continue;
                if (PrewarmQueuedKeys.Contains(norm)) continue;

                PrewarmQueuedKeys.Add(norm);
                toEnqueue.Add(new PrewarmItem { NormPath = norm, BattleScoped = battleScoped });
            }

            if (toEnqueue.Count == 0) return;
            if (highPriority && PrewarmQueue.Count > 0)
            {
                var existing = PrewarmQueue.ToArray();
                PrewarmQueue.Clear();
                for (int i = 0; i < toEnqueue.Count; i++) PrewarmQueue.Enqueue(toEnqueue[i]);
                for (int i = 0; i < existing.Length; i++) PrewarmQueue.Enqueue(existing[i]);
            }
            else
            {
                for (int i = 0; i < toEnqueue.Count; i++) PrewarmQueue.Enqueue(toEnqueue[i]);
            }
            PumpPrewarmQueue();
        }

        private static void PumpPrewarmQueue()
        {
            if (!Application.isPlaying) return;
            if (!_prewarmResPumpRunning && PrewarmQueue.Count > 0)
            {
                _prewarmResPumpRunning = true;
                GameCoroutineRunner.Run(PrewarmPumpRoutine());
            }
        }

        private static IEnumerator PrewarmPumpRoutine()
        {
            while (PrewarmQueue.Count > 0)
            {
                // 若并发 CDN 预热已满，等待一帧再派发，防止堵塞玩家当前页高优加载
                if (_activePrewarmDownloads >= MaxConcurrentPrewarms)
                {
                    yield return null;
                    continue;
                }

                var item = PrewarmQueue.Dequeue();
                PrewarmQueuedKeys.Remove(item.NormPath);
                if (SpriteCache.TryGetValue(item.NormPath, out var cached) && cached != null) continue;
                if (InflightSprites.ContainsKey(item.NormPath)) continue;

                // Resources/Art 本地大底图：严格走 Resources.LoadAsync 每帧最多 1 张，彻底杜绝单帧同步上传多张巨图卡死主线程
                if (!IsCdnOnlyLogicalPath(item.NormPath) && !KnownNotInResources.Contains(item.NormPath))
                {
                    string resKey = "Art/" + StripExtension(item.NormPath);
                    var spReq = Resources.LoadAsync<Sprite>(resKey);
                    while (!spReq.isDone) yield return null;
                    if (spReq.asset is Sprite sp && sp != null)
                    {
                        SpriteCache[item.NormPath] = sp;
                        yield return null; // 每张大图间隔 1 帧喘息，让主线程始终保持 60fps 响应点击
                        continue;
                    }
                    var texReq = Resources.LoadAsync<Texture2D>(resKey);
                    while (!texReq.isDone) yield return null;
                    if (texReq.asset is Texture2D tex && tex != null)
                    {
                        SpriteCache[item.NormPath] = CreateSprite(tex);
                        yield return null;
                        continue;
                    }
                    KnownNotInResources.Add(item.NormPath);
                }

                // CDN / Editor 资产：限并发异步预拉
                _activePrewarmDownloads++;
                LoadSpriteAsync(item.NormPath, _ =>
                {
                    _activePrewarmDownloads = Mathf.Max(0, _activePrewarmDownloads - 1);
                }, battleScoped: item.BattleScoped, highPriority: false);
                yield return null;
            }
            _prewarmResPumpRunning = false;
        }

        /// <summary>预热五行秘境全套核心 CDN 资产（在「五行秘境已解锁」小灵剧情弹框出现瞬间即触发）。</summary>
        public static void PrewarmSecretRealmAssets(string priorityElement = null)
        {
            var list = new List<string>
            {
                "subpackages/pkg-scene/images/bg/scene_realm.jpg",
                "subpackages/pkg-scene/images/ui/plaque/scene_title.png",
                "subpackages/pkg-scene/images/ui/tower/tower_btn_cta.png",
                "subpackages/pkg-scene/images/ui/realm/realm_diff_selected.png",
                "subpackages/pkg-scene/images/ui/realm/realm_diff_idle.png",
            };
            string[] els = { "metal", "wood", "water", "fire", "earth" };
            if (!string.IsNullOrEmpty(priorityElement))
            {
                list.Add(RealmGatePath(priorityElement));
            }
            for (int i = 0; i < els.Length; i++)
            {
                list.Add(RealmOrbPath(els[i]));
            }
            for (int i = 0; i < els.Length; i++)
            {
                if (els[i] != priorityElement) list.Add(RealmGatePath(els[i]));
            }
            PrewarmSprites(list, battleScoped: false, highPriority: true);
        }

        /// <summary>预热通天塔核心 CDN 资产。</summary>
        public static void PrewarmTowerAssets()
        {
            PrewarmSprites(new[]
            {
                "subpackages/pkg-scene/images/bg/scene_tower.jpg",
                "subpackages/pkg-scene/images/ui/tower/tower_pagoda.png",
                "subpackages/pkg-scene/images/ui/tower/tower_meta_strip_bg.png",
                "subpackages/pkg-scene/images/ui/tower/tower_btn_cta.png",
                "subpackages/pkg-scene/images/ui/plaque/scene_title.png",
            }, battleScoped: false, highPriority: true);
        }

        /// <summary>首页静默分帧预热高频局外页底图与通用牌匾（每帧 1 张 Resources.LoadAsync，0ms 阻塞）。</summary>
        public static void PrewarmHubAssets()
        {
            PrewarmSprites(new[]
            {
                "subpackages/pkg-scene/images/bg/scene_codex_cloud.jpg",
                "subpackages/pkg-scene/images/bg/scene_pet_pool.jpg",
                "subpackages/pkg-scene/images/bg/scene_pet_detail.jpg",
                "subpackages/pkg-scene/images/ui/plaque/scene_title.png",
                "subpackages/pkg-scene/images/ui/plaque/modal_title.png",
                "subpackages/pkg-scene/images/ui/tower/tower_btn_cta.png",
                "subpackages/pkg-scene/images/bg/scene_gacha_egg.jpg",
                "subpackages/pkg-scene/images/bg/scene_shop.jpg",
                "subpackages/pkg-scene/images/bg/scene_realm.jpg",
                "subpackages/pkg-scene/images/bg/scene_tower.jpg",
            }, battleScoped: false, highPriority: false);
        }

        /// <summary>首页空闲期静默预热当前出战编队 5 只灵宠的全身立绘与头像，使点编队/详情/开战 0ms 直出。</summary>
        public static void PrewarmTeamAssets()
        {
            var pd = PlayerData.Instance;
            if (pd == null || pd.Team == null || pd.Team.Count == 0) return;
            var list = new List<string>(pd.Team.Count * 2);
            for (int i = 0; i < pd.Team.Count; i++)
            {
                string pid = pd.Team[i];
                if (string.IsNullOrEmpty(pid)) continue;
                int star = pd.PetStar(pid);
                string skin = pd.EquippedSkinOf(pid);
                list.Add(PetShowcasePath(pid, star, skin));
                list.Add(PetAvatarPath(pid, star, skin));
            }
            PrewarmSprites(list, battleScoped: false, highPriority: false);
        }

        /// <summary>编队页停留期间静默预热即将进入的战场底图与各波敌人立绘。</summary>
        public static void PrewarmBattleStageAssets(StageDef stage)
        {
            if (stage == null) return;
            var list = new List<string>
            {
                BattleBgPath(stage.Element),
            };
            if (stage.Waves != null)
            {
                for (int i = 0; i < stage.Waves.Count; i++)
                {
                    var w = stage.Waves[i];
                    if (w?.Def != null)
                    {
                        list.Add(EnemyImagePath(w.Def.Id, w.Def.Image));
                    }
                }
            }
            PrewarmSprites(list, battleScoped: true, highPriority: true);
        }

        public static Font LoadFont(string logicalPath)
        {
            if (!string.IsNullOrEmpty(logicalPath))
            {
                string resKey = "Art/" + StripExtension(NormalizePath(logicalPath));
                var f = Resources.Load<Font>(resKey);
                if (f != null) return f;
            }
            try
            {
                var legacy = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (legacy != null) return legacy;
            }
            catch { /* ignore */ }
            try
            {
                return Resources.GetBuiltinResource<Font>("Arial.ttf");
            }
            catch
            {
                return null;
            }
        }

        /// <summary>换局时释放战斗专属动态纹理，避免 WASM 堆和显存持续增长。</summary>
        public static void ReleaseBattleAssets()
        {
            if (BattleScopedKeys.Count == 0) return;
            foreach (var key in BattleScopedKeys)
            {
                if (SpriteCache.TryGetValue(key, out var sp) && sp != null && DynamicTextures.ContainsKey(key))
                {
                    UnityEngine.Object.Destroy(sp);
                }
                SpriteCache.Remove(key);
                if (DynamicTextures.TryGetValue(key, out var tex))
                {
                    if (tex != null) UnityEngine.Object.Destroy(tex);
                    DynamicTextures.Remove(key);
                }
            }
            BattleScopedKeys.Clear();
        }

        // ═══════════ 1:1 路径映射（对齐 src/config/Assets.ts & petSkinArt.ts） ═══════════

        public static string PetAvatarPath(string petId, int star = 1, string equippedSkinId = null)
        {
            if (!string.IsNullOrEmpty(equippedSkinId))
            {
                var sk = BalanceDatabase.Instance?.GetSkin(equippedSkinId);
                if (sk != null && !string.IsNullOrEmpty(sk.PortraitPath)) return sk.PortraitPath;
                return $"subpackages/pkg-shop/images/ui/shop/skin_{petId}_portrait.png";
            }
            return PetBaseAvatarPath(petId, star);
        }

        public static string PetBaseAvatarPath(string petId, int star = 1)
        {
            return star >= 3
                ? $"subpackages/pkg-pet/images/pet/{petId}_s3.png"
                : $"subpackages/pkg-pet/images/pet/{petId}.png";
        }

        public static string PetShowcasePath(string petId, int star = 1, string equippedSkinId = null)
        {
            if (!string.IsNullOrEmpty(equippedSkinId))
            {
                var sk = BalanceDatabase.Instance?.GetSkin(equippedSkinId);
                if (sk != null && !string.IsNullOrEmpty(sk.BodyPath)) return sk.BodyPath;
                return $"subpackages/pkg-shop/images/ui/shop/skin_{petId}_body.png";
            }
            string root = UsesCrEnemySubpackage(petId)
                ? "subpackages/pkg-enemy-cr/images/enemy"
                : "subpackages/pkg-enemy/images/enemy";
            if (star >= 3 && HasAwakenedShowcase(petId))
            {
                return $"{root}/{petId}_awakened.png";
            }
            return $"{root}/{petId}.png";
        }

        private static bool HasAwakenedShowcase(string petId)
        {
            if (string.IsNullOrEmpty(petId)) return false;
            if (_awakenedPetSet == null)
            {
                _awakenedPetSet = new HashSet<string>();
                var list = BalanceDatabase.Instance?.Root?.Defaults?.AwakenedPetIds;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (!string.IsNullOrEmpty(list[i])) _awakenedPetSet.Add(list[i]);
                    }
                }
            }
            if (_awakenedPetSet.Count > 0) return _awakenedPetSet.Contains(petId);
            string root = UsesCrEnemySubpackage(petId)
                ? "subpackages/pkg-enemy-cr/images/enemy"
                : "subpackages/pkg-enemy/images/enemy";
            return LoadSpriteSync($"{root}/{petId}_awakened.png") != null;
        }

        public static string EnemyImagePath(string enemyId, string explicitImage = null)
        {
            if (!string.IsNullOrEmpty(explicitImage)) return explicitImage;
            if (UsesCrEnemySubpackage(enemyId))
                return $"subpackages/pkg-enemy-cr/images/enemy/{enemyId}.png";
            return $"subpackages/pkg-enemy/images/enemy/{enemyId}.png";
        }

        private static bool UsesCrEnemySubpackage(string id)
        {
            if (string.IsNullOrEmpty(id) || !id.StartsWith("pet_", StringComparison.Ordinal)) return false;
            return int.TryParse(id.Substring(4), out int num) && num >= 11;
        }

        public static string BattleBgPath(string element)
        {
            string el = string.IsNullOrEmpty(element) ? "wood" : element;
            return $"subpackages/pkg-scene/images/bg/battle_{el}.jpg";
        }

        public static string OrbImagePath(string orb) => $"images/orb/orb_{orb}.png";
        public static string PetFramePath(string element) => $"images/ui/frame/pet_{element}.png";

        public static string RarityBadgePath(int rarity)
        {
            switch (rarity)
            {
                case 2: return "subpackages/pkg-scene/images/ui/badge/rarity_sr.png";
                case 3: return "subpackages/pkg-scene/images/ui/badge/rarity_ssr.png";
                case 4: return "subpackages/pkg-scene/images/ui/badge/rarity_ur.png";
                default: return "subpackages/pkg-scene/images/ui/badge/rarity_r.png";
            }
        }

        public static string RarityCardPath(int rarity)
        {
            switch (rarity)
            {
                case 2: return "subpackages/pkg-scene/images/ui/card/pet_portrait_sr.png";
                case 3: return "subpackages/pkg-scene/images/ui/card/pet_portrait_ssr.png";
                case 4: return "subpackages/pkg-scene/images/ui/card/pet_portrait_ur.png";
                default: return "subpackages/pkg-scene/images/ui/card/pet_portrait_r.png";
            }
        }

        public static string RealmGatePath(string element) => $"subpackages/pkg-scene/images/ui/realm/realm_gate_{element}.png";
        public static string RealmOrbPath(string element) => $"subpackages/pkg-scene/images/ui/realm/realm_orb_{element}.png";
        public static string TowerBlessIconPath(string blessId) => $"subpackages/pkg-scene/images/ui/tower/{blessId}.png";
        public static string TowerPathArtPath(string kind) => $"subpackages/pkg-scene/images/ui/tower/path_art_{kind}.png";
        public static string ElementBladePath(string element) => $"subpackages/pkg-fx/images/ui/fx/fx_{element}_blade.png";
        public static string ElementImpactPath(string element) => $"subpackages/pkg-fx/images/ui/fx/fx_{element}_impact.png";

        private static readonly Dictionary<string, string> PassiveIconIds = new Dictionary<string, string>
        {
            ["锐眼"] = "passive_ruiyan",
            ["铁壁"] = "passive_tiebi",
            ["庇心"] = "passive_bixin",
            ["激励"] = "passive_jili",
            ["战意"] = "passive_zhanyi",
            ["锐意"] = "passive_ruiyi",
            ["决死"] = "passive_juesi",
            ["生生不息"] = "passive_shengsheng",
            ["甘霖"] = "passive_ganlin",
            ["普济"] = "passive_puji",
            ["磐石"] = "passive_panshi",
            ["厚壁"] = "passive_houbi",
            ["不动"] = "passive_budong",
            ["庇佑"] = "passive_biyou",
            ["协律"] = "passive_xielv",
            ["万众一心"] = "passive_wanzhong",
            ["会心"] = "passive_huixin",
            ["狂暴"] = "passive_kuangbao",
            ["不动如山"] = "passive_budongrushan",
            ["守护"] = "passive_shouhu",
        };

        public static string PassiveIconPath(string passiveName)
        {
            if (!string.IsNullOrEmpty(passiveName) && PassiveIconIds.TryGetValue(passiveName, out var id))
                return $"subpackages/pkg-fx/images/ui/skill/{id}.png";
            return "subpackages/pkg-fx/images/ui/skill/passive_zhanyi.png";
        }

        private static readonly Regex MatrixSkillRegex = new Regex(@"^pet_(metal|wood|water|fire|earth)_(.+?)_(r|sr)$", RegexOptions.Compiled);

        private static readonly Dictionary<string, string> SkillIconAliases = new Dictionary<string, string>
        {
            ["pet_sig_metal_ruin"] = "pet_metal_slash",
            ["pet_sig_metal_bastion"] = "pet_frost_guard",
            ["pet_sig_wood_lance"] = "pet_wood_volley",
            ["pet_sig_wood_bloom"] = "pet_wood_big_heal",
            ["pet_sig_wood_aegis"] = "pet_earth_shield",
            ["pet_sig_wood_worldtree"] = "pet_chaos_haste",
            ["pet_sig_water_maelstrom"] = "pet_skyfall_gravity",
            ["pet_sig_water_bulwark"] = "pet_water_shield",
            ["pet_sig_fire_warhymn"] = "pet_fire_boost",
            ["pet_sig_fire_emberflow"] = "pet_chaos_haste",
            ["pet_sig_fire_magmaward"] = "pet_rift_shield",
            ["pet_sig_earth_quake"] = "pet_metal_def_break",
            ["pet_sig_earth_genesis"] = "pet_void_resonance",
        };

        public static string SkillIconPath(string skillId)
        {
            if (string.IsNullOrEmpty(skillId)) return "subpackages/pkg-fx/images/ui/skill/pet_star_cross.png";
            string resolved = skillId;
            if (SkillIconAliases.TryGetValue(skillId, out var alias))
            {
                resolved = alias;
            }
            else
            {
                var m = MatrixSkillRegex.Match(skillId);
                if (m.Success)
                {
                    string el = m.Groups[1].Value;
                    string bp = m.Groups[2].Value;
                    resolved = ResolveMatrixSkillIcon(el, bp);
                }
            }
            return $"subpackages/pkg-fx/images/ui/skill/{resolved}.png";
        }

        private static string ResolveMatrixSkillIcon(string el, string bp)
        {
            switch (bp)
            {
                case "nuke":
                case "team_nuke":
                    if (el == "metal") return "pet_metal_slash";
                    if (el == "wood") return "pet_wood_volley";
                    if (el == "water") return "pet_water_pierce";
                    if (el == "fire") return "pet_fire_burst";
                    return "pet_star_cross";
                case "multi_hit":
                    if (el == "wood") return "pet_wood_multi_hit";
                    if (el == "water") return "pet_water_multi_hit";
                    if (el == "fire") return "pet_fire_burst";
                    return "pet_metal_multi_hit";
                case "dot": return "pet_fire_dot";
                case "heal": return el == "earth" || el == "fire" ? "pet_earth_heal" : "pet_wood_heal";
                case "shield":
                    if (el == "water") return "pet_water_shield";
                    if (el == "metal") return "pet_frost_guard";
                    if (el == "fire") return "pet_rift_shield";
                    return "pet_earth_shield";
                case "convert":
                    if (el == "metal") return "pet_transmute_metal";
                    if (el == "wood" || el == "water") return "pet_earth_heart_convert";
                    return "pet_earth_convert_row";
                case "defense_break": return "pet_metal_def_break";
                case "stun": return "pet_water_stun";
                case "delay_attack": return "pet_abyss_delay";
                case "gravity": return "pet_skyfall_gravity";
                case "damage_buff": return "pet_fire_boost";
                case "element_buff": return "pet_void_resonance";
                case "extra_time": return "pet_earth_time";
                default: return "pet_star_cross";
            }
        }

        private static Sprite CreateSprite(Texture2D tex)
        {
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static string NormalizePath(string p) => p.Replace('\\', '/').TrimStart('/');

        private static string StripExtension(string p)
        {
            int dot = p.LastIndexOf('.');
            int slash = p.LastIndexOf('/');
            return dot > slash ? p.Substring(0, dot) : p;
        }
    }
}
