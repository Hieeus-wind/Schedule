using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.V5.City
{
    // ======================== DATA MODELS (districts.json & buildings.json) ========================

    [Serializable]
    public class DistrictsV5File
    {
        public string schemaVersion;
        public CityMetaDef cityMeta = new CityMetaDef();
        public List<DistrictV5Def> districts = new List<DistrictV5Def>();
    }

    [Serializable]
    public class CityMetaDef
    {
        public string id;
        public string nameKey;
        public float walkableSizeMeters = 1800f;
        public float chunkSizeMeters = 96f;
        public int streamRadiusChunks = 3;
        public bool useSilhouetteLodBeyondStream = true;
    }

    [Serializable]
    public class DistrictWorldBoundsDef
    {
        public float minX;
        public float maxX;
        public float minZ;
        public float maxZ;
    }

    [Serializable]
    public class FastTravelStopDef
    {
        public string id;
        public string nameKey;
        public string stopType;
        public float x;
        public float y;
        public float z;
        public int fareClean;
    }

    [Serializable]
    public class DistrictV5Def
    {
        public string id;
        public int index;
        public List<string> legacyAliases = new List<string>();
        public string nameKey;
        public string descKey;
        public string architectureStyle;
        public List<string> signatureLandmarks = new List<string>();
        public List<string> paletteHex = new List<string>();
        public string controllingFactionId;
        public string secondaryFactionId;
        public List<string> enterableBuildings = new List<string>();
        public DistrictWorldBoundsDef worldBounds = new DistrictWorldBoundsDef();
        public float signalStrength = 1f;
        public float basePolicePatrol = 0.3f;
        public float baseHeatDecay = 0.15f;
        public int npcHomeCount;
        public int unlockAct = 1;
        public List<FastTravelStopDef> fastTravelStops = new List<FastTravelStopDef>();
    }

    [Serializable]
    public class BuildingsV5File
    {
        public string schemaVersion;
        public string houseKitVersion;
        public int totalCombinationsMin;
        public int bodiesPerDistrictCount;
        public AntiAdjacentDuplicateRuleDef antiAdjacentDuplicateRule = new AntiAdjacentDuplicateRuleDef();
        public List<HouseKitRoofDef> roofStyles = new List<HouseKitRoofDef>();
        public List<HouseKitWallColorDef> wallColors = new List<HouseKitWallColorDef>();
        public List<HouseKitTrimColorDef> trimColors = new List<HouseKitTrimColorDef>();
        public List<HouseKitDoorUnitDef> doorUnits = new List<HouseKitDoorUnitDef>();
        public List<HouseKitWindowStyleDef> windowStyles = new List<HouseKitWindowStyleDef>();
        public List<HouseKitPorchStyleDef> porchBalconyStyles = new List<HouseKitPorchStyleDef>();
        public List<HouseKitFacadePropDef> facadeProps = new List<HouseKitFacadePropDef>();
        public List<HouseKitWearLevelDef> wearGrimeLevels = new List<HouseKitWearLevelDef>();
        public BodiesByDistrictMap bodiesByDistrict = new BodiesByDistrictMap();
    }

    [Serializable]
    public class AntiAdjacentDuplicateRuleDef
    {
        public bool enabled = true;
        public List<string> forbidIdenticalTuple = new List<string>();
        public int minDistinctFeaturesPerStreetBlock = 3;
        public float adjacentCheckRadiusMeters = 28f;
        public bool deterministicSeedGeneration = true;
    }

    [Serializable]
    public class HouseKitRoofDef
    {
        public string id;
        public string nameKey;
        public string modelId;
        public List<string> allowedDistricts = new List<string>();
    }

    [Serializable]
    public class HouseKitWallColorDef
    {
        public string id;
        public string nameKey;
        public string hex;
        public int paletteIndex;
    }

    [Serializable]
    public class HouseKitTrimColorDef
    {
        public string id;
        public string nameKey;
        public string hex;
        public int paletteIndex;
    }

    [Serializable]
    public class HouseKitDoorUnitDef
    {
        public string id;
        public string nameKey;
        public string prefabId;
        public string modelId;
        public string style;
        public bool hasPeephole;
        public bool detachedFromWall = true;
        public string doorSocketName = "DoorSocket";
        public string frameNode = "Door_Frame";
        public string doorPivotNode = "Door_Pivot";
        public float openAngleDeg = 85f;
        public string peepholeSlideNode = "Peephole_Slide";
        public float foyerDepthMeters = 1.5f;
        public string foyerNode = "Foyer_Box";
        public string windowGlowMeshNode = "Window_Glow_Mesh";
        public string doorstepAnchorNode = "Doorstep_Anchor";
        public string doorNumberPlateNode = "Door_Number_Plate";
        public bool hasDoorbell = true;
        public bool hasWelcomeMat = true;
        public bool hasPorchLight = true;
    }

    [Serializable]
    public class HouseKitWindowStyleDef
    {
        public string id;
        public string nameKey;
        public string modelId;
        public bool hasGlowMesh = true;
    }

    [Serializable]
    public class HouseKitPorchStyleDef
    {
        public string id;
        public string nameKey;
        public string modelId;
    }

    [Serializable]
    public class HouseKitFacadePropDef
    {
        public string id;
        public string modelId;
        public string mountZone;
    }

    [Serializable]
    public class HouseKitWearLevelDef
    {
        public int level;
        public string id;
        public string nameKey;
        public float grimeFactor;
        public float aoBoost;
    }

    [Serializable]
    public class HouseKitFootprintDef
    {
        public float width = 10f;
        public float depth = 12f;
    }

    [Serializable]
    public class HouseKitBodyDef
    {
        public string id;
        public string modelId;
        public string districtId;
        public int floors = 2;
        public HouseKitFootprintDef footprintMeters = new HouseKitFootprintDef();
        public bool doorSocketCutout = true;
        public int doorSocketCount = 1;
        public int windowSocketCount = 4;
        public bool supportsGpuInstancing = true;
    }

    /// <summary>
    /// JsonUtility-compatible container for all 16 Meridian City districts in buildings.json.
    /// </summary>
    [Serializable]
    public class BodiesByDistrictMap
    {
        public List<HouseKitBodyDef> old_town = new List<HouseKitBodyDef>();
        public List<HouseKitBodyDef> downtown = new List<HouseKitBodyDef>();
        public List<HouseKitBodyDef> green_river_apts = new List<HouseKitBodyDef>();
        public List<HouseKitBodyDef> maple_suburbs = new List<HouseKitBodyDef>();
        public List<HouseKitBodyDef> tin_slums = new List<HouseKitBodyDef>();
        public List<HouseKitBodyDef> forge_industrial = new List<HouseKitBodyDef>();
        public List<HouseKitBodyDef> meridian_port = new List<HouseKitBodyDef>();
        public List<HouseKitBodyDef> salt_rock_village = new List<HouseKitBodyDef>();
        public List<HouseKitBodyDef> greenfield_farms = new List<HouseKitBodyDef>();
        public List<HouseKitBodyDef> golden_hills = new List<HouseKitBodyDef>();
        public List<HouseKitBodyDef> university_hospital = new List<HouseKitBodyDef>();
        public List<HouseKitBodyDef> neon_strip = new List<HouseKitBodyDef>();
        public List<HouseKitBodyDef> lighthouse_island = new List<HouseKitBodyDef>();
        public List<HouseKitBodyDef> pine_forest_mine = new List<HouseKitBodyDef>();
        public List<HouseKitBodyDef> underground_network = new List<HouseKitBodyDef>();
        public List<HouseKitBodyDef> meadow_airfield = new List<HouseKitBodyDef>();

        public List<HouseKitBodyDef> GetBodiesForDistrict(string districtId)
        {
            if (string.IsNullOrEmpty(districtId)) return old_town;
            switch (districtId)
            {
                case "old_town": return old_town;
                case "downtown": return downtown;
                case "green_river_apts": return green_river_apts;
                case "maple_suburbs": return maple_suburbs;
                case "tin_slums": return tin_slums;
                case "forge_industrial": return forge_industrial;
                case "meridian_port": return meridian_port;
                case "salt_rock_village": return salt_rock_village;
                case "greenfield_farms": return greenfield_farms;
                case "golden_hills": return golden_hills;
                case "university_hospital": return university_hospital;
                case "neon_strip": return neon_strip;
                case "lighthouse_island": return lighthouse_island;
                case "pine_forest_mine": return pine_forest_mine;
                case "underground_network": return underground_network;
                case "meadow_airfield": return meadow_airfield;
                default: return old_town;
            }
        }
    }

    // ======================== GENERATED RUNTIME SPECS & COMPONENTS ========================

    [Serializable]
    public class DoorUnitAttachment
    {
        public string DoorUnitId;
        public string PrefabId;
        public string DoorSocketName;
        public bool IsDetachedDoorUnit;
        public float FoyerDepthMeters;
        public float OpenAngleDeg;
        public bool HasPeephole;
        public bool HasDoorbell;
        public bool HasWelcomeMat;
        public bool HasPorchLight;
        public string FrameNodeName;
        public string DoorPivotNodeName;
        public string FoyerNodeName;
        public string WindowGlowMeshNodeName;
        public string DoorstepAnchorNodeName;
        public string DoorNumberPlateNodeName;
        public string DoorNumber;
    }

    [Serializable]
    public class GeneratedHouseSpec
    {
        public string HouseId;
        public string DistrictId;
        public int BlockIndex;
        public int LotIndex;
        public Vector3 WorldPosition;
        public float YawDegrees;
        public string BodyId;
        public string BodyModelId;
        public string WallColorId;
        public string WallColorHex;
        public string TrimColorId;
        public string RoofId;
        public string RoofModelId;
        public string WindowStyleId;
        public string PorchStyleId;
        public int WearLevel;
        public List<string> FacadePropIds = new List<string>();
        public DoorUnitAttachment DoorUnit;

        public bool IsDetachedDoorUnit => DoorUnit != null && DoorUnit.IsDetachedDoorUnit;
        public float FoyerDepthMeters => DoorUnit != null ? DoorUnit.FoyerDepthMeters : 0f;
        public string VariationKey => $"{BodyId}|{WallColorId}|{RoofId}";

        public bool SharesCoreTuple(GeneratedHouseSpec other)
        {
            if (other == null) return false;
            return string.Equals(BodyId, other.BodyId, StringComparison.Ordinal)
                && string.Equals(WallColorId, other.WallColorId, StringComparison.Ordinal)
                && string.Equals(RoofId, other.RoofId, StringComparison.Ordinal);
        }
    }

    [Serializable]
    public class GeneratedStreetBlock
    {
        public string DistrictId;
        public int BlockIndex;
        public int Seed;
        public float AdjacentCheckRadiusMeters;
        public List<GeneratedHouseSpec> Houses = new List<GeneratedHouseSpec>();

        public int DistinctVariationCount
        {
            get
            {
                var set = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < Houses.Count; i++)
                {
                    if (Houses[i] != null)
                        set.Add(Houses[i].VariationKey);
                }
                return set.Count;
            }
        }

        public bool HasAdjacentDuplicate
        {
            get
            {
                for (int i = 0; i < Houses.Count; i++)
                {
                    var a = Houses[i];
                    if (a == null) continue;
                    if (i + 1 < Houses.Count && a.SharesCoreTuple(Houses[i + 1]))
                        return true;
                    for (int j = i + 1; j < Houses.Count; j++)
                    {
                        var b = Houses[j];
                        if (b == null) continue;
                        if (Vector3.Distance(a.WorldPosition, b.WorldPosition) <= AdjacentCheckRadiusMeters && a.SharesCoreTuple(b))
                            return true;
                    }
                }
                return false;
            }
        }
    }

    /// <summary>
    /// Runtime marker component attached to spawned detached DoorUnit hierarchies.
    /// </summary>
    public class HouseKitDoorUnitComponent : MonoBehaviour
    {
        public string DoorUnitId { get; private set; }
        public string DoorNumber { get; private set; }
        public bool IsDetachedDoorUnit { get; private set; }
        public float FoyerDepthMeters { get; private set; }
        public float OpenAngleDeg { get; private set; }
        public bool HasPeephole { get; private set; }
        public Transform DoorPivot { get; private set; }
        public Transform FoyerBox { get; private set; }
        public Transform DoorstepAnchor { get; private set; }

        public void Initialize(DoorUnitAttachment attachment, Transform pivot, Transform foyer, Transform doorstep)
        {
            DoorUnitId = attachment != null ? attachment.DoorUnitId : string.Empty;
            DoorNumber = attachment != null ? attachment.DoorNumber : string.Empty;
            IsDetachedDoorUnit = attachment != null && attachment.IsDetachedDoorUnit;
            FoyerDepthMeters = attachment != null ? attachment.FoyerDepthMeters : 1.5f;
            OpenAngleDeg = attachment != null ? attachment.OpenAngleDeg : 85f;
            HasPeephole = attachment != null && attachment.HasPeephole;
            DoorPivot = pivot;
            FoyerBox = foyer;
            DoorstepAnchor = doorstep;
        }
    }

    /// <summary>
    /// V5 Phase 4 HouseKit v2 deterministic street block generator for Meridian City (16 Districts).
    /// Enforces zero adjacent (bodyId, wallColorId, roofId) duplicates, >= 3 distinct variations per row,
    /// and detached DoorUnit attachment with 1.5m foyer depth.
    /// </summary>
    public class HouseKitV2Generator : MonoBehaviour
    {
        public const float CanonicalFoyerDepthMeters = 1.5f;
        public const float DefaultAdjacentRadiusMeters = 28f;
        public const int DefaultMinDistinctPerRow = 3;

        public static HouseKitV2Generator Instance { get; private set; }

        public bool IsLoaded { get; private set; }
        public int LoadedDistrictCount => _districts.Count;
        public int LoadedRoofStyleCount => _buildingsData != null && _buildingsData.roofStyles != null ? _buildingsData.roofStyles.Count : 0;
        public int LoadedWallColorCount => _buildingsData != null && _buildingsData.wallColors != null ? _buildingsData.wallColors.Count : 0;
        public int LoadedDoorUnitCount => _buildingsData != null && _buildingsData.doorUnits != null ? _buildingsData.doorUnits.Count : 0;

        public float AdjacentCheckRadiusMeters =>
            _buildingsData != null && _buildingsData.antiAdjacentDuplicateRule != null && _buildingsData.antiAdjacentDuplicateRule.adjacentCheckRadiusMeters > 0f
                ? _buildingsData.antiAdjacentDuplicateRule.adjacentCheckRadiusMeters
                : DefaultAdjacentRadiusMeters;

        public int MinDistinctVariationsPerRow =>
            _buildingsData != null && _buildingsData.antiAdjacentDuplicateRule != null && _buildingsData.antiAdjacentDuplicateRule.minDistinctFeaturesPerStreetBlock > 0
                ? _buildingsData.antiAdjacentDuplicateRule.minDistinctFeaturesPerStreetBlock
                : DefaultMinDistinctPerRow;

        private BuildingsV5File _buildingsData;
        private DistrictsV5File _districtsData;
        private readonly List<DistrictV5Def> _districts = new List<DistrictV5Def>();
        private readonly Dictionary<string, DistrictV5Def> _districtsById = new Dictionary<string, DistrictV5Def>(StringComparer.OrdinalIgnoreCase);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            if (!IsLoaded)
                LoadData();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public bool LoadData()
        {
            string buildingsJson = ScheduleIDataLocator.ReadDataText("buildings.json");
            string districtsJson = ScheduleIDataLocator.ReadDataText("districts.json");
            return LoadFromJson(buildingsJson, districtsJson);
        }

        public bool LoadFromJson(string buildingsJson, string districtsJson)
        {
            if (string.IsNullOrEmpty(buildingsJson) || string.IsNullOrEmpty(districtsJson))
                return false;

            try
            {
                _buildingsData = JsonUtility.FromJson<BuildingsV5File>(buildingsJson);
                _districtsData = JsonUtility.FromJson<DistrictsV5File>(districtsJson);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[HouseKitV2Generator] Failed parsing JSON: {ex.Message}");
                return false;
            }

            if (_buildingsData == null || _districtsData == null || _districtsData.districts == null)
                return false;

            _districts.Clear();
            _districtsById.Clear();
            for (int i = 0; i < _districtsData.districts.Count; i++)
            {
                var d = _districtsData.districts[i];
                if (d == null || string.IsNullOrEmpty(d.id)) continue;
                _districts.Add(d);
                _districtsById[d.id] = d;
            }

            IsLoaded = _districts.Count > 0 && LoadedRoofStyleCount > 0 && LoadedWallColorCount > 0 && LoadedDoorUnitCount > 0;
            return IsLoaded;
        }

        public IReadOnlyList<DistrictV5Def> GetAllDistricts() => _districts;

        public DistrictV5Def GetDistrict(string districtId)
        {
            if (string.IsNullOrEmpty(districtId)) return null;
            return _districtsById.TryGetValue(districtId, out var d) ? d : null;
        }

        public IReadOnlyList<HouseKitBodyDef> GetBodiesForDistrict(string districtId)
        {
            if (_buildingsData == null || _buildingsData.bodiesByDistrict == null)
                return Array.Empty<HouseKitBodyDef>();
            var list = _buildingsData.bodiesByDistrict.GetBodiesForDistrict(districtId);
            return list != null ? (IReadOnlyList<HouseKitBodyDef>)list : Array.Empty<HouseKitBodyDef>();
        }

        public GeneratedStreetBlock GenerateStreetBlock(
            string districtId,
            int blockIndex,
            int houseCount,
            int worldSeed = 5000,
            Vector3? origin = null,
            float spacingMeters = 16f)
        {
            if (!IsLoaded)
                LoadData();

            string resolvedDistrict = string.IsNullOrEmpty(districtId) ? "old_town" : districtId;
            int clampedCount = Mathf.Max(1, houseCount);
            float spacing = Mathf.Max(8f, spacingMeters);
            float adjacentRadius = AdjacentCheckRadiusMeters;

            Vector3 blockOrigin = origin ?? ComputeDefaultBlockOrigin(resolvedDistrict, blockIndex);
            var block = new GeneratedStreetBlock
            {
                DistrictId = resolvedDistrict,
                BlockIndex = blockIndex,
                Seed = worldSeed,
                AdjacentCheckRadiusMeters = adjacentRadius
            };

            IReadOnlyList<HouseKitBodyDef> bodies = GetBodiesForDistrict(resolvedDistrict);
            List<HouseKitRoofDef> roofs = GetAllowedRoofsForDistrict(resolvedDistrict);
            List<HouseKitWallColorDef> walls = _buildingsData != null && _buildingsData.wallColors != null
                ? _buildingsData.wallColors
                : new List<HouseKitWallColorDef>();
            List<HouseKitTrimColorDef> trims = _buildingsData != null && _buildingsData.trimColors != null
                ? _buildingsData.trimColors
                : new List<HouseKitTrimColorDef>();
            List<HouseKitWindowStyleDef> windows = _buildingsData != null && _buildingsData.windowStyles != null
                ? _buildingsData.windowStyles
                : new List<HouseKitWindowStyleDef>();
            List<HouseKitPorchStyleDef> porches = _buildingsData != null && _buildingsData.porchBalconyStyles != null
                ? _buildingsData.porchBalconyStyles
                : new List<HouseKitPorchStyleDef>();
            List<HouseKitFacadePropDef> props = _buildingsData != null && _buildingsData.facadeProps != null
                ? _buildingsData.facadeProps
                : new List<HouseKitFacadePropDef>();
            List<HouseKitDoorUnitDef> doors = _buildingsData != null && _buildingsData.doorUnits != null
                ? _buildingsData.doorUnits
                : new List<HouseKitDoorUnitDef>();

            if (bodies.Count == 0 || roofs.Count == 0 || walls.Count == 0 || doors.Count == 0)
                return block;

            uint rng = ComputeDeterministicSeed(worldSeed, resolvedDistrict, blockIndex);
            var usedVariations = new HashSet<string>(StringComparer.Ordinal);
            int targetDistinct = Mathf.Min(clampedCount, MinDistinctVariationsPerRow);

            for (int lot = 0; lot < clampedCount; lot++)
            {
                Vector3 pos = blockOrigin + new Vector3(lot * spacing, 0f, 0f);
                int bodyIdx = (int)(NextUInt(ref rng) % (uint)bodies.Count);
                int wallIdx = (int)(NextUInt(ref rng) % (uint)walls.Count);
                int roofIdx = (int)(NextUInt(ref rng) % (uint)roofs.Count);

                bool needFreshVariation = usedVariations.Count < targetDistinct;
                SelectValidTuple(
                    bodies, walls, roofs,
                    block.Houses, pos, adjacentRadius,
                    usedVariations, needFreshVariation,
                    ref bodyIdx, ref wallIdx, ref roofIdx);

                HouseKitBodyDef body = bodies[bodyIdx];
                HouseKitWallColorDef wall = walls[wallIdx];
                HouseKitRoofDef roof = roofs[roofIdx];
                HouseKitTrimColorDef trim = trims.Count > 0 ? trims[(int)(NextUInt(ref rng) % (uint)trims.Count)] : null;
                HouseKitWindowStyleDef win = windows.Count > 0 ? windows[(int)(NextUInt(ref rng) % (uint)windows.Count)] : null;
                HouseKitPorchStyleDef porch = porches.Count > 0 ? porches[(int)(NextUInt(ref rng) % (uint)porches.Count)] : null;
                HouseKitDoorUnitDef door = SelectDoorUnitForDistrict(resolvedDistrict, doors, ref rng);

                int wearLevel = (_buildingsData.wearGrimeLevels != null && _buildingsData.wearGrimeLevels.Count > 0)
                    ? _buildingsData.wearGrimeLevels[(int)(NextUInt(ref rng) % (uint)_buildingsData.wearGrimeLevels.Count)].level
                    : (int)(NextUInt(ref rng) % 6u);

                var spec = new GeneratedHouseSpec
                {
                    HouseId = $"hk2_{resolvedDistrict}_b{blockIndex:D2}_l{lot:D2}",
                    DistrictId = resolvedDistrict,
                    BlockIndex = blockIndex,
                    LotIndex = lot,
                    WorldPosition = pos,
                    YawDegrees = (blockIndex % 2 == 0) ? 0f : 180f,
                    BodyId = body.id,
                    BodyModelId = body.modelId,
                    WallColorId = wall.id,
                    WallColorHex = wall.hex,
                    TrimColorId = trim != null ? trim.id : "trim_ivory",
                    RoofId = roof.id,
                    RoofModelId = roof.modelId,
                    WindowStyleId = win != null ? win.id : "win_colonial_shutter",
                    PorchStyleId = porch != null ? porch.id : "porch_wooden_veranda",
                    WearLevel = wearLevel,
                    DoorUnit = CreateDoorAttachment(door, blockIndex, lot)
                };

                if (props.Count > 0)
                {
                    int propCount = 1 + (int)(NextUInt(ref rng) % 3u);
                    for (int p = 0; p < propCount; p++)
                    {
                        string pid = props[(int)(NextUInt(ref rng) % (uint)props.Count)].id;
                        if (!spec.FacadePropIds.Contains(pid))
                            spec.FacadePropIds.Add(pid);
                    }
                }

                usedVariations.Add(spec.VariationKey);
                block.Houses.Add(spec);
            }

            return block;
        }

        public GameObject SpawnStreetBlockGameObjects(GeneratedStreetBlock block, Transform parent = null)
        {
            if (block == null) return null;

            var blockRoot = new GameObject($"StreetBlock_{block.DistrictId}_{block.BlockIndex:D2}");
            if (parent != null)
                blockRoot.transform.SetParent(parent, false);

            for (int i = 0; i < block.Houses.Count; i++)
            {
                GeneratedHouseSpec house = block.Houses[i];
                if (house == null) continue;

                var houseGo = new GameObject(house.HouseId);
                houseGo.transform.SetParent(blockRoot.transform, false);
                houseGo.transform.position = house.WorldPosition;
                houseGo.transform.rotation = Quaternion.Euler(0f, house.YawDegrees, 0f);

                AttachDetachedDoorUnit(houseGo.transform, house.DoorUnit);
            }

            return blockRoot;
        }

        public static HouseKitDoorUnitComponent AttachDetachedDoorUnit(Transform houseRoot, DoorUnitAttachment attachment)
        {
            if (houseRoot == null || attachment == null) return null;

            string socketName = string.IsNullOrEmpty(attachment.DoorSocketName) ? "DoorSocket" : attachment.DoorSocketName;
            var socketGo = new GameObject(socketName);
            socketGo.transform.SetParent(houseRoot, false);
            socketGo.transform.localPosition = Vector3.zero;

            var doorUnitGo = new GameObject(string.IsNullOrEmpty(attachment.PrefabId) ? "DoorUnit_Detached" : attachment.PrefabId);
            doorUnitGo.transform.SetParent(socketGo.transform, false);
            doorUnitGo.transform.localPosition = Vector3.zero;

            var frameGo = new GameObject(string.IsNullOrEmpty(attachment.FrameNodeName) ? "Door_Frame" : attachment.FrameNodeName);
            frameGo.transform.SetParent(doorUnitGo.transform, false);

            var pivotGo = new GameObject(string.IsNullOrEmpty(attachment.DoorPivotNodeName) ? "Door_Pivot" : attachment.DoorPivotNodeName);
            pivotGo.transform.SetParent(frameGo.transform, false);

            float foyerDepth = attachment.FoyerDepthMeters > 0f ? attachment.FoyerDepthMeters : CanonicalFoyerDepthMeters;
            var foyerGo = new GameObject(string.IsNullOrEmpty(attachment.FoyerNodeName) ? "Foyer_Box" : attachment.FoyerNodeName);
            foyerGo.transform.SetParent(doorUnitGo.transform, false);
            foyerGo.transform.localPosition = new Vector3(0f, 0f, -foyerDepth * 0.5f);
            foyerGo.transform.localScale = new Vector3(1.6f, 2.4f, foyerDepth);

            var glowGo = new GameObject(string.IsNullOrEmpty(attachment.WindowGlowMeshNodeName) ? "Window_Glow_Mesh" : attachment.WindowGlowMeshNodeName);
            glowGo.transform.SetParent(doorUnitGo.transform, false);

            var doorstepGo = new GameObject(string.IsNullOrEmpty(attachment.DoorstepAnchorNodeName) ? "Doorstep_Anchor" : attachment.DoorstepAnchorNodeName);
            doorstepGo.transform.SetParent(doorUnitGo.transform, false);
            doorstepGo.transform.localPosition = new Vector3(0f, 0f, 1.25f);

            var plateGo = new GameObject(string.IsNullOrEmpty(attachment.DoorNumberPlateNodeName) ? "Door_Number_Plate" : attachment.DoorNumberPlateNodeName);
            plateGo.transform.SetParent(doorUnitGo.transform, false);

            var comp = doorUnitGo.AddComponent<HouseKitDoorUnitComponent>();
            comp.Initialize(attachment, pivotGo.transform, foyerGo.transform, doorstepGo.transform);
            return comp;
        }

        public static bool ValidateStreetBlock(GeneratedStreetBlock block, out string error)
        {
            if (block == null || block.Houses == null || block.Houses.Count == 0)
            {
                error = "Street block is empty.";
                return false;
            }

            if (block.HasAdjacentDuplicate)
            {
                error = $"Adjacent duplicate (bodyId, wallColorId, roofId) detected in block {block.DistrictId}#{block.BlockIndex}.";
                return false;
            }

            if (block.Houses.Count >= DefaultMinDistinctPerRow && block.DistinctVariationCount < DefaultMinDistinctPerRow)
            {
                error = $"Street block has only {block.DistinctVariationCount} distinct variations (minimum {DefaultMinDistinctPerRow}).";
                return false;
            }

            for (int i = 0; i < block.Houses.Count; i++)
            {
                var h = block.Houses[i];
                if (h == null || !h.IsDetachedDoorUnit)
                {
                    error = $"House {i} is missing detached DoorUnit.";
                    return false;
                }
                if (Mathf.Abs(h.FoyerDepthMeters - CanonicalFoyerDepthMeters) > 0.001f)
                {
                    error = $"House {h.HouseId} foyer depth {h.FoyerDepthMeters}m != {CanonicalFoyerDepthMeters}m.";
                    return false;
                }
            }

            error = null;
            return true;
        }

        private List<HouseKitRoofDef> GetAllowedRoofsForDistrict(string districtId)
        {
            var result = new List<HouseKitRoofDef>();
            if (_buildingsData == null || _buildingsData.roofStyles == null)
                return result;

            for (int i = 0; i < _buildingsData.roofStyles.Count; i++)
            {
                var r = _buildingsData.roofStyles[i];
                if (r == null) continue;
                if (r.allowedDistricts == null || r.allowedDistricts.Count == 0 || r.allowedDistricts.Contains(districtId))
                    result.Add(r);
            }

            if (result.Count == 0)
                result.AddRange(_buildingsData.roofStyles);

            return result;
        }

        private static void SelectValidTuple(
            IReadOnlyList<HouseKitBodyDef> bodies,
            IReadOnlyList<HouseKitWallColorDef> walls,
            IReadOnlyList<HouseKitRoofDef> roofs,
            List<GeneratedHouseSpec> existing,
            Vector3 candidatePos,
            float adjacentRadius,
            HashSet<string> usedVariations,
            bool requireFreshVariation,
            ref int bodyIdx,
            ref int wallIdx,
            ref int roofIdx)
        {
            int totalCombos = bodies.Count * walls.Count * roofs.Count;
            int startBody = bodyIdx;
            int startWall = wallIdx;
            int startRoof = roofIdx;

            for (int pass = 0; pass < 2; pass++)
            {
                bool enforceFresh = requireFreshVariation && pass == 0;
                for (int attempt = 0; attempt < totalCombos; attempt++)
                {
                    int b = (startBody + attempt) % bodies.Count;
                    int w = (startWall + (attempt / bodies.Count) + attempt) % walls.Count;
                    int r = (startRoof + (attempt / (bodies.Count * walls.Count))) % roofs.Count;

                    string bId = bodies[b].id;
                    string wId = walls[w].id;
                    string rId = roofs[r].id;
                    string key = $"{bId}|{wId}|{rId}";

                    if (enforceFresh && usedVariations.Contains(key))
                        continue;

                    if (!ConflictsWithAdjacent(existing, candidatePos, adjacentRadius, bId, wId, rId))
                    {
                        bodyIdx = b;
                        wallIdx = w;
                        roofIdx = r;
                        return;
                    }
                }
            }
        }

        private static bool ConflictsWithAdjacent(
            List<GeneratedHouseSpec> existing,
            Vector3 candidatePos,
            float adjacentRadius,
            string bodyId,
            string wallColorId,
            string roofId)
        {
            if (existing.Count == 0) return false;

            // Always check immediate predecessor in row
            var prev = existing[existing.Count - 1];
            if (prev != null
                && string.Equals(prev.BodyId, bodyId, StringComparison.Ordinal)
                && string.Equals(prev.WallColorId, wallColorId, StringComparison.Ordinal)
                && string.Equals(prev.RoofId, roofId, StringComparison.Ordinal))
            {
                return true;
            }

            // Also check any house within adjacentCheckRadiusMeters
            for (int i = 0; i < existing.Count; i++)
            {
                var other = existing[i];
                if (other == null) continue;
                if (Vector3.Distance(other.WorldPosition, candidatePos) <= adjacentRadius
                    && string.Equals(other.BodyId, bodyId, StringComparison.Ordinal)
                    && string.Equals(other.WallColorId, wallColorId, StringComparison.Ordinal)
                    && string.Equals(other.RoofId, roofId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static HouseKitDoorUnitDef SelectDoorUnitForDistrict(string districtId, List<HouseKitDoorUnitDef> doors, ref uint rng)
        {
            string preferredPrefix = null;
            switch (districtId)
            {
                case "green_river_apts": preferredPrefix = "DoorUnit_Apartment"; break;
                case "tin_slums": preferredPrefix = "DoorUnit_Rusty"; break;
                case "golden_hills": preferredPrefix = "DoorUnit_Villa"; break;
                case "forge_industrial":
                case "meridian_port": preferredPrefix = "DoorUnit_Industrial"; break;
                case "underground_network": preferredPrefix = "DoorUnit_Peephole"; break;
            }

            if (!string.IsNullOrEmpty(preferredPrefix))
            {
                for (int i = 0; i < doors.Count; i++)
                {
                    if (doors[i] != null && doors[i].id != null && doors[i].id.StartsWith(preferredPrefix, StringComparison.OrdinalIgnoreCase))
                        return doors[i];
                }
            }

            return doors[(int)(NextUInt(ref rng) % (uint)doors.Count)];
        }

        private static DoorUnitAttachment CreateDoorAttachment(HouseKitDoorUnitDef def, int blockIndex, int lotIndex)
        {
            return new DoorUnitAttachment
            {
                DoorUnitId = def.id,
                PrefabId = string.IsNullOrEmpty(def.prefabId) ? def.id : def.prefabId,
                DoorSocketName = string.IsNullOrEmpty(def.doorSocketName) ? "DoorSocket" : def.doorSocketName,
                IsDetachedDoorUnit = true,
                FoyerDepthMeters = def.foyerDepthMeters > 0f ? def.foyerDepthMeters : CanonicalFoyerDepthMeters,
                OpenAngleDeg = def.openAngleDeg > 0f ? def.openAngleDeg : 85f,
                HasPeephole = def.hasPeephole,
                HasDoorbell = def.hasDoorbell,
                HasWelcomeMat = def.hasWelcomeMat,
                HasPorchLight = def.hasPorchLight,
                FrameNodeName = string.IsNullOrEmpty(def.frameNode) ? "Door_Frame" : def.frameNode,
                DoorPivotNodeName = string.IsNullOrEmpty(def.doorPivotNode) ? "Door_Pivot" : def.doorPivotNode,
                FoyerNodeName = string.IsNullOrEmpty(def.foyerNode) ? "Foyer_Box" : def.foyerNode,
                WindowGlowMeshNodeName = string.IsNullOrEmpty(def.windowGlowMeshNode) ? "Window_Glow_Mesh" : def.windowGlowMeshNode,
                DoorstepAnchorNodeName = string.IsNullOrEmpty(def.doorstepAnchorNode) ? "Doorstep_Anchor" : def.doorstepAnchorNode,
                DoorNumberPlateNodeName = string.IsNullOrEmpty(def.doorNumberPlateNode) ? "Door_Number_Plate" : def.doorNumberPlateNode,
                DoorNumber = $"{(blockIndex + 1) * 100 + lotIndex + 1}"
            };
        }

        private Vector3 ComputeDefaultBlockOrigin(string districtId, int blockIndex)
        {
            DistrictV5Def district = GetDistrict(districtId);
            if (district != null && district.worldBounds != null)
            {
                float x = district.worldBounds.minX + 16f;
                float z = district.worldBounds.minZ + 16f + blockIndex * 32f;
                return new Vector3(x, 0f, z);
            }
            return new Vector3(0f, 0f, blockIndex * 32f);
        }

        private static uint ComputeDeterministicSeed(int worldSeed, string districtId, int blockIndex)
        {
            unchecked
            {
                uint hash = 2166136261u;
                hash = (hash ^ (uint)worldSeed) * 16777619u;
                hash = (hash ^ (uint)blockIndex) * 16777619u;
                if (!string.IsNullOrEmpty(districtId))
                {
                    for (int i = 0; i < districtId.Length; i++)
                        hash = (hash ^ districtId[i]) * 16777619u;
                }
                return hash == 0u ? 0x9E3779B9u : hash;
            }
        }

        private static uint NextUInt(ref uint state)
        {
            unchecked
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                return state;
            }
        }
    }
}
