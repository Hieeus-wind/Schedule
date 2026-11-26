using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ScheduleI.Core;
using ScheduleI.Player;
using ScheduleI.Housing;
using ScheduleI.Phone;
using ScheduleI.Depots;
using ScheduleI.Production;

namespace ScheduleI.Editor
{
    /// <summary>
    /// Programmatically builds Assets/_Project/Scenes/Dev_VerticalSlice.unity using the real FBXs/Prefabs
    /// from Assets/_Project/Prefabs/ and Assets/_Project/Art/Models/.
    /// </summary>
    public static class VerticalSliceSceneBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/Dev_VerticalSlice.unity";
        private const string PrefabsRoot = "Assets/_Project/Prefabs";
        private const string ModelsRoot = "Assets/_Project/Art/Models";

        [MenuItem("ScheduleI/Build Dev_VerticalSlice Scene")]
        public static void BuildDevVerticalSliceScene()
        {
            string sceneDir = Path.GetDirectoryName(ScenePath);
            if (!string.IsNullOrEmpty(sceneDir) && !Directory.Exists(sceneDir))
            {
                Directory.CreateDirectory(sceneDir);
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            BuildLightingAndEnvironment();
            BuildManagers();
            BuildPlayerRig();
            BuildPlayerBase();
            BuildLegalShops();
            BuildApartmentRow();
            BuildBlackMarketZone();
            BuildBasementNoSignalZone();
            BuildDepotsZone();

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (saved)
            {
                Debug.Log($"[VerticalSliceSceneBuilder] Built and saved {ScenePath} successfully!");
            }
            else
            {
                Debug.LogError($"[VerticalSliceSceneBuilder] Failed to save scene at {ScenePath}");
            }
        }

        private static void BuildLightingAndEnvironment()
        {
            GameObject envRoot = new GameObject("Environment");

            // URP Directional Light
            GameObject lightGo = new GameObject("Sun_DirectionalLight");
            lightGo.transform.SetParent(envRoot.transform, false);
            lightGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            Light sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.96f, 0.88f);
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;

            // Main Ground Plane
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Ground_Floor";
            floor.transform.SetParent(envRoot.transform, false);
            floor.transform.position = new Vector3(0f, -0.25f, 10f);
            floor.transform.localScale = new Vector3(120f, 0.5f, 120f);
            ApplySimpleUrpColor(floor, new Color(0.24f, 0.25f, 0.27f));

            // Player Base Concrete Pad
            GameObject basePad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            basePad.name = "PlayerBase_Pad";
            basePad.transform.SetParent(envRoot.transform, false);
            basePad.transform.position = new Vector3(0f, 0.02f, 0f);
            basePad.transform.localScale = new Vector3(14f, 0.04f, 12f);
            ApplySimpleUrpColor(basePad, new Color(0.36f, 0.35f, 0.33f));
        }

        private static void BuildManagers()
        {
            GameObject managers = new GameObject("_Managers");
            managers.AddComponent<GameDataRegistry>();
            managers.AddComponent<LocalizationManager>();
            managers.AddComponent<WorldClock>();
            managers.AddComponent<ServerAuthorityBus>();
            managers.AddComponent<SimpleAudioPlayer>();
            managers.AddComponent<NotificationService>();
            managers.AddComponent<OrderDepotManager>();
            managers.AddComponent<NPCScheduleSystem>();
            managers.AddComponent<PhoneOSController>();
        }

        private static void BuildPlayerRig()
        {
            GameObject player = new GameObject("Player_Rig");
            player.tag = "Player";
            player.transform.position = new Vector3(0f, 0.1f, -3.5f);

            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);

            var fps = player.AddComponent<FPSController>();
            var inv = player.AddComponent<InventorySystem>();
            var phoneHw = player.AddComponent<PhoneHardwareController>();

            // Camera Pivot + Main Camera
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(player.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            Camera cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 250f;
            cam.fieldOfView = 70f;
            camGo.AddComponent<AudioListener>();

            fps.playerCamera = cam;
            fps.inventorySystem = inv;

            // FPS Arms under Camera
            GameObject arms = InstantiateAsset("Characters/FPS_Arms", camGo.transform, new Vector3(0f, -0.22f, 0.32f), Quaternion.identity);
            arms.name = "FPS_Arms";
            var armsCtrl = EnsureComponent<FPSArmsController>(arms);
            fps.armsController = armsCtrl;
            Animator armsAnim = arms.GetComponentInChildren<Animator>();
            if (armsAnim != null)
            {
                armsCtrl.armsAnimator = armsAnim;
                phoneHw.fpsArmsAnimator = armsAnim;
            }
            Transform socketPhoneL = arms.transform.Find("Socket_Phone_L");
            if (socketPhoneL != null)
            {
                phoneHw.phoneSocketL = socketPhoneL;
            }

            // Seed starter items for immediate vertical slice testing
            inv.EnsureSlotsInitialized();
            inv.AddItem("verdis_seeds", 6);
            inv.AddItem("potting_soil", 6);
            inv.AddItem("growth_fertilizer", 4);
            inv.AddItem("cured_verdis", 6);
            inv.AddItem("mint_essence", 4);
            inv.AddItem("chili_extract", 2);
            inv.AddItem("baggie_pack", 10);
            inv.AddItem("bagged_verdis", 4, "Cool Mint Verdis Breeze", 4, "#52E5A8", 75f);
        }

        private static void BuildPlayerBase()
        {
            GameObject root = new GameObject("Zone_PlayerBase");

            // Charging Dock
            GameObject dock = InstantiateAsset("Props/PROP_ChargingDock", root.transform, new Vector3(-4.5f, 0.04f, -2.5f), Quaternion.identity);
            dock.name = "Base_ChargingDock";
            EnsureCollider(dock);
            EnsureComponent<ChargingDockInteractable>(dock);

            // Drop Box T1
            GameObject dropBox = InstantiateAsset("Depots/DropBox_T1", root.transform, new Vector3(5.2f, 0.04f, -3.0f), Quaternion.Euler(0f, -90f, 0f));
            dropBox.name = "Base_DropBox_T1";
            EnsureCollider(dropBox);
            var dbComp = EnsureComponent<DropBoxInteractable>(dropBox);
            dbComp.tier = 1;

            // 3 Grow Pots + Overhead Grow Light
            for (int i = 0; i < 3; i++)
            {
                GameObject pot = InstantiateAsset("Machines/MCH_GrowPot_T1", root.transform, new Vector3(-4.0f + i * 1.4f, 0.04f, 2.5f), Quaternion.identity);
                pot.name = $"Base_GrowPot_{i + 1}";
                EnsureCollider(pot);
                var growComp = EnsureComponent<GrowPotMachine>(pot);
                growComp.machineId = "mch_grow_pot_t1";
                growComp.displayName = $"Verdis Grow Pot #{i + 1}";
            }

            GameObject lightMch = InstantiateAsset("Machines/MCH_HalogenLight_T1", root.transform, new Vector3(-2.6f, 0.04f, 3.6f), Quaternion.identity);
            lightMch.name = "Base_GrowLight_T1";
            EnsureCollider(lightMch);
            var lightComp = EnsureComponent<MachineInteractable>(lightMch);
            lightComp.machineId = "mch_grow_light_t1";
            lightComp.displayName = "Halogen Grow Light T1";
            lightComp.isPowered = true;

            // Drying Rack (ProcessingMachine)
            GameObject dryingRack = InstantiateAsset("Machines/MCH_DryingRack_T1", root.transform, new Vector3(1.2f, 0.04f, 2.8f), Quaternion.identity);
            dryingRack.name = "Base_DryingRack_T1";
            EnsureCollider(dryingRack);
            var procComp = EnsureComponent<ProcessingMachine>(dryingRack);
            procComp.machineId = "mch_drying_rack_t1";
            procComp.displayName = "Drying & Curing Rack";
            procComp.defaultRecipeId = "rec_dry_verdis";

            // Mixing Station T2
            GameObject mixer = InstantiateAsset("Machines/MCH_MixingStation_T2", root.transform, new Vector3(3.4f, 0.04f, 2.8f), Quaternion.identity);
            mixer.name = "Base_MixingStation_T2";
            EnsureCollider(mixer);
            var mixComp = EnsureComponent<MixingStationMachine>(mixer);
            mixComp.machineId = "mch_mixing_station_t2";
            mixComp.displayName = "Mixing Station T2";

            // Packing Table
            GameObject packer = InstantiateAsset("Machines/MCH_SpeedBagTable_T2", root.transform, new Vector3(5.2f, 0.04f, 1.0f), Quaternion.Euler(0f, -90f, 0f));
            packer.name = "Base_PackingTable_T2";
            EnsureCollider(packer);
            var packComp = EnsureComponent<PackingTableMachine>(packer);
            packComp.machineId = "mch_speed_bag_table_t2";
            packComp.displayName = "Packing Table";

            // Storage Shelf
            GameObject shelf = InstantiateAsset("Machines/MCH_WireStorageShelf_T1", root.transform, new Vector3(-5.2f, 0.04f, 0.5f), Quaternion.Euler(0f, 90f, 0f));
            shelf.name = "Base_StorageShelf";
            EnsureCollider(shelf);
            var storage = EnsureComponent<StorageContainer>(shelf);
            storage.containerId = "base_shelf_01";
            storage.SetLabel("Base Supply Shelf");
        }

        private static void BuildLegalShops()
        {
            GameObject root = new GameObject("Zone_LegalShops");

            // 1. Garden Center
            GameObject garden = InstantiateAsset("Buildings/BLD_Shop_GardenCenter", root.transform, new Vector3(-20f, 0f, 16f), Quaternion.Euler(0f, 180f, 0f));
            garden.name = "Shop_GardenCenter";
            EnsureCollider(garden);
            var gardenDoor = EnsureComponent<NPCHomeDoor>(garden);
            gardenDoor.doorId = "door_shop_garden";
            gardenDoor.ownerNpcId = "npc_shop_garden";
            gardenDoor.displayNpcName = "Garden Center";
            gardenDoor.roomNumber = "S-01";
            gardenDoor.isPeepholeDoor = false;

            // 2. Hardware Store
            GameObject hardware = InstantiateAsset("Buildings/BLD_Shop_HardwareStore", root.transform, new Vector3(-8f, 0f, 16f), Quaternion.Euler(0f, 180f, 0f));
            hardware.name = "Shop_HardwareStore";
            EnsureCollider(hardware);
            var hwDoor = EnsureComponent<NPCHomeDoor>(hardware);
            hwDoor.doorId = "door_shop_hardware";
            hwDoor.ownerNpcId = "npc_shop_hardware";
            hwDoor.displayNpcName = "Hardware Store";
            hwDoor.roomNumber = "S-02";
            hwDoor.isPeepholeDoor = false;
        }

        private static void BuildApartmentRow()
        {
            GameObject root = new GameObject("Zone_ApartmentRow");

            var aptSpecs = new[]
            {
                new { name = "Apt_3A_Marco", doorId = "door_res_marco", npcId = "npc_cust_marco", display = "Marco", room = "3A" },
                new { name = "Apt_18_Chloe", doorId = "door_res_chloe", npcId = "npc_cust_chloe", display = "Chloe", room = "18" },
                new { name = "Apt_09_Devon", doorId = "door_res_devon", npcId = "npc_cust_devon", display = "Devon", room = "09" },
                new { name = "Apt_604_Mei",  doorId = "door_res_mei",   npcId = "npc_cust_mei",   display = "Mei",   room = "604" }
            };

            for (int i = 0; i < aptSpecs.Length; i++)
            {
                var spec = aptSpecs[i];
                Vector3 pos = new Vector3(8f + i * 7.5f, 0f, 16f);
                GameObject apt = InstantiateAsset("Buildings/House_ApartmentModule_A", root.transform, pos, Quaternion.Euler(0f, 180f, 0f));
                apt.name = spec.name;
                EnsureCollider(apt);

                var door = EnsureComponent<NPCHomeDoor>(apt);
                door.doorId = spec.doorId;
                door.ownerNpcId = spec.npcId;
                door.displayNpcName = spec.display;
                door.roomNumber = spec.room;
                door.isPeepholeDoor = false;
                door.isMetalDoor = false;

                // Place resident citizen behind door
                GameObject npc = InstantiateAsset("Characters/NPC_Base_Citizen", apt.transform, new Vector3(0f, 0f, -1.2f), Quaternion.identity);
                npc.name = $"NPC_{spec.display}";
                door.npcPrefabOrSceneInstance = npc;
            }
        }

        private static void BuildBlackMarketZone()
        {
            GameObject root = new GameObject("Zone_BlackMarket");

            GameObject bmBld = InstantiateAsset("Buildings/BLD_BM_ParkingGarage", root.transform, new Vector3(-24f, 0f, -6f), Quaternion.Euler(0f, 90f, 0f));
            bmBld.name = "BM_PeepholeDoor_FixerHung";
            EnsureCollider(bmBld);

            var bmDoor = EnsureComponent<NPCHomeDoor>(bmBld);
            bmDoor.doorId = "door_bm_fixer_hung";
            bmDoor.ownerNpcId = "npc_fixer_hung";
            bmDoor.displayNpcName = "Fixer Hung";
            bmDoor.roomNumber = "BM-01";
            bmDoor.isMetalDoor = true;
            bmDoor.isPeepholeDoor = true;
            bmDoor.factionId = "black_market";

            // Special NPC Fixer Hung behind peephole door
            GameObject fixer = InstantiateAsset("Characters/NPC_Special_Fixer_Hung", bmBld.transform, new Vector3(0f, 0f, -1.5f), Quaternion.identity);
            fixer.name = "NPC_Special_Fixer_Hung";
            bmDoor.npcPrefabOrSceneInstance = fixer;
        }

        private static void BuildBasementNoSignalZone()
        {
            GameObject root = new GameObject("Zone_BasementNoSignal");
            root.transform.position = new Vector3(-12f, 0f, -12f);

            // Visual marker floor for Basement Dead Zone
            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = "Basement_FloorPad";
            pad.transform.SetParent(root.transform, false);
            pad.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            pad.transform.localScale = new Vector3(10f, 0.06f, 10f);
            ApplySimpleUrpColor(pad, new Color(0.16f, 0.14f, 0.19f));

            // Trigger volume
            GameObject vol = new GameObject("Basement_NoSignalZone");
            vol.transform.SetParent(root.transform, false);
            vol.transform.localPosition = new Vector3(0f, 2f, 0f);
            var box = vol.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(10f, 4f, 10f);

            var zone = vol.AddComponent<NoSignalZone>();
            zone.zoneName = "Basement Dead Zone";
        }

        private static void BuildDepotsZone()
        {
            GameObject root = new GameObject("Zone_Depots");

            // 1. Station Locker
            GameObject locker = InstantiateAsset("Depots/DPT_Station_Locker", root.transform, new Vector3(16f, 0f, -4f), Quaternion.Euler(0f, -90f, 0f));
            locker.name = "Depot_Station_Locker";
            EnsureCollider(locker);
            var lockerComp = EnsureComponent<DepotInteractable>(locker);
            lockerComp.depotId = "depot_res_north_05";
            lockerComp.depotType = "station_locker";

            // 2. Loose Brick
            GameObject brick = InstantiateAsset("Depots/DPT_Loose_Brick", root.transform, new Vector3(16f, 0f, 1.5f), Quaternion.Euler(0f, -90f, 0f));
            brick.name = "Depot_Loose_Brick";
            EnsureCollider(brick);
            var brickComp = EnsureComponent<DepotInteractable>(brick);
            brickComp.depotId = "depot_res_north_01";
            brickComp.depotType = "loose_brick";

            // 3. Park Bin
            GameObject bin = InstantiateAsset("Depots/DPT_Park_Bin", root.transform, new Vector3(16f, 0f, 7.0f), Quaternion.Euler(0f, -90f, 0f));
            bin.name = "Depot_Park_Bin";
            EnsureCollider(bin);
            var binComp = EnsureComponent<DepotInteractable>(bin);
            binComp.depotId = "depot_res_north_02";
            binComp.depotType = "park_bin";
        }

        // ======================== HELPERS ========================

        private static GameObject InstantiateAsset(string relativeNoExt, Transform parent, Vector3 localPos, Quaternion localRot)
        {
            string prefabPath = $"{PrefabsRoot}/{relativeNoExt}.prefab";
            string fbxPath = $"{ModelsRoot}/{relativeNoExt}.fbx";

            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (asset == null)
            {
                asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            }

            GameObject instance;
            if (asset != null)
            {
                instance = (GameObject)PrefabUtility.InstantiatePrefab(asset);
                if (instance == null)
                {
                    instance = UnityEngine.Object.Instantiate(asset);
                }
            }
            else
            {
                Debug.LogWarning($"[VerticalSliceSceneBuilder] Missing asset '{prefabPath}' and '{fbxPath}', creating placeholder cube.");
                instance = GameObject.CreatePrimitive(PrimitiveType.Cube);
                instance.name = Path.GetFileName(relativeNoExt);
            }

            instance.transform.SetParent(parent, false);
            instance.transform.localPosition = localPos;
            instance.transform.localRotation = localRot;
            return instance;
        }

        private static T EnsureComponent<T>(GameObject go) where T : Component
        {
            T comp = go.GetComponent<T>();
            if (comp == null) comp = go.AddComponent<T>();
            return comp;
        }

        private static void EnsureCollider(GameObject go)
        {
            if (go.GetComponentInChildren<Collider>() != null) return;
            var box = go.AddComponent<BoxCollider>();
            Renderer[] rends = go.GetComponentsInChildren<Renderer>();
            if (rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                box.center = go.transform.InverseTransformPoint(b.center);
                box.size = Vector3.Max(b.size, new Vector3(0.4f, 0.4f, 0.4f));
            }
            else
            {
                box.center = new Vector3(0f, 0.5f, 0f);
                box.size = Vector3.one;
            }
        }

        private static void ApplySimpleUrpColor(GameObject go, Color color)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (shader == null) return;
            var mat = new Material(shader);
            mat.color = color;
            r.sharedMaterial = mat;
        }
    }
}
