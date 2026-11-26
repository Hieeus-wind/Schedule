using System;
using UnityEngine;

namespace ScheduleI.Core
{
    /// <summary>
    /// Real-time day/night clock driving NPC schedules, shop restocks, depot hold timers, and lighting.
    /// </summary>
    public class WorldClock : MonoBehaviour
    {
        public static WorldClock Instance { get; private set; }

        [Header("Clock Settings")]
        [Tooltip("Real-world seconds per 1 in-game hour (default 60s = 24 min full day).")]
        public float secondsPerGameHour = 60f;
        public int startDay = 1;
        [Range(0f, 24f)]
        public float startHour = 8f;
        public bool isPaused = false;

        [Header("Day / Night Thresholds")]
        public float nightStartHour = 20f;
        public float nightEndHour = 6f;

        public int CurrentDay { get; private set; }
        public float CurrentHour { get; private set; }
        public int CurrentHourInt => Mathf.FloorToInt(CurrentHour) % 24;
        public int CurrentMinuteInt => Mathf.FloorToInt((CurrentHour - Mathf.Floor(CurrentHour)) * 60f) % 60;
        public bool IsNight => CurrentHour >= nightStartHour || CurrentHour < nightEndHour;

        /// <summary>Total elapsed game hours since Day 1 00:00.</summary>
        public double TotalGameHours => ((CurrentDay - 1) * 24.0) + CurrentHour;

        public event Action<int> OnHourChanged;
        public event Action<int> OnDayChanged;

        private int _lastBroadcastHour = -1;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            CurrentDay = Mathf.Max(1, startDay);
            CurrentHour = Mathf.Repeat(startHour, 24f);
            _lastBroadcastHour = CurrentHourInt;
        }

        private void Update()
        {
            if (isPaused || secondsPerGameHour <= 0.001f) return;

            float deltaHours = Time.deltaTime / secondsPerGameHour;
            AdvanceHours(deltaHours);
        }

        public void AdvanceHours(float hours)
        {
            if (hours <= 0f) return;

            CurrentHour += hours;
            while (CurrentHour >= 24f)
            {
                CurrentHour -= 24f;
                CurrentDay++;
                OnDayChanged?.Invoke(CurrentDay);
            }

            int hourInt = CurrentHourInt;
            if (hourInt != _lastBroadcastHour)
            {
                _lastBroadcastHour = hourInt;
                OnHourChanged?.Invoke(hourInt);
            }
        }

        public void SetTime(int day, float hour)
        {
            int prevDay = CurrentDay;
            CurrentDay = Mathf.Max(1, day);
            CurrentHour = Mathf.Repeat(hour, 24f);
            _lastBroadcastHour = CurrentHourInt;

            if (CurrentDay != prevDay)
                OnDayChanged?.Invoke(CurrentDay);
            OnHourChanged?.Invoke(_lastBroadcastHour);
        }

        public string GetFormattedTime()
        {
            return $"{CurrentHourInt:00}:{CurrentMinuteInt:00}";
        }

        public string GetFormattedDayTime()
        {
            return $"Day {CurrentDay} {GetFormattedTime()}";
        }

        /// <summary>
        /// Checks whether CurrentHour falls within a [startHour, endHour) range, supporting overnight wrap-around (e.g. 22 -> 5).
        /// </summary>
        public bool IsHourInRange(float rangeStart, float rangeEnd)
        {
            if (Mathf.Approximately(rangeStart, rangeEnd)) return true;
            if (rangeStart < rangeEnd)
                return CurrentHour >= rangeStart && CurrentHour < rangeEnd;
            return CurrentHour >= rangeStart || CurrentHour < rangeEnd;
        }
    }
}
