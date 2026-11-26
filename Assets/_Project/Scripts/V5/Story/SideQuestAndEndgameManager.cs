using System;
using System.Collections.Generic;
using System.Text;
using ScheduleI.Core;
using UnityEngine;

namespace ScheduleI.V5.Story
{
    /// <summary>
    /// Runtime turf control state for one of Meridian's 16 districts.
    /// </summary>
    [Serializable]
    public sealed class DistrictTurfState
    {
        public string DistrictId;
        public string InitialControllerFactionId;
        public string CurrentControllerFactionId;
        public float PlayerControlPercent;
        public int WeeklyTributeDirtyCash;
        public float BasePolicePresence;
        public int AssignedShiftManagers;
        public int AssignedGuards;
        public int AssignedExclusiveContracts;
        public int MaxShiftManagers;
        public int MaxGuards;
        public int MaxExclusiveContracts;

        public bool IsPlayerControlled => PlayerControlPercent >= 50f;
    }

    /// <summary>
    /// Generated rival pushback event during weekly turf ticks.
    /// </summary>
    [Serializable]
    public sealed class TurfPushbackEvent
    {
        public string DistrictId;
        public string EventType;
        public string AttackerFactionId;
        public float ControlDeltaPercent;
        public float ResultingControlPercent;
    }

    /// <summary>
    /// Concrete weekly syndicate operation instance generated for a given endgame week.
    /// </summary>
    [Serializable]
    public sealed class ActiveWeeklyOp
    {
        public string InstanceId;
        public string TemplateId;
        public int WeekNumber;
        public string TitleKey;
        public string TitleEn;
        public string TitleVi;
        public string DistrictId;
        public int BaseDifficultyTier;
        public float DifficultyMultiplier;
        public int ScaledCleanCash;
        public int ScaledDirtyCash;
        public int ScaledFame;
        public bool HeatReset;
        public string SelectedExclusiveReward;
        public List<string> Objectives = new List<string>();
        public bool IsCompleted;
    }

    /// <summary>
    /// Result of evaluating a Monthly Tax Audit cycle.
    /// </summary>
    [Serializable]
    public sealed class TaxAuditOutcome
    {
        public bool Passed;
        public float EffectiveAuditRisk;
        public int AuditImmunityDaysGranted;
        public float CleanCashBonusMultiplier;
        public int FameAwarded;
        public float FinePercentOfBank;
        public int EvidenceAdded;
        public int FrontFreezeDays;
        public bool SurvivalModeActive;
    }

    /// <summary>
    /// V5 Phase 5 Side Quest &amp; 1-Month+ Endgame Manager.
    /// Manages 8 Origin Arcs (32 quests), 7 Faction Arcs (42 quests), 16 District Arcs (48 quests),
    /// 12 Quirky Regulars (41 doorstep events), 12 Meridian Ledger Pages, Dynamic Turf Control (16 districts),
    /// Weekly Syndicate Ops Generator (3 escalating ops/week), Monthly Tax Audit, and 84 Achievements.
    /// </summary>
    public sealed class SideQuestAndEndgameManager : MonoBehaviour
    {
        public const string PlayerCrewFactionId = "player_crew";

        private static SideQuestAndEndgameManager _instance;

        public static SideQuestAndEndgameManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindFirstObjectByType<SideQuestAndEndgameManager>();
                }
                return _instance;
            }
        }

        private StoryDataBundleV5 _data;
        private StoryManagerV5 _storyManager;
        private bool _initialized;

        // Origin state
        private string _activeOriginId = string.Empty;
        private OriginPerkData _activeOriginPerk;

        // Side quest & event tracking
        private readonly HashSet<string> _activeSideQuestIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _completedSideQuestIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _completedDoorstepEventIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _unlockedRewards = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _collectedCollectibles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Ledger pages
        private readonly HashSet<string> _collectedLedgerPageIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Endgame: Dynamic Turf Control (16 districts)
        private readonly Dictionary<string, DistrictTurfState> _turfByDistrict =
            new Dictionary<string, DistrictTurfState>(StringComparer.OrdinalIgnoreCase);

        // Endgame: Weekly Syndicate Ops
        private int _currentWeekNumber;
        private readonly List<ActiveWeeklyOp> _activeWeeklyOps = new List<ActiveWeeklyOp>();
        private int _completedWeeklyOpsCount;

        // Endgame: Monthly Tax Audit
        private int _endgameDayCounter;
        private int _daysSinceLastAudit;
        private int _auditImmunityDaysRemaining;
        private int _frontFreezeDaysRemaining;
        private int _passedAuditsCount;
        private int _failedAuditsCount;

        // Endgame: 84 Achievements
        private readonly HashSet<string> _unlockedAchievementIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private int _totalAchievementPoints;

        // Events
        public event Action<OriginArcData> OnOriginSelected;
        public event Action<string> OnSideQuestStarted;
        public event Action<string> OnSideQuestCompleted;
        public event Action<DoorstepEventData> OnDoorstepEventCompleted;
        public event Action<LedgerPageData> OnLedgerPageCollected;
        public event Action<DistrictTurfState> OnDistrictTurfChanged;
        public event Action<int, List<ActiveWeeklyOp>> OnWeeklyOpsGenerated;
        public event Action<ActiveWeeklyOp> OnWeeklyOpCompleted;
        public event Action<int> OnTaxAuditWarning;
        public event Action<TaxAuditOutcome> OnTaxAuditEvaluated;
        public event Action<AchievementData> OnAchievementUnlocked;

        // Public Read-Only Properties
        public StoryDataBundleV5 Data => _data;
        public bool IsInitialized => _initialized;
        public string ActiveOriginId => _activeOriginId;
        public OriginPerkData ActiveOriginPerk => _activeOriginPerk;
        public IReadOnlyCollection<string> ActiveSideQuestIds => _activeSideQuestIds;
        public IReadOnlyCollection<string> CompletedSideQuestIds => _completedSideQuestIds;
        public IReadOnlyCollection<string> CompletedDoorstepEventIds => _completedDoorstepEventIds;
        public IReadOnlyCollection<string> CollectedLedgerPageIds => _collectedLedgerPageIds;
        public int CollectedLedgerPageCount => _collectedLedgerPageIds.Count;
        public IReadOnlyCollection<string> UnlockedRewards => _unlockedRewards;
        public IReadOnlyCollection<string> CollectedCollectibles => _collectedCollectibles;
        public IReadOnlyDictionary<string, DistrictTurfState> TurfByDistrict => _turfByDistrict;
        public int CurrentWeekNumber => _currentWeekNumber;
        public IReadOnlyList<ActiveWeeklyOp> ActiveWeeklyOps => _activeWeeklyOps;
        public int CompletedWeeklyOpsCount => _completedWeeklyOpsCount;
        public int EndgameDayCounter => _endgameDayCounter;
        public int DaysSinceLastAudit => _daysSinceLastAudit;
        public int AuditImmunityDaysRemaining => _auditImmunityDaysRemaining;
        public int FrontFreezeDaysRemaining => _frontFreezeDaysRemaining;
        public int PassedAuditsCount => _passedAuditsCount;
        public int FailedAuditsCount => _failedAuditsCount;
        public IReadOnlyCollection<string> UnlockedAchievementIds => _unlockedAchievementIds;
        public int UnlockedAchievementCount => _unlockedAchievementIds.Count;
        public int TotalAchievementCount => _data?.EndgameWeeklyCatalog?.Achievements?.Count ?? 84;
        public int TotalAchievementPoints => _totalAchievementPoints;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                if (Application.isPlaying) Destroy(gameObject);
                else DestroyImmediate(gameObject);
                return;
            }
            _instance = this;
            Initialize();
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        public void Initialize(StoryDataBundleV5 data = null, StoryManagerV5 storyManager = null)
        {
            _data = data ?? StoryDataLoaderV5.LoadAll();
            _storyManager = storyManager ?? StoryManagerV5.Instance;
            _initialized = _data != null;
            InitializeTurfStatesIfEmpty();
        }

        public void ResetState()
        {
            _activeOriginId = string.Empty;
            _activeOriginPerk = null;
            _activeSideQuestIds.Clear();
            _completedSideQuestIds.Clear();
            _completedDoorstepEventIds.Clear();
            _unlockedRewards.Clear();
            _collectedCollectibles.Clear();
            _collectedLedgerPageIds.Clear();
            _turfByDistrict.Clear();
            _currentWeekNumber = 0;
            _activeWeeklyOps.Clear();
            _completedWeeklyOpsCount = 0;
            _endgameDayCounter = 0;
            _daysSinceLastAudit = 0;
            _auditImmunityDaysRemaining = 0;
            _frontFreezeDaysRemaining = 0;
            _passedAuditsCount = 0;
            _failedAuditsCount = 0;
            _unlockedAchievementIds.Clear();
            _totalAchievementPoints = 0;

            InitializeTurfStatesIfEmpty();
        }

        #region 8 Origin Arcs (32 Quests) & Starting Perks

        /// <summary>
        /// Selects one of the 8 playable character origins, applies its starting perk, and starts step 1 of its origin arc.
        /// </summary>
        public bool SelectOrigin(string originId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(originId) || _data == null) return false;
            if (!_data.OriginsById.TryGetValue(originId, out var origin)) return false;

            _activeOriginId = origin.Id;
            _activeOriginPerk = origin.StartingPerk;

            if (origin.Quests.Count > 0)
            {
                _activeSideQuestIds.Add(origin.Quests[0].Id);
            }

            OnOriginSelected?.Invoke(origin);
            return true;
        }

        public float GetOriginPerkFloat(string modifierKey, float fallback = 0f)
        {
            if (_activeOriginPerk == null || string.IsNullOrEmpty(modifierKey)) return fallback;
            return _activeOriginPerk.NumericModifiers.TryGetValue(modifierKey, out float val) ? val : fallback;
        }

        public bool GetOriginPerkBool(string modifierKey, bool fallback = false)
        {
            if (_activeOriginPerk == null || string.IsNullOrEmpty(modifierKey)) return fallback;
            return _activeOriginPerk.BoolModifiers.TryGetValue(modifierKey, out bool val) ? val : fallback;
        }

        public List<OriginQuestData> GetAvailableOriginQuests()
        {
            EnsureInitialized();
            var result = new List<OriginQuestData>();
            if (string.IsNullOrEmpty(_activeOriginId) || _data == null) return result;
            if (!_data.OriginsById.TryGetValue(_activeOriginId, out var origin)) return result;

            for (int i = 0; i < origin.Quests.Count; i++)
            {
                var q = origin.Quests[i];
                if (!_completedSideQuestIds.Contains(q.Id) && ArePrerequisitesMet(q.PrerequisiteQuestIds))
                {
                    result.Add(q);
                }
            }
            return result;
        }

        public bool StartOriginQuest(string questId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(questId) || _data == null) return false;
            if (!_data.OriginQuestsById.TryGetValue(questId, out var quest)) return false;
            if (_completedSideQuestIds.Contains(questId)) return false;
            if (!ArePrerequisitesMet(quest.PrerequisiteQuestIds)) return false;

            if (_activeSideQuestIds.Add(questId))
            {
                OnSideQuestStarted?.Invoke(questId);
            }
            return true;
        }

        public bool CompleteOriginQuest(string questId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(questId) || _data == null) return false;
            if (!_data.OriginQuestsById.TryGetValue(questId, out var quest)) return false;
            if (_completedSideQuestIds.Contains(questId)) return false;

            _activeSideQuestIds.Remove(questId);
            _completedSideQuestIds.Add(questId);
            ApplySideQuestRewards(quest.Rewards);

            for (int i = 0; i < quest.NextQuestIds.Count; i++)
            {
                _activeSideQuestIds.Add(quest.NextQuestIds[i]);
            }

            if (_data.OriginsById.TryGetValue(quest.OriginId, out var arc) && IsOriginArcCompleted(arc))
            {
                _storyManager?.RegisterCompletedArc(arc.Id);
            }

            OnSideQuestCompleted?.Invoke(questId);
            return true;
        }

        private bool IsOriginArcCompleted(OriginArcData arc)
        {
            for (int i = 0; i < arc.Quests.Count; i++)
            {
                if (!_completedSideQuestIds.Contains(arc.Quests[i].Id)) return false;
            }
            return arc.Quests.Count > 0;
        }

        #endregion

        #region 7 Faction Arcs (42 Quests)

        public List<FactionQuestData> GetAvailableFactionQuests(string factionId)
        {
            EnsureInitialized();
            var result = new List<FactionQuestData>();
            if (string.IsNullOrEmpty(factionId) || _data == null) return result;
            if (!_data.FactionArcsById.TryGetValue(factionId, out var arc)) return result;

            int currentRep = _storyManager != null ? _storyManager.GetFactionReputation(factionId) : 0;
            for (int i = 0; i < arc.Quests.Count; i++)
            {
                var q = arc.Quests[i];
                if (!_completedSideQuestIds.Contains(q.Id) &&
                    currentRep >= q.RequiredReputation &&
                    ArePrerequisitesMet(q.PrerequisiteQuestIds))
                {
                    result.Add(q);
                }
            }
            return result;
        }

        public bool StartFactionQuest(string questId, bool ignoreReputation = false)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(questId) || _data == null) return false;
            if (!_data.FactionQuestsById.TryGetValue(questId, out var quest)) return false;
            if (_completedSideQuestIds.Contains(questId)) return false;
            if (!ArePrerequisitesMet(quest.PrerequisiteQuestIds)) return false;

            if (!ignoreReputation)
            {
                int currentRep = _storyManager != null ? _storyManager.GetFactionReputation(quest.FactionId) : 0;
                if (currentRep < quest.RequiredReputation) return false;
            }

            if (_activeSideQuestIds.Add(questId))
            {
                OnSideQuestStarted?.Invoke(questId);
            }
            return true;
        }

        public bool CompleteFactionQuest(string questId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(questId) || _data == null) return false;
            if (!_data.FactionQuestsById.TryGetValue(questId, out var quest)) return false;
            if (_completedSideQuestIds.Contains(questId)) return false;

            _activeSideQuestIds.Remove(questId);
            _completedSideQuestIds.Add(questId);
            ApplySideQuestRewards(quest.Rewards);

            if (_data.FactionArcsById.TryGetValue(quest.FactionId, out var arc))
            {
                bool allDone = true;
                for (int i = 0; i < arc.Quests.Count; i++)
                {
                    if (!_completedSideQuestIds.Contains(arc.Quests[i].Id))
                    {
                        allDone = false;
                        break;
                    }
                }
                if (allDone)
                {
                    if (!string.IsNullOrEmpty(arc.FinalUnlocks.ExclusiveFormula)) _unlockedRewards.Add(arc.FinalUnlocks.ExclusiveFormula);
                    if (!string.IsNullOrEmpty(arc.FinalUnlocks.T4Machine)) _unlockedRewards.Add(arc.FinalUnlocks.T4Machine);
                    if (!string.IsNullOrEmpty(arc.FinalUnlocks.CustomVehicle)) _unlockedRewards.Add(arc.FinalUnlocks.CustomVehicle);
                    _storyManager?.RegisterCompletedArc("faction_" + arc.FactionId);
                }
            }

            OnSideQuestCompleted?.Invoke(questId);
            return true;
        }

        #endregion

        #region 16 District Arcs (48 Quests)

        public List<DistrictQuestData> GetAvailableDistrictQuests(string districtId)
        {
            EnsureInitialized();
            var result = new List<DistrictQuestData>();
            if (string.IsNullOrEmpty(districtId) || _data == null) return result;
            if (!_data.DistrictArcsById.TryGetValue(districtId, out var arc)) return result;

            for (int i = 0; i < arc.Quests.Count; i++)
            {
                var q = arc.Quests[i];
                if (!_completedSideQuestIds.Contains(q.Id) && ArePrerequisitesMet(q.PrerequisiteQuestIds))
                {
                    result.Add(q);
                }
            }
            return result;
        }

        public bool StartDistrictQuest(string questId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(questId) || _data == null) return false;
            if (!_data.DistrictQuestsById.TryGetValue(questId, out var quest)) return false;
            if (_completedSideQuestIds.Contains(questId)) return false;
            if (!ArePrerequisitesMet(quest.PrerequisiteQuestIds)) return false;

            if (_activeSideQuestIds.Add(questId))
            {
                OnSideQuestStarted?.Invoke(questId);
            }
            return true;
        }

        public bool CompleteDistrictQuest(string questId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(questId) || _data == null) return false;
            if (!_data.DistrictQuestsById.TryGetValue(questId, out var quest)) return false;
            if (_completedSideQuestIds.Contains(questId)) return false;

            _activeSideQuestIds.Remove(questId);
            _completedSideQuestIds.Add(questId);
            ApplySideQuestRewards(quest.Rewards);

            for (int i = 0; i < quest.SetsFlags.Count; i++)
            {
                _storyManager?.SetStoryFlag(quest.SetsFlags[i], true);
            }

            if (_data.DistrictArcsById.TryGetValue(quest.DistrictId, out var arc))
            {
                bool allDone = true;
                for (int i = 0; i < arc.Quests.Count; i++)
                {
                    if (!_completedSideQuestIds.Contains(arc.Quests[i].Id))
                    {
                        allDone = false;
                        break;
                    }
                }
                if (allDone)
                {
                    _storyManager?.RegisterCompletedArc("district_" + arc.DistrictId);
                }
            }

            OnSideQuestCompleted?.Invoke(questId);
            return true;
        }

        #endregion

        #region 12 Quirky Regulars Doorstep Events (41 Events)

        public DoorstepEventData GetNextDoorstepEvent(string npcId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(npcId) || _data == null) return null;
            if (!_data.RegularsByNpcId.TryGetValue(npcId, out var regular)) return null;

            int trust = _storyManager != null ? _storyManager.GetNpcTrust(npcId) : 0;
            for (int i = 0; i < regular.Events.Count; i++)
            {
                var evt = regular.Events[i];
                if (!_completedDoorstepEventIds.Contains(evt.Id) && trust >= evt.RequiredTrust)
                {
                    return evt;
                }
            }
            return null;
        }

        public bool CompleteDoorstepEvent(string eventId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(eventId) || _data == null) return false;
            if (!_data.DoorstepEventsById.TryGetValue(eventId, out var evt)) return false;
            if (!_completedDoorstepEventIds.Add(eventId)) return false;

            if (_storyManager != null && evt.Rewards != null)
            {
                if (evt.Rewards.TrustDelta != 0) _storyManager.ModifyNpcTrust(evt.NpcId, evt.Rewards.TrustDelta);
                if (evt.Rewards.FameDelta != 0) _storyManager.AddFame(evt.Rewards.FameDelta);
            }

            OnDoorstepEventCompleted?.Invoke(evt);
            return true;
        }

        #endregion

        #region 12 Meridian Ledger Pages

        /// <summary>
        /// Marks a Meridian Ledger page as collected and syncs with <see cref="StoryManagerV5"/>.
        /// </summary>
        public bool CollectLedgerPage(string pageId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(pageId) || _data == null) return false;
            if (!_data.LedgerPagesById.TryGetValue(pageId, out var page)) return false;
            if (!_collectedLedgerPageIds.Add(pageId)) return false;

            _storyManager?.RegisterCollectedLedgerPage(pageId);
            OnLedgerPageCollected?.Invoke(page);
            return true;
        }

        public bool HasLedgerPage(string pageId)
        {
            return !string.IsNullOrEmpty(pageId) && _collectedLedgerPageIds.Contains(pageId);
        }

        public List<LedgerPageData> GetMissingLedgerPages()
        {
            EnsureInitialized();
            var missing = new List<LedgerPageData>();
            if (_data?.LedgerPagesCatalog == null) return missing;

            for (int i = 0; i < _data.LedgerPagesCatalog.Pages.Count; i++)
            {
                var page = _data.LedgerPagesCatalog.Pages[i];
                if (!_collectedLedgerPageIds.Contains(page.Id))
                {
                    missing.Add(page);
                }
            }
            return missing;
        }

        #endregion

        #region Endgame: Dynamic Turf Control (16 Districts)

        public DistrictTurfState GetDistrictTurf(string districtId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(districtId)) return null;
            return _turfByDistrict.TryGetValue(districtId, out var state) ? state : null;
        }

        public bool ModifyDistrictControl(string districtId, float deltaPercent)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(districtId) || !_turfByDistrict.TryGetValue(districtId, out var state)) return false;

            state.PlayerControlPercent = Mathf.Clamp(state.PlayerControlPercent + deltaPercent, 0f, 100f);
            state.CurrentControllerFactionId = state.PlayerControlPercent >= 50f
                ? PlayerCrewFactionId
                : state.InitialControllerFactionId;

            OnDistrictTurfChanged?.Invoke(state);
            return true;
        }

        public bool AssignDistrictDefense(string districtId, int shiftManagers, int guards, int exclusiveContracts)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(districtId) || !_turfByDistrict.TryGetValue(districtId, out var state)) return false;

            state.AssignedShiftManagers = Mathf.Clamp(shiftManagers, 0, state.MaxShiftManagers);
            state.AssignedGuards = Mathf.Clamp(guards, 0, state.MaxGuards);
            state.AssignedExclusiveContracts = Mathf.Clamp(exclusiveContracts, 0, state.MaxExclusiveContracts);

            OnDistrictTurfChanged?.Invoke(state);
            return true;
        }

        /// <summary>
        /// Simulates weekly rival syndicate pushback across all 16 districts, mitigated by assigned defenses.
        /// </summary>
        public List<TurfPushbackEvent> SimulateRivalPushback(int weekNumber)
        {
            EnsureInitialized();
            var events = new List<TurfPushbackEvent>();
            int safeWeek = Mathf.Max(1, weekNumber);
            var turfCfg = _data?.EndgameWeeklyCatalog?.DynamicTurfControl;
            int eventsPerDistrict = turfCfg != null ? Mathf.Max(1, turfCfg.WeeklyTickEventsPerDistrict) : 2;

            int districtIdx = 0;
            foreach (var kv in _turfByDistrict)
            {
                var state = kv.Value;
                districtIdx++;

                if (state.PlayerControlPercent <= 0f) continue;

                // Defense mitigation: shift manager (-25%), each guard (-15%), each exclusive contract (-15%)
                float defenseMitigation = Mathf.Clamp01(
                    state.AssignedShiftManagers * 0.25f +
                    state.AssignedGuards * 0.15f +
                    state.AssignedExclusiveContracts * 0.15f);

                float basePressure = 8f + (safeWeek - 1) * 1.5f + state.BasePolicePresence * 10f;
                float effectiveLoss = Mathf.Max(1f, basePressure * (1f - defenseMitigation * 0.8f));

                if (_data != null && _data.DistrictTurfById.TryGetValue(state.DistrictId, out var cfg) &&
                    cfg.ContestEvents.Count > 0)
                {
                    float perEventLoss = effectiveLoss / eventsPerDistrict;
                    for (int e = 0; e < eventsPerDistrict; e++)
                    {
                        string eventType = cfg.ContestEvents[(safeWeek + districtIdx + e) % cfg.ContestEvents.Count];
                        ModifyDistrictControl(state.DistrictId, -perEventLoss);
                        events.Add(new TurfPushbackEvent
                        {
                            DistrictId = state.DistrictId,
                            EventType = eventType,
                            AttackerFactionId = state.InitialControllerFactionId,
                            ControlDeltaPercent = -perEventLoss,
                            ResultingControlPercent = state.PlayerControlPercent
                        });
                    }
                }
                else
                {
                    ModifyDistrictControl(state.DistrictId, -effectiveLoss);
                    events.Add(new TurfPushbackEvent
                    {
                        DistrictId = state.DistrictId,
                        EventType = "rival_encroachment",
                        AttackerFactionId = state.InitialControllerFactionId,
                        ControlDeltaPercent = -effectiveLoss,
                        ResultingControlPercent = state.PlayerControlPercent
                    });
                }
            }

            return events;
        }

        /// <summary>
        /// Returns city-wide player turf control percentage (0..100%) averaged across all 16 districts.
        /// </summary>
        public float GetCityWideControlPercent()
        {
            EnsureInitialized();
            if (_turfByDistrict.Count == 0) return 0f;

            float total = 0f;
            foreach (var kv in _turfByDistrict)
            {
                total += kv.Value.PlayerControlPercent;
            }
            return total / _turfByDistrict.Count;
        }

        public int CollectWeeklyTurfTribute()
        {
            EnsureInitialized();
            int totalTribute = 0;
            foreach (var kv in _turfByDistrict)
            {
                if (kv.Value.IsPlayerControlled)
                {
                    float ratio = kv.Value.PlayerControlPercent / 100f;
                    totalTribute += Mathf.RoundToInt(kv.Value.WeeklyTributeDirtyCash * ratio);
                }
            }
            return totalTribute;
        }

        private void InitializeTurfStatesIfEmpty()
        {
            if (_turfByDistrict.Count > 0 || _data?.EndgameWeeklyCatalog?.DynamicTurfControl == null) return;

            var districts = _data.EndgameWeeklyCatalog.DynamicTurfControl.Districts;
            for (int i = 0; i < districts.Count; i++)
            {
                var cfg = districts[i];
                bool startsPlayer = string.Equals(cfg.InitialController, PlayerCrewFactionId, StringComparison.OrdinalIgnoreCase);
                _turfByDistrict[cfg.DistrictId] = new DistrictTurfState
                {
                    DistrictId = cfg.DistrictId,
                    InitialControllerFactionId = startsPlayer ? "street_gang" : cfg.InitialController,
                    CurrentControllerFactionId = cfg.InitialController,
                    PlayerControlPercent = startsPlayer ? 65f : 0f,
                    WeeklyTributeDirtyCash = cfg.WeeklyTributeDirtyCash,
                    BasePolicePresence = cfg.BasePolicePresence,
                    MaxShiftManagers = cfg.DefenseSlots.ShiftManagers,
                    MaxGuards = cfg.DefenseSlots.Guards,
                    MaxExclusiveContracts = cfg.DefenseSlots.ExclusiveContracts
                };
            }
        }

        #endregion

        #region Endgame: Weekly Syndicate Ops Generator

        /// <summary>
        /// Deterministically generates 3 escalating Weekly Syndicate Ops for the specified week number.
        /// </summary>
        public List<ActiveWeeklyOp> GenerateWeeklyOps(int weekNumber)
        {
            EnsureInitialized();
            int safeWeek = Mathf.Max(1, weekNumber);
            _currentWeekNumber = safeWeek;
            _activeWeeklyOps.Clear();

            var opsCfg = _data?.EndgameWeeklyCatalog?.WeeklySyndicateOps;
            if (opsCfg == null || opsCfg.Templates.Count == 0)
            {
                return new List<ActiveWeeklyOp>();
            }

            int count = Mathf.Min(opsCfg.OpsPerWeek, opsCfg.Templates.Count);
            float scale = 1f + (safeWeek - 1) * opsCfg.ScalingDifficultyPerWeek;
            int startIndex = ((safeWeek - 1) * count) % opsCfg.Templates.Count;

            for (int i = 0; i < count; i++)
            {
                var template = opsCfg.Templates[(startIndex + i) % opsCfg.Templates.Count];
                string exclusiveReward = template.Rewards.ExclusiveRewardPool.Count > 0
                    ? template.Rewards.ExclusiveRewardPool[(safeWeek + i) % template.Rewards.ExclusiveRewardPool.Count]
                    : string.Empty;

                var op = new ActiveWeeklyOp
                {
                    InstanceId = $"week_{safeWeek}_{template.Id}",
                    TemplateId = template.Id,
                    WeekNumber = safeWeek,
                    TitleKey = template.TitleKey,
                    TitleEn = template.TitleEn,
                    TitleVi = template.TitleVi,
                    DistrictId = template.DistrictId,
                    BaseDifficultyTier = template.DifficultyTier,
                    DifficultyMultiplier = scale,
                    ScaledCleanCash = Mathf.RoundToInt(template.Rewards.CleanCash * scale),
                    ScaledDirtyCash = Mathf.RoundToInt(template.Rewards.DirtyCash * scale),
                    ScaledFame = Mathf.RoundToInt(template.Rewards.Fame * scale),
                    HeatReset = template.Rewards.HeatReset,
                    SelectedExclusiveReward = exclusiveReward,
                    Objectives = new List<string>(template.Objectives),
                    IsCompleted = false
                };

                _activeWeeklyOps.Add(op);
            }

            var copy = new List<ActiveWeeklyOp>(_activeWeeklyOps);
            OnWeeklyOpsGenerated?.Invoke(safeWeek, copy);
            return copy;
        }

        public bool CompleteWeeklyOp(string opInstanceId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(opInstanceId)) return false;

            for (int i = 0; i < _activeWeeklyOps.Count; i++)
            {
                var op = _activeWeeklyOps[i];
                if (string.Equals(op.InstanceId, opInstanceId, StringComparison.OrdinalIgnoreCase) && !op.IsCompleted)
                {
                    op.IsCompleted = true;
                    _completedWeeklyOpsCount++;

                    if (_storyManager != null && op.ScaledFame > 0)
                    {
                        _storyManager.AddFame(op.ScaledFame);
                    }
                    if (!string.IsNullOrEmpty(op.SelectedExclusiveReward))
                    {
                        _unlockedRewards.Add(op.SelectedExclusiveReward);
                    }

                    OnWeeklyOpCompleted?.Invoke(op);
                    return true;
                }
            }
            return false;
        }

        #endregion

        #region Endgame: Monthly Tax Audit

        public bool IsTaxAuditWarningActive
        {
            get
            {
                var cfg = _data?.EndgameWeeklyCatalog?.MonthlyTaxAudit;
                int cycleDays = cfg != null ? cfg.CycleDays : 28;
                int warnDays = cfg != null ? cfg.WarningDaysBefore : 3;
                return _auditImmunityDaysRemaining <= 0 && _daysSinceLastAudit >= (cycleDays - warnDays);
            }
        }

        public bool IsTaxAuditDue
        {
            get
            {
                var cfg = _data?.EndgameWeeklyCatalog?.MonthlyTaxAudit;
                int cycleDays = cfg != null ? cfg.CycleDays : 28;
                return _auditImmunityDaysRemaining <= 0 && _daysSinceLastAudit >= cycleDays;
            }
        }

        public void AdvanceEndgameDay(int days = 1)
        {
            EnsureInitialized();
            int step = Mathf.Max(1, days);
            var cfg = _data?.EndgameWeeklyCatalog?.MonthlyTaxAudit;
            int cycleDays = cfg != null ? cfg.CycleDays : 28;
            int warnDays = cfg != null ? cfg.WarningDaysBefore : 3;

            for (int i = 0; i < step; i++)
            {
                _endgameDayCounter++;
                if (_frontFreezeDaysRemaining > 0) _frontFreezeDaysRemaining--;
                if (_auditImmunityDaysRemaining > 0)
                {
                    _auditImmunityDaysRemaining--;
                }
                else
                {
                    _daysSinceLastAudit++;
                    int daysUntilAudit = cycleDays - _daysSinceLastAudit;
                    if (daysUntilAudit == warnDays)
                    {
                        OnTaxAuditWarning?.Invoke(daysUntilAudit);
                    }
                }
            }
        }

        public TaxAuditOutcome EvaluateTaxAudit(int ownedFrontBusinesses, float currentAuditRisk, bool minigamePassed, bool survivalMode = false)
        {
            EnsureInitialized();
            var cfg = _data?.EndgameWeeklyCatalog?.MonthlyTaxAudit ?? new MonthlyTaxAuditConfigData();

            float riskMultiplier = survivalMode ? cfg.SurvivalAuditRiskMultiplier : 1f;
            float originReduction = GetOriginPerkFloat("auditRiskReduction", 0f);
            float effectiveRisk = Mathf.Clamp01(currentAuditRisk * riskMultiplier * (1f - originReduction));

            bool meetsFrontMinimum = ownedFrontBusinesses >= cfg.MinFrontBusinessesForLateEmpire || currentAuditRisk <= cfg.MaxSafeAuditRisk;
            bool passed = minigamePassed && effectiveRisk <= cfg.MaxSafeAuditRisk && meetsFrontMinimum;

            _daysSinceLastAudit = 0;

            var outcome = new TaxAuditOutcome
            {
                Passed = passed,
                EffectiveAuditRisk = effectiveRisk,
                SurvivalModeActive = survivalMode
            };

            if (passed)
            {
                _passedAuditsCount++;
                _auditImmunityDaysRemaining = cfg.PassAuditImmunityDays;
                outcome.AuditImmunityDaysGranted = cfg.PassAuditImmunityDays;
                outcome.CleanCashBonusMultiplier = cfg.PassCleanCashBonusMultiplier;
                outcome.FameAwarded = cfg.PassFame;
                _storyManager?.AddFame(cfg.PassFame);
            }
            else
            {
                _failedAuditsCount++;
                _frontFreezeDaysRemaining = cfg.FailFrontFreezeDays;
                outcome.FinePercentOfBank = cfg.FailFinePercentOfBank;
                outcome.EvidenceAdded = cfg.FailEvidenceAdded;
                outcome.FrontFreezeDays = cfg.FailFrontFreezeDays;
            }

            OnTaxAuditEvaluated?.Invoke(outcome);
            return outcome;
        }

        #endregion

        #region Endgame: 84 Achievements Tracker

        public bool UnlockAchievement(string achievementId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(achievementId) || _data == null) return false;
            if (!_data.AchievementsById.TryGetValue(achievementId, out var achievement)) return false;
            if (!_unlockedAchievementIds.Add(achievement.Id)) return false;

            _totalAchievementPoints += achievement.Points;

            for (int i = 0; i < achievement.SetsFlags.Count; i++)
            {
                _storyManager?.SetStoryFlag(achievement.SetsFlags[i], true);
            }

            OnAchievementUnlocked?.Invoke(achievement);
            return true;
        }

        public bool IsAchievementUnlocked(string achievementId)
        {
            return !string.IsNullOrEmpty(achievementId) && _unlockedAchievementIds.Contains(achievementId);
        }

        public List<AchievementData> GetAchievementsByCategory(string category)
        {
            EnsureInitialized();
            var list = new List<AchievementData>();
            if (_data?.EndgameWeeklyCatalog == null) return list;

            for (int i = 0; i < _data.EndgameWeeklyCatalog.Achievements.Count; i++)
            {
                var ach = _data.EndgameWeeklyCatalog.Achievements[i];
                if (string.IsNullOrEmpty(category) || string.Equals(ach.Category, category, StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(ach);
                }
            }
            return list;
        }

        #endregion

        #region Save / Load JSON Serialization

        public string SerializeState()
        {
            var sb = new StringBuilder(2048);
            sb.Append('{');
            StoryJsonWriter.AppendStringField(sb, "version", "5.0.0", first: true);
            StoryJsonWriter.AppendStringField(sb, "activeOriginId", _activeOriginId);
            StoryJsonWriter.AppendStringListField(sb, "activeSideQuestIds", _activeSideQuestIds);
            StoryJsonWriter.AppendStringListField(sb, "completedSideQuestIds", _completedSideQuestIds);
            StoryJsonWriter.AppendStringListField(sb, "completedDoorstepEventIds", _completedDoorstepEventIds);
            StoryJsonWriter.AppendStringListField(sb, "collectedLedgerPageIds", _collectedLedgerPageIds);
            StoryJsonWriter.AppendStringListField(sb, "unlockedRewards", _unlockedRewards);
            StoryJsonWriter.AppendStringListField(sb, "collectedCollectibles", _collectedCollectibles);
            StoryJsonWriter.AppendIntField(sb, "currentWeekNumber", _currentWeekNumber);
            StoryJsonWriter.AppendIntField(sb, "completedWeeklyOpsCount", _completedWeeklyOpsCount);
            StoryJsonWriter.AppendIntField(sb, "endgameDayCounter", _endgameDayCounter);
            StoryJsonWriter.AppendIntField(sb, "daysSinceLastAudit", _daysSinceLastAudit);
            StoryJsonWriter.AppendIntField(sb, "auditImmunityDaysRemaining", _auditImmunityDaysRemaining);
            StoryJsonWriter.AppendIntField(sb, "frontFreezeDaysRemaining", _frontFreezeDaysRemaining);
            StoryJsonWriter.AppendIntField(sb, "passedAuditsCount", _passedAuditsCount);
            StoryJsonWriter.AppendIntField(sb, "failedAuditsCount", _failedAuditsCount);
            StoryJsonWriter.AppendStringListField(sb, "unlockedAchievementIds", _unlockedAchievementIds);
            StoryJsonWriter.AppendIntField(sb, "totalAchievementPoints", _totalAchievementPoints);

            sb.Append(",\"turfByDistrict\":{");
            bool firstTurf = true;
            foreach (var kv in _turfByDistrict)
            {
                if (!firstTurf) sb.Append(',');
                firstTurf = false;
                StoryJsonWriter.AppendEscapedString(sb, kv.Key);
                sb.Append(":{");
                StoryJsonWriter.AppendStringField(sb, "controller", kv.Value.CurrentControllerFactionId, first: true);
                StoryJsonWriter.AppendFloatField(sb, "control", kv.Value.PlayerControlPercent);
                StoryJsonWriter.AppendIntField(sb, "shiftManagers", kv.Value.AssignedShiftManagers);
                StoryJsonWriter.AppendIntField(sb, "guards", kv.Value.AssignedGuards);
                StoryJsonWriter.AppendIntField(sb, "exclusiveContracts", kv.Value.AssignedExclusiveContracts);
                sb.Append('}');
            }
            sb.Append('}');

            sb.Append('}');
            return sb.ToString();
        }

        public bool DeserializeState(string json)
        {
            EnsureInitialized();
            var root = SimpleJson.DeserializeObject(json);
            if (root == null) return false;

            ResetState();

            string originId = SimpleJson.GetString(root, "activeOriginId");
            if (!string.IsNullOrEmpty(originId) && _data != null && _data.OriginsById.TryGetValue(originId, out var origin))
            {
                _activeOriginId = origin.Id;
                _activeOriginPerk = origin.StartingPerk;
            }

            AddAll(_activeSideQuestIds, StoryDataLoaderV5.GetStringList(root, "activeSideQuestIds"));
            AddAll(_completedSideQuestIds, StoryDataLoaderV5.GetStringList(root, "completedSideQuestIds"));
            AddAll(_completedDoorstepEventIds, StoryDataLoaderV5.GetStringList(root, "completedDoorstepEventIds"));
            AddAll(_collectedLedgerPageIds, StoryDataLoaderV5.GetStringList(root, "collectedLedgerPageIds"));
            AddAll(_unlockedRewards, StoryDataLoaderV5.GetStringList(root, "unlockedRewards"));
            AddAll(_collectedCollectibles, StoryDataLoaderV5.GetStringList(root, "collectedCollectibles"));

            foreach (var pageId in _collectedLedgerPageIds)
            {
                _storyManager?.RegisterCollectedLedgerPage(pageId);
            }

            _currentWeekNumber = SimpleJson.GetInt(root, "currentWeekNumber");
            _completedWeeklyOpsCount = SimpleJson.GetInt(root, "completedWeeklyOpsCount");
            _endgameDayCounter = SimpleJson.GetInt(root, "endgameDayCounter");
            _daysSinceLastAudit = SimpleJson.GetInt(root, "daysSinceLastAudit");
            _auditImmunityDaysRemaining = SimpleJson.GetInt(root, "auditImmunityDaysRemaining");
            _frontFreezeDaysRemaining = SimpleJson.GetInt(root, "frontFreezeDaysRemaining");
            _passedAuditsCount = SimpleJson.GetInt(root, "passedAuditsCount");
            _failedAuditsCount = SimpleJson.GetInt(root, "failedAuditsCount");

            AddAll(_unlockedAchievementIds, StoryDataLoaderV5.GetStringList(root, "unlockedAchievementIds"));
            _totalAchievementPoints = SimpleJson.GetInt(root, "totalAchievementPoints");

            var turfDict = StoryDataLoaderV5.GetDict(root, "turfByDistrict");
            if (turfDict != null)
            {
                foreach (var kv in turfDict)
                {
                    if (_turfByDistrict.TryGetValue(kv.Key, out var state) && kv.Value is Dictionary<string, object> d)
                    {
                        state.CurrentControllerFactionId = SimpleJson.GetString(d, "controller", state.CurrentControllerFactionId);
                        state.PlayerControlPercent = Mathf.Clamp(SimpleJson.GetFloat(d, "control", state.PlayerControlPercent), 0f, 100f);
                        state.AssignedShiftManagers = SimpleJson.GetInt(d, "shiftManagers");
                        state.AssignedGuards = SimpleJson.GetInt(d, "guards");
                        state.AssignedExclusiveContracts = SimpleJson.GetInt(d, "exclusiveContracts");
                    }
                }
            }

            if (_currentWeekNumber > 0)
            {
                GenerateWeeklyOps(_currentWeekNumber);
            }

            return true;
        }

        #endregion

        #region Internal Helpers

        private void EnsureInitialized()
        {
            if (!_initialized || _data == null)
            {
                Initialize();
            }
            if (_storyManager == null)
            {
                _storyManager = StoryManagerV5.Instance;
            }
            InitializeTurfStatesIfEmpty();
        }

        private bool ArePrerequisitesMet(List<string> prerequisiteIds)
        {
            if (prerequisiteIds == null || prerequisiteIds.Count == 0) return true;
            for (int i = 0; i < prerequisiteIds.Count; i++)
            {
                if (!_completedSideQuestIds.Contains(prerequisiteIds[i]))
                {
                    return false;
                }
            }
            return true;
        }

        private void ApplySideQuestRewards(QuestRewardData rewards)
        {
            if (rewards == null) return;

            if (_storyManager != null)
            {
                if (rewards.Fame != 0) _storyManager.AddFame(rewards.Fame);
                foreach (var kv in rewards.Trust)
                {
                    _storyManager.ModifyNpcTrust(kv.Key, kv.Value);
                }
                foreach (var kv in rewards.Reputation)
                {
                    _storyManager.ModifyFactionReputation(kv.Key, kv.Value);
                }
            }

            if (!string.IsNullOrEmpty(rewards.UnlockItem))
            {
                _unlockedRewards.Add(rewards.UnlockItem);
            }
            if (!string.IsNullOrEmpty(rewards.CollectibleId))
            {
                _collectedCollectibles.Add(rewards.CollectibleId);
            }
        }

        private static void AddAll(HashSet<string> target, List<string> source)
        {
            if (source == null) return;
            for (int i = 0; i < source.Count; i++)
            {
                if (!string.IsNullOrEmpty(source[i])) target.Add(source[i]);
            }
        }

        #endregion
    }
}
