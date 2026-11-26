using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using ScheduleI.Core;
using ScheduleI.Depots;
using ScheduleI.Production;
using ScheduleI.Workers;

namespace ScheduleI.World
{
    [Serializable]
    public class StringIntPair
    {
        public string key;
        public int value;
    }

    [Serializable]
    public class ClockSaveRecord
    {
        public int currentDay = 1;
        public float currentHour = 8f;
        public bool isPaused;
    }

    [Serializable]
    public class PlayerEconomySaveRecord
    {
        public ulong clientId;
        public float cleanCash = 500f;
        public float dirtyCash;
        public float heat;
        public int rank = 1;
        public List<StringIntPair> npcTrust = new List<StringIntPair>();
        public List<StringIntPair> factionReputation = new List<StringIntPair>();
        public List<string> unlocks = new List<string>();
    }

    [Serializable]
    public class GrowPotSaveRecord
    {
        public string potKey;
        public string machineId;
        public Vector3 worldPosition;
        public VerdisGrowthStage currentStage;
        public float growthProgress;
        public float waterLevel;
        public float lightLevel;
        public bool hasSoil;
        public bool hasSeeds;
        public bool hasFertilizer;
        public bool isRunning;
        public bool isPowered;
        public bool isHot;
        public string serialNumber;
    }

    [Serializable]
    public class FactionContractSaveRecord
    {
        public string contractId;
        public string factionId;
        public string dealType;
        public string itemId;
        public int targetQuantity;
        public int deliveredQuantity;
        public float cashReward;
        public int repDelta;
        public double deadlineGameHour;
        public string status;
    }

    [Serializable]
    public class GlobalSaveSnapshot
    {
        public string schemaVersion = "1.0.0";
        public string savedAtUtcIso;

        public ClockSaveRecord clock = new ClockSaveRecord();
        public List<PlayerEconomySaveRecord> playerEconomies = new List<PlayerEconomySaveRecord>();
        public List<GrowPotSaveRecord> growPots = new List<GrowPotSaveRecord>();
        public List<ActiveDepotOrder> depotOrders = new List<ActiveDepotOrder>();
        public List<PendingShopDelivery> shopDeliveries = new List<PendingShopDelivery>();
        public List<FactionContractSaveRecord> activeFactionContracts = new List<FactionContractSaveRecord>();
        public List<WorkerRuntimeState> workers = new List<WorkerRuntimeState>();
        public WorldEventSaveState worldEvents = new WorldEventSaveState();
        public WeatherSaveState weather = new WeatherSaveState();
        public RealEstateSaveState realEstate = new RealEstateSaveState();
    }

    /// <summary>
    /// Phase 5.3 Global Save/Load System.
    /// Preserves 100% state via JSON serialization/deserialization (SaveToJson/LoadFromJson & SaveToDisk/LoadFromDisk):
    /// WorldClock, ServerAuthorityBus (economy/trust/rep/unlocks), GrowPotMachine crops, OrderDepotManager orders,
    /// active faction contracts, WorkerSimulationManager workers & exact progress, WorldEventManager events,
    /// WeatherSystem, and RealEstateManager properties.
    /// </summary>
    public class GlobalSaveSystem : MonoBehaviour
    {
        public static GlobalSaveSystem Instance { get; private set; }

        [Header("Save Settings")]
        public string saveFolderName = "ScheduleISaves";
        public bool prettyPrintJson = true;

        public GlobalSaveSnapshot LastSnapshot { get; private set; }
        public List<FactionContractSaveRecord> TrackedFactionContracts { get; } = new List<FactionContractSaveRecord>();

        public event Action<string> OnGameSaved;
        public event Action<string> OnGameLoaded;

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

        // ======================== PUBLIC SAVE / LOAD API ========================

        public string SaveToJson()
        {
            var snapshot = CaptureSnapshot();
            LastSnapshot = snapshot;
            return JsonUtility.ToJson(snapshot, prettyPrintJson);
        }

        public bool LoadFromJson(string json)
        {
            if (string.IsNullOrEmpty(json))
                return false;

            GlobalSaveSnapshot snapshot;
            try
            {
                snapshot = JsonUtility.FromJson<GlobalSaveSnapshot>(json);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[GlobalSaveSystem] Failed to deserialize save JSON: {ex.Message}");
                return false;
            }

            if (snapshot == null)
                return false;

            ApplySnapshot(snapshot);
            LastSnapshot = snapshot;
            return true;
        }

        public bool SaveToDisk(string slot = "slot_01")
        {
            string safeSlot = SanitizeSlotName(slot);
            string path = GetSaveFilePath(safeSlot);
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                string json = SaveToJson();
                File.WriteAllText(path, json);
                OnGameSaved?.Invoke(safeSlot);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[GlobalSaveSystem] SaveToDisk failed ({safeSlot}): {ex.Message}");
                return false;
            }
        }

        public bool LoadFromDisk(string slot = "slot_01")
        {
            string safeSlot = SanitizeSlotName(slot);
            string path = GetSaveFilePath(safeSlot);
            if (!File.Exists(path))
                return false;

            try
            {
                string json = File.ReadAllText(path);
                bool ok = LoadFromJson(json);
                if (ok)
                    OnGameLoaded?.Invoke(safeSlot);
                return ok;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[GlobalSaveSystem] LoadFromDisk failed ({safeSlot}): {ex.Message}");
                return false;
            }
        }

        public string GetSaveFilePath(string slot = "slot_01")
        {
            string safeSlot = SanitizeSlotName(slot);
            return Path.Combine(Application.persistentDataPath, saveFolderName, safeSlot + ".json");
        }

        // ======================== CAPTURE SNAPSHOT ========================

        private GlobalSaveSnapshot CaptureSnapshot()
        {
            var snap = new GlobalSaveSnapshot
            {
                savedAtUtcIso = DateTime.UtcNow.ToString("O")
            };

            CaptureClock(snap);
            CaptureServerAuthorityBus(snap);
            CaptureGrowPots(snap);
            CaptureOrderDepotManager(snap);
            CaptureFactionContracts(snap);

            if (WorkerSimulationManager.Instance != null)
                snap.workers = WorkerSimulationManager.Instance.ExportSaveData();

            if (WorldEventManager.Instance != null)
                snap.worldEvents = WorldEventManager.Instance.ExportSaveData();

            if (WeatherSystem.Instance != null)
                snap.weather = WeatherSystem.Instance.ExportSaveData();

            if (RealEstateManager.Instance != null)
                snap.realEstate = RealEstateManager.Instance.ExportSaveData();

            return snap;
        }

        private static void CaptureClock(GlobalSaveSnapshot snap)
        {
            if (WorldClock.Instance == null) return;
            snap.clock.currentDay = WorldClock.Instance.CurrentDay;
            snap.clock.currentHour = WorldClock.Instance.CurrentHour;
            snap.clock.isPaused = WorldClock.Instance.isPaused;
        }

        private static void CaptureServerAuthorityBus(GlobalSaveSnapshot snap)
        {
            var bus = ServerAuthorityBus.Instance;
            if (bus == null) return;

            var statesField = typeof(ServerAuthorityBus).GetField("_playerStates", BindingFlags.NonPublic | BindingFlags.Instance);
            var statesDict = statesField?.GetValue(bus) as Dictionary<ulong, PlayerEconomyState>;

            if (statesDict != null && statesDict.Count > 0)
            {
                foreach (var kv in statesDict)
                {
                    snap.playerEconomies.Add(ConvertEconomyToRecord(kv.Value));
                }
            }
            else if (bus.LocalPlayerState != null)
            {
                snap.playerEconomies.Add(ConvertEconomyToRecord(bus.LocalPlayerState));
            }
        }

        private static PlayerEconomySaveRecord ConvertEconomyToRecord(PlayerEconomyState state)
        {
            var rec = new PlayerEconomySaveRecord
            {
                clientId = state.clientId,
                cleanCash = state.cleanCash,
                dirtyCash = state.dirtyCash,
                heat = state.heat,
                rank = state.rank
            };

            if (state.npcTrust != null)
            {
                foreach (var kv in state.npcTrust)
                    rec.npcTrust.Add(new StringIntPair { key = kv.Key, value = kv.Value });
            }

            if (state.factionReputation != null)
            {
                foreach (var kv in state.factionReputation)
                    rec.factionReputation.Add(new StringIntPair { key = kv.Key, value = kv.Value });
            }

            if (state.unlocks != null)
            {
                foreach (var u in state.unlocks)
                    rec.unlocks.Add(u);
            }

            return rec;
        }

        private static void CaptureGrowPots(GlobalSaveSnapshot snap)
        {
            var pots = FindObjectsByType<GrowPotMachine>(FindObjectsSortMode.None);
            for (int i = 0; i < pots.Length; i++)
            {
                var pot = pots[i];
                if (pot == null) continue;

                snap.growPots.Add(new GrowPotSaveRecord
                {
                    potKey = BuildPotKey(pot),
                    machineId = pot.machineId,
                    worldPosition = pot.transform.position,
                    currentStage = pot.currentStage,
                    growthProgress = pot.growthProgress,
                    waterLevel = pot.waterLevel,
                    lightLevel = pot.lightLevel,
                    hasSoil = pot.hasSoil,
                    hasSeeds = pot.hasSeeds,
                    hasFertilizer = pot.hasFertilizer,
                    isRunning = pot.isRunning,
                    isPowered = pot.isPowered,
                    isHot = pot.isHot,
                    serialNumber = pot.serialNumber
                });
            }
        }

        private static void CaptureOrderDepotManager(GlobalSaveSnapshot snap)
        {
            var mgr = OrderDepotManager.Instance;
            if (mgr == null) return;

            if (mgr.ActiveOrders != null)
            {
                for (int i = 0; i < mgr.ActiveOrders.Count; i++)
                {
                    if (mgr.ActiveOrders[i] != null)
                        snap.depotOrders.Add(mgr.ActiveOrders[i]);
                }
            }

            if (mgr.PendingDeliveries != null)
            {
                for (int i = 0; i < mgr.PendingDeliveries.Count; i++)
                {
                    if (mgr.PendingDeliveries[i] != null)
                        snap.shopDeliveries.Add(mgr.PendingDeliveries[i]);
                }
            }
        }

        private void CaptureFactionContracts(GlobalSaveSnapshot snap)
        {
            snap.activeFactionContracts.Clear();

            // Reflection-safe bridge to optional ScheduleI.Factions.FactionManager
            if (TryReadFactionManagerContracts(snap.activeFactionContracts))
                return;

            for (int i = 0; i < TrackedFactionContracts.Count; i++)
            {
                if (TrackedFactionContracts[i] != null)
                    snap.activeFactionContracts.Add(TrackedFactionContracts[i]);
            }
        }

        // ======================== APPLY SNAPSHOT ========================

        private void ApplySnapshot(GlobalSaveSnapshot snap)
        {
            ApplyClock(snap);
            ApplyServerAuthorityBus(snap);
            ApplyGrowPots(snap);
            ApplyOrderDepotManager(snap);
            ApplyFactionContracts(snap);

            if (WorkerSimulationManager.Instance != null)
                WorkerSimulationManager.Instance.ImportSaveData(snap.workers);

            if (WorldEventManager.Instance != null)
                WorldEventManager.Instance.ImportSaveData(snap.worldEvents);

            if (WeatherSystem.Instance != null)
                WeatherSystem.Instance.ImportSaveData(snap.weather);

            if (RealEstateManager.Instance != null)
                RealEstateManager.Instance.ImportSaveData(snap.realEstate);
        }

        private static void ApplyClock(GlobalSaveSnapshot snap)
        {
            if (WorldClock.Instance == null || snap.clock == null) return;
            WorldClock.Instance.isPaused = snap.clock.isPaused;
            WorldClock.Instance.SetTime(Mathf.Max(1, snap.clock.currentDay), snap.clock.currentHour);
        }

        private static void ApplyServerAuthorityBus(GlobalSaveSnapshot snap)
        {
            var bus = ServerAuthorityBus.Instance;
            if (bus == null || snap.playerEconomies == null) return;

            for (int i = 0; i < snap.playerEconomies.Count; i++)
            {
                var rec = snap.playerEconomies[i];
                if (rec == null) continue;

                var state = bus.GetOrCreatePlayerState(rec.clientId);
                state.cleanCash = rec.cleanCash;
                state.dirtyCash = rec.dirtyCash;
                state.heat = rec.heat;
                state.rank = rec.rank;

                state.npcTrust.Clear();
                if (rec.npcTrust != null)
                {
                    for (int t = 0; t < rec.npcTrust.Count; t++)
                    {
                        if (!string.IsNullOrEmpty(rec.npcTrust[t].key))
                            state.npcTrust[rec.npcTrust[t].key] = rec.npcTrust[t].value;
                    }
                }

                state.factionReputation.Clear();
                if (rec.factionReputation != null)
                {
                    for (int f = 0; f < rec.factionReputation.Count; f++)
                    {
                        if (!string.IsNullOrEmpty(rec.factionReputation[f].key))
                            state.factionReputation[rec.factionReputation[f].key] = rec.factionReputation[f].value;
                    }
                }

                state.unlocks.Clear();
                if (rec.unlocks != null)
                {
                    for (int u = 0; u < rec.unlocks.Count; u++)
                    {
                        if (!string.IsNullOrEmpty(rec.unlocks[u]))
                            state.unlocks.Add(rec.unlocks[u]);
                    }
                }
            }
        }

        private static void ApplyGrowPots(GlobalSaveSnapshot snap)
        {
            if (snap.growPots == null || snap.growPots.Count == 0) return;

            var pots = FindObjectsByType<GrowPotMachine>(FindObjectsSortMode.None);
            var byKey = new Dictionary<string, GrowPotMachine>(StringComparer.Ordinal);
            for (int i = 0; i < pots.Length; i++)
            {
                if (pots[i] != null)
                    byKey[BuildPotKey(pots[i])] = pots[i];
            }

            for (int i = 0; i < snap.growPots.Count; i++)
            {
                var rec = snap.growPots[i];
                if (rec == null) continue;

                GrowPotMachine target = null;
                if (!string.IsNullOrEmpty(rec.potKey) && byKey.TryGetValue(rec.potKey, out var exact))
                {
                    target = exact;
                }
                else
                {
                    // Fallback: closest pot within 0.5m
                    float bestSqr = 0.25f;
                    for (int p = 0; p < pots.Length; p++)
                    {
                        if (pots[p] == null) continue;
                        float sqr = (pots[p].transform.position - rec.worldPosition).sqrMagnitude;
                        if (sqr <= bestSqr)
                        {
                            bestSqr = sqr;
                            target = pots[p];
                        }
                    }
                }

                if (target == null) continue;

                target.currentStage = rec.currentStage;
                target.growthProgress = Mathf.Clamp01(rec.growthProgress);
                target.waterLevel = Mathf.Clamp01(rec.waterLevel);
                target.lightLevel = rec.lightLevel;
                target.hasSoil = rec.hasSoil;
                target.hasSeeds = rec.hasSeeds;
                target.hasFertilizer = rec.hasFertilizer;
                target.isRunning = rec.isRunning;
                target.isPowered = rec.isPowered;
                target.isHot = rec.isHot;
                target.serialNumber = rec.serialNumber;
                target.UpdateStageVisuals();
            }
        }

        private static void ApplyOrderDepotManager(GlobalSaveSnapshot snap)
        {
            var mgr = OrderDepotManager.Instance;
            if (mgr == null) return;

            var ordersField = typeof(OrderDepotManager).GetField("_activeOrders", BindingFlags.NonPublic | BindingFlags.Instance);
            if (ordersField?.GetValue(mgr) is List<ActiveDepotOrder> activeList)
            {
                activeList.Clear();
                if (snap.depotOrders != null)
                    activeList.AddRange(snap.depotOrders);
            }

            var deliveriesField = typeof(OrderDepotManager).GetField("_pendingDeliveries", BindingFlags.NonPublic | BindingFlags.Instance);
            if (deliveriesField?.GetValue(mgr) is List<PendingShopDelivery> deliveryList)
            {
                deliveryList.Clear();
                if (snap.shopDeliveries != null)
                    deliveryList.AddRange(snap.shopDeliveries);
            }
        }

        private void ApplyFactionContracts(GlobalSaveSnapshot snap)
        {
            TrackedFactionContracts.Clear();
            if (snap.activeFactionContracts != null)
            {
                TrackedFactionContracts.AddRange(snap.activeFactionContracts);
            }

            TryWriteFactionManagerContracts(TrackedFactionContracts);
        }

        // ======================== REFLECTION-SAFE FACTION BRIDGE ========================

        private static bool TryReadFactionManagerContracts(List<FactionContractSaveRecord> output)
        {
            Type fmType = FindTypeByName("ScheduleI.Factions.FactionManager");
            if (fmType == null) return false;

            object instance = fmType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            if (instance == null) return false;

            var prop = fmType.GetProperty("ActiveContracts", BindingFlags.Public | BindingFlags.Instance);
            if (!(prop?.GetValue(instance) is IEnumerable list)) return false;

            foreach (var item in list)
            {
                if (item == null) continue;
                Type t = item.GetType();
                output.Add(new FactionContractSaveRecord
                {
                    contractId = ReadStringMember(t, item, "contractId", "id"),
                    factionId = ReadStringMember(t, item, "factionId", null),
                    dealType = ReadStringMember(t, item, "dealType", null),
                    itemId = ReadStringMember(t, item, "itemId", null),
                    targetQuantity = ReadIntMember(t, item, "targetQuantity", "quantity"),
                    deliveredQuantity = ReadIntMember(t, item, "deliveredQuantity", null),
                    cashReward = ReadFloatMember(t, item, "cashReward", "cashValue"),
                    repDelta = ReadIntMember(t, item, "repDelta", null),
                    deadlineGameHour = ReadDoubleMember(t, item, "deadlineGameHour", "expiryHour"),
                    status = ReadStringMember(t, item, "status", "state")
                });
            }
            return true;
        }

        private static void TryWriteFactionManagerContracts(List<FactionContractSaveRecord> records)
        {
            Type fmType = FindTypeByName("ScheduleI.Factions.FactionManager");
            if (fmType == null) return;

            object instance = fmType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            if (instance == null) return;

            var importMethod = fmType.GetMethod("ImportContractsJson", BindingFlags.Public | BindingFlags.Instance);
            if (importMethod != null)
            {
                var wrapper = new FactionContractListWrapper { contracts = records };
                importMethod.Invoke(instance, new object[] { JsonUtility.ToJson(wrapper) });
            }
        }

        [Serializable]
        private class FactionContractListWrapper
        {
            public List<FactionContractSaveRecord> contracts = new List<FactionContractSaveRecord>();
        }

        private static Type FindTypeByName(string fullName)
        {
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                var t = assemblies[i].GetType(fullName, throwOnError: false);
                if (t != null) return t;
            }
            return null;
        }

        private static string ReadStringMember(Type t, object obj, string primary, string secondary)
        {
            object val = ReadMember(t, obj, primary) ?? (secondary != null ? ReadMember(t, obj, secondary) : null);
            return val != null ? val.ToString() : string.Empty;
        }

        private static int ReadIntMember(Type t, object obj, string primary, string secondary)
        {
            object val = ReadMember(t, obj, primary) ?? (secondary != null ? ReadMember(t, obj, secondary) : null);
            return val is int i ? i : 0;
        }

        private static float ReadFloatMember(Type t, object obj, string primary, string secondary)
        {
            object val = ReadMember(t, obj, primary) ?? (secondary != null ? ReadMember(t, obj, secondary) : null);
            return val is float f ? f : 0f;
        }

        private static double ReadDoubleMember(Type t, object obj, string primary, string secondary)
        {
            object val = ReadMember(t, obj, primary) ?? (secondary != null ? ReadMember(t, obj, secondary) : null);
            if (val is double d) return d;
            if (val is float f) return f;
            return 0d;
        }

        private static object ReadMember(Type t, object obj, string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            var f = t.GetField(name, BindingFlags.Public | BindingFlags.Instance);
            if (f != null) return f.GetValue(obj);
            var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            return p != null ? p.GetValue(obj) : null;
        }

        private static string BuildPotKey(GrowPotMachine pot)
        {
            Vector3 p = pot.transform.position;
            return $"{pot.gameObject.name}_{Mathf.RoundToInt(p.x * 10f)}_{Mathf.RoundToInt(p.y * 10f)}_{Mathf.RoundToInt(p.z * 10f)}";
        }

        private static string SanitizeSlotName(string slot)
        {
            if (string.IsNullOrWhiteSpace(slot)) return "slot_01";
            char[] invalid = Path.GetInvalidFileNameChars();
            string clean = slot.Trim();
            for (int i = 0; i < invalid.Length; i++)
                clean = clean.Replace(invalid[i], '_');
            return string.IsNullOrEmpty(clean) ? "slot_01" : clean;
        }
    }
}
