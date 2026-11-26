using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.V5.Life
{
    [Serializable]
    public struct EffectVolumeParamsV5
    {
        public float bloom;
        public float chromaticAberration;
        public float vignette;
        public float saturation;
        public float hueShift;
        public float lensDistortion;
    }

    [Serializable]
    public class SelfUseEffectDefV5
    {
        public string id;
        public string nameKey;
        public string descKey;
        public string polarity;
        public float durationSeconds = 120f;
        public Dictionary<string, float> statModifiers = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        public EffectVolumeParamsV5 volumeParams;
        public float audioLowPassHz = 18000f;
        public float audioReverbMix;
        public float npcSuspicionDelta;
    }

    [Serializable]
    public class ActiveSelfUseEffectV5
    {
        public string effectId;
        public SelfUseEffectDefV5 definition;
        public float remainingSeconds;
        public float totalDurationSeconds;
    }

    /// <summary>
    /// Manages all 16 fictional self-use effects loaded from effects_use.json:
    /// - Caps concurrent active effects at 3 (MaxConcurrentEffects == 3).
    /// - Smoothly blends URP Volume intensity (CurrentVolumeWeight) up on activation and back to 0f on expiry (never stuck).
    /// - Tracks rapid doses; >= 4 rapid doses triggers hospital admission (OverdoseHospitalAdmissions++, deducts fee).
    /// </summary>
    public class SelfUseEffectsSystem : MonoBehaviour
    {
        public const int DefaultMaxConcurrentEffects = 3;
        public const int DefaultOverdoseDoseThreshold = 4;
        public const float DefaultHospitalFee = 1200f;

        [Header("Configuration")]
        public ulong ownerClientId;
        public ServerAuthorityBus authorityBusOverride;
        public bool autoTickInUpdate = true;
        public bool disableSensitiveVisualEffects;
        public float rapidDoseWindowSeconds = 180f;

        private readonly Dictionary<string, SelfUseEffectDefV5> _definitions =
            new Dictionary<string, SelfUseEffectDefV5>(StringComparer.OrdinalIgnoreCase);
        private readonly List<ActiveSelfUseEffectV5> _activeEffects = new List<ActiveSelfUseEffectV5>();
        private readonly List<float> _recentDoseTimestamps = new List<float>();

        private float _simulatedClockSeconds;
        private bool _loaded;

        public int MaxConcurrentEffects { get; private set; } = DefaultMaxConcurrentEffects;
        public int OverdoseDoseThreshold { get; private set; } = DefaultOverdoseDoseThreshold;
        public float HospitalFee { get; private set; } = DefaultHospitalFee;
        public string HospitalDistrictId { get; private set; } = "university_hospital";
        public bool ClearsEffectsOnWake { get; private set; } = true;
        public float VolumeFadeInSeconds { get; private set; } = 0.8f;
        public float VolumeFadeOutSeconds { get; private set; } = 1.1f;
        public float SafeMaxChromaticAberration { get; private set; } = 0.05f;
        public float SafeMaxLensDistortion { get; private set; } = 0.02f;

        public int LoadedEffectCount => _definitions.Count;
        public IReadOnlyList<ActiveSelfUseEffectV5> ActiveEffects => _activeEffects;
        public int ActiveEffectCount => _activeEffects.Count;
        public int RapidDoseCount => _recentDoseTimestamps.Count;
        public float CurrentVolumeWeight { get; private set; }
        public EffectVolumeParamsV5 BlendedVolumeParams { get; private set; }
        public int OverdoseHospitalAdmissions { get; private set; }
        public float LastHospitalFeeCharged { get; private set; }

        public event Action<SelfUseEffectDefV5> OnEffectApplied;
        public event Action<string> OnEffectExpired;
        public event Action<int, float, string> OnOverdoseHospitalAdmission;

        private ServerAuthorityBus Bus => authorityBusOverride != null ? authorityBusOverride : ServerAuthorityBus.Instance;

        private void Awake()
        {
            EnsureLoaded();
        }

        private void Update()
        {
            if (autoTickInUpdate)
                Tick(Time.deltaTime);
        }

        public void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            ReloadFromJson();
        }

        public bool ReloadFromJson()
        {
            _definitions.Clear();
            string json = ScheduleIDataLocator.ReadDataText("effects_use.json");
            if (string.IsNullOrEmpty(json))
                return false;

            var root = SimpleJson.DeserializeObject(json);
            if (root == null) return false;

            MaxConcurrentEffects = Mathf.Max(1, SimpleJson.GetInt(root, "maxConcurrentEffects", DefaultMaxConcurrentEffects));

            if (root.TryGetValue("volumeBlendSeconds", out var blendObj) && blendObj is Dictionary<string, object> blendDict)
            {
                VolumeFadeInSeconds = Mathf.Max(0.05f, SimpleJson.GetFloat(blendDict, "fadeIn", 0.8f));
                VolumeFadeOutSeconds = Mathf.Max(0.05f, SimpleJson.GetFloat(blendDict, "fadeOut", 1.1f));
            }

            if (root.TryGetValue("overdoseRule", out var odObj) && odObj is Dictionary<string, object> odDict)
            {
                OverdoseDoseThreshold = Mathf.Max(2, SimpleJson.GetInt(odDict, "concurrentOrDoseThreshold", DefaultOverdoseDoseThreshold));
                HospitalFee = Mathf.Max(0f, SimpleJson.GetFloat(odDict, "hospitalFee", DefaultHospitalFee));
                HospitalDistrictId = SimpleJson.GetString(odDict, "hospitalDistrictId", "university_hospital");
                ClearsEffectsOnWake = SimpleJson.GetBool(odDict, "clearsEffectsOnWake", true);
            }

            if (root.TryGetValue("accessibility", out var accObj) && accObj is Dictionary<string, object> accDict)
            {
                SafeMaxChromaticAberration = SimpleJson.GetFloat(accDict, "safeMaxChromaticAberration", 0.05f);
                SafeMaxLensDistortion = SimpleJson.GetFloat(accDict, "safeMaxLensDistortion", 0.02f);
            }

            if (root.TryGetValue("effects", out var effObj) && effObj is List<object> effList)
            {
                for (int i = 0; i < effList.Count; i++)
                {
                    if (!(effList[i] is Dictionary<string, object> ed)) continue;
                    var def = ParseEffect(ed);
                    if (!string.IsNullOrEmpty(def.id))
                        _definitions[def.id] = def;
                }
            }

            return _definitions.Count > 0;
        }

        public SelfUseEffectDefV5 GetEffectDefinition(string effectId)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(effectId)) return null;
            return _definitions.TryGetValue(effectId, out var def) ? def : null;
        }

        public IReadOnlyCollection<SelfUseEffectDefV5> GetAllEffectDefinitions()
        {
            EnsureLoaded();
            return _definitions.Values;
        }

        /// <summary>
        /// Applies a self-use effect by ID.
        /// - Records a rapid dose timestamp; reaching >= 4 rapid doses triggers hospital admission.
        /// - Strictly caps concurrent active effects at MaxConcurrentEffects (3).
        /// </summary>
        public bool TryApplyEffect(string effectId, float durationOverrideSeconds = -1f)
        {
            EnsureLoaded();
            var def = GetEffectDefinition(effectId);
            if (def == null)
                return false;

            PruneOldDoseTimestamps();
            _recentDoseTimestamps.Add(_simulatedClockSeconds);

            if (_recentDoseTimestamps.Count >= OverdoseDoseThreshold)
            {
                TriggerOverdoseHospitalAdmission();
                return false;
            }

            float duration = durationOverrideSeconds > 0f ? durationOverrideSeconds : Mathf.Max(1f, def.durationSeconds);

            // Refresh duration if already active.
            for (int i = 0; i < _activeEffects.Count; i++)
            {
                if (string.Equals(_activeEffects[i].effectId, def.id, StringComparison.OrdinalIgnoreCase))
                {
                    _activeEffects[i].remainingSeconds = duration;
                    _activeEffects[i].totalDurationSeconds = duration;
                    RecalculateBlendedVolumeParams();
                    OnEffectApplied?.Invoke(def);
                    return true;
                }
            }

            // Enforce strict concurrent cap (<= 3).
            if (_activeEffects.Count >= MaxConcurrentEffects)
            {
                string removedId = _activeEffects[0].effectId;
                _activeEffects.RemoveAt(0);
                OnEffectExpired?.Invoke(removedId);
            }

            _activeEffects.Add(new ActiveSelfUseEffectV5
            {
                effectId = def.id,
                definition = def,
                remainingSeconds = duration,
                totalDurationSeconds = duration
            });

            RecalculateBlendedVolumeParams();
            OnEffectApplied?.Invoke(def);
            return true;
        }

        /// <summary>
        /// Advances effect timers and smoothly blends CurrentVolumeWeight toward 1f when active
        /// or back to 0f when all effects expire (never stuck).
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f) return;

            _simulatedClockSeconds += deltaTime;
            PruneOldDoseTimestamps();

            bool expiredAny = false;
            for (int i = _activeEffects.Count - 1; i >= 0; i--)
            {
                _activeEffects[i].remainingSeconds -= deltaTime;
                if (_activeEffects[i].remainingSeconds <= 0f)
                {
                    string expiredId = _activeEffects[i].effectId;
                    _activeEffects.RemoveAt(i);
                    expiredAny = true;
                    OnEffectExpired?.Invoke(expiredId);
                }
            }

            if (expiredAny)
                RecalculateBlendedVolumeParams();

            float targetWeight = _activeEffects.Count > 0 ? 1f : 0f;
            float blendDuration = targetWeight > CurrentVolumeWeight ? VolumeFadeInSeconds : VolumeFadeOutSeconds;
            float step = deltaTime / Mathf.Max(0.05f, blendDuration);
            CurrentVolumeWeight = Mathf.MoveTowards(CurrentVolumeWeight, targetWeight, step);

            if (_activeEffects.Count == 0 && CurrentVolumeWeight <= 0.0001f)
            {
                CurrentVolumeWeight = 0f;
                BlendedVolumeParams = default;
            }
        }

        public float GetTotalStatModifier(string statKey)
        {
            if (string.IsNullOrEmpty(statKey)) return 0f;
            float sum = 0f;
            for (int i = 0; i < _activeEffects.Count; i++)
            {
                var def = _activeEffects[i].definition;
                if (def != null && def.statModifiers.TryGetValue(statKey, out float val))
                    sum += val;
            }
            return sum;
        }

        public void ClearAllEffectsImmediate()
        {
            _activeEffects.Clear();
            CurrentVolumeWeight = 0f;
            BlendedVolumeParams = default;
        }

        private void TriggerOverdoseHospitalAdmission()
        {
            OverdoseHospitalAdmissions++;
            _recentDoseTimestamps.Clear();

            float feeCharged = 0f;
            var bus = Bus;
            if (bus != null && HospitalFee > 0f)
            {
                var state = bus.GetOrCreatePlayerState(ownerClientId);
                float available = state.cleanCash + state.dirtyCash;
                float toDeduct = Mathf.Min(available, HospitalFee);
                if (toDeduct > 0f && bus.TrySpendAnyCash(ownerClientId, toDeduct))
                {
                    feeCharged = toDeduct;
                }
            }
            else
            {
                feeCharged = HospitalFee;
            }

            LastHospitalFeeCharged = feeCharged;

            if (ClearsEffectsOnWake)
            {
                _activeEffects.Clear();
                RecalculateBlendedVolumeParams();
            }

            OnOverdoseHospitalAdmission?.Invoke(OverdoseHospitalAdmissions, feeCharged, HospitalDistrictId);
        }

        private void PruneOldDoseTimestamps()
        {
            float cutoff = _simulatedClockSeconds - Mathf.Max(1f, rapidDoseWindowSeconds);
            for (int i = _recentDoseTimestamps.Count - 1; i >= 0; i--)
            {
                if (_recentDoseTimestamps[i] < cutoff)
                    _recentDoseTimestamps.RemoveAt(i);
            }
        }

        private void RecalculateBlendedVolumeParams()
        {
            if (_activeEffects.Count == 0)
            {
                BlendedVolumeParams = default;
                return;
            }

            EffectVolumeParamsV5 blended = default;
            float invCount = 1f / _activeEffects.Count;
            for (int i = 0; i < _activeEffects.Count; i++)
            {
                var p = _activeEffects[i].definition.volumeParams;
                blended.bloom += p.bloom * invCount;
                blended.chromaticAberration += p.chromaticAberration * invCount;
                blended.vignette += p.vignette * invCount;
                blended.saturation += p.saturation * invCount;
                blended.hueShift += p.hueShift * invCount;
                blended.lensDistortion += p.lensDistortion * invCount;
            }

            if (disableSensitiveVisualEffects)
            {
                blended.chromaticAberration = Mathf.Clamp(blended.chromaticAberration, -SafeMaxChromaticAberration, SafeMaxChromaticAberration);
                blended.lensDistortion = Mathf.Clamp(blended.lensDistortion, -SafeMaxLensDistortion, SafeMaxLensDistortion);
            }

            BlendedVolumeParams = blended;
        }

        private static SelfUseEffectDefV5 ParseEffect(Dictionary<string, object> d)
        {
            var def = new SelfUseEffectDefV5
            {
                id = SimpleJson.GetString(d, "id"),
                nameKey = SimpleJson.GetString(d, "nameKey"),
                descKey = SimpleJson.GetString(d, "descKey"),
                polarity = SimpleJson.GetString(d, "polarity", "positive"),
                durationSeconds = SimpleJson.GetFloat(d, "durationSeconds", 120f),
                npcSuspicionDelta = SimpleJson.GetFloat(d, "npcSuspicionDelta", 0f)
            };

            if (d.TryGetValue("statModifiers", out var statsObj) && statsObj is Dictionary<string, object> statsDict)
            {
                foreach (var kv in statsDict)
                {
                    def.statModifiers[kv.Key] = SimpleJson.GetFloat(statsDict, kv.Key, 0f);
                }
            }

            if (d.TryGetValue("urpVolumeParams", out var volObj) && volObj is Dictionary<string, object> volDict)
            {
                def.volumeParams = new EffectVolumeParamsV5
                {
                    bloom = SimpleJson.GetFloat(volDict, "bloom", 0f),
                    chromaticAberration = SimpleJson.GetFloat(volDict, "chromaticAberration", 0f),
                    vignette = SimpleJson.GetFloat(volDict, "vignette", 0f),
                    saturation = SimpleJson.GetFloat(volDict, "saturation", 0f),
                    hueShift = SimpleJson.GetFloat(volDict, "hueShift", 0f),
                    lensDistortion = SimpleJson.GetFloat(volDict, "lensDistortion", 0f)
                };
            }

            if (d.TryGetValue("audioFilter", out var audObj) && audObj is Dictionary<string, object> audDict)
            {
                def.audioLowPassHz = SimpleJson.GetFloat(audDict, "lowPassHz", 18000f);
                def.audioReverbMix = SimpleJson.GetFloat(audDict, "reverbMix", 0f);
            }

            return def;
        }
    }
}
