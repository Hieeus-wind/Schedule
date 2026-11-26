using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;
using ScheduleI.Phone;

namespace ScheduleI.Production.Automation
{
    [Serializable]
    public class ProductionChainSummary
    {
        public string chainId;
        public string displayName;
        public int recipeCount;
        public int activeBatchCount;
        public int completedBatchCount;
        public List<string> recipeIds = new List<string>();
    }

    [Serializable]
    public class ActiveChainBatch
    {
        public string batchId;
        public string chainId;
        public string recipeId;
        public string stationCategory;
        public float elapsedSeconds;
        public float durationSeconds;
        public int qualityStars;
        public bool isPausedByPower;
        public bool isCompleted;
        public List<RecipeItemAmount> outputs = new List<RecipeItemAmount>();

        public float NormalizedProgress => durationSeconds > 0.01f
            ? Mathf.Clamp01(elapsedSeconds / durationSeconds)
            : 1f;
    }

    /// <summary>
    /// Phase 4.2 Full 11 Production Chains Execution Registry.
    /// Data-driven manager covering all 11 fictional production chains from recipes.json:
    /// chain_verdis, chain_powder, chain_crystal, chain_tablets, chain_energy_drink,
    /// chain_spirits, chain_cigars, chain_apparel, chain_electronics, chain_antiques, chain_fishing.
    /// Integrates with UtilityGridManager (pauses powered chains during blackout/breaker trip)
    /// and exposes live telemetry to the Phone OS ProductionDashboardApp.
    /// </summary>
    public class FullProductionChainsManager : MonoBehaviour
    {
        public static FullProductionChainsManager Instance { get; private set; }

        public static readonly string[] AllChainIds =
        {
            "chain_verdis",
            "chain_powder",
            "chain_crystal",
            "chain_tablets",
            "chain_energy_drink",
            "chain_spirits",
            "chain_cigars",
            "chain_apparel",
            "chain_electronics",
            "chain_antiques",
            "chain_fishing"
        };

        [Header("Execution Settings")]
        [Tooltip("Cap recipe duration in seconds for fast sandbox testing (0 = full recipes.json duration).")]
        public float maxBatchDurationOverrideSeconds = 30f;

        private readonly Dictionary<string, ProductionChainSummary> _chainsById = new Dictionary<string, ProductionChainSummary>(StringComparer.Ordinal);
        private readonly List<ProductionChainSummary> _orderedChains = new List<ProductionChainSummary>();
        private readonly List<ActiveChainBatch> _activeBatches = new List<ActiveChainBatch>();
        private readonly List<ActiveChainBatch> _completedBatches = new List<ActiveChainBatch>();
        private int _batchCounter;

        public IReadOnlyList<ProductionChainSummary> AllChains => _orderedChains;
        public IReadOnlyList<ActiveChainBatch> ActiveBatches => _activeBatches;
        public IReadOnlyList<ActiveChainBatch> CompletedBatches => _completedBatches;
        public int TotalCompletedBatches => _completedBatches.Count;

        public event Action<ActiveChainBatch> OnChainBatchStarted;
        public event Action<ActiveChainBatch> OnChainBatchCompleted;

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
        }

        private void Start()
        {
            InitializeChainsFromRegistry();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || _activeBatches.Count == 0) return;

            bool powerOut = UtilityGridManager.Instance != null &&
                            (UtilityGridManager.Instance.IsBreakerTripped ||
                             (UtilityGridManager.Instance.IsBlackoutActive &&
                              UtilityGridManager.Instance.EffectivePowerCapacityWatts < 10f));

            for (int i = _activeBatches.Count - 1; i >= 0; i--)
            {
                ActiveChainBatch batch = _activeBatches[i];
                bool requiresPower = !string.Equals(batch.chainId, "chain_fishing", StringComparison.OrdinalIgnoreCase);

                if (requiresPower && powerOut)
                {
                    batch.isPausedByPower = true;
                    continue;
                }

                batch.isPausedByPower = false;
                batch.elapsedSeconds += dt;
                if (batch.elapsedSeconds >= batch.durationSeconds)
                {
                    CompleteBatchAtIndex(i);
                }
            }
        }

        /// <summary>
        /// Indexes all 11 production chains and their recipes from recipes.json via GameDataRegistry.
        /// </summary>
        public void InitializeChainsFromRegistry()
        {
            _chainsById.Clear();
            _orderedChains.Clear();

            for (int i = 0; i < AllChainIds.Length; i++)
            {
                string cid = AllChainIds[i];
                var summary = new ProductionChainSummary
                {
                    chainId = cid,
                    displayName = FormatChainDisplayName(cid)
                };
                _chainsById[cid] = summary;
                _orderedChains.Add(summary);
            }

            var reg = GameDataRegistry.Instance;
            if (reg == null) return;
            if (!reg.IsLoaded) reg.LoadAllData();
            if (reg.RecipesData == null || reg.RecipesData.recipes == null) return;

            for (int i = 0; i < reg.RecipesData.recipes.Count; i++)
            {
                RecipeDef rec = reg.RecipesData.recipes[i];
                if (rec == null || string.IsNullOrEmpty(rec.id)) continue;

                string cid = string.IsNullOrEmpty(rec.chainId) ? "chain_verdis" : rec.chainId;
                if (!_chainsById.TryGetValue(cid, out var summary))
                {
                    summary = new ProductionChainSummary
                    {
                        chainId = cid,
                        displayName = FormatChainDisplayName(cid)
                    };
                    _chainsById[cid] = summary;
                    _orderedChains.Add(summary);
                }

                summary.recipeIds.Add(rec.id);
                summary.recipeCount = summary.recipeIds.Count;
            }
        }

        public ProductionChainSummary GetChainSummary(string chainId)
        {
            if (_orderedChains.Count == 0) InitializeChainsFromRegistry();
            if (string.IsNullOrEmpty(chainId)) return null;
            return _chainsById.TryGetValue(chainId, out var s) ? s : null;
        }

        public List<RecipeDef> GetRecipesForChain(string chainId)
        {
            var result = new List<RecipeDef>();
            var reg = GameDataRegistry.Instance;
            if (reg == null) return result;
            if (!reg.IsLoaded) reg.LoadAllData();
            if (reg.RecipesData == null || reg.RecipesData.recipes == null) return result;

            for (int i = 0; i < reg.RecipesData.recipes.Count; i++)
            {
                var r = reg.RecipesData.recipes[i];
                if (r != null && string.Equals(r.chainId, chainId, StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(r);
                }
            }
            return result;
        }

        /// <summary>
        /// Starts a data-driven production batch for any recipe across all 11 chains.
        /// </summary>
        public ActiveChainBatch StartChainRecipe(string recipeId, int machineTier = 1)
        {
            if (_orderedChains.Count == 0) InitializeChainsFromRegistry();

            var reg = GameDataRegistry.Instance;
            if (reg == null) return null;
            if (!reg.IsLoaded) reg.LoadAllData();

            RecipeDef recipe = reg.GetRecipe(recipeId);
            if (recipe == null)
            {
                Debug.LogWarning($"[FullProductionChainsManager] Recipe not found: {recipeId}");
                return null;
            }

            float duration = maxBatchDurationOverrideSeconds > 0f
                ? Mathf.Min(recipe.durationSeconds, maxBatchDurationOverrideSeconds)
                : Mathf.Max(1f, recipe.durationSeconds);

            float tierSpeed = 1f + Mathf.Max(0, machineTier - 1) * 0.2f;
            duration = Mathf.Max(1f, duration / tierSpeed);

            _batchCounter++;
            var batch = new ActiveChainBatch
            {
                batchId = $"BATCH-{_batchCounter:D4}",
                chainId = string.IsNullOrEmpty(recipe.chainId) ? "chain_verdis" : recipe.chainId,
                recipeId = recipe.id,
                stationCategory = recipe.stationCategory,
                elapsedSeconds = 0f,
                durationSeconds = duration,
                qualityStars = Mathf.Clamp(recipe.qualityBase + Mathf.Max(0, machineTier - 1), 1, 5),
                isPausedByPower = false,
                isCompleted = false
            };

            if (recipe.outputs != null)
            {
                for (int i = 0; i < recipe.outputs.Count; i++)
                {
                    batch.outputs.Add(new RecipeItemAmount
                    {
                        itemId = recipe.outputs[i].itemId,
                        qty = recipe.outputs[i].qty
                    });
                }
            }

            _activeBatches.Add(batch);
            if (_chainsById.TryGetValue(batch.chainId, out var summary))
            {
                summary.activeBatchCount++;
            }

            if (recipe.heatDelta > 0f && ServerAuthorityBus.Instance != null)
            {
                ServerAuthorityBus.Instance.AddHeat(ServerAuthorityBus.Instance.LocalClientId, recipe.heatDelta * 0.25f);
            }

            OnChainBatchStarted?.Invoke(batch);
            return batch;
        }

        /// <summary>
        /// Convenience method to start the first recipe of a given chain (used by ProductionDashboardApp or automation).
        /// </summary>
        public ActiveChainBatch StartDefaultBatchForChain(string chainId, int machineTier = 1)
        {
            var summary = GetChainSummary(chainId);
            if (summary == null || summary.recipeIds.Count == 0) return null;
            return StartChainRecipe(summary.recipeIds[0], machineTier);
        }

        private void CompleteBatchAtIndex(int index)
        {
            ActiveChainBatch batch = _activeBatches[index];
            _activeBatches.RemoveAt(index);

            batch.elapsedSeconds = batch.durationSeconds;
            batch.isCompleted = true;
            _completedBatches.Add(batch);

            if (_chainsById.TryGetValue(batch.chainId, out var summary))
            {
                summary.activeBatchCount = Mathf.Max(0, summary.activeBatchCount - 1);
                summary.completedBatchCount++;
            }

            string outDesc = batch.outputs.Count > 0
                ? $"{batch.outputs[0].qty}x {batch.outputs[0].itemId}"
                : batch.recipeId;

            NotificationService.Instance?.PushNotification(
                "ch_production",
                "batch_done_" + batch.chainId,
                "Production Batch Complete",
                $"{FormatChainDisplayName(batch.chainId)}: {outDesc} ({batch.qualityStars}★) ready.",
                NotificationPriority.Low,
                requiresSignal: false,
                targetAppId: "app_production");

            SimpleAudioPlayer.PlaySfx2D("SFX_Machine_Batch_Done");
            OnChainBatchCompleted?.Invoke(batch);
        }

        public static string FormatChainDisplayName(string chainId)
        {
            switch (chainId)
            {
                case "chain_verdis": return "Verdis Botanical";
                case "chain_powder": return "Mineral Powder";
                case "chain_crystal": return "Synth Crystal";
                case "chain_tablets": return "Press Tablets";
                case "chain_energy_drink": return "Neon Energy";
                case "chain_spirits": return "Craft Spirits";
                case "chain_cigars": return "Artisan Cigars";
                case "chain_apparel": return "Street Apparel";
                case "chain_electronics": return "Refurb Electronics";
                case "chain_antiques": return "Restored Antiques";
                case "chain_fishing": return "Harbor Fishing";
                default: return chainId ?? "Unknown Chain";
            }
        }
    }
}
