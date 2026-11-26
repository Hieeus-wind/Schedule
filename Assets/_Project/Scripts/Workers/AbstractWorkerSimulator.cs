using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScheduleI.Workers
{
    public enum WorkerLodTier
    {
        Abstract = 0,
        Physical = 1
    }

    public enum WorkerTaskType
    {
        Idle = 0,
        Grow = 1,
        Trim = 2,
        Mix = 3,
        Pack = 4,
        Deliver = 5,
        Maintain = 6,
        Clean = 7,
        Guard = 8,
        Scout = 9,
        Accounting = 10,
        Supervise = 11,
        Drive = 12,
        Hack = 13,
        Broker = 14
    }

    public enum WorkerHrStatus
    {
        Active = 0,
        SickLeave = 1,
        OnStrike = 2,
        Arrested = 3,
        Suspended = 4,
        Fired = 5
    }

    public enum PayrollMethod
    {
        DepotCashEnvelope = 0,
        BankTransfer = 1
    }

    public enum HrEventType
    {
        SickLeave = 0,
        RaiseDemand = 1,
        Strike = 2,
        Theft = 3,
        Arrested = 4,
        HushMoney = 5
    }

    [Serializable]
    public class WorkerTaskItem
    {
        public string taskId;
        public WorkerTaskType taskType;
        public string recipeId;
        public string machineId;
        public string targetItemId;
        public int targetQuantity = 1;
        public float durationSeconds = 30f;
        public float progress;
        public int completedUnits;
    }

    [Serializable]
    public class WorkerRuntimeState
    {
        public string workerId;
        public string displayName;
        public string roleId;
        public string hiringChannelId;
        public string visualVariantId;
        public string modelId;
        public string workAnimId;

        public float dailyWage = 180f;
        public float unpaidWages;
        public int lastPaidDay = 1;
        public float morale = 80f;
        public float loyalty = 50f;
        public float efficiency = 1f;
        public float trainingXp;
        public bool isShiftManager;

        public WorkerHrStatus hrStatus = WorkerHrStatus.Active;
        public double hrStatusUntilHour;
        public bool hasPendingHrEvent;
        public HrEventType pendingHrEventType;
        public float pendingHrDemandAmount;

        public bool isInformant;
        public bool isSpy;
        public string backgroundCheckLevel = "none";
        public bool backgroundCheckComplete;
        public bool flaggedAsThreat;

        public Vector3 stationPosition;
        public string assignedPropertyId = "default";
        public string assignedMachineId = string.Empty;

        public WorkerLodTier lodTier = WorkerLodTier.Abstract;
        public WorkerTaskType activeTaskType = WorkerTaskType.Grow;
        public float taskProgress;
        public float taskDurationSeconds = 20f;
        public int totalCompletedCycles;
        public int totalProducedUnits;
        public double accumulatedWorkSeconds;

        public List<WorkerTaskItem> taskQueue = new List<WorkerTaskItem>(4);

        [NonSerialized]
        public GameObject physicalAvatar;

        [NonSerialized]
        public int visualVariantIndex;
    }

    /// <summary>
    /// Pure mathematical off-screen/distant production & task progress simulator.
    /// Preserves 100% continuous progress with ZERO GC allocations per tick.
    /// </summary>
    public sealed class AbstractWorkerSimulator
    {
        private const float ShiftManagerAuraBonus = 0.20f;
        private const float MinTaskDurationSeconds = 1f;

        public int LastTickedAbstractCount { get; private set; }
        public int LastCompletedCycles { get; private set; }
        public double TotalSimulatedSeconds { get; private set; }

        /// <summary>
        /// Advances all active Abstract-tier workers in a single zero-allocation pass.
        /// </summary>
        public int TickAll(
            List<WorkerRuntimeState> workers,
            float deltaSeconds,
            float globalSpeedMultiplier = 1f,
            Action<WorkerRuntimeState, int> onCycleCompleted = null)
        {
            LastTickedAbstractCount = 0;
            LastCompletedCycles = 0;

            if (workers == null || deltaSeconds <= 0f || globalSpeedMultiplier <= 0f)
                return 0;

            int count = workers.Count;
            if (count == 0)
                return 0;

            TotalSimulatedSeconds += deltaSeconds;

            for (int i = 0; i < count; i++)
            {
                WorkerRuntimeState w = workers[i];
                if (w == null || w.lodTier != WorkerLodTier.Abstract || w.hrStatus != WorkerHrStatus.Active)
                    continue;

                float auraMultiplier = HasActiveShiftManagerInProperty(workers, count, w.assignedPropertyId)
                    ? (1f + ShiftManagerAuraBonus)
                    : 1f;

                int cycles = AdvanceWorkerMath(w, deltaSeconds, globalSpeedMultiplier * auraMultiplier);
                LastTickedAbstractCount++;

                if (cycles > 0)
                {
                    LastCompletedCycles += cycles;
                    onCycleCompleted?.Invoke(w, cycles);
                }
            }

            return LastTickedAbstractCount;
        }

        /// <summary>
        /// Advances a single worker (Abstract or Physical) using identical deterministic math
        /// so LOD transitions between Physical (< 35m) and Abstract (>= 35m) preserve 100% continuous progress.
        /// </summary>
        public int TickSingle(
            WorkerRuntimeState worker,
            float deltaSeconds,
            float speedMultiplier = 1f,
            Action<WorkerRuntimeState, int> onCycleCompleted = null)
        {
            if (worker == null || deltaSeconds <= 0f || speedMultiplier <= 0f || worker.hrStatus != WorkerHrStatus.Active)
                return 0;

            int cycles = AdvanceWorkerMath(worker, deltaSeconds, speedMultiplier);
            if (cycles > 0)
            {
                onCycleCompleted?.Invoke(worker, cycles);
            }
            return cycles;
        }

        private static int AdvanceWorkerMath(WorkerRuntimeState worker, float deltaSeconds, float speedMultiplier)
        {
            float moraleFactor = 0.5f + (Mathf.Clamp(worker.morale, 0f, 100f) * 0.0075f); // 0.50 .. 1.25
            float effectiveDelta = deltaSeconds * Mathf.Max(0.1f, worker.efficiency) * moraleFactor * speedMultiplier;
            worker.accumulatedWorkSeconds += effectiveDelta;

            int completedCycles = 0;

            if (worker.taskQueue != null && worker.taskQueue.Count > 0)
            {
                WorkerTaskItem current = worker.taskQueue[0];
                if (current != null)
                {
                    worker.activeTaskType = current.taskType;
                    float duration = current.durationSeconds > MinTaskDurationSeconds
                        ? current.durationSeconds
                        : MinTaskDurationSeconds;

                    current.progress += effectiveDelta / duration;
                    while (current.progress >= 1f)
                    {
                        current.progress -= 1f;
                        current.completedUnits++;
                        completedCycles++;
                        worker.totalCompletedCycles++;
                        worker.totalProducedUnits++;

                        if (current.targetQuantity > 0 && current.completedUnits >= current.targetQuantity)
                        {
                            worker.taskQueue.RemoveAt(0);
                            if (worker.taskQueue.Count == 0)
                            {
                                worker.taskProgress = 0f;
                                break;
                            }
                            current = worker.taskQueue[0];
                            if (current == null)
                            {
                                worker.taskProgress = 0f;
                                break;
                            }
                            worker.activeTaskType = current.taskType;
                        }
                    }

                    if (worker.taskQueue.Count > 0 && worker.taskQueue[0] != null)
                    {
                        worker.taskProgress = Mathf.Clamp01(worker.taskQueue[0].progress);
                    }
                    return completedCycles;
                }
            }

            // Default continuous station cycle when no explicit queue item is pending
            float baseDuration = worker.taskDurationSeconds > MinTaskDurationSeconds
                ? worker.taskDurationSeconds
                : 20f;

            worker.taskProgress += effectiveDelta / baseDuration;
            if (worker.taskProgress >= 1f)
            {
                int wholeCycles = (int)worker.taskProgress;
                worker.taskProgress -= wholeCycles;
                worker.totalCompletedCycles += wholeCycles;
                worker.totalProducedUnits += wholeCycles;
                completedCycles = wholeCycles;
            }

            return completedCycles;
        }

        private static bool HasActiveShiftManagerInProperty(List<WorkerRuntimeState> workers, int count, string propertyId)
        {
            if (string.IsNullOrEmpty(propertyId))
                return false;

            for (int i = 0; i < count; i++)
            {
                WorkerRuntimeState candidate = workers[i];
                if (candidate != null &&
                    candidate.isShiftManager &&
                    candidate.hrStatus == WorkerHrStatus.Active &&
                    string.Equals(candidate.assignedPropertyId, propertyId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
