using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.Housing
{
    public enum NpcScheduleState
    {
        Unknown = 0,
        Sleep = 1,
        Home = 2,
        Work = 3,
        Hangout = 4
    }

    /// <summary>
    /// Reads npc_houses_schedules.json & special_npcs.json via GameDataRegistry,
    /// tracks every NPC's 24h state (Sleep, Home, Work, Hangout) synced with WorldClock,
    /// and automatically toggles Window_Glow_Mesh emission on every NPCHomeDoor at night when home.
    /// </summary>
    public class NPCScheduleSystem : MonoBehaviour
    {
        public static NPCScheduleSystem Instance { get; private set; }

        [Header("Debug / Override")]
        public bool autoSyncWithWorldClock = true;

        private readonly Dictionary<string, NpcScheduleState> _currentStates = new Dictionary<string, NpcScheduleState>(StringComparer.OrdinalIgnoreCase);
        private readonly List<NPCHomeDoor> _registeredDoors = new List<NPCHomeDoor>();
        private readonly HashSet<string> _knownSchedules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _knownPasswords = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public event Action<string, NpcScheduleState> OnNpcStateChanged;
        public event Action<string> OnScheduleDiscovered;
        public event Action<string, string> OnPasswordLearned;

        public IReadOnlyList<NPCHomeDoor> RegisteredDoors => _registeredDoors;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            if (GameDataRegistry.Instance != null && !GameDataRegistry.Instance.IsLoaded)
                GameDataRegistry.Instance.LoadAllData();

            if (autoSyncWithWorldClock && WorldClock.Instance != null)
            {
                WorldClock.Instance.OnHourChanged += HandleHourChanged;
            }

            RefreshAllSchedules();
        }

        private void OnDestroy()
        {
            if (WorldClock.Instance != null)
                WorldClock.Instance.OnHourChanged -= HandleHourChanged;
        }

        public void RegisterDoor(NPCHomeDoor door)
        {
            if (door == null) return;
            if (!_registeredDoors.Contains(door))
                _registeredDoors.Add(door);
            UpdateDoorWindowGlow(door);
        }

        public void UnregisterDoor(NPCHomeDoor door)
        {
            if (door == null) return;
            _registeredDoors.Remove(door);
        }

        private void HandleHourChanged(int newHour)
        {
            RefreshAllSchedules();
        }

        public void RefreshAllSchedules()
        {
            var reg = GameDataRegistry.Instance;
            if (reg == null || reg.NpcHousesData == null) return;

            float currentHour = WorldClock.Instance != null ? WorldClock.Instance.CurrentHour : 14f;

            foreach (var house in reg.NpcHousesData.houses)
            {
                if (house == null || string.IsNullOrEmpty(house.ownerNpcId)) continue;
                var newState = EvaluateHouseStateAtHour(house, currentHour);

                if (!_currentStates.TryGetValue(house.ownerNpcId, out var prev) || prev != newState)
                {
                    _currentStates[house.ownerNpcId] = newState;
                    OnNpcStateChanged?.Invoke(house.ownerNpcId, newState);
                }
            }

            for (int i = _registeredDoors.Count - 1; i >= 0; i--)
            {
                if (_registeredDoors[i] == null)
                {
                    _registeredDoors.RemoveAt(i);
                    continue;
                }
                UpdateDoorWindowGlow(_registeredDoors[i]);
            }
        }

        public NpcScheduleState GetCurrentState(string npcId)
        {
            if (string.IsNullOrEmpty(npcId)) return NpcScheduleState.Home;

            if (_currentStates.TryGetValue(npcId, out var state))
                return state;

            var reg = GameDataRegistry.Instance;
            if (reg != null)
            {
                var house = reg.GetHouseByNpc(npcId);
                if (house != null)
                {
                    float hour = WorldClock.Instance != null ? WorldClock.Instance.CurrentHour : 14f;
                    state = EvaluateHouseStateAtHour(house, hour);
                    _currentStates[npcId] = state;
                    return state;
                }
            }
            return NpcScheduleState.Home;
        }

        public bool IsNpcAtDoorAvailable(string npcId, bool isBlackMarketOrFaction)
        {
            var state = GetCurrentState(npcId);
            if (state == NpcScheduleState.Home) return true;
            // Black Market / Faction bosses work at their HQ/backdoor during Work hours
            if (isBlackMarketOrFaction && state == NpcScheduleState.Work) return true;
            return false;
        }

        public bool IsNpcSleeping(string npcId)
        {
            return GetCurrentState(npcId) == NpcScheduleState.Sleep;
        }

        public bool IsLateNight()
        {
            var reg = GameDataRegistry.Instance;
            int start = 23;
            int end = 6;
            if (reg != null && reg.NpcHousesData != null && reg.NpcHousesData.knockRules != null)
            {
                start = reg.NpcHousesData.knockRules.lateNightStartHour;
                end = reg.NpcHousesData.knockRules.lateNightEndHour;
            }
            if (WorldClock.Instance != null)
                return WorldClock.Instance.IsHourInRange(start, end);
            return false;
        }

        public KnockRulesDef GetKnockRules()
        {
            var reg = GameDataRegistry.Instance;
            if (reg != null && reg.NpcHousesData != null && reg.NpcHousesData.knockRules != null)
                return reg.NpcHousesData.knockRules;

            return new KnockRulesDef
            {
                lateNightStartHour = 23,
                lateNightEndHour = 6,
                spamKnockThreshold = 3,
                spamKnockWindowSeconds = 12f,
                lateNightHeatPenalty = 8f,
                spamKnockTrustPenalty = -5
            };
        }

        public void UpdateDoorWindowGlow(NPCHomeDoor door)
        {
            if (door == null) return;
            bool shouldGlow = ShouldWindowGlow(door.doorId, door.ownerNpcId);
            door.SetWindowGlow(shouldGlow);
        }

        public bool ShouldWindowGlow(string doorId, string npcId)
        {
            var reg = GameDataRegistry.Instance;
            NpcHouseDef house = null;
            if (reg != null)
            {
                if (!string.IsNullOrEmpty(doorId)) house = reg.GetHouseByDoor(doorId);
                if (house == null && !string.IsNullOrEmpty(npcId)) house = reg.GetHouseByNpc(npcId);
            }

            float hour = WorldClock.Instance != null ? WorldClock.Instance.CurrentHour : 14f;
            bool isNight = WorldClock.Instance != null ? WorldClock.Instance.IsNight : (hour >= 18f || hour < 6f);

            string targetNpc = !string.IsNullOrEmpty(npcId) ? npcId : house?.ownerNpcId;
            var state = GetCurrentState(targetNpc);

            // Only glow at night (or during configured windowLightHours) when NPC is home (or working inside HQ)
            bool npcInsideAwake = state == NpcScheduleState.Home || (house != null && house.hasPeephole && state == NpcScheduleState.Work);
            if (!npcInsideAwake) return false;

            if (house != null && house.windowLightHours != null && (house.windowLightHours.startHour != 0 || house.windowLightHours.endHour != 0))
            {
                if (WorldClock.Instance != null)
                    return WorldClock.Instance.IsHourInRange(house.windowLightHours.startHour, house.windowLightHours.endHour);
                return IsHourInRangeLocal(hour, house.windowLightHours.startHour, house.windowLightHours.endHour);
            }

            return isNight;
        }

        // ======================== CONTACTS SCHEDULE & PASSWORDS ========================

        public void DiscoverSchedule(string npcId)
        {
            if (string.IsNullOrEmpty(npcId)) return;
            if (_knownSchedules.Add(npcId))
                OnScheduleDiscovered?.Invoke(npcId);
        }

        public bool IsScheduleKnown(string npcId)
        {
            return !string.IsNullOrEmpty(npcId) && _knownSchedules.Contains(npcId);
        }

        public string GetScheduleHint(string npcId)
        {
            var reg = GameDataRegistry.Instance;
            var house = reg != null ? reg.GetHouseByNpc(npcId) : null;
            if (house == null || house.schedule == null || house.schedule.Count == 0)
                return "Chưa rõ giờ ở nhà.";

            var homeRanges = new List<string>();
            foreach (var slot in house.schedule)
            {
                if (string.Equals(slot.state, "Home", StringComparison.OrdinalIgnoreCase) ||
                    (house.hasPeephole && string.Equals(slot.state, "Work", StringComparison.OrdinalIgnoreCase)))
                {
                    homeRanges.Add($"{slot.startHour:00}:00–{slot.endHour:00}:00");
                }
            }
            return homeRanges.Count > 0
                ? $"Lịch ở nhà: {string.Join(", ", homeRanges)}"
                : "Hiếm khi có mặt tại nhà.";
        }

        public string GetWeeklyPassword(string npcId)
        {
            var reg = GameDataRegistry.Instance;
            var npc = reg != null ? reg.GetSpecialNpc(npcId) : null;
            if (npc == null || npc.weeklyPasswordPool == null || npc.weeklyPasswordPool.Count == 0)
                return "IRON-LOTUS";

            int day = WorldClock.Instance != null ? WorldClock.Instance.CurrentDay : 1;
            int weekIndex = Mathf.Max(0, (day - 1) / 7);
            return npc.weeklyPasswordPool[weekIndex % npc.weeklyPasswordPool.Count];
        }

        public void LearnPassword(string npcId, string password = null)
        {
            if (string.IsNullOrEmpty(npcId)) return;
            string pwd = string.IsNullOrEmpty(password) ? GetWeeklyPassword(npcId) : password;
            _knownPasswords[npcId] = pwd;
            OnPasswordLearned?.Invoke(npcId, pwd);
        }

        public bool TryGetLearnedPassword(string npcId, out string password)
        {
            password = null;
            if (string.IsNullOrEmpty(npcId)) return false;
            return _knownPasswords.TryGetValue(npcId, out password);
        }

        // ======================== HELPERS ========================

        private NpcScheduleState EvaluateHouseStateAtHour(NpcHouseDef house, float hour)
        {
            if (house == null || house.schedule == null) return NpcScheduleState.Home;

            foreach (var slot in house.schedule)
            {
                if (IsHourInRangeLocal(hour, slot.startHour, slot.endHour))
                    return ParseState(slot.state);
            }
            return NpcScheduleState.Home;
        }

        private static bool IsHourInRangeLocal(float hour, int startHour, int endHour)
        {
            float h = ((hour % 24f) + 24f) % 24f;
            if (startHour == endHour) return true;
            if (startHour < endHour)
                return h >= startHour && h < endHour;
            return h >= startHour || h < endHour;
        }

        private static NpcScheduleState ParseState(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return NpcScheduleState.Home;
            if (raw.Equals("Sleep", StringComparison.OrdinalIgnoreCase)) return NpcScheduleState.Sleep;
            if (raw.Equals("Home", StringComparison.OrdinalIgnoreCase)) return NpcScheduleState.Home;
            if (raw.Equals("Work", StringComparison.OrdinalIgnoreCase)) return NpcScheduleState.Work;
            if (raw.Equals("Hangout", StringComparison.OrdinalIgnoreCase) || raw.Equals("Out", StringComparison.OrdinalIgnoreCase) || raw.Equals("Away", StringComparison.OrdinalIgnoreCase))
                return NpcScheduleState.Hangout;
            return NpcScheduleState.Home;
        }
    }
}
