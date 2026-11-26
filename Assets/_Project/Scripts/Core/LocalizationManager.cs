using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ScheduleI.Core
{
    public enum GameLanguage
    {
        VI,
        EN
    }

    /// <summary>
    /// Loads localization_vi.json & localization_en.json from Assets/_Project/Data/ and provides key lookup with live VI/EN toggle.
    /// </summary>
    public class LocalizationManager : MonoBehaviour
    {
        public static LocalizationManager Instance { get; private set; }

        [SerializeField] private GameLanguage defaultLanguage = GameLanguage.VI;

        public GameLanguage CurrentLanguage { get; private set; } = GameLanguage.VI;
        public bool IsLoaded { get; private set; }

        public event Action<GameLanguage> OnLanguageChanged;

        private readonly Dictionary<string, string> _viStrings = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _enStrings = new Dictionary<string, string>(StringComparer.Ordinal);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            CurrentLanguage = defaultLanguage;
            LoadAll();
        }

        public void LoadAll()
        {
            _viStrings.Clear();
            _enStrings.Clear();

            LoadLocaleFile("localization_vi.json", _viStrings);
            LoadLocaleFile("localization_en.json", _enStrings);
            IsLoaded = true;
        }

        private void LoadLocaleFile(string fileName, Dictionary<string, string> target)
        {
            string json = ReadDataJson(fileName);
            if (string.IsNullOrEmpty(json)) return;

            var root = SimpleJson.DeserializeObject(json);
            if (root != null && root.TryGetValue("strings", out var stringsObj) && stringsObj is Dictionary<string, object> dict)
            {
                foreach (var kv in dict)
                {
                    target[kv.Key] = kv.Value != null ? kv.Value.ToString() : string.Empty;
                }
            }
        }

        public void SetLanguage(GameLanguage language)
        {
            if (CurrentLanguage == language) return;
            CurrentLanguage = language;
            OnLanguageChanged?.Invoke(CurrentLanguage);
        }

        public void ToggleLanguage()
        {
            SetLanguage(CurrentLanguage == GameLanguage.VI ? GameLanguage.EN : GameLanguage.VI);
        }

        public string Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            if (!IsLoaded) LoadAll();

            var primary = CurrentLanguage == GameLanguage.VI ? _viStrings : _enStrings;
            if (primary.TryGetValue(key, out var value) && !string.IsNullOrEmpty(value))
                return value;

            var fallback = CurrentLanguage == GameLanguage.VI ? _enStrings : _viStrings;
            if (fallback.TryGetValue(key, out var fbValue) && !string.IsNullOrEmpty(fbValue))
                return fbValue;

            return key;
        }

        public string Get(string key, params object[] args)
        {
            string template = Get(key);
            if (args == null || args.Length == 0) return template;
            try
            {
                return string.Format(template, args);
            }
            catch
            {
                return template;
            }
        }

        public static string GetText(string key)
        {
            return Instance != null ? Instance.Get(key) : key;
        }

        public int VietnameseKeyCount => _viStrings.Count;
        public int EnglishKeyCount => _enStrings.Count;

        // Editor: Assets/_Project/Data; player: StreamingAssets/Data (copied by the pre-build step); then Resources/Data.
        private static string ReadDataJson(string fileName)
        {
            return ScheduleIDataLocator.ReadDataText(fileName);
        }
    }
}
