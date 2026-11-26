using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScheduleI.V5.Life
{
    [Serializable]
    public class CharacterAppearanceProfile
    {
        public string presetName = "Default";
        public int skinToneIndex;
        public int hairStyleIndex;
        public int beardStyleIndex;
        public string topId = "top_hoodie_01";
        public string bottomId = "bottom_jeans_01";
        public string hatId = string.Empty;
        public string glassesId = string.Empty;
        public string maskId = string.Empty;

        public CharacterAppearanceProfile Clone()
        {
            return new CharacterAppearanceProfile
            {
                presetName = presetName,
                skinToneIndex = skinToneIndex,
                hairStyleIndex = hairStyleIndex,
                beardStyleIndex = beardStyleIndex,
                topId = topId,
                bottomId = bottomId,
                hatId = hatId,
                glassesId = glassesId,
                maskId = maskId
            };
        }
    }

    [Serializable]
    public class CharacterCreatorSavePayload
    {
        public CharacterAppearanceProfile baselineIdentity;
        public CharacterAppearanceProfile activeProfile;
        public int activePresetSlot;
        public List<CharacterAppearanceProfile> presets = new List<CharacterAppearanceProfile>();
        public List<bool> presetOccupied = new List<bool>();
    }

    /// <summary>
    /// V5 Character Creator & Disguise System:
    /// - 12 skin tones (0..11), 24 hair styles (0..23), 10 beard styles (0..9).
    /// - 3 saved outfit presets (SaveOutfitPreset / EquipOutfitPreset).
    /// - Computes police recognition disguise multiplier (lower = harder for police to recognize player).
    /// </summary>
    public class CharacterCreatorSystem : MonoBehaviour
    {
        public const int SkinToneCount = 12;
        public const int HairStyleCount = 24;
        public const int BeardStyleCount = 10;
        public const int MaxOutfitPresets = 3;
        public const float MinPoliceRecognitionMultiplier = 0.35f;

        [SerializeField] private CharacterAppearanceProfile baselineIdentity = new CharacterAppearanceProfile();
        [SerializeField] private CharacterAppearanceProfile activeProfile = new CharacterAppearanceProfile();
        [SerializeField] private int activePresetSlot = -1;

        private readonly CharacterAppearanceProfile[] _outfitPresets = new CharacterAppearanceProfile[MaxOutfitPresets];
        private readonly bool[] _presetOccupied = new bool[MaxOutfitPresets];

        public CharacterAppearanceProfile ActiveProfile => activeProfile;
        public CharacterAppearanceProfile BaselineIdentity => baselineIdentity;
        public int ActivePresetSlot => activePresetSlot;

        public event Action<CharacterAppearanceProfile> OnAppearanceChanged;
        public event Action<int, CharacterAppearanceProfile> OnOutfitPresetSaved;
        public event Action<int, CharacterAppearanceProfile> OnOutfitPresetEquipped;

        private void Awake()
        {
            EnsureProfilesInitialized();
        }

        private void EnsureProfilesInitialized()
        {
            if (baselineIdentity == null)
                baselineIdentity = new CharacterAppearanceProfile();
            if (activeProfile == null)
                activeProfile = baselineIdentity.Clone();
        }

        public void LockBaselineIdentity()
        {
            EnsureProfilesInitialized();
            baselineIdentity = activeProfile.Clone();
        }

        public bool SetSkinTone(int index)
        {
            EnsureProfilesInitialized();
            if (index < 0 || index >= SkinToneCount)
                return false;

            activeProfile.skinToneIndex = index;
            OnAppearanceChanged?.Invoke(activeProfile);
            return true;
        }

        public bool SetHairStyle(int index)
        {
            EnsureProfilesInitialized();
            if (index < 0 || index >= HairStyleCount)
                return false;

            activeProfile.hairStyleIndex = index;
            OnAppearanceChanged?.Invoke(activeProfile);
            return true;
        }

        public bool SetBeardStyle(int index)
        {
            EnsureProfilesInitialized();
            if (index < 0 || index >= BeardStyleCount)
                return false;

            activeProfile.beardStyleIndex = index;
            OnAppearanceChanged?.Invoke(activeProfile);
            return true;
        }

        public void SetOutfitItems(string topId, string bottomId, string hatId = "", string glassesId = "", string maskId = "")
        {
            EnsureProfilesInitialized();
            activeProfile.topId = topId ?? string.Empty;
            activeProfile.bottomId = bottomId ?? string.Empty;
            activeProfile.hatId = hatId ?? string.Empty;
            activeProfile.glassesId = glassesId ?? string.Empty;
            activeProfile.maskId = maskId ?? string.Empty;
            OnAppearanceChanged?.Invoke(activeProfile);
        }

        /// <summary>
        /// Saves the current appearance/outfit into one of the 3 preset slots (0..2).
        /// </summary>
        public bool SaveOutfitPreset(int slotIndex, string presetName = null)
        {
            EnsureProfilesInitialized();
            if (slotIndex < 0 || slotIndex >= MaxOutfitPresets)
                return false;

            var snapshot = activeProfile.Clone();
            snapshot.presetName = string.IsNullOrEmpty(presetName) ? $"Preset {slotIndex + 1}" : presetName;
            _outfitPresets[slotIndex] = snapshot;
            _presetOccupied[slotIndex] = true;
            activePresetSlot = slotIndex;

            OnOutfitPresetSaved?.Invoke(slotIndex, snapshot);
            return true;
        }

        /// <summary>
        /// Equips a previously saved outfit preset (0..2).
        /// </summary>
        public bool EquipOutfitPreset(int slotIndex)
        {
            EnsureProfilesInitialized();
            if (slotIndex < 0 || slotIndex >= MaxOutfitPresets)
                return false;
            if (!_presetOccupied[slotIndex] || _outfitPresets[slotIndex] == null)
                return false;

            activeProfile = _outfitPresets[slotIndex].Clone();
            activePresetSlot = slotIndex;

            OnOutfitPresetEquipped?.Invoke(slotIndex, activeProfile);
            OnAppearanceChanged?.Invoke(activeProfile);
            return true;
        }

        public CharacterAppearanceProfile GetOutfitPreset(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= MaxOutfitPresets || !_presetOccupied[slotIndex])
                return null;
            return _outfitPresets[slotIndex];
        }

        public int GetSavedPresetCount()
        {
            int count = 0;
            for (int i = 0; i < MaxOutfitPresets; i++)
            {
                if (_presetOccupied[i]) count++;
            }
            return count;
        }

        /// <summary>
        /// Returns police recognition multiplier in [0.35, 1.0].
        /// Lower values mean a stronger disguise (hat, glasses, mask, changed hair/beard, changed clothes).
        /// </summary>
        public float GetPoliceRecognitionMultiplier()
        {
            EnsureProfilesInitialized();
            float multiplier = 1.0f;

            if (!string.IsNullOrEmpty(activeProfile.hatId))
                multiplier -= 0.12f;

            if (!string.IsNullOrEmpty(activeProfile.glassesId))
                multiplier -= 0.14f;

            if (!string.IsNullOrEmpty(activeProfile.maskId))
                multiplier -= 0.28f;

            if (activeProfile.hairStyleIndex != baselineIdentity.hairStyleIndex)
                multiplier -= 0.10f;

            if (activeProfile.beardStyleIndex != baselineIdentity.beardStyleIndex)
                multiplier -= 0.08f;

            if (!string.Equals(activeProfile.topId, baselineIdentity.topId, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(activeProfile.bottomId, baselineIdentity.bottomId, StringComparison.OrdinalIgnoreCase))
            {
                multiplier -= 0.08f;
            }

            return Mathf.Clamp(multiplier, MinPoliceRecognitionMultiplier, 1.0f);
        }

        public string SerializeToJson()
        {
            EnsureProfilesInitialized();
            var payload = new CharacterCreatorSavePayload
            {
                baselineIdentity = baselineIdentity.Clone(),
                activeProfile = activeProfile.Clone(),
                activePresetSlot = activePresetSlot
            };

            for (int i = 0; i < MaxOutfitPresets; i++)
            {
                payload.presets.Add(_outfitPresets[i] != null ? _outfitPresets[i].Clone() : new CharacterAppearanceProfile());
                payload.presetOccupied.Add(_presetOccupied[i]);
            }

            return JsonUtility.ToJson(payload);
        }

        public bool DeserializeFromJson(string json)
        {
            if (string.IsNullOrEmpty(json))
                return false;

            var payload = JsonUtility.FromJson<CharacterCreatorSavePayload>(json);
            if (payload == null)
                return false;

            baselineIdentity = payload.baselineIdentity ?? new CharacterAppearanceProfile();
            activeProfile = payload.activeProfile ?? baselineIdentity.Clone();
            activePresetSlot = payload.activePresetSlot;

            for (int i = 0; i < MaxOutfitPresets; i++)
            {
                bool occupied = payload.presetOccupied != null && i < payload.presetOccupied.Count && payload.presetOccupied[i];
                _presetOccupied[i] = occupied;
                _outfitPresets[i] = occupied && payload.presets != null && i < payload.presets.Count
                    ? payload.presets[i]
                    : null;
            }

            OnAppearanceChanged?.Invoke(activeProfile);
            return true;
        }
    }
}
