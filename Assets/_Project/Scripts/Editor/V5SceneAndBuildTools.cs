using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ScheduleI.Core;
using ScheduleI.V5.Online;
using ScheduleI.V5.Perf;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScheduleI.Editor
{
    /// <summary>
    /// Ensures all nested story JSON files under Assets/_Project/Data/story/**/*.json
    /// (including story/dialogues/*.json) are copied into StreamingAssets/Data/story/
    /// during player and dedicated server builds without modifying ScheduleIBuildContent.cs.
    /// </summary>
    public sealed class V5StoryBuildProcessor : BuildPlayerProcessor
    {
        public override int callbackOrder => 1;

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            BuildTarget target = context.BuildPlayerOptions.target;
            if (target != BuildTarget.StandaloneWindows64 && target != BuildTarget.StandaloneLinux64)
            {
                return;
            }

            string storyRoot = Path.Combine(ScheduleIDataLocator.EditorDataDirectory, "story");
            if (!Directory.Exists(storyRoot))
            {
                Debug.LogWarning($"[V5StoryBuildProcessor] Story directory not found: {storyRoot}");
                return;
            }

            string[] storyFiles = Directory.GetFiles(storyRoot, "*.json", SearchOption.AllDirectories);
            Array.Sort(storyFiles, StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < storyFiles.Length; i++)
            {
                string fullPath = storyFiles[i];
                string relPath = Path.GetRelativePath(storyRoot, fullPath).Replace('\\', '/');
                string destination = ScheduleIDataLocator.DataFolderName + "/story/" + relPath;
                context.AddAdditionalPathToStreamingAssets(fullPath, destination);
            }

            Debug.Log($"[V5StoryBuildProcessor] Added {storyFiles.Length} nested story JSON files to StreamingAssets/Data/story/.");
        }
    }

    /// <summary>
    /// V5 Phase 6 &amp; 7 Scene &amp; Build Tools:
    /// - Builds Assets/_Project/Scenes/Splash.unity and Assets/_Project/Scenes/MainMenu.unity
    /// - Builds Builds/Windows/ScheduleI_Game.exe (Client) and Builds/Server/ScheduleI_Server.exe (Dedicated Server)
    /// - Runs 8-hour GTX 1060 performance budget &amp; soak audit writing Pipeline/reports/perf_report.md
    /// </summary>
    public static class V5SceneAndBuildTools
    {
        public const string SplashScenePath = "Assets/_Project/Scenes/Splash.unity";
        public const string MainMenuScenePath = "Assets/_Project/Scenes/MainMenu.unity";
        public const string VerticalSliceScenePath = "Assets/_Project/Scenes/Dev_VerticalSlice.unity";
        public const string MainCityScenePath = "Assets/_Project/Scenes/MainCity.unity";

        public const string ClientOutputDir = "Builds/Windows";
        public const string ClientExePath = "Builds/Windows/ScheduleI_Game.exe";
        public const string ServerOutputDir = "Builds/Server";
        public const string ServerExePath = "Builds/Server/ScheduleI_Server.exe";
        public const string ServerConfigPath = "Builds/Server/server.json";

        private static readonly string[] V5ClientScenes =
        {
            SplashScenePath,
            MainMenuScenePath,
            VerticalSliceScenePath,
            MainCityScenePath
        };

        private static readonly string[] V5ServerScenes =
        {
            MainCityScenePath,
            VerticalSliceScenePath
        };

        [MenuItem("ScheduleI/V5 Build Splash & MainMenu Scenes")]
        public static void BuildSplashAndMainMenuScenesMenu()
        {
            BuildSplashAndMainMenuScenes();
        }

        public static void BuildSplashAndMainMenuScenesBatch()
        {
            bool ok = BuildSplashAndMainMenuScenes();
            if (!ok)
            {
                EditorApplication.Exit(1);
            }
        }

        public static bool BuildSplashAndMainMenuScenes()
        {
            string sceneDir = Path.GetDirectoryName(SplashScenePath);
            if (!string.IsNullOrEmpty(sceneDir) && !Directory.Exists(sceneDir))
            {
                Directory.CreateDirectory(sceneDir);
            }

            bool splashOk = BuildSplashScene();
            bool menuOk = BuildMainMenuScene();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (splashOk && menuOk)
            {
                Debug.Log($"[V5SceneAndBuildTools] Built {SplashScenePath} and {MainMenuScenePath} successfully.");
                return true;
            }

            Debug.LogError($"[V5SceneAndBuildTools] Scene build failed (splashOk={splashOk}, menuOk={menuOk}).");
            return false;
        }

        [MenuItem("ScheduleI/V5 Build Windows Client & Dedicated Server")]
        public static void BuildWindowsClientAndServerMenu()
        {
            BuildWindowsClientAndServer(interactive: true);
        }

        public static void BuildWindowsClientAndServerBatch()
        {
            bool ok = BuildWindowsClientAndServer(interactive: false);
            if (!ok)
            {
                EditorApplication.Exit(1);
            }
        }

        public static bool BuildWindowsClientAndServer(bool interactive = false)
        {
            if (!File.Exists(SplashScenePath) || !File.Exists(MainMenuScenePath))
            {
                BuildSplashAndMainMenuScenes();
            }

            BuildReport clientReport = BuildWindowsClient(interactive);
            bool clientOk = clientReport != null && clientReport.summary.result == BuildResult.Succeeded;

            BuildReport serverReport = BuildWindowsDedicatedServer(interactive);
            bool serverOk = serverReport != null && serverReport.summary.result == BuildResult.Succeeded;

            WriteDefaultServerConfig();

            Debug.Log($"[V5SceneAndBuildTools] Client & Server Build Complete | Client={(clientOk ? "OK" : "FAIL")} | Server={(serverOk ? "OK" : "FAIL")}");
            return clientOk && serverOk;
        }

        [MenuItem("ScheduleI/V5 Run Perf Budget & 8h Soak Audit")]
        public static void RunPerfBudgetAuditMenu()
        {
            GameObject tempGo = new GameObject("_TempPerfAudit");
            try
            {
                var mgr = tempGo.AddComponent<PerfBudgetManager>();
                mgr.LoadConfig();
                PerfAuditReport report = mgr.RunPerfBudgetAndSoakAudit(8);
                Debug.Log($"[V5SceneAndBuildTools] Perf Audit {(report.allBudgetsPassed ? "PASSED" : "FAILED")} -> {report.reportFilePath}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tempGo);
            }
        }

        public static BuildReport BuildWindowsClient(bool interactive = false)
        {
            List<string> validScenes = CollectExistingScenes(V5ClientScenes);
            if (validScenes.Count == 0)
            {
                Debug.LogError("[V5SceneAndBuildTools] No valid scenes found for Windows Client build.");
                return null;
            }

            EnsureDirectory(ClientOutputDir);
            SyncEditorBuildSettings(validScenes);
            ScheduleIBuildContent.RebuildAssetCatalog();

            var options = new BuildPlayerOptions
            {
                scenes = validScenes.ToArray(),
                locationPathName = ClientExePath,
                target = BuildTarget.StandaloneWindows64,
                subtarget = (int)StandaloneBuildSubtarget.Player,
                options = BuildOptions.None
            };

            Debug.Log($"[V5SceneAndBuildTools] Building Windows Client -> {ClientExePath} ({validScenes.Count} scenes)...");
            BuildReport report = BuildPipeline.BuildPlayer(options);
            LogBuildReport("Windows Client", ClientExePath, report, interactive);
            return report;
        }

        public static BuildReport BuildWindowsDedicatedServer(bool interactive = false)
        {
            List<string> validScenes = CollectExistingScenes(V5ServerScenes);
            if (validScenes.Count == 0)
            {
                Debug.LogError("[V5SceneAndBuildTools] No valid scenes found for Dedicated Server build.");
                return null;
            }

            EnsureDirectory(ServerOutputDir);
            WriteDefaultServerConfig();

            bool serverModuleInstalled = BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
            var options = new BuildPlayerOptions
            {
                scenes = validScenes.ToArray(),
                locationPathName = ServerExePath,
                target = BuildTarget.StandaloneWindows64,
                subtarget = (int)StandaloneBuildSubtarget.Server,
                extraScriptingDefines = new[] { "DEDICATED_SERVER" },
                options = BuildOptions.None
            };

            Debug.Log($"[V5SceneAndBuildTools] Building Windows Dedicated Server -> {ServerExePath} (moduleReady={serverModuleInstalled})...");
            BuildReport report = BuildPipeline.BuildPlayer(options);

            // Fallback to Standalone Player with DEDICATED_SERVER define if Windows Server subtarget module isn't installed
            if (report == null || report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogWarning("[V5SceneAndBuildTools] Dedicated Server subtarget failed or unavailable; retrying as StandaloneWindows64 with DEDICATED_SERVER define.");
                options.subtarget = (int)StandaloneBuildSubtarget.Player;
                report = BuildPipeline.BuildPlayer(options);
            }

            LogBuildReport("Windows Dedicated Server", ServerExePath, report, interactive);
            return report;
        }

        private static bool BuildSplashScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.06f, 0.09f);
            camGo.AddComponent<AudioListener>();

            GameObject managers = CreateSharedMenuManagers(MenuFlowState.Splash);
            managers.name = "_SplashBootManagers";

            EditorSceneManager.MarkSceneDirty(scene);
            return EditorSceneManager.SaveScene(scene, SplashScenePath);
        }

        private static bool BuildMainMenuScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 3D Live Meridian City Backdrop
            GameObject backdropRoot = new GameObject("Meridian_3D_Backdrop");

            GameObject sunGo = new GameObject("Backdrop_SunLight");
            sunGo.transform.SetParent(backdropRoot.transform, false);
            sunGo.transform.rotation = Quaternion.Euler(28f, -35f, 0f);
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.88f, 0.72f);
            sun.intensity = 1.25f;

            // Harbor Water & Pier Ground
            CreateBackdropBox("Meridian_HarborWater", backdropRoot.transform, new Vector3(0f, -1f, 35f), new Vector3(180f, 0.4f, 120f), new Color(0.06f, 0.16f, 0.28f));
            CreateBackdropBox("Meridian_WaterfrontDeck", backdropRoot.transform, new Vector3(0f, 0f, 0f), new Vector3(90f, 0.5f, 24f), new Color(0.20f, 0.21f, 0.24f));

            // Stylized Meridian Skyline Silhouette (16 district skyline blocks)
            for (int i = 0; i < 16; i++)
            {
                float x = -60f + (i * 8f);
                float z = 18f + ((i % 3) * 10f);
                float height = 10f + ((i * 7) % 24);
                float width = 5.5f + ((i % 2) * 1.5f);
                Color tint = Color.Lerp(new Color(0.14f, 0.16f, 0.21f), new Color(0.24f, 0.22f, 0.28f), (i % 5) / 4f);
                CreateBackdropBox($"Meridian_Skyline_{i + 1:D2}", backdropRoot.transform, new Vector3(x, height * 0.5f, z), new Vector3(width, height, 6f), tint);
            }

            // Orbiting Camera Pivot
            GameObject pivotGo = new GameObject("Backdrop_CameraPivot");
            pivotGo.transform.SetParent(backdropRoot.transform, false);
            pivotGo.transform.position = new Vector3(0f, 12f, 12f);

            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(pivotGo.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 4f, -34f);
            camGo.transform.LookAt(new Vector3(0f, 8f, 22f));
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 55f;
            cam.farClipPlane = 400f;
            camGo.AddComponent<AudioListener>();

            // MainMenu Controller & Shared V5 Managers
            GameObject managers = CreateSharedMenuManagers(MenuFlowState.MainMenu);
            managers.name = "_MainMenuManagers";
            MainMenuController menuCtrl = managers.GetComponent<MainMenuController>();
            menuCtrl.backdropSunLight = sun;
            menuCtrl.backdropCameraPivot = pivotGo.transform;
            menuCtrl.autoAdvanceStartupFlow = false;
            menuCtrl.showFallbackOnGui = true;

            EditorSceneManager.MarkSceneDirty(scene);
            return EditorSceneManager.SaveScene(scene, MainMenuScenePath);
        }

        private static GameObject CreateSharedMenuManagers(MenuFlowState initialFlowState)
        {
            GameObject managers = new GameObject("_Managers");
            managers.AddComponent<GameDataRegistry>();
            managers.AddComponent<LocalizationManager>();
            managers.AddComponent<ServerAuthorityBus>();
            managers.AddComponent<OneClickOnlineHostService>();
            managers.AddComponent<DedicatedServerHost>();
            managers.AddComponent<PerfBudgetManager>();

            MainMenuController menu = managers.AddComponent<MainMenuController>();
            menu.initialState = initialFlowState;
            return managers;
        }

        private static GameObject CreateBackdropBox(string name, Transform parent, Vector3 position, Vector3 scale, Color color)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;

            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                if (shader != null)
                {
                    Material mat = new Material(shader);
                    mat.color = color;
                    rend.sharedMaterial = mat;
                }
            }
            return go;
        }

        private static void WriteDefaultServerConfig()
        {
            EnsureDirectory(ServerOutputDir);
            if (File.Exists(ServerConfigPath))
            {
                return;
            }

            var cfg = new DedicatedServerConfig();
            File.WriteAllText(ServerConfigPath, JsonUtility.ToJson(cfg, true), Encoding.UTF8);
            Debug.Log($"[V5SceneAndBuildTools] Generated default dedicated server config: {ServerConfigPath}");
        }

        private static List<string> CollectExistingScenes(string[] candidatePaths)
        {
            var list = new List<string>(candidatePaths.Length);
            for (int i = 0; i < candidatePaths.Length; i++)
            {
                string path = candidatePaths[i];
                if (File.Exists(path))
                {
                    list.Add(path);
                }
                else
                {
                    Debug.LogWarning($"[V5SceneAndBuildTools] Scene missing, skipping: {path}");
                }
            }
            return list;
        }

        private static void SyncEditorBuildSettings(List<string> scenes)
        {
            var editorScenes = new EditorBuildSettingsScene[scenes.Count];
            for (int i = 0; i < scenes.Count; i++)
            {
                editorScenes[i] = new EditorBuildSettingsScene(scenes[i], true);
            }
            EditorBuildSettings.scenes = editorScenes;
        }

        private static void EnsureDirectory(string path)
        {
            if (!string.IsNullOrEmpty(path) && !Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
            }
        }

        private static void LogBuildReport(string label, string outputPath, BuildReport report, bool interactive)
        {
            if (report == null)
            {
                Debug.LogError($"[V5SceneAndBuildTools] {label} build returned null BuildReport.");
                return;
            }

            BuildSummary summary = report.summary;
            double sizeMb = summary.totalSize / (1024.0 * 1024.0);
            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log(
                    $"[V5SceneAndBuildTools] {label} BuildResult.Succeeded | Output: {outputPath} | " +
                    $"Size: {sizeMb:F2} MB | Duration: {summary.totalTime.TotalSeconds:F1}s | " +
                    $"Warnings: {summary.totalWarnings} | Errors: {summary.totalErrors}");
            }
            else
            {
                Debug.LogError(
                    $"[V5SceneAndBuildTools] {label} BuildResult.{summary.result} | " +
                    $"Errors: {summary.totalErrors} | Warnings: {summary.totalWarnings}");
            }

            if (interactive)
            {
                EditorUtility.DisplayDialog(
                    $"ScheduleI V5 {label} Build",
                    $"Result: {summary.result}\nOutput: {outputPath}\nSize: {sizeMb:F2} MB\nErrors: {summary.totalErrors}",
                    "OK");
            }
        }
    }
}
