using System;
using UnityEngine;

namespace ScheduleI.V5.Life
{
    /// <summary>
    /// V5 Watering Can with waterLevel (0..100).
    /// Pouring depletes waterLevel and raises IsEmptyWarning = true when empty until RefillAtTap() is called.
    /// </summary>
    public class WateringCanV5 : MonoBehaviour
    {
        public const float MaxWaterLevel = 100f;

        [Header("Watering Can State")]
        [Range(0f, MaxWaterLevel)]
        public float waterLevel = MaxWaterLevel;
        public float defaultPourAmount = 25f;

        public bool IsEmptyWarning { get; private set; }
        public bool IsEmpty => waterLevel <= 0.001f;

        public event Action<float> OnWaterLevelChanged;
        public event Action OnEmptyWarningTriggered;
        public event Action OnRefilled;

        private void Awake()
        {
            waterLevel = Mathf.Clamp(waterLevel, 0f, MaxWaterLevel);
            IsEmptyWarning = waterLevel <= 0f;
        }

        /// <summary>
        /// Pours water onto an optional VerdisPlantV5.
        /// Depletes waterLevel and sets IsEmptyWarning = true when empty (persisting until RefillAtTap()).
        /// </summary>
        public bool TryPour(VerdisPlantV5 targetPlant, float amount = -1f)
        {
            float requested = amount > 0f ? amount : defaultPourAmount;
            if (requested <= 0f)
                return false;

            if (waterLevel <= 0f)
            {
                IsEmptyWarning = true;
                OnEmptyWarningTriggered?.Invoke();
                return false;
            }

            float poured = Mathf.Min(waterLevel, requested);
            waterLevel = Mathf.Clamp(waterLevel - poured, 0f, MaxWaterLevel);

            if (targetPlant != null)
                targetPlant.AddWater(poured);

            if (waterLevel <= 0.001f)
            {
                waterLevel = 0f;
                IsEmptyWarning = true;
                OnEmptyWarningTriggered?.Invoke();
            }

            OnWaterLevelChanged?.Invoke(waterLevel);
            return true;
        }

        public bool TryPour(float amount)
        {
            return TryPour(null, amount);
        }

        /// <summary>
        /// Refills the watering can to 100% at a tap and clears IsEmptyWarning.
        /// </summary>
        public void RefillAtTap()
        {
            waterLevel = MaxWaterLevel;
            IsEmptyWarning = false;
            OnWaterLevelChanged?.Invoke(waterLevel);
            OnRefilled?.Invoke();
        }
    }

    /// <summary>
    /// V5 Verdis Plant lifecycle:
    /// - NEVER grows unless waterPercent is in [40..80%] AND sufficient light is present.
    /// - Wilts (IsWilted = true) if dry (waterPercent <= 0%) OR overwatered (waterPercent > 90%).
    /// </summary>
    public class VerdisPlantV5 : MonoBehaviour
    {
        public const float MinGrowthWaterPercent = 40f;
        public const float MaxGrowthWaterPercent = 80f;
        public const float DryWiltThresholdPercent = 0f;
        public const float OverwaterWiltThresholdPercent = 90f;

        [Header("Environment & Growth")]
        [Range(0f, 100f)]
        public float waterPercent = 55f;
        [Range(0f, 1f)]
        public float lightLevel = 1f;
        [Range(0f, 1f)]
        public float minLightThreshold = 0.35f;
        public float growthRatePerSecond = 0.05f;
        public float waterEvaporationPerSecond = 0.25f;
        public bool autoTickInUpdate = false;

        public string SeedId { get; private set; } = "verdis_seeds";
        public float GrowthProgress { get; private set; }
        public bool IsWilted { get; private set; }
        public string WiltReason { get; private set; } = string.Empty;
        public bool HasSufficientLight => lightLevel >= minLightThreshold;
        public bool IsWaterInOptimalRange => waterPercent >= MinGrowthWaterPercent && waterPercent <= MaxGrowthWaterPercent;
        public bool CanGrow => !IsWilted && IsWaterInOptimalRange && HasSufficientLight && GrowthProgress < 1f;
        public bool IsHarvestReady => !IsWilted && GrowthProgress >= 1f;

        public event Action<float> OnGrowthChanged;
        public event Action<string> OnPlantWilted;
        public event Action OnPlantHarvestReady;

        private void Awake()
        {
            EvaluateWiltConditions();
        }

        private void Update()
        {
            if (autoTickInUpdate)
                TickGrowth(Time.deltaTime);
        }

        public void PlantSeed(string seedId = "verdis_seeds", float initialWaterPercent = 55f)
        {
            SeedId = string.IsNullOrEmpty(seedId) ? "verdis_seeds" : seedId;
            GrowthProgress = 0f;
            IsWilted = false;
            WiltReason = string.Empty;
            SetWaterPercent(initialWaterPercent);
        }

        public void SetLightLevel(float level)
        {
            lightLevel = Mathf.Clamp01(level);
        }

        public void SetLightAvailable(bool hasLight)
        {
            lightLevel = hasLight ? 1f : 0f;
        }

        public void AddWater(float amount)
        {
            if (amount <= 0f) return;
            SetWaterPercent(waterPercent + amount);
        }

        public void SetWaterPercent(float percent)
        {
            waterPercent = Mathf.Clamp(percent, 0f, 100f);
            EvaluateWiltConditions();
        }

        /// <summary>
        /// Advances plant simulation by deltaTimeSeconds.
        /// Plant NEVER grows without water in [40..80%] AND light >= minLightThreshold.
        /// Wilts if water <= 0% (dry) or water > 90% (overwatered).
        /// </summary>
        public void TickGrowth(float deltaTimeSeconds)
        {
            if (deltaTimeSeconds <= 0f) return;

            if (waterEvaporationPerSecond > 0f && waterPercent > 0f)
            {
                waterPercent = Mathf.Max(0f, waterPercent - waterEvaporationPerSecond * deltaTimeSeconds);
            }

            EvaluateWiltConditions();

            if (!CanGrow)
                return;

            float previous = GrowthProgress;
            GrowthProgress = Mathf.Clamp01(GrowthProgress + growthRatePerSecond * deltaTimeSeconds);
            if (!Mathf.Approximately(previous, GrowthProgress))
            {
                OnGrowthChanged?.Invoke(GrowthProgress);
                if (GrowthProgress >= 1f)
                    OnPlantHarvestReady?.Invoke();
            }
        }

        private void EvaluateWiltConditions()
        {
            if (IsWilted) return;

            if (waterPercent <= DryWiltThresholdPercent)
            {
                IsWilted = true;
                WiltReason = "dry";
                OnPlantWilted?.Invoke(WiltReason);
            }
            else if (waterPercent > OverwaterWiltThresholdPercent)
            {
                IsWilted = true;
                WiltReason = "overwatered";
                OnPlantWilted?.Invoke(WiltReason);
            }
        }
    }
}
