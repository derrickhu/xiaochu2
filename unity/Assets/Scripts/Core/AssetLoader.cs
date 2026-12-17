using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using PetTower.Data;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.U2D;
using Debug = UnityEngine.Debug;

namespace PetTower.Core
{
    /// <summary>
    /// 统一资源加载器（首包 Resources/Art -> 编辑器 Assets/ArtCdn 直读 -> 线上 CloudBase CDN 异步拉取）。
    /// 架构：
    /// - 3 级严格 FIFO 下载与解码调度（AssetLoadScheduler：Immediate -> Normal -> Prewarm，永不 LIFO 饥饿倒序）；
    /// - 下载与纹理解码完全解耦（UnityWebRequest.Get 拉取原始字节 -> 单协程 Stopwatch 分帧预算 <=4.5ms 解码）；
    /// - 纹理强制 markNonReadable=true 上传 GPU 后立即释放 WASM CPU 像素副本（内存直降 50%）；
    /// - 稳定 CDN 内容版本号 URL（杜绝 Application.version 每次发版穿透微信/抖音本地闪存缓存）；
    /// - 场景切页代际裁剪（BeginSceneLoadEpoch 立即剪除已关闭旧页面的排队请求）。
    /// </summary>
    public static class AssetLoader
    {
        private struct SpriteWaiter
        {
            public Action<Sprite> Callback;
            public UnityEngine.Object Owner;
            public bool HasOwner;
        }

        private struct PrewarmResItem
        {
            public string NormPath;
            public bool BattleScoped;
            public AssetLoadPriority Priority;
        }

        private static readonly Dictionary<string, Sprite> SpriteCache = new Dictionary<string, Sprite>();
        private static readonly Dictionary<string, Sprite> SliceCache = new Dictionary<string, Sprite>();
        private static readonly Dictionary<string, Sprite[]> AnimSheetSliceCache = new Dictionary<string, Sprite[]>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Texture2D> DynamicTextures = new Dictionary<string, Texture2D>();
        private static readonly LinkedList<string> DynamicLru = new LinkedList<string>();
        private static readonly Dictionary<string, LinkedListNode<string>> DynamicLruNodes = new Dictionary<string, LinkedListNode<string>>();
        private static readonly HashSet<string> BattleScopedKeys = new HashSet<string>();
        private static readonly Dictionary<string, List<SpriteWaiter>> InflightSprites = new Dictionary<string, List<SpriteWaiter>>(StringComparer.Ordinal);
        private static readonly HashSet<string> KnownNotInResources = new HashSet<string>(StringComparer.Ordinal);

        // 微信允许 10 并发网络请求：留 2 槽给云存档/埋点/排行榜，8 槽全速流式拉图（其中 Prewarm 最多占 3 空闲槽）
        private const int MaxConcurrentSpriteDownloads = 8;
        private const int MaxConcurrentPrewarmDownloads = 3;
        private const int MaxTextureDecodesPerFrame = 2;
        private const double DecodeFrameBudgetMs = 4.5;

        private static readonly AssetLoadScheduler Scheduler = new AssetLoadScheduler(MaxConcurrentSpriteDownloads, MaxConcurrentPrewarmDownloads);
        private static bool _decodePumpRunning;

        // 仅用于本地 Resources/Art 大底图的每帧 1 张 Resources.LoadAsync 渐进预热（CDN 图直入 Scheduler，不互相阻塞）
        private static readonly LinkedList<PrewarmResItem> PrewarmResQueue = new LinkedList<PrewarmResItem>();
        private static readonly HashSet<string> PrewarmResQueuedKeys = new HashSet<string>(StringComparer.Ordinal);
        private static bool _prewarmResPumpRunning;
        private static bool _backgroundPrewarmPaused;
        private static SpriteAtlas[] _battleAtlases;
        private static bool _battleAtlasesLoaded;

        /// <summary>
        /// 局内战斗期间暂停低优先级局外静默预热（避免后台加载商店/抽卡/编队大图引起局内 10ms+ 纹理解码卡顿与 Gen0 GC），
        /// 同时保持 Immediate / Normal 级局内实需资源 0 延迟满速放行；退出战斗后自动无感续传。
        /// </summary>
        public static void SetBackgroundPrewarmPaused(bool paused)
        {
            if (_backgroundPrewarmPaused == paused) return;
            _backgroundPrewarmPaused = paused;
            Scheduler.PausePrewarm = paused;
            if (!paused)
            {
                PumpSpriteDownloadQueue();
                EnsureDecodePumpRunning();
                PumpPrewarmResQueue();
            }
        }

        private static bool IsBattleAtlasEligiblePath(string norm) =>
            norm.StartsWith("images/orb/", StringComparison.Ordinal)
            || norm.StartsWith("images/fx/dmg_num/", StringComparison.Ordinal)
            || norm.StartsWith("images/fx/status/", StringComparison.Ordinal)
            || norm.StartsWith("images/fx/fx_mote_", StringComparison.Ordinal)
            || norm.StartsWith("subpackages/pkg-battle/images/ui/battle/", StringComparison.Ordinal);

        private static Sprite TryLoadFromBattleAtlases(string norm)
        {
            if (!Application.isPlaying || !IsBattleAtlasEligiblePath(norm)) return null;
            if (!_battleAtlasesLoaded)
            {
                _battleAtlasesLoaded = true;
                _battleAtlases = Resources.LoadAll<SpriteAtlas>("Atlases");
            }
            if (_battleAtlases == null || _battleAtlases.Length == 0) return null;
            int slash = norm.LastIndexOf('/');
            int dot = norm.LastIndexOf('.');
            int start = slash >= 0 ? slash + 1 : 0;
            int len = dot > start ? (dot - start) : (norm.Length - start);
            if (len <= 0) return null;
            string spriteName = norm.Substring(start, len);
            for (int i = 0; i < _battleAtlases.Length; i++)
            {
                var atlas = _battleAtlases[i];
                if (atlas == null) continue;
                var sp = atlas.GetSprite(spriteName);
                if (sp != null) return sp;
            }
            return null;
        }

        private static readonly Dictionary<string, AudioClip> AudioCache = new Dictionary<string, AudioClip>();
        private static readonly Dictionary<string, List<Action<AudioClip>>> InflightAudio = new Dictionary<string, List<Action<AudioClip>>>();
        private static readonly Dictionary<string, Sprite> RemoteAvatarCache = new Dictionary<string, Sprite>();
        private static readonly Dictionary<string, Texture2D> RemoteAvatarTextures = new Dictionary<string, Texture2D>();
        private static readonly LinkedList<string> RemoteAvatarLru = new LinkedList<string>();
        private static readonly Dictionary<string, List<Action<Sprite>>> InflightRemoteAvatars = new Dictionary<string, List<Action<Sprite>>>();
        private static HashSet<string> _awakenedPetSet;
        private static Font _wxFallbackFont;

        // markNonReadable=true 后单张 RGBA32 纹理不再保留 WASM CPU 副本（省 50% 堆内存），可安全常驻 220 张覆盖百宠立绘+头像零颠簸
        private const int MaxNonBattleDynamicTextures = 220;
        private const int MaxRemoteAvatars = 24;

        private static string _cdnBaseUrl = "https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la";
        private static string _cdnPrefix = "petTower/assets_cdn";
        // T0 仙山玉台灵宠详情 + 紧凑翠竹莲台编队新构图（v2.40.25）：升级内容版本号立即穿透老端强缓存
        private const string PetArtCdnRev = "303";
        // 2026 Tier-0 Lyria 4 四场景纯器乐母带 BGM（主城/战斗/Boss/抽卡灵坛）：独立版本号精准穿透音频缓存，不失效灵宠立绘缓存
        private const string BgmCdnRev = "401";

        public static Font WxFallbackFont => _wxFallbackFont;

        public static void SetWxFallbackFont(Font f)
        {
            if (f != null) _wxFallbackFont = f;
        }

        public static string GetCdnUrl(string logicalPath)
        {
            return AssetLoadScheduler.BuildCdnUrl(_cdnBaseUrl, _cdnPrefix, logicalPath, PetArtCdnRev, BgmCdnRev);
        }

        /// <summary>返回用于真实下载的稳定可缓存 CDN URL（与 GetCdnUrl 统一，杜绝 Application.version 击穿缓存）。</summary>
        public static string GetSpriteDownloadUrl(string logicalPath)
        {
            return GetCdnUrl(logicalPath);
        }

        /// <summary>纯内存 O(1) 缓存探测（不触发 Resources/Editor/CDN 加载），用于瞬间占位图复用。</summary>
        public static Sprite TryGetCachedSprite(string logicalPath)
        {
            if (string.IsNullOrEmpty(logicalPath)) return null;
            string norm = NormalizePath(logicalPath);
            if (SpriteCache.TryGetValue(norm, out var cached) && cached != null)
            {
                TouchDynamicLru(norm);
                return cached;
            }
            return null;
        }

        /// <summary>
        /// 切页或重建列表时调用：推进加载代际，立刻剪除旧页面已失活/销毁 UI 的排队下载，并将旧页面遗留请求降级，
        /// 确保新进入的编队/图鉴/商店首屏立绘第一时间 100% 独享全部下载与解码带宽。
        /// </summary>
        public static void BeginSceneLoadEpoch()
        {
            var pruned = Scheduler.BeginSceneEpoch(HasAliveWaiter);
            for (int i = 0; i < pruned.Count; i++)
            {
                InflightSprites.Remove(pruned[i]);
            }
            PumpSpriteDownloadQueue();
        }

        private static bool HasAliveWaiter(string norm)
        {
            if (!InflightSprites.TryGetValue(norm, out var list) || list == null || list.Count == 0)
                return false;
            for (int i = 0; i < list.Count; i++)
            {
                if (IsWaiterAlive(list[i])) return true;
            }
            return false;
        }

        private static bool IsWaiterAlive(SpriteWaiter w)
        {
            if (!w.HasOwner) return true;
            if (w.Owner == null) return false;
            if (w.Owner is Component comp) return comp.gameObject != null && comp.gameObject.activeInHierarchy;
            if (w.Owner is GameObject go) return go.activeInHierarchy;
            return true;
        }

        public static string ResolveShareImageUrl(string imagePath)
        {
            string target = string.IsNullOrEmpty(imagePath) ? "images/share/share_default.jpg" : imagePath;
            return GetCdnUrl(target);
        }

        public static void ConfigureCdn(string baseUrl, string prefix)
        {
            // 若已由离线巡检驱动重定向至本地 file:// ArtCdn，阻止 GameBootstrap 启动期用远端 https 覆写导致旧 CDN 串入
            if (!string.IsNullOrEmpty(_cdnBaseUrl)
                && _cdnBaseUrl.StartsWith("file://", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrEmpty(baseUrl)
                && !baseUrl.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            if (!string.IsNullOrEmpty(baseUrl)) _cdnBaseUrl = baseUrl.TrimEnd('/');
            if (!string.IsNullOrEmpty(prefix)) _cdnPrefix = prefix.Trim('/');
        }

        public static bool IsCdnOnlyLogicalPath(string norm) =>
            AssetLoadScheduler.IsCdnOnlyLogicalPath(norm);

        public static Sprite LoadSpriteSync(string logicalPath, bool battleScoped = false)
        {
            if (string.IsNullOrEmpty(logicalPath)) return null;
            string norm = NormalizePath(logicalPath);
            if (SpriteCache.TryGetValue(norm, out var cached) && cached != null)
            {
                TouchDynamicLru(norm);
                return cached;
            }

            // 0. 局内高频合图 SpriteAtlas 极速命中（42 珠 + 强化灵环 + 180 元素微粒 + 108 伤害数字坍缩至 1~2 DrawCalls，零降质！）
            var atlasSp = TryLoadFromBattleAtlases(norm);
            if (atlasSp != null)
            {
                SpriteCache[norm] = atlasSp;
                return atlasSp;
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

            // 3. Unity Editor 兜底：若新入库贴图尚未完成 AssetDatabase 导入，直读 Assets/ArtCdn/<logicalPath>
            string diskPath = Path.GetFullPath(Path.Combine(Application.dataPath, "ArtCdn", norm));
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

        /// <summary>
        /// 将 3×2 AAA 6 帧动作图集（Row 0 顶排: idle_0, idle_1, idle_2；Row 1 底排: windup, strike, hit）
        /// 零内存拷贝切分为 6 张 Sprite（Unity 纹理 Y 向上，顶排位于 full.y + cellH，底排位于 full.y）。
        /// </summary>
        public static Sprite[] SliceAnimSheet6(Sprite sheetSp, string cacheKey = null)
        {
            if (sheetSp == null || sheetSp.texture == null) return null;
            string key = !string.IsNullOrEmpty(cacheKey) ? cacheKey : sheetSp.texture.name;
            if (!string.IsNullOrEmpty(key) && AnimSheetSliceCache.TryGetValue(key, out var cached)
                && cached != null && cached.Length == ActorAnimSheetCatalog.FrameCount && cached[0] != null)
            {
                return cached;
            }

            Rect full = sheetSp.textureRect;
            float cellW = Mathf.Floor(full.width / ActorAnimSheetCatalog.SheetCols);
            float cellH = Mathf.Floor(full.height / ActorAnimSheetCatalog.SheetRows);
            if (cellW < 8f || cellH < 8f) return null;

            var frames = new Sprite[ActorAnimSheetCatalog.FrameCount];
            for (int r = 0; r < ActorAnimSheetCatalog.SheetRows; r++)
            {
                // r=0 是图集顶排（Unity 纹理坐标 y 较高），r=1 是图集底排（y 较低）
                float y = full.y + (ActorAnimSheetCatalog.SheetRows - 1 - r) * cellH;
                for (int c = 0; c < ActorAnimSheetCatalog.SheetCols; c++)
                {
                    float x = full.x + c * cellW;
                    var sub = new Rect(x, y, cellW, cellH);
                    var sp = Sprite.Create(sheetSp.texture, sub, new Vector2(0.5f, 0.06f), sheetSp.pixelsPerUnit);
                    sp.hideFlags = HideFlags.HideAndDontSave;
                    frames[r * ActorAnimSheetCatalog.SheetCols + c] = sp;
                }
            }
            if (!string.IsNullOrEmpty(key)) AnimSheetSliceCache[key] = frames;
            return frames;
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
            LoadSpriteAsync(
                logicalPath,
                onLoaded,
                battleScoped,
                highPriority ? AssetLoadPriority.Immediate : AssetLoadPriority.Normal,
                owner: null);
        }

        public static void LoadSpriteAsync(
            string logicalPath,
            Action<Sprite> onLoaded,
            bool battleScoped,
            AssetLoadPriority priority,
            UnityEngine.Object owner = null)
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
            if (!InflightSprites.TryGetValue(norm, out var waiters))
            {
                waiters = new List<SpriteWaiter>(2);
                InflightSprites[norm] = waiters;
            }
            if (onLoaded != null)
            {
                waiters.Add(new SpriteWaiter
                {
                    Callback = onLoaded,
                    Owner = owner,
                    HasOwner = owner != null,
                });
            }

            Scheduler.EnqueueOrPromote(norm, priority, battleScoped);
            PumpSpriteDownloadQueue();
        }

        private static void PumpSpriteDownloadQueue()
        {
            if (!Application.isPlaying) return;
            while (Scheduler.TryDequeueNextDownload(out var item, out bool countedAsPrewarm))
            {
                GameCoroutineRunner.Run(DownloadSpriteRoutine(item, countedAsPrewarm));
            }
        }

        private static IEnumerator DownloadSpriteRoutine(ScheduledDownload item, bool countedAsPrewarm)
        {
            string norm = item.Key;
            if (SpriteCache.TryGetValue(norm, out var alreadyCached) && alreadyCached != null)
            {
                Scheduler.CompleteDownload(norm, countedAsPrewarm, out _);
                DeliverSprite(norm, alreadyCached);
                PumpSpriteDownloadQueue();
                yield break;
            }

            string url = GetSpriteDownloadUrl(norm);
            byte[] rawBytes = null;
            using (var req = UnityWebRequest.Get(url))
            {
                req.timeout = 20;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    rawBytes = req.downloadHandler?.data;
                }
                else
                {
                    Debug.LogWarning($"[AssetLoader] CDN image failed: {url} err={req.error}");
                }
            }

            // 下载完毕立刻释放网络并发槽并启动下一条拉取，解码交由独立预算泵平滑分帧执行
            Scheduler.CompleteDownload(norm, countedAsPrewarm, out var latestMeta);
            PumpSpriteDownloadQueue();

            if (rawBytes == null || rawBytes.Length == 0)
            {
                DeliverSprite(norm, null);
                yield break;
            }

            Scheduler.EnqueueDecode(norm, rawBytes, latestMeta.Priority, latestMeta.BattleScoped, latestMeta.Epoch);
            EnsureDecodePumpRunning();
        }

        private static void EnsureDecodePumpRunning()
        {
            if (!Application.isPlaying) return;
            if (!_decodePumpRunning && Scheduler.HasRunnableDecode)
            {
                _decodePumpRunning = true;
                GameCoroutineRunner.Run(DecodePumpRoutine());
            }
        }

        private static IEnumerator DecodePumpRoutine()
        {
            var sw = new Stopwatch();
            while (Scheduler.HasRunnableDecode)
            {
                sw.Restart();
                int decodedThisFrame = 0;
                bool decodedPrewarmOnly = true;

                while (Scheduler.TryDequeueNextDecode(out var dec))
                {
                    if (dec.Priority != AssetLoadPriority.Prewarm) decodedPrewarmOnly = false;
                    if (SpriteCache.TryGetValue(dec.Key, out var cached) && cached != null)
                    {
                        DeliverSprite(dec.Key, cached);
                        continue;
                    }

                    Sprite result = null;
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    // markNonReadable = true：上传 GPU 后立即释放 WASM CPU 像素拷贝，内存直降 50%！
                    if (tex.LoadImage(dec.RawBytes, true))
                    {
                        tex.wrapMode = TextureWrapMode.Clamp;
                        tex.filterMode = FilterMode.Bilinear;
                        result = CreateSprite(tex);
                        SpriteCache[dec.Key] = result;
                        DynamicTextures[dec.Key] = tex;
                        if (dec.BattleScoped) BattleScopedKeys.Add(dec.Key);
                        else
                        {
                            TouchDynamicLru(dec.Key);
                            EvictDynamicLruIfNeeded(MaxNonBattleDynamicTextures);
                        }
                    }
                    else
                    {
                        UnityEngine.Object.Destroy(tex);
                    }

                    DeliverSprite(dec.Key, result);
                    decodedThisFrame++;
                    if (decodedThisFrame >= MaxTextureDecodesPerFrame || sw.Elapsed.TotalMilliseconds >= DecodeFrameBudgetMs)
                    {
                        break;
                    }
                }

                yield return null;
                // 后台离屏 Prewarm 大图解码超过单帧预算时让出 1 帧喘息，避免连续多帧 25ms+ 掉帧
                if (decodedPrewarmOnly && decodedThisFrame > 0 && sw.Elapsed.TotalMilliseconds >= DecodeFrameBudgetMs)
                {
                    yield return null;
                }
            }
            _decodePumpRunning = false;
        }

        private static void DeliverSprite(string norm, Sprite result)
        {
            if (!InflightSprites.TryGetValue(norm, out var waiters)) return;
            InflightSprites.Remove(norm);
            for (int i = 0; i < waiters.Count; i++)
            {
                var w = waiters[i];
                if (w.HasOwner && w.Owner == null) continue;
                try
                {
                    w.Callback?.Invoke(result);
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                }
            }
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
            using (var req = UnityWebRequest.Get(url))
            {
                req.timeout = 12;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    byte[] raw = req.downloadHandler?.data;
                    if (raw != null && raw.Length > 0)
                    {
                        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        if (tex.LoadImage(raw, true))
                        {
                            tex.wrapMode = TextureWrapMode.Clamp;
                            tex.filterMode = FilterMode.Bilinear;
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
                        else
                        {
                            UnityEngine.Object.Destroy(tex);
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
                if (AnimSheetSliceCache.TryGetValue(oldest, out var slices))
                {
                    if (slices != null)
                    {
                        for (int k = 0; k < slices.Length; k++)
                            if (slices[k] != null) UnityEngine.Object.Destroy(slices[k]);
                    }
                    AnimSheetSliceCache.Remove(oldest);
                }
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
        /// - Resources/Art 本地大底图走独立每帧 1 张 Resources.LoadAsync 渐进上传，0ms 阻塞；
        /// - CDN 灵宠/敌人立绘直入 3 级 FIFO 调度器（Prewarm/Normal），绝不排在 10 张首页大底图之后，也不抢占当前视口 Immediate 带宽。
        /// </summary>
        public static void PrewarmSprites(IEnumerable<string> logicalPaths, bool battleScoped = false, bool highPriority = false)
        {
            PrewarmSprites(logicalPaths, battleScoped, highPriority ? AssetLoadPriority.Normal : AssetLoadPriority.Prewarm);
        }

        public static void PrewarmSprites(IEnumerable<string> logicalPaths, bool battleScoped, AssetLoadPriority priority)
        {
            if (logicalPaths == null) return;
            var resToEnqueue = new List<PrewarmResItem>();
            foreach (var raw in logicalPaths)
            {
                if (string.IsNullOrEmpty(raw)) continue;
                string norm = NormalizePath(raw);
                if (SpriteCache.TryGetValue(norm, out var cached) && cached != null)
                {
                    TouchDynamicLru(norm);
                    continue;
                }

                // CDN-only 路径直接进入异步下载调度器（支持 O(1) 提权，不再被 Resources.LoadAsync 队列串联延迟！）
                if (IsCdnOnlyLogicalPath(norm) || KnownNotInResources.Contains(norm))
                {
                    LoadSpriteAsync(norm, null, battleScoped: battleScoped, priority: priority, owner: null);
                    continue;
                }

                if (InflightSprites.ContainsKey(norm) || PrewarmResQueuedKeys.Contains(norm)) continue;
                PrewarmResQueuedKeys.Add(norm);
                resToEnqueue.Add(new PrewarmResItem { NormPath = norm, BattleScoped = battleScoped, Priority = priority });
            }

            if (resToEnqueue.Count == 0) return;
            if (priority <= AssetLoadPriority.Normal && PrewarmResQueue.Count > 0)
            {
                // 保持本批内部 FIFO 顺序，整体置顶于低优预热之前
                for (int i = resToEnqueue.Count - 1; i >= 0; i--)
                {
                    PrewarmResQueue.AddFirst(resToEnqueue[i]);
                }
            }
            else
            {
                for (int i = 0; i < resToEnqueue.Count; i++)
                {
                    PrewarmResQueue.AddLast(resToEnqueue[i]);
                }
            }
            PumpPrewarmResQueue();
        }

        private static void PumpPrewarmResQueue()
        {
            if (!Application.isPlaying || _backgroundPrewarmPaused) return;
            if (!_prewarmResPumpRunning && PrewarmResQueue.Count > 0)
            {
                _prewarmResPumpRunning = true;
                GameCoroutineRunner.Run(PrewarmResPumpRoutine());
            }
        }

        private static IEnumerator PrewarmResPumpRoutine()
        {
            while (PrewarmResQueue.Count > 0 && !_backgroundPrewarmPaused)
            {
                var item = PrewarmResQueue.First.Value;
                PrewarmResQueue.RemoveFirst();
                PrewarmResQueuedKeys.Remove(item.NormPath);
                if (SpriteCache.TryGetValue(item.NormPath, out var cached) && cached != null) continue;
                if (InflightSprites.ContainsKey(item.NormPath)) continue;

                // Resources/Art 本地大底图：严格走 Resources.LoadAsync 每帧最多 1 张，杜绝主线程掉帧
                if (!IsCdnOnlyLogicalPath(item.NormPath) && !KnownNotInResources.Contains(item.NormPath))
                {
                    string resKey = "Art/" + StripExtension(item.NormPath);
                    var spReq = Resources.LoadAsync<Sprite>(resKey);
                    while (!spReq.isDone) yield return null;
                    if (spReq.asset is Sprite sp && sp != null)
                    {
                        SpriteCache[item.NormPath] = sp;
                        yield return null;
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

                // 若 Resources 中未命中则平滑转入 CDN 异步队列
                LoadSpriteAsync(item.NormPath, null, battleScoped: item.BattleScoped, priority: item.Priority, owner: null);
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
            PrewarmSprites(list, battleScoped: false, priority: AssetLoadPriority.Prewarm);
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
            }, battleScoped: false, priority: AssetLoadPriority.Normal);
        }

        /// <summary>首页静默分帧预热高频局外页底图与通用牌匾（每帧 1 张 Resources.LoadAsync，0ms 阻塞）。</summary>
        public static void PrewarmHubAssets()
        {
            PrewarmSprites(new[]
            {
                "subpackages/pkg-scene/images/bg/scene_pet_pool.jpg",
                "subpackages/pkg-scene/images/bg/scene_codex_cloud.jpg",
                "subpackages/pkg-scene/images/bg/scene_pet_detail.jpg",
                "subpackages/pkg-scene/images/ui/plaque/scene_title.png",
                "subpackages/pkg-scene/images/ui/plaque/modal_title.png",
                "subpackages/pkg-scene/images/ui/tower/tower_btn_cta.png",
                "subpackages/pkg-scene/images/bg/scene_gacha_egg.jpg",
                "subpackages/pkg-scene/images/bg/scene_shop.jpg",
                "subpackages/pkg-scene/images/bg/scene_realm.jpg",
                "subpackages/pkg-scene/images/bg/scene_tower.jpg",
            }, battleScoped: false, priority: AssetLoadPriority.Prewarm);
        }

        /// <summary>首页空闲期静默预热当前出战编队 5 宠 + 候选池前 16 只灵宠全身立绘与头像，使点编队/详情/开战 0ms 直出。</summary>
        public static void PrewarmTeamAssets()
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            StageDef nextStage = null;
            if (db != null && pd != null)
            {
                string homeStageId = pd.Raw?.HomeStageId;
                nextStage = !string.IsNullOrEmpty(homeStageId) ? db.GetStage(homeStageId) : null;
            }
            PrewarmTeamAndPoolAssets(maxPoolCount: 16, upcomingStage: nextStage, priority: AssetLoadPriority.Prewarm);
        }

        /// <summary>
        /// 编队界面全视野前瞻预热：
        /// 按编队页精确视觉顺序预热（底图 -> 首波敌方头像 -> 5 只上阵灵宠全身立绘 -> 候选池排序前 N 只全身立绘 -> 5 只上阵头像）。
        /// </summary>
        public static void PrewarmTeamAndPoolAssets(
            int maxPoolCount = 16,
            StageDef upcomingStage = null,
            AssetLoadPriority priority = AssetLoadPriority.Prewarm)
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            if (pd == null) return;

            var list = new List<string>(28);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            void AddUnique(string p)
            {
                if (!string.IsNullOrEmpty(p) && seen.Add(p)) list.Add(p);
            }

            AddUnique("subpackages/pkg-scene/images/bg/scene_pet_pool.jpg");

            if (upcomingStage?.Waves != null && upcomingStage.Waves.Count > 0 && upcomingStage.Waves[0]?.Def != null)
            {
                var w0 = upcomingStage.Waves[0].Def;
                AddUnique(EnemyImagePath(w0.Id, w0.Image));
            }

            // 1. 当前上阵 5 只全身立绘（编队舞台正中）
            var team = pd.Team;
            if (team != null)
            {
                for (int i = 0; i < team.Count; i++)
                {
                    string pid = team[i];
                    if (string.IsNullOrEmpty(pid)) continue;
                    int star = pd.PetStar(pid);
                    string skin = pd.EffectiveSkinOf(pid);
                    AddUnique(PetShowcasePath(pid, star, skin));
                }
            }

            // 2. 候选池前 maxPoolCount 只全身立绘（与 TeamView 排序 100% 一致：星 -> 级 -> 稀有度 -> id）
            if (db != null && pd.OwnedPetIds != null && maxPoolCount > 0)
            {
                var owned = new List<PetDef>(pd.OwnedPetIds.Count);
                for (int i = 0; i < pd.OwnedPetIds.Count; i++)
                {
                    var p = db.GetPet(pd.OwnedPetIds[i]);
                    if (p != null) owned.Add(p);
                }
                owned.Sort((a, b) =>
                {
                    int sA = pd.PetStar(a.Id), sB = pd.PetStar(b.Id);
                    if (sA != sB) return sB.CompareTo(sA);
                    int lA = pd.PetLevel(a.Id), lB = pd.PetLevel(b.Id);
                    if (lA != lB) return lB.CompareTo(lA);
                    if (a.Rarity != b.Rarity) return b.Rarity.CompareTo(a.Rarity);
                    return string.CompareOrdinal(a.Id, b.Id);
                });
                int take = Math.Min(maxPoolCount, owned.Count);
                for (int i = 0; i < take; i++)
                {
                    var p = owned[i];
                    AddUnique(PetShowcasePath(p.Id, pd.PetStar(p.Id), pd.EffectiveSkinOf(p.Id)));
                }
            }

            // 3. 上阵 5 宠头像与高清战斗立绘（供 60fps Live2D 蒙皮网格 0ms 秒出，零额外动作表下载开销！）
            if (team != null)
            {
                for (int i = 0; i < team.Count; i++)
                {
                    string pid = team[i];
                    if (string.IsNullOrEmpty(pid)) continue;
                    string skin = pd.EffectiveSkinOf(pid);
                    AddUnique(PetAvatarPath(pid, pd.PetStar(pid), skin));
                    var skDef = !string.IsNullOrEmpty(skin) ? BalanceDatabase.Instance?.GetSkin(skin) : null;
                    if (skDef != null && !string.IsNullOrEmpty(skDef.BodyPath))
                        AddUnique(skDef.BodyPath);
                    else
                        AddUnique(PetShowcasePath(pid, 1, null));
                }
            }

            PrewarmSprites(list, battleScoped: false, priority: priority);
        }

        /// <summary>玩家点开「关卡详情」弹框的瞬间（进入编队前 1~3 秒黄金窗口）立即以 Normal 级前瞻预热编队全屏资产。</summary>
        public static void PrewarmForStageEntry(StageDef stage)
        {
            PrewarmTeamAndPoolAssets(maxPoolCount: 12, upcomingStage: stage, priority: AssetLoadPriority.Normal);
        }

        /// <summary>编队页停留期间静默预热即将进入的战场底图与各波敌人立绘及 6 帧动作表（默认 Prewarm 低优，绝不抢占编队页首屏立绘）。</summary>
        public static void PrewarmBattleStageAssets(StageDef stage, AssetLoadPriority priority = AssetLoadPriority.Prewarm)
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
            PrewarmSprites(list, battleScoped: true, priority: priority);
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
                if (AnimSheetSliceCache.TryGetValue(key, out var slices))
                {
                    if (slices != null)
                    {
                        for (int k = 0; k < slices.Length; k++)
                            if (slices[k] != null) UnityEngine.Object.Destroy(slices[k]);
                    }
                    AnimSheetSliceCache.Remove(key);
                }
                if (DynamicTextures.TryGetValue(key, out var tex))
                {
                    if (tex != null) UnityEngine.Object.Destroy(tex);
                    DynamicTextures.Remove(key);
                }
            }
            BattleScopedKeys.Clear();
        }

        // ═══════════ 统一资源逻辑路径映射 ═══════════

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
                case 2: return "images/ui/t0/t0_rarity_crest_sr.png";
                case 3: return "images/ui/t0/t0_rarity_crest_ssr.png";
                case 4: return "images/ui/t0/t0_rarity_crest_ur.png";
                default: return "images/ui/t0/t0_rarity_crest_r.png";
            }
        }

        public static string RoleIconPath(string role)
        {
            switch (role)
            {
                case "healer": return "images/ui/t0/t0_role_icon_healer.png";
                case "tank": return "images/ui/t0/t0_role_icon_tank.png";
                case "support": return "images/ui/t0/t0_role_icon_support.png";
                default: return "images/ui/t0/t0_role_icon_dps.png";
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
            ["pet_skyfall_awakened"] = "pet_skyfall_gravity",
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
