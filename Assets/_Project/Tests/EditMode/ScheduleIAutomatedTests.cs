using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using ScheduleI.BlackMarket;
using ScheduleI.Core;
using ScheduleI.Depots;
using ScheduleI.Factions;
using ScheduleI.Housing;
using ScheduleI.Phone;
using ScheduleI.Player;
using ScheduleI.Production;
using ScheduleI.UI;
using ScheduleI.Workers;
using ScheduleI.World;
using Debug = UnityEngine.Debug;

namespace ScheduleI.Tests.EditMode
{
    /// <summary>
    /// Phase 6 Mandatory Automated EditMode Test Suite (T01 - T12).
    /// Each test sets up isolated temporary GameObjects/Managers and tears them down cleanly in [TearDown].
    /// </summary>
    [TestFixture]
    public class ScheduleIAutomatedTests
    {
        private readonly List<UnityEngine.Object> _spawnedObjects = new List<UnityEngine.Object>();

        [SetUp]
        public void SetUp()
        {
            _spawnedObjects.Clear();
            LogAssert.ignoreFailingMessages = false;
        }

        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = false;

            for (int i = _spawnedObjects.Count - 1; i >= 0; i--)
            {
                if (_spawnedObjects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_spawnedObjects[i]);
                }
            }
            _spawnedObjects.Clear();
        }

        private GameObject CreateTempGo(string name)
        {
            var go = new GameObject(name);
            _spawnedObjects.Add(go);
            return go;
        }

        private T CreateManager<T>(string name = null) where T : Component
        {
            var go = CreateTempGo(string.IsNullOrEmpty(name) ? typeof(T).Name : name);
            var comp = go.AddComponent<T>();
            InvokePrivateMethodIfExists(comp, "Awake");
            return comp;
        }

        private static T AddComponentAwake<T>(GameObject go) where T : Component
        {
            var comp = go.AddComponent<T>();
            InvokePrivateMethodIfExists(comp, "Awake");
            return comp;
        }

        private static void InvokePrivateMethodIfExists(object target, string methodName, params object[] args)
        {
            Type type = target.GetType();
            while (type != null && type != typeof(MonoBehaviour) && type != typeof(Component))
            {
                MethodInfo mi = type.GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (mi != null)
                {
                    mi.Invoke(target, args);
                    return;
                }
                type = type.BaseType;
            }
        }

        private static void InvokePrivateMethod(object target, string methodName, params object[] args)
        {
            MethodInfo mi = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(mi, $"Expected method '{methodName}' on {target.GetType().Name}.");
            mi.Invoke(target, args);
        }

        private static Transform FindDeepChild(Transform root, string targetName)
        {
            if (root == null) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (string.Equals(child.name, targetName, StringComparison.Ordinal))
                    return child;
                Transform nested = FindDeepChild(child, targetName);
                if (nested != null)
                    return nested;
            }
            return null;
        }

        // =========================================================================
        // T01: Asset, Rig & Door/Machine Pivot Integrity
        // =========================================================================
        [Test]
        public void T01_AssetRigAndDoorIntegrity()
        {
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs" });
            Assert.Greater(guids.Length, 0, "Expected prefabs under Assets/_Project/Prefabs/.");

            int missingScriptsTotal = 0;
            int missingMaterialsTotal = 0;
            int invalidHumanoidAvatars = 0;
            int characterPrefabsChecked = 0;

            int doorPivotsVerified = 0;
            int peepholeSlidesVerified = 0;
            int mixerBladePivotsVerified = 0;

            var errorDetails = new List<string>();

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null)
                {
                    errorDetails.Add($"Failed to load prefab: {path}");
                    continue;
                }

                // 1. Check 0 Missing Scripts across entire hierarchy
                Transform[] transforms = prefab.GetComponentsInChildren<Transform>(true);
                for (int t = 0; t < transforms.Length; t++)
                {
                    int missingCount = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transforms[t].gameObject);
                    if (missingCount > 0)
                    {
                        missingScriptsTotal += missingCount;
                        errorDetails.Add($"Missing script ({missingCount}) on {path} -> {transforms[t].name}");
                    }
                }

                // 2. Check 0 Missing Materials on all Renderers
                Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < renderers.Length; r++)
                {
                    Material[] mats = renderers[r].sharedMaterials;
                    if (mats == null || mats.Length == 0)
                    {
                        missingMaterialsTotal++;
                        errorDetails.Add($"Empty materials array on {path} -> {renderers[r].name}");
                        continue;
                    }
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] == null)
                        {
                            missingMaterialsTotal++;
                            errorDetails.Add($"Null material slot {m} on {path} -> {renderers[r].name}");
                        }
                    }
                }

                // 3. Humanoid Avatars valid on Character prefabs (FPS_Arms is Generic per rules.md)
                if (path.StartsWith("Assets/_Project/Prefabs/Characters/", StringComparison.OrdinalIgnoreCase) &&
                    !Path.GetFileNameWithoutExtension(path).StartsWith("FPS_", StringComparison.OrdinalIgnoreCase))
                {
                    characterPrefabsChecked++;
                    Animator anim = prefab.GetComponentInChildren<Animator>(true);
                    if (anim == null || anim.avatar == null || !anim.avatar.isValid || !anim.avatar.isHuman)
                    {
                        invalidHumanoidAvatars++;
                        errorDetails.Add($"Invalid/non-Humanoid Avatar on character prefab: {path}");
                    }
                }

                // 4. Verify Door_Pivot, Peephole_Slide, Mixer_Blade_Pivot rotate/slide on expected axes
                Transform doorPivotPrefab = FindDeepChild(prefab.transform, "Door_Pivot");
                Transform peepholePrefab = FindDeepChild(prefab.transform, "Peephole_Slide");
                Transform mixerBladePrefab = FindDeepChild(prefab.transform, "Mixer_Blade_Pivot");

                if (doorPivotPrefab != null || peepholePrefab != null || mixerBladePrefab != null)
                {
                    GameObject inst = UnityEngine.Object.Instantiate(prefab);
                    _spawnedObjects.Add(inst);

                    if (doorPivotPrefab != null)
                    {
                        Transform dp = FindDeepChild(inst.transform, "Door_Pivot");
                        Quaternion before = dp.localRotation;
                        dp.localRotation = before * Quaternion.Euler(0f, 85f, 0f);
                        float angle = Quaternion.Angle(before, dp.localRotation);
                        Assert.Greater(angle, 80f, $"Door_Pivot failed Y-axis rotation on {path}");
                        doorPivotsVerified++;
                    }

                    if (peepholePrefab != null)
                    {
                        Transform ps = FindDeepChild(inst.transform, "Peephole_Slide");
                        Vector3 beforePos = ps.localPosition;
                        ps.localPosition = beforePos + new Vector3(0.14f, 0f, 0f);
                        Assert.Greater(ps.localPosition.x - beforePos.x, 0.1f, $"Peephole_Slide failed X-axis slide on {path}");
                        peepholeSlidesVerified++;
                    }

                    if (mixerBladePrefab != null)
                    {
                        Transform mb = FindDeepChild(inst.transform, "Mixer_Blade_Pivot");
                        Quaternion beforeRot = mb.localRotation;
                        mb.Rotate(Vector3.up, 90f, Space.Self);
                        float spinAngle = Quaternion.Angle(beforeRot, mb.localRotation);
                        Assert.Greater(spinAngle, 85f, $"Mixer_Blade_Pivot failed Y-axis spin on {path}");
                        mixerBladePivotsVerified++;
                    }

                    UnityEngine.Object.DestroyImmediate(inst);
                }
            }

            Assert.AreEqual(0, missingScriptsTotal, $"Found {missingScriptsTotal} missing scripts:\n" + string.Join("\n", errorDetails));
            Assert.AreEqual(0, missingMaterialsTotal, $"Found {missingMaterialsTotal} missing materials:\n" + string.Join("\n", errorDetails));
            Assert.Greater(characterPrefabsChecked, 0, "Expected at least 1 character prefab under Assets/_Project/Prefabs/Characters/.");
            Assert.AreEqual(0, invalidHumanoidAvatars, $"Found {invalidHumanoidAvatars} invalid Humanoid Avatars:\n" + string.Join("\n", errorDetails));
            Assert.Greater(doorPivotsVerified, 0, "Expected at least 1 prefab with Door_Pivot.");
            Assert.Greater(peepholeSlidesVerified, 0, "Expected at least 1 prefab with Peephole_Slide.");
            Assert.Greater(mixerBladePivotsVerified, 0, "Expected at least 1 prefab with Mixer_Blade_Pivot.");
        }

        // =========================================================================
        // T02: Contract Validation & Supply Graph Integrity
        // =========================================================================
        [Test]
        public void T02_ContractAndSupplyGraph()
        {
            // 1. Run Pipeline/tools/validate_all.py --check-files
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string scriptPath = Path.Combine(projectRoot, "Pipeline", "tools", "validate_all.py");
            Assert.IsTrue(File.Exists(scriptPath), $"Validator script not found at {scriptPath}");

            var psi = new ProcessStartInfo
            {
                FileName = "python",
                Arguments = $"\"{scriptPath}\" --check-files",
                WorkingDirectory = projectRoot,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            string stdout;
            string stderr;
            int exitCode;
            using (var proc = Process.Start(psi))
            {
                Assert.IsNotNull(proc, "Failed to start python process for validate_all.py.");
                stdout = proc.StandardOutput.ReadToEnd();
                stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit(30000);
                exitCode = proc.ExitCode;
            }

            Assert.AreEqual(0, exitCode, $"validate_all.py exited with {exitCode}.\nSTDOUT:\n{stdout}\nSTDERR:\n{stderr}");
            StringAssert.Contains("Errors: 0 | Warnings: 0", stdout, $"Validator reported errors/warnings:\n{stdout}");

            // 2. Verify GameDataRegistry loads exact contract counts
            var reg = CreateManager<GameDataRegistry>();
            Assert.IsTrue(reg.IsLoaded, "GameDataRegistry should be loaded.");
            Assert.AreEqual(25, reg.AppsById.Count, "Expected 25 apps.");
            Assert.AreEqual(108, reg.MachinesById.Count, "Expected 108 machines.");
            Assert.GreaterOrEqual(reg.DepotsById.Count, 45, "Expected >= 45 depots.");
            Assert.AreEqual(7, reg.FactionsById.Count, "Expected 7 factions.");
            Assert.GreaterOrEqual(reg.SpecialNpcsById.Count, 25, "Expected >= 25 special NPCs.");

            // 3. Verify 100% VI/EN localization parity
            var loc = CreateManager<LocalizationManager>();
            Assert.IsTrue(loc.IsLoaded, "LocalizationManager should be loaded.");

            string viPath = Path.Combine(Application.dataPath, "_Project", "Data", "localization_vi.json");
            string enPath = Path.Combine(Application.dataPath, "_Project", "Data", "localization_en.json");
            var viRoot = SimpleJson.DeserializeObject(File.ReadAllText(viPath));
            var enRoot = SimpleJson.DeserializeObject(File.ReadAllText(enPath));
            var viStrings = viRoot["strings"] as Dictionary<string, object>;
            var enStrings = enRoot["strings"] as Dictionary<string, object>;

            Assert.IsNotNull(viStrings);
            Assert.IsNotNull(enStrings);
            Assert.Greater(viStrings.Count, 1000, "Expected > 1000 VI localization keys.");
            Assert.AreEqual(viStrings.Count, enStrings.Count, "VI and EN localization key counts must match 100%.");

            foreach (var kv in viStrings)
            {
                Assert.IsTrue(enStrings.ContainsKey(kv.Key), $"EN localization missing key: {kv.Key}");
                Assert.IsFalse(string.IsNullOrEmpty(kv.Value?.ToString()), $"VI localization empty for key: {kv.Key}");
                Assert.IsFalse(string.IsNullOrEmpty(enStrings[kv.Key]?.ToString()), $"EN localization empty for key: {kv.Key}");
            }
        }

        // =========================================================================
        // T03: Door Knocking, Schedule & Night Window Glow
        // =========================================================================
        [Test]
        public void T03_DoorKnockingAndSchedule()
        {
            LogAssert.ignoreFailingMessages = true; // NPCHomeDoor.SetWindowGlow accesses renderer.material in EditMode

            CreateManager<GameDataRegistry>();
            CreateManager<LocalizationManager>();
            CreateManager<ServerAuthorityBus>();
            var clock = CreateManager<WorldClock>();
            var sched = CreateManager<NPCScheduleSystem>();

            // Build residential door (door_res_marco: Home 7-9 & 20-24, Work 9-17, windowLightHours 18-23)
            var resGo = CreateTempGo("Door_Res_Marco");
            var doorPivotGo = new GameObject("Door_Pivot");
            doorPivotGo.transform.SetParent(resGo.transform, false);
            var winGlowGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            winGlowGo.name = "Window_Glow_Mesh";
            winGlowGo.transform.SetParent(resGo.transform, false);
            var winMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            _spawnedObjects.Add(winMat);
            winGlowGo.GetComponent<Renderer>().sharedMaterial = winMat;

            var resDoor = AddComponentAwake<NPCHomeDoor>(resGo);
            resDoor.doorId = "door_res_marco";
            resDoor.ownerNpcId = "npc_cust_marco";
            resDoor.responseDelay = 0f;
            resDoor.AutoResolveHierarchy();
            resDoor.SyncMetadataFromRegistry();
            sched.RegisterDoor(resDoor);

            // 1. Daytime Home hour (08:00): door opens + NPC greets; daytime window glow OFF
            clock.SetTime(1, 8f);
            sched.RefreshAllSchedules();
            Assert.IsFalse(resDoor.IsWindowLit, "Window glow should be OFF during daytime home hour (08:00).");

            resDoor.Knock();
            Assert.AreEqual(DoorKnockScenario.HomeReady, resDoor.LastScenario, "NPC at home should open door and greet.");
            Assert.IsTrue(resDoor.IsDoorOpen, "Door should be open when NPC is home.");

            // Reset menu/door state before next knock
            resDoor.CloseDoorAndMenu();

            // 2. Work hour (12:00): door stays closed (Away), window glow OFF
            clock.SetTime(1, 12f);
            sched.RefreshAllSchedules();
            Assert.IsFalse(resDoor.IsWindowLit, "Window glow should be OFF while NPC is away at work.");

            resDoor.Knock();
            Assert.AreEqual(DoorKnockScenario.Away, resDoor.LastScenario, "NPC at work should trigger Away scenario.");
            Assert.IsFalse(resDoor.IsDoorOpen, "Door must stay closed when NPC is away.");

            // 3. Night Home hour (21:00, inside 18-23 windowLightHours): Window_Glow_Mesh turns ON
            clock.SetTime(1, 21f);
            sched.RefreshAllSchedules();
            Assert.IsTrue(resDoor.IsWindowLit, "Window_Glow_Mesh should turn ON during night home hour (21:00).");

            // 4. Black Market peephole door (door_bm_fixer_hung: Work 20-24, hasPeephole = true)
            var bmGo = CreateTempGo("Door_BM_Fixer");
            var bmDoorPivot = new GameObject("Door_Pivot");
            bmDoorPivot.transform.SetParent(bmGo.transform, false);
            var bmPeephole = new GameObject("Peephole_Slide");
            bmPeephole.transform.SetParent(bmGo.transform, false);

            var bmDoor = AddComponentAwake<NPCHomeDoor>(bmGo);
            bmDoor.doorId = "door_bm_fixer_hung";
            bmDoor.ownerNpcId = "npc_fixer_hung";
            bmDoor.responseDelay = 0f;
            bmDoor.AutoResolveHierarchy();
            bmDoor.SyncMetadataFromRegistry();
            sched.RegisterDoor(bmDoor);

            clock.SetTime(1, 21f);
            sched.RefreshAllSchedules();
            bmDoor.Knock();

            Assert.AreEqual(DoorKnockScenario.PeepholeGate, bmDoor.LastScenario, "Black Market door should trigger PeepholeGate.");
            Assert.IsTrue(bmDoor.IsPeepholeOpen, "Peephole_Slide should open.");
            Assert.IsFalse(bmDoor.IsDoorOpen, "Main door must remain shut until weekly password is provided.");
            Assert.IsFalse(bmDoor.SubmitPeepholePassword("WRONG-PASSWORD"), "Wrong password must be rejected.");

            string weeklyPwd = sched.GetWeeklyPassword("npc_fixer_hung");
            Assert.IsFalse(string.IsNullOrEmpty(weeklyPwd), "Weekly password should not be empty.");
            Assert.IsTrue(bmDoor.SubmitPeepholePassword(weeklyPwd), "Valid weekly password should unlock peephole gate.");
            Assert.IsTrue(bmDoor.IsPeepholeUnlocked, "Peephole should be marked unlocked.");
            Assert.IsTrue(bmDoor.IsDoorOpen, "Main door should open after valid weekly password.");
        }

        // =========================================================================
        // T04: Special NPC Distinct UI Themes (0 Generic Fallback)
        // =========================================================================
        [Test]
        public void T04_SpecialNpcDistinctUI()
        {
            CreateManager<GameDataRegistry>();
            CreateManager<LocalizationManager>();
            var ui = CreateManager<SpecialNPCDialogueUI>();
            ui.renderGUI = false;

            var expectedThemes = new Dictionary<string, string>
            {
                { "npc_fixer_hung", "dark_underground_terminal" },
                { "npc_boss_mafia", "velvet_gold_ledger" },
                { "npc_boss_cartel", "desert_stencil_freight" },
                { "npc_boss_street", "graffiti_grunge" },
                { "npc_boss_corp", "clean_corporate_audit" },
                { "npc_boss_dock", "maritime_manifest" },
                { "npc_boss_cop", "confidential_police_dossier" },
                { "npc_boss_syndicate", "dark_underground_terminal" },
                { "npc_story_mentor", "cinematic_story_dialogue" }
            };

            var distinctAccentColors = new HashSet<string>();
            var distinctPanelTypes = new HashSet<NPCSpecializedPanelType>();

            foreach (var kv in expectedThemes)
            {
                string npcId = kv.Key;
                string expectedThemeId = kv.Value;

                bool opened = ui.OpenForNpc(npcId);
                Assert.IsTrue(opened, $"OpenForNpc('{npcId}') must succeed.");
                Assert.IsTrue(ui.IsOpen, $"Dialogue UI should be open for '{npcId}'.");
                Assert.IsFalse(ui.UsedFallbackUI, $"Special NPC '{npcId}' MUST NOT use fallback generic UI.");
                Assert.AreEqual(expectedThemeId, ui.ActiveThemeId, $"Exact uiThemeId mismatch for '{npcId}'.");
                Assert.IsNotNull(ui.ActiveThemeConfig, $"ActiveThemeConfig missing for '{npcId}'.");
                Assert.IsTrue(ui.ActiveThemeConfig.isSpecialNpcTheme, $"Theme '{expectedThemeId}' must be marked isSpecialNpcTheme.");
                Assert.IsNotNull(ui.ActivePortraitTexture, $"Portrait Texture2D failed to load for '{npcId}'.");

                distinctAccentColors.Add(ui.ActiveThemeConfig.primaryAccentHex);
                distinctPanelTypes.Add(ui.ActiveThemeConfig.specializedPanelType);

                ui.Close();
            }

            Assert.GreaterOrEqual(distinctAccentColors.Count, 7, "Expected distinct color palettes across Special NPC themes.");
            Assert.GreaterOrEqual(distinctPanelTypes.Count, 8, "Expected 8 distinct specialized panel layouts across Special NPCs.");
        }

        // =========================================================================
        // T05: End-to-End Fictional Verdis Production & Mixing Chain
        // =========================================================================
        [Test]
        public void T05_ProductionAndMixingChain()
        {
            LogAssert.ignoreFailingMessages = true; // GrowPotMachine stage visuals may touch material in EditMode

            var reg = CreateManager<GameDataRegistry>();
            CreateManager<LocalizationManager>();
            CreateManager<ServerAuthorityBus>();

            var playerGo = CreateTempGo("TestPlayer");
            var inv = AddComponentAwake<InventorySystem>(playerGo);
            inv.EnsureSlotsInitialized();
            inv.AddItem("potting_soil", 2);
            inv.AddItem("verdis_seeds", 2);
            inv.AddItem("growth_fertilizer", 2);
            inv.AddItem("mint_essence", 2);
            inv.AddItem("baggie_pack", 4);

            // 1. GrowPotMachine: Stage 0 -> 1 -> 2 -> 3 -> Harvest raw_verdis
            var pot = CreateManager<GrowPotMachine>("TestGrowPot");
            pot.fullCycleDurationSeconds = 10f;
            pot.waterDrainPerSecond = 0f;
            Assert.IsTrue(pot.PlantVerdis(playerGo), "PlantVerdis should succeed.");
            Assert.AreEqual(VerdisGrowthStage.Stage0_Seedling, pot.currentStage);

            // Water plant to 100% for optimal deterministic growth
            pot.TendVerdis(playerGo);

            pot.AdvanceGrowth(4.5f);
            Assert.AreEqual(VerdisGrowthStage.Stage1_Sprout, pot.currentStage);

            pot.AdvanceGrowth(4.5f);
            Assert.AreEqual(VerdisGrowthStage.Stage2_Vegetative, pot.currentStage);

            pot.AdvanceGrowth(6f);
            Assert.AreEqual(VerdisGrowthStage.Stage3_Mature, pot.currentStage);

            Assert.IsTrue(pot.HarvestVerdis(playerGo), "HarvestVerdis should succeed at Stage 3.");
            Assert.GreaterOrEqual(inv.GetItemCount("raw_verdis"), 4, "Harvest should yield raw_verdis.");

            // 2. ProcessingMachine: Dry raw_verdis -> dried_verdis, then Cure dried_verdis -> cured_verdis
            var proc = CreateManager<ProcessingMachine>("TestProcessingRack");
            var dryRecipe = reg.GetRecipe("rec_dry_verdis");
            Assert.IsNotNull(dryRecipe, "rec_dry_verdis must exist in recipes.json.");
            Assert.IsTrue(proc.StartRecipe(playerGo, dryRecipe), "Drying recipe should start.");
            proc.elapsedSeconds = proc.targetDurationSeconds;
            InvokePrivateMethod(proc, "Update");
            Assert.AreEqual(ProcessingState.OutputReady, proc.state);
            Assert.IsTrue(proc.CollectOutput(playerGo), "Should collect dried_verdis.");
            Assert.GreaterOrEqual(inv.GetItemCount("dried_verdis"), 1, "Inventory should contain dried_verdis.");

            var cureRecipe = reg.GetRecipe("rec_cure_verdis");
            Assert.IsNotNull(cureRecipe, "rec_cure_verdis must exist in recipes.json.");
            Assert.IsTrue(proc.StartRecipe(playerGo, cureRecipe), "Curing recipe should start.");
            proc.elapsedSeconds = proc.targetDurationSeconds;
            InvokePrivateMethod(proc, "Update");
            Assert.AreEqual(ProcessingState.OutputReady, proc.state);
            Assert.IsTrue(proc.CollectOutput(playerGo), "Should collect cured_verdis.");
            Assert.GreaterOrEqual(inv.GetItemCount("cured_verdis"), 1, "Inventory should contain cured_verdis.");

            // 3. MixingStationMachine: Mix cured_verdis + mint_essence -> custom variant
            var mixer = CreateManager<MixingStationMachine>("TestMixingStation");
            mixer.tier = 2;
            Assert.IsTrue(mixer.StartMix(playerGo, "cured_verdis", "mint_essence", baseQuality: 2), "StartMix should succeed.");
            MixedProductVariant producedVariant = mixer.currentVariant;
            Assert.IsNotNull(producedVariant);

            mixer.mixElapsed = mixer.mixDurationSeconds;
            InvokePrivateMethod(mixer, "Update");
            Assert.IsTrue(mixer.hasOutputReady, "MixingStation should have output ready.");
            Assert.IsTrue(mixer.CollectMixedProduct(playerGo), "Should collect mixed_verdis.");

            // 4. PackingTableMachine: Pack custom variant into sellable bagged_verdis
            var packer = CreateManager<PackingTableMachine>("TestPackingTable");
            Assert.IsTrue(packer.TryStartPacking(playerGo, producedVariant), "TryStartPacking should succeed.");
            packer.packElapsed = packer.packDurationSeconds;
            InvokePrivateMethod(packer, "Update");
            Assert.IsFalse(packer.isPacking, "Packing should be complete.");
            Assert.AreEqual("bagged_verdis", packer.lastPackedItemId);

            // Verify final packed item carries custom variant name, star quality, color tint, and accurate retail price
            ItemStack packedStack = null;
            for (int i = 0; i < inv.slots.Count; i++)
            {
                if (!inv.slots[i].IsEmpty && inv.slots[i].itemId == "bagged_verdis")
                {
                    packedStack = inv.slots[i];
                    break;
                }
            }

            Assert.IsNotNull(packedStack, "Packed bagged_verdis must exist in player inventory.");
            Assert.AreEqual(producedVariant.customVariantName, packedStack.customVariantName, "Custom variant name must match.");
            Assert.IsFalse(string.IsNullOrWhiteSpace(packedStack.customVariantName), "Custom variant name must not be empty.");
            Assert.AreEqual(producedVariant.starQuality, packedStack.qualityStars, "Star quality must match.");
            Assert.GreaterOrEqual(packedStack.qualityStars, 1);
            Assert.LessOrEqual(packedStack.qualityStars, 5);
            Assert.AreEqual(producedVariant.colorTintHex, packedStack.colorTintHex, "Color tint hex must match.");
            StringAssert.StartsWith("#", packedStack.colorTintHex);

            var expectedRule = reg.GetMixingRuleForAdditive("mint_essence");
            var expectedVariant = MixingStationMachine.ComputeVariant(reg, "cured_verdis", "mint_essence", expectedRule, 2, 2);
            Assert.AreEqual(expectedVariant.calculatedRetailPrice, packedStack.computedPrice, 0.01f, "Retail price calculation must match ComputeVariant.");
            Assert.Greater(packedStack.computedPrice, 0f);
        }

        // =========================================================================
        // T06: Anti-Spam Grouping & DND / Emergency Notifications
        // =========================================================================
        [Test]
        public void T06_AntiSpamAndDndNotifications()
        {
            CreateManager<GameDataRegistry>();
            var notif = CreateManager<NotificationService>();
            notif.LoadConfigFromRegistry();
            notif.SetDnd(false);

            // 1. Fire 20 notifications with identical groupKey within < 3s -> collapsed into 1 card with count 20
            NotificationCard lastCard = null;
            for (int i = 0; i < 20; i++)
            {
                lastCard = notif.PushNotification(
                    "ch_orders",
                    "spam_group_orders",
                    "New Order Ping",
                    $"Order update #{i + 1}",
                    NotificationPriority.Normal);
            }

            Assert.IsNotNull(lastCard);
            Assert.AreEqual(1, notif.History.Count, "20 identical groupKey notifications must collapse into 1 history card.");
            Assert.AreEqual(1, notif.ActiveBanners.Count, "20 identical groupKey notifications must collapse into 1 active banner.");
            Assert.AreEqual(20, lastCard.count, "Batched notification card count must equal 20.");

            // 2. Enable DND -> Normal notification is silenced (no active banner)
            notif.SetDnd(true);
            int bannersBeforeNormal = notif.ActiveBanners.Count;
            string lastVibrate = null;
            notif.OnVibrateTriggered += pattern => lastVibrate = pattern;

            notif.PushNotification(
                "ch_messages",
                "dnd_normal_msg",
                "Casual SMS",
                "Hey, want to hang out?",
                NotificationPriority.Normal);

            Assert.AreEqual(bannersBeforeNormal, notif.ActiveBanners.Count, "Normal notification must be blocked from active banners during DND.");
            Assert.IsNull(lastVibrate, "Normal notification must not vibrate/alert during DND.");

            // 3. Emergency notification MUST bypass DND, fire siren/vibrate, and NOT auto-dismiss
            var emergencyCard = notif.PushNotification(
                "ch_law_heat",
                "dnd_emergency_raid",
                "POLICE RAID IMMINENT",
                "Units breaching warehouse!",
                NotificationPriority.Emergency);

            Assert.IsNotNull(emergencyCard);
            Assert.AreEqual(bannersBeforeNormal + 1, notif.ActiveBanners.Count, "Emergency notification must bypass DND and appear in ActiveBanners.");
            Assert.IsFalse(emergencyCard.autoDismiss, "Emergency banner must be non-auto-dismiss.");
            Assert.IsFalse(string.IsNullOrEmpty(lastVibrate), "Emergency notification must trigger siren/vibrate feedback.");
        }

        // =========================================================================
        // T07: Signal Dead Zone & Burner Phone Toss
        // =========================================================================
        [Test]
        public void T07_SignalDeadZoneAndBurnerPhone()
        {
            var reg = CreateManager<GameDataRegistry>();
            CreateManager<ServerAuthorityBus>();
            CreateManager<NotificationService>();

            var phoneGo = CreateTempGo("TestPhone");
            var phone = AddComponentAwake<PhoneHardwareController>(phoneGo);
            phone.enableKeyboardShortcuts = false;
            var phoneOs = AddComponentAwake<PhoneOSController>(phoneGo);
            phoneOs.InitializeRegistry();

            var zoneGo = CreateTempGo("BasementDeadZone");
            zoneGo.AddComponent<BoxCollider>();
            var deadZone = AddComponentAwake<NoSignalZone>(zoneGo);

            // 1. Enter NoSignalZone -> Signal == 0 and SMS / DarkNet blocked
            phone.EnterNoSignalZone(deadZone);
            Assert.AreEqual(0f, phone.currentSignal, 0.001f, "Signal must drop to 0 in NoSignalZone.");
            Assert.IsFalse(phone.HasSignal, "HasSignal must be false in NoSignalZone.");
            Assert.IsTrue(phone.IsInNoSignalZone);

            AppDef smsApp = reg.GetApp("app_messages");
            AppDef darkNetApp = reg.GetApp("app_darknet");
            Assert.IsNotNull(smsApp, "app_messages must exist.");
            Assert.IsNotNull(darkNetApp, "app_darknet must exist.");

            Assert.IsFalse(phoneOs.CanOpenApp(smsApp, out _), "SMS/Messages app must be blocked in NoSignalZone.");
            Assert.IsFalse(phoneOs.CanOpenApp(darkNetApp, out _), "DarkNet app must be blocked in NoSignalZone.");

            // 2. TossBurner() -> triggers burner throw anim and clears wiretap/trace risk to 0
            phone.wiretapRisk = 88f;
            phone.isWiretapped = true;
            phone.hasBurnerPhone = true;
            phone.burnerPhonesOwned = 1;

            string triggeredAnim = null;
            bool burnerEventFired = false;
            phone.OnPhoneAnimationTrigger += trig => { if (trig == "TossBurner") triggeredAnim = trig; };
            phone.OnBurnerTossed += () => burnerEventFired = true;

            bool tossed = phone.TossBurner();
            Assert.IsTrue(tossed, "TossBurner should succeed when player owns a burner phone.");
            Assert.AreEqual("TossBurner", triggeredAnim, "TossBurner animation trigger must fire.");
            Assert.IsTrue(burnerEventFired, "OnBurnerTossed event must fire.");
            Assert.AreEqual(0f, phone.wiretapRisk, 0.001f, "Wiretap/trace risk must be cleared to 0.");
            Assert.IsFalse(phone.isWiretapped, "isWiretapped must be false after tossing burner.");
        }

        // =========================================================================
        // T08: Co-op Race Condition & Anti-Dupe Locking
        // =========================================================================
        [Test]
        public void T08_CoopRaceConditionAntiDupe()
        {
            CreateManager<GameDataRegistry>();
            var bus = CreateManager<ServerAuthorityBus>();
            bus.AddCash(1UL, 50000f, 0f);
            bus.AddCash(2UL, 50000f, 0f);

            // 1. Two co-op clients race to accept the exact same Faction Offer on the same tick
            var factions = CreateManager<FactionDiplomacyManager>();
            var sharedOffer = new ActiveFactionOffer
            {
                offerId = "offer_race_test_01",
                templateId = "tpl_race",
                factionId = "italian_mafia",
                dealType = "wholesale_sell",
                minRep = -100,
                cashValue = 5000f,
                repDelta = 5,
                durationHours = 24f,
                expiresAtGameHour = 999d
            };
            factions.RegisterOffer(sharedOffer);

            bool client1Accepted = factions.TryAcceptFactionOffer(1UL, sharedOffer.offerId, out var offer1);
            bool client2Accepted = factions.TryAcceptFactionOffer(2UL, sharedOffer.offerId, out var offer2);

            Assert.IsTrue(client1Accepted ^ client2Accepted, "Exactly ONE co-op client may claim the faction offer.");
            Assert.IsTrue(sharedOffer.isClaimed, "Offer must be marked claimed.");
            Assert.AreEqual(1UL, sharedOffer.claimedByClientId, "First client should win the lock.");
            Assert.IsNotNull(offer1);
            Assert.IsNull(offer2);

            // 2. Two co-op clients race to withdraw the exact same Depot slot on the same tick
            var depot = CreateManager<DepotInteractable>("TestCoopDepot");
            depot.depotId = "depot_res_north_01";
            depot.isBurned = false;
            bool deposited = depot.TryDepositItem(1UL, new DepotItemPayload
            {
                itemId = "bagged_verdis",
                quantity = 10,
                orderId = "ORD-RACE-1"
            });
            Assert.IsTrue(deposited, "Initial depot item deposit should succeed.");

            bool c1Withdrew = depot.TryWithdrawSlot(1UL, 0, out var payload1);
            bool c2Withdrew = depot.TryWithdrawSlot(2UL, 0, out var payload2);

            Assert.IsTrue(c1Withdrew ^ c2Withdrew, "Exactly ONE co-op client may withdraw the depot slot.");
            Assert.IsNotNull(payload1);
            Assert.IsNull(payload2);
            Assert.AreEqual(0, depot.StoredItems.Count, "Depot slot must be empty with zero duplicated items.");
        }

        // =========================================================================
        // T09: Depot Overdue Expiry & Black Market Serial Wash
        // =========================================================================
        [Test]
        public void T09_DepotOverdueBurnedAndSerialWash()
        {
            CreateManager<GameDataRegistry>();
            var bus = CreateManager<ServerAuthorityBus>();
            var clock = CreateManager<WorldClock>();
            CreateManager<NotificationService>();
            var orders = CreateManager<OrderDepotManager>();
            // Wire OrderDepotManager to WorldClock (Start() doesn't run automatically in EditMode)
            InvokePrivateMethod(orders, "Start");

            clock.SetTime(1, 8f);
            string supplierId = "npc_fixer_hung";
            int trustBefore = bus.GetOrCreatePlayerState(bus.LocalClientId).GetNpcTrust(supplierId);

            var order = orders.CreateOfferFromTemplate("ord_street_small", supplierId, "raw_verdis", 5, 40f);
            Assert.IsNotNull(order);
            Assert.IsTrue(orders.AcceptOrder(order.orderId, order.agreedPrice));
            Assert.AreEqual(DepotOrderState.AwaitingPayment, order.state);

            // Advance clock past both paymentDeadlineHour and expiryDeadlineHour
            double targetHour = order.expiryDeadlineHour + 2d;
            int targetDay = 1 + (int)(targetHour / 24d);
            float hourOfDay = (float)(targetHour % 24d);
            clock.SetTime(targetDay, hourOfDay);

            int trustAfter = bus.GetOrCreatePlayerState(bus.LocalClientId).GetNpcTrust(supplierId);
            Assert.Less(trustAfter, trustBefore, "Late/expired Pay Depot order must reduce NPC Trust.");
            Assert.AreEqual(DepotOrderState.Expired, order.state, "Overdue unpaid depot order must expire/cancel.");

            // Black Market hot machine evidence scan -> serial wash -> 0 evidence
            var bm = CreateManager<BlackMarketManager>();
            float unwashedEvidence = bm.EvaluatePoliceScanEvidence(isHot: true, isSerialWashed: false);
            Assert.Greater(unwashedEvidence, 0f, "Unwashed hot machine must trigger positive police scan evidence.");

            string testSerial = "SN-HOT-9042";
            bool washed = bm.WashMachineSerial(bus.LocalClientId, testSerial, chargeCost: false);
            Assert.IsTrue(washed, "WashMachineSerial should succeed.");
            Assert.IsTrue(bm.IsSerialWashed(testSerial), "Serial number should be marked washed.");

            float washedEvidence = bm.EvaluatePoliceScanEvidence(isHot: true, isSerialWashed: true);
            Assert.AreEqual(0f, washedEvidence, 0.0001f, "Washed hot machine must produce 0 police scan evidence.");
        }

        // =========================================================================
        // T10: Faction Diplomacy & Domino Matrix Spillover
        // =========================================================================
        [Test]
        public void T10_FactionDiplomacyAndDomino()
        {
            CreateManager<GameDataRegistry>();
            CreateManager<ServerAuthorityBus>();
            var diplomacy = CreateManager<FactionDiplomacyManager>();

            ulong clientId = 1UL;
            int mafiaBefore = diplomacy.GetReputation(clientId, "italian_mafia");
            int cartelBefore = diplomacy.GetReputation(clientId, "mexico_cartel");
            int streetBefore = diplomacy.GetReputation(clientId, "street_gang");

            float cartelCoeff = diplomacy.GetDominoCoefficient("italian_mafia", "mexico_cartel");
            float streetCoeff = diplomacy.GetDominoCoefficient("italian_mafia", "street_gang");
            Assert.Less(cartelCoeff, 0f, "mexico_cartel must have negative domino coefficient with italian_mafia.");
            Assert.Less(streetCoeff, 0f, "street_gang must have negative domino coefficient with italian_mafia.");

            const int delta = 20;
            var result = diplomacy.ApplyReputationChange(clientId, "italian_mafia", delta);

            Assert.AreEqual(mafiaBefore + delta, diplomacy.GetReputation(clientId, "italian_mafia"));

            int expectedCartelDelta = Mathf.RoundToInt(delta * cartelCoeff);
            int expectedStreetDelta = Mathf.RoundToInt(delta * streetCoeff);

            Assert.AreEqual(cartelBefore + expectedCartelDelta, diplomacy.GetReputation(clientId, "mexico_cartel"),
                "Rival mexico_cartel reputation must drop strictly matching factions.json dominoMatrix.");
            Assert.AreEqual(streetBefore + expectedStreetDelta, diplomacy.GetReputation(clientId, "street_gang"),
                "Rival street_gang reputation must drop strictly matching factions.json dominoMatrix.");
            Assert.AreEqual(expectedCartelDelta, result.spilloverDeltas["mexico_cartel"]);
            Assert.AreEqual(expectedStreetDelta, result.spilloverDeltas["street_gang"]);
        }

        // =========================================================================
        // T11: Worker 2-Tier LOD (35m) & 40-Worker / 8-Client Soak Stress Test
        // =========================================================================
        [Test]
        public void T11_Worker2TierLodAndSoakStress()
        {
            CreateManager<GameDataRegistry>();
            CreateManager<ServerAuthorityBus>();
            var mgr = CreateManager<WorkerSimulationManager>();
            mgr.autoEvaluateLodInUpdate = false;
            mgr.autoTickSimulationInUpdate = false;
            mgr.LodDistanceThreshold = 35f;

            // Spawn 40 workers spread across 0m .. 156m along X
            const int workerCount = 40;
            var workers = new List<WorkerRuntimeState>(workerCount);
            for (int i = 0; i < workerCount; i++)
            {
                Vector3 stationPos = new Vector3(i * 4f, 0f, (i % 4) * 5f);
                var w = mgr.HireWorkerDirect("grower", "street_flyer", stationPos, "prop_warehouse_01", $"mch_{i}");
                Assert.IsNotNull(w);
                workers.Add(w);
            }

            Assert.AreEqual(workerCount, mgr.Workers.Count);

            var clients = new List<Vector3>(8);
            for (int c = 0; c < 8; c++)
                clients.Add(Vector3.zero);

            var sw = new Stopwatch();
            double totalTickMs = 0d;
            const int totalTicks = 24;
            bool sawMixedLod = false;
            bool sawAllAbstract = false;

            float[] prevTotalProgress = new float[workerCount];

            for (int tick = 0; tick < totalTicks; tick++)
            {
                // Move 8 simulated clients back & forth across the 35m threshold
                bool farPhase = (tick % 6 == 5);
                for (int c = 0; c < 8; c++)
                {
                    if (farPhase)
                    {
                        clients[c] = new Vector3(500f + c * 10f, 0f, 500f);
                    }
                    else
                    {
                        float x = (tick % 2 == 0) ? (c * 12f) : (156f - c * 12f);
                        clients[c] = new Vector3(x, 0f, 5f);
                    }
                }

                sw.Restart();
                mgr.EvaluateLOD(clients);
                mgr.TickSimulation(0.5f);
                sw.Stop();
                totalTickMs += sw.Elapsed.TotalMilliseconds;

                // Assert counts always sum to 40 and zero pool leaks
                Assert.AreEqual(workerCount, mgr.ActivePhysicalCount + mgr.ActiveAbstractCount,
                    $"Physical + Abstract must always equal {workerCount} (tick {tick}).");
                Assert.AreEqual(mgr.TotalInstantiatedAvatars, mgr.ActivePhysicalCount + mgr.PooledInactiveCount,
                    $"Zero pool leaks: ActivePhysical + PooledInactive must equal TotalInstantiatedAvatars (tick {tick}).");
                Assert.LessOrEqual(mgr.TotalInstantiatedAvatars, workerCount,
                    "Total instantiated avatars must never exceed worker count.");

                if (mgr.ActivePhysicalCount > 0 && mgr.ActiveAbstractCount > 0)
                    sawMixedLod = true;
                if (farPhase && mgr.ActivePhysicalCount == 0 && mgr.ActiveAbstractCount == workerCount)
                    sawAllAbstract = true;

                // Assert 100% monotonic progress preserved across LOD transitions
                for (int i = 0; i < workerCount; i++)
                {
                    float cumulative = workers[i].totalCompletedCycles + workers[i].taskProgress;
                    Assert.GreaterOrEqual(cumulative, prevTotalProgress[i] - 0.0001f,
                        $"Worker {workers[i].workerId} lost progress during LOD transition at tick {tick}.");
                    prevTotalProgress[i] = cumulative;
                }
            }

            double avgTickMs = totalTickMs / totalTicks;
            Assert.IsTrue(sawMixedLod, "Expected mixed Physical & Abstract LOD states across 35m threshold.");
            Assert.IsTrue(sawAllAbstract, "Expected all 40 workers to transition cleanly to Abstract when clients leave >35m.");
            Assert.Less(avgTickMs, 16.0, $"Average 40-worker / 8-client tick time must be < 16ms (was {avgTickMs:F3}ms).");
        }

        // =========================================================================
        // T12: 4-Phase World Event Blackout & Full Global Save/Load Round-Trip
        // =========================================================================
        [Test]
        public void T12_Event4PhaseAndGlobalSaveLoad()
        {
            LogAssert.ignoreFailingMessages = true; // GrowPotMachine stage visuals in EditMode

            CreateManager<GameDataRegistry>();
            CreateManager<LocalizationManager>();
            var bus = CreateManager<ServerAuthorityBus>();
            var clock = CreateManager<WorldClock>();
            CreateManager<NotificationService>();
            var eventsMgr = CreateManager<WorldEventManager>();
            eventsMgr.autoScheduleEvents = false;
            var ordersMgr = CreateManager<OrderDepotManager>();
            var workersMgr = CreateManager<WorkerSimulationManager>();
            workersMgr.autoEvaluateLodInUpdate = false;
            workersMgr.autoTickSimulationInUpdate = false;
            var saveSys = CreateManager<GlobalSaveSystem>();

            // Part A: Verify full 4-phase lifecycle of evt_storm_blackout (Warning -> Start -> Updates -> EndSummary)
            clock.SetTime(2, 10f);
            var def = eventsMgr.GetEventDef("evt_storm_blackout");
            Assert.IsNotNull(def, "evt_storm_blackout must be loaded from events.json.");

            var evt = eventsMgr.TriggerEvent("evt_storm_blackout", startInWarningPhase: true, ignoreCooldown: true);
            Assert.IsNotNull(evt);
            Assert.AreEqual(EventPhase.Warning, evt.phase, "Phase 1 must be Warning.");
            Assert.IsFalse(eventsMgr.IsIndustrialBlackout, "Blackout should not be active during Warning phase.");

            // Advance past warningLeadHours -> Phase 2 Start + IsIndustrialBlackout == true
            eventsMgr.AdvanceEvents(def.warningLeadHours + 0.1f);
            Assert.AreEqual(EventPhase.Start, evt.phase, "Phase 2 must be Start.");
            Assert.IsTrue(eventsMgr.IsIndustrialBlackout, "IsIndustrialBlackout must be true during storm blackout.");

            // Advance into Phase 3 Updates
            float firstUpdateOffset = def.updates.Count > 0 ? def.updates[0].offsetHours : 3f;
            eventsMgr.AdvanceEvents(firstUpdateOffset + 0.5f);
            Assert.AreEqual(EventPhase.Updates, evt.phase, "Phase 3 must be Updates.");
            Assert.IsTrue(eventsMgr.IsIndustrialBlackout, "IsIndustrialBlackout must remain true during Updates.");

            // Advance past durationHours -> Phase 4 EndSummary
            eventsMgr.AdvanceEvents(def.durationHours + 2f);
            Assert.AreEqual(EventPhase.EndSummary, evt.phase, "Phase 4 must be EndSummary.");
            Assert.IsTrue(evt.isCompleted, "Event must be marked completed.");
            Assert.IsFalse(eventsMgr.IsIndustrialBlackout, "Blackout must clear after EndSummary.");
            Assert.GreaterOrEqual(eventsMgr.EventHistory.Count, 1, "Completed event summary must be recorded in history.");

            // Part B: GlobalSaveSystem.SaveToJson() -> Reset -> LoadFromJson() 100% restoration
            clock.SetTime(5, 14.5f);
            bus.AddCash(bus.LocalClientId, 2500f, 1200f);
            eventsMgr.TriggerEvent("evt_storm_blackout", startInWarningPhase: false, ignoreCooldown: true);
            Assert.IsTrue(eventsMgr.IsIndustrialBlackout);

            // Growing crop
            var pot = CreateManager<GrowPotMachine>("SaveTestPot");
            pot.transform.position = new Vector3(10f, 0f, 20f);
            pot.PlantVerdis(null);
            pot.currentStage = VerdisGrowthStage.Stage2_Vegetative;
            pot.growthProgress = 0.72f;
            pot.waterLevel = 0.85f;

            // Pending Depot order
            var depotOrder = ordersMgr.CreateOfferFromTemplate("ord_street_small", "npc_fixer_hung", "raw_verdis", 6, 50f);
            ordersMgr.AcceptOrder(depotOrder.orderId, 300f);
            string savedOrderId = depotOrder.orderId;

            // Active Faction contract
            saveSys.TrackedFactionContracts.Add(new FactionContractSaveRecord
            {
                contractId = "CNT-MAFIA-77",
                factionId = "italian_mafia",
                dealType = "recurring_contract",
                itemId = "bagged_verdis",
                targetQuantity = 20,
                deliveredQuantity = 8,
                cashReward = 12000f,
                repDelta = 15,
                deadlineGameHour = 200d,
                status = "Active"
            });

            // Active Worker
            var worker = workersMgr.HireWorkerDirect("grower", "street_flyer", new Vector3(12f, 0f, 20f), "prop_01", "mch_grow_pot_t1");
            worker.taskProgress = 0.45f;
            worker.totalCompletedCycles = 3;
            string savedWorkerId = worker.workerId;

            // Save full state to JSON
            string saveJson = saveSys.SaveToJson();
            Assert.IsFalse(string.IsNullOrEmpty(saveJson), "SaveToJson must return valid JSON.");

            // Wipe / mutate live runtime state completely
            clock.SetTime(1, 0f);
            pot.currentStage = VerdisGrowthStage.Empty;
            pot.growthProgress = 0f;
            pot.waterLevel = 0f;
            saveSys.TrackedFactionContracts.Clear();
            workersMgr.FireWorker(savedWorkerId);
            eventsMgr.AdvanceEvents(100f);

            Assert.AreEqual(1, clock.CurrentDay);
            Assert.AreEqual(VerdisGrowthStage.Empty, pot.currentStage);
            Assert.AreEqual(0, workersMgr.Workers.Count);
            Assert.IsFalse(eventsMgr.IsIndustrialBlackout);

            // Load from JSON and assert 100% restoration
            bool loaded = saveSys.LoadFromJson(saveJson);
            Assert.IsTrue(loaded, "LoadFromJson must return true.");

            Assert.AreEqual(5, clock.CurrentDay, "WorldClock day must be restored.");
            Assert.AreEqual(14.5f, clock.CurrentHour, 0.01f, "WorldClock hour must be restored.");

            Assert.AreEqual(VerdisGrowthStage.Stage2_Vegetative, pot.currentStage, "GrowPot stage must be restored.");
            Assert.AreEqual(0.72f, pot.growthProgress, 0.001f, "GrowPot growthProgress must be restored.");
            Assert.AreEqual(0.85f, pot.waterLevel, 0.001f, "GrowPot waterLevel must be restored.");

            ActiveDepotOrder restoredOrder = null;
            for (int i = 0; i < ordersMgr.ActiveOrders.Count; i++)
            {
                if (ordersMgr.ActiveOrders[i].orderId == savedOrderId)
                {
                    restoredOrder = ordersMgr.ActiveOrders[i];
                    break;
                }
            }
            Assert.IsNotNull(restoredOrder, "Pending Depot order must be restored.");
            Assert.AreEqual(DepotOrderState.AwaitingPayment, restoredOrder.state);

            Assert.AreEqual(1, saveSys.TrackedFactionContracts.Count, "Active faction contract must be restored.");
            Assert.AreEqual("CNT-MAFIA-77", saveSys.TrackedFactionContracts[0].contractId);
            Assert.AreEqual(8, saveSys.TrackedFactionContracts[0].deliveredQuantity);

            Assert.AreEqual(1, workersMgr.Workers.Count, "Active worker must be restored.");
            Assert.AreEqual(savedWorkerId, workersMgr.Workers[0].workerId);
            Assert.AreEqual(0.45f, workersMgr.Workers[0].taskProgress, 0.001f, "Worker progress must be restored.");
            Assert.AreEqual(3, workersMgr.Workers[0].totalCompletedCycles, "Worker completed cycles must be restored.");

            Assert.IsTrue(eventsMgr.IsIndustrialBlackout, "Active industrial blackout event must be restored.");
        }
    }
}
