using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.Phone
{
    /// <summary>
    /// Data-driven Phone OS loading all 25 apps from apps.json via GameDataRegistry.
    /// Hosts the 5 Core Phase 3 Apps (MessagesApp, ContactsApp, MapApp, OrderingApp, DarkNetApp),
    /// enforces PhoneTier, UnlockId, and NoSignalZone rules, and renders an interactive phone UI
    /// in compact corner mode (raised) or fullscreen Overlay zoom (F key) without pausing gameplay.
    /// </summary>
    public class PhoneOSController : MonoBehaviour
    {
        public static PhoneOSController Instance { get; private set; }

        [Header("OS Settings")]
        public bool renderFallbackPhoneGUI = true;
        [Tooltip("Allow opening locked apps in dev/vertical-slice testing if desired.")]
        public bool devUnlockAllApps = false;

        public PhoneHardwareController Hardware { get; private set; }
        public IPhoneApp ActiveApp { get; private set; }
        public bool IsVisible { get; private set; }
        public bool IsFullscreen { get; private set; }

        // Direct references to the 5 Core Phase 3 Apps
        public MessagesApp Messages { get; private set; }
        public ContactsApp Contacts { get; private set; }
        public MapApp Map { get; private set; }
        public OrderingApp Ordering { get; private set; }
        public DarkNetApp DarkNet { get; private set; }

        private readonly List<AppDef> _registeredAppDefs = new List<AppDef>();
        private readonly Dictionary<string, IPhoneApp> _appsById = new Dictionary<string, IPhoneApp>();
        private Vector2 _homeScroll;
        private string _statusToast;
        private float _statusToastTimer;

        public IReadOnlyList<AppDef> RegisteredApps => _registeredAppDefs;

        public event Action<string> OnAppOpened;
        public event Action<string> OnAppClosed;

        private void Awake()
        {
            if (Instance == null)
                Instance = this;

            Hardware = GetComponent<PhoneHardwareController>();
            if (Hardware == null)
                Hardware = PhoneHardwareController.Instance;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Start()
        {
            InitializeRegistry();
        }

        private void Update()
        {
            if (_statusToastTimer > 0f)
                _statusToastTimer -= Time.unscaledDeltaTime;

            if (ActiveApp != null)
                ActiveApp.Tick(Time.deltaTime);
        }

        public void InitializeRegistry()
        {
            _registeredAppDefs.Clear();
            _appsById.Clear();

            var reg = GameDataRegistry.Instance;
            if (reg != null && !reg.IsLoaded)
                reg.LoadAllData();

            // Create the 5 Core Phase 3 App instances
            Messages = new MessagesApp();
            Contacts = new ContactsApp();
            Map = new MapApp();
            Ordering = new OrderingApp();
            DarkNet = new DarkNetApp();

            var coreMap = new Dictionary<string, IPhoneApp>
            {
                { "app_messages", Messages },
                { "app_contacts", Contacts },
                { "app_map", Map },
                { "app_ordering", Ordering },
                { "app_darknet", DarkNet }
            };

            if (reg != null && reg.AppsData != null && reg.AppsData.apps != null)
            {
                foreach (var def in reg.AppsData.apps)
                {
                    if (def == null || string.IsNullOrEmpty(def.id))
                        continue;

                    _registeredAppDefs.Add(def);
                    IPhoneApp app = coreMap.TryGetValue(def.id, out var coreApp)
                        ? coreApp
                        : new GenericPlaceholderApp();

                    app.Initialize(this, def);
                    _appsById[def.id] = app;
                }
            }
            else
            {
                // Fallback if registry wasn't loaded yet
                foreach (var kv in coreMap)
                {
                    var fallbackDef = new AppDef
                    {
                        id = kv.Key,
                        nameKey = kv.Key,
                        descKey = kv.Key,
                        requiresSignal = kv.Key == "app_messages" || kv.Key == "app_ordering" || kv.Key == "app_darknet",
                        minPhoneTier = kv.Key == "app_darknet" ? 2 : 1
                    };
                    _registeredAppDefs.Add(fallbackDef);
                    kv.Value.Initialize(this, fallbackDef);
                    _appsById[kv.Key] = kv.Value;
                }
            }
        }

        public void SetDisplayVisible(bool visible, bool fullscreen)
        {
            IsVisible = visible;
            IsFullscreen = fullscreen;
            if (!visible && ActiveApp != null)
            {
                CloseCurrentApp();
            }
        }

        public IPhoneApp GetApp(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return null;
            return _appsById.TryGetValue(appId, out var app) ? app : null;
        }

        public bool IsAppUnlocked(AppDef def)
        {
            if (def == null) return false;
            if (devUnlockAllApps) return true;

            int tier = Hardware != null ? Hardware.CurrentTierNumber : 1;
            if (tier < def.minPhoneTier)
                return false;

            if (string.IsNullOrEmpty(def.unlockId) || def.unlockId == "unlock_starter")
                return true;

            if (ServerAuthorityBus.Instance != null)
                return ServerAuthorityBus.Instance.LocalPlayerState.HasUnlock(def.unlockId);

            return true;
        }

        public bool CanOpenApp(AppDef def, out string reason)
        {
            reason = string.Empty;
            if (def == null)
            {
                reason = "Invalid app.";
                return false;
            }

            if (Hardware != null && !Hardware.IsPoweredOn)
            {
                reason = "Battery is dead (0%).";
                return false;
            }

            if (!devUnlockAllApps)
            {
                int tier = Hardware != null ? Hardware.CurrentTierNumber : 1;
                if (tier < def.minPhoneTier)
                {
                    reason = $"Requires Phone Tier {def.minPhoneTier}.";
                    return false;
                }

                if (!string.IsNullOrEmpty(def.unlockId) && def.unlockId != "unlock_starter" &&
                    ServerAuthorityBus.Instance != null &&
                    !ServerAuthorityBus.Instance.LocalPlayerState.HasUnlock(def.unlockId))
                {
                    reason = $"Locked ({def.unlockId}).";
                    return false;
                }
            }

            if (def.requiresSignal && Hardware != null && !Hardware.HasSignal)
            {
                reason = "No Signal! Move out of dead zone.";
                return false;
            }

            return true;
        }

        public bool OpenApp(string appId)
        {
            if (string.IsNullOrEmpty(appId) || !_appsById.TryGetValue(appId, out var app))
                return false;

            if (!CanOpenApp(app.Definition, out string reason))
            {
                ShowToast(reason);
                SimpleAudioPlayer.PlaySfx2D("SFX_Phone_Notify_Low");
                return false;
            }

            if (ActiveApp != null)
            {
                string prevId = ActiveApp.AppId;
                ActiveApp.OnClose();
                OnAppClosed?.Invoke(prevId);
            }

            ActiveApp = app;
            ActiveApp.OnOpen();
            Hardware?.TriggerTapFeedback();
            OnAppOpened?.Invoke(appId);
            return true;
        }

        public void CloseCurrentApp()
        {
            if (ActiveApp == null) return;
            string id = ActiveApp.AppId;
            ActiveApp.OnClose();
            ActiveApp = null;
            Hardware?.TriggerSwipeFeedback();
            OnAppClosed?.Invoke(id);
        }

        public void ShowToast(string message, float duration = 2.5f)
        {
            _statusToast = message;
            _statusToastTimer = duration;
        }

        private void OnGUI()
        {
            if (!renderFallbackPhoneGUI || !IsVisible)
                return;

            float width = IsFullscreen ? Mathf.Min(540f, Screen.width - 80f) : 320f;
            float height = IsFullscreen ? Mathf.Min(680f, Screen.height - 60f) : 480f;
            float x = IsFullscreen ? (Screen.width - width) * 0.5f : 20f;
            float y = IsFullscreen ? (Screen.height - height) * 0.5f : Screen.height - height - 20f;

            Rect phoneRect = new Rect(x, y, width, height);
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.08f, 0.10f, 0.13f, 0.96f);
            GUI.Box(phoneRect, string.Empty);

            // Top Status Bar
            Rect statusRect = new Rect(x + 8f, y + 6f, width - 16f, 24f);
            string timeStr = WorldClock.Instance != null ? WorldClock.Instance.GetFormattedTime() : "08:00";
            int bat = Hardware != null ? Mathf.RoundToInt(Hardware.battery) : 100;
            int sig = Hardware != null ? Mathf.RoundToInt(Hardware.currentSignal) : 100;
            string sigStr = (Hardware != null && Hardware.IsInNoSignalZone) ? "NO SIG" : $"SIG {sig}%";
            string dndStr = (NotificationService.Instance != null && NotificationService.Instance.isDndEnabled) ? " [DND]" : string.Empty;
            string tapStr = (Hardware != null && Hardware.isWiretapped) ? " [TAP!]" : string.Empty;

            GUI.Label(statusRect, $"{timeStr} | T{Hardware?.CurrentTierNumber ?? 1} | {sigStr} | BAT {bat}%{dndStr}{tapStr}");

            // Quick top-right controls: DND, Fullscreen (F), Close
            if (GUI.Button(new Rect(x + width - 118f, y + 5f, 40f, 20f), "DND"))
            {
                NotificationService.Instance?.ToggleDnd();
            }
            if (GUI.Button(new Rect(x + width - 74f, y + 5f, 38f, 20f), IsFullscreen ? "Min" : "Max"))
            {
                Hardware?.ToggleFullscreen();
            }
            if (GUI.Button(new Rect(x + width - 32f, y + 5f, 24f, 20f), "X"))
            {
                Hardware?.SetPhoneRaised(false);
            }

            // Content Area
            Rect contentRect = new Rect(x + 10f, y + 34f, width - 20f, height - 74f);
            if (ActiveApp == null)
            {
                RenderHomeScreen(contentRect);
            }
            else
            {
                ActiveApp.RenderAppGUI(contentRect);
            }

            // Bottom Navigation Bar
            float navY = y + height - 34f;
            if (GUI.Button(new Rect(x + 10f, navY, 70f, 26f), "Home"))
            {
                CloseCurrentApp();
            }
            if (Hardware != null && (Hardware.hasBurnerPhone || Hardware.burnerPhonesOwned > 0))
            {
                if (GUI.Button(new Rect(x + 86f, navY, 100f, 26f), "Toss Burner"))
                {
                    Hardware.TossBurner();
                }
            }
            if (_statusToastTimer > 0f && !string.IsNullOrEmpty(_statusToast))
            {
                GUI.Label(new Rect(x + 192f, navY + 3f, width - 200f, 22f), _statusToast);
            }

            GUI.backgroundColor = prevBg;
        }

        private void RenderHomeScreen(Rect area)
        {
            GUILayout.BeginArea(area);
            GUILayout.Label($"<b>Schedule I OS</b> ({_registeredAppDefs.Count} Apps)");
            _homeScroll = GUILayout.BeginScrollView(_homeScroll);

            int cols = IsFullscreen ? 3 : 2;
            int colIdx = 0;
            GUILayout.BeginHorizontal();
            for (int i = 0; i < _registeredAppDefs.Count; i++)
            {
                var def = _registeredAppDefs[i];
                bool canOpen = CanOpenApp(def, out _);
                string appName = LocalizationManager.GetText(def.nameKey);
                if (appName == def.nameKey) appName = def.id.Replace("app_", string.Empty);

                string label = canOpen ? appName : $"{appName} [Locked]";
                if (def.requiresSignal && Hardware != null && !Hardware.HasSignal)
                    label = $"{appName} [NoSig]";

                if (GUILayout.Button(label, GUILayout.Height(36f)))
                {
                    OpenApp(def.id);
                }

                colIdx++;
                if (colIdx >= cols)
                {
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();
                    colIdx = 0;
                }
            }
            GUILayout.EndHorizontal();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }
}
