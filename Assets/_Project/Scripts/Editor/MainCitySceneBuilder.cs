using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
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
    /// Programmatically builds and saves Assets/_Project/Scenes/MainCity.unity using the real 313 Prefabs
    /// in Assets/_Project/Prefabs/ and the gameplay JSON definitions in Assets/_Project/Data/.
    /// Covers all 10 districts, all 17 legal shopfronts + 3 suppliers, all 5 mobile Black Market locations
    /// with secret signal lamps, all 7 Faction HQs, all 45 Depot points, Industrial Player Base,
    /// Docks/Harbor, Sewers NoSignalZone, and full _Managers + Player Rig setup.
    /// </summary>
    public static class MainCitySceneBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/MainCity.unity";
        private const string PrefabsRoot = "Assets/_Project/Prefabs";
        private const string ModelsRoot = "Assets/_Project/Art/Models";
        private const string DataRoot = "Assets/_Project/Data";

        private static readonly StaticEditorFlags CityStaticFlags =
            StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic;

        // District anchor centers aligned with depots.json positionHint coordinates
        private static readonly Dictionary<string, Vector3> DistrictCenters = new Dictionary<string, Vector3>(StringComparer.Ordinal)
        {
            { "residential_north", new Vector3(-125f, 0f, 220f) },
            { "downtown",          new Vector3(12f,   0f, 28f) },
            { "industrial_east",   new Vector3(222f,  0f, 62f) },
            { "docks",             new Vector3(142f,  0f, -176f) },
            { "sewers",            new Vector3(10f,  -6f, -20f) },
            { "old_town",          new Vector3(-98f,  0f, -74f) },
            { "highway_strip",     new Vector3(160f,  0f, 238f) },
            { "chinatown_market",  new Vector3(-42f,  0f, 134f) },
            { "suburbs",           new Vector3(-250f, 0f, 84f) },
            { "rail_yard",         new Vector3(80f,   0f, 162f) }
        };

        // Reflection-attached Phase 4 & 5 manager type names so this builder compiles cleanly regardless of peer status
        private static readonly string[] ReflectionManagerTypeNames =
        {
            "ExtendedPhoneAppsBootstrap",
            "BlackMarketManager",
            "FactionDiplomacyManager",
            "GridPlacementSystem",
            "UtilityGridManager",
            "SecuritySystemManager",
            "FullProductionChainsManager",
            "WorkerSimulationManager",
            "WeatherSystem",
            "WorldEventManager",
            "RealEstateManager",
            "GlobalSaveSystem",
            "NPCUIThemeRegistry",
            "SpecialNPCDialogueUI",
            "NegotiationMinigame",
            "SpecialScreenOverlays"
        };

        [MenuItem("ScheduleI/Build MainCity Scene")]
        public static void BuildMainCityScene()
        {
            string sceneDir = Path.GetDirectoryName(ScenePath);
            if (!string.IsNullOrEmpty(sceneDir) && !Directory.Exists(sceneDir))
            {
                Directory.CreateDirectory(sceneDir);
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Load gameplay JSON datasets directly from Assets/_Project/Data/
            DepotsFile depotsData = LoadJsonData<DepotsFile>("depots.json");
            ShopsSuppliersFile shopsData = LoadJsonData<ShopsSuppliersFile>("shops_suppliers.json");
            FactionsFile factionsData = LoadJsonData<FactionsFile>("factions.json");
            BmFileDto blackMarketData = LoadJsonData<BmFileDto>("blackmarket.json");
            NpcHousesSchedulesFile housesData = LoadJsonData<NpcHousesSchedulesFile>("npc_houses_schedules.json");

            BuildManagers();
            BuildLightingRoadsAndDistricts();
            BuildIndustrialPlayerBase();
            BuildResidentialDistrict(housesData);
            BuildCommercialDistrict(shopsData);
            BuildDocksHarborAndSewers();
            BuildBlackMarketLocations(blackMarketData);
            BuildFactionHeadquarters(factionsData);
            int depotCount = BuildAllDepots(depotsData);
            BuildWorldLootProps();
            BuildPlayerRig();

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (saved)
            {
                Debug.Log($"[MainCitySceneBuilder] Built and saved {ScenePath} successfully! (10 districts, {depotCount} depots)");
            }
            else
            {
                Debug.LogError($"[MainCitySceneBuilder] Failed to save scene at {ScenePath}");
            }
        }

        // ======================== 1. MANAGERS ========================

        private static void BuildManagers()
        {
            GameObject managers = new GameObject("_Managers");

            // Direct-typed Phase 3 Core, Phone, Depot & Housing managers
            managers.AddComponent<GameDataRegistry>();
            managers.AddComponent<LocalizationManager>();
            managers.AddComponent<WorldClock>();
            managers.AddComponent<ServerAuthorityBus>();
            managers.AddComponent<SimpleAudioPlayer>();
            managers.AddComponent<NotificationService>();
            managers.AddComponent<OrderDepotManager>();
            managers.AddComponent<NPCScheduleSystem>();
            managers.AddComponent<PhoneOSController>();

            // Reflection-safe Phase 4 & 5 managers (BlackMarket, Factions, Automation, Workers, Weather, Events, RealEstate, UI, Save)
            int attachedExtras = 0;
            for (int i = 0; i < ReflectionManagerTypeNames.Length; i++)
            {
                if (AddComponentByTypeName(managers, ReflectionManagerTypeNames[i]) != null)
                {
                    attachedExtras++;
                }
            }

            Debug.Log($"[MainCitySceneBuilder] _Managers initialized (9 core + {attachedExtras}/{ReflectionManagerTypeNames.Length} Phase 4/5 managers).");
        }

        // ======================== 2. LIGHTING, ROADS & 10 DISTRICTS ========================

        private static void BuildLightingRoadsAndDistricts()
        {
            GameObject envRoot = new GameObject("Environment");

            // URP Directional Light (Sun)
            GameObject lightGo = new GameObject("Sun_DirectionalLight");
            lightGo.transform.SetParent(envRoot.transform, false);
            lightGo.transform.rotation = Quaternion.Euler(46f, -32f, 0f);
            Light sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.96f, 0.89f);
            sun.intensity = 1.3f;
            sun.shadows = LightShadows.Soft;

            // Main City Base Ground Slab covering all 10 districts
            GameObject cityGround = CreateStaticBox(
                "City_Ground_Terrain",
                envRoot.transform,
                new Vector3(-10f, -0.5f, 30f),
                new Vector3(720f, 1.0f, 640f),
                new Color(0.22f, 0.23f, 0.25f));
            SetStaticFlagsRecursive(cityGround, CityStaticFlags);

            // District Pads for all 10 Districts
            GameObject padsRoot = new GameObject("District_GroundPads");
            padsRoot.transform.SetParent(envRoot.transform, false);

            CreateDistrictPad(padsRoot.transform, "Pad_ResidentialNorth", new Vector3(-125f, 0.02f, 220f), new Vector3(130f, 0.04f, 115f), new Color(0.28f, 0.31f, 0.27f));
            CreateDistrictPad(padsRoot.transform, "Pad_Downtown",         new Vector3(12f,   0.02f, 28f),  new Vector3(125f, 0.04f, 110f), new Color(0.30f, 0.31f, 0.34f));
            CreateDistrictPad(padsRoot.transform, "Pad_IndustrialEast",   new Vector3(222f,  0.02f, 62f),  new Vector3(120f, 0.04f, 125f), new Color(0.29f, 0.28f, 0.26f));
            CreateDistrictPad(padsRoot.transform, "Pad_DocksHarbor",      new Vector3(142f,  0.02f, -176f),new Vector3(145f, 0.04f, 105f), new Color(0.27f, 0.29f, 0.31f));
            CreateDistrictPad(padsRoot.transform, "Pad_OldTown",          new Vector3(-98f,  0.02f, -74f), new Vector3(115f, 0.04f, 120f), new Color(0.33f, 0.30f, 0.27f));
            CreateDistrictPad(padsRoot.transform, "Pad_HighwayStrip",     new Vector3(160f,  0.02f, 238f), new Vector3(135f, 0.04f, 90f),  new Color(0.26f, 0.26f, 0.26f));
            CreateDistrictPad(padsRoot.transform, "Pad_ChinatownMarket",  new Vector3(-42f,  0.02f, 134f), new Vector3(90f,  0.04f, 95f),  new Color(0.32f, 0.27f, 0.26f));
            CreateDistrictPad(padsRoot.transform, "Pad_Suburbs",          new Vector3(-250f, 0.02f, 84f),  new Vector3(115f, 0.04f, 110f), new Color(0.26f, 0.33f, 0.25f));
            CreateDistrictPad(padsRoot.transform, "Pad_RailYard",         new Vector3(80f,   0.02f, 162f), new Vector3(105f, 0.04f, 95f),  new Color(0.27f, 0.26f, 0.25f));

            // Arterial Roads & Sidewalks Network (Occlusion Static)
            GameObject roadsRoot = new GameObject("Roads_And_Sidewalks");
            roadsRoot.transform.SetParent(envRoot.transform, false);

            // North-South Central Avenue (x = 0)
            CreateRoadWithSidewalks(roadsRoot.transform, "Road_NS_CentralAve", new Vector3(0f, 0.05f, 30f), 12f, 540f, true);
            // East-West Main Boulevard (z = 62) connecting Suburbs -> Downtown -> Industrial East
            CreateRoadWithSidewalks(roadsRoot.transform, "Road_EW_MainBlvd", new Vector3(-10f, 0.05f, 62f), 12f, 580f, false);
            // Northern Ring Road (z = 220) connecting Residential North -> Rail Yard -> Highway Strip
            CreateRoadWithSidewalks(roadsRoot.transform, "Road_EW_NorthRing", new Vector3(20f, 0.05f, 220f), 10f, 440f, false);
            // Southern Harbor Road (z = -125) connecting Old Town -> Docks
            CreateRoadWithSidewalks(roadsRoot.transform, "Road_EW_HarborWay", new Vector3(20f, 0.05f, -125f), 10f, 340f, false);
            // East Industrial Spine (x = 180) connecting Highway Strip -> Industrial East -> Docks
            CreateRoadWithSidewalks(roadsRoot.transform, "Road_NS_EastIndustrial", new Vector3(180f, 0.05f, 30f), 10f, 460f, true);
            // West Residential Spine (x = -125) connecting Residential North -> Suburbs -> Old Town
            CreateRoadWithSidewalks(roadsRoot.transform, "Road_NS_WestResidential", new Vector3(-125f, 0.05f, 65f), 10f, 380f, true);

            SetStaticFlagsRecursive(roadsRoot, CityStaticFlags);
        }

        // ======================== 3. INDUSTRIAL ZONE (PLAYER BASE + MACHINES + UTILITIES) ========================

        private static void BuildIndustrialPlayerBase()
        {
            GameObject root = new GameObject("Zone_Industrial_PlayerBase");
            Vector3 origin = new Vector3(212f, 0f, 56f);
            root.transform.position = origin;

            // Reinforced Warehouse Concrete Pad
            GameObject basePad = CreateStaticBox(
                "Warehouse_FloorPad",
                root.transform,
                new Vector3(0f, 0.04f, 0f),
                new Vector3(22f, 0.08f, 18f),
                new Color(0.37f, 0.36f, 0.34f));
            SetStaticFlagsRecursive(basePad, CityStaticFlags);

            // Charging Dock
            GameObject dock = InstantiateAsset("Props/PROP_ChargingDock", root.transform, new Vector3(-7.5f, 0.08f, -5.5f), Quaternion.identity);
            dock.name = "Base_ChargingDock";
            EnsureCollider(dock);
            EnsureComponent<ChargingDockInteractable>(dock);

            // Drop Box T1 (Delivery Receiver)
            GameObject dropBox = InstantiateAsset("Depots/DropBox_T1", root.transform, new Vector3(8.5f, 0.08f, -6.5f), Quaternion.Euler(0f, -90f, 0f));
            dropBox.name = "Base_DropBox_T1";
            EnsureCollider(dropBox);
            var dbComp = EnsureComponent<DropBoxInteractable>(dropBox);
            dbComp.tier = 1;

            // 4 Grow Pots + Grow Lights
            for (int i = 0; i < 4; i++)
            {
                GameObject pot = InstantiateAsset("Machines/MCH_GrowPot_T1", root.transform, new Vector3(-6.5f + i * 1.6f, 0.08f, 4.5f), Quaternion.identity);
                pot.name = $"Base_GrowPot_{i + 1}";
                EnsureCollider(pot);
                var growComp = EnsureComponent<GrowPotMachine>(pot);
                growComp.machineId = "mch_grow_pot_t1";
                growComp.displayName = $"Verdis Grow Pot #{i + 1}";
            }

            GameObject growLight = InstantiateAsset("Machines/MCH_HalogenLight_T1", root.transform, new Vector3(-4.1f, 0.08f, 6.0f), Quaternion.identity);
            growLight.name = "Base_GrowLight_T1";
            EnsureCollider(growLight);
            var lightComp = EnsureComponent<MachineInteractable>(growLight);
            lightComp.machineId = "mch_grow_light_t1";
            lightComp.displayName = "Halogen Grow Light T1";
            lightComp.isPowered = true;

            // Drying Rack
            GameObject dryingRack = InstantiateAsset("Machines/MCH_DryingRack_T1", root.transform, new Vector3(1.5f, 0.08f, 4.8f), Quaternion.identity);
            dryingRack.name = "Base_DryingRack_T1";
            EnsureCollider(dryingRack);
            var procComp = EnsureComponent<ProcessingMachine>(dryingRack);
            procComp.machineId = "mch_drying_rack_t1";
            procComp.displayName = "Drying & Curing Rack";
            procComp.defaultRecipeId = "rec_dry_verdis";

            // Mixing Station T2
            GameObject mixer = InstantiateAsset("Machines/MCH_MixingStation_T2", root.transform, new Vector3(4.2f, 0.08f, 4.8f), Quaternion.identity);
            mixer.name = "Base_MixingStation_T2";
            EnsureCollider(mixer);
            var mixComp = EnsureComponent<MixingStationMachine>(mixer);
            mixComp.machineId = "mch_mixing_station_t2";
            mixComp.displayName = "Mixing Station T2";

            // Packing Table T2
            GameObject packer = InstantiateAsset("Machines/MCH_SpeedBagTable_T2", root.transform, new Vector3(7.5f, 0.08f, 2.2f), Quaternion.Euler(0f, -90f, 0f));
            packer.name = "Base_PackingTable_T2";
            EnsureCollider(packer);
            var packComp = EnsureComponent<PackingTableMachine>(packer);
            packComp.machineId = "mch_speed_bag_table_t2";
            packComp.displayName = "Speed Bagging Table T2";

            // Storage Shelves
            GameObject shelf1 = InstantiateAsset("Machines/MCH_WireStorageShelf_T1", root.transform, new Vector3(-8.5f, 0.08f, 0.5f), Quaternion.Euler(0f, 90f, 0f));
            shelf1.name = "Base_StorageShelf_01";
            EnsureCollider(shelf1);
            var storage1 = EnsureComponent<StorageContainer>(shelf1);
            storage1.containerId = "maincity_base_shelf_01";
            storage1.SetLabel("Warehouse Supply Shelf #1");

            GameObject shelf2 = InstantiateAsset("Machines/MCH_WireStorageShelf_T1", root.transform, new Vector3(-8.5f, 0.08f, 3.2f), Quaternion.Euler(0f, 90f, 0f));
            shelf2.name = "Base_StorageShelf_02";
            EnsureCollider(shelf2);
            var storage2 = EnsureComponent<StorageContainer>(shelf2);
            storage2.containerId = "maincity_base_shelf_02";
            storage2.SetLabel("Warehouse Output Shelf #2");

            // Utilities & Security Equipment (Breaker, Generator, Carbon Filter, CCTV, Steel Door, Conveyor)
            PlaceStaticMachineProp(root.transform, "Machines/MCH_SubPanelBreaker_T1", "Base_Utility_BreakerT1", new Vector3(-9.5f, 0.08f, -2.5f), Quaternion.Euler(0f, 90f, 0f), "mch_breaker_box_t1", "Sub-Panel Breaker T1");
            PlaceStaticMachineProp(root.transform, "Machines/MCH_SilentDieselGen_T2", "Base_Utility_GeneratorT2", new Vector3(9.5f, 0.08f, 6.2f), Quaternion.Euler(0f, 180f, 0f), "mch_generator_t2", "Silent Diesel Generator T2");
            PlaceStaticMachineProp(root.transform, "Machines/MCH_CarbonFilter_T2", "Base_Utility_CarbonFilterT2", new Vector3(-0.8f, 0.08f, 6.5f), Quaternion.identity, "mch_carbon_filter_t2", "Carbon Odor Filter T2");
            PlaceStaticMachineProp(root.transform, "Machines/MCH_AnalogCCTV_T1", "Base_Security_CCTV_T1", new Vector3(-9.5f, 2.8f, -7.5f), Quaternion.Euler(15f, 45f, 0f), "mch_cctv_camera_t1", "Analog CCTV Camera T1");
            PlaceStaticMachineProp(root.transform, "Machines/MCH_ReinforcedSteelDoor_T2", "Base_Security_SteelDoorT2", new Vector3(0f, 0.08f, -8.8f), Quaternion.identity, "mch_steel_door_t2", "Reinforced Steel Door T2");
            PlaceStaticMachineProp(root.transform, "Machines/MCH_RollerConveyor_T1", "Base_Automation_ConveyorT1", new Vector3(5.8f, 0.08f, 2.2f), Quaternion.identity, "mch_conveyor_belt_t1", "Roller Conveyor T1");

            // Starter Delivery Van parked outside warehouse
            GameObject van = InstantiateAsset("Props/VEH_Van", root.transform, new Vector3(13.5f, 0.05f, -10.5f), Quaternion.Euler(0f, -25f, 0f));
            van.name = "Base_StarterVan";
            EnsureCollider(van);
        }

        // ======================== 4. RESIDENTIAL DISTRICT (KNOCKABLE NPC HOUSES) ========================

        private static void BuildResidentialDistrict(NpcHousesSchedulesFile housesData)
        {
            GameObject root = new GameObject("Zone_Residential_Houses");

            // Track per-district placement offsets so houses never overlap
            var districtCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            var placedDoorIds = new HashSet<string>(StringComparer.Ordinal);

            if (housesData != null && housesData.houses != null)
            {
                for (int i = 0; i < housesData.houses.Count; i++)
                {
                    NpcHouseDef h = housesData.houses[i];
                    if (h == null || string.IsNullOrEmpty(h.doorId)) continue;

                    // Skip Black Market, Faction HQs, and Shops here (built in their dedicated sections)
                    if (h.doorId.StartsWith("door_bm_", StringComparison.Ordinal) ||
                        h.doorId.StartsWith("door_hq_", StringComparison.Ordinal) ||
                        h.doorId.StartsWith("door_shop_", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    string dist = string.IsNullOrEmpty(h.districtId) ? "residential_north" : h.districtId;
                    int idx = GetAndIncrement(districtCounts, dist);

                    Vector3 anchor = GetDistrictCenter(dist);
                    Vector3 pos = anchor + new Vector3(-36f + (idx % 5) * 18f, 0f, -18f + (idx / 5) * 20f);
                    string modelId = string.IsNullOrEmpty(h.buildingModelId) ? "BLD_Res_Apartment" : h.buildingModelId;

                    GameObject bld = InstantiateAsset($"Buildings/{modelId}", root.transform, pos, Quaternion.Euler(0f, 180f, 0f));
                    bld.name = $"House_{h.doorNumber}_{h.ownerNpcId}";
                    EnsureCollider(bld);
                    SetStaticFlagsRecursive(bld, CityStaticFlags);

                    var door = EnsureComponent<NPCHomeDoor>(bld);
                    door.doorId = h.doorId;
                    door.ownerNpcId = h.ownerNpcId;
                    door.displayNpcName = FormatDisplayName(h.ownerNpcId);
                    door.roomNumber = h.doorNumber;
                    door.isPeepholeDoor = h.hasPeephole;
                    door.isMetalDoor = h.hasPeephole;

                    string npcPrefab = ResolveStoryOrCitizenPrefab(h.ownerNpcId);
                    GameObject npc = InstantiateAsset(npcPrefab, bld.transform, new Vector3(0f, 0f, -1.2f), Quaternion.identity);
                    npc.name = $"NPC_{h.ownerNpcId}";
                    door.npcPrefabOrSceneInstance = npc;

                    placedDoorIds.Add(h.doorId);
                }
            }

            // Build a dense Residential North Apartment & Townhouse Row for street-level door knocking
            string[] rowPrefabs =
            {
                "Buildings/House_ApartmentModule_A",
                "Buildings/BLD_Res_Walkup",
                "Buildings/BLD_Res_Apartment",
                "Buildings/BLD_Res_Townhouse",
                "Buildings/BLD_Res_Bungalow",
                "Buildings/BLD_Res_Motel"
            };

            Vector3 resNorth = GetDistrictCenter("residential_north");
            for (int i = 0; i < rowPrefabs.Length; i++)
            {
                string doorId = $"door_res_row_{i + 1:00}";
                if (placedDoorIds.Contains(doorId)) continue;

                Vector3 pos = resNorth + new Vector3(-42f + i * 16f, 0f, 16f);
                GameObject apt = InstantiateAsset(rowPrefabs[i], root.transform, pos, Quaternion.Euler(0f, 180f, 0f));
                apt.name = $"ResNorth_Row_{i + 1:00}";
                EnsureCollider(apt);
                SetStaticFlagsRecursive(apt, CityStaticFlags);

                var door = EnsureComponent<NPCHomeDoor>(apt);
                door.doorId = doorId;
                door.ownerNpcId = $"npc_resident_{i + 1:00}";
                door.displayNpcName = $"Resident #{i + 1}";
                door.roomNumber = $"{201 + i}";
                door.isPeepholeDoor = false;
                door.isMetalDoor = false;

                GameObject citizen = InstantiateAsset("Characters/NPC_Base_Citizen", apt.transform, new Vector3(0f, 0f, -1.2f), Quaternion.identity);
                citizen.name = $"NPC_Resident_{i + 1:00}";
                door.npcPrefabOrSceneInstance = citizen;
            }

            // Add Suburbs Villa & Penthouse + Highway Trailer accents for skyline variety
            PlaceDecorativeResidential(root.transform, "Buildings/BLD_Res_Villa", "Suburbs_Villa_01", GetDistrictCenter("suburbs") + new Vector3(-24f, 0f, 14f), 90f);
            PlaceDecorativeResidential(root.transform, "Buildings/BLD_Res_Villa", "Suburbs_Villa_02", GetDistrictCenter("suburbs") + new Vector3(18f, 0f, 14f), -90f);
            PlaceDecorativeResidential(root.transform, "Buildings/BLD_Res_Penthouse", "Downtown_Penthouse_01", GetDistrictCenter("downtown") + new Vector3(32f, 0f, 34f), 180f);
            PlaceDecorativeResidential(root.transform, "Buildings/BLD_Res_Trailer", "Highway_Trailer_01", GetDistrictCenter("highway_strip") + new Vector3(-30f, 0f, -14f), 0f);
        }

        // ======================== 5. COMMERCIAL DISTRICT (ALL 17 LEGAL SHOPS + 3 SUPPLIERS) ========================

        private static void BuildCommercialDistrict(ShopsSuppliersFile shopsData)
        {
            GameObject root = new GameObject("Zone_Commercial_Shops");
            Vector3 downtown = GetDistrictCenter("downtown");

            // Place all 17 Legal Shopfronts in two clean opposing commercial strips along Downtown Avenue
            if (shopsData != null && shopsData.shops != null)
            {
                for (int i = 0; i < shopsData.shops.Count; i++)
                {
                    ShopDef shop = shopsData.shops[i];
                    if (shop == null) continue;

                    bool northRow = (i < 9);
                    int col = northRow ? i : (i - 9);
                    float x = downtown.x - 56f + col * 14f;
                    float z = northRow ? (downtown.z + 20f) : (downtown.z - 22f);
                    float yaw = northRow ? 180f : 0f;

                    string modelId = string.IsNullOrEmpty(shop.buildingModelId) ? "BLD_Shop_GardenCenter" : shop.buildingModelId;
                    GameObject shopGo = InstantiateAsset($"Buildings/{modelId}", root.transform, new Vector3(x, 0f, z), Quaternion.Euler(0f, yaw, 0f));
                    shopGo.name = $"Shop_{i + 1:00}_{shop.shopId}";
                    EnsureCollider(shopGo);
                    SetStaticFlagsRecursive(shopGo, CityStaticFlags);

                    var door = EnsureComponent<NPCHomeDoor>(shopGo);
                    door.doorId = $"door_{shop.shopId}";
                    door.ownerNpcId = $"npc_{shop.shopId}";
                    door.displayNpcName = FormatDisplayName(shop.shopId);
                    door.roomNumber = $"S-{i + 1:00}";
                    door.isPeepholeDoor = false;
                    door.isMetalDoor = false;

                    GameObject keeper = InstantiateAsset("Characters/NPC_Base_Shopkeeper", shopGo.transform, new Vector3(0f, 0f, -1.2f), Quaternion.identity);
                    keeper.name = $"NPC_Shopkeeper_{shop.shopId}";
                    door.npcPrefabOrSceneInstance = keeper;
                }
            }

            // Place all 3 Wholesale Suppliers in their themed districts
            if (shopsData != null && shopsData.suppliers != null)
            {
                Vector3[] supplierPositions =
                {
                    GetDistrictCenter("industrial_east") + new Vector3(32f, 0f, 24f),
                    GetDistrictCenter("rail_yard")       + new Vector3(14f, 0f, 10f),
                    GetDistrictCenter("highway_strip")   + new Vector3(-18f, 0f, 18f)
                };

                for (int i = 0; i < shopsData.suppliers.Count; i++)
                {
                    ShopDef sup = shopsData.suppliers[i];
                    if (sup == null) continue;

                    Vector3 pos = supplierPositions[i % supplierPositions.Length];
                    string modelId = string.IsNullOrEmpty(sup.buildingModelId) ? "BLD_Supplier_Industrial" : sup.buildingModelId;

                    GameObject supGo = InstantiateAsset($"Buildings/{modelId}", root.transform, pos, Quaternion.Euler(0f, 180f, 0f));
                    supGo.name = $"Supplier_{sup.shopId}";
                    EnsureCollider(supGo);
                    SetStaticFlagsRecursive(supGo, CityStaticFlags);

                    var door = EnsureComponent<NPCHomeDoor>(supGo);
                    door.doorId = $"door_{sup.shopId}";
                    door.ownerNpcId = $"npc_{sup.shopId}";
                    door.displayNpcName = FormatDisplayName(sup.shopId);
                    door.roomNumber = $"SUP-{i + 1:00}";
                    door.isPeepholeDoor = (sup.shopId == "supplier_underground");
                    door.isMetalDoor = true;

                    GameObject keeper = InstantiateAsset("Characters/NPC_Base_Shopkeeper", supGo.transform, new Vector3(0f, 0f, -1.2f), Quaternion.identity);
                    keeper.name = $"NPC_{sup.shopId}";
                    door.npcPrefabOrSceneInstance = keeper;
                }
            }
        }

        // ======================== 6. DOCKS & HARBOR + SEWERS (NOSIGNALZONE) ========================

        private static void BuildDocksHarborAndSewers()
        {
            // Docks & Harbor
            GameObject docksRoot = new GameObject("Zone_Docks_And_Harbor");
            Vector3 docksCenter = GetDistrictCenter("docks");

            GameObject water = CreateStaticBox(
                "Harbor_WaterPlane",
                docksRoot.transform,
                new Vector3(docksCenter.x, -1.2f, docksCenter.z - 85f),
                new Vector3(260f, 0.2f, 120f),
                new Color(0.08f, 0.22f, 0.34f));
            SetStaticFlagsRecursive(water, CityStaticFlags);

            GameObject pier = CreateStaticBox(
                "Harbor_MainPier",
                docksRoot.transform,
                new Vector3(docksCenter.x, -0.05f, docksCenter.z - 28f),
                new Vector3(130f, 0.5f, 22f),
                new Color(0.32f, 0.30f, 0.27f));
            SetStaticFlagsRecursive(pier, CityStaticFlags);

            for (int i = 0; i < 4; i++)
            {
                GameObject container = InstantiateAsset(
                    "Props/PROP_Loot_DockContainer",
                    docksRoot.transform,
                    new Vector3(docksCenter.x - 42f + i * 24f, 0.2f, docksCenter.z - 28f),
                    Quaternion.Euler(0f, (i % 2 == 0) ? 0f : 90f, 0f));
                container.name = $"Dock_Container_{i + 1:00}";
                EnsureCollider(container);
                SetStaticFlagsRecursive(container, CityStaticFlags);
            }

            // Underground Sewers Level (y = -6.0) + NoSignalZone Trigger Volume
            GameObject sewersRoot = new GameObject("Zone_Sewers_Underground");
            sewersRoot.transform.position = new Vector3(10f, -6f, -10f);

            GameObject sewerFloor = CreateStaticBox(
                "Sewers_FloorDeck",
                sewersRoot.transform,
                new Vector3(0f, -0.25f, 0f),
                new Vector3(160f, 0.5f, 220f),
                new Color(0.14f, 0.16f, 0.15f));
            SetStaticFlagsRecursive(sewerFloor, CityStaticFlags);

            GameObject sewerNoSignal = new GameObject("Sewers_NoSignalZone");
            sewerNoSignal.transform.SetParent(sewersRoot.transform, false);
            sewerNoSignal.transform.localPosition = new Vector3(0f, 2.5f, 0f);
            var sewerBox = sewerNoSignal.AddComponent<BoxCollider>();
            sewerBox.isTrigger = true;
            sewerBox.size = new Vector3(158f, 5.5f, 218f);
            var sewerZone = sewerNoSignal.AddComponent<NoSignalZone>();
            sewerZone.zoneName = "Underground Sewers (No Signal)";

            // Downtown Parking Garage Basement NoSignalZone
            GameObject basementNoSignal = new GameObject("Downtown_GarageBasement_NoSignalZone");
            basementNoSignal.transform.SetParent(sewersRoot.transform, false);
            basementNoSignal.transform.position = new Vector3(-28f, 1.5f, 4f);
            var baseBox = basementNoSignal.AddComponent<BoxCollider>();
            baseBox.isTrigger = true;
            baseBox.size = new Vector3(18f, 4f, 18f);
            var baseZone = basementNoSignal.AddComponent<NoSignalZone>();
            baseZone.zoneName = "Parking Garage Basement (No Signal)";
        }

        // ======================== 7. ALL 5 MOBILE BLACK MARKET LOCATIONS ========================

        private static void BuildBlackMarketLocations(BmFileDto bmData)
        {
            GameObject root = new GameObject("Zone_BlackMarket_Locations");
            if (bmData == null || bmData.locations == null) return;

            for (int i = 0; i < bmData.locations.Count; i++)
            {
                BmLocationDto loc = bmData.locations[i];
                if (loc == null) continue;

                Vector3 distCenter = GetDistrictCenter(loc.districtId);
                Vector3 offset = GetBlackMarketOffset(loc.locationType, i);
                Vector3 pos = distCenter + offset;

                string modelId = string.IsNullOrEmpty(loc.buildingModelId) ? "BLD_BM_ParkingGarage" : loc.buildingModelId;
                GameObject bmBld = InstantiateAsset($"Buildings/{modelId}", root.transform, pos, Quaternion.Euler(0f, 90f * (i % 4), 0f));
                bmBld.name = $"BM_{loc.id}";
                EnsureCollider(bmBld);
                SetStaticFlagsRecursive(bmBld, CityStaticFlags);

                var door = EnsureComponent<NPCHomeDoor>(bmBld);
                door.doorId = loc.doorId;
                door.ownerNpcId = loc.hostNpcId;
                door.displayNpcName = FormatDisplayName(loc.hostNpcId);
                door.roomNumber = $"BM-0{i + 1}";
                door.isMetalDoor = true;
                door.isPeepholeDoor = true;
                door.factionId = "black_market";

                // Host Special NPC behind peephole door
                string hostPrefab = ResolveBlackMarketHostPrefab(loc.hostNpcId);
                GameObject hostNpc = InstantiateAsset(hostPrefab, bmBld.transform, new Vector3(0f, 0f, -1.5f), Quaternion.identity);
                hostNpc.name = $"NPC_{loc.hostNpcId}";
                door.npcPrefabOrSceneInstance = hostNpc;

                // Secret Signal Lamp Prop + Colored Point Light
                string lampModelId = (loc.signalLamp != null && !string.IsNullOrEmpty(loc.signalLamp.propModelId))
                    ? loc.signalLamp.propModelId
                    : "PROP_Signal_Lamp_Green";
                GameObject lamp = InstantiateAsset($"Props/{lampModelId}", bmBld.transform, new Vector3(1.8f, 2.4f, 1.4f), Quaternion.identity);
                lamp.name = $"SignalLamp_{loc.id}";

                Color lampColor = Color.green;
                if (loc.signalLamp != null && !string.IsNullOrEmpty(loc.signalLamp.colorHex))
                {
                    ColorUtility.TryParseHtmlString(loc.signalLamp.colorHex, out lampColor);
                }

                GameObject lampLightGo = new GameObject("SignalLamp_PointLight");
                lampLightGo.transform.SetParent(lamp.transform, false);
                lampLightGo.transform.localPosition = new Vector3(0f, -0.1f, 0.2f);
                Light pt = lampLightGo.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.color = lampColor;
                pt.intensity = 2.2f;
                pt.range = 7.5f;
            }
        }

        // ======================== 8. ALL 7 FACTION HEADQUARTERS ========================

        private static void BuildFactionHeadquarters(FactionsFile factionsData)
        {
            GameObject root = new GameObject("Zone_Faction_HQs");
            if (factionsData == null || factionsData.factions == null) return;

            var districtOffsets = new Dictionary<string, int>(StringComparer.Ordinal);

            for (int i = 0; i < factionsData.factions.Count; i++)
            {
                FactionDef fac = factionsData.factions[i];
                if (fac == null) continue;

                string dist = string.IsNullOrEmpty(fac.hqDistrictId) ? "downtown" : fac.hqDistrictId;
                int distSlot = GetAndIncrement(districtOffsets, dist);

                Vector3 basePos = GetDistrictCenter(dist);
                Vector3 pos = basePos + new Vector3(-28f + distSlot * 42f, 0f, -34f);

                string modelId = string.IsNullOrEmpty(fac.hqBuildingModelId) ? "BLD_Faction_ItalianMafia" : fac.hqBuildingModelId;
                GameObject hqGo = InstantiateAsset($"Buildings/{modelId}", root.transform, pos, Quaternion.Euler(0f, 180f, 0f));
                hqGo.name = $"HQ_{fac.id}";
                EnsureCollider(hqGo);
                SetStaticFlagsRecursive(hqGo, CityStaticFlags);

                var door = EnsureComponent<NPCHomeDoor>(hqGo);
                door.doorId = $"door_hq_{fac.id}";
                door.ownerNpcId = fac.bossNpcId;
                door.displayNpcName = FormatDisplayName(fac.bossNpcId);
                door.roomNumber = $"HQ-0{i + 1}";
                door.isMetalDoor = true;
                door.isPeepholeDoor = true;
                door.factionId = fac.id;

                // Matching Faction Boss Special NPC
                string bossPrefab = ResolveFactionBossPrefab(fac.bossNpcId);
                GameObject boss = InstantiateAsset(bossPrefab, hqGo.transform, new Vector3(0f, 0f, -1.5f), Quaternion.identity);
                boss.name = $"NPC_{fac.bossNpcId}";
                door.npcPrefabOrSceneInstance = boss;
            }
        }

        // ======================== 9. ALL 45 DEPOTS ACROSS ALL 10 DISTRICTS ========================

        private static int BuildAllDepots(DepotsFile depotsData)
        {
            GameObject root = new GameObject("Zone_Depots");
            if (depotsData == null || depotsData.depots == null) return 0;

            var districtParents = new Dictionary<string, Transform>(StringComparer.Ordinal);
            int created = 0;

            for (int i = 0; i < depotsData.depots.Count; i++)
            {
                DepotDef def = depotsData.depots[i];
                if (def == null || string.IsNullOrEmpty(def.id)) continue;

                string districtId = string.IsNullOrEmpty(def.districtId) ? "downtown" : def.districtId;
                if (!districtParents.TryGetValue(districtId, out Transform distParent))
                {
                    GameObject distGo = new GameObject($"District_{districtId}");
                    distGo.transform.SetParent(root.transform, false);
                    distParent = distGo.transform;
                    districtParents[districtId] = distParent;
                }

                string modelId = string.IsNullOrEmpty(def.modelId) ? "DPT_Station_Locker" : def.modelId;
                Vector3 pos = def.positionHint != null
                    ? new Vector3(def.positionHint.x, def.positionHint.y, def.positionHint.z)
                    : GetDistrictCenter(districtId);

                GameObject depotGo = InstantiateAsset($"Depots/{modelId}", distParent, pos, Quaternion.Euler(0f, (i * 45f) % 360f, 0f));
                depotGo.name = $"Depot_{def.id}";
                EnsureCollider(depotGo);

                var comp = EnsureComponent<DepotInteractable>(depotGo);
                comp.depotId = def.id;
                comp.depotType = def.depotType;
                comp.capacity = def.capacity > 0 ? def.capacity : 20;
                comp.holdHours = def.holdHours > 0f ? def.holdHours : 24f;
                comp.cameraRisk = def.cameraRisk;
                comp.burnThreshold = def.burnThreshold > 0 ? def.burnThreshold : 6;

                created++;
            }

            return created;
        }

        // ======================== 10. WORLD LOOT PROPS ========================

        private static void BuildWorldLootProps()
        {
            GameObject root = new GameObject("Zone_WorldLoot_Containers");

            var lootSpots = new[]
            {
                new { prefab = "Props/PROP_Loot_Dumpster",       dist = "residential_north", offset = new Vector3(14f, 0f, -10f),  name = "Loot_Dumpster_ResNorth" },
                new { prefab = "Props/PROP_Loot_AlleyBag",       dist = "old_town",          offset = new Vector3(12f, 0f, 14f),   name = "Loot_AlleyBag_OldTown" },
                new { prefab = "Props/PROP_Loot_WarehouseCrate", dist = "industrial_east",   offset = new Vector3(-22f, 0f, 20f),  name = "Loot_WarehouseCrate_Ind" },
                new { prefab = "Props/PROP_Loot_DockContainer",  dist = "docks",             offset = new Vector3(28f, 0f, -10f),  name = "Loot_DockContainer_Harbor" },
                new { prefab = "Props/PROP_Loot_SewerStash",     dist = "sewers",            offset = new Vector3(-16f, 0f, -12f), name = "Loot_SewerStash_Main" },
                new { prefab = "Props/PROP_Loot_FilingCabinet",  dist = "downtown",          offset = new Vector3(-24f, 0f, 8f),   name = "Loot_FilingCabinet_Corp" },
                new { prefab = "Props/PROP_Loot_FreightCar",     dist = "rail_yard",         offset = new Vector3(-18f, 0f, 12f),  name = "Loot_FreightCar_Rail" },
                new { prefab = "Props/PROP_Loot_GarageToolbox",  dist = "highway_strip",     offset = new Vector3(16f, 0f, -16f),  name = "Loot_GarageToolbox_Hwy" },
                new { prefab = "Props/PROP_Loot_OldChest",       dist = "chinatown_market",  offset = new Vector3(14f, 0f, 12f),   name = "Loot_OldChest_Chinatown" },
                new { prefab = "Props/PROP_Loot_SitePallet",     dist = "suburbs",           offset = new Vector3(12f, 0f, -18f),  name = "Loot_SitePallet_Suburbs" }
            };

            for (int i = 0; i < lootSpots.Length; i++)
            {
                var spot = lootSpots[i];
                Vector3 pos = GetDistrictCenter(spot.dist) + spot.offset;
                GameObject loot = InstantiateAsset(spot.prefab, root.transform, pos, Quaternion.Euler(0f, i * 35f, 0f));
                loot.name = spot.name;
                EnsureCollider(loot);
                AddComponentByTypeName(loot, "WorldLootContainer");
            }
        }

        // ======================== 11. PLAYER RIG ========================

        private static void BuildPlayerRig()
        {
            GameObject player = new GameObject("Player_Rig");
            player.tag = "Player";
            // Spawn inside Player Warehouse Base in Industrial East facing machines
            player.transform.position = new Vector3(212f, 0.12f, 51f);

            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);

            var fps = player.AddComponent<FPSController>();
            var inv = player.AddComponent<InventorySystem>();
            var phoneHw = player.AddComponent<PhoneHardwareController>();

            // Main Camera
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(player.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            Camera cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 500f;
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

            // Seed starter items for immediate MainCity gameplay
            inv.EnsureSlotsInitialized();
            inv.AddItem("verdis_seeds", 8);
            inv.AddItem("potting_soil", 8);
            inv.AddItem("growth_fertilizer", 4);
            inv.AddItem("cured_verdis", 6);
            inv.AddItem("mint_essence", 4);
            inv.AddItem("baggie_pack", 12);
            inv.AddItem("bagged_verdis", 4, "Cool Mint Verdis Breeze", 4, "#52E5A8", 75f);
        }

        // ======================== HELPERS ========================

        private static Component AddComponentByTypeName(GameObject target, string typeName)
        {
            if (target == null || string.IsNullOrEmpty(typeName)) return null;

            Type foundType = FindComponentType(typeName);
            if (foundType == null)
            {
                Debug.Log($"[MainCitySceneBuilder] Optional manager type '{typeName}' not loaded yet; skipped.");
                return null;
            }

            Component existing = target.GetComponent(foundType);
            if (existing != null) return existing;

            return target.AddComponent(foundType);
        }

        private static Type FindComponentType(string typeName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type[] types;
                try
                {
                    types = assemblies[i].GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    types = ex.Types;
                }
                catch
                {
                    continue;
                }

                if (types == null) continue;
                for (int j = 0; j < types.Length; j++)
                {
                    Type t = types[j];
                    if (t == null || t.IsAbstract || !typeof(Component).IsAssignableFrom(t))
                        continue;

                    if (string.Equals(t.Name, typeName, StringComparison.Ordinal) ||
                        string.Equals(t.FullName, typeName, StringComparison.Ordinal))
                    {
                        return t;
                    }
                }
            }

            return null;
        }

        private static T LoadJsonData<T>(string fileName) where T : new()
        {
            string fullPath = Path.Combine(DataRoot, fileName);
            if (!File.Exists(fullPath))
            {
                Debug.LogWarning($"[MainCitySceneBuilder] Data file not found: {fullPath}");
                return new T();
            }

            try
            {
                string json = File.ReadAllText(fullPath);
                T parsed = JsonUtility.FromJson<T>(json);
                return parsed != null ? parsed : new T();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[MainCitySceneBuilder] Failed to parse {fullPath}: {ex.Message}");
                return new T();
            }
        }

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
                Debug.LogWarning($"[MainCitySceneBuilder] Missing asset '{prefabPath}' and '{fbxPath}', creating placeholder cube.");
                instance = GameObject.CreatePrimitive(PrimitiveType.Cube);
                instance.name = Path.GetFileName(relativeNoExt);
            }

            instance.transform.SetParent(parent, false);
            instance.transform.localPosition = localPos;
            instance.transform.localRotation = localRot;
            return instance;
        }

        private static void PlaceStaticMachineProp(Transform parent, string assetPath, string goName, Vector3 localPos, Quaternion localRot, string machineId, string displayName)
        {
            GameObject go = InstantiateAsset(assetPath, parent, localPos, localRot);
            go.name = goName;
            EnsureCollider(go);
            var mch = EnsureComponent<MachineInteractable>(go);
            mch.machineId = machineId;
            mch.displayName = displayName;
            mch.isPowered = true;
        }

        private static void PlaceDecorativeResidential(Transform parent, string assetPath, string goName, Vector3 worldPos, float yaw)
        {
            GameObject go = InstantiateAsset(assetPath, parent, worldPos, Quaternion.Euler(0f, yaw, 0f));
            go.name = goName;
            EnsureCollider(go);
            SetStaticFlagsRecursive(go, CityStaticFlags);
        }

        private static void CreateDistrictPad(Transform parent, string name, Vector3 pos, Vector3 scale, Color color)
        {
            GameObject pad = CreateStaticBox(name, parent, pos, scale, color);
            SetStaticFlagsRecursive(pad, CityStaticFlags);
        }

        private static void CreateRoadWithSidewalks(Transform parent, string name, Vector3 center, float roadWidth, float length, bool northSouth)
        {
            GameObject roadGroup = new GameObject(name);
            roadGroup.transform.SetParent(parent, false);

            Vector3 roadScale = northSouth
                ? new Vector3(roadWidth, 0.06f, length)
                : new Vector3(length, 0.06f, roadWidth);
            CreateStaticBox($"{name}_Asphalt", roadGroup.transform, center, roadScale, new Color(0.14f, 0.14f, 0.16f));

            float swWidth = 2.4f;
            float swOffset = roadWidth * 0.5f + swWidth * 0.5f;
            Vector3 swScale = northSouth
                ? new Vector3(swWidth, 0.14f, length)
                : new Vector3(length, 0.14f, swWidth);
            Vector3 swOffsetA = northSouth ? new Vector3(-swOffset, 0.05f, 0f) : new Vector3(0f, 0.05f, -swOffset);
            Vector3 swOffsetB = northSouth ? new Vector3(swOffset, 0.05f, 0f) : new Vector3(0f, 0.05f, swOffset);

            Color swColor = new Color(0.45f, 0.45f, 0.43f);
            CreateStaticBox($"{name}_Sidewalk_A", roadGroup.transform, center + swOffsetA, swScale, swColor);
            CreateStaticBox($"{name}_Sidewalk_B", roadGroup.transform, center + swOffsetB, swScale, swColor);
        }

        private static GameObject CreateStaticBox(string name, Transform parent, Vector3 localPos, Vector3 scale, Color color)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = localPos;
            box.transform.localScale = scale;
            ApplySimpleUrpColor(box, color);
            return box;
        }

        private static void SetStaticFlagsRecursive(GameObject root, StaticEditorFlags flags)
        {
            if (root == null) return;
            GameObjectUtility.SetStaticEditorFlags(root, flags);
            Transform t = root.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                SetStaticFlagsRecursive(t.GetChild(i).gameObject, flags);
            }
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

        private static Vector3 GetDistrictCenter(string districtId)
        {
            if (!string.IsNullOrEmpty(districtId) && DistrictCenters.TryGetValue(districtId, out Vector3 center))
            {
                return center;
            }
            return Vector3.zero;
        }

        private static Vector3 GetBlackMarketOffset(string locationType, int index)
        {
            switch (locationType)
            {
                case "parking_garage":      return new Vector3(-40f, 0f, -24f);
                case "bar_backdoor":        return new Vector3(26f,  0f, 22f);
                case "sewer_entrance":      return new Vector3(-28f, 0f, 18f);
                case "night_dock_warehouse":return new Vector3(36f,  0f, 16f);
                case "abandoned_factory":   return new Vector3(-30f, 0f, -24f);
                default:                    return new Vector3(-20f + index * 12f, 0f, -20f);
            }
        }

        private static string ResolveBlackMarketHostPrefab(string hostNpcId)
        {
            switch (hostNpcId)
            {
                case "npc_fixer_hung":  return "Characters/NPC_Special_Fixer_Hung";
                case "npc_fence_linh":  return "Characters/NPC_Special_Fence_Linh";
                case "npc_broker_kane": return "Characters/NPC_Special_Broker_Kane";
                default:                return "Characters/NPC_Special_BlackMarketFixer";
            }
        }

        private static string ResolveFactionBossPrefab(string bossNpcId)
        {
            switch (bossNpcId)
            {
                case "npc_boss_mafia":     return "Characters/NPC_Special_Boss_Mafia";
                case "npc_boss_cartel":    return "Characters/NPC_Special_Boss_Cartel";
                case "npc_boss_street":    return "Characters/NPC_Special_Boss_Street";
                case "npc_boss_corp":      return "Characters/NPC_Special_Boss_Corp";
                case "npc_boss_dock":      return "Characters/NPC_Special_Boss_Dock";
                case "npc_boss_cop":       return "Characters/NPC_Special_Boss_Cop";
                case "npc_boss_syndicate": return "Characters/NPC_Special_Boss_Syndicate";
                default:                   return "Characters/NPC_Base_Citizen";
            }
        }

        private static string ResolveStoryOrCitizenPrefab(string npcId)
        {
            switch (npcId)
            {
                case "npc_story_mentor":    return "Characters/NPC_Special_Story_Mentor";
                case "npc_story_lawyer":    return "Characters/NPC_Special_Story_Lawyer";
                case "npc_story_detective": return "Characters/NPC_Special_Story_Detective";
                case "npc_story_ally":      return "Characters/NPC_Special_Story_Ally";
                default:                    return "Characters/NPC_Base_Citizen";
            }
        }

        private static string FormatDisplayName(string rawId)
        {
            if (string.IsNullOrEmpty(rawId)) return "Resident";
            string cleaned = rawId
                .Replace("npc_cust_", "")
                .Replace("npc_boss_", "Boss ")
                .Replace("npc_story_", "")
                .Replace("npc_shop_", "")
                .Replace("npc_", "")
                .Replace("shop_", "")
                .Replace("supplier_", "Supplier ")
                .Replace('_', ' ');
            return cleaned.Length > 0 ? char.ToUpperInvariant(cleaned[0]) + cleaned.Substring(1) : rawId;
        }

        private static int GetAndIncrement(Dictionary<string, int> counts, string key)
        {
            if (!counts.TryGetValue(key, out int val)) val = 0;
            counts[key] = val + 1;
            return val;
        }

        // Local DTO matching blackmarket.json nested signalLamp object cleanly
        [Serializable]
        private class BmFileDto
        {
            public List<BmLocationDto> locations = new List<BmLocationDto>();
        }

        [Serializable]
        private class BmLocationDto
        {
            public string id = "";
            public string locationType = "";
            public string districtId = "";
            public string buildingModelId = "";
            public string doorId = "";
            public string hostNpcId = "";
            public BmSignalLampDto signalLamp = null;
        }

        [Serializable]
        private class BmSignalLampDto
        {
            public string propModelId = "";
            public string colorHex = "";
            public string blinkPattern = "";
        }
    }
}
