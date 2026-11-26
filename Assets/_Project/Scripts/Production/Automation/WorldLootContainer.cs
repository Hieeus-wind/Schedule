using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.Production.Automation
{
    [Serializable]
    public class LootRollResult
    {
        public string itemId;
        public int quantity;
    }

    /// <summary>
    /// Phase 4.2 World Loot Container (IInteractable).
    /// Rolls weighted drops from loot_tables.json across all 10 world loot location types:
    /// dumpster, warehouse, dock_container, sewer, abandoned_house, alley_stash,
    /// garage, construction_site, office_ruin, train_yard.
    /// Enforces respawnHours, riskHeat, and server-authoritative anti-dupe locking.
    /// </summary>
    public class WorldLootContainer : MonoBehaviour, IInteractable
    {
        public static readonly string[] AllLootTableIds =
        {
            "dumpster",
            "warehouse",
            "dock_container",
            "sewer",
            "abandoned_house",
            "alley_stash",
            "garage",
            "construction_site",
            "office_ruin",
            "train_yard"
        };

        [Header("Loot Table Configuration")]
        [Tooltip("Table ID from loot_tables.json (e.g. dumpster, warehouse, dock_container, sewer, etc.).")]
        public string lootTableId = "dumpster";
        public string displayName = "Loot Container";
        public bool requiresHold = true;
        public float holdDuration = 0.8f;

        [Header("Runtime State")]
        public bool isLooted = false;
        public double respawnAtGameHour = 0.0;
        public float fallbackRespawnRealtime = 0f;

        private Renderer[] _cachedRenderers;
        private MaterialPropertyBlock _highlightBlock;
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public event Action<WorldLootContainer, List<LootRollResult>> OnContainerLooted;

        public bool IsReadyToLoot
        {
            get
            {
                if (!isLooted) return true;
                if (WorldClock.Instance != null)
                {
                    if (WorldClock.Instance.TotalGameHours >= respawnAtGameHour)
                    {
                        isLooted = false;
                        return true;
                    }
                    return false;
                }

                if (Time.realtimeSinceStartup >= fallbackRespawnRealtime)
                {
                    isLooted = false;
                    return true;
                }
                return false;
            }
        }

        public string InteractionPrompt
        {
            get
            {
                if (!IsReadyToLoot)
                {
                    return $"{displayName} (Empty — Respawning)";
                }
                return $"[Hold E] Search {displayName} ({lootTableId})";
            }
        }

        public bool RequiresHold => requiresHold;
        public float HoldDuration => holdDuration;

        private void Awake()
        {
            _cachedRenderers = GetComponentsInChildren<Renderer>(true);
            _highlightBlock = new MaterialPropertyBlock();
        }

        private void Start()
        {
            RefreshDisplayName();
        }

        public void RefreshDisplayName()
        {
            var table = GetLootTableDef();
            if (table == null) return;
            string loc = LocalizationManager.GetText(table.nameKey);
            if (!string.IsNullOrEmpty(loc) && loc != table.nameKey)
                displayName = loc;
            else
                displayName = table.id;
        }

        public LootTableDef GetLootTableDef()
        {
            var reg = GameDataRegistry.Instance;
            if (reg == null) return null;
            if (!reg.IsLoaded) reg.LoadAllData();
            if (string.IsNullOrEmpty(lootTableId)) return null;
            return reg.LootTablesById.TryGetValue(lootTableId, out var def) ? def : null;
        }

        public void Interact(GameObject interactor)
        {
            if (!IsReadyToLoot)
            {
                SimpleAudioPlayer.PlaySfx3D("SFX_Machine_Fault_Buzz", transform.position);
                return;
            }

            string lockKey = $"loot_{lootTableId}_{GetInstanceID()}";
            var bus = ServerAuthorityBus.Instance;
            if (bus != null && !bus.TryClaimLock(lockKey, bus.LocalClientId, 2.0f))
            {
                return;
            }

            try
            {
                RollAndAwardLoot(interactor);
            }
            finally
            {
                bus?.ReleaseLock(lockKey);
            }
        }

        public List<LootRollResult> RollAndAwardLoot(GameObject interactor)
        {
            var results = new List<LootRollResult>();
            LootTableDef table = GetLootTableDef();
            if (table == null || table.entries == null || table.entries.Count == 0)
            {
                Debug.LogWarning($"[WorldLootContainer] Missing loot table '{lootTableId}' in loot_tables.json.");
                return results;
            }

            int minRolls = Mathf.Max(1, table.minRolls);
            int maxRolls = Mathf.Max(minRolls, table.maxRolls);
            int rollCount = UnityEngine.Random.Range(minRolls, maxRolls + 1);

            float totalWeight = 0f;
            for (int i = 0; i < table.entries.Count; i++)
            {
                totalWeight += Mathf.Max(0f, table.entries[i].weight);
            }

            if (totalWeight <= 0f) return results;

            for (int r = 0; r < rollCount; r++)
            {
                float pick = UnityEngine.Random.Range(0f, totalWeight);
                float accum = 0f;
                LootEntryDef chosen = table.entries[table.entries.Count - 1];

                for (int i = 0; i < table.entries.Count; i++)
                {
                    accum += Mathf.Max(0f, table.entries[i].weight);
                    if (pick <= accum)
                    {
                        chosen = table.entries[i];
                        break;
                    }
                }

                int qty = UnityEngine.Random.Range(
                    Mathf.Max(1, chosen.minQty),
                    Mathf.Max(Mathf.Max(1, chosen.minQty), chosen.maxQty) + 1);

                results.Add(new LootRollResult { itemId = chosen.itemId, quantity = qty });
                TryGiveToInventory(interactor, chosen.itemId, qty);
            }

            // Apply loot table riskHeat
            if (table.riskHeat > 0f && ServerAuthorityBus.Instance != null)
            {
                ServerAuthorityBus.Instance.AddHeat(ServerAuthorityBus.Instance.LocalClientId, table.riskHeat * 0.5f);
            }

            // Start respawn timer
            isLooted = true;
            float respawnHrs = Mathf.Max(1f, table.respawnHours);
            if (WorldClock.Instance != null)
            {
                respawnAtGameHour = WorldClock.Instance.TotalGameHours + respawnHrs;
            }
            else
            {
                fallbackRespawnRealtime = Time.realtimeSinceStartup + respawnHrs * 30f;
            }

            SimpleAudioPlayer.PlaySfx3D("SFX_Depot_Drop_Item", transform.position);
            OnContainerLooted?.Invoke(this, results);
            return results;
        }

        public void SetHighlighted(bool on)
        {
            if (_cachedRenderers == null || _highlightBlock == null) return;

            Color glow = on ? new Color(0.22f, 0.20f, 0.08f, 1f) : Color.black;
            for (int i = 0; i < _cachedRenderers.Length; i++)
            {
                var r = _cachedRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_highlightBlock);
                _highlightBlock.SetColor(EmissionColorId, glow);
                r.SetPropertyBlock(_highlightBlock);
            }
        }

        private static void TryGiveToInventory(GameObject interactor, string itemId, int qty)
        {
            if (interactor == null || string.IsNullOrEmpty(itemId) || qty <= 0) return;

            Component[] comps = interactor.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < comps.Length; i++)
            {
                if (comps[i] == null || comps[i].GetType().Name != "InventorySystem") continue;
                Type t = comps[i].GetType();
                MethodInfo addMethod = t.GetMethod("AddItem", new[] { typeof(string), typeof(int) })
                                    ?? t.GetMethod("TryAddItem", new[] { typeof(string), typeof(int) });
                if (addMethod != null)
                {
                    addMethod.Invoke(comps[i], new object[] { itemId, qty });
                    return;
                }

                MethodInfo richAdd = t.GetMethod("AddItem", new[] { typeof(string), typeof(int), typeof(string), typeof(int), typeof(string), typeof(float) });
                if (richAdd != null)
                {
                    richAdd.Invoke(comps[i], new object[] { itemId, qty, string.Empty, 1, string.Empty, 0f });
                    return;
                }
            }
        }
    }
}
