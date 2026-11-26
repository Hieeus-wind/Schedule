using System;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.Production
{
    public enum VerdisGrowthStage
    {
        Empty = -1,
        Stage0_Seedling = 0,
        Stage1_Sprout = 1,
        Stage2_Vegetative = 2,
        Stage3_Mature = 3
    }

    /// <summary>
    /// Full 4-stage fictional Verdis plant cultivation cycle (Stage0_Seedling -> Stage3_Mature).
    /// Driven by light, water (FPS_Tool_Watering), soil, and fertilizer; harvestable at Stage 3 (FPS_Tool_Harvest) yielding raw_verdis.
    /// </summary>
    public class GrowPotMachine : MachineInteractable
    {
        [Header("Verdis Cultivation State")]
        public VerdisGrowthStage currentStage = VerdisGrowthStage.Empty;
        [Range(0f, 1f)] public float growthProgress = 0f;
        [Range(0f, 1f)] public float waterLevel = 0f;
        [Range(0f, 1f)] public float lightLevel = 0.75f;
        public bool hasSoil = false;
        public bool hasSeeds = false;
        public bool hasFertilizer = false;

        [Header("Cycle Tuning")]
        public float fullCycleDurationSeconds = 60f;
        public float waterDrainPerSecond = 0.012f;
        public float lightSearchRadius = 4.5f;
        public int baseHarvestYield = 4;

        [Header("Optional Stage Visuals (Auto-generated if unassigned)")]
        public GameObject stage0Visual;
        public GameObject stage1Visual;
        public GameObject stage2Visual;
        public GameObject stage3Visual;

        public event Action<GrowPotMachine, VerdisGrowthStage> OnStageChanged;
        public event Action<GrowPotMachine, int, int> OnHarvested;

        public override string InteractionPrompt
        {
            get
            {
                switch (currentStage)
                {
                    case VerdisGrowthStage.Empty:
                        return $"[E] Plant Verdis ({displayName})";
                    case VerdisGrowthStage.Stage3_Mature:
                        return $"[E] Harvest Mature Verdis ({baseHarvestYield}x Raw Verdis)";
                    default:
                        string waterHint = waterLevel < 0.7f ? " - [E] Water Plant" : " - Growing";
                        int pct = Mathf.RoundToInt(growthProgress * 100f);
                        return $"Verdis {currentStage} ({pct}% | Water {Mathf.RoundToInt(waterLevel * 100f)}%){waterHint}";
                }
            }
        }

        protected override void Awake()
        {
            if (string.IsNullOrEmpty(machineId)) machineId = "mch_grow_pot_t1";
            if (displayName == "Production Machine") displayName = "Verdis Grow Pot";
            base.Awake();
            EnsureStageVisuals();
            UpdateStageVisuals();
        }

        protected override void Start()
        {
            base.Start();
            var reg = GameDataRegistry.Instance;
            if (reg != null && reg.IsLoaded)
            {
                var rec = reg.GetRecipe("rec_grow_verdis");
                if (rec != null && rec.outputs != null && rec.outputs.Count > 0)
                {
                    baseHarvestYield = Mathf.Max(1, rec.outputs[0].qty);
                }
            }
        }

        private void Update()
        {
            if (currentStage == VerdisGrowthStage.Empty || currentStage == VerdisGrowthStage.Stage3_Mature)
                return;

            AdvanceGrowth(Time.deltaTime);
        }

        public void AdvanceGrowth(float deltaSeconds)
        {
            if (currentStage == VerdisGrowthStage.Empty || currentStage == VerdisGrowthStage.Stage3_Mature)
                return;

            RefreshLightLevel();

            if (waterLevel > 0.01f)
            {
                float fertMultiplier = hasFertilizer ? 1.35f : 1.0f;
                float tierMultiplier = 1f + (tier - 1) * 0.15f;
                float lightFactor = Mathf.Clamp(lightLevel, 0.2f, 1.5f);
                float waterFactor = Mathf.Lerp(0.35f, 1.0f, waterLevel);

                float rate = (deltaSeconds / Mathf.Max(5f, fullCycleDurationSeconds)) * fertMultiplier * tierMultiplier * lightFactor * waterFactor;
                growthProgress = Mathf.Clamp01(growthProgress + rate);
                waterLevel = Mathf.Clamp01(waterLevel - waterDrainPerSecond * deltaSeconds);
            }

            VerdisGrowthStage nextStage = ComputeStageFromProgress(growthProgress);
            if (nextStage != currentStage)
            {
                currentStage = nextStage;
                UpdateStageVisuals();
                OnStageChanged?.Invoke(this, currentStage);
                if (currentStage == VerdisGrowthStage.Stage3_Mature)
                {
                    SimpleAudioPlayer.PlaySfx3D("SFX_Machine_Batch_Done", transform.position);
                }
                NotifyStateChanged();
            }
        }

        public override void Interact(GameObject interactor)
        {
            if (!TryClaimMachineLock(out _)) return;

            try
            {
                if (currentStage == VerdisGrowthStage.Empty)
                {
                    PlantVerdis(interactor);
                }
                else if (currentStage == VerdisGrowthStage.Stage3_Mature)
                {
                    HarvestVerdis(interactor);
                }
                else
                {
                    TendVerdis(interactor);
                }
            }
            finally
            {
                ReleaseMachineLock();
            }
        }

        public bool PlantVerdis(GameObject interactor)
        {
            // Consume soil & seeds if player has them (or allow vertical-slice sandbox planting if no inventory attached)
            bool consumedSoil = TryConsumeInventoryItem(interactor, "potting_soil", 1, allowFallbackIfNoInventory: true);
            bool consumedSeeds = TryConsumeInventoryItem(interactor, "verdis_seeds", 1, allowFallbackIfNoInventory: true);

            if (!consumedSoil || !consumedSeeds)
            {
                // Still allow planting if player has seeds only in vertical-slice testing, else buzz
                if (!consumedSeeds)
                {
                    SimpleAudioPlayer.PlaySfx3D("SFX_Machine_Fault_Buzz", transform.position);
                    return false;
                }
            }

            hasSoil = true;
            hasSeeds = true;
            hasFertilizer = TryConsumeInventoryItem(interactor, "growth_fertilizer", 1, allowFallbackIfNoInventory: false);
            waterLevel = 0.65f;
            growthProgress = 0.01f;
            currentStage = VerdisGrowthStage.Stage0_Seedling;
            isRunning = true;

            TriggerFpsAnimation(interactor, "FPS_Interact_Use");
            SimpleAudioPlayer.PlaySfx3D("SFX_Farm_Soil_Scoop", transform.position);
            UpdateStageVisuals();
            OnStageChanged?.Invoke(this, currentStage);
            NotifyStateChanged();
            return true;
        }

        public void TendVerdis(GameObject interactor)
        {
            if (!hasFertilizer && HasInventoryItem(interactor, "growth_fertilizer", 1))
            {
                if (TryConsumeInventoryItem(interactor, "growth_fertilizer", 1, allowFallbackIfNoInventory: false))
                {
                    hasFertilizer = true;
                }
            }

            waterLevel = 1.0f;
            TriggerFpsAnimation(interactor, "FPS_Tool_Watering");
            SimpleAudioPlayer.PlaySfx3D("SFX_Farm_Water_Pour", transform.position);
            NotifyStateChanged();
        }

        public bool HarvestVerdis(GameObject interactor)
        {
            if (currentStage != VerdisGrowthStage.Stage3_Mature) return false;

            int quality = ComputeHarvestQuality();
            int yieldQty = baseHarvestYield + (hasFertilizer ? 1 : 0);

            TryGiveInventoryItem(interactor, "raw_verdis", yieldQty, quality);
            TriggerFpsAnimation(interactor, "FPS_Tool_Harvest");
            SimpleAudioPlayer.PlaySfx3D("SFX_Farm_Harvest_Snip", transform.position);

            // Reset pot for next cycle
            currentStage = VerdisGrowthStage.Empty;
            growthProgress = 0f;
            waterLevel = 0f;
            hasSoil = false;
            hasSeeds = false;
            hasFertilizer = false;
            isRunning = false;

            UpdateStageVisuals();
            OnHarvested?.Invoke(this, yieldQty, quality);
            OnStageChanged?.Invoke(this, currentStage);
            NotifyStateChanged();
            return true;
        }

        private int ComputeHarvestQuality()
        {
            int q = 1;
            if (hasFertilizer) q += 1;
            if (lightLevel >= 0.9f) q += 1;
            if (tier >= 2) q += 1;
            return Mathf.Clamp(q, 1, 5);
        }

        private static VerdisGrowthStage ComputeStageFromProgress(float progress)
        {
            if (progress >= 1.0f) return VerdisGrowthStage.Stage3_Mature;
            if (progress >= 0.66f) return VerdisGrowthStage.Stage2_Vegetative;
            if (progress >= 0.33f) return VerdisGrowthStage.Stage1_Sprout;
            return VerdisGrowthStage.Stage0_Seedling;
        }

        private void RefreshLightLevel()
        {
            // Check nearby grow lights (any powered cultivation machine with power > 0)
            float bestLight = 0.65f;
            Collider[] hits = Physics.OverlapSphere(transform.position, lightSearchRadius);
            for (int i = 0; i < hits.Length; i++)
            {
                var mch = hits[i].GetComponentInParent<MachineInteractable>();
                if (mch != null && mch != this && mch.isPowered && mch.power > 0f &&
                    (mch.machineId.Contains("light") || mch.machineId.Contains("tent")))
                {
                    bestLight = Mathf.Max(bestLight, 1.0f + (mch.tier - 1) * 0.15f);
                }
            }
            lightLevel = bestLight;
        }

        private void EnsureStageVisuals()
        {
            Transform anchor = Input_Socket_01 != null ? Input_Socket_01 : transform;
            Vector3 baseOffset = Input_Socket_01 != null ? Vector3.zero : new Vector3(0f, 0.35f, 0f);

            if (stage0Visual == null) stage0Visual = CreateProceduralPlantVisual("Verdis_Stage0_Seedling", anchor, baseOffset, 0.12f, new Color(0.45f, 0.82f, 0.35f));
            if (stage1Visual == null) stage1Visual = CreateProceduralPlantVisual("Verdis_Stage1_Sprout", anchor, baseOffset, 0.24f, new Color(0.32f, 0.76f, 0.30f));
            if (stage2Visual == null) stage2Visual = CreateProceduralPlantVisual("Verdis_Stage2_Vegetative", anchor, baseOffset, 0.42f, new Color(0.22f, 0.68f, 0.28f));
            if (stage3Visual == null) stage3Visual = CreateProceduralPlantVisual("Verdis_Stage3_Mature", anchor, baseOffset, 0.62f, new Color(0.18f, 0.85f, 0.48f));
        }

        private static GameObject CreateProceduralPlantVisual(string goName, Transform parent, Vector3 localOffset, float height, Color tint)
        {
            GameObject root = new GameObject(goName);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localOffset;

            GameObject stem = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            stem.name = "Stem";
            stem.transform.SetParent(root.transform, false);
            stem.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
            stem.transform.localScale = new Vector3(height * 0.16f, height * 0.5f, height * 0.16f);
            DestroyCollider(stem);

            GameObject crown = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            crown.name = "FoliageCrown";
            crown.transform.SetParent(root.transform, false);
            crown.transform.localPosition = new Vector3(0f, height * 0.9f, 0f);
            crown.transform.localScale = new Vector3(height * 0.85f, height * 0.55f, height * 0.85f);
            DestroyCollider(crown);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (urpLit != null)
            {
                var mat = new Material(urpLit);
                mat.color = tint;
                stem.GetComponent<Renderer>().sharedMaterial = mat;
                crown.GetComponent<Renderer>().sharedMaterial = mat;
            }

            root.SetActive(false);
            return root;
        }

        private static void DestroyCollider(GameObject go)
        {
            var col = go.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }
        }

        public void UpdateStageVisuals()
        {
            if (stage0Visual != null) stage0Visual.SetActive(currentStage == VerdisGrowthStage.Stage0_Seedling);
            if (stage1Visual != null) stage1Visual.SetActive(currentStage == VerdisGrowthStage.Stage1_Sprout);
            if (stage2Visual != null) stage2Visual.SetActive(currentStage == VerdisGrowthStage.Stage2_Vegetative);
            if (stage3Visual != null) stage3Visual.SetActive(currentStage == VerdisGrowthStage.Stage3_Mature);
        }
    }
}
