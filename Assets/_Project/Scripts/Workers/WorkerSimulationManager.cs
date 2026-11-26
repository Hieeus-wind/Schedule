using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.AI;
#if UNITY_EDITOR
using UnityEditor;
#endif
using ScheduleI.Core;
using ScheduleI.Phone;

namespace ScheduleI.Workers
{
    [Serializable]
    public class WorkerCandidate
    {
        public string candidateId;
        public string displayName;
        public string roleId;
        public string hiringChannelId;
        public string visualVariantId;
        public string modelId;
        public string workAnimId;
        public float dailyWage;
        public float baseEfficiency;
        public bool isInformant;
        public bool isSpy;
        public bool backgroundChecked;
        public string backgroundCheckLevel = "none";
        public bool detectedInformant;
        public bool detectedSpy;
    }

    [Serializable]
    public class BackgroundCheckResult
    {
        public string candidateId;
        public string checkLevelId;
        public float costPaid;
        public float durationHours;
        public bool informantDetected;
        public bool spyDetected;
        public bool isClean => !informantDetected && !spyDetected;
    }

    [Serializable]
    public class PayrollRuleSet
    {
        public int payCycleDays = 7;
        public float latePayGraceHours = 24f;
        public float latePayMoralePenalty = -20f;
        public float latePayStrikeChance = 0.35f;
        public float depotHeatRiskPerPay = 0.02f;
        public float depotFeePercent = 0f;
        public float depotLoyaltyBonus = 2f;
        public float bankHeatRiskPerPay = 0.12f;
        public float bankFeePercent = 0.05f;
        public float bankLoyaltyBonus = 0f;
    }

    [Serializable]
    public class BackgroundCheckLevelRule
    {
        public string id;
        public float cost;
        public float durationHours;
        public float informantDetectChance;
        public float spyDetectChance;
    }

    /// <summary>
    /// Attached to pooled physical worker avatars (< 35m LOD tier).
    /// Drives NavMeshAgent movement and Humanoid_Animator state without per-frame GC allocations.
    /// </summary>
    public class WorkerPhysicalAgent : MonoBehaviour
    {
        public string boundWorkerId;
        public int visualVariantIndex;
        public NavMeshAgent navAgent;
        public Animator animator;

        private string _currentAnimState;

        public void Bind(WorkerRuntimeState state)
        {
            if (state == null) return;
            boundWorkerId = state.workerId;
            visualVariantIndex = state.visualVariantIndex;

            transform.position = state.stationPosition;

            if (navAgent == null) navAgent = GetComponent<NavMeshAgent>();
            if (animator == null) animator = GetComponentInChildren<Animator>();

            if (navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
            {
                navAgent.Warp(state.stationPosition);
            }

            PlayWorkAnimation(state.workAnimId);
        }

        public void Unbind()
        {
            boundWorkerId = null;
            _currentAnimState = null;
        }

        public void MoveToStation(Vector3 targetPos)
        {
            if (navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
            {
                navAgent.SetDestination(targetPos);
            }
            else
            {
                transform.position = targetPos;
            }
        }

        public void PlayWorkAnimation(string animStateId)
        {
            if (string.IsNullOrEmpty(animStateId) || string.Equals(_currentAnimState, animStateId, StringComparison.Ordinal))
                return;

            _currentAnimState = animStateId;
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                int stateHash = Animator.StringToHash(animStateId);
                if (animator.HasState(0, stateHash))
                {
                    animator.CrossFade(stateHash, 0.15f);
                }
            }
        }
    }

    /// <summary>
    /// Phase 5.1 NPC Workers Manager with 2-Tier LOD (< 35m Physical Pooled Prefabs vs >= 35m Abstract Simulator),
    /// 6 hiring channels, 14 worker roles, background checks, payroll (Depot envelope / Bank transfer),
    /// shift/task queue, Shift Manager training, and SMS HR events.
    /// </summary>
    public class WorkerSimulationManager : MonoBehaviour
    {
        public static WorkerSimulationManager Instance { get; private set; }

        public const int VisualVariantCount = 20;
        public const float DefaultLodDistanceThreshold = 35f;

        [Header("2-Tier LOD Settings")]
        public float LodDistanceThreshold = DefaultLodDistanceThreshold;
        public float lodEvaluationInterval = 0.25f;
        public bool autoEvaluateLodInUpdate = true;
        public bool autoTickSimulationInUpdate = true;

        [Header("Worker Prefabs (Optional - 20 Variants)")]
        public GameObject[] workerVariantPrefabs = new GameObject[VisualVariantCount];

        public AbstractWorkerSimulator Simulator { get; } = new AbstractWorkerSimulator();
        public PayrollRuleSet PayrollRules { get; private set; } = new PayrollRuleSet();

        public int ActivePhysicalCount { get; private set; }
        public int ActiveAbstractCount { get; private set; }
        public int TotalInstantiatedAvatars { get; private set; }
        public int PooledInactiveCount { get; private set; }

        public IReadOnlyList<WorkerRuntimeState> Workers => _workers;

        public event Action<WorkerRuntimeState> OnWorkerHired;
        public event Action<WorkerRuntimeState> OnWorkerFired;
        public event Action<WorkerRuntimeState, WorkerLodTier> OnWorkerLodChanged;
        public event Action<WorkerRuntimeState, int> OnWorkerCycleCompleted;
        public event Action<WorkerRuntimeState, HrEventType> OnHrEventTriggered;
        public event Action<WorkerRuntimeState> OnWorkerPromotedToShiftManager;

        private readonly List<WorkerRuntimeState> _workers = new List<WorkerRuntimeState>(64);
        private readonly Dictionary<string, List<WorkerCandidate>> _candidatesByChannel =
            new Dictionary<string, List<WorkerCandidate>>(StringComparer.Ordinal);
        private readonly Dictionary<string, BackgroundCheckLevelRule> _bgCheckRules =
            new Dictionary<string, BackgroundCheckLevelRule>(StringComparer.Ordinal);
        private readonly Stack<GameObject>[] _variantPools = new Stack<GameObject>[VisualVariantCount];
        private readonly List<Vector3> _cachedPlayerPositions = new List<Vector3>(8);

        private Transform _poolRoot;
        private float _lodEvalTimer;
        private int _workerSequence;
        private int _rngSeed = 1337;
        private Action<WorkerRuntimeState, int> _cachedCycleCallback;

        private static readonly string[] FirstNames =
        {
            "Minh", "Linh", "Tuan", "Hoa", "Nam", "Khai", "Vy", "Duc",
            "Alex", "Maya", "Devon", "Rico", "Tessa", "Omar", "Elena", "Jules"
        };

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            _cachedCycleCallback = HandleCycleCompleted;
            InitializePools();
            InitializeDefaultRules();
            LoadExtendedWorkerRules();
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
                WorldClock.Instance.OnDayChanged += HandleDayChanged;
                WorldClock.Instance.OnHourChanged += HandleHourChanged;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (autoTickSimulationInUpdate && _workers.Count > 0)
            {
                TickSimulation(dt);
            }

            if (autoEvaluateLodInUpdate && _workers.Count > 0)
            {
                _lodEvalTimer += dt;
                if (_lodEvalTimer >= lodEvaluationInterval)
                {
                    _lodEvalTimer = 0f;
                    CollectLocalPlayerPosition(_cachedPlayerPositions);
                    EvaluateLOD(_cachedPlayerPositions);
                }
            }
        }

        private void InitializePools()
        {
            for (int i = 0; i < VisualVariantCount; i++)
            {
                _variantPools[i] = new Stack<GameObject>(4);
            }

            if (_poolRoot == null)
            {
                var rootGo = new GameObject("WorkerAvatarPool");
                rootGo.transform.SetParent(transform, false);
                _poolRoot = rootGo.transform;
            }
        }

        private void InitializeDefaultRules()
        {
            _bgCheckRules.Clear();
            _bgCheckRules["none"] = new BackgroundCheckLevelRule
            {
                id = "none", cost = 0f, durationHours = 0f, informantDetectChance = 0f, spyDetectChance = 0f
            };
            _bgCheckRules["basic"] = new BackgroundCheckLevelRule
            {
                id = "basic", cost = 350f, durationHours = 6f, informantDetectChance = 0.55f, spyDetectChance = 0.45f
            };
            _bgCheckRules["deep"] = new BackgroundCheckLevelRule
            {
                id = "deep", cost = 1200f, durationHours = 18f, informantDetectChance = 0.92f, spyDetectChance = 0.88f
            };
        }

        private void LoadExtendedWorkerRules()
        {
            string json = ScheduleIDataLocator.ReadDataText("workers.json");
            if (string.IsNullOrEmpty(json)) return;

            var root = SimpleJson.DeserializeObject(json);
            if (root == null) return;

            if (root.TryGetValue("payrollRules", out var prObj) && prObj is Dictionary<string, object> pr)
            {
                PayrollRules.payCycleDays = SimpleJson.GetInt(pr, "payCycleDays", 7);
                PayrollRules.latePayGraceHours = SimpleJson.GetFloat(pr, "latePayGraceHours", 24f);
                PayrollRules.latePayMoralePenalty = SimpleJson.GetFloat(pr, "latePayMoralePenalty", -20f);
                PayrollRules.latePayStrikeChance = SimpleJson.GetFloat(pr, "latePayStrikeChance", 0.35f);

                if (pr.TryGetValue("methods", out var methodsObj) && methodsObj is List<object> methods)
                {
                    for (int i = 0; i < methods.Count; i++)
                    {
                        if (!(methods[i] is Dictionary<string, object> m)) continue;
                        string id = SimpleJson.GetString(m, "id");
                        if (id == "depot_cash_envelope")
                        {
                            PayrollRules.depotHeatRiskPerPay = SimpleJson.GetFloat(m, "heatRiskPerPay", 0.02f);
                            PayrollRules.depotFeePercent = SimpleJson.GetFloat(m, "feePercent", 0f);
                            PayrollRules.depotLoyaltyBonus = SimpleJson.GetFloat(m, "loyaltyBonus", 2f);
                        }
                        else if (id == "bank_transfer")
                        {
                            PayrollRules.bankHeatRiskPerPay = SimpleJson.GetFloat(m, "heatRiskPerPay", 0.12f);
                            PayrollRules.bankFeePercent = SimpleJson.GetFloat(m, "feePercent", 0.05f);
                            PayrollRules.bankLoyaltyBonus = SimpleJson.GetFloat(m, "loyaltyBonus", 0f);
                        }
                    }
                }
            }

            if (root.TryGetValue("backgroundCheckRules", out var bgObj) && bgObj is Dictionary<string, object> bg &&
                bg.TryGetValue("levels", out var levelsObj) && levelsObj is List<object> levels)
            {
                for (int i = 0; i < levels.Count; i++)
                {
                    if (!(levels[i] is Dictionary<string, object> lv)) continue;
                    string id = SimpleJson.GetString(lv, "id");
                    if (string.IsNullOrEmpty(id)) continue;
                    _bgCheckRules[id] = new BackgroundCheckLevelRule
                    {
                        id = id,
                        cost = SimpleJson.GetFloat(lv, "cost", 0f),
                        durationHours = SimpleJson.GetFloat(lv, "durationHours", 0f),
                        informantDetectChance = SimpleJson.GetFloat(lv, "informantDetectChance", 0f),
                        spyDetectChance = SimpleJson.GetFloat(lv, "spyDetectChance", 0f)
                    };
                }
            }
        }

        // ======================== 2-TIER LOD ENGINE (< 35m Physical vs >= 35m Abstract) ========================

        /// <summary>
        /// Evaluates 2-Tier LOD for all hired workers against up to N player/simulated client positions.
        /// Zero GC allocations per call. Handles 40+ workers x 8 clients in << 1ms.
        /// </summary>
        public void EvaluateLOD(IReadOnlyList<Vector3> playerPositions)
        {
            float threshold = LodDistanceThreshold > 0.1f ? LodDistanceThreshold : DefaultLodDistanceThreshold;
            float sqrThreshold = threshold * threshold;
            int playerCount = playerPositions != null ? playerPositions.Count : 0;
            int workerCount = _workers.Count;

            int physicalCount = 0;
            int abstractCount = 0;

            for (int i = 0; i < workerCount; i++)
            {
                WorkerRuntimeState w = _workers[i];
                if (w == null) continue;

                bool canBePhysical = playerCount > 0 &&
                                     w.hrStatus != WorkerHrStatus.Fired &&
                                     w.hrStatus != WorkerHrStatus.Arrested;

                bool withinRange = false;
                if (canBePhysical)
                {
                    Vector3 pos = w.stationPosition;
                    for (int p = 0; p < playerCount; p++)
                    {
                        Vector3 diff = pos - playerPositions[p];
                        float sqrDist = (diff.x * diff.x) + (diff.y * diff.y) + (diff.z * diff.z);
                        if (sqrDist < sqrThreshold)
                        {
                            withinRange = true;
                            break;
                        }
                    }
                }

                if (withinRange)
                {
                    if (w.lodTier != WorkerLodTier.Physical || w.physicalAvatar == null)
                    {
                        TransitionToPhysical(w);
                    }
                    physicalCount++;
                }
                else
                {
                    if (w.lodTier != WorkerLodTier.Abstract || w.physicalAvatar != null)
                    {
                        TransitionToAbstract(w);
                    }
                    abstractCount++;
                }
            }

            ActivePhysicalCount = physicalCount;
            ActiveAbstractCount = abstractCount;
        }

        /// <summary>
        /// Advances both Abstract-tier workers (via AbstractWorkerSimulator) and Physical-tier workers
        /// using identical deterministic math with zero GC allocations per tick.
        /// </summary>
        public void TickSimulation(float deltaSeconds, float globalSpeedMultiplier = 1f)
        {
            if (deltaSeconds <= 0f || _workers.Count == 0) return;

            // 1. Off-screen / distant (>= 35m) workers via pure math simulator
            Simulator.TickAll(_workers, deltaSeconds, globalSpeedMultiplier, _cachedCycleCallback);

            // 2. Active Physical (< 35m) workers share identical progress math + drive animator state
            int count = _workers.Count;
            for (int i = 0; i < count; i++)
            {
                WorkerRuntimeState w = _workers[i];
                if (w == null || w.lodTier != WorkerLodTier.Physical || w.hrStatus != WorkerHrStatus.Active)
                    continue;

                Simulator.TickSingle(w, deltaSeconds, globalSpeedMultiplier, _cachedCycleCallback);
            }
        }

        private void TransitionToPhysical(WorkerRuntimeState worker)
        {
            int variantIdx = Mathf.Clamp(worker.visualVariantIndex, 0, VisualVariantCount - 1);
            GameObject avatar = AcquirePooledAvatar(variantIdx, worker.modelId);

            worker.physicalAvatar = avatar;
            worker.lodTier = WorkerLodTier.Physical;

            var agent = avatar.GetComponent<WorkerPhysicalAgent>();
            if (agent != null)
            {
                agent.Bind(worker);
            }
            else
            {
                avatar.transform.position = worker.stationPosition;
            }

            avatar.SetActive(true);
            OnWorkerLodChanged?.Invoke(worker, WorkerLodTier.Physical);
        }

        private void TransitionToAbstract(WorkerRuntimeState worker)
        {
            if (worker.physicalAvatar != null)
            {
                GameObject avatar = worker.physicalAvatar;
                worker.physicalAvatar = null;

                var agent = avatar.GetComponent<WorkerPhysicalAgent>();
                if (agent != null)
                {
                    agent.Unbind();
                }

                ReturnPooledAvatar(avatar, worker.visualVariantIndex);
            }

            if (worker.lodTier != WorkerLodTier.Abstract)
            {
                worker.lodTier = WorkerLodTier.Abstract;
                OnWorkerLodChanged?.Invoke(worker, WorkerLodTier.Abstract);
            }
        }

        private GameObject AcquirePooledAvatar(int variantIndex, string modelId)
        {
            int idx = Mathf.Clamp(variantIndex, 0, VisualVariantCount - 1);
            Stack<GameObject> pool = _variantPools[idx];
            if (pool.Count > 0)
            {
                PooledInactiveCount = Mathf.Max(0, PooledInactiveCount - 1);
                return pool.Pop();
            }

            GameObject prefab = ResolveVariantPrefab(idx, modelId);
            GameObject instance;
            if (prefab != null)
            {
                instance = Instantiate(prefab, _poolRoot);
            }
            else
            {
                instance = new GameObject($"Pooled_{(!string.IsNullOrEmpty(modelId) ? modelId : $"NPC_Worker_{idx + 1:00}")}");
                instance.transform.SetParent(_poolRoot, false);
                var nav = instance.AddComponent<NavMeshAgent>();
                nav.speed = 3.2f;
                nav.radius = 0.35f;
                nav.height = 1.8f;
                instance.AddComponent<Animator>();
            }

            if (instance.GetComponent<WorkerPhysicalAgent>() == null)
            {
                var agent = instance.AddComponent<WorkerPhysicalAgent>();
                agent.visualVariantIndex = idx;
                agent.navAgent = instance.GetComponent<NavMeshAgent>();
                agent.animator = instance.GetComponentInChildren<Animator>();
            }

            TotalInstantiatedAvatars++;
            instance.SetActive(false);
            return instance;
        }

        private void ReturnPooledAvatar(GameObject avatar, int variantIndex)
        {
            if (avatar == null) return;
            int idx = Mathf.Clamp(variantIndex, 0, VisualVariantCount - 1);
            avatar.SetActive(false);
            if (_poolRoot != null && avatar.transform.parent != _poolRoot)
            {
                avatar.transform.SetParent(_poolRoot, false);
            }
            _variantPools[idx].Push(avatar);
            PooledInactiveCount++;
        }

        private GameObject ResolveVariantPrefab(int variantIndex, string modelId)
        {
            if (workerVariantPrefabs != null && variantIndex >= 0 && variantIndex < workerVariantPrefabs.Length &&
                workerVariantPrefabs[variantIndex] != null)
            {
                return workerVariantPrefabs[variantIndex];
            }

            string prefabName = !string.IsNullOrEmpty(modelId) ? modelId : $"NPC_Worker_{variantIndex + 1:00}";
            var loaded = Resources.Load<GameObject>("Prefabs/Characters/" + prefabName);
#if UNITY_EDITOR
            if (loaded == null)
            {
                loaded = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/Characters/{prefabName}.prefab");
            }
#endif
            if (loaded != null && workerVariantPrefabs != null && variantIndex >= 0 && variantIndex < workerVariantPrefabs.Length)
            {
                workerVariantPrefabs[variantIndex] = loaded;
            }
            return loaded;
        }

        // ======================== 6 HIRING CHANNELS & 14 ROLES ========================

        public List<WorkerCandidate> RefreshCandidates(string channelId, ulong clientId = 0, bool chargeListingFee = true)
        {
            var reg = GameDataRegistry.Instance;
            if (reg != null && !reg.IsLoaded) reg.LoadAllData();

            HiringChannelDef channel = null;
            if (reg != null && !string.IsNullOrEmpty(channelId))
                reg.HiringChannelsById.TryGetValue(channelId, out channel);

            float listingFee = channel != null ? channel.listingFee : 100f;
            if (chargeListingFee && listingFee > 0f && ServerAuthorityBus.Instance != null)
            {
                if (!ServerAuthorityBus.Instance.TrySpendAnyCash(clientId, listingFee))
                {
                    return GetCandidates(channelId);
                }
            }

            int minCount = channel != null ? Mathf.Max(1, channel.candidateCountMin) : 2;
            int maxCount = channel != null ? Mathf.Max(minCount, channel.candidateCountMax) : 4;
            int count = NextRangeInt(minCount, maxCount + 1);

            var list = new List<WorkerCandidate>(count);
            for (int i = 0; i < count; i++)
            {
                string roleId = PickRoleForChannel(channel);
                WorkerRoleDef roleDef = GetRoleDef(roleId);

                float infChance = (roleDef != null ? roleDef.baseInformantChance : 0.08f) *
                                  (channel != null ? channel.informantRiskModifier : 1f);
                float spyChance = (roleDef != null ? roleDef.baseSpyChance : 0.05f) *
                                  (channel != null ? channel.spyRiskModifier : 1f);

                int variantIdx = NextRangeInt(0, VisualVariantCount);
                string variantId = $"worker_var_{variantIdx + 1:00}";
                string modelId = $"NPC_Worker_{variantIdx + 1:00}";

                var candidate = new WorkerCandidate
                {
                    candidateId = "CND-" + (++_workerSequence).ToString("D4"),
                    displayName = FirstNames[NextRangeInt(0, FirstNames.Length)] + " #" + (_workerSequence % 99),
                    roleId = roleId,
                    hiringChannelId = string.IsNullOrEmpty(channelId) ? "street_flyer" : channelId,
                    visualVariantId = variantId,
                    modelId = modelId,
                    workAnimId = roleDef != null && !string.IsNullOrEmpty(roleDef.workAnimId) ? roleDef.workAnimId : "ANIM_NPC_Operate_Machine",
                    dailyWage = roleDef != null && roleDef.dailyWage > 0f ? roleDef.dailyWage : 180f,
                    baseEfficiency = 0.9f + (NextFloat01() * 0.25f),
                    isInformant = NextFloat01() < Mathf.Clamp01(infChance),
                    isSpy = NextFloat01() < Mathf.Clamp01(spyChance)
                };
                list.Add(candidate);
            }

            _candidatesByChannel[string.IsNullOrEmpty(channelId) ? "street_flyer" : channelId] = list;
            return list;
        }

        public List<WorkerCandidate> GetCandidates(string channelId)
        {
            if (!string.IsNullOrEmpty(channelId) && _candidatesByChannel.TryGetValue(channelId, out var list))
                return list;
            return new List<WorkerCandidate>();
        }

        public BackgroundCheckResult RunBackgroundCheck(WorkerCandidate candidate, string checkLevelId, ulong clientId = 0)
        {
            if (candidate == null) return null;

            string levelKey = string.IsNullOrEmpty(checkLevelId) ? "basic" : checkLevelId;
            if (!_bgCheckRules.TryGetValue(levelKey, out var rule))
            {
                rule = _bgCheckRules["basic"];
            }

            if (rule.cost > 0f && ServerAuthorityBus.Instance != null)
            {
                if (!ServerAuthorityBus.Instance.TrySpendAnyCash(clientId, rule.cost))
                {
                    return null;
                }
            }

            bool detectedInf = candidate.isInformant && (NextFloat01() < rule.informantDetectChance);
            bool detectedSpy = candidate.isSpy && (NextFloat01() < rule.spyDetectChance);

            candidate.backgroundChecked = true;
            candidate.backgroundCheckLevel = rule.id;
            candidate.detectedInformant = detectedInf;
            candidate.detectedSpy = detectedSpy;

            if (detectedInf || detectedSpy)
            {
                NotificationService.Instance?.PushNotification(
                    "ch_workers",
                    "bgcheck_alert_" + candidate.candidateId,
                    "Background Check Alert",
                    $"Flagged {candidate.displayName}: {(detectedInf ? "Informant " : string.Empty)}{(detectedSpy ? "Rival Spy" : string.Empty)}",
                    NotificationPriority.High);
            }

            return new BackgroundCheckResult
            {
                candidateId = candidate.candidateId,
                checkLevelId = rule.id,
                costPaid = rule.cost,
                durationHours = rule.durationHours,
                informantDetected = detectedInf,
                spyDetected = detectedSpy
            };
        }

        public WorkerRuntimeState HireCandidate(
            WorkerCandidate candidate,
            Vector3 stationPosition,
            string assignedPropertyId = "default",
            string assignedMachineId = "")
        {
            if (candidate == null) return null;

            int variantIdx = ParseVariantIndex(candidate.modelId);
            int currentDay = WorldClock.Instance != null ? WorldClock.Instance.CurrentDay : 1;

            var worker = new WorkerRuntimeState
            {
                workerId = "WRK-" + (++_workerSequence).ToString("D4"),
                displayName = candidate.displayName,
                roleId = candidate.roleId,
                hiringChannelId = candidate.hiringChannelId,
                visualVariantId = candidate.visualVariantId,
                modelId = candidate.modelId,
                workAnimId = candidate.workAnimId,
                dailyWage = candidate.dailyWage,
                lastPaidDay = currentDay,
                morale = 80f,
                loyalty = 55f,
                efficiency = candidate.baseEfficiency > 0f ? candidate.baseEfficiency : 1f,
                isShiftManager = string.Equals(candidate.roleId, "shift_manager", StringComparison.Ordinal),
                isInformant = candidate.isInformant,
                isSpy = candidate.isSpy,
                backgroundCheckLevel = candidate.backgroundCheckLevel,
                backgroundCheckComplete = candidate.backgroundChecked,
                flaggedAsThreat = candidate.detectedInformant || candidate.detectedSpy,
                stationPosition = stationPosition,
                assignedPropertyId = string.IsNullOrEmpty(assignedPropertyId) ? "default" : assignedPropertyId,
                assignedMachineId = assignedMachineId ?? string.Empty,
                lodTier = WorkerLodTier.Abstract,
                activeTaskType = MapRoleToTaskType(candidate.roleId),
                taskDurationSeconds = 20f,
                visualVariantIndex = variantIdx
            };

            _workers.Add(worker);
            ActiveAbstractCount++;

            if (_candidatesByChannel.TryGetValue(candidate.hiringChannelId, out var list))
            {
                list.Remove(candidate);
            }

            OnWorkerHired?.Invoke(worker);
            return worker;
        }

        /// <summary>
        /// Direct hire helper for any of the 14 roles & 6 channels (ideal for runtime spawning & automated tests).
        /// </summary>
        public WorkerRuntimeState HireWorkerDirect(
            string roleId,
            string channelId,
            Vector3 stationPosition,
            string assignedPropertyId = "default",
            string assignedMachineId = "")
        {
            WorkerRoleDef roleDef = GetRoleDef(roleId);
            int variantIdx = _workers.Count % VisualVariantCount;
            var candidate = new WorkerCandidate
            {
                candidateId = "DIRECT-" + (_workerSequence + 1),
                displayName = $"{FirstNames[variantIdx % FirstNames.Length]} ({roleId})",
                roleId = string.IsNullOrEmpty(roleId) ? "grower" : roleId,
                hiringChannelId = string.IsNullOrEmpty(channelId) ? "street_flyer" : channelId,
                visualVariantId = $"worker_var_{variantIdx + 1:00}",
                modelId = $"NPC_Worker_{variantIdx + 1:00}",
                workAnimId = roleDef != null && !string.IsNullOrEmpty(roleDef.workAnimId) ? roleDef.workAnimId : "ANIM_NPC_Operate_Machine",
                dailyWage = roleDef != null && roleDef.dailyWage > 0f ? roleDef.dailyWage : 180f,
                baseEfficiency = 1f
            };
            return HireCandidate(candidate, stationPosition, assignedPropertyId, assignedMachineId);
        }

        public bool FireWorker(string workerId)
        {
            WorkerRuntimeState w = FindWorker(workerId);
            if (w == null) return false;

            TransitionToAbstract(w);
            w.hrStatus = WorkerHrStatus.Fired;
            _workers.Remove(w);
            RecountLodTiers();
            OnWorkerFired?.Invoke(w);
            return true;
        }

        // ======================== TASK QUEUE, TRAINING & PAYROLL ========================

        public bool EnqueueTask(string workerId, WorkerTaskItem task)
        {
            WorkerRuntimeState w = FindWorker(workerId);
            if (w == null || task == null) return false;
            if (string.IsNullOrEmpty(task.taskId))
                task.taskId = "TSK-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            w.taskQueue.Add(task);
            return true;
        }

        public bool AssignStation(string workerId, Vector3 stationPosition, string machineId, string propertyId = null)
        {
            WorkerRuntimeState w = FindWorker(workerId);
            if (w == null) return false;
            w.stationPosition = stationPosition;
            w.assignedMachineId = machineId ?? string.Empty;
            if (!string.IsNullOrEmpty(propertyId))
                w.assignedPropertyId = propertyId;

            if (w.physicalAvatar != null)
            {
                var agent = w.physicalAvatar.GetComponent<WorkerPhysicalAgent>();
                agent?.MoveToStation(stationPosition);
            }
            return true;
        }

        /// <summary>
        /// Trains a worker; upon reaching 100 XP promotes them to Shift Manager (+20% aura to coworkers in same property).
        /// </summary>
        public bool TrainWorker(string workerId, float xpGain, float trainingCost = 250f, ulong clientId = 0)
        {
            WorkerRuntimeState w = FindWorker(workerId);
            if (w == null || w.hrStatus == WorkerHrStatus.Fired) return false;

            if (trainingCost > 0f && ServerAuthorityBus.Instance != null &&
                !ServerAuthorityBus.Instance.TrySpendAnyCash(clientId, trainingCost))
            {
                return false;
            }

            w.trainingXp = Mathf.Clamp(w.trainingXp + Mathf.Max(0f, xpGain), 0f, 100f);
            w.efficiency = Mathf.Min(2f, w.efficiency + 0.05f);

            if (!w.isShiftManager && w.trainingXp >= 100f)
            {
                w.isShiftManager = true;
                w.roleId = "shift_manager";
                w.dailyWage = Mathf.Max(w.dailyWage, 340f);
                w.morale = Mathf.Clamp(w.morale + 15f, 0f, 100f);
                OnWorkerPromotedToShiftManager?.Invoke(w);

                NotificationService.Instance?.PushNotification(
                    "ch_workers",
                    "worker_promo_" + w.workerId,
                    "Shift Manager Promoted!",
                    $"{w.displayName} completed training and now boosts coworkers by +20%.",
                    NotificationPriority.High);
            }

            return true;
        }

        /// <summary>
        /// Pays accrued wages via Depot Cash Envelope (0% fee, +2 loyalty, low heat) or Bank Transfer (5% fee, higher heat).
        /// </summary>
        public bool ProcessPayroll(PayrollMethod method, ulong clientId = 0, string depotId = null)
        {
            float totalWages = CalculateTotalUnpaidWages();
            if (totalWages <= 0f) return true;

            float feePercent = method == PayrollMethod.BankTransfer ? PayrollRules.bankFeePercent : PayrollRules.depotFeePercent;
            float totalCost = totalWages * (1f + feePercent);

            if (ServerAuthorityBus.Instance != null)
            {
                bool paid = method == PayrollMethod.BankTransfer
                    ? ServerAuthorityBus.Instance.TrySpendCleanCash(clientId, totalCost)
                    : ServerAuthorityBus.Instance.TrySpendAnyCash(clientId, totalCost);

                if (!paid)
                    return false;

                float heatPerWorker = method == PayrollMethod.BankTransfer
                    ? PayrollRules.bankHeatRiskPerPay
                    : PayrollRules.depotHeatRiskPerPay;
                ServerAuthorityBus.Instance.AddHeat(clientId, heatPerWorker * _workers.Count * 10f);
            }

            float loyaltyBonus = method == PayrollMethod.BankTransfer
                ? PayrollRules.bankLoyaltyBonus
                : PayrollRules.depotLoyaltyBonus;
            int today = WorldClock.Instance != null ? WorldClock.Instance.CurrentDay : 1;

            for (int i = 0; i < _workers.Count; i++)
            {
                var w = _workers[i];
                if (w == null || w.hrStatus == WorkerHrStatus.Fired) continue;
                w.unpaidWages = 0f;
                w.lastPaidDay = today;
                w.loyalty = Mathf.Clamp(w.loyalty + loyaltyBonus, 0f, 100f);
                w.morale = Mathf.Clamp(w.morale + 5f, 0f, 100f);
                if (w.hrStatus == WorkerHrStatus.OnStrike)
                {
                    w.hrStatus = WorkerHrStatus.Active;
                }
            }

            SimpleAudioPlayer.PlaySfx2D("SFX_UI_Cash_Register");
            NotificationService.Instance?.PushNotification(
                "ch_workers",
                "payroll_paid",
                "Payroll Settled",
                $"Paid ${totalCost:F0} via {method}{(string.IsNullOrEmpty(depotId) ? string.Empty : " at " + depotId)}.",
                NotificationPriority.Normal);

            return true;
        }

        public float CalculateTotalUnpaidWages()
        {
            float sum = 0f;
            for (int i = 0; i < _workers.Count; i++)
            {
                if (_workers[i] != null && _workers[i].hrStatus != WorkerHrStatus.Fired)
                    sum += Mathf.Max(0f, _workers[i].unpaidWages);
            }
            return sum;
        }

        // ======================== SMS HR EVENTS ========================

        public bool TriggerHrEvent(string workerId, HrEventType eventType)
        {
            WorkerRuntimeState w = FindWorker(workerId);
            if (w == null || w.hrStatus == WorkerHrStatus.Fired) return false;

            double nowHour = WorldClock.Instance != null ? WorldClock.Instance.TotalGameHours : 8d;
            w.hasPendingHrEvent = true;
            w.pendingHrEventType = eventType;

            string smsBody;
            NotificationPriority priority = NotificationPriority.High;

            switch (eventType)
            {
                case HrEventType.SickLeave:
                    w.hrStatus = WorkerHrStatus.SickLeave;
                    w.hrStatusUntilHour = nowHour + 24d;
                    w.pendingHrDemandAmount = 0f;
                    smsBody = $"{w.displayName}: Calling in sick for 24h. Approve paid leave to keep morale up.";
                    priority = NotificationPriority.Normal;
                    break;
                case HrEventType.RaiseDemand:
                    w.pendingHrDemandAmount = Mathf.Round(w.dailyWage * 0.15f);
                    smsBody = $"{w.displayName}: Requesting +${w.pendingHrDemandAmount:F0}/day raise.";
                    break;
                case HrEventType.Strike:
                    w.hrStatus = WorkerHrStatus.OnStrike;
                    w.pendingHrDemandAmount = Mathf.Max(200f, w.unpaidWages);
                    smsBody = $"{w.displayName}: Walking off shift! Settle ${w.pendingHrDemandAmount:F0} to resume.";
                    break;
                case HrEventType.Theft:
                    w.pendingHrDemandAmount = 300f;
                    smsBody = $"{w.displayName}: Caught skimming product! Dock pay or fire immediately.";
                    break;
                case HrEventType.Arrested:
                    w.hrStatus = WorkerHrStatus.Arrested;
                    TransitionToAbstract(w);
                    w.pendingHrDemandAmount = 1500f;
                    smsBody = $"{w.displayName}: Picked up by police! Post ${w.pendingHrDemandAmount:F0} bail/lawyer fee?";
                    priority = NotificationPriority.Emergency;
                    break;
                case HrEventType.HushMoney:
                    w.pendingHrDemandAmount = 900f;
                    smsBody = $"{w.displayName}: Someone is snooping around. Need ${w.pendingHrDemandAmount:F0} hush money to prevent Heat spike!";
                    priority = NotificationPriority.Emergency;
                    break;
                default:
                    smsBody = $"{w.displayName}: HR issue reported.";
                    break;
            }

            PhoneOSController.Instance?.Messages?.ReceiveSms(
                w.workerId,
                w.displayName,
                smsBody,
                "sms_hr_" + eventType.ToString().ToLowerInvariant(),
                w.workerId,
                w.pendingHrDemandAmount);

            NotificationService.Instance?.PushNotification(
                "ch_workers",
                $"hr_{w.workerId}_{eventType}",
                $"HR Alert: {eventType}",
                smsBody,
                priority,
                targetAppId: "app_messages");

            OnHrEventTriggered?.Invoke(w, eventType);
            return true;
        }

        public bool ResolveHrEvent(string workerId, bool approveOrPay, ulong clientId = 0)
        {
            WorkerRuntimeState w = FindWorker(workerId);
            if (w == null || !w.hasPendingHrEvent) return false;

            HrEventType evt = w.pendingHrEventType;
            float amount = w.pendingHrDemandAmount;

            if (approveOrPay && amount > 0f && ServerAuthorityBus.Instance != null)
            {
                if (!ServerAuthorityBus.Instance.TrySpendAnyCash(clientId, amount))
                    return false;
            }

            switch (evt)
            {
                case HrEventType.SickLeave:
                    w.morale = Mathf.Clamp(w.morale + (approveOrPay ? 8f : -15f), 0f, 100f);
                    if (!approveOrPay) w.hrStatus = WorkerHrStatus.Active;
                    break;
                case HrEventType.RaiseDemand:
                    if (approveOrPay)
                    {
                        w.dailyWage += amount;
                        w.morale = Mathf.Clamp(w.morale + 15f, 0f, 100f);
                        w.loyalty = Mathf.Clamp(w.loyalty + 10f, 0f, 100f);
                    }
                    else
                    {
                        w.morale = Mathf.Clamp(w.morale - 15f, 0f, 100f);
                    }
                    break;
                case HrEventType.Strike:
                    if (approveOrPay)
                    {
                        w.unpaidWages = 0f;
                        w.hrStatus = WorkerHrStatus.Active;
                        w.morale = Mathf.Clamp(w.morale + 10f, 0f, 100f);
                    }
                    break;
                case HrEventType.Theft:
                    if (approveOrPay)
                    {
                        w.loyalty = Mathf.Clamp(w.loyalty - 10f, 0f, 100f);
                    }
                    else
                    {
                        FireWorker(w.workerId);
                        return true;
                    }
                    break;
                case HrEventType.Arrested:
                    if (approveOrPay)
                    {
                        w.hrStatus = WorkerHrStatus.Active;
                        w.loyalty = Mathf.Clamp(w.loyalty + 15f, 0f, 100f);
                    }
                    else
                    {
                        ServerAuthorityBus.Instance?.AddHeat(clientId, 12f);
                    }
                    break;
                case HrEventType.HushMoney:
                    if (!approveOrPay)
                    {
                        ServerAuthorityBus.Instance?.AddHeat(clientId, 18f);
                    }
                    break;
            }

            w.hasPendingHrEvent = false;
            w.pendingHrDemandAmount = 0f;
            return true;
        }

        // ======================== SAVE / LOAD SNAPSHOT ========================

        public List<WorkerRuntimeState> ExportSaveData()
        {
            var snapshot = new List<WorkerRuntimeState>(_workers.Count);
            for (int i = 0; i < _workers.Count; i++)
            {
                if (_workers[i] != null)
                    snapshot.Add(_workers[i]);
            }
            return snapshot;
        }

        public void ImportSaveData(List<WorkerRuntimeState> savedWorkers)
        {
            // Cleanly return all active physical avatars to pool (zero Destroy churn)
            for (int i = 0; i < _workers.Count; i++)
            {
                if (_workers[i] != null)
                    TransitionToAbstract(_workers[i]);
            }
            _workers.Clear();

            if (savedWorkers != null)
            {
                for (int i = 0; i < savedWorkers.Count; i++)
                {
                    var w = savedWorkers[i];
                    if (w == null) continue;
                    w.physicalAvatar = null;
                    w.lodTier = WorkerLodTier.Abstract;
                    w.visualVariantIndex = ParseVariantIndex(w.modelId);
                    if (w.taskQueue == null) w.taskQueue = new List<WorkerTaskItem>();
                    _workers.Add(w);
                }
            }

            RecountLodTiers();
        }

        public WorkerRuntimeState FindWorker(string workerId)
        {
            if (string.IsNullOrEmpty(workerId)) return null;
            for (int i = 0; i < _workers.Count; i++)
            {
                if (_workers[i] != null && string.Equals(_workers[i].workerId, workerId, StringComparison.Ordinal))
                    return _workers[i];
            }
            return null;
        }

        // ======================== INTERNAL HELPERS ========================

        private void HandleCycleCompleted(WorkerRuntimeState worker, int cycles)
        {
            OnWorkerCycleCompleted?.Invoke(worker, cycles);
        }

        private void HandleDayChanged(int newDay)
        {
            for (int i = 0; i < _workers.Count; i++)
            {
                var w = _workers[i];
                if (w == null || w.hrStatus == WorkerHrStatus.Fired) continue;

                w.unpaidWages += w.dailyWage;
                int daysSincePaid = newDay - w.lastPaidDay;
                if (daysSincePaid > PayrollRules.payCycleDays)
                {
                    w.morale = Mathf.Clamp(w.morale + PayrollRules.latePayMoralePenalty, 0f, 100f);
                    if (w.hrStatus == WorkerHrStatus.Active && NextFloat01() < PayrollRules.latePayStrikeChance)
                    {
                        TriggerHrEvent(w.workerId, HrEventType.Strike);
                    }
                }
            }
        }

        private void HandleHourChanged(int _)
        {
            double nowHour = WorldClock.Instance != null ? WorldClock.Instance.TotalGameHours : 0d;
            for (int i = 0; i < _workers.Count; i++)
            {
                var w = _workers[i];
                if (w == null) continue;
                if (w.hrStatus == WorkerHrStatus.SickLeave && nowHour >= w.hrStatusUntilHour)
                {
                    w.hrStatus = WorkerHrStatus.Active;
                }
            }
        }

        private void RecountLodTiers()
        {
            int phys = 0;
            int abs = 0;
            for (int i = 0; i < _workers.Count; i++)
            {
                if (_workers[i] == null) continue;
                if (_workers[i].lodTier == WorkerLodTier.Physical) phys++;
                else abs++;
            }
            ActivePhysicalCount = phys;
            ActiveAbstractCount = abs;
        }

        private void CollectLocalPlayerPosition(List<Vector3> buffer)
        {
            buffer.Clear();
            Camera cam = Camera.main;
            if (cam != null)
            {
                buffer.Add(cam.transform.position);
            }
        }

        private WorkerRoleDef GetRoleDef(string roleId)
        {
            var reg = GameDataRegistry.Instance;
            if (reg != null && !string.IsNullOrEmpty(roleId) && reg.WorkerRolesById.TryGetValue(roleId, out var def))
                return def;
            return null;
        }

        private string PickRoleForChannel(HiringChannelDef channel)
        {
            if (channel != null && channel.availableRoles != null && channel.availableRoles.Count > 0)
            {
                return channel.availableRoles[NextRangeInt(0, channel.availableRoles.Count)];
            }
            return "grower";
        }

        private static WorkerTaskType MapRoleToTaskType(string roleId)
        {
            switch (roleId)
            {
                case "grower": return WorkerTaskType.Grow;
                case "trimmer": return WorkerTaskType.Trim;
                case "mixer": return WorkerTaskType.Mix;
                case "packer": return WorkerTaskType.Pack;
                case "courier": return WorkerTaskType.Deliver;
                case "technician": return WorkerTaskType.Maintain;
                case "cleaner": return WorkerTaskType.Clean;
                case "guard": return WorkerTaskType.Guard;
                case "scout": return WorkerTaskType.Scout;
                case "accountant": return WorkerTaskType.Accounting;
                case "shift_manager": return WorkerTaskType.Supervise;
                case "driver": return WorkerTaskType.Drive;
                case "hacker": return WorkerTaskType.Hack;
                case "broker_assistant": return WorkerTaskType.Broker;
                default: return WorkerTaskType.Grow;
            }
        }

        private static int ParseVariantIndex(string modelId)
        {
            if (string.IsNullOrEmpty(modelId)) return 0;
            int underscore = modelId.LastIndexOf('_');
            if (underscore >= 0 && underscore + 1 < modelId.Length &&
                int.TryParse(modelId.Substring(underscore + 1), out int parsed))
            {
                return Mathf.Clamp(parsed - 1, 0, VisualVariantCount - 1);
            }
            return 0;
        }

        private int NextRangeInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) return minInclusive;
            _rngSeed = unchecked(_rngSeed * 1103515245 + 12345);
            int val = (_rngSeed >> 16) & 0x7FFF;
            return minInclusive + (val % (maxExclusive - minInclusive));
        }

        private float NextFloat01()
        {
            _rngSeed = unchecked(_rngSeed * 1103515245 + 12345);
            return ((_rngSeed >> 16) & 0x7FFF) / 32767f;
        }
    }
}
