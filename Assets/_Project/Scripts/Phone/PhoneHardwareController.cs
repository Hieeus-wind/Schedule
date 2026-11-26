using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ScheduleI.Phone
{
    public enum PhoneTier
    {
        Tier1_Budget = 1,
        Tier2_Mid = 2,
        Tier3_Flagship = 3
    }

    /// <summary>
    /// Manages the 3D FPS smartphone mounted to Socket_Phone_L with a WorldSpace Canvas on Screen_Quad,
    /// live fullscreen Overlay zoom (F key, NEVER pauses game), Battery (0..100), Signal (0..100),
    /// NoSignalZone tracking, BurnerPhone toss action, and high-Heat wiretap warnings.
    /// </summary>
    public class PhoneHardwareController : MonoBehaviour
    {
        public static PhoneHardwareController Instance { get; private set; }

        [Header("3D Rig & Canvases")]
        [Tooltip("FPS left-hand phone socket (Socket_Phone_L).")]
        public Transform phoneSocketL;
        [Tooltip("Root of the 3D phone model attached under Socket_Phone_L.")]
        public GameObject phoneModelRoot;
        [Tooltip("Screen_Quad mesh on the 3D phone model.")]
        public Renderer screenQuad;
        [Tooltip("WorldSpace Canvas aligned to Screen_Quad.")]
        public Canvas worldSpaceCanvas;
        [Tooltip("Fullscreen Overlay Canvas toggled via F key (never pauses Time.timeScale).")]
        public Canvas fullscreenOverlayCanvas;
        [Tooltip("Optional FPS_Arms Animator for RaisePhone/LowerPhone/TapPhone/SwipePhone/TossBurner triggers.")]
        public Animator fpsArmsAnimator;

        [Header("Hardware Tier & Burner")]
        public PhoneTier currentTier = PhoneTier.Tier1_Budget;
        public bool hasBurnerPhone = true;
        public int burnerPhonesOwned = 1;

        [Header("Battery (0..100)")]
        [Range(0f, 100f)]
        public float battery = 100f;
        [Tooltip("Base battery drain per real-time second while phone is raised.")]
        public float activeBatteryDrainPerSec = 0.25f;
        [Tooltip("Idle battery drain per real-time second while phone is lowered.")]
        public float idleBatteryDrainPerSec = 0.03f;
        [Tooltip("Low battery warning threshold.")]
        public float lowBatteryThreshold = 15f;
        public bool isCharging;

        [Header("Signal (0..100)")]
        [Range(0f, 100f)]
        public float baseSignalStrength = 100f;
        [Range(0f, 100f)]
        public float currentSignal = 100f;

        [Header("Wiretap & Trace Risk")]
        [Tooltip("Player Heat threshold above which wiretap risk escalates.")]
        public float wiretapHeatThreshold = 60f;
        [Range(0f, 100f)]
        public float wiretapRisk = 0f;
        public bool isWiretapped;
        public float burnerTossHeatReduction = 12f;

        [Header("Input")]
        public bool enableKeyboardShortcuts = true;

        // State
        public bool IsPhoneRaised { get; private set; }
        public bool IsFullscreen { get; private set; }
        public bool IsInNoSignalZone => _activeNoSignalZones.Count > 0;
        public bool IsPoweredOn => battery > 0.01f;
        public bool HasSignal => IsPoweredOn && !IsInNoSignalZone && currentSignal > 5f;
        public int CurrentTierNumber => (int)currentTier;

        // Events for FPSController, FPSArmsController, PhoneOSController, and HUD
        public event Action<bool> OnPhoneRaisedChanged;
        public event Action<bool> OnFullscreenChanged;
        public event Action<float> OnBatteryChanged;
        public event Action<float> OnSignalChanged;
        public event Action<bool> OnWiretapStateChanged;
        public event Action OnBurnerTossed;
        public event Action<string> OnPhoneAnimationTrigger;

        private readonly HashSet<NoSignalZone> _activeNoSignalZones = new HashSet<NoSignalZone>();
        private bool _lowBatteryWarned;
        private bool _noSignalWarned;
        private float _wiretapCheckTimer;
        private PhoneOSController _osController;

        private void Awake()
        {
            if (Instance == null)
                Instance = this;

            _osController = GetComponent<PhoneOSController>();
            AutoBindHierarchy();
            ApplyVisualState();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Start()
        {
            if (ServerAuthorityBus.Instance != null)
            {
                ServerAuthorityBus.Instance.OnHeatChanged += HandleHeatChanged;
            }
            RecalculateSignal();
        }

        private void Update()
        {
            if (enableKeyboardShortcuts)
            {
                HandleInput();
            }

            UpdateBattery(Time.deltaTime);
            UpdateWiretapMonitor(Time.deltaTime);
        }

        private void AutoBindHierarchy()
        {
            if (phoneSocketL == null)
            {
                Transform found = FindChildRecursive(transform, "Socket_Phone_L");
                if (found != null) phoneSocketL = found;
            }

            if (phoneModelRoot == null && phoneSocketL != null && phoneSocketL.childCount > 0)
            {
                phoneModelRoot = phoneSocketL.GetChild(0).gameObject;
            }

            if (screenQuad == null && phoneModelRoot != null)
            {
                Transform sq = FindChildRecursive(phoneModelRoot.transform, "Screen_Quad");
                if (sq != null) screenQuad = sq.GetComponent<Renderer>();
            }
        }

        private void HandleInput()
        {
            bool togglePhonePressed = false;
            bool toggleFullscreenPressed = false;
            bool tossBurnerPressed = false;

#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.tabKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame)
                    togglePhonePressed = true;
                if (kb.fKey.wasPressedThisFrame)
                    toggleFullscreenPressed = true;
                if (kb.bKey.wasPressedThisFrame && kb.leftShiftKey.isPressed)
                    tossBurnerPressed = true;
            }
#else
            if (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.P))
                togglePhonePressed = true;
            if (Input.GetKeyDown(KeyCode.F))
                toggleFullscreenPressed = true;
            if (Input.GetKeyDown(KeyCode.B) && Input.GetKey(KeyCode.LeftShift))
                tossBurnerPressed = true;
#endif

            if (togglePhonePressed)
                TogglePhone();

            if (toggleFullscreenPressed && IsPhoneRaised)
                ToggleFullscreen();

            if (tossBurnerPressed && IsPhoneRaised)
                TossBurner();
        }

        public void TogglePhone()
        {
            SetPhoneRaised(!IsPhoneRaised);
        }

        public void SetPhoneRaised(bool raised)
        {
            if (raised && !IsPoweredOn)
            {
                SimpleAudioPlayer.PlaySfx2D("SFX_Phone_Notify_Low");
                NotificationService.Instance?.PushNotification(
                    "ch_system",
                    "phone_battery_dead",
                    "Phone Dead",
                    "Battery is at 0%. Recharge at a Charging Dock.",
                    NotificationPriority.High);
                return;
            }

            if (IsPhoneRaised == raised)
                return;

            IsPhoneRaised = raised;
            if (!IsPhoneRaised && IsFullscreen)
            {
                IsFullscreen = false;
                OnFullscreenChanged?.Invoke(false);
            }

            ApplyVisualState();
            TriggerArmAnim(IsPhoneRaised ? "RaisePhone" : "LowerPhone");
            SimpleAudioPlayer.PlaySfx2D(IsPhoneRaised ? "SFX_Phone_Tap" : "SFX_Phone_Notify_Low");

            // Notify sibling FPSController cleanly without hard assembly coupling
            SendMessage("SetHoldingPhone", IsPhoneRaised, SendMessageOptions.DontRequireReceiver);
            OnPhoneRaisedChanged?.Invoke(IsPhoneRaised);
        }

        /// <summary>
        /// Toggles fullscreen Overlay zoom (F key). NEVER pauses Time.timeScale.
        /// </summary>
        public void ToggleFullscreen()
        {
            if (!IsPhoneRaised && !IsFullscreen)
                SetPhoneRaised(true);

            SetFullscreen(!IsFullscreen);
        }

        public void SetFullscreen(bool fullscreen)
        {
            if (IsFullscreen == fullscreen)
                return;

            IsFullscreen = fullscreen;
            // IMPORTANT: Never pause game when zooming phone fullscreen.
            ApplyVisualState();
            TriggerArmAnim("TapPhone");
            SimpleAudioPlayer.PlaySfx2D("SFX_Phone_Tap");
            OnFullscreenChanged?.Invoke(IsFullscreen);
        }

        public void UpgradePhoneTier(PhoneTier newTier)
        {
            if ((int)newTier <= (int)currentTier)
                return;

            currentTier = newTier;
            SimpleAudioPlayer.PlaySfx2D("SFX_UI_Unlock_Card");
            NotificationService.Instance?.PushNotification(
                "ch_system",
                "phone_tier_upgrade",
                "Phone Upgraded",
                $"Upgraded to Phone Tier {(int)currentTier}.",
                NotificationPriority.High);
        }

        /// <summary>
        /// Throws the active Burner Phone to clear wiretap/trace risk.
        /// </summary>
        public bool TossBurner()
        {
            if (!hasBurnerPhone && burnerPhonesOwned <= 0)
            {
                NotificationService.Instance?.PushNotification(
                    "ch_system",
                    "no_burner",
                    "No Burner Phone",
                    "You do not have a burner phone to toss.",
                    NotificationPriority.Normal);
                return false;
            }

            if (burnerPhonesOwned > 0)
                burnerPhonesOwned--;
            hasBurnerPhone = burnerPhonesOwned > 0;

            bool wasWiretapped = isWiretapped;
            wiretapRisk = 0f;
            isWiretapped = false;

            if (ServerAuthorityBus.Instance != null)
            {
                ServerAuthorityBus.Instance.AddHeat(
                    ServerAuthorityBus.Instance.LocalClientId,
                    -burnerTossHeatReduction);
            }

            TriggerArmAnim("TossBurner");
            SimpleAudioPlayer.PlaySfx2D("SFX_Phone_Burner_Throw");

            if (wasWiretapped)
                OnWiretapStateChanged?.Invoke(false);

            OnBurnerTossed?.Invoke();

            NotificationService.Instance?.PushNotification(
                "ch_law_heat",
                "burner_tossed",
                "Burner Destroyed",
                "Phone discarded. Wiretap & trace risk cleared.",
                NotificationPriority.High);

            if (IsPhoneRaised)
                SetPhoneRaised(false);

            return true;
        }

        public void RechargeBattery(float amount)
        {
            if (amount <= 0f) return;

            bool wasDead = !IsPoweredOn;
            float prev = battery;
            battery = Mathf.Clamp(battery + amount, 0f, 100f);

            if (battery > lowBatteryThreshold)
                _lowBatteryWarned = false;

            if (!Mathf.Approximately(prev, battery))
                OnBatteryChanged?.Invoke(battery);

            if (wasDead && IsPoweredOn)
            {
                RecalculateSignal();
                NotificationService.Instance?.FlushOfflineQueueIfReady();
            }
        }

        public void SetCharging(bool charging)
        {
            isCharging = charging;
        }

        public void EnterNoSignalZone(NoSignalZone zone)
        {
            if (zone == null) return;
            if (_activeNoSignalZones.Add(zone))
            {
                RecalculateSignal();
                if (!_noSignalWarned)
                {
                    _noSignalWarned = true;
                    NotificationService.Instance?.PushNotification(
                        "ch_system",
                        "no_signal_zone",
                        "No Signal",
                        "Entered dead zone. SMS & DarkNet are unavailable.",
                        NotificationPriority.Normal);
                }
            }
        }

        public void ExitNoSignalZone(NoSignalZone zone)
        {
            if (zone == null) return;
            if (_activeNoSignalZones.Remove(zone))
            {
                RecalculateSignal();
                if (!IsInNoSignalZone)
                {
                    _noSignalWarned = false;
                    NotificationService.Instance?.FlushOfflineQueueIfReady();
                }
            }
        }

        public void TriggerTapFeedback()
        {
            TriggerArmAnim("TapPhone");
            SimpleAudioPlayer.PlaySfx2D("SFX_Phone_Tap");
        }

        public void TriggerSwipeFeedback()
        {
            TriggerArmAnim("SwipePhone");
            SimpleAudioPlayer.PlaySfx2D("SFX_Phone_Tap");
        }

        private void UpdateBattery(float dt)
        {
            if (isCharging)
            {
                RechargeBattery(15f * dt);
                return;
            }

            if (!IsPoweredOn)
                return;

            // Higher tier phones have better battery efficiency
            float tierEfficiency = currentTier == PhoneTier.Tier3_Flagship ? 0.65f
                : currentTier == PhoneTier.Tier2_Mid ? 0.82f : 1.0f;

            float drainRate = (IsPhoneRaised ? activeBatteryDrainPerSec : idleBatteryDrainPerSec) * tierEfficiency;
            float prev = battery;
            battery = Mathf.Max(0f, battery - drainRate * dt);

            if (!Mathf.Approximately(prev, battery))
                OnBatteryChanged?.Invoke(battery);

            if (!_lowBatteryWarned && battery <= lowBatteryThreshold && battery > 0f)
            {
                _lowBatteryWarned = true;
                NotificationService.Instance?.PushNotification(
                    "ch_system",
                    "battery_low",
                    "Low Battery",
                    $"Battery at {Mathf.RoundToInt(battery)}%. Find a Charging Dock.",
                    NotificationPriority.High);
            }

            if (battery <= 0.01f && IsPhoneRaised)
            {
                SetPhoneRaised(false);
                RecalculateSignal();
            }
        }

        private void RecalculateSignal()
        {
            float prev = currentSignal;
            if (!IsPoweredOn || IsInNoSignalZone)
            {
                currentSignal = 0f;
            }
            else
            {
                float tierBonus = currentTier == PhoneTier.Tier3_Flagship ? 10f
                    : currentTier == PhoneTier.Tier2_Mid ? 5f : 0f;
                currentSignal = Mathf.Clamp(baseSignalStrength + tierBonus, 0f, 100f);
            }

            if (!Mathf.Approximately(prev, currentSignal))
                OnSignalChanged?.Invoke(currentSignal);
        }

        private void HandleHeatChanged(ulong clientId, float newHeat)
        {
            if (ServerAuthorityBus.Instance != null && clientId != ServerAuthorityBus.Instance.LocalClientId)
                return;

            EvaluateWiretapRisk(newHeat);
        }

        private void UpdateWiretapMonitor(float dt)
        {
            _wiretapCheckTimer += dt;
            if (_wiretapCheckTimer < 2.0f) return;
            _wiretapCheckTimer = 0f;

            if (ServerAuthorityBus.Instance == null) return;
            float heat = ServerAuthorityBus.Instance.LocalPlayerState.heat;
            EvaluateWiretapRisk(heat);
        }

        private void EvaluateWiretapRisk(float heat)
        {
            if (heat >= wiretapHeatThreshold)
            {
                float excess = Mathf.Clamp01((heat - wiretapHeatThreshold) / (100f - wiretapHeatThreshold));
                wiretapRisk = Mathf.Lerp(40f, 100f, excess);
                if (!isWiretapped)
                {
                    isWiretapped = true;
                    OnWiretapStateChanged?.Invoke(true);
                    NotificationService.Instance?.PushNotification(
                        "ch_law_heat",
                        "wiretap_warning",
                        "WIRETAP WARNING",
                        "High Heat detected! Your phone line may be tapped. Toss a Burner Phone to clear trace.",
                        NotificationPriority.Emergency);
                }
            }
            else
            {
                wiretapRisk = Mathf.Max(0f, wiretapRisk - 5f);
                if (isWiretapped && wiretapRisk <= 10f)
                {
                    isWiretapped = false;
                    OnWiretapStateChanged?.Invoke(false);
                }
            }
        }

        private void ApplyVisualState()
        {
            if (phoneModelRoot != null)
                phoneModelRoot.SetActive(IsPhoneRaised && !IsFullscreen);

            if (worldSpaceCanvas != null)
                worldSpaceCanvas.gameObject.SetActive(IsPhoneRaised && !IsFullscreen);

            if (fullscreenOverlayCanvas != null)
                fullscreenOverlayCanvas.gameObject.SetActive(IsPhoneRaised && IsFullscreen);

            if (_osController != null)
                _osController.SetDisplayVisible(IsPhoneRaised, IsFullscreen);
        }

        private void TriggerArmAnim(string triggerName)
        {
            if (fpsArmsAnimator != null && !string.IsNullOrEmpty(triggerName))
            {
                fpsArmsAnimator.SetTrigger(triggerName);
            }
            OnPhoneAnimationTrigger?.Invoke(triggerName);
        }

        private static Transform FindChildRecursive(Transform parent, string targetName)
        {
            if (parent == null) return null;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (string.Equals(child.name, targetName, StringComparison.OrdinalIgnoreCase))
                    return child;
                Transform deeper = FindChildRecursive(child, targetName);
                if (deeper != null) return deeper;
            }
            return null;
        }
    }
}
