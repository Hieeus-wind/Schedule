using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.Production
{
    public enum ProcessingState
    {
        Idle,
        Processing,
        OutputReady
    }

    /// <summary>
    /// Handles drying/curing (raw_verdis -> dried_verdis -> cured_verdis) and generic recipe execution from recipes.json.
    /// </summary>
    public class ProcessingMachine : MachineInteractable
    {
        [Header("Processing Configuration")]
        public string stationCategory = "processing";
        public string defaultRecipeId = "rec_dry_verdis";
        public List<string> supportedRecipeIds = new List<string> { "rec_dry_verdis", "rec_cure_verdis" };
        public float speedMultiplier = 1.0f;
        [Tooltip("Cap duration for faster vertical slice playtesting (0 = use full recipe durationSeconds).")]
        public float maxDurationOverrideSeconds = 20f;

        [Header("Runtime State")]
        public ProcessingState state = ProcessingState.Idle;
        public string activeRecipeId = "";
        public float elapsedSeconds = 0f;
        public float targetDurationSeconds = 15f;
        public int outputQuality = 2;

        private RecipeDef _activeRecipe;

        public event Action<ProcessingMachine, RecipeDef> OnBatchStarted;
        public event Action<ProcessingMachine, RecipeDef> OnBatchCompleted;

        public float NormalizedProgress => targetDurationSeconds > 0.01f
            ? Mathf.Clamp01(elapsedSeconds / targetDurationSeconds)
            : 0f;

        public override string InteractionPrompt
        {
            get
            {
                switch (state)
                {
                    case ProcessingState.Idle:
                        return $"[E] Load {displayName} (Dry/Cure/Process)";
                    case ProcessingState.Processing:
                        return $"{displayName}: Processing {activeRecipeId} ({Mathf.RoundToInt(NormalizedProgress * 100f)}%)";
                    case ProcessingState.OutputReady:
                        string outName = _activeRecipe != null && _activeRecipe.outputs.Count > 0
                            ? _activeRecipe.outputs[0].itemId
                            : "Processed Product";
                        return $"[E] Collect {outName} from {displayName}";
                    default:
                        return base.InteractionPrompt;
                }
            }
        }

        protected override void Awake()
        {
            if (string.IsNullOrEmpty(machineId)) machineId = "mch_drying_rack_t1";
            if (displayName == "Production Machine") displayName = "Drying & Curing Rack";
            base.Awake();
        }

        private void Update()
        {
            if (state != ProcessingState.Processing || !isPowered) return;

            float tierSpeed = 1f + (tier - 1) * 0.2f;
            elapsedSeconds += Time.deltaTime * Mathf.Max(0.1f, speedMultiplier) * tierSpeed;
            if (elapsedSeconds >= targetDurationSeconds)
            {
                elapsedSeconds = targetDurationSeconds;
                state = ProcessingState.OutputReady;
                isRunning = false;
                SimpleAudioPlayer.PlaySfx3D("SFX_Machine_Batch_Done", transform.position);
                OnBatchCompleted?.Invoke(this, _activeRecipe);
                NotifyStateChanged();
            }
        }

        public override void Interact(GameObject interactor)
        {
            if (!TryClaimMachineLock(out _)) return;

            try
            {
                if (state == ProcessingState.OutputReady)
                {
                    CollectOutput(interactor);
                }
                else if (state == ProcessingState.Idle)
                {
                    TryStartBestRecipe(interactor);
                }
            }
            finally
            {
                ReleaseMachineLock();
            }
        }

        public bool TryStartBestRecipe(GameObject interactor)
        {
            var reg = GameDataRegistry.Instance;
            if (reg == null) return false;
            if (!reg.IsLoaded) reg.LoadAllData();

            RecipeDef chosen = SelectBestRecipeForInteractor(reg, interactor);
            if (chosen == null)
            {
                SimpleAudioPlayer.PlaySfx3D("SFX_Machine_Fault_Buzz", transform.position);
                return false;
            }

            return StartRecipe(interactor, chosen);
        }

        public bool StartRecipe(GameObject interactor, RecipeDef recipe)
        {
            if (recipe == null || state != ProcessingState.Idle) return false;

            // Validate & consume inputs if player has an InventorySystem
            if (FindInventoryComponent(interactor) != null)
            {
                foreach (var inp in recipe.inputs)
                {
                    if (!HasInventoryItem(interactor, inp.itemId, inp.qty))
                    {
                        SimpleAudioPlayer.PlaySfx3D("SFX_Machine_Fault_Buzz", transform.position);
                        return false;
                    }
                }
                foreach (var inp in recipe.inputs)
                {
                    TryConsumeInventoryItem(interactor, inp.itemId, inp.qty, allowFallbackIfNoInventory: false);
                }
            }

            _activeRecipe = recipe;
            activeRecipeId = recipe.id;
            elapsedSeconds = 0f;
            targetDurationSeconds = maxDurationOverrideSeconds > 0f
                ? Mathf.Min(recipe.durationSeconds, maxDurationOverrideSeconds)
                : Mathf.Max(1f, recipe.durationSeconds);
            outputQuality = Mathf.Clamp(recipe.qualityBase + (tier - 1), 1, 5);
            state = ProcessingState.Processing;
            isRunning = true;

            TriggerFpsAnimation(interactor, "FPS_Interact_Use");
            SimpleAudioPlayer.PlaySfx3D("SFX_Machine_Power_On", transform.position);
            OnBatchStarted?.Invoke(this, recipe);
            NotifyStateChanged();
            return true;
        }

        public bool CollectOutput(GameObject interactor)
        {
            if (state != ProcessingState.OutputReady || _activeRecipe == null) return false;

            foreach (var outItem in _activeRecipe.outputs)
            {
                TryGiveInventoryItem(interactor, outItem.itemId, outItem.qty, outputQuality);
            }

            TriggerFpsAnimation(interactor, "FPS_Interact_Deposit");
            SimpleAudioPlayer.PlaySfx3D("SFX_Depot_Drop_Item", transform.position);

            _activeRecipe = null;
            activeRecipeId = "";
            elapsedSeconds = 0f;
            state = ProcessingState.Idle;
            isRunning = false;
            NotifyStateChanged();
            return true;
        }

        private RecipeDef SelectBestRecipeForInteractor(GameDataRegistry reg, GameObject interactor)
        {
            bool hasInv = FindInventoryComponent(interactor) != null;

            // 1. Check explicitly configured supportedRecipeIds first
            if (supportedRecipeIds != null && supportedRecipeIds.Count > 0)
            {
                for (int i = 0; i < supportedRecipeIds.Count; i++)
                {
                    var rec = reg.GetRecipe(supportedRecipeIds[i]);
                    if (rec == null) continue;
                    if (!hasInv || HasAllInputs(interactor, rec)) return rec;
                }
            }

            // 2. Check all recipes matching stationCategory
            if (reg.RecipesData != null && reg.RecipesData.recipes != null)
            {
                foreach (var rec in reg.RecipesData.recipes)
                {
                    if (!string.Equals(rec.stationCategory, stationCategory, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!hasInv || HasAllInputs(interactor, rec)) return rec;
                }
            }

            // 3. Fallback to defaultRecipeId when testing without inventory
            return !hasInv ? reg.GetRecipe(defaultRecipeId) : null;
        }

        private static bool HasAllInputs(GameObject interactor, RecipeDef rec)
        {
            if (rec.inputs == null) return true;
            for (int i = 0; i < rec.inputs.Count; i++)
            {
                if (!HasInventoryItem(interactor, rec.inputs[i].itemId, rec.inputs[i].qty))
                    return false;
            }
            return true;
        }
    }
}
