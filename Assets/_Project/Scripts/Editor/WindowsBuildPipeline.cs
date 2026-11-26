using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ScheduleI.Editor
{
    /// <summary>
    /// Phase 6 Windows Standalone 64-bit Build Pipeline.
    /// Builds Builds/Windows/ScheduleI_Game.exe including Dev_VerticalSlice.unity and MainCity.unity.
    /// </summary>
    public static class WindowsBuildPipeline
    {
        public const string OutputDirectory = "Builds/Windows";
        public const string OutputExecutablePath = "Builds/Windows/ScheduleI_Game.exe";

        public static readonly string[] BuildScenes =
        {
            "Assets/_Project/Scenes/Dev_VerticalSlice.unity",
            "Assets/_Project/Scenes/MainCity.unity"
        };

        [MenuItem("ScheduleI/Build Windows Executable")]
        public static void BuildWindowsExecutableMenu()
        {
            BuildWindowsExecutable(interactive: true);
        }

        /// <summary>
        /// Batchmode entry point: Unity.exe -batchmode -quit -executeMethod ScheduleI.Editor.WindowsBuildPipeline.BuildWindowsExecutableBatch
        /// </summary>
        public static void BuildWindowsExecutableBatch()
        {
            BuildReport report = BuildWindowsExecutable(interactive: false);
            if (report == null || report.summary.result != BuildResult.Succeeded)
            {
                EditorApplication.Exit(1);
            }
        }

        public static BuildReport BuildWindowsExecutable(bool interactive = false)
        {
            List<string> validScenes = new List<string>(BuildScenes.Length);
            for (int i = 0; i < BuildScenes.Length; i++)
            {
                string scenePath = BuildScenes[i];
                if (File.Exists(scenePath))
                {
                    validScenes.Add(scenePath);
                }
                else
                {
                    Debug.LogError($"[WindowsBuildPipeline] Required build scene missing: {scenePath}");
                    return null;
                }
            }

            if (!Directory.Exists(OutputDirectory))
            {
                Directory.CreateDirectory(OutputDirectory);
            }

            // Sync EditorBuildSettings so scenes are registered cleanly
            EditorBuildSettingsScene[] editorScenes = new EditorBuildSettingsScene[validScenes.Count];
            for (int i = 0; i < validScenes.Count; i++)
            {
                editorScenes[i] = new EditorBuildSettingsScene(validScenes[i], true);
            }
            EditorBuildSettings.scenes = editorScenes;

            // Ensure the Resources asset catalog exists and is up to date before BuildPlayer starts
            ScheduleIBuildContent.RebuildAssetCatalog();

            BuildPlayerOptions buildOptions = new BuildPlayerOptions
            {
                scenes = validScenes.ToArray(),
                locationPathName = OutputExecutablePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            Debug.Log($"[WindowsBuildPipeline] Starting Windows x64 build -> {OutputExecutablePath} ({validScenes.Count} scenes)...");
            BuildReport report = BuildPipeline.BuildPlayer(buildOptions);
            BuildSummary summary = report.summary;

            double sizeMb = summary.totalSize / (1024.0 * 1024.0);
            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log(
                    $"[WindowsBuildPipeline] BuildResult.Succeeded | Output: {OutputExecutablePath} | " +
                    $"Total Size: {sizeMb:F2} MB | Duration: {summary.totalTime.TotalSeconds:F1}s | " +
                    $"Warnings: {summary.totalWarnings} | Errors: {summary.totalErrors}");

                if (interactive)
                {
                    EditorUtility.DisplayDialog(
                        "ScheduleI Windows Build Succeeded",
                        $"BuildResult.Succeeded\nOutput: {OutputExecutablePath}\nTotal Size: {sizeMb:F2} MB",
                        "OK");
                }
            }
            else
            {
                Debug.LogError(
                    $"[WindowsBuildPipeline] BuildResult.{summary.result} | " +
                    $"Errors: {summary.totalErrors} | Warnings: {summary.totalWarnings}");

                if (interactive)
                {
                    EditorUtility.DisplayDialog(
                        "ScheduleI Windows Build Failed",
                        $"Result: BuildResult.{summary.result}\nErrors: {summary.totalErrors}\nCheck Console for details.",
                        "OK");
                }
            }

            return report;
        }
    }
}
