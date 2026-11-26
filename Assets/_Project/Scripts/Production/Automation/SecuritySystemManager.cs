using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;
using ScheduleI.Phone;

namespace ScheduleI.Production.Automation
{
    /// <summary>
    /// Phase 4.2 Security System Manager.
    /// Tracks placed CCTV cameras, motion sensors, steel doors, panic rooms, guard dogs/kennels,
    /// and paper shredders to calculate Raid Risk Reduction, Evidence Risk Reduction, and early raid warnings.
    /// </summary>
    public class SecuritySystemManager : MonoBehaviour
    {
        public static SecuritySystemManager Instance { get; private set; }

        [Header("Shredder Evidence Decay")]
        [Tooltip("Passive evidence risk reduction per second for each powered Paper Shredder.")]
        public float shredderDecayPerSecond = 0.6f;

        private readonly List<MachineInteractable> _securityMachines = new List<MachineInteractable>();
        private readonly List<MachineInteractable> _allTrackedMachines = new List<MachineInteractable>();

        // Counts by security asset type
        public int CctvCount { get; private set; }
        public int MotionSensorCount { get; private set; }
        public int SteelDoorCount { get; private set; }
        public int PanicRoomCount { get; private set; }
        public int GuardDogCount { get; private set; }
        public int PaperShredderCount { get; private set; }
        public int HotMachineCount { get; private set; }

        // Computed security scores
        public float RaidRiskReduction { get; private set; }      // 0..0.85
        public float EvidenceRiskReduction { get; private set; }  // 0..0.90
        public float RaidWarningLeadSeconds { get; private set; } // advance alert seconds
        public float SecurityRating { get; private set; }         // 0..100
        public float AccumulatedEvidence { get; private set; }    // 0..100

        public float EffectiveRaidRisk
        {
            get
            {
                float heat = ServerAuthorityBus.Instance != null ? ServerAuthorityBus.Instance.LocalPlayerState.heat : 0f;
                float raw = Mathf.Clamp(heat + HotMachineCount * 8f, 0f, 100f);
                return Mathf.Clamp(raw * (1f - RaidRiskReduction), 0f, 100f);
            }
        }

        public float EffectiveEvidenceRisk
        {
            get
            {
                float raw = Mathf.Clamp(AccumulatedEvidence + HotMachineCount * 12f, 0f, 100f);
                return Mathf.Clamp(raw * (1f - EvidenceRiskReduction), 0f, 100f);
            }
        }

        public event Action<string> OnSecurityAlertTriggered;
        public event Action<float> OnEvidenceShredded;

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
            DiscoverSceneSecurityMachines();
            RecalculateSecurityMetrics();
        }

        private void Update()
        {
            RecalculateSecurityMetrics();

            if (PaperShredderCount > 0 && AccumulatedEvidence > 0f)
            {
                AccumulatedEvidence = Mathf.Max(0f, AccumulatedEvidence - PaperShredderCount * shredderDecayPerSecond * Time.deltaTime);
            }
        }

        public void DiscoverSceneSecurityMachines()
        {
            var found = FindObjectsByType<MachineInteractable>(FindObjectsSortMode.None);
            for (int i = 0; i < found.Length; i++)
            {
                RegisterMachine(found[i]);
            }
        }

        public void RegisterMachine(MachineInteractable machine)
        {
            if (machine == null) return;
            if (!_allTrackedMachines.Contains(machine))
                _allTrackedMachines.Add(machine);

            if (IsSecurityMachine(machine) && !_securityMachines.Contains(machine))
            {
                _securityMachines.Add(machine);
            }
        }

        public void UnregisterMachine(MachineInteractable machine)
        {
            if (machine == null) return;
            _allTrackedMachines.Remove(machine);
            _securityMachines.Remove(machine);
        }

        public void AddEvidenceExposure(float amount)
        {
            if (amount <= 0f) return;
            AccumulatedEvidence = Mathf.Clamp(AccumulatedEvidence + amount, 0f, 100f);
        }

        /// <summary>
        /// Uses an active Paper Shredder to destroy paper trail evidence and reduce Police Heat slightly.
        /// </summary>
        public bool TryShredEvidence(float amount = 25f)
        {
            RecalculateSecurityMetrics();
            if (PaperShredderCount <= 0)
                return false;

            float before = AccumulatedEvidence;
            AccumulatedEvidence = Mathf.Max(0f, AccumulatedEvidence - amount);
            float removed = before - AccumulatedEvidence;

            if (ServerAuthorityBus.Instance != null)
            {
                ServerAuthorityBus.Instance.AddHeat(ServerAuthorityBus.Instance.LocalClientId, -3f);
            }

            SimpleAudioPlayer.PlaySfx2D("SFX_Machine_Batch_Done");
            OnEvidenceShredded?.Invoke(removed);
            return true;
        }

        public void TriggerSecurityAlert(string reason)
        {
            string msg = string.IsNullOrEmpty(reason) ? "Perimeter motion detected!" : reason;
            OnSecurityAlertTriggered?.Invoke(msg);

            NotificationService.Instance?.PushNotification(
                "ch_security",
                "security_alert",
                "SECURITY ALERT",
                $"{msg} (Lead time: {RaidWarningLeadSeconds:F0}s)",
                NotificationPriority.Emergency,
                requiresSignal: false,
                targetAppId: "app_law_heat");
        }

        public void RecalculateSecurityMetrics()
        {
            int cctv = 0;
            int motion = 0;
            int doors = 0;
            int panic = 0;
            int dogs = 0;
            int shredders = 0;
            int hotCount = 0;

            for (int i = _allTrackedMachines.Count - 1; i >= 0; i--)
            {
                var m = _allTrackedMachines[i];
                if (m == null)
                {
                    _allTrackedMachines.RemoveAt(i);
                    continue;
                }
                if (m.isHot) hotCount++;
            }

            for (int i = _securityMachines.Count - 1; i >= 0; i--)
            {
                var m = _securityMachines[i];
                if (m == null)
                {
                    _securityMachines.RemoveAt(i);
                    continue;
                }

                string id = m.machineId ?? string.Empty;
                bool active = m.isPowered || id.IndexOf("guard_kennel", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!active) continue;

                if (id.IndexOf("cctv", StringComparison.OrdinalIgnoreCase) >= 0) cctv++;
                else if (id.IndexOf("motion_sensor", StringComparison.OrdinalIgnoreCase) >= 0) motion++;
                else if (id.IndexOf("steel_door", StringComparison.OrdinalIgnoreCase) >= 0) doors++;
                else if (id.IndexOf("panic_room", StringComparison.OrdinalIgnoreCase) >= 0) panic++;
                else if (id.IndexOf("guard_kennel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         id.IndexOf("guard_dog", StringComparison.OrdinalIgnoreCase) >= 0) dogs++;
                else if (id.IndexOf("paper_shredder", StringComparison.OrdinalIgnoreCase) >= 0) shredders++;
            }

            CctvCount = cctv;
            MotionSensorCount = motion;
            SteelDoorCount = doors;
            PanicRoomCount = panic;
            GuardDogCount = dogs;
            PaperShredderCount = shredders;
            HotMachineCount = hotCount;

            float raidRed =
                cctv * 0.08f +
                motion * 0.07f +
                doors * 0.12f +
                panic * 0.22f +
                dogs * 0.14f;
            RaidRiskReduction = Mathf.Clamp(raidRed, 0f, 0.85f);

            float evRed =
                shredders * 0.25f +
                panic * 0.20f +
                cctv * 0.06f +
                doors * 0.05f;
            EvidenceRiskReduction = Mathf.Clamp(evRed, 0f, 0.90f);

            RaidWarningLeadSeconds = cctv * 12f + motion * 8f + dogs * 6f;
            SecurityRating = Mathf.Clamp((RaidRiskReduction * 60f) + (EvidenceRiskReduction * 40f), 0f, 100f);
        }

        private static bool IsSecurityMachine(MachineInteractable m)
        {
            if (m == null) return false;
            if (string.Equals(m.category, "security", StringComparison.OrdinalIgnoreCase)) return true;
            string id = m.machineId ?? string.Empty;
            return id.IndexOf("cctv", StringComparison.OrdinalIgnoreCase) >= 0
                || id.IndexOf("motion_sensor", StringComparison.OrdinalIgnoreCase) >= 0
                || id.IndexOf("steel_door", StringComparison.OrdinalIgnoreCase) >= 0
                || id.IndexOf("panic_room", StringComparison.OrdinalIgnoreCase) >= 0
                || id.IndexOf("guard_kennel", StringComparison.OrdinalIgnoreCase) >= 0
                || id.IndexOf("paper_shredder", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
