using System;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using ScheduleI.Core;
using ScheduleI.Player;

namespace ScheduleI.UI
{
    public enum ArrestScreenStage
    {
        None = 0,
        JailNight = 1,
        CourtHearing = 2,
        Verdict = 3
    }

    public enum TrialDefenseChoice
    {
        PayBail = 0,
        HireStoryLawyer = 1,
        PublicDefender = 2,
        AcceptPleaDeal = 3
    }

    public enum SummaryPeriodMode
    {
        Day = 0,
        Week = 1
    }

    public enum RadialCommandId
    {
        PingLocation = 0,
        CallCoopBackup = 1,
        DropCashBag = 2,
        CheckPoliceHeat = 3,
        RallyCrew = 4,
        QuickSaveStatus = 5
    }

    [Serializable]
    public class ArrestCaseData
    {
        public string chargeReason = "Possession & Unlicensed Distribution";
        public float bailAmount = 2500f;
        public float lawyerFee = 1200f;
        public float baseFineAmount = 1800f;
        public float confiscatedDirtyCash = 0f;
        public int jailHoursServed = 10;
        public string verdictSummary = string.Empty;
    }

    [Serializable]
    public class PeriodSummaryData
    {
        public SummaryPeriodMode periodMode = SummaryPeriodMode.Day;
        public int dayNumber = 1;
        public int weekNumber = 1;
        public float cleanRevenue;
        public float dirtyRevenue;
        public float expenses;
        public float heatDelta;
        public float currentHeat;
        public List<string> notableEvents = new List<string>();

        public float TotalRevenue => cleanRevenue + dirtyRevenue;
        public float NetProfit => TotalRevenue - expenses;
    }

    [Serializable]
    public class CoopPingMarker
    {
        public string pingId;
        public Vector3 worldPosition;
        public string label;
        public Color color;
        public ulong senderClientId;
        public float createdAtRealtime;
        public float expiresAtRealtime;
        public GameObject worldBeaconObject;

        public float RemainingSeconds => Mathf.Max(0f, expiresAtRealtime - Time.realtimeSinceStartup);
    }

    [Serializable]
    public struct RadialCommandOption
    {
        public RadialCommandId id;
        public string label;
        public string shortTag;
    }

    /// <summary>
    /// Phase 5.3 Special Screens & HUD Overlays:
    /// 1. Arrest / Trial Screen (Jail Night -> Court Hearing with Lawyer/Bail -> Verdict)
    /// 2. Day / Week Summary Screen (Revenue, Expenses, Heat, Events)
    /// 3. Radial Quick-Command Menu
    /// 4. 3D Co-op Ping System (SpawnCoopPing(Vector3, string))
    /// 5. Autosave Indicator Badge
    /// </summary>
    public class SpecialScreenOverlays : MonoBehaviour
    {
        public static SpecialScreenOverlays Instance { get; private set; }

        [Header("Display Settings")]
        public bool renderGUI = true;
        public float defaultPingDurationSeconds = 10f;
        public float radialMenuRadius = 135f;

        // 1. Arrest / Trial State
        public ArrestScreenStage ArrestStage { get; private set; } = ArrestScreenStage.None;
        public ArrestCaseData ActiveArrestCase { get; private set; }
        public bool IsArrestScreenOpen => ArrestStage != ArrestScreenStage.None;

        // 2. Day / Week Summary State
        public bool IsSummaryOpen { get; private set; }
        public PeriodSummaryData ActiveSummary { get; private set; }

        // 3. Radial Quick-Command Menu State
        public bool IsRadialMenuOpen { get; private set; }
        public RadialCommandId LastRadialCommand { get; private set; }

        // 4. 3D Co-op Ping State
        private readonly List<CoopPingMarker> _activePings = new List<CoopPingMarker>();
        public IReadOnlyList<CoopPingMarker> ActivePings => _activePings;

        // 5. Autosave Indicator State
        public bool IsAutosaveIndicatorVisible => _autosaveTimer > 0f;
        public string AutosaveStatusText { get; private set; } = "Autosaving...";

        public event Action<ArrestScreenStage, ArrestCaseData> OnArrestStageChanged;
        public event Action<PeriodSummaryData> OnSummaryOpened;
        public event Action<RadialCommandId> OnRadialCommandExecuted;
        public event Action<CoopPingMarker> OnCoopPingSpawned;

        private readonly RadialCommandOption[] _radialOptions =
        {
            new RadialCommandOption { id = RadialCommandId.PingLocation, label = "Ping Location", shortTag = "PING" },
            new RadialCommandOption { id = RadialCommandId.CallCoopBackup, label = "Call Backup", shortTag = "HELP" },
            new RadialCommandOption { id = RadialCommandId.DropCashBag, label = "Drop Cash", shortTag = "CASH" },
            new RadialCommandOption { id = RadialCommandId.CheckPoliceHeat, label = "Check Heat", shortTag = "HEAT" },
            new RadialCommandOption { id = RadialCommandId.RallyCrew, label = "Rally Crew", shortTag = "RALLY" },
            new RadialCommandOption { id = RadialCommandId.QuickSaveStatus, label = "Autosave", shortTag = "SAVE" }
        };

        private readonly PeriodSummaryData _liveDayAccumulator = new PeriodSummaryData();
        private readonly Dictionary<string, Texture2D> _solidTexCache = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private float _autosaveTimer;
        private int _pingSequence;
        private Vector2 _summaryEventScroll;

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

            ClearAllPings();
            foreach (var kv in _solidTexCache)
            {
                if (kv.Value != null)
                    Destroy(kv.Value);
            }
            _solidTexCache.Clear();
        }

        private void Update()
        {
            float now = Time.realtimeSinceStartup;

            // Tick autosave badge
            if (_autosaveTimer > 0f)
                _autosaveTimer = Mathf.Max(0f, _autosaveTimer - Time.unscaledDeltaTime);

            // Expire 3D Co-op pings
            for (int i = _activePings.Count - 1; i >= 0; i--)
            {
                if (_activePings[i].expiresAtRealtime <= now)
                {
                    if (_activePings[i].worldBeaconObject != null)
                        Destroy(_activePings[i].worldBeaconObject);
                    _activePings.RemoveAt(i);
                }
            }

            // Toggle Radial Quick-Command Menu with Q (when no modal screen is open)
            if (!IsArrestScreenOpen && !IsSummaryOpen &&
                (SpecialNPCDialogueUI.Instance == null || !SpecialNPCDialogueUI.Instance.IsOpen))
            {
                if (WasRadialTogglePressed())
                {
                    if (IsRadialMenuOpen) CloseRadialMenu();
                    else OpenRadialMenu();
                }
            }

            if (WasEscapePressed())
            {
                if (IsRadialMenuOpen) CloseRadialMenu();
                else if (IsSummaryOpen) CloseSummaryScreen();
            }
        }

        // ======================== 1. ARREST / TRIAL SCREEN ========================

        public void OpenArrestScreen(
            string chargeReason,
            float bailAmount = 2500f,
            float baseFineAmount = 1800f,
            float confiscatedDirtyCash = 0f)
        {
            ActiveArrestCase = new ArrestCaseData
            {
                chargeReason = string.IsNullOrEmpty(chargeReason) ? "Unlawful Operation" : chargeReason,
                bailAmount = Mathf.Max(250f, bailAmount),
                lawyerFee = Mathf.Max(300f, Mathf.Round(bailAmount * 0.45f)),
                baseFineAmount = Mathf.Max(200f, baseFineAmount),
                confiscatedDirtyCash = Mathf.Max(0f, confiscatedDirtyCash),
                jailHoursServed = 10
            };

            ArrestStage = ArrestScreenStage.JailNight;
            IsRadialMenuOpen = false;
            IsSummaryOpen = false;

            if (FPSController.Instance != null)
                FPSController.Instance.SetInputLocked(true, true);

            SimpleAudioPlayer.PlaySfx2D("SFX_Handcuffs_Click", 0.95f);
            OnArrestStageChanged?.Invoke(ArrestStage, ActiveArrestCase);
        }

        public void ProceedToCourt()
        {
            if (ArrestStage != ArrestScreenStage.JailNight || ActiveArrestCase == null)
                return;

            // Advance clock overnight
            if (WorldClock.Instance != null)
                WorldClock.Instance.AdvanceHours(ActiveArrestCase.jailHoursServed);

            ArrestStage = ArrestScreenStage.CourtHearing;
            SimpleAudioPlayer.PlaySfx2D("SFX_Door_Close_Latch", 0.85f);
            OnArrestStageChanged?.Invoke(ArrestStage, ActiveArrestCase);
        }

        public void ResolveTrial(TrialDefenseChoice choice)
        {
            if (ArrestStage != ArrestScreenStage.CourtHearing || ActiveArrestCase == null)
                return;

            float costToPay = 0f;
            float heatRelief = -35f;

            switch (choice)
            {
                case TrialDefenseChoice.PayBail:
                    costToPay = ActiveArrestCase.bailAmount;
                    heatRelief = -30f;
                    ActiveArrestCase.verdictSummary = $"Bail posted (${costToPay:N0}). Released pending monitoring. Heat reduced.";
                    break;
                case TrialDefenseChoice.HireStoryLawyer:
                    costToPay = ActiveArrestCase.lawyerFee;
                    heatRelief = -50f;
                    ActiveArrestCase.verdictSummary = $"Story Lawyer got charges dismissed for ${costToPay:N0} retainer. Major Heat clearance.";
                    break;
                case TrialDefenseChoice.PublicDefender:
                    costToPay = ActiveArrestCase.baseFineAmount;
                    heatRelief = -25f;
                    ActiveArrestCase.verdictSummary = $"Public Defender settled for a ${costToPay:N0} court fine. Dirty cash seized.";
                    break;
                case TrialDefenseChoice.AcceptPleaDeal:
                    costToPay = Mathf.Round(ActiveArrestCase.baseFineAmount * 0.6f);
                    heatRelief = -40f;
                    if (WorldClock.Instance != null)
                        WorldClock.Instance.AdvanceHours(12f);
                    ActiveArrestCase.verdictSummary = $"Plea deal accepted: ${costToPay:N0} fine + 12h extra custody. Heat significantly reduced.";
                    break;
            }

            if (ServerAuthorityBus.Instance != null)
            {
                ulong cid = ServerAuthorityBus.Instance.LocalClientId;
                ServerAuthorityBus.Instance.TrySpendAnyCash(cid, costToPay);
                if (ActiveArrestCase.confiscatedDirtyCash > 0f && choice != TrialDefenseChoice.HireStoryLawyer)
                {
                    ServerAuthorityBus.Instance.TrySpendDirtyCash(cid, ActiveArrestCase.confiscatedDirtyCash);
                }
                ServerAuthorityBus.Instance.AddHeat(cid, heatRelief);
            }

            RecordExpense(costToPay, $"Court Verdict ({choice})");
            ArrestStage = ArrestScreenStage.Verdict;
            SimpleAudioPlayer.PlaySfx2D("SFX_BlackMarket_Auction_Gavel", 0.95f);
            OnArrestStageChanged?.Invoke(ArrestStage, ActiveArrestCase);
        }

        public void CloseArrestScreen()
        {
            if (!IsArrestScreenOpen) return;
            ArrestStage = ArrestScreenStage.None;
            if (FPSController.Instance != null)
                FPSController.Instance.SetInputLocked(false, false);
            OnArrestStageChanged?.Invoke(ArrestStage, ActiveArrestCase);
        }

        // ======================== 2. DAY / WEEK SUMMARY SCREEN ========================

        public void RecordRevenue(float cleanAmount, float dirtyAmount)
        {
            _liveDayAccumulator.cleanRevenue += Mathf.Max(0f, cleanAmount);
            _liveDayAccumulator.dirtyRevenue += Mathf.Max(0f, dirtyAmount);
        }

        public void RecordExpense(float amount, string eventNote = null)
        {
            _liveDayAccumulator.expenses += Mathf.Max(0f, amount);
            if (!string.IsNullOrEmpty(eventNote))
                RecordEvent(eventNote);
        }

        public void RecordEvent(string eventDescription)
        {
            if (string.IsNullOrEmpty(eventDescription)) return;
            _liveDayAccumulator.notableEvents.Add(eventDescription);
        }

        public void OpenDaySummary(PeriodSummaryData data = null)
        {
            ActiveSummary = data ?? BuildSnapshot(SummaryPeriodMode.Day);
            ActiveSummary.periodMode = SummaryPeriodMode.Day;
            IsSummaryOpen = true;
            IsRadialMenuOpen = false;
            _summaryEventScroll = Vector2.zero;

            if (FPSController.Instance != null)
                FPSController.Instance.SetInputLocked(true, true);

            SimpleAudioPlayer.PlaySfx2D("SFX_UI_Unlock_Card", 0.8f);
            OnSummaryOpened?.Invoke(ActiveSummary);
        }

        public void OpenWeekSummary(PeriodSummaryData data = null)
        {
            ActiveSummary = data ?? BuildSnapshot(SummaryPeriodMode.Week);
            ActiveSummary.periodMode = SummaryPeriodMode.Week;
            IsSummaryOpen = true;
            IsRadialMenuOpen = false;
            _summaryEventScroll = Vector2.zero;

            if (FPSController.Instance != null)
                FPSController.Instance.SetInputLocked(true, true);

            SimpleAudioPlayer.PlaySfx2D("SFX_UI_Unlock_Card", 0.85f);
            OnSummaryOpened?.Invoke(ActiveSummary);
        }

        public void CloseSummaryScreen()
        {
            if (!IsSummaryOpen) return;
            IsSummaryOpen = false;
            if (FPSController.Instance != null)
                FPSController.Instance.SetInputLocked(false, false);
        }

        private PeriodSummaryData BuildSnapshot(SummaryPeriodMode mode)
        {
            int day = WorldClock.Instance != null ? WorldClock.Instance.CurrentDay : 1;
            float heat = ServerAuthorityBus.Instance != null ? ServerAuthorityBus.Instance.LocalPlayerState.heat : 0f;

            var snap = new PeriodSummaryData
            {
                periodMode = mode,
                dayNumber = day,
                weekNumber = Mathf.Max(1, ((day - 1) / 7) + 1),
                cleanRevenue = _liveDayAccumulator.cleanRevenue,
                dirtyRevenue = _liveDayAccumulator.dirtyRevenue,
                expenses = _liveDayAccumulator.expenses,
                heatDelta = _liveDayAccumulator.heatDelta,
                currentHeat = heat,
                notableEvents = new List<string>(_liveDayAccumulator.notableEvents)
            };

            if (snap.notableEvents.Count == 0)
                snap.notableEvents.Add("Operations ran quietly with no major police incidents.");

            return snap;
        }

        // ======================== 3. RADIAL QUICK-COMMAND MENU ========================

        public void OpenRadialMenu()
        {
            IsRadialMenuOpen = true;
            if (FPSController.Instance != null)
                FPSController.Instance.SetCursorLocked(false);
            SimpleAudioPlayer.PlaySfx2D("SFX_Phone_Tap", 0.65f);
        }

        public void CloseRadialMenu()
        {
            if (!IsRadialMenuOpen) return;
            IsRadialMenuOpen = false;
            if (FPSController.Instance != null && !IsArrestScreenOpen && !IsSummaryOpen)
                FPSController.Instance.SetCursorLocked(true);
        }

        public void SelectRadialCommand(int index)
        {
            if (index < 0 || index >= _radialOptions.Length) return;
            RadialCommandOption opt = _radialOptions[index];
            LastRadialCommand = opt.id;
            CloseRadialMenu();

            ExecuteBuiltInRadialAction(opt.id);
            SimpleAudioPlayer.PlaySfx2D("SFX_Phone_Tap", 0.85f);
            OnRadialCommandExecuted?.Invoke(opt.id);
        }

        private void ExecuteBuiltInRadialAction(RadialCommandId cmd)
        {
            Vector3 pingPos = GetPlayerLookOrPosition();
            switch (cmd)
            {
                case RadialCommandId.PingLocation:
                    SpawnCoopPing(pingPos, "WAYPOINT");
                    break;
                case RadialCommandId.CallCoopBackup:
                    SpawnCoopPing(pingPos, "BACKUP NEEDED!", new Color(0.95f, 0.25f, 0.25f, 1f), 12f);
                    break;
                case RadialCommandId.DropCashBag:
                    SpawnCoopPing(pingPos, "CASH DROP", new Color(0.15f, 0.85f, 0.40f, 1f), 10f);
                    break;
                case RadialCommandId.CheckPoliceHeat:
                    float heat = ServerAuthorityBus.Instance != null ? ServerAuthorityBus.Instance.LocalPlayerState.heat : 0f;
                    if (FPSController.Instance != null)
                        FPSController.Instance.ShowToast($"Current Police Heat: {heat:0.0}/100", 2.5f);
                    break;
                case RadialCommandId.RallyCrew:
                    SpawnCoopPing(pingPos, "RALLY HERE", new Color(0.96f, 0.62f, 0.04f, 1f), 12f);
                    break;
                case RadialCommandId.QuickSaveStatus:
                    ShowAutosaveIndicator("Game Saved", 2.5f);
                    break;
            }
        }

        private static Vector3 GetPlayerLookOrPosition()
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                Ray ray = new Ray(cam.transform.position, cam.transform.forward);
                if (Physics.Raycast(ray, out RaycastHit hit, 60f))
                    return hit.point;
                return cam.transform.position + cam.transform.forward * 8f;
            }
            if (FPSController.Instance != null)
                return FPSController.Instance.transform.position + FPSController.Instance.transform.forward * 5f;
            return Vector3.zero;
        }

        // ======================== 4. 3D CO-OP PING SYSTEM ========================

        /// <summary>
        /// Spawns a 3D Co-op Ping marker at the specified world position with a label.
        /// </summary>
        public CoopPingMarker SpawnCoopPing(Vector3 worldPos, string label)
        {
            return SpawnCoopPing(worldPos, label, new Color(0.22f, 0.74f, 0.97f, 1f), defaultPingDurationSeconds, 0UL);
        }

        public CoopPingMarker SpawnCoopPing(
            Vector3 worldPos,
            string label,
            Color color,
            float durationSeconds = 10f,
            ulong senderClientId = 0UL)
        {
            _pingSequence++;
            float now = Time.realtimeSinceStartup;
            string cleanLabel = string.IsNullOrEmpty(label) ? "PING" : label;

            GameObject beacon = new GameObject($"CoopPing_{_pingSequence}_{cleanLabel}");
            beacon.transform.position = worldPos;

            var marker = new CoopPingMarker
            {
                pingId = $"ping_{_pingSequence}",
                worldPosition = worldPos,
                label = cleanLabel,
                color = color,
                senderClientId = senderClientId,
                createdAtRealtime = now,
                expiresAtRealtime = now + Mathf.Max(1f, durationSeconds),
                worldBeaconObject = beacon
            };

            _activePings.Add(marker);
            SimpleAudioPlayer.PlaySfx3D("SFX_Phone_Notify_Normal", worldPos, 0.8f);
            OnCoopPingSpawned?.Invoke(marker);
            return marker;
        }

        public void ClearAllPings()
        {
            for (int i = 0; i < _activePings.Count; i++)
            {
                if (_activePings[i].worldBeaconObject != null)
                    Destroy(_activePings[i].worldBeaconObject);
            }
            _activePings.Clear();
        }

        // ======================== 5. AUTOSAVE INDICATOR BADGE ========================

        public void ShowAutosaveIndicator(string statusText = "Autosaving...", float durationSeconds = 2.5f)
        {
            AutosaveStatusText = string.IsNullOrEmpty(statusText) ? "Autosaving..." : statusText;
            _autosaveTimer = Mathf.Max(0.5f, durationSeconds);
        }

        // ======================== IMGUI RENDERING ========================

        private void OnGUI()
        {
            if (!renderGUI) return;

            DrawCoopPingsGUI();
            DrawAutosaveBadgeGUI();

            if (IsRadialMenuOpen)
                DrawRadialMenuGUI();

            if (IsArrestScreenOpen)
                DrawArrestTrialScreenGUI();
            else if (IsSummaryOpen)
                DrawSummaryScreenGUI();
        }

        private void DrawArrestTrialScreenGUI()
        {
            if (ActiveArrestCase == null) return;

            float w = 560f;
            float h = 340f;
            Rect box = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
            DrawBorderedBox(box, new Color(0.09f, 0.10f, 0.13f, 0.96f), new Color(0.86f, 0.15f, 0.15f, 1f), 3f);

            GUILayout.BeginArea(new Rect(box.x + 18f, box.y + 16f, box.width - 36f, box.height - 32f));
            GUIStyle headerStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };

            Color prev = GUI.contentColor;
            GUI.contentColor = new Color(0.96f, 0.35f, 0.35f, 1f);
            GUILayout.Label($"ARREST & COURT PROCEEDINGS // {ArrestStage.ToString().ToUpperInvariant()}", headerStyle);
            GUI.contentColor = Color.white;

            GUILayout.Space(8f);
            GUILayout.Label($"Charge: {ActiveArrestCase.chargeReason}");
            GUILayout.Label($"Bail: ${ActiveArrestCase.bailAmount:N0}  |  Lawyer Retainer: ${ActiveArrestCase.lawyerFee:N0}  |  Base Fine: ${ActiveArrestCase.baseFineAmount:N0}");
            if (ActiveArrestCase.confiscatedDirtyCash > 0f)
                GUILayout.Label($"Seized Dirty Cash at Risk: ${ActiveArrestCase.confiscatedDirtyCash:N0}");

            GUILayout.Space(14f);

            if (ArrestStage == ArrestScreenStage.JailNight)
            {
                GUILayout.Label($"You were detained overnight ({ActiveArrestCase.jailHoursServed}h). Morning court session is ready.");
                GUILayout.Space(12f);
                if (GUILayout.Button("Proceed to Morning Court Hearing", GUILayout.Height(36f)))
                    ProceedToCourt();
            }
            else if (ArrestStage == ArrestScreenStage.CourtHearing)
            {
                GUILayout.Label("Choose your legal defense strategy:");
                GUILayout.Space(6f);
                if (GUILayout.Button($"1. Hire Story Lawyer (${ActiveArrestCase.lawyerFee:N0}) — Best Heat & Cash Protection", GUILayout.Height(32f)))
                    ResolveTrial(TrialDefenseChoice.HireStoryLawyer);
                if (GUILayout.Button($"2. Post Bail (${ActiveArrestCase.bailAmount:N0}) — Immediate Release", GUILayout.Height(32f)))
                    ResolveTrial(TrialDefenseChoice.PayBail);
                if (GUILayout.Button($"3. Public Defender (${ActiveArrestCase.baseFineAmount:N0} Fine)", GUILayout.Height(32f)))
                    ResolveTrial(TrialDefenseChoice.PublicDefender);
                if (GUILayout.Button("4. Accept Plea Deal (Reduced Fine + 12h Custody)", GUILayout.Height(32f)))
                    ResolveTrial(TrialDefenseChoice.AcceptPleaDeal);
            }
            else if (ArrestStage == ArrestScreenStage.Verdict)
            {
                GUI.contentColor = new Color(0.95f, 0.85f, 0.35f, 1f);
                GUILayout.Label("COURT VERDICT:");
                GUI.contentColor = Color.white;
                GUILayout.Label(ActiveArrestCase.verdictSummary);
                GUILayout.Space(16f);
                if (GUILayout.Button("Leave Courthouse", GUILayout.Height(36f)))
                    CloseArrestScreen();
            }

            GUI.contentColor = prev;
            GUILayout.EndArea();
        }

        private void DrawSummaryScreenGUI()
        {
            if (ActiveSummary == null) return;

            float w = 600f;
            float h = 420f;
            Rect box = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
            DrawBorderedBox(box, new Color(0.08f, 0.11f, 0.15f, 0.96f), new Color(0.22f, 0.74f, 0.97f, 1f), 3f);

            GUILayout.BeginArea(new Rect(box.x + 18f, box.y + 16f, box.width - 36f, box.height - 32f));
            GUIStyle headerStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };

            Color prev = GUI.contentColor;
            GUI.contentColor = new Color(0.22f, 0.74f, 0.97f, 1f);
            string title = ActiveSummary.periodMode == SummaryPeriodMode.Day
                ? $"DAY {ActiveSummary.dayNumber} OPERATIONS SUMMARY"
                : $"WEEK {ActiveSummary.weekNumber} EMPIRE SUMMARY";
            GUILayout.Label(title, headerStyle);
            GUI.contentColor = Color.white;

            GUILayout.Space(8f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Day View")) ActiveSummary.periodMode = SummaryPeriodMode.Day;
            if (GUILayout.Button("Week View")) ActiveSummary.periodMode = SummaryPeriodMode.Week;
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);
            GUILayout.Label($"Clean Revenue:  +${ActiveSummary.cleanRevenue:N0}");
            GUILayout.Label($"Dirty Revenue:  +${ActiveSummary.dirtyRevenue:N0}");
            GUILayout.Label($"Total Expenses: -${ActiveSummary.expenses:N0}");
            GUI.contentColor = ActiveSummary.NetProfit >= 0f ? new Color(0.13f, 0.77f, 0.37f, 1f) : new Color(0.94f, 0.27f, 0.27f, 1f);
            GUILayout.Label($"Net Profit:      ${ActiveSummary.NetProfit:N0}");
            GUI.contentColor = Color.white;
            GUILayout.Label($"Police Heat:     {ActiveSummary.currentHeat:0.0}/100 (Delta: {ActiveSummary.heatDelta:+0.0;-0.0;0.0})");

            GUILayout.Space(8f);
            GUILayout.Label("Notable Events:");
            _summaryEventScroll = GUILayout.BeginScrollView(_summaryEventScroll, GUILayout.Height(115f));
            for (int i = 0; i < ActiveSummary.notableEvents.Count; i++)
            {
                GUILayout.Label($"• {ActiveSummary.notableEvents[i]}");
            }
            GUILayout.EndScrollView();

            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Continue", GUILayout.Height(34f)))
                CloseSummaryScreen();

            GUI.contentColor = prev;
            GUILayout.EndArea();
        }

        private void DrawRadialMenuGUI()
        {
            Vector2 center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            Rect centerBadge = new Rect(center.x - 56f, center.y - 22f, 112f, 44f);
            DrawBorderedBox(centerBadge, new Color(0.08f, 0.10f, 0.14f, 0.92f), new Color(0.96f, 0.62f, 0.04f, 1f), 2f);
            GUI.Label(new Rect(centerBadge.x + 12f, centerBadge.y + 12f, 90f, 22f), "QUICK CMD");

            int count = _radialOptions.Length;
            for (int i = 0; i < count; i++)
            {
                float angleRad = (-90f + (360f / count) * i) * Mathf.Deg2Rad;
                float bx = center.x + Mathf.Cos(angleRad) * radialMenuRadius - 62f;
                float by = center.y + Mathf.Sin(angleRad) * radialMenuRadius - 20f;
                Rect btnRect = new Rect(bx, by, 124f, 40f);
                if (GUI.Button(btnRect, $"[{_radialOptions[i].shortTag}] {_radialOptions[i].label}"))
                {
                    SelectRadialCommand(i);
                }
            }
        }

        private void DrawCoopPingsGUI()
        {
            if (_activePings.Count == 0) return;
            Camera cam = Camera.main;
            if (cam == null) return;

            Color prev = GUI.contentColor;
            for (int i = 0; i < _activePings.Count; i++)
            {
                CoopPingMarker ping = _activePings[i];
                Vector3 screenPos = cam.WorldToScreenPoint(ping.worldPosition);
                if (screenPos.z < 0f)
                {
                    screenPos.x = Screen.width - screenPos.x;
                    screenPos.y = Screen.height - screenPos.y;
                }

                float sx = Mathf.Clamp(screenPos.x, 48f, Screen.width - 48f);
                float sy = Mathf.Clamp(Screen.height - screenPos.y, 40f, Screen.height - 40f);
                float dist = Vector3.Distance(cam.transform.position, ping.worldPosition);

                Rect tagRect = new Rect(sx - 68f, sy - 22f, 136f, 44f);
                DrawBorderedBox(tagRect, new Color(0.06f, 0.08f, 0.11f, 0.85f), ping.color, 2f);
                GUI.contentColor = ping.color;
                GUI.Label(new Rect(tagRect.x + 6f, tagRect.y + 4f, tagRect.width - 12f, 20f), $"◆ {ping.label}");
                GUI.contentColor = Color.white;
                GUI.Label(new Rect(tagRect.x + 6f, tagRect.y + 22f, tagRect.width - 12f, 18f), $"{dist:0}m ({ping.RemainingSeconds:0}s)");
            }
            GUI.contentColor = prev;
        }

        private void DrawAutosaveBadgeGUI()
        {
            if (!IsAutosaveIndicatorVisible) return;

            float pulse = 0.65f + 0.35f * Mathf.Sin(Time.realtimeSinceStartup * 7f);
            Color border = new Color(0.13f, 0.77f, 0.37f, pulse);
            Rect badgeRect = new Rect(Screen.width - 208f, Screen.height - 48f, 192f, 32f);
            DrawBorderedBox(badgeRect, new Color(0.07f, 0.09f, 0.12f, 0.92f), border, 2f);

            Color prev = GUI.contentColor;
            GUI.contentColor = new Color(0.52f, 0.94f, 0.67f, 1f);
            GUI.Label(new Rect(badgeRect.x + 12f, badgeRect.y + 6f, badgeRect.width - 20f, 22f), $"● {AutosaveStatusText}");
            GUI.contentColor = prev;
        }

        private void DrawBorderedBox(Rect rect, Color fillColor, Color borderColor, float borderThickness)
        {
            Texture2D borderTex = GetSolidTexture("b_" + ColorUtility.ToHtmlStringRGBA(borderColor), borderColor);
            Texture2D fillTex = GetSolidTexture("f_" + ColorUtility.ToHtmlStringRGBA(fillColor), fillColor);

            GUI.DrawTexture(rect, borderTex);
            Rect inner = new Rect(
                rect.x + borderThickness,
                rect.y + borderThickness,
                rect.width - borderThickness * 2f,
                rect.height - borderThickness * 2f);
            GUI.DrawTexture(inner, fillTex);
        }

        private Texture2D GetSolidTexture(string key, Color color)
        {
            if (_solidTexCache.TryGetValue(key, out var tex) && tex != null)
                return tex;

            var created = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            created.SetPixel(0, 0, color);
            created.Apply();
            _solidTexCache[key] = created;
            return created;
        }

        private static bool WasRadialTogglePressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
                return Keyboard.current.qKey.wasPressedThisFrame;
            return false;
#else
            return Input.GetKeyDown(KeyCode.Q);
#endif
        }

        private static bool WasEscapePressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
                return Keyboard.current.escapeKey.wasPressedThisFrame;
            return false;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }
    }
}
