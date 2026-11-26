using System;
using System.Collections.Generic;
using ScheduleI.Core;
using UnityEngine;

namespace ScheduleI.V5.Minigames
{
    public enum MachineStateV5
    {
        Idle = 0,
        Loaded = 1,
        Running = 2,
        Done = 3,
        Collected = 4
    }

    public enum MachineFaultV5
    {
        None = 0,
        NoPower = 1,
        NoWater = 2,
        Jam = 3,
        Overheat = 4,
        Broken = 5
    }

    [Serializable]
    public sealed class MachineStateRuleV5
    {
        public MachineStateV5 state;
        public string nameKey;
        public string descKey;
        public List<string> allowedTransitions = new List<string>();
        public float autoResetToIdleSeconds;
        public float powerDrawMultiplier;
        public float noiseMultiplier;
        public float smellMultiplier;
        public string indicatorColorHex = "#64748B";
        public string promptKey = "machine.prompt.load_inputs";
    }

    [Serializable]
    public sealed class MachineFaultRuleV5
    {
        public MachineFaultV5 fault;
        public string nameKey;
        public string descKey;
        public string severity = "medium";
        public bool pausesProgress = true;
        public float destroysBatchAfterSeconds;
        public float heatDelta;
        public float smellDelta;
        public string recoveryAction = string.Empty;
        public float repairCostPercentOfMachine;
        public string indicatorColorHex = "#F59E0B";
    }

    [Serializable]
    public sealed class MachineBatchOutputV5
    {
        public string recipeId;
        public string outputItemId;
        public int quantity;
        public float qualityScore;
        public int starRating;
        public bool producedByWorker;
        public bool destroyedByFault;
    }

    public sealed class MachineStateConfigV5
    {
        public const string DefaultDataFile = "machine_states.json";

        public string Version { get; private set; } = "5.0.0";
        public bool RequiresManualLoadBeforeRun { get; private set; } = true;
        public Vector2 ManualQualityRange { get; private set; } = new Vector2(0f, 1f);
        public Vector2 WorkerAutoQualityRange { get; private set; } = new Vector2(0.60f, 0.85f);

        private readonly Dictionary<MachineStateV5, MachineStateRuleV5> _stateRules = new Dictionary<MachineStateV5, MachineStateRuleV5>();
        private readonly Dictionary<MachineFaultV5, MachineFaultRuleV5> _faultRules = new Dictionary<MachineFaultV5, MachineFaultRuleV5>();

        public bool IsLoaded { get; private set; }

        public MachineStateConfigV5()
        {
            PopulateDefaults();
        }

        public bool LoadFromDataLocator(string fileName = DefaultDataFile)
        {
            string json = ScheduleIDataLocator.ReadDataText(fileName);
            if (string.IsNullOrEmpty(json)) return false;
            return LoadFromJson(json);
        }

        public bool LoadFromJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return false;
            var root = SimpleJson.DeserializeObject(json);
            if (root == null) return false;

            Version = SimpleJson.GetString(root, "version", "5.0.0");
            RequiresManualLoadBeforeRun = SimpleJson.GetBool(root, "requiresManualLoadBeforeRun", true);
            ManualQualityRange = ParseRange(root, "manualQualityRange", 0f, 1f);
            WorkerAutoQualityRange = ParseRange(root, "workerAutoQualityRange", 0.60f, 0.85f);

            if (root.TryGetValue("states", out var statesObj) && statesObj is List<object> stateList)
            {
                _stateRules.Clear();
                for (int i = 0; i < stateList.Count; i++)
                {
                    if (!(stateList[i] is Dictionary<string, object> sd)) continue;
                    string id = SimpleJson.GetString(sd, "id");
                    if (!Enum.TryParse(id, true, out MachineStateV5 st)) continue;

                    var rule = new MachineStateRuleV5
                    {
                        state = st,
                        nameKey = SimpleJson.GetString(sd, "nameKey"),
                        descKey = SimpleJson.GetString(sd, "descKey"),
                        autoResetToIdleSeconds = SimpleJson.GetFloat(sd, "autoResetToIdleSeconds", 0f),
                        powerDrawMultiplier = SimpleJson.GetFloat(sd, "powerDrawMultiplier", 0.05f),
                        noiseMultiplier = SimpleJson.GetFloat(sd, "noiseMultiplier", 0f),
                        smellMultiplier = SimpleJson.GetFloat(sd, "smellMultiplier", 0f),
                        indicatorColorHex = SimpleJson.GetString(sd, "indicatorColorHex", "#64748B"),
                        promptKey = SimpleJson.GetString(sd, "promptKey")
                    };

                    if (sd.TryGetValue("allowedTransitions", out var transObj) && transObj is List<object> transList)
                    {
                        for (int j = 0; j < transList.Count; j++)
                        {
                            if (transList[j] != null) rule.allowedTransitions.Add(transList[j].ToString());
                        }
                    }

                    _stateRules[st] = rule;
                }
            }

            if (root.TryGetValue("faults", out var faultsObj) && faultsObj is List<object> faultList)
            {
                _faultRules.Clear();
                for (int i = 0; i < faultList.Count; i++)
                {
                    if (!(faultList[i] is Dictionary<string, object> fd)) continue;
                    string id = SimpleJson.GetString(fd, "id");
                    if (!Enum.TryParse(id, true, out MachineFaultV5 flt)) continue;

                    _faultRules[flt] = new MachineFaultRuleV5
                    {
                        fault = flt,
                        nameKey = SimpleJson.GetString(fd, "nameKey"),
                        descKey = SimpleJson.GetString(fd, "descKey"),
                        severity = SimpleJson.GetString(fd, "severity", "medium"),
                        pausesProgress = SimpleJson.GetBool(fd, "pausesProgress", true),
                        destroysBatchAfterSeconds = SimpleJson.GetFloat(fd, "destroysBatchAfterSeconds", 0f),
                        heatDelta = SimpleJson.GetFloat(fd, "heatDelta", 0f),
                        smellDelta = SimpleJson.GetFloat(fd, "smellDelta", 0f),
                        recoveryAction = SimpleJson.GetString(fd, "recoveryAction"),
                        repairCostPercentOfMachine = SimpleJson.GetFloat(fd, "repairCostPercentOfMachine", 0f),
                        indicatorColorHex = SimpleJson.GetString(fd, "indicatorColorHex", "#F59E0B")
                    };
                }
            }

            IsLoaded = _stateRules.Count >= 5 && _faultRules.Count >= 5;
            return IsLoaded;
        }

        public MachineStateRuleV5 GetStateRule(MachineStateV5 state)
        {
            return _stateRules.TryGetValue(state, out var rule) ? rule : null;
        }

        public MachineFaultRuleV5 GetFaultRule(MachineFaultV5 fault)
        {
            return _faultRules.TryGetValue(fault, out var rule) ? rule : null;
        }

        public bool IsTransitionAllowed(MachineStateV5 fromState, MachineStateV5 toState)
        {
            var rule = GetStateRule(fromState);
            if (rule == null) return false;
            string target = toState.ToString();
            for (int i = 0; i < rule.allowedTransitions.Count; i++)
            {
                if (string.Equals(rule.allowedTransitions[i], target, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public bool IsFaultAllowedInState(MachineStateV5 fromState, MachineFaultV5 fault)
        {
            if (fault == MachineFaultV5.None) return true;
            var rule = GetStateRule(fromState);
            if (rule == null) return false;
            string target = fault.ToString();
            for (int i = 0; i < rule.allowedTransitions.Count; i++)
            {
                if (string.Equals(rule.allowedTransitions[i], target, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private void PopulateDefaults()
        {
            _stateRules[MachineStateV5.Idle] = new MachineStateRuleV5
            {
                state = MachineStateV5.Idle,
                allowedTransitions = new List<string> { "Loaded", "NoPower", "NoWater", "Broken" },
                powerDrawMultiplier = 0.05f,
                noiseMultiplier = 0f,
                smellMultiplier = 0f,
                indicatorColorHex = "#64748B",
                promptKey = "machine.prompt.load_inputs"
            };
            _stateRules[MachineStateV5.Loaded] = new MachineStateRuleV5
            {
                state = MachineStateV5.Loaded,
                allowedTransitions = new List<string> { "Running", "Idle", "NoPower", "NoWater", "Broken" },
                powerDrawMultiplier = 0.15f,
                noiseMultiplier = 0.1f,
                smellMultiplier = 0.2f,
                indicatorColorHex = "#38BDF8",
                promptKey = "machine.prompt.start_process"
            };
            _stateRules[MachineStateV5.Running] = new MachineStateRuleV5
            {
                state = MachineStateV5.Running,
                allowedTransitions = new List<string> { "Done", "NoPower", "NoWater", "Jam", "Overheat", "Broken" },
                powerDrawMultiplier = 1f,
                noiseMultiplier = 1f,
                smellMultiplier = 1f,
                indicatorColorHex = "#22C55E",
                promptKey = "machine.prompt.monitor_or_minigame"
            };
            _stateRules[MachineStateV5.Done] = new MachineStateRuleV5
            {
                state = MachineStateV5.Done,
                allowedTransitions = new List<string> { "Collected", "Idle" },
                powerDrawMultiplier = 0.1f,
                noiseMultiplier = 0.05f,
                smellMultiplier = 0.4f,
                indicatorColorHex = "#FACC15",
                promptKey = "machine.prompt.collect_output"
            };
            _stateRules[MachineStateV5.Collected] = new MachineStateRuleV5
            {
                state = MachineStateV5.Collected,
                allowedTransitions = new List<string> { "Idle" },
                autoResetToIdleSeconds = 0.5f,
                powerDrawMultiplier = 0.05f,
                noiseMultiplier = 0f,
                smellMultiplier = 0f,
                indicatorColorHex = "#94A3B8",
                promptKey = "machine.prompt.ready"
            };

            _faultRules[MachineFaultV5.NoPower] = new MachineFaultRuleV5
            {
                fault = MachineFaultV5.NoPower,
                severity = "medium",
                pausesProgress = true,
                destroysBatchAfterSeconds = 0f,
                recoveryAction = "restore_grid_or_generator",
                indicatorColorHex = "#F59E0B"
            };
            _faultRules[MachineFaultV5.NoWater] = new MachineFaultRuleV5
            {
                fault = MachineFaultV5.NoWater,
                severity = "medium",
                pausesProgress = true,
                destroysBatchAfterSeconds = 300f,
                recoveryAction = "refill_water_tank_or_can",
                indicatorColorHex = "#0EA5E9"
            };
            _faultRules[MachineFaultV5.Jam] = new MachineFaultRuleV5
            {
                fault = MachineFaultV5.Jam,
                severity = "high",
                pausesProgress = true,
                destroysBatchAfterSeconds = 180f,
                heatDelta = 2f,
                smellDelta = 4f,
                recoveryAction = "pull_unjam_lever_minigame",
                indicatorColorHex = "#F97316"
            };
            _faultRules[MachineFaultV5.Overheat] = new MachineFaultRuleV5
            {
                fault = MachineFaultV5.Overheat,
                severity = "critical",
                pausesProgress = true,
                destroysBatchAfterSeconds = 60f,
                heatDelta = 12f,
                smellDelta = 25f,
                recoveryAction = "vent_valve_cooldown",
                indicatorColorHex = "#EF4444"
            };
            _faultRules[MachineFaultV5.Broken] = new MachineFaultRuleV5
            {
                fault = MachineFaultV5.Broken,
                severity = "critical",
                pausesProgress = true,
                destroysBatchAfterSeconds = 0f,
                smellDelta = 5f,
                recoveryAction = "repair_with_toolkit_or_technician",
                repairCostPercentOfMachine = 0.15f,
                indicatorColorHex = "#DC2626"
            };
        }

        private static Vector2 ParseRange(Dictionary<string, object> root, string key, float fallbackMin, float fallbackMax)
        {
            if (root.TryGetValue(key, out var obj) && obj is List<object> list && list.Count >= 2)
            {
                float a = list[0] is double da ? (float)da : (list[0] is long la ? la : fallbackMin);
                float b = list[1] is double db ? (float)db : (list[1] is long lb ? lb : fallbackMax);
                return new Vector2(a, b);
            }
            return new Vector2(fallbackMin, fallbackMax);
        }
    }

    /// <summary>
    /// Enforces V5 machine state transitions: Idle -> Loaded -> Running -> Done -> Collected,
    /// plus faults (NoPower, NoWater, Jam, Overheat, Broken).
    /// Pressing E (Interact) on an Idle machine NEVER auto-starts production; LoadMaterials() is required first.
    /// </summary>
    public class MachineStateControllerV5 : MonoBehaviour, IInteractable
    {
        [Header("Machine Identity")]
        public string machineId = "machine_v5_generic";
        public string linkedMinigameId = "mg_mixing_station";
        public float cycleDurationSeconds = 20f;
        public bool autoTickInUpdate = true;

        private readonly MachineStateConfigV5 _config = new MachineStateConfigV5();
        private float _collectedResetTimer;
        private bool _isHighlighted;

        public MachineStateConfigV5 Config => _config;
        public MachineStateV5 CurrentState { get; private set; } = MachineStateV5.Idle;
        public MachineFaultV5 ActiveFault { get; private set; } = MachineFaultV5.None;
        public bool HasFault => ActiveFault != MachineFaultV5.None;
        public bool IsHighlighted => _isHighlighted;

        public string LoadedRecipeId { get; private set; } = string.Empty;
        public string OutputItemId { get; private set; } = string.Empty;
        public int LoadedInputCount { get; private set; }
        public float Progress { get; private set; }
        public float BatchQualityScore { get; private set; } = 0.5f;
        public bool ProducedByWorker { get; private set; }
        public float FaultElapsedSeconds { get; private set; }
        public bool BatchDestroyedByFault { get; private set; }

        public float PowerDrawMultiplier
        {
            get
            {
                if (ActiveFault == MachineFaultV5.NoPower || ActiveFault == MachineFaultV5.Broken) return 0f;
                var rule = _config.GetStateRule(CurrentState);
                return rule != null ? rule.powerDrawMultiplier : 0.05f;
            }
        }

        public float NoiseMultiplier
        {
            get
            {
                if (HasFault) return 0f;
                var rule = _config.GetStateRule(CurrentState);
                return rule != null ? rule.noiseMultiplier : 0f;
            }
        }

        public float SmellMultiplier
        {
            get
            {
                var rule = _config.GetStateRule(CurrentState);
                float baseSmell = rule != null ? rule.smellMultiplier : 0f;
                var faultRule = HasFault ? _config.GetFaultRule(ActiveFault) : null;
                return baseSmell + (faultRule != null ? faultRule.smellDelta * 0.05f : 0f);
            }
        }

        public string IndicatorColorHex
        {
            get
            {
                if (HasFault)
                {
                    var fr = _config.GetFaultRule(ActiveFault);
                    if (fr != null) return fr.indicatorColorHex;
                }
                var sr = _config.GetStateRule(CurrentState);
                return sr != null ? sr.indicatorColorHex : "#64748B";
            }
        }

        public string CurrentPromptKey
        {
            get
            {
                if (HasFault)
                {
                    var fr = _config.GetFaultRule(ActiveFault);
                    return fr != null ? fr.nameKey : "machine.fault.unknown";
                }
                var sr = _config.GetStateRule(CurrentState);
                return sr != null ? sr.promptKey : "machine.prompt.load_inputs";
            }
        }

        public string InteractionPrompt => CurrentPromptKey;
        public bool RequiresHold => false;
        public float HoldDuration => 0f;

        public event Action<MachineStateV5, MachineStateV5> OnStateChanged;
        public event Action<MachineFaultV5, MachineFaultRuleV5> OnFaultTriggered;
        public event Action<MachineFaultV5> OnFaultResolved;
        public event Action<MachineBatchOutputV5> OnBatchCompleted;
        public event Action<MachineBatchOutputV5> OnBatchCollected;
        public event Action<MachineFaultV5> OnBatchDestroyed;
        public event Action<GameObject> OnLoadRequested;
        public event Action<GameObject> OnMinigameMonitorRequested;
        public event Action<GameObject, MachineFaultV5> OnFaultRecoveryRequested;

        private void Awake()
        {
            _config.LoadFromDataLocator();
        }

        private void Update()
        {
            if (autoTickInUpdate)
            {
                TickMachine(Time.deltaTime);
            }
        }

        /// <summary>
        /// Explicitly loads raw materials into an Idle machine (Idle -> Loaded).
        /// Required before StartProduction() can ever be called.
        /// </summary>
        public bool LoadMaterials(string recipeId, int inputCount, float inputQuality01 = 0.5f, string outputItemId = null)
        {
            if (HasFault) return false;
            if (CurrentState != MachineStateV5.Idle) return false;
            if (string.IsNullOrEmpty(recipeId) || inputCount <= 0) return false;
            if (!_config.IsTransitionAllowed(MachineStateV5.Idle, MachineStateV5.Loaded)) return false;

            LoadedRecipeId = recipeId;
            OutputItemId = string.IsNullOrEmpty(outputItemId) ? recipeId : outputItemId;
            LoadedInputCount = inputCount;
            BatchQualityScore = Mathf.Clamp(inputQuality01, _config.ManualQualityRange.x, _config.ManualQualityRange.y);
            Progress = 0f;
            ProducedByWorker = false;
            BatchDestroyedByFault = false;
            FaultElapsedSeconds = 0f;

            SetState(MachineStateV5.Loaded);
            return true;
        }

        public bool UnloadMaterials()
        {
            if (CurrentState != MachineStateV5.Loaded) return false;
            if (!_config.IsTransitionAllowed(MachineStateV5.Loaded, MachineStateV5.Idle)) return false;

            ClearBatchInternal();
            SetState(MachineStateV5.Idle);
            return true;
        }

        /// <summary>
        /// Starts production ONLY from Loaded state when no fault is active (Loaded -> Running).
        /// Never succeeds from Idle.
        /// </summary>
        public bool StartProduction(bool useWorkerAuto = false, float workerSkill01 = 0.5f)
        {
            if (HasFault) return false;
            if (CurrentState != MachineStateV5.Loaded) return false;
            if (_config.RequiresManualLoadBeforeRun && (string.IsNullOrEmpty(LoadedRecipeId) || LoadedInputCount <= 0))
            {
                return false;
            }
            if (!_config.IsTransitionAllowed(MachineStateV5.Loaded, MachineStateV5.Running)) return false;

            ProducedByWorker = useWorkerAuto;
            if (useWorkerAuto)
            {
                float t = Mathf.Clamp01(workerSkill01);
                BatchQualityScore = Mathf.Lerp(_config.WorkerAutoQualityRange.x, _config.WorkerAutoQualityRange.y, t);
            }

            Progress = 0f;
            SetState(MachineStateV5.Running);
            return true;
        }

        public bool ApplyManualMinigameQuality(float quality01)
        {
            if (CurrentState != MachineStateV5.Running && CurrentState != MachineStateV5.Loaded) return false;
            ProducedByWorker = false;
            BatchQualityScore = Mathf.Clamp(quality01, _config.ManualQualityRange.x, _config.ManualQualityRange.y);
            return true;
        }

        public void TickMachine(float deltaTime)
        {
            if (deltaTime <= 0f) return;

            if (HasFault)
            {
                var faultRule = _config.GetFaultRule(ActiveFault);
                FaultElapsedSeconds += deltaTime;

                if (CurrentState == MachineStateV5.Running &&
                    !BatchDestroyedByFault &&
                    faultRule != null &&
                    faultRule.destroysBatchAfterSeconds > 0f &&
                    FaultElapsedSeconds >= faultRule.destroysBatchAfterSeconds)
                {
                    BatchDestroyedByFault = true;
                    var destroyedFault = ActiveFault;
                    ClearBatchInternal();
                    SetState(MachineStateV5.Idle);
                    OnBatchDestroyed?.Invoke(destroyedFault);
                }
                return;
            }

            if (CurrentState == MachineStateV5.Running)
            {
                float duration = Mathf.Max(0.1f, cycleDurationSeconds);
                Progress = Mathf.Clamp01(Progress + deltaTime / duration);
                if (Progress >= 1f)
                {
                    CompleteProduction();
                }
            }
            else if (CurrentState == MachineStateV5.Collected)
            {
                var collectedRule = _config.GetStateRule(MachineStateV5.Collected);
                float resetDelay = collectedRule != null ? collectedRule.autoResetToIdleSeconds : 0.5f;
                _collectedResetTimer += deltaTime;
                if (_collectedResetTimer >= resetDelay)
                {
                    ResetToIdle();
                }
            }
        }

        public bool CompleteProduction()
        {
            if (HasFault) return false;
            if (CurrentState != MachineStateV5.Running) return false;
            if (!_config.IsTransitionAllowed(MachineStateV5.Running, MachineStateV5.Done)) return false;

            Progress = 1f;
            SetState(MachineStateV5.Done);
            OnBatchCompleted?.Invoke(BuildCurrentOutput());
            return true;
        }

        public bool CollectOutput(out MachineBatchOutputV5 output)
        {
            output = null;
            if (CurrentState != MachineStateV5.Done) return false;
            if (!_config.IsTransitionAllowed(MachineStateV5.Done, MachineStateV5.Collected)) return false;

            output = BuildCurrentOutput();
            _collectedResetTimer = 0f;
            SetState(MachineStateV5.Collected);
            OnBatchCollected?.Invoke(output);
            return true;
        }

        public bool ResetToIdle()
        {
            if (CurrentState != MachineStateV5.Collected && CurrentState != MachineStateV5.Done) return false;
            if (!_config.IsTransitionAllowed(CurrentState, MachineStateV5.Idle)) return false;

            ClearBatchInternal();
            SetState(MachineStateV5.Idle);
            return true;
        }

        public bool TriggerFault(MachineFaultV5 fault)
        {
            if (fault == MachineFaultV5.None) return false;
            if (ActiveFault == fault) return false;
            if (!_config.IsFaultAllowedInState(CurrentState, fault)) return false;

            ActiveFault = fault;
            FaultElapsedSeconds = 0f;
            var rule = _config.GetFaultRule(fault);
            OnFaultTriggered?.Invoke(fault, rule);
            return true;
        }

        public bool ResolveFault(string recoveryAction = null)
        {
            if (!HasFault) return false;

            var rule = _config.GetFaultRule(ActiveFault);
            if (!string.IsNullOrEmpty(recoveryAction) &&
                rule != null &&
                !string.IsNullOrEmpty(rule.recoveryAction) &&
                !string.Equals(recoveryAction, rule.recoveryAction, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var resolved = ActiveFault;
            ActiveFault = MachineFaultV5.None;
            FaultElapsedSeconds = 0f;
            OnFaultResolved?.Invoke(resolved);
            return true;
        }

        /// <summary>
        /// Pressing E (Interact) on an Idle machine NEVER auto-starts production;
        /// it raises OnLoadRequested so the player/UI must explicitly call LoadMaterials().
        /// </summary>
        public void Interact(GameObject interactor)
        {
            if (HasFault)
            {
                OnFaultRecoveryRequested?.Invoke(interactor, ActiveFault);
                return;
            }

            switch (CurrentState)
            {
                case MachineStateV5.Idle:
                    // V5 rule: pressing E on an Idle machine NEVER auto-starts production.
                    OnLoadRequested?.Invoke(interactor);
                    break;

                case MachineStateV5.Loaded:
                    StartProduction(false);
                    break;

                case MachineStateV5.Running:
                    OnMinigameMonitorRequested?.Invoke(interactor);
                    break;

                case MachineStateV5.Done:
                    CollectOutput(out _);
                    break;

                case MachineStateV5.Collected:
                    ResetToIdle();
                    break;
            }
        }

        public void SetHighlighted(bool on)
        {
            _isHighlighted = on;
        }

        private MachineBatchOutputV5 BuildCurrentOutput()
        {
            float clampedQuality = Mathf.Clamp01(BatchQualityScore);
            return new MachineBatchOutputV5
            {
                recipeId = LoadedRecipeId,
                outputItemId = OutputItemId,
                quantity = LoadedInputCount,
                qualityScore = clampedQuality,
                starRating = MinigameFramework.GetStarRating(clampedQuality),
                producedByWorker = ProducedByWorker,
                destroyedByFault = BatchDestroyedByFault
            };
        }

        private void ClearBatchInternal()
        {
            LoadedRecipeId = string.Empty;
            OutputItemId = string.Empty;
            LoadedInputCount = 0;
            Progress = 0f;
            ProducedByWorker = false;
            _collectedResetTimer = 0f;
        }

        private void SetState(MachineStateV5 next)
        {
            if (CurrentState == next) return;
            var prev = CurrentState;
            CurrentState = next;
            OnStateChanged?.Invoke(prev, next);
        }
    }
}
