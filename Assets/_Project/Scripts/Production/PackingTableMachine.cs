using System;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.Production
{
    /// <summary>
    /// Packing Table (e.g. MCH_SpeedBagTable_T2 / MCH_WoodPrepTable_T1).
    /// Triggers FPS_Pack_Bag and packs loose/mixed product into sellable bagged/jarred product ready to sell at NPC doors.
    /// </summary>
    public class PackingTableMachine : MachineInteractable
    {
        [Header("Packing Configuration")]
        public float packDurationSeconds = 2.0f;
        public bool preferJarIfAvailable = false;

        [Header("Runtime Packing State")]
        public bool isPacking = false;
        public float packElapsed = 0f;
        public string lastPackedItemId = "";
        public int lastPackedQty = 0;

        private string _pendingOutputId;
        private int _pendingOutputQty;
        private int _pendingQuality;
        private string _pendingCustomName;
        private string _pendingColorHex;
        private float _pendingPrice;
        private GameObject _pendingInteractor;

        public event Action<PackingTableMachine, string, int, int> OnProductPacked;

        public override string InteractionPrompt
        {
            get
            {
                if (isPacking)
                {
                    int pct = Mathf.RoundToInt(Mathf.Clamp01(packElapsed / Mathf.Max(0.1f, packDurationSeconds)) * 100f);
                    return $"{displayName}: Packing ({pct}%)";
                }
                return $"[E] Pack Product into Sellable Bags ({displayName})";
            }
        }

        protected override void Awake()
        {
            if (string.IsNullOrEmpty(machineId)) machineId = "mch_speed_bag_table_t2";
            if (displayName == "Production Machine") displayName = "Packing Table";
            base.Awake();
        }

        private void Update()
        {
            if (!isPacking) return;

            float tierSpeed = 1f + (tier - 1) * 0.25f;
            packElapsed += Time.deltaTime * tierSpeed;
            if (packElapsed >= packDurationSeconds)
            {
                CompletePacking();
            }
        }

        public override void Interact(GameObject interactor)
        {
            if (isPacking) return;
            if (!TryClaimMachineLock(out _)) return;

            try
            {
                TryStartPacking(interactor);
            }
            finally
            {
                ReleaseMachineLock();
            }
        }

        public bool TryStartPacking(GameObject interactor, MixedProductVariant customVariant = null)
        {
            if (isPacking) return false;

            var reg = GameDataRegistry.Instance;
            if (reg != null && !reg.IsLoaded) reg.LoadAllData();

            bool hasInv = FindInventoryComponent(interactor) != null;

            string sourceItemId = null;
            string containerItemId = "baggie_pack";
            string outputItemId = "bagged_verdis";
            int consumeQty = 2;
            int outputQty = 2;
            int quality = 2;
            string customName = customVariant != null ? customVariant.customVariantName : "";
            string colorHex = customVariant != null ? customVariant.colorTintHex : "";
            float price = customVariant != null ? customVariant.calculatedRetailPrice : 0f;

            if (customVariant != null)
            {
                sourceItemId = customVariant.outputItemId;
                quality = customVariant.starQuality;
            }
            else if (hasInv)
            {
                // Prioritize mixed_verdis -> cured_verdis -> refined_powder -> pure_crystal
                if (HasInventoryItem(interactor, "mixed_verdis", 2))
                {
                    sourceItemId = "mixed_verdis";
                    quality = 4;
                    if (preferJarIfAvailable && HasInventoryItem(interactor, "glass_jar", 1) && HasInventoryItem(interactor, "mixed_verdis", 3))
                    {
                        containerItemId = "glass_jar";
                        outputItemId = "jarred_verdis";
                        consumeQty = 3;
                        outputQty = 1;
                    }
                    else
                    {
                        outputItemId = "bagged_verdis";
                    }
                }
                else if (HasInventoryItem(interactor, "cured_verdis", 2))
                {
                    sourceItemId = "cured_verdis";
                    outputItemId = "bagged_verdis";
                    quality = 3;
                }
                else if (HasInventoryItem(interactor, "dried_verdis", 2))
                {
                    sourceItemId = "dried_verdis";
                    outputItemId = "bagged_verdis";
                    quality = 2;
                }
                else if (HasInventoryItem(interactor, "refined_powder", 2))
                {
                    sourceItemId = "refined_powder";
                    outputItemId = "packed_powder";
                    quality = 3;
                }
                else if (HasInventoryItem(interactor, "pure_crystal", 2))
                {
                    sourceItemId = "pure_crystal";
                    outputItemId = "packed_crystal";
                    quality = 4;
                }
                else
                {
                    SimpleAudioPlayer.PlaySfx3D("SFX_Machine_Fault_Buzz", transform.position);
                    return false;
                }

                // Consume product and optional baggie_pack/glass_jar
                TryConsumeInventoryItem(interactor, sourceItemId, consumeQty, allowFallbackIfNoInventory: false);
                if (HasInventoryItem(interactor, containerItemId, 1))
                {
                    TryConsumeInventoryItem(interactor, containerItemId, 1, allowFallbackIfNoInventory: false);
                }
            }
            else
            {
                // Sandbox fallback when no InventorySystem attached
                sourceItemId = "mixed_verdis";
                outputItemId = "bagged_verdis";
                quality = 3;
            }

            _pendingInteractor = interactor;
            _pendingOutputId = outputItemId;
            _pendingOutputQty = outputQty;
            _pendingQuality = Mathf.Clamp(quality, 1, 5);
            _pendingCustomName = customName;
            _pendingColorHex = colorHex;
            _pendingPrice = price;

            packElapsed = 0f;
            isPacking = true;
            isRunning = true;

            TriggerFpsAnimation(interactor, "FPS_Pack_Bag");
            SimpleAudioPlayer.PlaySfx3D(containerItemId == "glass_jar" ? "SFX_Pack_Jar_Lid" : "SFX_Pack_Bag_Zip", transform.position);
            NotifyStateChanged();
            return true;
        }

        private void CompletePacking()
        {
            isPacking = false;
            isRunning = false;

            TryGiveInventoryItem(
                _pendingInteractor,
                _pendingOutputId,
                _pendingOutputQty,
                _pendingQuality,
                _pendingCustomName,
                _pendingColorHex,
                _pendingPrice);

            lastPackedItemId = _pendingOutputId;
            lastPackedQty = _pendingOutputQty;

            SimpleAudioPlayer.PlaySfx3D("SFX_Machine_Batch_Done", transform.position);
            OnProductPacked?.Invoke(this, _pendingOutputId, _pendingOutputQty, _pendingQuality);
            NotifyStateChanged();
        }
    }
}
