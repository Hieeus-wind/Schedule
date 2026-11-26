using System;
using System.Collections.Generic;
using ScheduleI.Core;
using UnityEngine;

namespace ScheduleI.V5.Minigames
{
    public enum FishBehaviorType
    {
        Mixed = 0,
        Dart = 1,
        Smooth = 2,
        Sinker = 3,
        Floater = 4
    }

    public enum FishingPhase
    {
        Idle = 0,
        ChargingCast = 1,
        WaitingForBite = 2,
        BiteWindow = 3,
        Reeling = 4,
        Caught = 5,
        Escaped = 6
    }

    [Serializable]
    public sealed class FishDefinition
    {
        public string id;
        public string nameKey;
        public string descKey;
        public string rarity = "common";
        public bool isLegendary;
        public FishBehaviorType behavior = FishBehaviorType.Mixed;
        public int difficulty = 1;
        public List<string> districts = new List<string>();
        public List<string> timeWindows = new List<string>();
        public List<string> weather = new List<string>();
        public int minRodTier = 1;
        public float basePrice = 20f;
        public float minWeightKg = 0.2f;
        public float maxWeightKg = 1.0f;
        public string iconId = string.Empty;
        public string modelId = string.Empty;

        public bool MatchesDistrict(string districtId)
        {
            if (string.IsNullOrEmpty(districtId)) return true;
            for (int i = 0; i < districts.Count; i++)
            {
                if (string.Equals(districts[i], districtId, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public bool MatchesTimeWindow(string timeWindow)
        {
            if (string.IsNullOrEmpty(timeWindow)) return true;
            for (int i = 0; i < timeWindows.Count; i++)
            {
                if (string.Equals(timeWindows[i], timeWindow, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public bool MatchesWeather(string weatherId)
        {
            if (string.IsNullOrEmpty(weatherId)) return true;
            for (int i = 0; i < weather.Count; i++)
            {
                if (string.Equals(weather[i], weatherId, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }

    public sealed class FishCatalog
    {
        public const string DefaultDataFile = "fish.json";

        private readonly List<FishDefinition> _allFish = new List<FishDefinition>();
        private readonly Dictionary<string, FishDefinition> _byId = new Dictionary<string, FishDefinition>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _crabTrapEligibleIds = new List<string>();

        public string Version { get; private set; } = "5.0.0";
        public int LegendaryCount { get; private set; }
        public bool IsLoaded { get; private set; }
        public int Count => _allFish.Count;
        public IReadOnlyList<FishDefinition> AllFish => _allFish;
        public IReadOnlyList<string> CrabTrapEligibleIds => _crabTrapEligibleIds;

        public bool LoadFromDataLocator(string fileName = DefaultDataFile)
        {
            string json = ScheduleIDataLocator.ReadDataText(fileName);
            if (string.IsNullOrEmpty(json)) return false;
            return LoadFromJson(json);
        }

        public bool LoadFromJson(string json)
        {
            _allFish.Clear();
            _byId.Clear();
            _crabTrapEligibleIds.Clear();
            LegendaryCount = 0;
            IsLoaded = false;

            if (string.IsNullOrEmpty(json)) return false;
            var root = SimpleJson.DeserializeObject(json);
            if (root == null) return false;

            Version = SimpleJson.GetString(root, "version", "5.0.0");

            if (root.TryGetValue("crabTrapEligibleIds", out var trapObj) && trapObj is List<object> trapList)
            {
                for (int i = 0; i < trapList.Count; i++)
                {
                    if (trapList[i] != null) _crabTrapEligibleIds.Add(trapList[i].ToString());
                }
            }

            if (root.TryGetValue("fish", out var fishObj) && fishObj is List<object> fishList)
            {
                for (int i = 0; i < fishList.Count; i++)
                {
                    if (!(fishList[i] is Dictionary<string, object> fd)) continue;
                    var fish = ParseFish(fd);
                    if (string.IsNullOrEmpty(fish.id)) continue;

                    _allFish.Add(fish);
                    _byId[fish.id] = fish;
                    if (fish.isLegendary) LegendaryCount++;
                }
            }

            IsLoaded = _allFish.Count > 0;
            return IsLoaded;
        }

        public FishDefinition GetById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return _byId.TryGetValue(id, out var fish) ? fish : null;
        }

        public static string HourToTimeWindow(int hour)
        {
            int h = ((hour % 24) + 24) % 24;
            if (h >= 5 && h <= 11) return "morning";
            if (h >= 12 && h <= 16) return "afternoon";
            if (h >= 17 && h <= 20) return "evening";
            return "night";
        }

        /// <summary>
        /// Filters all 45 fish from fish.json by districtId, hour (0..23), and weather.
        /// </summary>
        public List<FishDefinition> FilterEligibleFish(string districtId, int hour, string weather)
        {
            return FilterEligibleFish(districtId, hour, weather, 4);
        }

        public List<FishDefinition> FilterEligibleFish(string districtId, int hour, string weather, int rodTier)
        {
            var eligible = new List<FishDefinition>();
            string timeWindow = HourToTimeWindow(hour);
            int clampedRod = Mathf.Clamp(rodTier, 1, 4);

            for (int i = 0; i < _allFish.Count; i++)
            {
                var f = _allFish[i];
                if (f.minRodTier > clampedRod) continue;
                if (!f.MatchesDistrict(districtId)) continue;
                if (!f.MatchesTimeWindow(timeWindow)) continue;
                if (!f.MatchesWeather(weather)) continue;
                eligible.Add(f);
            }
            return eligible;
        }

        public FishDefinition PickRandomEligibleFish(string districtId, int hour, string weather, int rodTier = 4, System.Random rng = null)
        {
            var list = FilterEligibleFish(districtId, hour, weather, rodTier);
            if (list.Count == 0) return null;
            var r = rng ?? new System.Random();
            return list[r.Next(0, list.Count)];
        }

        private static FishDefinition ParseFish(Dictionary<string, object> fd)
        {
            string behaviorStr = SimpleJson.GetString(fd, "behavior", "Mixed");
            if (!Enum.TryParse(behaviorStr, true, out FishBehaviorType behavior))
            {
                behavior = FishBehaviorType.Mixed;
            }

            var fish = new FishDefinition
            {
                id = SimpleJson.GetString(fd, "id"),
                nameKey = SimpleJson.GetString(fd, "nameKey"),
                descKey = SimpleJson.GetString(fd, "descKey"),
                rarity = SimpleJson.GetString(fd, "rarity", "common"),
                isLegendary = SimpleJson.GetBool(fd, "isLegendary", false),
                behavior = behavior,
                difficulty = SimpleJson.GetInt(fd, "difficulty", 1),
                minRodTier = SimpleJson.GetInt(fd, "minRodTier", 1),
                basePrice = SimpleJson.GetFloat(fd, "basePrice", 20f),
                iconId = SimpleJson.GetString(fd, "iconId"),
                modelId = SimpleJson.GetString(fd, "modelId")
            };

            ReadStringList(fd, "districts", fish.districts);
            ReadStringList(fd, "timeWindows", fish.timeWindows);
            ReadStringList(fd, "weather", fish.weather);

            if (fd.TryGetValue("weightRangeKg", out var wrObj) && wrObj is List<object> wr && wr.Count >= 2)
            {
                fish.minWeightKg = ConvertToFloat(wr[0], 0.2f);
                fish.maxWeightKg = ConvertToFloat(wr[1], 1.0f);
            }

            return fish;
        }

        private static void ReadStringList(Dictionary<string, object> dict, string key, List<string> target)
        {
            if (dict.TryGetValue(key, out var obj) && obj is List<object> list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] != null) target.Add(list[i].ToString());
                }
            }
        }

        private static float ConvertToFloat(object val, float fallback)
        {
            if (val is double d) return (float)d;
            if (val is long l) return l;
            if (val != null && float.TryParse(val.ToString(), out float parsed)) return parsed;
            return fallback;
        }
    }

    // =========================================================================
    // #18 Stardew Vertical-Bar Fishing (mg_stardew_fishing)
    // =========================================================================
    public sealed class StardewFishingSession : MinigameSessionBase
    {
        public const string Id = "mg_stardew_fishing";
        public const string BiteAlertSymbol = "!";
        public const float CastChargeSeconds = 1.4f;
        public const float MinBiteWaitSeconds = 2.0f;
        public const float MaxBiteWaitSeconds = 12.0f;
        public const float BiteReactionWindowSeconds = 0.6f;
        public const float BaseBarHeightRatio = 0.24f;
        public const float TreasureChestChance = 0.18f;

        public FishingPhase Phase { get; private set; } = FishingPhase.Idle;
        public FishDefinition HookedFish { get; private set; }
        public int RodTier { get; }
        public float CastCharge01 { get; private set; }
        public float BiteWaitDuration { get; private set; }
        public float BiteWaitTimer { get; private set; }
        public float BiteWindowTimer { get; private set; }
        public string BitePromptText => Phase == FishingPhase.BiteWindow ? BiteAlertSymbol : string.Empty;

        // Vertical bar (0 = bottom, 1 = top)
        public float BarHeight { get; }
        public float BarBottom { get; private set; }
        public float BarTop => Mathf.Min(1f, BarBottom + BarHeight);
        public float BarVelocity { get; private set; }
        public bool IsHoldingReel { get; private set; }

        // Fish vertical position (0..1)
        public float FishPosition { get; private set; } = 0.35f;
        public float FishTargetPosition { get; private set; } = 0.50f;
        public bool IsFishInsideBar => FishPosition >= BarBottom && FishPosition <= BarTop;

        // Catch & Treasure
        public float CatchProgress { get; private set; } = 0.25f;
        public bool IsPerfectCatch { get; private set; } = true;
        public bool HasTreasureChest { get; private set; }
        public float TreasurePosition { get; private set; } = 0.7f;
        public float TreasureProgress { get; private set; }
        public bool TreasureChestCaptured { get; private set; }

        // Catch output
        public float CaughtWeightKg { get; private set; }
        public int FinalStarRating { get; private set; }
        public float SellValue { get; private set; }

        private readonly System.Random _rng;
        private float _aiRetargetTimer;

        public StardewFishingSession(FishDefinition targetFish, int rodTier = 1, int? seed = null, bool? forceTreasureChest = null)
            : base(Id, targetFish != null ? targetFish.difficulty : 1)
        {
            HookedFish = targetFish ?? new FishDefinition
            {
                id = "fish_harbor_sardine",
                behavior = FishBehaviorType.Smooth,
                difficulty = 1,
                basePrice = 18f,
                minWeightKg = 0.1f,
                maxWeightKg = 0.3f
            };
            RodTier = Mathf.Clamp(rodTier, 1, 4);
            BarHeight = Mathf.Clamp(BaseBarHeightRatio + (RodTier - 1) * 0.035f, 0.20f, 0.42f);
            _rng = seed.HasValue ? new System.Random(seed.Value) : new System.Random();

            HasTreasureChest = forceTreasureChest.HasValue
                ? forceTreasureChest.Value
                : _rng.NextDouble() < TreasureChestChance;
            TreasurePosition = Mathf.Lerp(0.15f, 0.85f, (float)_rng.NextDouble());
        }

        public bool BeginCast()
        {
            if (!IsActive || IsComplete || Phase != FishingPhase.Idle) return false;
            Phase = FishingPhase.ChargingCast;
            CastCharge01 = 0f;
            return true;
        }

        public bool ReleaseCast(float? overrideWaitSeconds = null)
        {
            if (!IsActive || IsComplete || Phase != FishingPhase.ChargingCast) return false;
            Phase = FishingPhase.WaitingForBite;
            BiteWaitTimer = 0f;
            BiteWaitDuration = overrideWaitSeconds.HasValue
                ? Mathf.Clamp(overrideWaitSeconds.Value, MinBiteWaitSeconds, MaxBiteWaitSeconds)
                : Mathf.Lerp(MinBiteWaitSeconds, MaxBiteWaitSeconds, (float)_rng.NextDouble());
            return true;
        }

        /// <summary>
        /// Attempts to hook the fish during the exact 0.6s "!" bite reaction window.
        /// </summary>
        public bool AttemptHook()
        {
            if (!IsActive || IsComplete) return false;

            if (Phase == FishingPhase.BiteWindow && BiteWindowTimer <= BiteReactionWindowSeconds)
            {
                Phase = FishingPhase.Reeling;
                BarBottom = 0.25f;
                BarVelocity = 0f;
                FishPosition = Mathf.Clamp(BarBottom + BarHeight * 0.5f, 0.1f, 0.9f);
                FishTargetPosition = FishPosition;
                CatchProgress = 0.25f;
                IsPerfectCatch = true;
                _aiRetargetTimer = 0.45f;
                return true;
            }

            if (Phase == FishingPhase.WaitingForBite || Phase == FishingPhase.BiteWindow)
            {
                Phase = FishingPhase.Escaped;
                IsPerfectCatch = false;
                CompleteSession(false, 0f, false);
            }
            return false;
        }

        public void SetReelInput(bool holdingReel)
        {
            IsHoldingReel = holdingReel;
        }

        public override void Tick(float deltaTime)
        {
            base.Tick(deltaTime);
            if (!IsActive || IsComplete || deltaTime <= 0f) return;

            switch (Phase)
            {
                case FishingPhase.ChargingCast:
                    CastCharge01 = Mathf.Clamp01(CastCharge01 + deltaTime / CastChargeSeconds);
                    break;

                case FishingPhase.WaitingForBite:
                    BiteWaitTimer += deltaTime;
                    if (BiteWaitTimer >= BiteWaitDuration)
                    {
                        Phase = FishingPhase.BiteWindow;
                        BiteWindowTimer = 0f;
                    }
                    break;

                case FishingPhase.BiteWindow:
                    BiteWindowTimer += deltaTime;
                    if (BiteWindowTimer > BiteReactionWindowSeconds)
                    {
                        Phase = FishingPhase.Escaped;
                        IsPerfectCatch = false;
                        CompleteSession(false, 0f, false);
                    }
                    break;

                case FishingPhase.Reeling:
                    TickReeling(deltaTime);
                    break;
            }
        }

        private void TickReeling(float deltaTime)
        {
            // 1. Update green bar physics
            const float gravity = -1.65f;
            const float reelAccel = 3.40f;
            BarVelocity += (IsHoldingReel ? (gravity + reelAccel) : gravity) * deltaTime;
            BarVelocity = Mathf.Clamp(BarVelocity, -1.25f, 1.25f);
            BarBottom += BarVelocity * deltaTime;

            if (BarBottom < 0f)
            {
                BarBottom = 0f;
                BarVelocity = -BarVelocity * 0.35f;
                if (Mathf.Abs(BarVelocity) < 0.08f) BarVelocity = 0f;
            }
            else if (BarBottom + BarHeight > 1f)
            {
                BarBottom = 1f - BarHeight;
                if (BarVelocity > 0f) BarVelocity = 0f;
            }

            // 2. Update fish AI across all 5 behaviors (Mixed, Dart, Smooth, Sinker, Floater)
            UpdateFishAI(deltaTime);

            // 3. Update catch progress & perfect catch tracking
            if (IsFishInsideBar)
            {
                CatchProgress = Mathf.Clamp01(CatchProgress + deltaTime * 0.28f);
            }
            else
            {
                IsPerfectCatch = false;
                CatchProgress = Mathf.Clamp01(CatchProgress - deltaTime * 0.22f);
            }

            // 4. Update treasure chest progress if present
            if (HasTreasureChest && !TreasureChestCaptured)
            {
                bool chestInside = TreasurePosition >= BarBottom && TreasurePosition <= BarTop;
                if (chestInside)
                {
                    TreasureProgress = Mathf.Clamp01(TreasureProgress + deltaTime * 0.45f);
                    if (TreasureProgress >= 1f)
                    {
                        TreasureChestCaptured = true;
                    }
                }
                else
                {
                    TreasureProgress = Mathf.Max(0f, TreasureProgress - deltaTime * 0.15f);
                }
            }

            QualityScore = CatchProgress;

            if (CatchProgress >= 1f)
            {
                Phase = FishingPhase.Caught;
                CaughtWeightKg = Mathf.Lerp(HookedFish.minWeightKg, HookedFish.maxWeightKg, Mathf.Clamp01(0.35f + CastCharge01 * 0.65f));
                float finalQuality = IsPerfectCatch ? 1f : Mathf.Clamp01(0.65f + CastCharge01 * 0.25f);
                FinalStarRating = MinigameFramework.GetStarRating(finalQuality, IsPerfectCatch);
                SellValue = HookedFish.basePrice * (1f + (FinalStarRating - 1) * 0.25f);
                CompleteSession(true, finalQuality, IsPerfectCatch);
            }
            else if (CatchProgress <= 0f)
            {
                Phase = FishingPhase.Escaped;
                TreasureChestCaptured = false;
                CompleteSession(false, 0f, false);
            }
        }

        private void UpdateFishAI(float deltaTime)
        {
            GetBehaviorParams(HookedFish.behavior, out float speedMult, out float burstChance, out float biasY);
            float diffScale = 0.65f + HookedFish.difficulty * 0.12f;

            _aiRetargetTimer -= deltaTime;
            if (_aiRetargetTimer <= 0f)
            {
                bool burst = _rng.NextDouble() < burstChance;
                float span = burst ? 0.55f : 0.28f;
                float randDelta = ((float)_rng.NextDouble() * 2f - 1f) * span + biasY * 0.35f;
                FishTargetPosition = Mathf.Clamp(FishPosition + randDelta, 0.04f, 0.96f);
                _aiRetargetTimer = burst ? 0.35f : Mathf.Lerp(0.55f, 1.35f, (float)_rng.NextDouble());
            }

            float moveSpeed = 0.42f * speedMult * diffScale;
            FishPosition = Mathf.MoveTowards(FishPosition, FishTargetPosition, moveSpeed * deltaTime);

            // Continuous Sinker / Floater drift bias
            if (!Mathf.Approximately(biasY, 0f))
            {
                FishPosition = Mathf.Clamp(FishPosition + biasY * 0.18f * deltaTime, 0.04f, 0.96f);
            }
        }

        private static void GetBehaviorParams(FishBehaviorType behavior, out float speedMult, out float burstChance, out float biasY)
        {
            switch (behavior)
            {
                case FishBehaviorType.Dart:
                    speedMult = 1.45f;
                    burstChance = 0.55f;
                    biasY = 0f;
                    break;
                case FishBehaviorType.Smooth:
                    speedMult = 0.78f;
                    burstChance = 0.08f;
                    biasY = 0f;
                    break;
                case FishBehaviorType.Sinker:
                    speedMult = 1.05f;
                    burstChance = 0.20f;
                    biasY = -0.35f;
                    break;
                case FishBehaviorType.Floater:
                    speedMult = 1.05f;
                    burstChance = 0.20f;
                    biasY = 0.35f;
                    break;
                default: // Mixed
                    speedMult = 1.0f;
                    burstChance = 0.25f;
                    biasY = 0f;
                    break;
            }
        }

        protected override MinigameReward BuildReward(float clampedQuality)
        {
            var r = base.BuildReward(clampedQuality);
            r.cleanCash = IsSuccess ? SellValue : 0f;
            r.starRating = IsSuccess ? FinalStarRating : 1;
            if (IsSuccess && HookedFish != null)
            {
                r.bonusItems.Add(HookedFish.id);
            }
            if (IsSuccess && TreasureChestCaptured)
            {
                r.bonusItems.Add("fishing_treasure_chest");
            }
            return r;
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["fishId"] = HookedFish != null ? HookedFish.id : string.Empty;
            metadata["behavior"] = HookedFish != null ? HookedFish.behavior.ToString() : string.Empty;
            metadata["isPerfectCatch"] = IsPerfectCatch.ToString();
            metadata["treasureChestCaptured"] = TreasureChestCaptured.ToString();
            metadata["weightKg"] = CaughtWeightKg.ToString("F2");
            metadata["starRating"] = FinalStarRating.ToString();
        }
    }

    // =========================================================================
    // CrabTrap (passive shellfish trap tied to fish.json crabTrapEligibleIds)
    // =========================================================================
    [Serializable]
    public sealed class CrabTrap
    {
        public string TrapId { get; }
        public string DistrictId { get; private set; } = string.Empty;
        public bool IsDeployed { get; private set; }
        public bool IsBaited { get; private set; }
        public float ReadyHours { get; }
        public float ElapsedHours { get; private set; }
        public bool HasCatch => !string.IsNullOrEmpty(CaughtFishId);
        public string CaughtFishId { get; private set; } = string.Empty;

        public CrabTrap(string trapId, float readyHours = 12f)
        {
            TrapId = string.IsNullOrEmpty(trapId) ? "crab_trap_01" : trapId;
            ReadyHours = Mathf.Max(1f, readyHours);
        }

        public bool Deploy(string districtId, bool baited = true)
        {
            if (string.IsNullOrEmpty(districtId)) return false;
            DistrictId = districtId;
            IsDeployed = true;
            IsBaited = baited;
            ElapsedHours = 0f;
            CaughtFishId = string.Empty;
            return true;
        }

        public void Rebait()
        {
            if (!IsDeployed) return;
            IsBaited = true;
        }

        public bool AdvanceHours(float hours, FishCatalog catalog, System.Random rng = null)
        {
            if (!IsDeployed || !IsBaited || HasCatch || hours <= 0f) return false;
            ElapsedHours += hours;
            if (ElapsedHours < ReadyHours) return false;

            var eligible = new List<string>();
            if (catalog != null && catalog.CrabTrapEligibleIds.Count > 0)
            {
                for (int i = 0; i < catalog.CrabTrapEligibleIds.Count; i++)
                {
                    string id = catalog.CrabTrapEligibleIds[i];
                    var def = catalog.GetById(id);
                    if (def == null || def.MatchesDistrict(DistrictId))
                    {
                        eligible.Add(id);
                    }
                }
                if (eligible.Count == 0)
                {
                    eligible.AddRange(catalog.CrabTrapEligibleIds);
                }
            }
            else
            {
                eligible.Add("fish_blue_crab");
            }

            var r = rng ?? new System.Random();
            CaughtFishId = eligible[r.Next(0, eligible.Count)];
            IsBaited = false;
            return true;
        }

        public bool CollectCatch(FishCatalog catalog, out FishDefinition caughtFish)
        {
            caughtFish = null;
            if (!HasCatch) return false;
            caughtFish = catalog != null ? catalog.GetById(CaughtFishId) : new FishDefinition { id = CaughtFishId, basePrice = 48f };
            CaughtFishId = string.Empty;
            ElapsedHours = 0f;
            return true;
        }
    }
}
