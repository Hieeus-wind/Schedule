using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using ScheduleI.Core;
using ScheduleI.Phone;

namespace ScheduleI.World
{
    public enum EventPhase
    {
        Warning = 0,
        Start = 1,
        Updates = 2,
        EndSummary = 3
    }

    [Serializable]
    public class EventEffectEntry
    {
        public string key;
        public float value;
    }

    [Serializable]
    public class EventUpdateStepDef
    {
        public float offsetHours;
        public string titleKey;
        public string bodyKey;
    }

    [Serializable]
    public class FullWorldEventDef
    {
        public string id;
        public string nameKey;
        public string descKey;
        public string category;
        public string severity;
        public float durationHours = 12f;
        public float cooldownDays = 5f;
        public List<string> affectedDistricts = new List<string>();

        // Phase 1: Warning
        public float warningLeadHours = 4f;
        public string warningTitleKey;
        public string warningBodyKey;
        public string warningNotificationTemplateId;

        // Phase 2: Start
        public string startTitleKey;
        public string startBodyKey;
        public List<EventEffectEntry> startEffects = new List<EventEffectEntry>();

        // Phase 3: Updates
        public List<EventUpdateStepDef> updates = new List<EventUpdateStepDef>();

        // Phase 4: EndSummary
        public string endTitleKey;
        public string endSummaryKey;
        public bool restoreDefaults = true;
    }

    [Serializable]
    public class ActiveWorldEvent
    {
        public string eventId;
        public EventPhase phase;
        public float warningElapsedHours;
        public float activeElapsedHours;
        public int nextUpdateIndex;
        public double startedAtGameHour;
        public bool isCompleted;
    }

    [Serializable]
    public class WorldEventCooldownEntry
    {
        public string eventId;
        public double availableAtGameHour;
    }

    [Serializable]
    public class WorldEventSummaryRecord
    {
        public string eventId;
        public string title;
        public string summary;
        public double completedAtGameHour;
    }

    [Serializable]
    public class WorldEventSaveState
    {
        public List<ActiveWorldEvent> activeEvents = new List<ActiveWorldEvent>();
        public List<WorldEventCooldownEntry> cooldowns = new List<WorldEventCooldownEntry>();
        public List<WorldEventSummaryRecord> history = new List<WorldEventSummaryRecord>();
    }

    /// <summary>
    /// Phase 5.2 Dynamic 4-Phase World Event Manager (EventPhase.Warning -> Start -> Updates -> EndSummary).
    /// Loads all 26+ events from events.json, pushes NotificationService alerts, drives WeatherSystem storms,
    /// exposes IsIndustrialBlackout, IsPoliceCheckpointActive, IsConvoyAmbushActive, and aggregated effect modifiers.
    /// </summary>
    public class WorldEventManager : MonoBehaviour
    {
        public static WorldEventManager Instance { get; private set; }

        [Header("Event Scheduling")]
        public bool autoScheduleEvents = true;
        public float hoursBetweenAutoEvents = 18f;

        public bool IsIndustrialBlackout { get; private set; }
        public bool IsPoliceCheckpointActive { get; private set; }
        public bool IsConvoyAmbushActive { get; private set; }

        public IReadOnlyList<FullWorldEventDef> EventDefinitions => _definitions;
        public IReadOnlyList<ActiveWorldEvent> ActiveEvents => _activeEvents;
        public IReadOnlyList<WorldEventSummaryRecord> EventHistory => _history;

        public event Action<ActiveWorldEvent, EventPhase> OnEventPhaseChanged;
        public event Action<WorldEventSummaryRecord> OnEventEndedWithSummary;
        public event Action<bool> OnIndustrialBlackoutChanged;

        private readonly List<FullWorldEventDef> _definitions = new List<FullWorldEventDef>(32);
        private readonly Dictionary<string, FullWorldEventDef> _defsById =
            new Dictionary<string, FullWorldEventDef>(StringComparer.Ordinal);
        private readonly List<ActiveWorldEvent> _activeEvents = new List<ActiveWorldEvent>(8);
        private readonly Dictionary<string, double> _cooldownUntilGameHour =
            new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly Dictionary<string, float> _activeEffects =
            new Dictionary<string, float>(StringComparer.Ordinal);
        private readonly List<WorldEventSummaryRecord> _history = new List<WorldEventSummaryRecord>(32);

        private double _lastClockGameHours = -1d;
        private float _autoScheduleAccumulator;
        private int _scheduleCursor;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            LoadEventDefinitions();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Start()
        {
            if (WorldClock.Instance != null)
            {
                _lastClockGameHours = WorldClock.Instance.TotalGameHours;
            }
        }

        private void Update()
        {
            if (WorldClock.Instance == null || WorldClock.Instance.isPaused)
                return;

            double now = WorldClock.Instance.TotalGameHours;
            if (_lastClockGameHours < 0d)
            {
                _lastClockGameHours = now;
                return;
            }

            float deltaHours = (float)(now - _lastClockGameHours);
            if (deltaHours > 0f)
            {
                _lastClockGameHours = now;
                AdvanceEvents(deltaHours);
            }
        }

        public void LoadEventDefinitions()
        {
            _definitions.Clear();
            _defsById.Clear();

            string json = ReadEventsJson();
            if (string.IsNullOrEmpty(json))
            {
                Debug.LogWarning("[WorldEventManager] Could not find events.json.");
                return;
            }

            var root = SimpleJson.DeserializeObject(json);
            if (root == null || !root.TryGetValue("events", out var eventsObj) || !(eventsObj is List<object> eventsList))
                return;

            for (int i = 0; i < eventsList.Count; i++)
            {
                if (!(eventsList[i] is Dictionary<string, object> dict)) continue;

                var def = new FullWorldEventDef
                {
                    id = SimpleJson.GetString(dict, "id"),
                    nameKey = SimpleJson.GetString(dict, "nameKey"),
                    descKey = SimpleJson.GetString(dict, "descKey"),
                    category = SimpleJson.GetString(dict, "category", "general"),
                    severity = SimpleJson.GetString(dict, "severity", "normal"),
                    durationHours = Mathf.Max(1f, SimpleJson.GetFloat(dict, "durationHours", 12f)),
                    cooldownDays = Mathf.Max(0f, SimpleJson.GetFloat(dict, "cooldownDays", 5f))
                };

                if (string.IsNullOrEmpty(def.id)) continue;

                if (dict.TryGetValue("affectedDistricts", out var distObj) && distObj is List<object> distList)
                {
                    for (int d = 0; d < distList.Count; d++)
                    {
                        if (distList[d] != null)
                            def.affectedDistricts.Add(distList[d].ToString());
                    }
                }

                if (dict.TryGetValue("warning", out var warnObj) && warnObj is Dictionary<string, object> warn)
                {
                    def.warningLeadHours = Mathf.Max(0.25f, SimpleJson.GetFloat(warn, "leadHours", 4f));
                    def.warningTitleKey = SimpleJson.GetString(warn, "titleKey", def.nameKey);
                    def.warningBodyKey = SimpleJson.GetString(warn, "bodyKey", def.descKey);
                    def.warningNotificationTemplateId = SimpleJson.GetString(warn, "notificationTemplateId", "tpl_world_event_warning");
                }

                if (dict.TryGetValue("start", out var startObj) && startObj is Dictionary<string, object> start)
                {
                    def.startTitleKey = SimpleJson.GetString(start, "titleKey", def.nameKey);
                    def.startBodyKey = SimpleJson.GetString(start, "bodyKey", def.descKey);

                    if (start.TryGetValue("effects", out var effObj) && effObj is Dictionary<string, object> eff)
                    {
                        foreach (var kv in eff)
                        {
                            def.startEffects.Add(new EventEffectEntry
                            {
                                key = kv.Key,
                                value = SimpleJson.GetFloat(eff, kv.Key, 1f)
                            });
                        }
                    }
                }

                if (dict.TryGetValue("updates", out var updObj) && updObj is List<object> updList)
                {
                    for (int u = 0; u < updList.Count; u++)
                    {
                        if (!(updList[u] is Dictionary<string, object> upd)) continue;
                        def.updates.Add(new EventUpdateStepDef
                        {
                            offsetHours = SimpleJson.GetFloat(upd, "offsetHours", 4f),
                            titleKey = SimpleJson.GetString(upd, "titleKey"),
                            bodyKey = SimpleJson.GetString(upd, "bodyKey")
                        });
                    }
                    def.updates.Sort((a, b) => a.offsetHours.CompareTo(b.offsetHours));
                }

                if (dict.TryGetValue("end", out var endObj) && endObj is Dictionary<string, object> end)
                {
                    def.endTitleKey = SimpleJson.GetString(end, "titleKey", def.nameKey);
                    def.endSummaryKey = SimpleJson.GetString(end, "summaryKey", def.descKey);
                    if (end.TryGetValue("cleanupEffects", out var clObj) && clObj is Dictionary<string, object> cl)
                    {
                        def.restoreDefaults = SimpleJson.GetBool(cl, "restoreDefaults", true);
                    }
                }

                _definitions.Add(def);
                _defsById[def.id] = def;
            }
        }

        public FullWorldEventDef GetEventDef(string eventId)
        {
            if (string.IsNullOrEmpty(eventId)) return null;
            return _defsById.TryGetValue(eventId, out var def) ? def : null;
        }

        public bool IsEventActive(string eventId)
        {
            for (int i = 0; i < _activeEvents.Count; i++)
            {
                if (_activeEvents[i] != null && !_activeEvents[i].isCompleted &&
                    string.Equals(_activeEvents[i].eventId, eventId, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        public ActiveWorldEvent GetActiveEvent(string eventId)
        {
            for (int i = 0; i < _activeEvents.Count; i++)
            {
                if (_activeEvents[i] != null &&
                    string.Equals(_activeEvents[i].eventId, eventId, StringComparison.Ordinal))
                {
                    return _activeEvents[i];
                }
            }
            return null;
        }

        public float GetEffectValue(string effectKey, float defaultValue = 1f)
        {
            if (!string.IsNullOrEmpty(effectKey) && _activeEffects.TryGetValue(effectKey, out float val))
                return val;
            return defaultValue;
        }

        /// <summary>
        /// Triggers a world event starting in Phase 1 (Warning) by default, or immediately in Phase 2 (Start).
        /// </summary>
        public ActiveWorldEvent TriggerEvent(string eventId, bool startInWarningPhase = true, bool ignoreCooldown = false)
        {
            if (!_defsById.TryGetValue(eventId, out var def))
                return null;

            if (IsEventActive(eventId))
                return GetActiveEvent(eventId);

            double nowHour = WorldClock.Instance != null ? WorldClock.Instance.TotalGameHours : 8d;
            if (!ignoreCooldown && _cooldownUntilGameHour.TryGetValue(eventId, out double readyHour) && nowHour < readyHour)
                return null;

            var active = new ActiveWorldEvent
            {
                eventId = def.id,
                phase = startInWarningPhase ? EventPhase.Warning : EventPhase.Start,
                warningElapsedHours = 0f,
                activeElapsedHours = 0f,
                nextUpdateIndex = 0,
                startedAtGameHour = nowHour,
                isCompleted = false
            };

            _activeEvents.Add(active);

            if (startInWarningPhase)
            {
                EnterWarningPhase(active, def);
            }
            else
            {
                EnterStartPhase(active, def);
            }

            return active;
        }

        /// <summary>
        /// Advances all active world events by deltaGameHours across all 4 phases:
        /// Warning -> Start -> Updates -> EndSummary.
        /// </summary>
        public void AdvanceEvents(float deltaGameHours)
        {
            if (deltaGameHours <= 0f) return;

            for (int i = _activeEvents.Count - 1; i >= 0; i--)
            {
                var evt = _activeEvents[i];
                if (evt == null || evt.isCompleted)
                {
                    _activeEvents.RemoveAt(i);
                    continue;
                }

                if (!_defsById.TryGetValue(evt.eventId, out var def))
                {
                    _activeEvents.RemoveAt(i);
                    continue;
                }

                if (evt.phase == EventPhase.Warning)
                {
                    evt.warningElapsedHours += deltaGameHours;
                    if (evt.warningElapsedHours >= def.warningLeadHours)
                    {
                        float overflow = evt.warningElapsedHours - def.warningLeadHours;
                        EnterStartPhase(evt, def);
                        if (overflow > 0f)
                        {
                            AdvanceRunningEvent(evt, def, overflow);
                        }
                    }
                }
                else if (evt.phase == EventPhase.Start || evt.phase == EventPhase.Updates)
                {
                    AdvanceRunningEvent(evt, def, deltaGameHours);
                }

                if (evt.isCompleted)
                {
                    _activeEvents.RemoveAt(i);
                }
            }

            if (autoScheduleEvents && _definitions.Count > 0 && _activeEvents.Count < 2)
            {
                _autoScheduleAccumulator += deltaGameHours;
                if (_autoScheduleAccumulator >= hoursBetweenAutoEvents)
                {
                    _autoScheduleAccumulator = 0f;
                    TryAutoScheduleNextEvent();
                }
            }
        }

        /// <summary>
        /// Deterministically steps an active event into its next phase (Warning -> Start -> Updates -> EndSummary).
        /// </summary>
        public bool ForceAdvanceEventPhase(string eventId)
        {
            var evt = GetActiveEvent(eventId);
            if (evt == null || !_defsById.TryGetValue(evt.eventId, out var def))
                return false;

            switch (evt.phase)
            {
                case EventPhase.Warning:
                    EnterStartPhase(evt, def);
                    return true;
                case EventPhase.Start:
                    if (def.updates != null && def.updates.Count > 0)
                    {
                        evt.nextUpdateIndex = 1;
                        EnterUpdatePhase(evt, def, def.updates[0]);
                    }
                    else
                    {
                        EnterEndSummaryPhase(evt, def);
                        _activeEvents.Remove(evt);
                    }
                    return true;
                case EventPhase.Updates:
                    if (def.updates != null && evt.nextUpdateIndex < def.updates.Count)
                    {
                        var upd = def.updates[evt.nextUpdateIndex];
                        evt.nextUpdateIndex++;
                        EnterUpdatePhase(evt, def, upd);
                    }
                    else
                    {
                        EnterEndSummaryPhase(evt, def);
                        _activeEvents.Remove(evt);
                    }
                    return true;
                default:
                    return false;
            }
        }

        // ======================== 4 PHASE TRANSITIONS ========================

        private void AdvanceRunningEvent(ActiveWorldEvent evt, FullWorldEventDef def, float deltaHours)
        {
            evt.activeElapsedHours += deltaHours;

            // Phase 3: Updates
            if (def.updates != null)
            {
                while (evt.nextUpdateIndex < def.updates.Count &&
                       evt.activeElapsedHours >= def.updates[evt.nextUpdateIndex].offsetHours)
                {
                    var upd = def.updates[evt.nextUpdateIndex];
                    evt.nextUpdateIndex++;
                    EnterUpdatePhase(evt, def, upd);
                }
            }

            // Phase 4: EndSummary
            if (evt.activeElapsedHours >= def.durationHours)
            {
                EnterEndSummaryPhase(evt, def);
            }
        }

        private void EnterWarningPhase(ActiveWorldEvent evt, FullWorldEventDef def)
        {
            evt.phase = EventPhase.Warning;
            PushEventNotification(
                def,
                "warning",
                ResolveLoc(def.warningTitleKey, $"Warning: {def.id}"),
                ResolveLoc(def.warningBodyKey, $"Incoming world event in {def.warningLeadHours:F0}h."),
                MapSeverityToPriority(def.severity, isWarning: true));

            OnEventPhaseChanged?.Invoke(evt, EventPhase.Warning);
        }

        private void EnterStartPhase(ActiveWorldEvent evt, FullWorldEventDef def)
        {
            evt.phase = EventPhase.Start;
            RebuildActiveWorldModifiers();

            // Trigger WeatherSystem for weather events
            ApplyWeatherForEvent(def);

            PushEventNotification(
                def,
                "start",
                ResolveLoc(def.startTitleKey, $"Event Started: {def.id}"),
                ResolveLoc(def.startBodyKey, $"World event {def.id} is now active."),
                MapSeverityToPriority(def.severity, isWarning: false));

            OnEventPhaseChanged?.Invoke(evt, EventPhase.Start);
        }

        private void EnterUpdatePhase(ActiveWorldEvent evt, FullWorldEventDef def, EventUpdateStepDef upd)
        {
            evt.phase = EventPhase.Updates;
            PushEventNotification(
                def,
                $"update_{evt.nextUpdateIndex}",
                ResolveLoc(upd.titleKey, $"Update: {def.id}"),
                ResolveLoc(upd.bodyKey, $"Ongoing developments for {def.id}."),
                NotificationPriority.High);

            OnEventPhaseChanged?.Invoke(evt, EventPhase.Updates);
        }

        private void EnterEndSummaryPhase(ActiveWorldEvent evt, FullWorldEventDef def)
        {
            evt.phase = EventPhase.EndSummary;
            evt.isCompleted = true;

            double nowHour = WorldClock.Instance != null ? WorldClock.Instance.TotalGameHours : evt.startedAtGameHour + def.durationHours;
            _cooldownUntilGameHour[def.id] = nowHour + (def.cooldownDays * 24d);

            string title = ResolveLoc(def.endTitleKey, $"Event Ended: {def.id}");
            string summary = ResolveLoc(def.endSummaryKey, $"World event {def.id} concluded and city systems restored.");

            var record = new WorldEventSummaryRecord
            {
                eventId = def.id,
                title = title,
                summary = summary,
                completedAtGameHour = nowHour
            };
            _history.Add(record);

            RebuildActiveWorldModifiers();

            if (def.category == "weather" && WeatherSystem.Instance != null && !HasAnyActiveWeatherEvent())
            {
                WeatherSystem.Instance.ClearWeatherOverride();
            }

            PushEventNotification(def, "end", title, summary, NotificationPriority.Normal);
            OnEventPhaseChanged?.Invoke(evt, EventPhase.EndSummary);
            OnEventEndedWithSummary?.Invoke(record);
        }

        private void RebuildActiveWorldModifiers()
        {
            bool prevBlackout = IsIndustrialBlackout;
            _activeEffects.Clear();
            bool blackout = false;
            bool checkpoints = false;
            bool ambush = false;

            for (int i = 0; i < _activeEvents.Count; i++)
            {
                var evt = _activeEvents[i];
                if (evt == null || evt.isCompleted) continue;
                if (evt.phase != EventPhase.Start && evt.phase != EventPhase.Updates) continue;
                if (!_defsById.TryGetValue(evt.eventId, out var def)) continue;

                for (int e = 0; e < def.startEffects.Count; e++)
                {
                    var eff = def.startEffects[e];
                    _activeEffects[eff.key] = eff.value;
                    if (eff.key == "powerGrid" && eff.value < 0f && AffectsDistrict(def, "industrial_east"))
                    {
                        blackout = true;
                    }
                }

                if (def.id == "evt_storm_blackout")
                    blackout = true;
                if (def.id == "evt_police_raid_sweep" || def.id == "evt_counterfeit_crackdown")
                    checkpoints = true;
                if (def.id == "evt_convoy_ambush")
                    ambush = true;
            }

            IsIndustrialBlackout = blackout;
            IsPoliceCheckpointActive = checkpoints;
            IsConvoyAmbushActive = ambush;

            if (prevBlackout != IsIndustrialBlackout)
            {
                OnIndustrialBlackoutChanged?.Invoke(IsIndustrialBlackout);
            }
        }

        private void ApplyWeatherForEvent(FullWorldEventDef def)
        {
            if (WeatherSystem.Instance == null || def == null) return;

            if (def.id == "evt_storm_blackout")
            {
                WeatherSystem.Instance.ForceWeatherImmediate(WeatherType.Storm, fromWorldEvent: true);
            }
            else if (def.id == "evt_sewer_flash_flood")
            {
                WeatherSystem.Instance.SetWeather(WeatherType.Rain, fromWorldEvent: true);
            }
            else if (def.id == "evt_dense_harbor_fog")
            {
                WeatherSystem.Instance.SetWeather(WeatherType.Fog, fromWorldEvent: true);
            }
        }

        private bool HasAnyActiveWeatherEvent()
        {
            for (int i = 0; i < _activeEvents.Count; i++)
            {
                var evt = _activeEvents[i];
                if (evt != null && !evt.isCompleted &&
                    (evt.phase == EventPhase.Start || evt.phase == EventPhase.Updates) &&
                    _defsById.TryGetValue(evt.eventId, out var def) &&
                    def.category == "weather")
                {
                    return true;
                }
            }
            return false;
        }

        private void TryAutoScheduleNextEvent()
        {
            int count = _definitions.Count;
            for (int i = 0; i < count; i++)
            {
                int idx = (_scheduleCursor + i) % count;
                var candidate = _definitions[idx];
                if (TriggerEvent(candidate.id, startInWarningPhase: true) != null)
                {
                    _scheduleCursor = (idx + 1) % count;
                    return;
                }
            }
        }

        // ======================== SAVE / LOAD ========================

        public WorldEventSaveState ExportSaveData()
        {
            var save = new WorldEventSaveState();
            for (int i = 0; i < _activeEvents.Count; i++)
            {
                if (_activeEvents[i] != null && !_activeEvents[i].isCompleted)
                    save.activeEvents.Add(_activeEvents[i]);
            }
            foreach (var kv in _cooldownUntilGameHour)
            {
                save.cooldowns.Add(new WorldEventCooldownEntry
                {
                    eventId = kv.Key,
                    availableAtGameHour = kv.Value
                });
            }
            for (int i = 0; i < _history.Count; i++)
            {
                if (_history[i] != null)
                    save.history.Add(_history[i]);
            }
            return save;
        }

        public void ImportSaveData(WorldEventSaveState state)
        {
            _activeEvents.Clear();
            _cooldownUntilGameHour.Clear();
            _history.Clear();

            if (state != null)
            {
                if (state.activeEvents != null)
                    _activeEvents.AddRange(state.activeEvents);

                if (state.cooldowns != null)
                {
                    for (int i = 0; i < state.cooldowns.Count; i++)
                    {
                        var c = state.cooldowns[i];
                        if (c != null && !string.IsNullOrEmpty(c.eventId))
                            _cooldownUntilGameHour[c.eventId] = c.availableAtGameHour;
                    }
                }

                if (state.history != null)
                    _history.AddRange(state.history);
            }

            RebuildActiveWorldModifiers();
        }

        // ======================== UTILITIES ========================

        private static bool AffectsDistrict(FullWorldEventDef def, string districtId)
        {
            if (def == null || def.affectedDistricts == null) return false;
            for (int i = 0; i < def.affectedDistricts.Count; i++)
            {
                string d = def.affectedDistricts[i];
                if (string.Equals(d, "all", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(d, districtId, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static NotificationPriority MapSeverityToPriority(string severity, bool isWarning)
        {
            if (string.Equals(severity, "emergency", StringComparison.OrdinalIgnoreCase))
                return NotificationPriority.Emergency;
            if (string.Equals(severity, "high", StringComparison.OrdinalIgnoreCase))
                return isWarning ? NotificationPriority.High : NotificationPriority.Emergency;
            if (string.Equals(severity, "low", StringComparison.OrdinalIgnoreCase))
                return NotificationPriority.Low;
            return NotificationPriority.High;
        }

        private static void PushEventNotification(
            FullWorldEventDef def,
            string phaseTag,
            string title,
            string body,
            NotificationPriority priority)
        {
            NotificationService.Instance?.PushNotification(
                "ch_world_events",
                $"world_evt_{def.id}_{phaseTag}",
                title,
                body,
                priority,
                requiresSignal: false,
                targetAppId: "app_news");
        }

        private static string ResolveLoc(string key, string fallback)
        {
            if (string.IsNullOrEmpty(key)) return fallback;
            string resolved = LocalizationManager.GetText(key);
            return string.IsNullOrEmpty(resolved) || resolved == key ? fallback : resolved;
        }

        // Editor: Assets/_Project/Data; player: StreamingAssets/Data (copied by the pre-build step); then Resources/Data.
        private static string ReadEventsJson()
        {
            return ScheduleIDataLocator.ReadDataText("events.json");
        }
    }
}
