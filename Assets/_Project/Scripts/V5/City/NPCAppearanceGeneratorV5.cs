using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.V5.City
{
    // ======================== DATA MODELS (npc_archetypes.json & routines.json) ========================

    [Serializable]
    public class NpcArchetypesV5File
    {
        public string version;
        public bool adultsOnlyPolicy = true;
        public int minNpcAgeYears = 20;
        public int populationTarget = 420;
        public int networkSeedBytes = 16;
        public NpcAntiDuplicateRuleDef antiDuplicateRule = new NpcAntiDuplicateRuleDef();
        public List<CrowdLodTierDef> lodTiers = new List<CrowdLodTierDef>();
        public List<string> workerUniformVariants = new List<string>();
        public List<NpcArchetypeV5Def> archetypes = new List<NpcArchetypeV5Def>();
    }

    [Serializable]
    public class NpcAntiDuplicateRuleDef
    {
        public float radiusMeters = 30f;
        public int maxSharedPrimaryFeatures = 2;
        public int totalPrimaryFeatures = 6;
    }

    [Serializable]
    public class CrowdLodTierDef
    {
        public string tier;
        public float maxDistanceMeters;
        public float minDistanceMeters;
        public int serverMaxActive;
        public int animatorHz;
        public bool useNavMesh;
        public bool useIK;
        public bool abstractSplineOnly;
    }

    [Serializable]
    public class NpcArchetypeV5Def
    {
        public string id;
        public string nameKey;
        public bool isAdult = true;
        public List<string> districtIds = new List<string>();
        public string routineId;
        public string spendingPower;
        public int baseTrust = 50;
        public string defaultTopId;
        public string defaultBottomId;
        public string weatherRaincoatOverride;
        public string modelId;
    }

    [Serializable]
    public class RoutinesV5File
    {
        public string version;
        public int dayCycleHours = 24;
        public List<CityPulseMilestoneDef> cityPulseMilestones = new List<CityPulseMilestoneDef>();
        public List<RoutineV5Def> routines = new List<RoutineV5Def>();
    }

    [Serializable]
    public class CityPulseMilestoneDef
    {
        public float hour;
        public string eventName;
        public bool windowGlow;
        public string descKey;
    }

    [Serializable]
    public class RoutineV5Def
    {
        public string id;
        public string nameKey;
        public List<RoutineBlockV5Def> blocks = new List<RoutineBlockV5Def>();
    }

    [Serializable]
    public class RoutineBlockV5Def
    {
        public float startHour;
        public float endHour;
        public string state;
        public string locationTag;
        public bool windowGlow;
    }

    // ======================== RUNTIME RESIDENT & LOD TYPES ========================

    public enum CrowdLodTier
    {
        TierA = 0, // < 35m, server-wide cap 60, 30Hz, NavMesh + IK
        TierB = 1, // 35-120m (or TierA overflow), 15Hz, no IK, no NavMesh
        TierC = 2  // > 120m, spline/schedule only
    }

    [Serializable]
    public struct NpcAppearanceFeatures
    {
        public int BodyType;
        public int SkinTone;
        public int HairStyle;
        public string TopId;
        public string BottomId;
        public string HatOrGlasses;

        public int CountSharedPrimaryFeatures(NpcAppearanceFeatures other)
        {
            int shared = 0;
            if (BodyType == other.BodyType) shared++;
            if (SkinTone == other.SkinTone) shared++;
            if (HairStyle == other.HairStyle) shared++;
            if (string.Equals(TopId, other.TopId, StringComparison.Ordinal)) shared++;
            if (string.Equals(BottomId, other.BottomId, StringComparison.Ordinal)) shared++;
            if (string.Equals(HatOrGlasses, other.HatOrGlasses, StringComparison.Ordinal)) shared++;
            return shared;
        }
    }

    [Serializable]
    public class GeneratedNpcResident
    {
        public string NpcId;
        public string ArchetypeId;
        public string HomeDistrictId;
        public string RoutineId;
        public int AgeYears;
        public bool IsAdult;
        public byte[] AppearanceSeed;
        public NpcAppearanceFeatures Features;
        public Vector3 HomePosition;
        public Vector3 WorkPosition;
        public Vector3 CurrentPosition;
        public CrowdLodTier CurrentLodTier;
        public int AnimatorUpdateHz;
        public bool UseNavMesh;
        public bool UseIK;
        public bool SplineScheduleOnly;
        public string CurrentRoutineState;
        public string CurrentLocationTag;
        public bool IsHomeWindowLit;
        public bool IsAtHome;
    }

    /// <summary>
    /// V5 Phase 4 City Resident Generator & Crowd LOD / 24h Schedule Controller.
    /// Generates 420+ adult-only residents (16-byte deterministic seed) across 30 archetypes,
    /// enforces the 30m Anti-Duplicate Rule (<= 2/6 shared primary features),
    /// 3-Tier Crowd LOD (Tier A <35m capped at 60 server-wide, Tier B 35-120m 15Hz no IK, Tier C >120m spline/schedule only),
    /// and 24h morning commute (07:00-08:30) / night return & window glow (19:00-23:00).
    /// </summary>
    public class NPCAppearanceGeneratorV5 : MonoBehaviour
    {
        public const int SeedByteLength = 16;
        public const int MinAdultAgeYears = 20;
        public const int MaxAdultAgeYears = 68;
        public const int DefaultPopulationTarget = 420;
        public const float AntiDuplicateRadiusMeters = 30f;
        public const int MaxSharedPrimaryFeatures = 2;
        public const float TierAMaxDistanceMeters = 35f;
        public const int TierAServerCap = 60;
        public const float TierBMaxDistanceMeters = 120f;

        private const int BodyTypeCount = 8;
        private const int SkinToneCount = 10;
        private const int HairStyleCount = 24;
        private const int TopVariantCount = 36;
        private const int BottomVariantCount = 24;

        private static readonly string[] HatOrGlassesPool =
        {
            "acc_none_00",
            "acc_glasses_round",
            "acc_glasses_square",
            "acc_shades_aviator",
            "acc_shades_sport",
            "acc_cap_baseball",
            "acc_beanie_knit",
            "acc_fedora_felt",
            "acc_bucket_hat",
            "acc_flatcap_wool",
            "acc_visor_street",
            "acc_beret_classic",
            "acc_hardhat_work",
            "acc_bandana_head",
            "acc_glasses_reading",
            "acc_goggles_brass"
        };

        public static NPCAppearanceGeneratorV5 Instance { get; private set; }

        public bool IsLoaded { get; private set; }
        public int ArchetypeCount => _archetypes.Count;
        public int RoutineCount => _routinesById.Count;
        public int PopulationTarget => _archetypesData != null && _archetypesData.populationTarget >= DefaultPopulationTarget
            ? _archetypesData.populationTarget
            : DefaultPopulationTarget;
        public IReadOnlyList<GeneratedNpcResident> Residents => _residents;

        private NpcArchetypesV5File _archetypesData;
        private RoutinesV5File _routinesData;
        private readonly List<NpcArchetypeV5Def> _archetypes = new List<NpcArchetypeV5Def>();
        private readonly Dictionary<string, RoutineV5Def> _routinesById = new Dictionary<string, RoutineV5Def>(StringComparer.OrdinalIgnoreCase);
        private readonly List<GeneratedNpcResident> _residents = new List<GeneratedNpcResident>();
        private readonly List<int> _tierACandidates = new List<int>(128);
        private readonly List<float> _residentDistances = new List<float>(512);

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
            string archJson = ScheduleIDataLocator.ReadDataText("npc_archetypes.json");
            string routinesJson = ScheduleIDataLocator.ReadDataText("routines.json");
            return LoadFromJson(archJson, routinesJson);
        }

        public bool LoadFromJson(string archetypesJson, string routinesJson)
        {
            if (string.IsNullOrEmpty(archetypesJson) || string.IsNullOrEmpty(routinesJson))
                return false;

            try
            {
                _archetypesData = JsonUtility.FromJson<NpcArchetypesV5File>(archetypesJson);
                _routinesData = JsonUtility.FromJson<RoutinesV5File>(routinesJson);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[NPCAppearanceGeneratorV5] Failed parsing JSON: {ex.Message}");
                return false;
            }

            if (_archetypesData == null || _archetypesData.archetypes == null || _routinesData == null || _routinesData.routines == null)
                return false;

            _archetypes.Clear();
            for (int i = 0; i < _archetypesData.archetypes.Count; i++)
            {
                var arch = _archetypesData.archetypes[i];
                if (arch != null && !string.IsNullOrEmpty(arch.id))
                    _archetypes.Add(arch);
            }

            _routinesById.Clear();
            for (int i = 0; i < _routinesData.routines.Count; i++)
            {
                var rtn = _routinesData.routines[i];
                if (rtn != null && !string.IsNullOrEmpty(rtn.id))
                    _routinesById[rtn.id] = rtn;
            }

            IsLoaded = _archetypes.Count > 0 && _routinesById.Count > 0;
            return IsLoaded;
        }

        public IReadOnlyList<GeneratedNpcResident> GenerateCityPopulation(int count = DefaultPopulationTarget, int worldSeed = 5000)
        {
            if (!IsLoaded)
                LoadData();

            int targetCount = Mathf.Max(count, DefaultPopulationTarget);
            _residents.Clear();
            if (_archetypes.Count == 0)
                return _residents;

            int minAge = _archetypesData != null && _archetypesData.minNpcAgeYears >= MinAdultAgeYears
                ? _archetypesData.minNpcAgeYears
                : MinAdultAgeYears;

            for (int i = 0; i < targetCount; i++)
            {
                NpcArchetypeV5Def arch = _archetypes[i % _archetypes.Count];
                string districtId = (arch.districtIds != null && arch.districtIds.Count > 0)
                    ? arch.districtIds[(i / _archetypes.Count) % arch.districtIds.Count]
                    : "old_town";

                byte[] seed16 = BuildDeterministicSeed16(worldSeed, i, arch.id);
                Vector3 homePos = ComputeDeterministicDistrictPosition(districtId, i, seed16, false);
                Vector3 workPos = ComputeDeterministicDistrictPosition(districtId, i, seed16, true);

                NpcAppearanceFeatures initial = DecodeFeaturesFromSeed(seed16, arch);
                NpcAppearanceFeatures resolved = ResolveAntiDuplicateFeatures(initial, homePos, seed16, null);

                int ageSpan = Mathf.Max(1, MaxAdultAgeYears - minAge + 1);
                int ageYears = minAge + (seed16[15] % ageSpan);

                var resident = new GeneratedNpcResident
                {
                    NpcId = $"npc_city_{i + 1:D4}",
                    ArchetypeId = arch.id,
                    HomeDistrictId = districtId,
                    RoutineId = string.IsNullOrEmpty(arch.routineId) ? "rtn_day_office" : arch.routineId,
                    AgeYears = ageYears,
                    IsAdult = true,
                    AppearanceSeed = seed16,
                    Features = resolved,
                    HomePosition = homePos,
                    WorkPosition = workPos,
                    CurrentPosition = homePos,
                    CurrentLodTier = CrowdLodTier.TierC,
                    AnimatorUpdateHz = 0,
                    UseNavMesh = false,
                    UseIK = false,
                    SplineScheduleOnly = true,
                    CurrentRoutineState = "Sleep",
                    CurrentLocationTag = "Home",
                    IsHomeWindowLit = false,
                    IsAtHome = true
                };

                _residents.Add(resident);
            }

            return _residents;
        }

        public bool ValidateAntiDuplicateAtPosition(NpcAppearanceFeatures candidate, Vector3 position, string ignoreNpcId = null)
        {
            float radiusSq = AntiDuplicateRadiusMeters * AntiDuplicateRadiusMeters;
            for (int i = 0; i < _residents.Count; i++)
            {
                GeneratedNpcResident other = _residents[i];
                if (other == null) continue;
                if (!string.IsNullOrEmpty(ignoreNpcId) && string.Equals(other.NpcId, ignoreNpcId, StringComparison.Ordinal))
                    continue;

                Vector3 delta = other.CurrentPosition - position;
                if (delta.sqrMagnitude <= radiusSq)
                {
                    if (candidate.CountSharedPrimaryFeatures(other.Features) > MaxSharedPrimaryFeatures)
                        return false;
                }
            }
            return true;
        }

        public NpcAppearanceFeatures ResolveAntiDuplicateFeatures(
            NpcAppearanceFeatures initial,
            Vector3 position,
            byte[] seed16,
            string ignoreNpcId = null)
        {
            NpcAppearanceFeatures candidate = initial;
            if (ValidateAntiDuplicateAtPosition(candidate, position, ignoreNpcId))
                return candidate;

            for (int attempt = 1; attempt <= 96; attempt++)
            {
                candidate.BodyType = (initial.BodyType + attempt) % BodyTypeCount;
                candidate.SkinTone = (initial.SkinTone + attempt * 3) % SkinToneCount;
                candidate.HairStyle = (initial.HairStyle + attempt * 5) % HairStyleCount;
                candidate.TopId = $"cloth_top_{((attempt * 7 + (seed16 != null && seed16.Length > 3 ? seed16[3] : 0)) % TopVariantCount) + 1:D2}";
                candidate.BottomId = $"cloth_bottom_{((attempt * 11 + (seed16 != null && seed16.Length > 4 ? seed16[4] : 0)) % BottomVariantCount) + 1:D2}";
                candidate.HatOrGlasses = HatOrGlassesPool[(attempt * 13 + (seed16 != null && seed16.Length > 5 ? seed16[5] : 0)) % HatOrGlassesPool.Length];

                if (ValidateAntiDuplicateAtPosition(candidate, position, ignoreNpcId))
                {
                    if (seed16 != null && seed16.Length == SeedByteLength)
                    {
                        seed16[0] = (byte)candidate.BodyType;
                        seed16[1] = (byte)candidate.SkinTone;
                        seed16[2] = (byte)candidate.HairStyle;
                        seed16[14] = (byte)(attempt & 0xFF);
                    }
                    return candidate;
                }
            }

            return candidate;
        }

        /// <summary>
        /// Evaluates 3-Tier Crowd LOD across all residents relative to all active players.
        /// Guarantees Tier A (&lt;35m) NEVER exceeds 60 NPCs server-wide; overflow demotes to Tier B.
        /// Returns active Tier A count.
        /// </summary>
        public int UpdateCrowdLod(IReadOnlyList<Vector3> playerPositions)
        {
            if (_residents.Count == 0)
                return 0;

            _tierACandidates.Clear();
            _residentDistances.Clear();

            bool hasPlayers = playerPositions != null && playerPositions.Count > 0;
            for (int i = 0; i < _residents.Count; i++)
            {
                GeneratedNpcResident npc = _residents[i];
                float minDist = float.MaxValue;
                if (hasPlayers)
                {
                    for (int p = 0; p < playerPositions.Count; p++)
                    {
                        float d = Vector3.Distance(npc.CurrentPosition, playerPositions[p]);
                        if (d < minDist) minDist = d;
                    }
                }
                _residentDistances.Add(minDist);

                if (minDist < TierAMaxDistanceMeters)
                {
                    _tierACandidates.Add(i);
                }
                else if (minDist <= TierBMaxDistanceMeters)
                {
                    ApplyLodTier(npc, CrowdLodTier.TierB);
                }
                else
                {
                    ApplyLodTier(npc, CrowdLodTier.TierC);
                }
            }

            // Sort Tier A candidates by distance ascending so closest <= 60 get full Tier A
            _tierACandidates.Sort((a, b) => _residentDistances[a].CompareTo(_residentDistances[b]));

            int tierACount = 0;
            for (int i = 0; i < _tierACandidates.Count; i++)
            {
                GeneratedNpcResident npc = _residents[_tierACandidates[i]];
                if (tierACount < TierAServerCap)
                {
                    ApplyLodTier(npc, CrowdLodTier.TierA);
                    tierACount++;
                }
                else
                {
                    ApplyLodTier(npc, CrowdLodTier.TierB);
                }
            }

            return tierACount;
        }

        public int UpdateCrowdLod(Vector3 playerPosition)
        {
            return UpdateCrowdLod(new[] { playerPosition });
        }

        /// <summary>
        /// Evaluates 24h schedules across all residents:
        /// Morning commute (07:00-08:30): leaves home; Night return (19:00-23:00): returns home &amp; lights window.
        /// </summary>
        public void EvaluateDailySchedule(float hourOfDay)
        {
            float normalizedHour = ((hourOfDay % 24f) + 24f) % 24f;
            for (int i = 0; i < _residents.Count; i++)
            {
                GeneratedNpcResident npc = _residents[i];
                if (npc == null) continue;

                RoutineBlockV5Def block = FindRoutineBlock(npc.RoutineId, normalizedHour);
                if (block != null)
                {
                    npc.CurrentRoutineState = block.state;
                    npc.CurrentLocationTag = block.locationTag;
                    npc.IsHomeWindowLit = block.windowGlow;
                    npc.IsAtHome = string.Equals(block.locationTag, "Home", StringComparison.OrdinalIgnoreCase);

                    if (string.Equals(block.state, "Commute", StringComparison.OrdinalIgnoreCase))
                    {
                        float span = Mathf.Max(0.01f, block.endHour - block.startHour);
                        float t = Mathf.Clamp01((normalizedHour - block.startHour) / span);
                        npc.CurrentPosition = Vector3.Lerp(npc.HomePosition, npc.WorkPosition, t);
                        npc.IsAtHome = false;
                    }
                    else if (npc.IsAtHome)
                    {
                        npc.CurrentPosition = npc.HomePosition;
                    }
                    else
                    {
                        npc.CurrentPosition = npc.WorkPosition;
                    }
                }
                else
                {
                    // Canonical fallback schedule
                    if (normalizedHour >= 7f && normalizedHour < 8.5f)
                    {
                        npc.CurrentRoutineState = "Commute";
                        npc.CurrentLocationTag = "Transit";
                        npc.IsAtHome = false;
                        npc.IsHomeWindowLit = false;
                        float t = Mathf.Clamp01((normalizedHour - 7f) / 1.5f);
                        npc.CurrentPosition = Vector3.Lerp(npc.HomePosition, npc.WorkPosition, t);
                    }
                    else if (normalizedHour >= 19f && normalizedHour < 23f)
                    {
                        npc.CurrentRoutineState = "LeisureOrHome";
                        npc.CurrentLocationTag = "Home";
                        npc.IsAtHome = true;
                        npc.IsHomeWindowLit = true;
                        npc.CurrentPosition = npc.HomePosition;
                    }
                    else if (normalizedHour >= 8.5f && normalizedHour < 19f)
                    {
                        npc.CurrentRoutineState = "Work";
                        npc.CurrentLocationTag = "WorkAnchor";
                        npc.IsAtHome = false;
                        npc.IsHomeWindowLit = false;
                        npc.CurrentPosition = npc.WorkPosition;
                    }
                    else
                    {
                        npc.CurrentRoutineState = "Sleep";
                        npc.CurrentLocationTag = "Home";
                        npc.IsAtHome = true;
                        npc.IsHomeWindowLit = normalizedHour >= 6f && normalizedHour < 7f;
                        npc.CurrentPosition = npc.HomePosition;
                    }
                }
            }
        }

        public int GetTierCount(CrowdLodTier tier)
        {
            int count = 0;
            for (int i = 0; i < _residents.Count; i++)
            {
                if (_residents[i] != null && _residents[i].CurrentLodTier == tier)
                    count++;
            }
            return count;
        }

        private RoutineBlockV5Def FindRoutineBlock(string routineId, float hour)
        {
            if (string.IsNullOrEmpty(routineId) || !_routinesById.TryGetValue(routineId, out var rtn))
            {
                if (!_routinesById.TryGetValue("rtn_day_office", out rtn))
                    return null;
            }

            if (rtn.blocks == null) return null;
            for (int i = 0; i < rtn.blocks.Count; i++)
            {
                var b = rtn.blocks[i];
                if (b != null && hour >= b.startHour && hour < b.endHour)
                    return b;
            }
            return null;
        }

        private static void ApplyLodTier(GeneratedNpcResident npc, CrowdLodTier tier)
        {
            npc.CurrentLodTier = tier;
            switch (tier)
            {
                case CrowdLodTier.TierA:
                    npc.AnimatorUpdateHz = 30;
                    npc.UseNavMesh = true;
                    npc.UseIK = true;
                    npc.SplineScheduleOnly = false;
                    break;
                case CrowdLodTier.TierB:
                    npc.AnimatorUpdateHz = 15;
                    npc.UseNavMesh = false;
                    npc.UseIK = false;
                    npc.SplineScheduleOnly = false;
                    break;
                default:
                    npc.AnimatorUpdateHz = 0;
                    npc.UseNavMesh = false;
                    npc.UseIK = false;
                    npc.SplineScheduleOnly = true;
                    break;
            }
        }

        private static byte[] BuildDeterministicSeed16(int worldSeed, int npcIndex, string archetypeId)
        {
            var bytes = new byte[SeedByteLength];
            uint s = 2166136261u;
            unchecked
            {
                s = (s ^ (uint)worldSeed) * 16777619u;
                s = (s ^ (uint)(npcIndex + 1)) * 16777619u;
                if (!string.IsNullOrEmpty(archetypeId))
                {
                    for (int i = 0; i < archetypeId.Length; i++)
                        s = (s ^ archetypeId[i]) * 16777619u;
                }
                if (s == 0u) s = 0xA5A5A5A5u;

                for (int b = 0; b < SeedByteLength; b++)
                {
                    s ^= s << 13;
                    s ^= s >> 17;
                    s ^= s << 5;
                    bytes[b] = (byte)(s & 0xFFu);
                }
            }
            return bytes;
        }

        private static NpcAppearanceFeatures DecodeFeaturesFromSeed(byte[] seed16, NpcArchetypeV5Def arch)
        {
            int bodyType = seed16[0] % BodyTypeCount;
            int skinTone = seed16[1] % SkinToneCount;
            int hairStyle = seed16[2] % HairStyleCount;

            string topId = (seed16[3] % 3 == 0 && arch != null && !string.IsNullOrEmpty(arch.defaultTopId))
                ? arch.defaultTopId
                : $"cloth_top_{(seed16[3] % TopVariantCount) + 1:D2}";
            string bottomId = (seed16[4] % 3 == 0 && arch != null && !string.IsNullOrEmpty(arch.defaultBottomId))
                ? arch.defaultBottomId
                : $"cloth_bottom_{(seed16[4] % BottomVariantCount) + 1:D2}";
            string hatOrGlasses = HatOrGlassesPool[seed16[5] % HatOrGlassesPool.Length];

            return new NpcAppearanceFeatures
            {
                BodyType = bodyType,
                SkinTone = skinTone,
                HairStyle = hairStyle,
                TopId = topId,
                BottomId = bottomId,
                HatOrGlasses = hatOrGlasses
            };
        }

        private static Vector3 ComputeDeterministicDistrictPosition(string districtId, int index, byte[] seed16, bool isWork)
        {
            uint dHash = 0u;
            unchecked
            {
                if (!string.IsNullOrEmpty(districtId))
                {
                    for (int i = 0; i < districtId.Length; i++)
                        dHash = dHash * 31u + districtId[i];
                }
            }

            float sectorX = ((int)(dHash % 4u) - 1.5f) * 320f;
            float sectorZ = ((int)((dHash / 4u) % 4u) - 1.5f) * 320f;
            float localX = ((seed16[isWork ? 8 : 6] / 255f) - 0.5f) * 240f + ((index % 7) - 3) * 6f;
            float localZ = ((seed16[isWork ? 9 : 7] / 255f) - 0.5f) * 240f + (((index / 7) % 7) - 3) * 6f;
            return new Vector3(sectorX + localX, 0f, sectorZ + localZ);
        }
    }
}
