using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Newtonsoft.Json;
using UnityEngine;

namespace PetTower.Core
{
    /// <summary>
    /// 音频管理（1:1 复刻 src/core/SfxManager.ts + BgmManager.ts + AudioSettings.ts）：
    /// - 微信小游戏端走 WX.CreateInnerAudioContext 流式播放 CDN BGM，非微信 WebGL/移动端走 AssetLoader.LoadAudioAsync 异步播放，彻底消除真机静音
    /// - 严格执行分轨音量比例（主界面 0.28 / 普通战 0.154 / Boss 战 0.196），所有 Play/Duck/Unduck 均乘以玩家 _bgmVolume（不再覆盖音量滑条）
    /// - 独立结算声道 _stingSource + StopSettlementSting()，离场立停 8.5s victory / 2.8s gameover 并解除 BGM 闪避
    /// - 本地存储键与原版对齐（ScopedStorageKey("audio_settings") JSON {bgmVolume, sfxVolume}，自动迁移旧键）
    /// </summary>
    public static class AudioManager
    {
        private const string LegacyBgmKey = "petTower_audio_bgm";
        private const string LegacySfxKey = "petTower_audio_sfx";
        private const string LegacyBgmVolKey = "petTower_audio_bgm_vol";
        private const string LegacySfxVolKey = "petTower_audio_sfx_vol";

        public const string MainBgmPath = "subpackages/pkg-audio/bgm/bgm.mp3";
        public const string BattleBgmPath = "subpackages/pkg-audio/bgm/battle_bgm.mp3";
        public const string BossBgmPath = "subpackages/pkg-audio/bgm/boss_bgm.mp3";
        public const string GachaBgmPath = "subpackages/pkg-audio/bgm/gacha_bgm.mp3";

        private const float MainBgmBaseVol = 0.28f;
        private const float GachaBgmBaseVol = 0.26f;
        private const float BattleBgmBaseVol = 0.195f;
        private const float BossBgmBaseVol = 0.225f;
        private const int SfxPoolCount = 10;

        private sealed class AudioPrefsDto
        {
            [JsonProperty("bgmVolume")] public float BgmVolume = 1.0f;
            [JsonProperty("sfxVolume")] public float SfxVolume = 1.0f;
            [JsonProperty("hapticEnabled")] public bool HapticEnabled = true;
        }

        private static readonly float[] ComboPitchScale =
        {
            1.0f, 1.122f, 1.26f, 1.335f, 1.498f, 1.682f, 1.888f, 2.0f,
        };

        private static AudioSource _bgmSource;
#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void PetTowerHost_BgmPlay(string url, float vol, int shouldPlay);
        [DllImport("__Internal")] private static extern void PetTowerHost_BgmSetVolume(float vol);
        [DllImport("__Internal")] private static extern void PetTowerHost_BgmPause();
        [DllImport("__Internal")] private static extern void PetTowerHost_BgmResume(float vol);
#endif
        private static AudioSource _stingSource;
        private static AudioSource _voiceSource;
        private static AudioSource[] _sfxPool;
        private static int _sfxCursor;
        private static bool _bgmEnabled = true;
        private static bool _sfxEnabled = true;
        private static bool _hapticEnabled = true;
        private static float _bgmVolume = 1.0f;
        private static float _sfxVolume = 1.0f;
        private static float _trackBaseVol = MainBgmBaseVol;
        private static float _duckFactor = 1.0f;
        private static bool _bossPhaseEscalated;
        private static bool _adMuted;
        private static string _currentBgmPath;
        private static float _lastSwapAt = -1f;
        private static Coroutine _duckRoutine;
        private static Coroutine _savePrefsRoutine;
        private static bool _prefsDirty;
        private static bool _audioInterrupted;

#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
        private static WeChatWASM.WXInnerAudioContext _wxBgm;
        private static bool _wxAudioInterruptHooked;
#endif

        public static bool BgmEnabled => _bgmEnabled && _bgmVolume > 0.001f;
        public static bool SfxEnabled => _sfxEnabled && _sfxVolume > 0.001f;
        public static bool HapticEnabled => _hapticEnabled;
        public static float BgmVolume => _bgmEnabled ? _bgmVolume : 0f;
        public static float SfxVolume => _sfxEnabled ? _sfxVolume : 0f;

        private static string AudioVolSettingsKey => PlatformService.ScopedStorageKey("audio_settings");
        public static string CurrentBgmPath => _currentBgmPath;
        public static bool IsBossPhaseEscalated => _bossPhaseEscalated;
        private static float EffectiveBgmVolume => (BgmEnabled && !_adMuted && !_audioInterrupted)
            ? Mathf.Clamp01(_trackBaseVol * _bgmVolume * _duckFactor * (_bossPhaseEscalated ? 1.18f : 1.0f))
            : 0f;

        private sealed class AudioLifecycleBridge : MonoBehaviour
        {
            private void OnApplicationPause(bool paused)
            {
                HandleAudioInterruption(paused);
            }

            private void OnApplicationFocus(bool hasFocus)
            {
                if (hasFocus && _audioInterrupted)
                {
                    HandleAudioInterruption(false);
                }
            }
        }

        public static void Init(Transform host)
        {
            if (_bgmSource != null) return;
            var go = new GameObject("AudioManager");
            go.transform.SetParent(host, false);
            go.AddComponent<AudioLifecycleBridge>();

            _bgmSource = go.AddComponent<AudioSource>();
            _bgmSource.loop = true;
            _bgmSource.playOnAwake = false;

            _stingSource = go.AddComponent<AudioSource>();
            _stingSource.loop = false;
            _stingSource.playOnAwake = false;

            _voiceSource = go.AddComponent<AudioSource>();
            _voiceSource.loop = false;
            _voiceSource.playOnAwake = false;

            _sfxPool = new AudioSource[SfxPoolCount];
            for (int i = 0; i < SfxPoolCount; i++)
            {
                var src = go.AddComponent<AudioSource>();
                src.loop = false;
                src.playOnAwake = false;
                src.volume = 0.9f;
                _sfxPool[i] = src;
            }

            HookWeChatAudioInterruption();
            LoadAudioSettings();
            ApplyBgmState();
        }

        private static void HookWeChatAudioInterruption()
        {
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            if (_wxAudioInterruptHooked) return;
            _wxAudioInterruptHooked = true;
            try
            {
                WeChatWASM.WX.OnAudioInterruptionBegin(_ => HandleAudioInterruption(true));
                WeChatWASM.WX.OnAudioInterruptionEnd(_ => HandleAudioInterruption(false));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Audio] HookWeChatAudioInterruption warn: {ex.Message}");
            }
#endif
        }

        public static void HandleAudioInterruption(bool interrupted)
        {
            _audioInterrupted = interrupted;
            AudioListener.pause = interrupted || _adMuted;
            if (interrupted)
            {
                PauseBgm();
            }
            else
            {
                ResumeBgm();
            }
        }

        private static void LoadAudioSettings()
        {
            string raw = PlatformService.GetStorageSync(AudioVolSettingsKey);
            if (!string.IsNullOrEmpty(raw))
            {
                try
                {
                    var dto = JsonConvert.DeserializeObject<AudioPrefsDto>(raw);
                    if (dto != null)
                    {
                        _bgmVolume = Mathf.Clamp01(dto.BgmVolume);
                        _sfxVolume = Mathf.Clamp01(dto.SfxVolume);
                        _bgmEnabled = _bgmVolume > 0.001f;
                        _sfxEnabled = _sfxVolume > 0.001f;
                        _hapticEnabled = dto.HapticEnabled;
                        return;
                    }
                }
                catch { /* fallback */ }
            }

            // 兼容迁移旧 Unity 拆散键
            _bgmEnabled = PlatformService.GetStorageSync(LegacyBgmKey) != "0";
            _sfxEnabled = PlatformService.GetStorageSync(LegacySfxKey) != "0";
            string bv = PlatformService.GetStorageSync(LegacyBgmVolKey);
            if (!string.IsNullOrEmpty(bv) && float.TryParse(bv, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float parsedBv))
                _bgmVolume = Mathf.Clamp01(parsedBv);
            string sv = PlatformService.GetStorageSync(LegacySfxVolKey);
            if (!string.IsNullOrEmpty(sv) && float.TryParse(sv, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float parsedSv))
                _sfxVolume = Mathf.Clamp01(parsedSv);
        }

        private static void SaveAudioSettings()
        {
            _prefsDirty = true;
            if (!Application.isPlaying)
            {
                FlushAudioSettings();
                return;
            }
            if (_savePrefsRoutine != null) GameCoroutineRunner.Stop(_savePrefsRoutine);
            _savePrefsRoutine = GameCoroutineRunner.Run(DeferredSaveAudioSettingsRoutine());
        }

        private static IEnumerator DeferredSaveAudioSettingsRoutine()
        {
            yield return new WaitForSecondsRealtime(0.35f);
            _savePrefsRoutine = null;
            FlushAudioSettings();
        }

        public static void FlushAudioSettings()
        {
            if (!_prefsDirty) return;
            _prefsDirty = false;
            var dto = new AudioPrefsDto
            {
                BgmVolume = _bgmEnabled ? _bgmVolume : 0f,
                SfxVolume = _sfxEnabled ? _sfxVolume : 0f,
                HapticEnabled = _hapticEnabled,
            };
            PlatformService.SetStorageSync(AudioVolSettingsKey, JsonConvert.SerializeObject(dto));
        }

        private static readonly string[] CorePrewarmSfx =
        {
            "ui_click", "ui_back", "ui_tab", "error_denied", "reward_get", "scene_transition",
            "team_equip", "pet_levelup", "rolling", "pickup", "drag_end", "eliminate", "attack", "attack_crit",
        };

        /// <summary>分帧预热高频 UI/战斗短音效进 AudioCache，彻底消除微信小游戏首次点按钮解码卡顿。</summary>
        public static void PrewarmCoreSfx()
        {
            if (!Application.isPlaying) return;
            GameCoroutineRunner.Run(PrewarmCoreSfxRoutine());
        }

        private static IEnumerator PrewarmCoreSfxRoutine()
        {
            for (int i = 0; i < CorePrewarmSfx.Length; i++)
            {
                string path = $"subpackages/pkg-audio/audio/{CorePrewarmSfx[i]}.mp3";
                var clip = AssetLoader.LoadAudioSync(path);
#if UNITY_2022_3
                if (clip != null && clip.loadState == AudioDataLoadState.Unloaded)
                {
                    clip.LoadAudioData();
                }
#else
                _ = clip;
#endif
                if ((i & 1) == 1) yield return null;
            }
        }

        public static void SetBgmVolume(float vol)
        {
            _bgmVolume = Mathf.Clamp01(vol);
            _bgmEnabled = _bgmVolume > 0.001f;
            SaveAudioSettings();
            ApplyBgmState();
        }

        public static void SetSfxVolume(float vol)
        {
            _sfxVolume = Mathf.Clamp01(vol);
            _sfxEnabled = _sfxVolume > 0.001f;
            SaveAudioSettings();
        }

        public static void SetBgmEnabled(bool enabled)
        {
            _bgmEnabled = enabled;
            if (enabled && _bgmVolume <= 0.001f) _bgmVolume = 0.7f;
            SaveAudioSettings();
            ApplyBgmState();
        }

        public static void SetSfxEnabled(bool enabled)
        {
            _sfxEnabled = enabled;
            if (enabled && _sfxVolume <= 0.001f) _sfxVolume = 1.0f;
            SaveAudioSettings();
        }

        public static void SetHapticEnabled(bool enabled)
        {
            _hapticEnabled = enabled;
            SaveAudioSettings();
        }

        public static void SetAdMuted(bool muted)
        {
            _adMuted = muted;
            ApplyBgmState();
            if (muted && _stingSource != null && _stingSource.isPlaying) _stingSource.Stop();
        }

        public static void PlayMainBgm()
        {
            _bossPhaseEscalated = false;
            if (_bgmSource != null) _bgmSource.pitch = 1.0f;
            PlayBgm(MainBgmPath, MainBgmBaseVol);
        }

        public static void PlayGachaBgm()
        {
            _bossPhaseEscalated = false;
            if (_bgmSource != null) _bgmSource.pitch = 1.0f;
            PlayBgm(GachaBgmPath, GachaBgmBaseVol);
        }

        public static void PlayBattleBgm(bool isBoss)
        {
            _bossPhaseEscalated = false;
            if (_bgmSource != null) _bgmSource.pitch = 1.0f;
            PlayBgm(
                isBoss ? BossBgmPath : BattleBgmPath,
                isBoss ? BossBgmBaseVol : BattleBgmBaseVol);
        }

        /// <summary>Boss 二阶段狂暴动态音轨升级（切换/强化 Boss BGM 能量并略微提速至 1.075× 紧张态）。</summary>
        public static void SetBossPhaseEscalation(bool active)
        {
            _bossPhaseEscalated = active;
            if (active && _currentBgmPath != BossBgmPath)
            {
                PlayBgm(BossBgmPath, BossBgmBaseVol);
            }
            if (_bgmSource != null)
            {
                _bgmSource.pitch = active ? 1.075f : 1.0f;
            }
            ApplyBgmState();
        }

        /// <summary>首领 50% 锁血二阶段破盾瞬间高潮转场（0.38s 呼吸抽空 + 相变碎盾 + 狂暴战鼓 + BGM 升温）。</summary>
        public static void PlayBossPhaseBreakClimax()
        {
            DuckBgm(0.18f, 0.38f);
            PlaySfxEx("phase_shift", 0.96f, 0.92f);
            PlayDelayedSfx("gate_broken", 0.14f, 0.88f, 1.06f);
            PlayDelayedSfx("boss", 0.30f, 0.92f, 1.08f);
            SetBossPhaseEscalation(true);
        }

        public static void PlayBgm(string path, float baseVol = MainBgmBaseVol)
        {
            if (string.IsNullOrEmpty(path)) return;
            _trackBaseVol = Mathf.Clamp01(baseVol);
            bool sameTrack = _currentBgmPath == path;
            _currentBgmPath = path;

#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            try
            {
                if (_wxBgm == null)
                {
                    _wxBgm = WeChatWASM.WX.CreateInnerAudioContext(new WeChatWASM.InnerAudioContextParam
                    {
                        loop = true,
                        autoplay = false,
                    });
                }
                if (!sameTrack)
                {
                    _wxBgm.Stop();
                    _wxBgm.loop = true;
                    _wxBgm.src = AssetLoader.GetCdnUrl(path);
                }
                _wxBgm.volume = EffectiveBgmVolume;
                if (BgmEnabled && !_adMuted) _wxBgm.Play();
                else _wxBgm.Pause();
                return;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Audio] WXInnerAudioContext BGM fallback: {ex.Message}");
            }
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                PetTowerHost_BgmPlay(AssetLoader.GetCdnUrl(path), EffectiveBgmVolume, (BgmEnabled && !_adMuted) ? 1 : 0);
                return;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Audio] HostInnerAudio BGM fallback: {ex.Message}");
            }
#endif

            if (_bgmSource == null) return;
            if (sameTrack && _bgmSource.isPlaying)
            {
                ApplyBgmState();
                return;
            }

            var syncClip = AssetLoader.LoadAudioSync(path);
            if (syncClip != null)
            {
                StartUnityBgmClip(syncClip);
                return;
            }

            // 非微信 WebGL / 移动端：异步从 CDN 下载并播放
            string requestedPath = path;
            AssetLoader.LoadAudioAsync(path, clip =>
            {
                if (clip != null && _currentBgmPath == requestedPath && _bgmSource != null)
                {
                    StartUnityBgmClip(clip);
                }
            });
        }

        private static void StartUnityBgmClip(AudioClip clip)
        {
            if (_bgmSource == null || clip == null) return;
            _bgmSource.clip = clip;
            _bgmSource.mute = !(BgmEnabled && !_adMuted);
            _bgmSource.pitch = _bossPhaseEscalated ? 1.075f : 1.0f;
            _bgmSource.volume = EffectiveBgmVolume;
            if (BgmEnabled && !_adMuted) _bgmSource.Play();
        }

        public static void PauseBgm()
        {
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            try { _wxBgm?.Pause(); } catch { /* ignore */ }
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try { PetTowerHost_BgmPause(); } catch { /* ignore */ }
#endif
            if (_bgmSource != null && _bgmSource.isPlaying) _bgmSource.Pause();
        }

        public static void ResumeBgm()
        {
            if (!BgmEnabled || _adMuted) return;
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            if (_wxBgm != null && !string.IsNullOrEmpty(_currentBgmPath))
            {
                try { _wxBgm.volume = EffectiveBgmVolume; _wxBgm.Play(); } catch { /* ignore */ }
                return;
            }
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            if (!string.IsNullOrEmpty(_currentBgmPath))
            {
                try { PetTowerHost_BgmResume(EffectiveBgmVolume); } catch { /* ignore */ }
                return;
            }
#endif
            if (_bgmSource != null && _bgmSource.clip != null && !_bgmSource.isPlaying)
            {
                _bgmSource.volume = EffectiveBgmVolume;
                _bgmSource.UnPause();
                if (!_bgmSource.isPlaying) _bgmSource.Play();
            }
        }

        public static void DuckBgm(float factor, float durationSec)
        {
            if (!BgmEnabled || _adMuted) return;
            if (_duckRoutine != null) GameCoroutineRunner.Stop(_duckRoutine);
            _duckRoutine = GameCoroutineRunner.Run(DuckBgmRoutine(Mathf.Clamp(factor, 0.05f, 1f), Mathf.Max(0.08f, durationSec)));
        }

        public static void UnduckBgm()
        {
            if (_duckRoutine != null)
            {
                GameCoroutineRunner.Stop(_duckRoutine);
                _duckRoutine = null;
            }
            _duckFactor = 1.0f;
            ApplyBgmState();
        }

        /// <summary>离场结算页立即掐断 8.5s victory / 2.8s gameover 并恢复 BGM（对齐 SfxManager.ts:397-401）。</summary>
        public static void StopSettlementSting()
        {
            _bossPhaseEscalated = false;
            if (_bgmSource != null) _bgmSource.pitch = 1.0f;
            if (_stingSource != null && _stingSource.isPlaying)
            {
                _stingSource.Stop();
            }
            UnduckBgm();
        }

        private static IEnumerator DuckBgmRoutine(float factor, float durationSec)
        {
            _duckFactor = factor;
            ApplyBgmVolumeOnly();
            yield return new WaitForSecondsRealtime(durationSec);
            float t = 0f;
            float start = _duckFactor;
            while (t < 0.25f)
            {
                t += Time.unscaledDeltaTime;
                _duckFactor = Mathf.Lerp(start, 1.0f, Mathf.Clamp01(t / 0.25f));
                ApplyBgmVolumeOnly();
                yield return null;
            }
            _duckFactor = 1.0f;
            ApplyBgmVolumeOnly();
            _duckRoutine = null;
        }

        public static void PlaySfx(string shortName, float volumeScale = 1f) => PlaySfxEx(shortName, volumeScale, 1f);

        public static void PlaySfxEx(string shortName, float volumeScale, float pitch)
        {
            if (_sfxPool == null || !SfxEnabled || _adMuted || string.IsNullOrEmpty(shortName)) return;
            string path = shortName.Contains("/")
                ? shortName
                : $"subpackages/pkg-audio/audio/{shortName}.mp3";
            var clip = AssetLoader.LoadAudioSync(path);
            if (clip == null) return;

            AudioSource chosen = null;
            for (int i = 0; i < _sfxPool.Length; i++)
            {
                var cand = _sfxPool[(_sfxCursor + i) % _sfxPool.Length];
                if (!cand.isPlaying)
                {
                    chosen = cand;
                    _sfxCursor = (_sfxCursor + i + 1) % _sfxPool.Length;
                    break;
                }
            }
            if (chosen == null)
            {
                chosen = _sfxPool[_sfxCursor];
                _sfxCursor = (_sfxCursor + 1) % _sfxPool.Length;
            }
            chosen.pitch = Mathf.Clamp(pitch, 0.5f, 2.0f);
            chosen.volume = Mathf.Clamp01(volumeScale * _sfxVolume);
            chosen.clip = clip;
            chosen.Play();
        }

        public static void PlayDelayedSfx(string shortName, float delaySec, float volumeScale, float pitch = 1f)
        {
            if (!SfxEnabled || _adMuted) return;
            GameCoroutineRunner.Run(DelayedSfxRoutine(shortName, delaySec, volumeScale, pitch));
        }

        // ════════════ 独立中文语音声道（十大 UR 战吼 & 高连播报员；防重叠打断、缺包零报错优雅回退） ════════════

        private static readonly Dictionary<string, string> UrBattleCryMap = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["pet_002"] = "剑光破界，万盾俱碎！",
            ["pet_006"] = "玄冰苍岚，冻结万界！",
            ["pet_008"] = "焚天业火，轮转不息！",
            ["pet_013"] = "雷纹九宫，必中天罚！",
            ["pet_018"] = "时空定格，随我布阵！",
            ["pet_022"] = "归墟六合，沧溟归位！",
            ["pet_026"] = "天魔觉醒，陨星降世！",
            ["pet_030"] = "裂隙晶壁，万劫不破！",
            ["pet_058"] = "建木通天，万象净化！",
            ["pet_100"] = "后土双阵，山岳倾天！",
        };

        /// <summary>返回旗舰 UR 专属中文战吼台词（同步展示于 0.8s 全屏大招特写与语音触发）。</summary>
        public static string UrBattleCryOf(string petId)
        {
            if (string.IsNullOrEmpty(petId)) return null;
            return UrBattleCryMap.TryGetValue(petId, out string line) ? line : null;
        }

        /// <summary>独立语音声道播放（自动打断前一条未播完语音，避免多人连招语音堆叠噪杂）。</summary>
        public static bool PlayVoice(string clipKey, float volumeScale = 1.0f)
        {
            if (_voiceSource == null || !SfxEnabled || _adMuted || string.IsNullOrEmpty(clipKey)) return false;
            string path = clipKey.Contains("/")
                ? clipKey
                : $"subpackages/pkg-audio/audio/voice/{clipKey}.mp3";
            var clip = AssetLoader.LoadAudioSync(path);
            if (clip == null) return false;
            _voiceSource.Stop();
            _voiceSource.clip = clip;
            _voiceSource.volume = Mathf.Clamp01(volumeScale * _sfxVolume);
            _voiceSource.pitch = 1.0f;
            _voiceSource.Play();
            return true;
        }

        public static bool PlayUrSkillVoice(string petId)
        {
            if (string.IsNullOrEmpty(petId)) return false;
            return PlayVoice($"vo_ur_{petId}", 0.96f);
        }

        public static bool PlayComboAnnouncerVoice(int combo)
        {
            if (combo >= 10) return PlayVoice("vo_combo_10", 1.0f);
            if (combo >= 7) return PlayVoice("vo_combo_7", 0.94f);
            return false;
        }

        private static IEnumerator DelayedSfxRoutine(string shortName, float delaySec, float vol, float pitch)
        {
            yield return new WaitForSeconds(delaySec);
            PlaySfxEx(shortName, vol, pitch);
        }

        // ════════════ 1:1 战斗与局外语义音效方法（v2.5.0 全游国风仙侠定制音效体系） ════════════

        private static readonly float[] LevelUpStreakPitch =
        {
            1.00f, 1.059f, 1.122f, 1.189f, 1.260f, 1.335f, 1.414f, 1.498f,
        };

        public static void PlayUiClick(float vol = 0.78f) => PlaySfxEx("ui_click", vol, 1.0f);
        public static void PlayUiBack(float vol = 0.78f) => PlaySfxEx("ui_back", vol, 1.0f);
        public static void PlayUiTab() => PlaySfxEx("ui_tab", 0.74f, 1.0f);
        public static void PlayErrorDenied() => PlaySfxEx("error_denied", 0.76f, 1.0f);
        public static void PlaySceneTransition() => PlaySfxEx("scene_transition", 0.65f, 1.0f);
        public static void PlayTeamEquip() => PlaySfxEx("team_equip", 0.82f, 1.0f);

        public static void PlayRewardGet() => PlaySfxEx("reward_get", 0.88f, 1.0f);
        public static void PlayChestOpen() => PlaySfxEx("chest_open", 0.90f, 1.0f);
        public static void PlayShopPurchase() => PlaySfxEx("shop_purchase", 0.86f, 1.0f);

        /// <summary>灵宠升级清脆五声玉磬音；连续快点/长按时沿音阶逐级扬升，丝滑爽感不刺耳。</summary>
        public static void PlayPetLevelUp(int streak = 0)
        {
            int idx = Mathf.Clamp(streak, 0, LevelUpStreakPitch.Length - 1);
            PlaySfxEx("pet_levelup", 0.86f, LevelUpStreakPitch[idx]);
        }

        public static void PlayPetStarUp()
        {
            DuckBgm(0.32f, 1.4f);
            PlaySfxEx("pet_starup", 0.94f, 1.0f);
        }

        // ── 抽卡召唤五幕仪式专属分层音效 ──
        public static void PlayGachaCharge() => PlaySfxEx("gacha_charge", 0.84f, 1.0f);
        public static void PlayGachaCrack(float pitch = 1.0f) => PlaySfxEx("gacha_crack", 0.88f, pitch);

        public static void PlayGachaFakeoutBreak()
        {
            DuckBgm(0.16f, 1.3f);
            PlaySfxEx("gacha_fakeout_break", 0.96f, 1.0f);
        }

        public static void PlayGachaEruption(int maxRarity)
        {
            DuckBgm(maxRarity >= 3 ? 0.18f : 0.35f, maxRarity >= 3 ? 1.8f : 0.9f);
            PlaySfxEx("gacha_draw", maxRarity >= 3 ? 0.95f : 0.84f, maxRarity >= 4 ? 1.08f : 1.0f);
        }

        public static void PlayGachaCardFlip(int index = 0, int rarity = 1, bool willSpotlight = false)
        {
            float basePitch = 0.96f + Mathf.Clamp(index, 0, 9) * 0.025f;
            PlaySfxEx("gacha_card_flip", rarity >= 3 ? 0.90f : 0.78f, basePitch);
            if (willSpotlight) return; // 全屏特写紧随其后播完整高品庆典音，避免双轨打架
            if (rarity == 2) PlayDelayedSfx("gacha_reveal_sr", 0.04f, 0.62f, 1.02f);
            else if (rarity == 3) PlayDelayedSfx("gacha_reveal_rare", 0.04f, 0.78f, 1.0f);
            else if (rarity >= 4) PlayDelayedSfx("gacha_reveal_ur", 0.04f, 0.88f, 1.0f);
        }

        public static void PlayGachaRevealTier(int rarity)
        {
            if (rarity >= 4)
            {
                DuckBgm(0.12f, 2.8f);
                PlaySfxEx("gacha_reveal_ur", 0.96f, 1.0f);
            }
            else if (rarity == 3)
            {
                DuckBgm(0.18f, 2.2f);
                PlaySfxEx("gacha_reveal_rare", 0.94f, 1.0f);
            }
            else if (rarity == 2)
            {
                DuckBgm(0.45f, 1.1f);
                PlaySfxEx("gacha_reveal_sr", 0.86f, 1.0f);
            }
            else
            {
                PlaySfxEx("reward", 0.76f, 1.05f);
            }
        }

        public static void PlayGateBroken() => PlaySfxEx("gate_broken", 0.88f, 1.0f);

        public static void PlayPickUp() => PlaySfxEx("orb_pickup", 0.76f, 1.04f);

        public static void PlaySwap()
        {
            if (!SfxEnabled || _adMuted) return;
            float now = Time.unscaledTime;
            if (now - _lastSwapAt < 0.08f) return;
            _lastSwapAt = now;
            PlaySfxEx("rolling", 0.55f, 1.30f);
        }

        public static void PlayDragEnd() => PlaySfxEx("orb_drop", 0.72f, 1.0f);

        public static void PlayComboSfx(int combo) => PlayComboHit(combo);

        public static float ComputeComboPitch(int comboNum)
        {
            if (comboNum <= 12) return 1.0f;
            return Mathf.Min(1.30f, 1.0f + (comboNum - 12) * 0.045f);
        }

        public static void PlayComboHit(int comboNum)
        {
            if (!SfxEnabled || _adMuted) return;
            int idx = Mathf.Clamp(comboNum, 1, 12);
            float vol = Mathf.Min(1.0f, 0.88f + comboNum * 0.015f);
            float pitch = ComputeComboPitch(comboNum);
            PlaySfxEx($"combo_c{idx}", vol, pitch);

            if (comboNum >= 9)
            {
                PlaySfxEx("attack_crit", 0.42f, Mathf.Min(1.18f, pitch));
                PlaySfxEx("levelup", 0.36f, 1.32f);
            }
            else if (comboNum >= 6)
            {
                PlaySfxEx("attack", 0.36f, 0.95f);
            }
            else if (comboNum >= 3)
            {
                PlaySfxEx("eliminate", 0.26f, 1.2f);
            }
        }

        /// <summary>首领开场先制低频号角（降调重低音 + 相位切入 + 短暂 BGM 闪避，营造顶级 Boss 压迫感）。</summary>
        public static void PlayBossPreemptiveHorn()
        {
            if (!SfxEnabled || _adMuted) return;
            DuckBgm(0.18f, 0.78f);
            PlaySfxEx("boss", 0.86f, 0.86f);
            PlayDelayedSfx("phase_shift", 0.08f, 0.68f, 0.94f);
        }

        /// <summary>10 连+ 天元破界 / 首领终结绝杀多轨母带音效（破界爆裂 + 高阶连击升调 + 暴击重锤）。</summary>
        public static void PlayZenithFinisherSfx(int combo, bool isBossKill)
        {
            if (!SfxEnabled || _adMuted) return;
            DuckBgm(0.12f, 1.05f);
            PlaySfxEx("gacha_fakeout_break", 0.88f, isBossKill ? 0.96f : 1.04f);
            PlayDelayedSfx("combo_c12", 0.05f, 0.72f, ComputeComboPitch(Math.Max(12, combo)));
            PlayDelayedSfx("attack_crit", 0.11f, 0.84f, 0.94f);
            if (isBossKill)
            {
                PlayDelayedSfx("boss", 0.16f, 0.62f, 0.88f);
            }
        }

        public static void PlayEliminate(int count)
        {
            if (!SfxEnabled || _adMuted) return;
            if (count >= 5)
            {
                PlaySfxEx("eliminate", 0.76f, 1.15f);
                PlaySfxEx("skill", 0.32f, 0.92f);
                PlayDelayedSfx("combo", 0.03f, 0.30f, 1.25f);
            }
            else if (count == 4)
            {
                PlaySfxEx("eliminate", 0.62f, 1.08f);
                PlaySfxEx("combo", 0.24f, 1.15f);
            }
            else
            {
                PlaySfxEx("eliminate", 0.48f, 1.0f);
            }
        }

        public static void PlayComboMilestone(int comboNum, int tier)
        {
            if (!SfxEnabled || _adMuted) return;
            DuckBgm(tier >= 3 ? 0.10f : 0.16f, 0.7f + tier * 0.22f);
            float gap = (90f + tier * 24f) / 1000f;

            if (tier <= 2)
            {
                PlaySfxEx("levelup_sol", 0.92f, 1.0f);
                PlayDelayedSfx("combo_si", gap, 0.75f, 1.0f);
                PlayDelayedSfx("eliminate_do", gap, 0.60f, 1.0f);
            }
            else if (tier <= 4)
            {
                PlaySfxEx("skill", 0.78f, 0.94f);
                PlaySfxEx("levelup_sol", 0.50f, 1.0f);
                PlayDelayedSfx("combo_c10", gap, 0.60f, 1.0f);
                PlayDelayedSfx("attack_crit", gap, 0.55f, 0.96f);
                PlayDelayedSfx("boss", gap * 2f, 0.46f, 1.0f);
            }
            else
            {
                PlaySfxEx("boss", 0.72f, 1.0f);
                PlaySfxEx("skill", 0.52f, 0.80f);
                PlayDelayedSfx("combo_c12", gap, 0.62f, 1.0f);
                PlayDelayedSfx("attack_crit", gap, 0.62f, 0.94f);
                PlayDelayedSfx("gacha_reveal_rare", gap * 2f, 0.58f, 1.05f);
            }
        }

        private static readonly System.Random _pitchRng = new System.Random();
        private static float NextPitch(float min, float max) => min + (float)_pitchRng.NextDouble() * (max - min);

        public static void PlayAttack()
        {
            PlaySfxEx("attack", 0.72f, NextPitch(0.96f, 1.06f));
        }

        public static void PlayAttackCrit()
        {
            PlaySfxEx("attack_crit", 0.88f, NextPitch(0.98f, 1.06f));
            PlayDelayedSfx("combo", 0.04f, 0.34f, 1.25f);
        }

        public static void PlayPetDmgHit(bool isCrit)
        {
            if (isCrit)
            {
                PlaySfxEx("attack_crit", 0.78f, 1.05f);
                PlaySfxEx("levelup", 0.28f, 1.25f);
            }
            else
            {
                PlaySfxEx("attack", 0.62f, NextPitch(0.95f, 1.08f));
                PlaySfxEx("eliminate", 0.22f, 1.35f);
            }
        }

        public static void PlayEnemyAttack(float dmgRatio)
        {
            float vol = Mathf.Min(0.76f, 0.56f + dmgRatio * 0.18f);
            DuckBgm(0.14f, 0.16f);
            PlaySfxEx("enemy_attack", vol, 1.0f);
        }

        public static void PlayHeal() => PlaySfxEx("heal_chime", 0.80f, 1.0f);
        public static void PlaySkill() => PlaySfxEx("skill", 0.72f, 1.0f);

        public static void PlayPetSkill()
        {
            DuckBgm(0.24f, 0.75f);
            PlaySfxEx("pet_skill", 0.82f, 1.0f);
        }

        public static void PlaySkillImpact(bool heavy)
        {
            PlaySfxEx("skill", heavy ? 0.88f : 0.64f, heavy ? 0.82f : 1.02f);
            if (!heavy) return;
            PlaySfxEx("attack_crit", 0.62f, 0.86f);
            PlayDelayedSfx("levelup", 0.06f, 0.36f, 1.22f);
        }

        public static void PlaySkillMultiHit(int index, int total)
        {
            bool last = index >= total - 1;
            float pitch = ComboPitchScale[Mathf.Clamp(index, 0, ComboPitchScale.Length - 1)];
            PlaySfxEx(last ? "attack_crit" : "attack", last ? 0.76f : 0.54f, Mathf.Min(1.55f, pitch));
            if (last) PlaySfxEx("skill", 0.64f, 0.92f);
        }

        public static void PlaySkillBuff()
        {
            PlaySfxEx("buff_cast", 0.78f, 1.0f);
        }

        public static void PlaySkillBoardWave()
        {
            PlaySfxEx("rolling", 0.66f, 1.15f);
            PlaySfxEx("eliminate", 0.38f, 1.32f);
        }

        public static void PlayNextFloor()
        {
            PlaySfxEx("scene_transition", 0.72f, 1.08f);
            PlayDelayedSfx("levelup", 0.06f, 0.52f, 1.16f);
        }

        public static void PlayVictorySting()
        {
            DuckBgm(0.12f, 4.2f);
            PlayStingClip("subpackages/pkg-audio/audio/victory.mp3", 0.94f);
        }

        public static void PlayGameOverSting()
        {
            DuckBgm(0.10f, 2.6f);
            PlayStingClip("subpackages/pkg-audio/audio/gameover.mp3", 0.92f);
        }

        private static float _lastPetVoiceAt = -10f;
        private static readonly float[] BoardStepPentatonic =
        {
            0.94f, 1.00f, 1.06f, 1.12f, 1.19f, 1.26f, 1.335f, 1.414f, 1.498f,
        };

        /// <summary>智龙迷城级转珠滑格五声音阶玉声（每经过一格微抬半音，清脆零滞后）。</summary>
        public static void PlayBoardStepSwap(int stepCount)
        {
            if (!SfxEnabled || _adMuted) return;
            float now = Time.realtimeSinceStartup;
            if (now - _lastSwapAt < 0.036f) return;
            _lastSwapAt = now;
            int idx = Mathf.Clamp(stepCount, 0, BoardStepPentatonic.Length - 1);
            PlaySfxEx("orb_pickup", 0.56f, BoardStepPentatonic[idx]);
        }

        /// <summary>小灵新手欢迎与引导语音（附带全程平滑 BGM 深度闪避，绝不在播音中途回弹背景音）。</summary>
        public static void PlayMascotWelcomeVoice()
        {
            PlayVoiceClip(PetVoiceCatalog.MascotWelcomeClip, 1.0f, 1.0f, duckDuration: 5.5f, minInterval: 1.5f, duckFactor: 0.16f);
        }

        /// <summary>播放指定灵宠的分级配音（化形 UR 双层声优演艺 / 全百宠 12 族有机灵兽原声鸣叫），自动执行全程 BGM 闪避与防叠加限流。</summary>
        public static void PlayPetVoice(string petId, string petName, string element, PetVoiceContext context, float volScale = 1.0f)
        {
            if (!SfxEnabled || _adMuted) return;
            string clipName = PetVoiceCatalog.ResolveClip(petId, petName, element, context, out float pitch, out bool isVoiceLine);
            float duckSec = isVoiceLine ? 2.8f : (context == PetVoiceContext.BattleUltimate ? 1.5f : 0.95f);
            float duckFactor = isVoiceLine ? 0.18f : 0.30f;
            float minGap = context == PetVoiceContext.BattleUltimate || context == PetVoiceContext.GachaReveal ? 0.15f : 0.45f;
            float vol = isVoiceLine ? volScale : Mathf.Min(volScale, context == PetVoiceContext.TeamEquip ? 0.78f : 0.90f);
            PlayVoiceClip(clipName, vol, pitch, duckSec, minGap, duckFactor);
        }

        private static void PlayVoiceClip(string clipName, float volScale, float pitch, float duckDuration, float minInterval, float duckFactor = 0.20f)
        {
            if (!SfxEnabled || _adMuted || string.IsNullOrEmpty(clipName)) return;
            float now = Time.realtimeSinceStartup;
            if (now - _lastPetVoiceAt < minInterval) return;
            _lastPetVoiceAt = now;

            string path = clipName.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)
                ? clipName
                : $"subpackages/pkg-audio/audio/{clipName}.mp3";
            var clip = AssetLoader.LoadAudioSync(path);
            if (clip == null) return;

            if (duckDuration > 0.2f)
            {
                // 按真实语音时长全程托底闪避（至少覆盖 clip.length + 0.25s），避免 5s 欢迎语音说到一半被 BGM 盖过
                float holdSec = Mathf.Max(duckDuration, clip.length + 0.25f);
                DuckBgm(duckFactor, holdSec);
            }
            if (_voiceSource != null)
            {
                _voiceSource.Stop();
                _voiceSource.clip = clip;
                _voiceSource.pitch = Mathf.Clamp(pitch, 0.75f, 1.35f);
                _voiceSource.volume = Mathf.Clamp01(volScale * _sfxVolume);
                _voiceSource.Play();
            }
            else
            {
                PlaySfxEx(path, volScale, pitch);
            }
        }

        private static void PlayStingClip(string path, float volScale)
        {
            if (!SfxEnabled || _adMuted) return;
            var clip = AssetLoader.LoadAudioSync(path);
            if (clip == null) return;
            if (_stingSource != null)
            {
                _stingSource.Stop();
                _stingSource.clip = clip;
                _stingSource.pitch = 1f;
                _stingSource.volume = Mathf.Clamp01(volScale * _sfxVolume);
                _stingSource.Play();
            }
            else
            {
                PlaySfxEx(path, volScale, 1f);
            }
        }

        private static void ApplyBgmVolumeOnly()
        {
            float v = EffectiveBgmVolume;
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            if (_wxBgm != null) { try { _wxBgm.volume = v; } catch { /* ignore */ } }
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try { PetTowerHost_BgmSetVolume(v); } catch { /* ignore */ }
#endif
            if (_bgmSource != null) _bgmSource.volume = v;
        }

        private static void ApplyBgmState()
        {
            bool shouldPlay = BgmEnabled && !_adMuted;
            float v = EffectiveBgmVolume;
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            if (_wxBgm != null && !string.IsNullOrEmpty(_currentBgmPath))
            {
                try
                {
                    _wxBgm.volume = v;
                    if (shouldPlay) _wxBgm.Play();
                    else _wxBgm.Pause();
                }
                catch { /* ignore */ }
                return;
            }
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            if (!string.IsNullOrEmpty(_currentBgmPath))
            {
                try
                {
                    if (shouldPlay) PetTowerHost_BgmResume(v);
                    else PetTowerHost_BgmPause();
                }
                catch { /* ignore */ }
                return;
            }
#endif
            if (_bgmSource == null) return;
            _bgmSource.mute = !shouldPlay;
            _bgmSource.volume = v;
            if (shouldPlay && _bgmSource.clip != null && !_bgmSource.isPlaying)
            {
                _bgmSource.Play();
            }
        }
    }
}
