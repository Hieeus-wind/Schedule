using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScheduleI.V5.Minigames
{
    // =========================================================================
    // #1 SoilAndSeed (mg_soil_and_seed)
    // =========================================================================
    public sealed class SoilAndSeedSession : MinigameSessionBase
    {
        public const string Id = "mg_soil_and_seed";

        public float TargetSoilMin { get; } = 0.75f;
        public float TargetSoilMax { get; } = 0.88f;
        public int SeedSlotCount { get; }
        public float SoilFill { get; private set; }
        public bool IsCoveredWithSoil { get; private set; }
        public int SeedsPlacedCount { get; private set; }
        public float YieldBonus { get; private set; }
        public float GrowthSpeedBonus { get; private set; }

        private readonly bool[] _seedSlots;

        public SoilAndSeedSession(int seedSlotCount = 3, int difficulty = 1)
            : base(Id, difficulty)
        {
            SeedSlotCount = Mathf.Clamp(seedSlotCount, 1, 3);
            _seedSlots = new bool[SeedSlotCount];
        }

        public void PourSoil(float deltaTime, float pourRatePerSec = 0.45f)
        {
            if (!IsActive || IsComplete || deltaTime <= 0f) return;
            SoilFill = Mathf.Clamp01(SoilFill + deltaTime * Mathf.Max(0.05f, pourRatePerSec));
            RecalculateLiveQuality();
        }

        public bool PlaceSeed(int slotIndex)
        {
            if (!IsActive || IsComplete) return false;
            if (slotIndex < 0 || slotIndex >= SeedSlotCount) return false;
            if (_seedSlots[slotIndex]) return false;

            _seedSlots[slotIndex] = true;
            SeedsPlacedCount++;
            RecalculateLiveQuality();
            return true;
        }

        public bool CoverSeeds()
        {
            if (!IsActive || IsComplete) return false;
            if (SeedsPlacedCount <= 0) return false;
            IsCoveredWithSoil = true;
            RecalculateLiveQuality();
            return true;
        }

        public MinigameSessionResult FinalizePlanting()
        {
            if (!IsComplete)
            {
                float score = EvaluateScore();
                bool success = SeedsPlacedCount > 0 && SoilFill >= 0.35f;
                bool perfect = success &&
                               SoilFill >= TargetSoilMin &&
                               SoilFill <= TargetSoilMax &&
                               SeedsPlacedCount == SeedSlotCount &&
                               IsCoveredWithSoil;

                YieldBonus = perfect ? 0.20f : Mathf.Lerp(0f, 0.12f, score);
                GrowthSpeedBonus = perfect ? 0.15f : Mathf.Lerp(0f, 0.08f, score);
                CompleteSession(success, perfect ? 1f : score, perfect);
            }
            return BuildResult();
        }

        private void RecalculateLiveQuality()
        {
            QualityScore = EvaluateScore();
        }

        private float EvaluateScore()
        {
            float soilScore;
            if (SoilFill >= TargetSoilMin && SoilFill <= TargetSoilMax)
            {
                soilScore = 1f;
            }
            else
            {
                float dist = SoilFill < TargetSoilMin ? (TargetSoilMin - SoilFill) : (SoilFill - TargetSoilMax);
                soilScore = Mathf.Clamp01(1f - dist * 2.5f);
            }

            float seedScore = (float)SeedsPlacedCount / SeedSlotCount;
            float coverScore = IsCoveredWithSoil ? 1f : 0f;
            return Mathf.Clamp01(soilScore * 0.45f + seedScore * 0.35f + coverScore * 0.20f);
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["soilFill"] = SoilFill.ToString("F2");
            metadata["seedsPlaced"] = SeedsPlacedCount.ToString();
            metadata["yieldBonus"] = YieldBonus.ToString("F2");
            metadata["growthSpeedBonus"] = GrowthSpeedBonus.ToString("F2");
        }
    }

    // =========================================================================
    // #2 WateringPour (mg_watering_can)
    // =========================================================================
    public sealed class WateringPourSession : MinigameSessionBase
    {
        public const string Id = "mg_watering_can";

        public float GreenZoneMinPercent { get; } = 40f;
        public float GreenZoneMaxPercent { get; } = 80f;
        public float OverwaterWiltThresholdPercent { get; } = 90f;
        public float PourRateLitersPerSec { get; } = 1.2f;

        public float MaxCanLiters { get; }
        public float CurrentCanLiters { get; private set; }
        public float SoilMoisturePercent { get; private set; }
        public bool IsPouring { get; private set; }
        public bool RequiresRefill => CurrentCanLiters <= 0.001f;
        public bool IsOverwateredWilt => SoilMoisturePercent >= OverwaterWiltThresholdPercent;

        public WateringPourSession(float initialCanLiters = 3.0f, float maxCanLiters = 4.0f, float initialMoisturePercent = 15f, int difficulty = 1)
            : base(Id, difficulty)
        {
            MaxCanLiters = Mathf.Max(0.5f, maxCanLiters);
            CurrentCanLiters = Mathf.Clamp(initialCanLiters, 0f, MaxCanLiters);
            SoilMoisturePercent = Mathf.Clamp(initialMoisturePercent, 0f, 100f);
        }

        public void SetPouring(bool pouring)
        {
            if (!IsActive || IsComplete) return;
            IsPouring = pouring && !RequiresRefill;
        }

        public void RefillCan(float liters)
        {
            if (!IsActive || IsComplete || liters <= 0f) return;
            CurrentCanLiters = Mathf.Clamp(CurrentCanLiters + liters, 0f, MaxCanLiters);
        }

        public override void Tick(float deltaTime)
        {
            base.Tick(deltaTime);
            if (!IsActive || IsComplete || deltaTime <= 0f) return;

            if (IsPouring)
            {
                if (RequiresRefill)
                {
                    IsPouring = false;
                    return;
                }

                float poured = Mathf.Min(CurrentCanLiters, PourRateLitersPerSec * deltaTime);
                CurrentCanLiters = Mathf.Max(0f, CurrentCanLiters - poured);
                SoilMoisturePercent = Mathf.Clamp(SoilMoisturePercent + poured * 25f, 0f, 100f);

                if (RequiresRefill)
                {
                    IsPouring = false;
                }
            }

            QualityScore = EvaluateMoistureQuality();
        }

        public MinigameSessionResult StopAndFinish()
        {
            IsPouring = false;
            if (!IsComplete)
            {
                float q = EvaluateMoistureQuality();
                bool inGreen = SoilMoisturePercent >= GreenZoneMinPercent && SoilMoisturePercent <= GreenZoneMaxPercent;
                bool success = !IsOverwateredWilt && SoilMoisturePercent >= 25f;
                bool perfect = inGreen && Mathf.Abs(SoilMoisturePercent - 60f) <= 10f;
                CompleteSession(success, perfect ? 1f : q, perfect);
            }
            return BuildResult();
        }

        private float EvaluateMoistureQuality()
        {
            if (IsOverwateredWilt)
            {
                return Mathf.Clamp01(0.25f - (SoilMoisturePercent - OverwaterWiltThresholdPercent) * 0.025f);
            }
            if (SoilMoisturePercent >= GreenZoneMinPercent && SoilMoisturePercent <= GreenZoneMaxPercent)
            {
                float distFromCenter = Mathf.Abs(SoilMoisturePercent - 60f) / 20f;
                return Mathf.Clamp01(1f - distFromCenter * 0.15f);
            }
            if (SoilMoisturePercent < GreenZoneMinPercent)
            {
                return Mathf.Clamp01(SoilMoisturePercent / GreenZoneMinPercent * 0.75f);
            }
            return Mathf.Clamp01(0.75f - (SoilMoisturePercent - GreenZoneMaxPercent) / 10f * 0.5f);
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["soilMoisturePercent"] = SoilMoisturePercent.ToString("F1");
            metadata["isOverwateredWilt"] = IsOverwateredWilt.ToString();
            metadata["remainingCanLiters"] = CurrentCanLiters.ToString("F2");
        }
    }

    // =========================================================================
    // #3 TrimHarvest (mg_harvest_trim)
    // =========================================================================
    public sealed class TrimHarvestSession : MinigameSessionBase
    {
        public const string Id = "mg_harvest_trim";

        public int TotalCutNodes { get; } = 6;
        public float HitWindowSeconds { get; } = 0.45f;
        public float MissYieldPenalty { get; } = 0.15f;
        public float PerfectQualityBonus { get; } = 0.22f;

        public int CurrentNodeIndex { get; private set; }
        public int Hits { get; private set; }
        public int PerfectHits { get; private set; }
        public int Misses { get; private set; }
        public float NodeCyclePhase { get; private set; }
        public float YieldMultiplier { get; private set; } = 1f;

        private readonly float _cycleDuration;

        public TrimHarvestSession(int cutNodes = 6, int difficulty = 2)
            : base(Id, difficulty)
        {
            TotalCutNodes = Mathf.Max(1, cutNodes);
            _cycleDuration = Mathf.Max(0.8f, 1.8f - Difficulty * 0.12f);
        }

        public override void Tick(float deltaTime)
        {
            base.Tick(deltaTime);
            if (!IsActive || IsComplete || deltaTime <= 0f) return;

            NodeCyclePhase = (NodeCyclePhase + deltaTime / _cycleDuration) % 1f;
        }

        /// <summary>
        /// Attempts to snip the current node. Sweet spot is centered at phase 0.5f.
        /// </summary>
        public bool Snip(out bool wasPerfect)
        {
            wasPerfect = false;
            if (!IsActive || IsComplete) return false;

            float distSeconds = Mathf.Abs(NodeCyclePhase - 0.5f) * _cycleDuration;
            bool isHit = distSeconds <= HitWindowSeconds * 0.5f;
            wasPerfect = distSeconds <= HitWindowSeconds * 0.22f;

            if (isHit)
            {
                Hits++;
                if (wasPerfect) PerfectHits++;
            }
            else
            {
                Misses++;
                YieldMultiplier = Mathf.Max(0.25f, YieldMultiplier - MissYieldPenalty);
            }

            CurrentNodeIndex++;
            NodeCyclePhase = 0f;

            float baseRatio = (float)Hits / TotalCutNodes;
            float perfectRatio = (float)PerfectHits / TotalCutNodes;
            QualityScore = Mathf.Clamp01(baseRatio * 0.78f + perfectRatio * PerfectQualityBonus);

            if (CurrentNodeIndex >= TotalCutNodes)
            {
                bool allPerfect = PerfectHits == TotalCutNodes;
                CompleteSession(Hits > 0, allPerfect ? 1f : QualityScore, allPerfect);
            }

            return isHit;
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["hits"] = Hits.ToString();
            metadata["perfectHits"] = PerfectHits.ToString();
            metadata["misses"] = Misses.ToString();
            metadata["yieldMultiplier"] = YieldMultiplier.ToString("F2");
        }
    }

    // =========================================================================
    // #4 DryAndFlip (mg_dry_and_flip)
    // =========================================================================
    public sealed class DryAndFlipSession : MinigameSessionBase
    {
        public const string Id = "mg_dry_and_flip";

        public int BundlesPerRack { get; } = 4;
        public float FlipWindowMinutesGame { get; } = 45f;
        public float AirflowSweetMin { get; } = 0.45f;
        public float AirflowSweetMax { get; } = 0.70f;

        public float AirflowLevel { get; private set; } = 0.55f;
        public float GameMinutesElapsed { get; private set; }
        public float TargetDryMinutes { get; } = 120f;
        public int HungCount { get; private set; }
        public int FlippedOnTimeCount { get; private set; }

        private readonly bool[] _hung;
        private readonly bool[] _flipped;
        private float _sweetAirflowMinutes;

        public DryAndFlipSession(int bundlesPerRack = 4, int difficulty = 2)
            : base(Id, difficulty)
        {
            BundlesPerRack = Mathf.Clamp(bundlesPerRack, 1, 8);
            _hung = new bool[BundlesPerRack];
            _flipped = new bool[BundlesPerRack];
        }

        public bool HangBundle(int bundleIndex)
        {
            if (!IsActive || IsComplete) return false;
            if (bundleIndex < 0 || bundleIndex >= BundlesPerRack || _hung[bundleIndex]) return false;
            _hung[bundleIndex] = true;
            HungCount++;
            return true;
        }

        public void SetAirflow(float airflow01)
        {
            if (!IsActive || IsComplete) return;
            AirflowLevel = Mathf.Clamp01(airflow01);
        }

        public bool IsInFlipWindow()
        {
            float flipCenter = TargetDryMinutes * 0.5f;
            return Mathf.Abs(GameMinutesElapsed - flipCenter) <= FlipWindowMinutesGame * 0.5f;
        }

        public bool FlipBundle(int bundleIndex)
        {
            if (!IsActive || IsComplete) return false;
            if (bundleIndex < 0 || bundleIndex >= BundlesPerRack) return false;
            if (!_hung[bundleIndex] || _flipped[bundleIndex]) return false;

            _flipped[bundleIndex] = true;
            if (IsInFlipWindow())
            {
                FlippedOnTimeCount++;
            }
            return true;
        }

        public void AdvanceGameMinutes(float minutes)
        {
            if (!IsActive || IsComplete || minutes <= 0f) return;
            ElapsedSeconds += minutes;
            GameMinutesElapsed = Mathf.Min(TargetDryMinutes, GameMinutesElapsed + minutes);

            if (AirflowLevel >= AirflowSweetMin && AirflowLevel <= AirflowSweetMax)
            {
                _sweetAirflowMinutes += minutes;
            }

            UpdateQuality();

            if (GameMinutesElapsed >= TargetDryMinutes)
            {
                bool perfect = HungCount == BundlesPerRack &&
                               FlippedOnTimeCount == BundlesPerRack &&
                               (_sweetAirflowMinutes / TargetDryMinutes) >= 0.80f;
                CompleteSession(HungCount > 0, perfect ? 1f : QualityScore, perfect);
            }
        }

        public override void Tick(float deltaTime)
        {
            if (!IsActive || IsComplete || deltaTime <= 0f) return;
            // 1 real second = 2 in-game drying minutes during active minigame
            AdvanceGameMinutes(deltaTime * 2f);
        }

        private void UpdateQuality()
        {
            float hangRatio = (float)HungCount / BundlesPerRack;
            float flipRatio = (float)FlippedOnTimeCount / BundlesPerRack;
            float airflowRatio = GameMinutesElapsed > 0.01f ? Mathf.Clamp01(_sweetAirflowMinutes / GameMinutesElapsed) : 0f;
            QualityScore = Mathf.Clamp01(hangRatio * 0.25f + flipRatio * 0.45f + airflowRatio * 0.30f);
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["hungCount"] = HungCount.ToString();
            metadata["flippedOnTimeCount"] = FlippedOnTimeCount.ToString();
            metadata["airflowLevel"] = AirflowLevel.ToString("F2");
        }
    }

    // =========================================================================
    // #5 CureBurp (mg_cure_burp)
    // =========================================================================
    public sealed class CureBurpSession : MinigameSessionBase
    {
        public const string Id = "mg_cure_burp";

        public int BurpCyclesRequired { get; } = 3;
        public float GreenHumidityMin { get; } = 58f;
        public float GreenHumidityMax { get; } = 65f;
        public float MoldRiskOnMissedBurp { get; } = 0.25f;

        public float CurrentHumidityPercent { get; private set; } = 52f;
        public int CompletedCycles { get; private set; }
        public int PerfectBurps { get; private set; }
        public int MissedBurps { get; private set; }
        public float MoldRisk { get; private set; }
        public bool IsMoldy => MoldRisk >= 0.75f;
        public int StarUpgradeBonus { get; private set; }

        private readonly float _humidityRisePerSec;

        public CureBurpSession(int burpCycles = 3, int difficulty = 2)
            : base(Id, difficulty)
        {
            BurpCyclesRequired = Mathf.Max(1, burpCycles);
            _humidityRisePerSec = 4.5f + Difficulty * 0.8f;
        }

        public override void Tick(float deltaTime)
        {
            base.Tick(deltaTime);
            if (!IsActive || IsComplete || deltaTime <= 0f) return;

            CurrentHumidityPercent += _humidityRisePerSec * deltaTime;
            if (CurrentHumidityPercent >= 78f)
            {
                // Missed burp window: humidity spiked too high
                MissedBurps++;
                MoldRisk = Mathf.Clamp01(MoldRisk + MoldRiskOnMissedBurp);
                CompletedCycles++;
                CurrentHumidityPercent = 54f;
                CheckCompletion();
            }
        }

        public bool BurpJar(out bool inGreenWindow)
        {
            inGreenWindow = false;
            if (!IsActive || IsComplete) return false;

            inGreenWindow = CurrentHumidityPercent >= GreenHumidityMin && CurrentHumidityPercent <= GreenHumidityMax;
            if (inGreenWindow)
            {
                PerfectBurps++;
            }
            else if (CurrentHumidityPercent > GreenHumidityMax)
            {
                MissedBurps++;
                MoldRisk = Mathf.Clamp01(MoldRisk + MoldRiskOnMissedBurp * 0.6f);
            }

            CompletedCycles++;
            CurrentHumidityPercent = 52f;
            CheckCompletion();
            return true;
        }

        private void CheckCompletion()
        {
            float ratio = (float)PerfectBurps / BurpCyclesRequired;
            QualityScore = Mathf.Clamp01(ratio - MoldRisk * 0.5f);

            if (CompletedCycles >= BurpCyclesRequired || IsMoldy)
            {
                bool perfect = PerfectBurps == BurpCyclesRequired && MoldRisk <= 0.001f;
                StarUpgradeBonus = perfect ? 1 : 0;
                CompleteSession(!IsMoldy, perfect ? 1f : QualityScore, perfect);
            }
        }

        protected override MinigameReward BuildReward(float clampedQuality)
        {
            var r = base.BuildReward(clampedQuality);
            r.starRating = MinigameFramework.GetStarRating(clampedQuality, StarUpgradeBonus > 0);
            return r;
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["perfectBurps"] = PerfectBurps.ToString();
            metadata["missedBurps"] = MissedBurps.ToString();
            metadata["moldRisk"] = MoldRisk.ToString("F2");
            metadata["starUpgradeBonus"] = StarUpgradeBonus.ToString();
        }
    }

    // =========================================================================
    // #6 MixingStationSwirl (mg_mixing_station)
    // =========================================================================
    public sealed class MixingStationSwirlSession : MinigameSessionBase
    {
        public const string Id = "mg_mixing_station";

        public float TargetAdditiveRatio { get; }
        public float PourRatioTolerance { get; } = 0.08f;
        public int SwirlRotationsRequired { get; } = 6;

        public float BaseAmount { get; private set; }
        public float AdditiveAmount { get; private set; }
        public float TotalSwirlDegrees { get; private set; }
        public float CompletedRotations => TotalSwirlDegrees / 360f;
        public string CustomBrandName { get; private set; } = string.Empty;
        public bool SynergyUnlocked { get; private set; }

        public MixingStationSwirlSession(float targetAdditiveRatio = 0.30f, int swirlRotationsRequired = 6, int difficulty = 3)
            : base(Id, difficulty)
        {
            TargetAdditiveRatio = Mathf.Clamp(targetAdditiveRatio, 0.05f, 0.95f);
            SwirlRotationsRequired = Mathf.Max(1, swirlRotationsRequired);
        }

        public void PourBase(float amount)
        {
            if (!IsActive || IsComplete || amount <= 0f) return;
            BaseAmount += amount;
            UpdateQuality();
        }

        public void PourAdditive(float amount)
        {
            if (!IsActive || IsComplete || amount <= 0f) return;
            AdditiveAmount += amount;
            UpdateQuality();
        }

        public void AddSwirlDelta(float degrees)
        {
            if (!IsActive || IsComplete) return;
            TotalSwirlDegrees += Mathf.Abs(degrees);
            UpdateQuality();
        }

        public void SetCustomBrandName(string brandName)
        {
            if (string.IsNullOrWhiteSpace(brandName)) return;
            CustomBrandName = brandName.Trim();
        }

        public float CurrentAdditiveRatio
        {
            get
            {
                float total = BaseAmount + AdditiveAmount;
                return total > 0.0001f ? AdditiveAmount / total : 0f;
            }
        }

        public MinigameSessionResult FinalizeMix()
        {
            if (!IsComplete)
            {
                UpdateQuality();
                bool hasInputs = BaseAmount > 0f && AdditiveAmount > 0f;
                bool ratioWithinTol = Mathf.Abs(CurrentAdditiveRatio - TargetAdditiveRatio) <= PourRatioTolerance;
                bool swirlDone = CompletedRotations >= SwirlRotationsRequired;
                bool perfect = hasInputs && ratioWithinTol && swirlDone && QualityScore >= 0.90f;
                SynergyUnlocked = perfect;
                CompleteSession(hasInputs && swirlDone, perfect ? 1f : QualityScore, perfect);
            }
            return BuildResult();
        }

        private void UpdateQuality()
        {
            float ratioErr = Mathf.Abs(CurrentAdditiveRatio - TargetAdditiveRatio);
            float ratioScore = ratioErr <= PourRatioTolerance
                ? 1f - (ratioErr / PourRatioTolerance) * 0.15f
                : Mathf.Clamp01(0.85f - (ratioErr - PourRatioTolerance) * 2.2f);
            float swirlScore = Mathf.Clamp01(CompletedRotations / SwirlRotationsRequired);
            QualityScore = Mathf.Clamp01(ratioScore * 0.60f + swirlScore * 0.40f);
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["additiveRatio"] = CurrentAdditiveRatio.ToString("F3");
            metadata["swirlRotations"] = CompletedRotations.ToString("F2");
            metadata["synergyUnlocked"] = SynergyUnlocked.ToString();
            if (!string.IsNullOrEmpty(CustomBrandName))
            {
                metadata["customBrandName"] = CustomBrandName;
            }
        }
    }

    // =========================================================================
    // #7 ThermalPressureBalance (mg_heat_pressure_balance)
    // =========================================================================
    public sealed class ThermalPressureBalanceSession : MinigameSessionBase
    {
        public const string Id = "mg_heat_pressure_balance";

        public float CycleDurationSeconds { get; } = 24f;
        public float TempGreenMin { get; } = 0.40f;
        public float TempGreenMax { get; } = 0.65f;
        public float PressureGreenMin { get; } = 0.35f;
        public float PressureGreenMax { get; } = 0.68f;
        public float RedZoneOverheatSeconds { get; } = 4.0f;

        public float Temperature { get; private set; } = 0.50f;
        public float Pressure { get; private set; } = 0.50f;
        public float HeatValveInput { get; private set; }
        public float PressureValveInput { get; private set; }
        public float RedZoneTimer { get; private set; }
        public bool IsOverheated { get; private set; }
        public float OverheatSmellSpike { get; private set; }
        public float OverheatHeatSpike { get; private set; }

        private float _greenTimeAccumulated;

        public ThermalPressureBalanceSession(float cycleDurationSeconds = 24f, int difficulty = 5)
            : base(Id, difficulty)
        {
            CycleDurationSeconds = Mathf.Max(5f, cycleDurationSeconds);
        }

        public void SetValves(float heatValveDelta, float pressureValveDelta)
        {
            if (!IsActive || IsComplete) return;
            HeatValveInput = Mathf.Clamp(heatValveDelta, -1f, 1f);
            PressureValveInput = Mathf.Clamp(pressureValveDelta, -1f, 1f);
        }

        public override void Tick(float deltaTime)
        {
            base.Tick(deltaTime);
            if (!IsActive || IsComplete || deltaTime <= 0f) return;

            float drift = 0.08f + Difficulty * 0.015f;
            float wave = Mathf.Sin(ElapsedSeconds * 1.4f) * drift;
            Temperature = Mathf.Clamp01(Temperature + (HeatValveInput * 0.35f + wave) * deltaTime);
            Pressure = Mathf.Clamp01(Pressure + (PressureValveInput * 0.35f + (Temperature - 0.5f) * 0.25f) * deltaTime);

            bool tempGreen = Temperature >= TempGreenMin && Temperature <= TempGreenMax;
            bool pressGreen = Pressure >= PressureGreenMin && Pressure <= PressureGreenMax;
            bool inRed = Temperature >= 0.85f || Pressure >= 0.85f;

            if (tempGreen && pressGreen)
            {
                _greenTimeAccumulated += deltaTime;
                RedZoneTimer = Mathf.Max(0f, RedZoneTimer - deltaTime * 0.75f);
            }
            else if (inRed)
            {
                RedZoneTimer += deltaTime;
                if (RedZoneTimer >= RedZoneOverheatSeconds)
                {
                    IsOverheated = true;
                    OverheatSmellSpike = 30f;
                    OverheatHeatSpike = 12f;
                    CompleteSession(false, Mathf.Clamp01(_greenTimeAccumulated / CycleDurationSeconds) * 0.35f, false);
                    return;
                }
            }

            QualityScore = Mathf.Clamp01(_greenTimeAccumulated / Mathf.Max(0.01f, ElapsedSeconds));

            if (ElapsedSeconds >= CycleDurationSeconds)
            {
                float finalQ = Mathf.Clamp01(_greenTimeAccumulated / CycleDurationSeconds);
                CompleteSession(true, finalQ, finalQ >= 0.90f);
            }
        }

        protected override MinigameReward BuildReward(float clampedQuality)
        {
            var r = base.BuildReward(clampedQuality);
            r.heatDelta = IsOverheated ? OverheatHeatSpike : 0f;
            return r;
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["isOverheated"] = IsOverheated.ToString();
            metadata["overheatSmellSpike"] = OverheatSmellSpike.ToString("F0");
            metadata["overheatHeatSpike"] = OverheatHeatSpike.ToString("F0");
        }
    }

    // =========================================================================
    // #8 PillPressRhythm (mg_tablet_press_rhythm) with Jam fault & Unjam
    // =========================================================================
    public sealed class PillPressRhythmSession : MinigameSessionBase
    {
        public const string Id = "mg_tablet_press_rhythm";

        public int PressCycles { get; } = 8;
        public float SweetSpotWindowSeconds { get; } = 0.28f;
        public int JamOnConsecutiveMisses { get; } = 2;
        public float PerfectComboPriceBonus { get; } = 0.25f;

        public int CompletedPresses { get; private set; }
        public int SuccessfulPresses { get; private set; }
        public int CurrentCombo { get; private set; }
        public int MaxCombo { get; private set; }
        public int ConsecutiveMisses { get; private set; }
        public bool IsJammed { get; private set; }
        public int JamCount { get; private set; }
        public float PistonPhase { get; private set; }
        public float UnjamProgress { get; private set; }
        public float PriceBonusMultiplier { get; private set; } = 1f;

        private readonly float _strokeDuration;
        private readonly MachineStateControllerV5 _linkedMachine;

        public PillPressRhythmSession(int pressCycles = 8, int difficulty = 4, MachineStateControllerV5 linkedMachine = null)
            : base(Id, difficulty)
        {
            PressCycles = Mathf.Max(1, pressCycles);
            _strokeDuration = Mathf.Max(0.75f, 1.55f - Difficulty * 0.08f);
            _linkedMachine = linkedMachine;
        }

        public override void Tick(float deltaTime)
        {
            base.Tick(deltaTime);
            if (!IsActive || IsComplete || deltaTime <= 0f || IsJammed) return;

            PistonPhase = (PistonPhase + deltaTime / _strokeDuration) % 1f;
        }

        /// <summary>
        /// Pulls the pill press lever. Returns false if jammed or missed.
        /// 2 consecutive misses trigger MachineFaultV5.Jam until Unjam() is called.
        /// </summary>
        public bool PullLever()
        {
            if (!IsActive || IsComplete || IsJammed) return false;

            float distSeconds = Mathf.Abs(PistonPhase - 0.5f) * _strokeDuration;
            bool hit = distSeconds <= SweetSpotWindowSeconds * 0.5f;

            if (hit)
            {
                SuccessfulPresses++;
                CurrentCombo++;
                if (CurrentCombo > MaxCombo) MaxCombo = CurrentCombo;
                ConsecutiveMisses = 0;
            }
            else
            {
                CurrentCombo = 0;
                ConsecutiveMisses++;
                if (ConsecutiveMisses >= JamOnConsecutiveMisses)
                {
                    IsJammed = true;
                    JamCount++;
                    UnjamProgress = 0f;
                    _linkedMachine?.TriggerFault(MachineFaultV5.Jam);
                }
            }

            CompletedPresses++;
            PistonPhase = 0f;
            QualityScore = Mathf.Clamp01((float)SuccessfulPresses / PressCycles);

            if (!IsJammed && CompletedPresses >= PressCycles)
            {
                bool perfectCombo = MaxCombo == PressCycles && JamCount == 0;
                PriceBonusMultiplier = perfectCombo ? (1f + PerfectComboPriceBonus) : 1f;
                CompleteSession(SuccessfulPresses > 0, perfectCombo ? 1f : QualityScore, perfectCombo);
            }

            return hit;
        }

        /// <summary>
        /// Pulls the unjam lever incrementally (0..1) or instantly (effort01 >= 1f) to clear Jam fault.
        /// </summary>
        public bool PullUnjamLever(float effort01 = 1f)
        {
            if (!IsActive || IsComplete || !IsJammed) return false;
            UnjamProgress = Mathf.Clamp01(UnjamProgress + Mathf.Max(0.1f, effort01));
            if (UnjamProgress >= 1f)
            {
                IsJammed = false;
                ConsecutiveMisses = 0;
                _linkedMachine?.ResolveFault("pull_unjam_lever_minigame");

                if (CompletedPresses >= PressCycles)
                {
                    CompleteSession(SuccessfulPresses > 0, QualityScore, false);
                }
                return true;
            }
            return false;
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["successfulPresses"] = SuccessfulPresses.ToString();
            metadata["maxCombo"] = MaxCombo.ToString();
            metadata["jamCount"] = JamCount.ToString();
            metadata["priceBonusMultiplier"] = PriceBonusMultiplier.ToString("F2");
        }
    }

    // =========================================================================
    // #9 SpiritDistillCut (mg_distill_cut)
    // =========================================================================
    public enum DistillPhase
    {
        Heads = 0,
        Hearts = 1,
        Tails = 2
    }

    public enum DistillValveMode
    {
        Discard = 0,
        CollectHearts = 1
    }

    public sealed class SpiritDistillCutSession : MinigameSessionBase
    {
        public const string Id = "mg_distill_cut";

        public float HeadsPhaseRatio { get; } = 0.20f;
        public float HeartsPhaseRatio { get; } = 0.55f;
        public float TailsPhaseRatio { get; } = 0.25f;
        public float HeartsCutPurityBonus { get; } = 0.30f;
        public float BarrelAgeMultiplierBonus { get; } = 1.45f;

        public float RunDurationSeconds { get; } = 20f;
        public float FlowProgress { get; private set; }
        public float BurnerHeat { get; private set; } = 0.6f;
        public DistillValveMode ValveMode { get; private set; } = DistillValveMode.Discard;
        public float CollectedHeartsVolume { get; private set; }
        public float CollectedImpureVolume { get; private set; }
        public float PurityScore { get; private set; }

        public DistillPhase CurrentPhase
        {
            get
            {
                if (FlowProgress < HeadsPhaseRatio) return DistillPhase.Heads;
                if (FlowProgress < HeadsPhaseRatio + HeartsPhaseRatio) return DistillPhase.Hearts;
                return DistillPhase.Tails;
            }
        }

        public SpiritDistillCutSession(float runDurationSeconds = 20f, int difficulty = 4)
            : base(Id, difficulty)
        {
            RunDurationSeconds = Mathf.Max(5f, runDurationSeconds);
        }

        public void SetValveMode(DistillValveMode mode)
        {
            if (!IsActive || IsComplete) return;
            ValveMode = mode;
        }

        public void SetBurnerHeat(float heat01)
        {
            if (!IsActive || IsComplete) return;
            BurnerHeat = Mathf.Clamp01(heat01);
        }

        public override void Tick(float deltaTime)
        {
            base.Tick(deltaTime);
            if (!IsActive || IsComplete || deltaTime <= 0f) return;

            float flowSpeed = Mathf.Lerp(0.4f, 1.5f, BurnerHeat);
            float step = (deltaTime / RunDurationSeconds) * flowSpeed;
            FlowProgress = Mathf.Clamp01(FlowProgress + step);

            if (ValveMode == DistillValveMode.CollectHearts)
            {
                if (CurrentPhase == DistillPhase.Hearts)
                {
                    CollectedHeartsVolume += step;
                }
                else
                {
                    CollectedImpureVolume += step;
                }
            }

            float totalCollected = CollectedHeartsVolume + CollectedImpureVolume;
            float purity = totalCollected > 0.0001f ? CollectedHeartsVolume / totalCollected : 0f;
            float captureRatio = Mathf.Clamp01(CollectedHeartsVolume / HeartsPhaseRatio);
            PurityScore = purity;
            QualityScore = Mathf.Clamp01(captureRatio * 0.70f + purity * HeartsCutPurityBonus);

            if (FlowProgress >= 1f)
            {
                bool perfect = captureRatio >= 0.85f && purity >= 0.95f;
                CompleteSession(CollectedHeartsVolume > 0.1f, perfect ? 1f : QualityScore, perfect);
            }
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["purityScore"] = PurityScore.ToString("F2");
            metadata["heartsVolume"] = CollectedHeartsVolume.ToString("F2");
            metadata["impureVolume"] = CollectedImpureVolume.ToString("F2");
            metadata["barrelAgeMultiplier"] = (IsPerfect ? BarrelAgeMultiplierBonus : 1f).ToString("F2");
        }
    }

    // =========================================================================
    // #10 PackSealAndTrace (mg_pack_seal_craft)
    // =========================================================================
    public enum PackCraftMode
    {
        BagSeal = 0,
        ApparelStitch = 1,
        ElectronicsSolder = 2,
        AntiqueRestore = 3,
        CigarRoll = 4
    }

    public sealed class PackSealAndTraceSession : MinigameSessionBase
    {
        public const string Id = "mg_pack_seal_craft";

        public PackCraftMode Mode { get; }
        public float TraceAccuracyPerfectThreshold { get; } = 0.90f;
        public float TraceAccuracyFailThreshold { get; } = 0.50f;
        public bool LabelStampRequired { get; } = true;

        public float TraceAccuracy { get; private set; }
        public int SampleCount { get; private set; }
        public bool HeatSealed { get; private set; }
        public bool LabelStamped { get; private set; }
        public string LabelText { get; private set; } = string.Empty;

        private float _accuracySum;

        public PackSealAndTraceSession(PackCraftMode mode = PackCraftMode.BagSeal, int difficulty = 2)
            : base(Id, difficulty)
        {
            Mode = mode;
        }

        /// <summary>
        /// Submits a trace sample where deviation01 = 0 is dead-center on the path and 1 is max error.
        /// </summary>
        public void SubmitTraceSample(float deviation01)
        {
            if (!IsActive || IsComplete) return;
            float acc = 1f - Mathf.Clamp01(deviation01);
            _accuracySum += acc;
            SampleCount++;
            TraceAccuracy = _accuracySum / SampleCount;
            UpdateQuality();
        }

        public bool ApplyHeatSeal(float holdSeconds = 1.0f)
        {
            if (!IsActive || IsComplete || holdSeconds < 0.4f) return false;
            HeatSealed = true;
            UpdateQuality();
            return true;
        }

        public bool StampLabel(string labelText = "VERIFIED")
        {
            if (!IsActive || IsComplete) return false;
            LabelStamped = true;
            LabelText = string.IsNullOrWhiteSpace(labelText) ? "VERIFIED" : labelText.Trim();
            UpdateQuality();
            return true;
        }

        public MinigameSessionResult FinalizePackage()
        {
            if (!IsComplete)
            {
                UpdateQuality();
                bool tracePass = SampleCount > 0 && TraceAccuracy >= TraceAccuracyFailThreshold;
                bool labelPass = !LabelStampRequired || LabelStamped;
                bool success = tracePass && HeatSealed && labelPass;
                bool perfect = success && TraceAccuracy >= TraceAccuracyPerfectThreshold;
                CompleteSession(success, perfect ? 1f : QualityScore, perfect);
            }
            return BuildResult();
        }

        private void UpdateQuality()
        {
            float sealBonus = HeatSealed ? 0.15f : 0f;
            float labelBonus = (!LabelStampRequired || LabelStamped) ? 0.10f : 0f;
            QualityScore = Mathf.Clamp01(TraceAccuracy * 0.75f + sealBonus + labelBonus);
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["mode"] = Mode.ToString();
            metadata["traceAccuracy"] = TraceAccuracy.ToString("F2");
            metadata["heatSealed"] = HeatSealed.ToString();
            metadata["labelStamped"] = LabelStamped.ToString();
        }
    }
}
