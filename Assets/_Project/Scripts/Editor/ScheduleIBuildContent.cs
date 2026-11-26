using System;
using System.Collections.Generic;
using System.IO;
using ScheduleI.Core;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace ScheduleI.Editor
{
    public sealed class ScheduleIBuildContent : BuildPlayerProcessor
    {
        private const string ProjectAssets = "Assets/_Project";
        private const string ResourcesFolder = ProjectAssets + "/Resources";
        private const string CatalogPath = ResourcesFolder + "/" + ScheduleIAssetCatalog.ResourcesName + ".asset";

        public override int callbackOrder => 0;

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            if (context.BuildPlayerOptions.target != BuildTarget.StandaloneWindows64)
                return;

            string[] jsonFiles = Directory.GetFiles(ScheduleIDataLocator.EditorDataDirectory, "*.json");
            if (jsonFiles.Length == 0)
                throw new BuildFailedException("No gameplay JSON files found in " + ScheduleIDataLocator.EditorDataDirectory);

            foreach (string path in jsonFiles)
            {
                string destination = ScheduleIDataLocator.DataFolderName + "/" + Path.GetFileName(path);
                context.AddAdditionalPathToStreamingAssets(path, destination);
            }

            RebuildAssetCatalog();
            Debug.Log($"[ScheduleIBuildContent] Added {jsonFiles.Length} gameplay JSON files to StreamingAssets.");
        }

        [MenuItem("ScheduleI/Rebuild Asset Catalog")]
        public static void RebuildAssetCatalog()
        {
            var audio = new List<ScheduleIAssetCatalog.AudioEntry>();
            foreach (string path in FindAssetPaths("AudioClip", ProjectAssets + "/Audio"))
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip != null)
                    audio.Add(new ScheduleIAssetCatalog.AudioEntry { id = Path.GetFileNameWithoutExtension(path), clip = clip });
            }

            var icons = new List<ScheduleIAssetCatalog.IconEntry>();
            foreach (string path in FindAssetPaths("Texture2D", ProjectAssets + "/Art/Icons"))
            {
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (texture != null)
                {
                    icons.Add(new ScheduleIAssetCatalog.IconEntry
                    {
                        id = Path.GetFileNameWithoutExtension(path),
                        texture = texture,
                        sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path)
                    });
                }
            }

            if (!AssetDatabase.IsValidFolder(ResourcesFolder))
                AssetDatabase.CreateFolder(ProjectAssets, "Resources");

            var catalog = AssetDatabase.LoadAssetAtPath<ScheduleIAssetCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<ScheduleIAssetCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }

            catalog.SetEntries(audio, icons);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
            Debug.Log($"[ScheduleIBuildContent] Catalog contains {audio.Count} audio clips and {icons.Count} icons.");
        }

        private static string[] FindAssetPaths(string type, string folder)
        {
            string[] paths = Array.ConvertAll(AssetDatabase.FindAssets("t:" + type, new[] { folder }),
                AssetDatabase.GUIDToAssetPath);
            Array.Sort(paths, StringComparer.Ordinal);
            return paths;
        }
    }
}
