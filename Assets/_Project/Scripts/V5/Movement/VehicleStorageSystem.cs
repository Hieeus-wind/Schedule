using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.V5.Movement
{
    [Serializable]
    public class VehicleStorageSlotData
    {
        public string itemId = string.Empty;
        public string sizeClass = string.Empty;
        public int quantity;

        public bool IsEmpty => string.IsNullOrEmpty(itemId) || quantity <= 0;

        public void Clear()
        {
            itemId = string.Empty;
            sizeClass = string.Empty;
            quantity = 0;
        }
    }

    [Serializable]
    public class VehicleStorageZoneState
    {
        public string zoneId;
        public string nameKey;
        public int slotCount;
        public bool oneItemTypePerSlot = true;
        public List<string> allowedSizeClasses = new List<string>();
        public float policeSearchResistance;
        public bool requiresUpgrade;
        public bool isUnlocked = true;
        public List<VehicleStorageSlotData> slots = new List<VehicleStorageSlotData>();
    }

    [Serializable]
    public class VehicleStorageSavePayload
    {
        public string vehicleId;
        public string vehicleInstanceId;
        public List<VehicleStorageZoneState> zones = new List<VehicleStorageZoneState>();
    }

    /// <summary>
    /// Lookup helper for item sizeClass from items.json so VehicleStorageSystem and Hotbar8System
    /// resolve canonical size classes without needing a scene GameDataRegistry.
    /// </summary>
    public static class ItemSizeClassCatalogV5
    {
        private static bool _loaded;
        private static readonly Dictionary<string, string> _itemSizeClasses =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _itemHoldProfiles =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            Reload();
        }

        public static void Reload()
        {
            _itemSizeClasses.Clear();
            _itemHoldProfiles.Clear();

            string json = ScheduleIDataLocator.ReadDataText("items.json");
            if (string.IsNullOrEmpty(json)) return;

            var root = SimpleJson.DeserializeObject(json);
            if (root == null) return;

            if (!root.TryGetValue("items", out var itemsObj) || !(itemsObj is List<object> list))
                return;

            for (int i = 0; i < list.Count; i++)
            {
                if (!(list[i] is Dictionary<string, object> d)) continue;
                string id = SimpleJson.GetString(d, "id");
                if (string.IsNullOrEmpty(id)) continue;

                string sizeClass = SimpleJson.GetString(d, "sizeClass", "medium");
                string holdProfile = SimpleJson.GetString(d, "holdProfile", "OneHandSmall");
                _itemSizeClasses[id] = sizeClass;
                _itemHoldProfiles[id] = holdProfile;
            }
        }

        public static string GetSizeClass(string itemId, string fallback = "medium")
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(itemId)) return fallback;
            return _itemSizeClasses.TryGetValue(itemId, out string sc) ? sc : fallback;
        }

        public static string GetHoldProfile(string itemId, string fallback = "OneHandSmall")
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(itemId)) return fallback;
            return _itemHoldProfiles.TryGetValue(itemId, out string hp) ? hp : fallback;
        }
    }

    /// <summary>
    /// Multi-zone vehicle storage system loaded from vehicles.json:
    /// - Zones: trunk, glovebox, back_seat, truck_bed, cargo_bay, hidden_stash.
    /// - Enforces strictly 1 item type per slot.
    /// - Enforces sizeClass stack limits (tiny=50, small=20, medium=8, large=2, bulky=1).
    /// - Hard-enforces: Bulky items ONLY allowed in cargo_bay or truck_bed.
    /// - Hard-enforces: glovebox rejects large & bulky items.
    /// - Uses ServerAuthorityBus.TryClaimLock for co-op anti-dupe slot locking.
    /// - Full SerializeToJson / DeserializeFromJson for Save/Load.
    /// - ImpoundVehicle() wipes all stored items across every zone.
    /// </summary>
    public class VehicleStorageSystem : MonoBehaviour
    {
        public const string ZoneTrunk = "trunk";
        public const string ZoneGlovebox = "glovebox";
        public const string ZoneBackSeat = "back_seat";
        public const string ZoneTruckBed = "truck_bed";
        public const string ZoneCargoBay = "cargo_bay";
        public const string ZoneHiddenStash = "hidden_stash";

        [Header("Identity")]
        public string vehicleId = "veh_sedan";
        public string vehicleInstanceId;
        public ServerAuthorityBus authorityBusOverride;

        private readonly Dictionary<string, VehicleStorageZoneState> _zonesById =
            new Dictionary<string, VehicleStorageZoneState>(StringComparer.OrdinalIgnoreCase);
        private readonly List<VehicleStorageZoneState> _zoneList = new List<VehicleStorageZoneState>();

        public IReadOnlyList<VehicleStorageZoneState> Zones => _zoneList;
        public int ZoneCount => _zoneList.Count;

        public event Action<string> OnStorageChanged;
        public event Action<int> OnVehicleImpounded;

        private ServerAuthorityBus Bus => authorityBusOverride != null ? authorityBusOverride : ServerAuthorityBus.Instance;

        private void Awake()
        {
            if (string.IsNullOrEmpty(vehicleInstanceId))
                vehicleInstanceId = Guid.NewGuid().ToString("N");
        }

        public bool InitializeFromCatalog(string id)
        {
            vehicleId = id;
            var def = VehicleCatalogV5.GetVehicle(id);
            if (def == null)
                return false;

            InitializeForVehicle(def);
            return true;
        }

        public void InitializeForVehicle(VehicleDefinitionV5 def)
        {
            if (def == null) return;
            vehicleId = def.id;
            if (string.IsNullOrEmpty(vehicleInstanceId))
                vehicleInstanceId = Guid.NewGuid().ToString("N");

            _zonesById.Clear();
            _zoneList.Clear();

            for (int i = 0; i < def.storageZones.Count; i++)
            {
                var zDef = def.storageZones[i];
                var state = new VehicleStorageZoneState
                {
                    zoneId = zDef.zoneId,
                    nameKey = zDef.nameKey,
                    slotCount = Mathf.Max(0, zDef.slots),
                    oneItemTypePerSlot = true,
                    allowedSizeClasses = new List<string>(zDef.allowedSizeClasses),
                    policeSearchResistance = zDef.policeSearchResistance,
                    requiresUpgrade = zDef.requiresUpgrade,
                    isUnlocked = !zDef.requiresUpgrade
                };

                for (int s = 0; s < state.slotCount; s++)
                    state.slots.Add(new VehicleStorageSlotData());

                _zonesById[state.zoneId] = state;
                _zoneList.Add(state);
            }
        }

        public VehicleStorageZoneState GetZone(string zoneId)
        {
            if (string.IsNullOrEmpty(zoneId)) return null;
            return _zonesById.TryGetValue(zoneId, out var zone) ? zone : null;
        }

        public bool UnlockZone(string zoneId)
        {
            var zone = GetZone(zoneId);
            if (zone == null) return false;
            zone.isUnlocked = true;
            OnStorageChanged?.Invoke(zoneId);
            return true;
        }

        /// <summary>
        /// Authoritative sizeClass max stack lookup (tiny=50, small=20, medium=8, large=2, bulky=1).
        /// </summary>
        public static int GetMaxStackForSizeClass(string sizeClass)
        {
            if (string.IsNullOrEmpty(sizeClass)) return 8;
            string norm = sizeClass.Trim().ToLowerInvariant();
            switch (norm)
            {
                case "tiny": return 50;
                case "small": return 20;
                case "medium": return 8;
                case "large": return 2;
                case "bulky": return 1;
                default: return VehicleCatalogV5.GetMaxStackForSizeClass(norm);
            }
        }

        /// <summary>
        /// Validates whether a given sizeClass is permitted in zoneId.
        /// Hard-enforces:
        /// - Bulky items ONLY allowed in cargo_bay or truck_bed.
        /// - glovebox rejects large and bulky items.
        /// - Zone's configured allowedSizeClasses must contain sizeClass.
        /// </summary>
        public bool IsSizeClassAllowedInZone(string zoneId, string sizeClass)
        {
            var zone = GetZone(zoneId);
            if (zone == null || !zone.isUnlocked || string.IsNullOrEmpty(sizeClass))
                return false;

            string normZone = zone.zoneId.Trim().ToLowerInvariant();
            string normSize = sizeClass.Trim().ToLowerInvariant();

            // Hard rule 1: Bulky items ONLY allowed in cargo_bay or truck_bed.
            if (normSize == "bulky" && normZone != ZoneCargoBay && normZone != ZoneTruckBed)
                return false;

            // Hard rule 2: Glovebox rejects large & bulky.
            if (normZone == ZoneGlovebox && (normSize == "large" || normSize == "bulky"))
                return false;

            if (zone.allowedSizeClasses == null || zone.allowedSizeClasses.Count == 0)
                return true;

            for (int i = 0; i < zone.allowedSizeClasses.Count; i++)
            {
                if (string.Equals(zone.allowedSizeClasses[i], normSize, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public string BuildSlotLockKey(string zoneId, int slotIndex)
        {
            return $"veh_storage:{vehicleInstanceId}:{zoneId}:{slotIndex}";
        }

        /// <summary>
        /// Explicitly claims a server-authoritative anti-dupe lock on a specific storage slot.
        /// </summary>
        public bool TryClaimSlotLock(string zoneId, int slotIndex, ulong clientId)
        {
            var bus = Bus;
            if (bus == null) return true;
            return bus.TryClaimLock(BuildSlotLockKey(zoneId, slotIndex), clientId);
        }

        public void ReleaseSlotLock(string zoneId, int slotIndex)
        {
            var bus = Bus;
            if (bus == null) return;
            bus.ReleaseLock(BuildSlotLockKey(zoneId, slotIndex));
        }

        /// <summary>
        /// Deposits items into a zone while enforcing 1-item-type-per-slot, sizeClass stack limits,
        /// zone size restrictions, and ServerAuthorityBus co-op anti-dupe locking.
        /// </summary>
        public bool TryDepositItem(
            string zoneId,
            string itemId,
            int quantity,
            string sizeClass = null,
            ulong clientId = 0UL,
            int preferredSlot = -1)
        {
            if (string.IsNullOrEmpty(itemId) || quantity <= 0)
                return false;

            var zone = GetZone(zoneId);
            if (zone == null || !zone.isUnlocked)
                return false;

            string resolvedSize = string.IsNullOrEmpty(sizeClass)
                ? ItemSizeClassCatalogV5.GetSizeClass(itemId, "medium")
                : sizeClass.Trim().ToLowerInvariant();

            if (!IsSizeClassAllowedInZone(zoneId, resolvedSize))
                return false;

            int maxStack = GetMaxStackForSizeClass(resolvedSize);
            if (quantity > maxStack && preferredSlot >= 0)
                return false;

            // Validate preferred slot if specified (strictly 1 item type per slot).
            if (preferredSlot >= 0)
            {
                if (preferredSlot >= zone.slots.Count) return false;
                var slot = zone.slots[preferredSlot];
                if (!slot.IsEmpty && !string.Equals(slot.itemId, itemId, StringComparison.OrdinalIgnoreCase))
                    return false;
                if (slot.quantity + quantity > maxStack)
                    return false;

                var bus = Bus;
                string lockKey = BuildSlotLockKey(zoneId, preferredSlot);
                if (bus != null && !bus.TryClaimLock(lockKey, clientId))
                    return false;

                slot.itemId = itemId;
                slot.sizeClass = resolvedSize;
                slot.quantity += quantity;

                OnStorageChanged?.Invoke(zoneId);
                return true;
            }

            // First verify total capacity across matching + empty slots before mutating anything (atomic).
            int capacity = 0;
            for (int i = 0; i < zone.slots.Count; i++)
            {
                var s = zone.slots[i];
                if (s.IsEmpty)
                    capacity += maxStack;
                else if (string.Equals(s.itemId, itemId, StringComparison.OrdinalIgnoreCase))
                    capacity += Mathf.Max(0, maxStack - s.quantity);
            }

            if (capacity < quantity)
                return false;

            // Claim zone-level lock to prevent concurrent co-op dupe.
            var authority = Bus;
            string zoneLockKey = BuildSlotLockKey(zoneId, -1);
            if (authority != null && !authority.TryClaimLock(zoneLockKey, clientId))
                return false;

            int remaining = quantity;

            // Pass 1: stack onto existing slots of the exact same item type.
            for (int i = 0; i < zone.slots.Count && remaining > 0; i++)
            {
                var s = zone.slots[i];
                if (s.IsEmpty || !string.Equals(s.itemId, itemId, StringComparison.OrdinalIgnoreCase))
                    continue;

                int space = Mathf.Max(0, maxStack - s.quantity);
                if (space <= 0) continue;

                int add = Mathf.Min(space, remaining);
                s.quantity += add;
                remaining -= add;
            }

            // Pass 2: fill empty slots.
            for (int i = 0; i < zone.slots.Count && remaining > 0; i++)
            {
                var s = zone.slots[i];
                if (!s.IsEmpty) continue;

                int add = Mathf.Min(maxStack, remaining);
                s.itemId = itemId;
                s.sizeClass = resolvedSize;
                s.quantity = add;
                remaining -= add;
            }

            OnStorageChanged?.Invoke(zoneId);
            return remaining == 0;
        }

        /// <summary>
        /// Withdraws items from a specific slot with ServerAuthorityBus anti-dupe lock verification.
        /// </summary>
        public bool TryWithdrawItem(
            string zoneId,
            int slotIndex,
            int quantity,
            ulong clientId,
            out string withdrawnItemId,
            out int withdrawnQuantity)
        {
            withdrawnItemId = string.Empty;
            withdrawnQuantity = 0;

            if (quantity <= 0) return false;
            var zone = GetZone(zoneId);
            if (zone == null || !zone.isUnlocked || slotIndex < 0 || slotIndex >= zone.slots.Count)
                return false;

            var slot = zone.slots[slotIndex];
            if (slot.IsEmpty) return false;

            var bus = Bus;
            string lockKey = BuildSlotLockKey(zoneId, slotIndex);
            if (bus != null && !bus.TryClaimLock(lockKey, clientId))
                return false;

            int take = Mathf.Min(slot.quantity, quantity);
            withdrawnItemId = slot.itemId;
            withdrawnQuantity = take;
            slot.quantity -= take;
            if (slot.quantity <= 0)
                slot.Clear();

            OnStorageChanged?.Invoke(zoneId);
            return true;
        }

        public int GetTotalStoredItemCount()
        {
            int total = 0;
            for (int z = 0; z < _zoneList.Count; z++)
            {
                var slots = _zoneList[z].slots;
                for (int s = 0; s < slots.Count; s++)
                {
                    if (!slots[s].IsEmpty)
                        total += slots[s].quantity;
                }
            }
            return total;
        }

        /// <summary>
        /// Impounds the vehicle and wipes ALL stored items across every storage zone.
        /// Returns total item quantity destroyed.
        /// </summary>
        public int ImpoundVehicle()
        {
            int wipedCount = 0;
            for (int z = 0; z < _zoneList.Count; z++)
            {
                var zone = _zoneList[z];
                for (int s = 0; s < zone.slots.Count; s++)
                {
                    if (!zone.slots[s].IsEmpty)
                    {
                        wipedCount += zone.slots[s].quantity;
                        zone.slots[s].Clear();
                    }
                }
                OnStorageChanged?.Invoke(zone.zoneId);
            }

            OnVehicleImpounded?.Invoke(wipedCount);
            return wipedCount;
        }

        public string SerializeToJson()
        {
            var payload = new VehicleStorageSavePayload
            {
                vehicleId = vehicleId,
                vehicleInstanceId = vehicleInstanceId,
                zones = new List<VehicleStorageZoneState>(_zoneList)
            };
            return JsonUtility.ToJson(payload);
        }

        public bool DeserializeFromJson(string json)
        {
            if (string.IsNullOrEmpty(json))
                return false;

            var payload = JsonUtility.FromJson<VehicleStorageSavePayload>(json);
            if (payload == null)
                return false;

            vehicleId = payload.vehicleId;
            vehicleInstanceId = string.IsNullOrEmpty(payload.vehicleInstanceId)
                ? Guid.NewGuid().ToString("N")
                : payload.vehicleInstanceId;

            _zonesById.Clear();
            _zoneList.Clear();

            if (payload.zones != null)
            {
                for (int i = 0; i < payload.zones.Count; i++)
                {
                    var zone = payload.zones[i];
                    if (zone == null || string.IsNullOrEmpty(zone.zoneId)) continue;
                    zone.oneItemTypePerSlot = true;
                    if (zone.slots == null)
                        zone.slots = new List<VehicleStorageSlotData>();
                    while (zone.slots.Count < zone.slotCount)
                        zone.slots.Add(new VehicleStorageSlotData());

                    _zonesById[zone.zoneId] = zone;
                    _zoneList.Add(zone);
                }
            }

            OnStorageChanged?.Invoke(string.Empty);
            return true;
        }
    }
}
