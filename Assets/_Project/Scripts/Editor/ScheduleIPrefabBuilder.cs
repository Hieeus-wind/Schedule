using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace ScheduleI.Editor
{
    /// <summary>
    /// Packages all core gameplay Prefabs into Assets/_Project/Prefabs/ (Depots, DropBox T1-T3, Buildings/NPCHomeDoor,
    /// Machines, Characters, Props) with Colliders, AudioSources, Animators, URP Palette Materials, and runtime scripts.
    /// </summary>
    public static class ScheduleIPrefabBuilder
    {
        private const string ModelsRoot = "Assets/_Project/Art/Models";
        private const string PrefabsRoot = "Assets/_Project/Prefabs";

        [MenuItem("ScheduleI/Build All Core Prefabs")]
        public static void BuildAllCorePrefabs()
        {
            ScheduleIAssetPostprocessor.EnsurePaletteTextureConfigured();
            ScheduleIAssetPostprocessor.EnsureCoreMaterials();

            var humanoidCtrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ScheduleIAssetPostprocessor.HumanoidControllerPath);
            if (humanoidCtrl == null)
                humanoidCtrl = ScheduleIAssetPostprocessor.BuildHumanoidAnimatorController();

            var fpsCtrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ScheduleIAssetPostprocessor.FpsArmsControllerPath);
            if (fpsCtrl == null)
                fpsCtrl = ScheduleIAssetPostprocessor.BuildFpsArmsAnimatorController();

            int createdCount = 0;
            createdCount += BuildDepotsPrefabs();
            createdCount += BuildBuildingsPrefabs();
            createdCount += BuildMachinesPrefabs();
            createdCount += BuildCharactersPrefabs(humanoidCtrl, fpsCtrl);
            createdCount += BuildPropsPrefabs();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[ScheduleIPrefabBuilder] Successfully built/updated {createdCount} core prefabs under {PrefabsRoot}.");
        }

        private static int BuildDepotsPrefabs()
        {
            string srcDir = $"{ModelsRoot}/Depots";
            string dstDir = $"{PrefabsRoot}/Depots";
            EnsureFolder(dstDir);

            Type depotType = FindComponentType("DepotInteractable");
            Type dropBoxType = FindComponentType("DropBoxInteractable");

            int count = 0;
            foreach (var fbxPath in FindFbxFiles(srcDir))
            {
                string name = Path.GetFileNameWithoutExtension(fbxPath);
                bool isDropBox = name.StartsWith("DropBox_", StringComparison.OrdinalIgnoreCase);

                BuildPrefabFromFbx(fbxPath, $"{dstDir}/{name}.prefab", root =>
                {
                    EnsureCollider(root, false);
                    EnsureAudioSource(root);
                    AssignPaletteMaterials(root);

                    if (isDropBox)
                    {
                        var comp = AttachComponentIfFound(root, dropBoxType);
                        int tier = name.EndsWith("T3") ? 3 : name.EndsWith("T2") ? 2 : 1;
                        TrySetMember(comp, "tier", tier);
                    }
                    else
                    {
                        var comp = AttachComponentIfFound(root, depotType);
                        TrySetMember(comp, "modelId", name);
                    }
                });
                count++;
            }
            return count;
        }

        private static int BuildBuildingsPrefabs()
        {
            string srcDir = $"{ModelsRoot}/Buildings";
            string dstDir = $"{PrefabsRoot}/Buildings";
            EnsureFolder(dstDir);

            Type doorType = FindComponentType("NPCHomeDoor");

            int count = 0;
            foreach (var fbxPath in FindFbxFiles(srcDir))
            {
                string name = Path.GetFileNameWithoutExtension(fbxPath);
                bool isDoor = name.Equals("NPCHomeDoor", StringComparison.OrdinalIgnoreCase) ||
                              name.StartsWith("House_Apartment", StringComparison.OrdinalIgnoreCase) ||
                              name.StartsWith("BLD_Res_", StringComparison.OrdinalIgnoreCase) ||
                              name.StartsWith("BLD_BM_", StringComparison.OrdinalIgnoreCase);

                BuildPrefabFromFbx(fbxPath, $"{dstDir}/{name}.prefab", root =>
                {
                    EnsureCollider(root, false);
                    EnsureAudioSource(root);
                    AssignPaletteMaterials(root);

                    if (isDoor)
                    {
                        AttachComponentIfFound(root, doorType);
                    }
                });
                count++;
            }
            return count;
        }

        private static int BuildMachinesPrefabs()
        {
            string srcDir = $"{ModelsRoot}/Machines";
            string dstDir = $"{PrefabsRoot}/Machines";
            EnsureFolder(dstDir);

            Type growPotType = FindComponentType("GrowPotMachine");
            Type mixingType = FindComponentType("MixingStationMachine");
            Type packingType = FindComponentType("PackingTableMachine");
            Type processingType = FindComponentType("ProcessingMachine");
            Type baseMachineType = FindComponentType("MachineInteractable");

            int count = 0;
            foreach (var fbxPath in FindFbxFiles(srcDir))
            {
                string name = Path.GetFileNameWithoutExtension(fbxPath);
                string lower = name.ToLowerInvariant();

                BuildPrefabFromFbx(fbxPath, $"{dstDir}/{name}.prefab", root =>
                {
                    EnsureCollider(root, false);
                    EnsureAudioSource(root);
                    AssignPaletteMaterials(root);

                    Type chosenType = baseMachineType;
                    if (lower.Contains("growpot") || lower.Contains("hydroponic") || lower.Contains("planter"))
                        chosenType = growPotType ?? baseMachineType;
                    else if (lower.Contains("mixing"))
                        chosenType = mixingType ?? baseMachineType;
                    else if (lower.Contains("packing") || lower.Contains("bagging") || lower.Contains("packaging") || lower.Contains("packer"))
                        chosenType = packingType ?? baseMachineType;
                    else if (lower.Contains("drying") || lower.Contains("curing") || lower.Contains("oven") || lower.Contains("still") || lower.Contains("press") || lower.Contains("refiner") || lower.Contains("dryer"))
                        chosenType = processingType ?? baseMachineType;

                    var comp = AttachComponentIfFound(root, chosenType);
                    TrySetMember(comp, "machineId", name);
                });
                count++;
            }
            return count;
        }

        private static int BuildCharactersPrefabs(AnimatorController humanoidCtrl, AnimatorController fpsCtrl)
        {
            string srcDir = $"{ModelsRoot}/Characters";
            string dstDir = $"{PrefabsRoot}/Characters";
            EnsureFolder(dstDir);

            Type fpsArmsType = FindComponentType("FPSArmsController");

            // Ensure Base_NPC shared Humanoid Avatar is valid before building character prefabs
            Avatar sharedHumanoidAvatar = ScheduleIAssetPostprocessor.LoadBaseNpcAvatar();
            if (sharedHumanoidAvatar == null || !sharedHumanoidAvatar.isValid || !sharedHumanoidAvatar.isHuman)
            {
                AssetDatabase.ImportAsset(ScheduleIAssetPostprocessor.BaseNpcPath, ImportAssetOptions.ForceUpdate);
                sharedHumanoidAvatar = ScheduleIAssetPostprocessor.LoadBaseNpcAvatar();
            }

            int count = 0;
            foreach (var fbxPath in FindFbxFiles(srcDir))
            {
                string name = Path.GetFileNameWithoutExtension(fbxPath);
                bool isFps = name.StartsWith("FPS_", StringComparison.OrdinalIgnoreCase);

                BuildPrefabFromFbx(fbxPath, $"{dstDir}/{name}.prefab", root =>
                {
                    AssignPaletteMaterials(root);
                    EnsureAudioSource(root);

                    var anim = root.GetComponent<Animator>();
                    if (anim == null) anim = root.AddComponent<Animator>();
                    anim.runtimeAnimatorController = isFps ? fpsCtrl : humanoidCtrl;

                    if (!isFps && sharedHumanoidAvatar != null && sharedHumanoidAvatar.isValid && sharedHumanoidAvatar.isHuman)
                    {
                        anim.avatar = sharedHumanoidAvatar;
                    }

                    if (isFps)
                    {
                        AttachComponentIfFound(root, fpsArmsType);
                    }
                    else
                    {
                        if (root.GetComponent<Collider>() == null)
                        {
                            var cap = root.AddComponent<CapsuleCollider>();
                            cap.center = new Vector3(0f, 0.9f, 0f);
                            cap.height = 1.8f;
                            cap.radius = 0.32f;
                        }
                    }
                });
                count++;
            }
            return count;
        }

        private static int BuildPropsPrefabs()
        {
            string srcDir = $"{ModelsRoot}/Props";
            string dstDir = $"{PrefabsRoot}/Props";
            EnsureFolder(dstDir);

            int count = 0;
            foreach (var fbxPath in FindFbxFiles(srcDir))
            {
                string name = Path.GetFileNameWithoutExtension(fbxPath);
                BuildPrefabFromFbx(fbxPath, $"{dstDir}/{name}.prefab", root =>
                {
                    EnsureCollider(root, false);
                    AssignPaletteMaterials(root);
                });
                count++;
            }
            return count;
        }

        private static void BuildPrefabFromFbx(string fbxPath, string prefabPath, Action<GameObject> configure)
        {
            var modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (modelPrefab == null) return;

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab);
            if (instance == null) return;

            try
            {
                instance.name = Path.GetFileNameWithoutExtension(prefabPath);
                configure?.Invoke(instance);
                PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        private static void EnsureCollider(GameObject root, bool isTrigger)
        {
            if (root.GetComponentInChildren<Collider>() != null) return;

            var renderers = root.GetComponentsInChildren<Renderer>();
            var box = root.AddComponent<BoxCollider>();
            box.isTrigger = isTrigger;

            if (renderers.Length > 0)
            {
                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                    b.Encapsulate(renderers[i].bounds);

                box.center = root.transform.InverseTransformPoint(b.center);
                box.size = Vector3.Max(b.size, new Vector3(0.25f, 0.25f, 0.25f));
            }
            else
            {
                box.center = new Vector3(0f, 0.5f, 0f);
                box.size = Vector3.one;
            }
        }

        private static void EnsureAudioSource(GameObject root)
        {
            var src = root.GetComponent<AudioSource>();
            if (src == null) src = root.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 1f;
            src.minDistance = 1.5f;
            src.maxDistance = 18f;
        }

        private static void AssignPaletteMaterials(GameObject root)
        {
            var matte = AssetDatabase.LoadAssetAtPath<Material>($"{ScheduleIAssetPostprocessor.MaterialsFolder}/MAT_Palette_Matte.mat");
            var plastic = AssetDatabase.LoadAssetAtPath<Material>($"{ScheduleIAssetPostprocessor.MaterialsFolder}/MAT_Palette_Plastic.mat");
            var metal = AssetDatabase.LoadAssetAtPath<Material>($"{ScheduleIAssetPostprocessor.MaterialsFolder}/MAT_Palette_Metal.mat");
            var glow = AssetDatabase.LoadAssetAtPath<Material>($"{ScheduleIAssetPostprocessor.MaterialsFolder}/MAT_Emission_Glow.mat");
            var screen = AssetDatabase.LoadAssetAtPath<Material>($"{ScheduleIAssetPostprocessor.MaterialsFolder}/MAT_Phone_Screen.mat");

            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var shared = r.sharedMaterials;
                if (shared == null || shared.Length == 0) continue;

                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    string rawName = shared[i] != null ? shared[i].name : r.name;
                    string resolved = ScheduleIAssetPostprocessor.ResolveMaterialName(rawName);
                    Material target = matte;
                    if (resolved == "MAT_Palette_Plastic" && plastic != null) target = plastic;
                    else if (resolved == "MAT_Palette_Metal" && metal != null) target = metal;
                    else if (resolved == "MAT_Emission_Glow" && glow != null) target = glow;
                    else if (resolved == "MAT_Phone_Screen" && screen != null) target = screen;

                    if (target != null && shared[i] != target)
                    {
                        shared[i] = target;
                        changed = true;
                    }
                }
                if (changed)
                    r.sharedMaterials = shared;
            }
        }

        private static string[] FindFbxFiles(string folder)
        {
            if (!Directory.Exists(folder)) return Array.Empty<string>();
            return Directory.GetFiles(folder, "*.fbx", SearchOption.TopDirectoryOnly)
                .Select(p => p.Replace('\\', '/'))
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath)) return;
            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }

        private static Type FindComponentType(string simpleTypeName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    var found = asm.GetTypes().FirstOrDefault(t =>
                        t.Name.Equals(simpleTypeName, StringComparison.Ordinal) &&
                        typeof(Component).IsAssignableFrom(t));
                    if (found != null) return found;
                }
                catch
                {
                    // Ignore dynamic or reflection-only assemblies
                }
            }
            return null;
        }

        private static Component AttachComponentIfFound(GameObject go, Type type)
        {
            if (go == null || type == null) return null;
            var existing = go.GetComponent(type);
            return existing != null ? existing : go.AddComponent(type);
        }

        private static void TrySetMember(Component comp, string memberName, object value)
        {
            if (comp == null || string.IsNullOrEmpty(memberName)) return;
            var t = comp.GetType();
            var field = t.GetField(memberName);
            if (field != null && field.FieldType.IsInstanceOfType(value))
            {
                field.SetValue(comp, value);
                return;
            }
            var prop = t.GetProperty(memberName);
            if (prop != null && prop.CanWrite && prop.PropertyType.IsInstanceOfType(value))
            {
                prop.SetValue(comp, value);
            }
        }
    }
}
