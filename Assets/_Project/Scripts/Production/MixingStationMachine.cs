using System;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.Production
{
    [Serializable]
    public class MixedProductVariant
    {
        public string baseItemId;
        public string additiveItemId;
        public string outputItemId;
        public string customVariantName;
        [Range(1, 5)] public int starQuality = 1;
        public string colorTintHex = "#52E5A8";
        public float calculatedRetailPrice = 50f;
        public string effectTag = "";
        public int quantity = 2;
    }

    /// <summary>
    /// Mixing Station (e.g. MCH_MixingStation_T2).
    /// Spins Mixer_Blade_Pivot, triggers FPS_Mix_Pour, and mixes base product + additive using recipes.json mixingRules
    /// to produce a custom-named variant (customVariantName, starQuality 1..5, colorTintHex, calculatedRetailPrice).
    /// </summary>
    public class MixingStationMachine : MachineInteractable
    {
        [Header("Mixing Hardware")]
        public Transform Mixer_Blade_Pivot;
        public float bladeSpinSpeedDegPerSec = 540f;
        public float mixDurationSeconds = 8f;

        [Header("Runtime Mix State")]
        public bool isMixing = false;
        public bool hasOutputReady = false;
        public float mixElapsed = 0f;
        public MixedProductVariant currentVariant;

        public event Action<MixingStationMachine, MixedProductVariant> OnMixStarted;
        public event Action<MixingStationMachine, MixedProductVariant> OnMixCompleted;

        public override string InteractionPrompt
        {
            get
            {
                if (hasOutputReady && currentVariant != null)
                {
                    return $"[E] Collect '{currentVariant.customVariantName}' ({currentVariant.starQuality}★ | ${currentVariant.calculatedRetailPrice:F0})";
                }
                if (isMixing)
                {
                    int pct = Mathf.RoundToInt(Mathf.Clamp01(mixElapsed / Mathf.Max(0.1f, mixDurationSeconds)) * 100f);
                    return $"{displayName}: Mixing ({pct}%)";
                }
                return $"[E] Mix Base Product + Additive ({displayName})";
            }
        }

        protected override void Awake()
        {
            if (string.IsNullOrEmpty(machineId)) machineId = "mch_mixing_station_t2";
            if (displayName == "Production Machine") displayName = "Mixing Station T2";
            base.Awake();

            if (Mixer_Blade_Pivot == null)
            {
                Mixer_Blade_Pivot = FindChildRecursive(transform, "Mixer_Blade_Pivot")
                                 ?? FindChildRecursive(transform, "Blade_Pivot")
                                 ?? FindChildRecursive(transform, "Mixer_Pivot");
            }
        }

        private void Update()
        {
            if (!isMixing || !isPowered) return;

            if (Mixer_Blade_Pivot != null)
            {
                Mixer_Blade_Pivot.Rotate(Vector3.up, bladeSpinSpeedDegPerSec * Time.deltaTime, Space.Self);
            }

            mixElapsed += Time.deltaTime;
            if (mixElapsed >= mixDurationSeconds)
            {
                isMixing = false;
                isRunning = false;
                hasOutputReady = true;
                SimpleAudioPlayer.PlaySfx3D("SFX_Machine_Batch_Done", transform.position);
                OnMixCompleted?.Invoke(this, currentVariant);
                NotifyStateChanged();
            }
        }

        public override void Interact(GameObject interactor)
        {
            if (!TryClaimMachineLock(out _)) return;

            try
            {
                if (hasOutputReady)
                {
                    CollectMixedProduct(interactor);
                }
                else if (!isMixing)
                {
                    TryAutoMixFromInteractor(interactor);
                }
            }
            finally
            {
                ReleaseMachineLock();
            }
        }

        public bool TryAutoMixFromInteractor(GameObject interactor)
        {
            var reg = GameDataRegistry.Instance;
            if (reg == null) return false;
            if (!reg.IsLoaded) reg.LoadAllData();

            bool hasInv = FindInventoryComponent(interactor) != null;

            if (reg.RecipesData != null && reg.RecipesData.mixingRules != null)
            {
                foreach (var rule in reg.RecipesData.mixingRules)
                {
                    if (hasInv && !HasInventoryItem(interactor, rule.additiveItemId, 1))
                        continue;

                    foreach (var baseId in rule.validBaseItems)
                    {
                        if (!hasInv || HasInventoryItem(interactor, baseId, 1))
                        {
                            return StartMix(interactor, baseId, rule.additiveItemId, baseQuality: 2);
                        }
                    }
                }
            }

            // Fallback demo mix if no inventory component attached
            if (!hasInv)
            {
                return StartMix(interactor, "cured_verdis", "mint_essence", baseQuality: 2);
            }

            SimpleAudioPlayer.PlaySfx3D("SFX_Machine_Fault_Buzz", transform.position);
            return false;
        }

        public bool StartMix(GameObject interactor, string baseItemId, string additiveItemId, int baseQuality = 2)
        {
            if (isMixing || hasOutputReady) return false;

            var reg = GameDataRegistry.Instance;
            if (reg == null) return false;
            if (!reg.IsLoaded) reg.LoadAllData();

            MixingRuleDef rule = reg.GetMixingRuleForAdditive(additiveItemId);
            if (rule == null)
            {
                SimpleAudioPlayer.PlaySfx3D("SFX_Machine_Fault_Buzz", transform.position);
                return false;
            }

            if (rule.validBaseItems != null && rule.validBaseItems.Count > 0 && !rule.validBaseItems.Contains(baseItemId))
            {
                SimpleAudioPlayer.PlaySfx3D("SFX_Machine_Fault_Buzz", transform.position);
                return false;
            }

            if (FindInventoryComponent(interactor) != null)
            {
                if (!HasInventoryItem(interactor, baseItemId, 1) || !HasInventoryItem(interactor, additiveItemId, 1))
                {
                    SimpleAudioPlayer.PlaySfx3D("SFX_Machine_Fault_Buzz", transform.position);
                    return false;
                }
                TryConsumeInventoryItem(interactor, baseItemId, 1, allowFallbackIfNoInventory: false);
                TryConsumeInventoryItem(interactor, additiveItemId, 1, allowFallbackIfNoInventory: false);
            }

            currentVariant = ComputeVariant(reg, baseItemId, additiveItemId, rule, baseQuality, tier);
            mixElapsed = 0f;
            isMixing = true;
            isRunning = true;
            hasOutputReady = false;

            TriggerFpsAnimation(interactor, "FPS_Mix_Pour");
            SimpleAudioPlayer.PlaySfx3D("SFX_Mix_Pour_Liquid", transform.position);
            SimpleAudioPlayer.PlaySfx3D("SFX_Mix_Blend_Hum", transform.position);
            OnMixStarted?.Invoke(this, currentVariant);
            NotifyStateChanged();
            return true;
        }

        public bool CollectMixedProduct(GameObject interactor)
        {
            if (!hasOutputReady || currentVariant == null) return false;

            TryGiveInventoryItem(
                interactor,
                currentVariant.outputItemId,
                currentVariant.quantity,
                currentVariant.starQuality,
                currentVariant.customVariantName,
                currentVariant.colorTintHex,
                currentVariant.calculatedRetailPrice);

            TriggerFpsAnimation(interactor, "FPS_Interact_Deposit");
            SimpleAudioPlayer.PlaySfx3D("SFX_Depot_Drop_Item", transform.position);

            hasOutputReady = false;
            currentVariant = null;
            NotifyStateChanged();
            return true;
        }

        public static MixedProductVariant ComputeVariant(
            GameDataRegistry reg,
            string baseItemId,
            string additiveItemId,
            MixingRuleDef rule,
            int baseQuality,
            int machineTier)
        {
            ItemDef baseDef = reg.GetItem(baseItemId);
            float basePrice = baseDef != null && baseDef.basePrice > 0f ? baseDef.basePrice : 45f;

            int starQuality = Mathf.Clamp(baseQuality + rule.qualityBonus + Mathf.Max(0, machineTier - 2), 1, 5);
            float qualityPriceFactor = 1f + (starQuality - 1) * 0.12f;
            float retailPrice = Mathf.Round(basePrice * Mathf.Max(1f, rule.priceMultiplier) * qualityPriceFactor);

            string prefix = ResolveLocalizedOrReadable(rule.namePrefixKey);
            string suffix = ResolveLocalizedOrReadable(rule.nameSuffixKey);
            string baseShort = baseItemId.Contains("verdis") ? "Verdis"
                             : baseItemId.Contains("crystal") ? "Crystal"
                             : baseItemId.Contains("powder") ? "Powder"
                             : "Blend";

            string customName = $"{prefix} {baseShort} {suffix}".Trim();
            string outputItemId = baseItemId.Contains("verdis") ? "mixed_verdis" : baseItemId;

            return new MixedProductVariant
            {
                baseItemId = baseItemId,
                additiveItemId = additiveItemId,
                outputItemId = outputItemId,
                customVariantName = customName,
                starQuality = starQuality,
                colorTintHex = string.IsNullOrEmpty(rule.colorTintHex) ? "#52E5A8" : rule.colorTintHex,
                calculatedRetailPrice = retailPrice,
                effectTag = rule.effectTag,
                quantity = 2
            };
        }

        private static string ResolveLocalizedOrReadable(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            string loc = LocalizationManager.GetText(key);
            if (!string.IsNullOrEmpty(loc) && loc != key) return loc;

            // Convert "mix.prefix.cool_mint" -> "Cool Mint"
            int lastDot = key.LastIndexOf('.');
            string raw = lastDot >= 0 ? key.Substring(lastDot + 1) : key;
            string[] parts = raw.Split('_');
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length > 0)
                    parts[i] = char.ToUpperInvariant(parts[i][0]) + parts[i].Substring(1);
            }
            return string.Join(" ", parts);
        }
    }
}
