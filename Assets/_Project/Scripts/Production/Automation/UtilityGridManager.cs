using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;
using ScheduleI.Phone;

namespace ScheduleI.Production.Automation
{
    /// <summary>
    /// Phase 4.2 Utility Grid Manager.
    /// Tracks total power draw vs generator/municipal grid/battery capacity (overload trips breaker & sparks fire risk),
    /// generator noise/smoke, odor/smell accumulation vs carbon filters & odor scrubbers (unfiltered odor raises Heat),
    /// and exposes the IsBlackoutActive flag for World Events & Production Dashboard.
    /// </summary>
    public class UtilityGridManager : MonoBehaviour
    {
        public static UtilityGridManager Instance { get; private set; }

        [Header("Grid & Power Configuration")]
        [Tooltip("Base municipal power grid capacity in Watts when no blackout is active.")]
        public float municipalGridCapacityWatts = 400f;
        [Tooltip("Seconds of continuous overload before the circuit breaker trips.")]
        public float overloadTripDelaySeconds = 6f;
        [Tooltip("Rate at which fire risk (0..100) rises per second while overloaded.")]
        public float overloadFireRiskPerSecond = 8f;
        [Tooltip("Rate at which fire risk cools down per second when grid is stable.")]
        public float fireRiskDecayPerSecond = 2f;

        [Header("Odor & Heat Escalation")]
        [Tooltip("Odor level (0..100) above which unfiltered smell increases Police Heat.")]
        public float odorHeatThreshold = 45f;
        [Tooltip("Seconds between Heat escalation ticks from unfiltered odor or generator smoke.")]
        public float heatCheckIntervalSeconds = 10f;
        [Tooltip("Heat added per tick when odor is above threshold.")]
        public float odorHeatStep = 1.5f;
        [Tooltip("Generator smoke threshold above which extra Heat is added.")]
        public float smokeHeatThreshold = 35f;

        [Header("World Event Blackout State")]
        [SerializeField] private bool isBlackoutActive = false;

        private readonly List<MachineInteractable> _machines = new List<MachineInteractable>();
        private float _overloadTimer;
        private float _heatTickTimer;
        private bool _odorAlertSent;

        // Live telemetry properties
        public bool IsBlackoutActive => isBlackoutActive;
        public bool IsBreakerTripped { get; private set; }
        public bool IsOverloaded { get; private set; }

        public float TotalPowerDrawWatts { get; private set; }
        public float GeneratorCapacityWatts { get; private set; }
        public float SolarCapacityWatts { get; private set; }
        public float BatteryReserveWh { get; private set; }
        public float MaxBatteryCapacityWh { get; private set; }
        public float EffectivePowerCapacityWatts { get; private set; }

        public float TotalNoiseDb { get; private set; }
        public float GeneratorNoiseDb { get; private set; }
        public float GeneratorSmokeLevel { get; private set; }

        public float RawOdorOutput { get; private set; }
        public float TotalOdorScrubbing { get; private set; }
        public float NetOdorRate => RawOdorOutput - TotalOdorScrubbing;
        public float AccumulatedOdor { get; private set; } // 0..100
        public float FireRisk { get; private set; }        // 0..100
        public int ActiveMachineCount { get; private set; }
        public IReadOnlyList<MachineInteractable> TrackedMachines => _machines;

        public event Action<bool> OnBlackoutStateChanged;
        public event Action<float> OnBreakerTripped;
        public event Action<float> OnFireRiskSparked;
        public event Action<float> OnOdorHeatTriggered;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Start()
        {
            DiscoverSceneMachines();
            RecalculateGridMetrics();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            RecalculateGridMetrics();
            UpdateBatteryAndPowerState(dt);
            UpdateOdorAndSmoke(dt);
        }

        public void DiscoverSceneMachines()
        {
            var found = FindObjectsByType<MachineInteractable>(FindObjectsSortMode.None);
            for (int i = 0; i < found.Length; i++)
            {
                RegisterMachine(found[i]);
            }
        }

        public void RegisterMachine(MachineInteractable machine)
        {
            if (machine != null && !_machines.Contains(machine))
            {
                _machines.Add(machine);
            }
        }

        public void UnregisterMachine(MachineInteractable machine)
        {
            if (machine != null)
            {
                _machines.Remove(machine);
            }
        }

        /// <summary>
        /// Toggles the global city blackout state (invoked by World Events or dev tools).
        /// During a blackout, municipal grid power drops to 0W; only generators & battery banks supply power.
        /// </summary>
        public void SetBlackoutActive(bool active, string reason = null)
        {
            if (isBlackoutActive == active) return;
            isBlackoutActive = active;

            RecalculateGridMetrics();
            OnBlackoutStateChanged?.Invoke(isBlackoutActive);

            if (isBlackoutActive)
            {
                string detail = string.IsNullOrEmpty(reason)
                    ? "City power grid is DOWN! Switch to generators or battery backup."
                    : reason;
                NotificationService.Instance?.PushNotification(
                    "ch_production",
                    "blackout_alert",
                    "POWER BLACKOUT ACTIVE",
                    detail,
                    NotificationPriority.Emergency,
                    requiresSignal: false,
                    targetAppId: "app_production");
                SimpleAudioPlayer.PlaySfx2D("SFX_Machine_Power_Off");
            }
            else
            {
                NotificationService.Instance?.PushNotification(
                    "ch_production",
                    "blackout_restored",
                    "Grid Power Restored",
                    "Municipal power is back online. Check breaker status in Production app.",
                    NotificationPriority.Normal,
                    requiresSignal: false,
                    targetAppId: "app_production");
            }
        }

        /// <summary>
        /// Resets a tripped breaker and restores power to tracked machines (subject to available capacity).
        /// </summary>
        public bool ResetBreaker()
        {
            if (!IsBreakerTripped) return false;
            IsBreakerTripped = false;
            _overloadTimer = 0f;

            for (int i = 0; i < _machines.Count; i++)
            {
                if (_machines[i] != null)
                    _machines[i].isPowered = true;
            }

            SimpleAudioPlayer.PlaySfx2D("SFX_Machine_Power_On");
            RecalculateGridMetrics();
            return true;
        }

        public void RecalculateGridMetrics()
        {
            float draw = 0f;
            float genCap = 0f;
            float solarCap = 0f;
            float maxBat = 0f;
            float noise = 0f;
            float genNoise = 0f;
            float genSmoke = 0f;
            float rawOdor = 0f;
            float scrub = 0f;
            int activeCount = 0;

            bool isDaytime = WorldClock.Instance == null || !WorldClock.Instance.IsNight;

            for (int i = _machines.Count - 1; i >= 0; i--)
            {
                MachineInteractable m = _machines[i];
                if (m == null)
                {
                    _machines.RemoveAt(i);
                    continue;
                }

                string id = m.machineId ?? string.Empty;

                // Battery bank capacity
                if (id.IndexOf("battery_bank", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    maxBat += m.tier >= 3 ? 800f : 350f;
                }

                if (!m.isPowered) continue;
                activeCount++;

                // Power generation vs draw
                if (m.power < 0f)
                {
                    float outputW = -m.power;
                    if (id.IndexOf("solar", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (isDaytime) solarCap += outputW;
                    }
                    else
                    {
                        genCap += outputW;
                        genNoise += Mathf.Max(0f, m.noise);
                        genSmoke += Mathf.Max(0f, m.smell + m.heat * 0.5f);
                    }
                }
                else
                {
                    draw += m.power;
                }

                noise += Mathf.Max(0f, m.noise);

                // Odor generation vs carbon filters / odor scrubbers
                if (m.smell < 0f)
                {
                    scrub += -m.smell;
                }
                else if (m.smell > 0f && id.IndexOf("generator", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    // Active production machines emit full odor; idle powered machines emit 25%
                    rawOdor += m.isRunning ? m.smell : m.smell * 0.25f;
                }
            }

            TotalPowerDrawWatts = draw;
            GeneratorCapacityWatts = genCap;
            SolarCapacityWatts = solarCap;
            MaxBatteryCapacityWh = maxBat;
            BatteryReserveWh = Mathf.Clamp(BatteryReserveWh, 0f, MaxBatteryCapacityWh);

            float municipal = isBlackoutActive ? 0f : municipalGridCapacityWatts;
            float batteryOutput = BatteryReserveWh > 0.5f ? 300f : 0f;
            EffectivePowerCapacityWatts = municipal + genCap + solarCap + batteryOutput;

            TotalNoiseDb = noise;
            GeneratorNoiseDb = genNoise;
            GeneratorSmokeLevel = genSmoke;
            RawOdorOutput = rawOdor;
            TotalOdorScrubbing = scrub;
            ActiveMachineCount = activeCount;
            IsOverloaded = !IsBreakerTripped && TotalPowerDrawWatts > EffectivePowerCapacityWatts + 0.1f;
        }

        private void UpdateBatteryAndPowerState(float dt)
        {
            // Charge or discharge battery banks
            if (MaxBatteryCapacityWh > 0f)
            {
                float nonBatteryCap = (isBlackoutActive ? 0f : municipalGridCapacityWatts) + GeneratorCapacityWatts + SolarCapacityWatts;
                float surplus = nonBatteryCap - TotalPowerDrawWatts;
                if (surplus > 0f)
                {
                    BatteryReserveWh = Mathf.Min(MaxBatteryCapacityWh, BatteryReserveWh + surplus * (dt / 60f));
                }
                else if (surplus < 0f && BatteryReserveWh > 0f)
                {
                    BatteryReserveWh = Mathf.Max(0f, BatteryReserveWh + surplus * (dt / 60f));
                }
            }

            if (IsOverloaded)
            {
                _overloadTimer += dt;
                FireRisk = Mathf.Clamp(FireRisk + overloadFireRiskPerSecond * dt, 0f, 100f);

                if (FireRisk >= 50f)
                {
                    OnFireRiskSparked?.Invoke(FireRisk);
                }

                if (_overloadTimer >= overloadTripDelaySeconds)
                {
                    TripBreaker();
                }
            }
            else
            {
                _overloadTimer = Mathf.Max(0f, _overloadTimer - dt * 2f);
                FireRisk = Mathf.Max(0f, FireRisk - fireRiskDecayPerSecond * dt);
            }
        }

        private void TripBreaker()
        {
            if (IsBreakerTripped) return;
            IsBreakerTripped = true;
            _overloadTimer = 0f;
            FireRisk = Mathf.Clamp(FireRisk + 20f, 0f, 100f);

            for (int i = 0; i < _machines.Count; i++)
            {
                var m = _machines[i];
                if (m == null) continue;
                if (m.power > 0f)
                {
                    m.isPowered = false;
                    m.isRunning = false;
                }
            }

            SimpleAudioPlayer.PlaySfx2D("SFX_Machine_Fault_Buzz");
            OnBreakerTripped?.Invoke(FireRisk);

            NotificationService.Instance?.PushNotification(
                "ch_production",
                "breaker_trip",
                "BREAKER TRIPPED — OVERLOAD!",
                $"Grid overloaded ({TotalPowerDrawWatts:F0}W / {EffectivePowerCapacityWatts:F0}W). Fire risk: {FireRisk:F0}%.",
                NotificationPriority.Emergency,
                requiresSignal: false,
                targetAppId: "app_production");
        }

        private void UpdateOdorAndSmoke(float dt)
        {
            float netRate = NetOdorRate;
            if (netRate > 0f)
            {
                AccumulatedOdor = Mathf.Clamp(AccumulatedOdor + netRate * 0.15f * dt, 0f, 100f);
            }
            else
            {
                float scrubSpeed = Mathf.Max(1.5f, -netRate * 0.25f);
                AccumulatedOdor = Mathf.Max(0f, AccumulatedOdor - scrubSpeed * dt);
            }

            if (AccumulatedOdor >= odorHeatThreshold && !_odorAlertSent)
            {
                _odorAlertSent = true;
                NotificationService.Instance?.PushNotification(
                    "ch_production",
                    "odor_warning",
                    "Unfiltered Odor Warning",
                    "Strong fumes detected! Install Carbon Filters or Odor Scrubbers to prevent Police Heat.",
                    NotificationPriority.High,
                    requiresSignal: false,
                    targetAppId: "app_production");
            }
            else if (AccumulatedOdor < odorHeatThreshold * 0.6f)
            {
                _odorAlertSent = false;
            }

            _heatTickTimer += dt;
            if (_heatTickTimer >= heatCheckIntervalSeconds)
            {
                _heatTickTimer = 0f;
                float heatDelta = 0f;

                if (AccumulatedOdor >= odorHeatThreshold)
                {
                    heatDelta += odorHeatStep * (AccumulatedOdor / 100f);
                }
                if (GeneratorSmokeLevel >= smokeHeatThreshold)
                {
                    heatDelta += 0.75f;
                }

                if (heatDelta > 0.01f && ServerAuthorityBus.Instance != null)
                {
                    ServerAuthorityBus.Instance.AddHeat(ServerAuthorityBus.Instance.LocalClientId, heatDelta);
                    OnOdorHeatTriggered?.Invoke(heatDelta);
                }
            }
        }
    }
}
