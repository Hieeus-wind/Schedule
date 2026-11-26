using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ScheduleI.Core
{
    /// <summary>
    /// Single source of truth for locating gameplay JSON at runtime.
    /// Search order:
    ///   1. Assets/_Project/Data/&lt;file&gt;            (editor / play mode only; absent in a player build)
    ///   2. StreamingAssets/Data/&lt;file&gt;             (player build; populated by the ScheduleI pre-build step)
    ///   3. Resources/Data/&lt;file w/o extension&gt;     (optional legacy fallback)
    /// Tracks which files were successfully read so the boot self-check can report it.
    /// </summary>
    public static class ScheduleIDataLocator
    {
        public const string DataFolderName = "Data";

        private static readonly HashSet<string> _loadedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly object _lock = new object();

        /// <summary>Number of distinct data files successfully read since startup.</summary>
        public static int LoadedFileCount
        {
            get { lock (_lock) return _loadedFiles.Count; }
        }

        public static string EditorDataDirectory => Path.Combine(Application.dataPath, "_Project", DataFolderName);
        public static string StreamingDataDirectory => Path.Combine(Application.streamingAssetsPath, DataFolderName);

        /// <summary>Returns the JSON text for <paramref name="fileName"/> (e.g. "items.json") or null when not found.</summary>
        public static string ReadDataText(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;

            string[] candidates =
            {
                Path.Combine(EditorDataDirectory, fileName),
                Path.Combine(StreamingDataDirectory, fileName)
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                string path = candidates[i];
                try
                {
                    if (!File.Exists(path)) continue;
                    string text = File.ReadAllText(path);
                    if (!string.IsNullOrEmpty(text))
                    {
                        MarkLoaded(fileName);
                        return text;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[ScheduleIDataLocator] Failed reading '{path}': {ex.Message}");
                }
            }

            var textAsset = Resources.Load<TextAsset>(DataFolderName + "/" + Path.GetFileNameWithoutExtension(fileName));
            if (textAsset != null && !string.IsNullOrEmpty(textAsset.text))
            {
                MarkLoaded(fileName);
                return textAsset.text;
            }

            return null;
        }

        /// <summary>Lists the *.json file names available in the first existing data directory.</summary>
        public static string[] ListAvailableDataFiles()
        {
            string[] dirs = { EditorDataDirectory, StreamingDataDirectory };
            for (int i = 0; i < dirs.Length; i++)
            {
                try
                {
                    if (!Directory.Exists(dirs[i])) continue;
                    string[] files = Directory.GetFiles(dirs[i], "*.json", SearchOption.TopDirectoryOnly);
                    if (files.Length == 0) continue;
                    for (int f = 0; f < files.Length; f++)
                        files[f] = Path.GetFileName(files[f]);
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    return files;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[ScheduleIDataLocator] Failed listing '{dirs[i]}': {ex.Message}");
                }
            }
            return Array.Empty<string>();
        }

        private static void MarkLoaded(string fileName)
        {
            lock (_lock) _loadedFiles.Add(fileName);
        }
    }
}
