using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace ScheduleI.Core
{
    /// <summary>
    /// Loads and plays 2D and 3D SFX from Assets/_Project/Audio/ by sfxId (without extension).
    /// </summary>
    public class SimpleAudioPlayer : MonoBehaviour
    {
        public static SimpleAudioPlayer Instance { get; private set; }

        [Range(0f, 1f)]
        public float masterVolume = 0.85f;

        private AudioSource _source2D;
        private readonly Dictionary<string, AudioClip> _clipCache = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            _source2D = gameObject.GetComponent<AudioSource>();
            if (_source2D == null)
                _source2D = gameObject.AddComponent<AudioSource>();
            _source2D.spatialBlend = 0f;
            _source2D.playOnAwake = false;
        }

        public AudioClip LoadClip(string sfxId)
        {
            if (string.IsNullOrEmpty(sfxId)) return null;
            if (_clipCache.TryGetValue(sfxId, out var cached) && cached != null)
                return cached;

            // Player builds: clips ship via the Resources/ScheduleIAssetCatalog asset.
            AudioClip clip = null;
            var catalog = ScheduleIAssetCatalog.Instance;
            if (catalog != null)
                clip = catalog.GetAudio(sfxId);
            if (clip == null)
                clip = Resources.Load<AudioClip>("Audio/" + sfxId);
#if UNITY_EDITOR
            if (clip == null)
            {
                string[] exts = { ".wav", ".ogg", ".mp3" };
                foreach (var ext in exts)
                {
                    string assetPath = "Assets/_Project/Audio/" + sfxId + ext;
                    clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
                    if (clip != null) break;
                }
            }
#endif
            if (clip != null)
                _clipCache[sfxId] = clip;
            return clip;
        }

        public void Play2D(string sfxId, float volumeScale = 1f)
        {
            var clip = LoadClip(sfxId);
            if (clip == null) return;
            _source2D.PlayOneShot(clip, Mathf.Clamp01(volumeScale * masterVolume));
        }

        public void Play3D(string sfxId, Vector3 worldPosition, float volumeScale = 1f)
        {
            var clip = LoadClip(sfxId);
            if (clip == null) return;
            AudioSource.PlayClipAtPoint(clip, worldPosition, Mathf.Clamp01(volumeScale * masterVolume));
        }

        public static void PlaySfx2D(string sfxId, float volumeScale = 1f)
        {
            if (Instance != null) Instance.Play2D(sfxId, volumeScale);
        }

        public static void PlaySfx3D(string sfxId, Vector3 worldPosition, float volumeScale = 1f)
        {
            if (Instance != null) Instance.Play3D(sfxId, worldPosition, volumeScale);
        }
    }
}
