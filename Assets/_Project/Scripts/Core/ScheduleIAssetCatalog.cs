using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScheduleI.Core
{
    /// <summary>
    /// Editor-generated lookup of id -> AudioClip (Assets/_Project/Audio/*.wav) and
    /// id -> Texture2D/Sprite (Assets/_Project/Art/Icons/*.png).
    /// Lives at Assets/_Project/Resources/ScheduleIAssetCatalog.asset so every referenced clip/icon
    /// is shipped in player builds. Regenerate via menu "ScheduleI/Rebuild Asset Catalog"
    /// (also done automatically by the Windows build pre-step).
    /// </summary>
    public class ScheduleIAssetCatalog : ScriptableObject
    {
        public const string ResourcesName = "ScheduleIAssetCatalog";

        [Serializable]
        public class AudioEntry
        {
            public string id;
            public AudioClip clip;
        }

        [Serializable]
        public class IconEntry
        {
            public string id;
            public Texture2D texture;
            public Sprite sprite;
        }

        [SerializeField] private List<AudioEntry> audioClips = new List<AudioEntry>();
        [SerializeField] private List<IconEntry> icons = new List<IconEntry>();

        [NonSerialized] private Dictionary<string, AudioClip> _audioById;
        [NonSerialized] private Dictionary<string, IconEntry> _iconsById;

        private static ScheduleIAssetCatalog _instance;

        /// <summary>Catalog loaded from Resources, or null when it has not been generated.</summary>
        public static ScheduleIAssetCatalog Instance
        {
            get
            {
                if (_instance == null)
                    _instance = Resources.Load<ScheduleIAssetCatalog>(ResourcesName);
                return _instance;
            }
        }

        public int AudioCount => audioClips != null ? audioClips.Count : 0;
        public int IconCount => icons != null ? icons.Count : 0;
        public IReadOnlyList<AudioEntry> AudioEntries => audioClips;
        public IReadOnlyList<IconEntry> IconEntries => icons;

        public AudioClip GetAudio(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            EnsureIndex();
            return _audioById.TryGetValue(id, out var clip) ? clip : null;
        }

        public Texture2D GetIconTexture(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            EnsureIndex();
            if (!_iconsById.TryGetValue(id, out var e) || e == null) return null;
            if (e.texture != null) return e.texture;
            return e.sprite != null ? e.sprite.texture : null;
        }

        public Sprite GetIconSprite(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            EnsureIndex();
            return _iconsById.TryGetValue(id, out var e) && e != null ? e.sprite : null;
        }

        /// <summary>Replaces catalog contents (editor tooling only).</summary>
        public void SetEntries(List<AudioEntry> audio, List<IconEntry> iconList)
        {
            audioClips = audio ?? new List<AudioEntry>();
            icons = iconList ?? new List<IconEntry>();
            _audioById = null;
            _iconsById = null;
        }

        private void OnEnable()
        {
            _audioById = null;
            _iconsById = null;
        }

        private void EnsureIndex()
        {
            if (_audioById == null)
            {
                _audioById = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
                if (audioClips != null)
                {
                    for (int i = 0; i < audioClips.Count; i++)
                    {
                        var e = audioClips[i];
                        if (e != null && !string.IsNullOrEmpty(e.id) && e.clip != null)
                            _audioById[e.id] = e.clip;
                    }
                }
            }

            if (_iconsById == null)
            {
                _iconsById = new Dictionary<string, IconEntry>(StringComparer.OrdinalIgnoreCase);
                if (icons != null)
                {
                    for (int i = 0; i < icons.Count; i++)
                    {
                        var e = icons[i];
                        if (e != null && !string.IsNullOrEmpty(e.id) && (e.texture != null || e.sprite != null))
                            _iconsById[e.id] = e;
                    }
                }
            }
        }
    }
}
