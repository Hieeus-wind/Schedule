using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;
using ScheduleI.V5.Movement;

namespace ScheduleI.V5.Inventory
{
    public enum BackpackTier
    {
        None = 0,
        Small = 1,   // +25% stack limit
        Medium = 2,  // +50% stack limit
        Large = 3    // +100% stack limit
    }

    public enum ItemHoldProfile
    {
        None = 0,
        OneHandSmall = 1,
        OneHandTool = 2,
        TwoHandBox = 3,
        Bag = 4,
        Drink = 5,
        Phone = 6,
        Rod = 7
    }

    [Serializable]
    public class HotbarSlotV5
    {
        public string itemId = string.Empty;
        public string sizeClass = string.Empty;
        public ItemHoldProfile holdProfile = ItemHoldProfile.None;
        public int quantity;

        public bool IsEmpty => string.IsNullOrEmpty(itemId) || quantity <= 0;

        public void Clear()
        {
            itemId = string.Empty;
            sizeClass = string.Empty;
            holdProfile = ItemHoldProfile.None;
            quantity = 0;
        }
    }

    /// <summary>
    /// Schedule I V5 strictly 8-slot hotbar system (NO grid inventory):
    /// - SlotCount == 8, HasGridInventory == false.
    /// - Enforces sizeClass stack limits (tiny=50, small=20, medium=8, large=2, bulky=1).
    /// - Backpack tiers ONLY increase stack limits (+25% / +50% / +100%), NEVER add slots.
    /// - Two-hand carry slows movement by 20% (0.8x) without occupying any hotbar slot.
    /// - Exposes ItemHoldProfile, Drop/Throw, and server-authoritative anti-dupe co-op handoff.
    /// </summary>
    public class Hotbar8System : MonoBehaviour
    {
        public const int MaxHotbarSlots = 8;
        public const float TwoHandCarrySlowMultiplier = 0.8f;

        private static readonly Dictionary<ulong, Hotbar8System> PeerRegistry = new Dictionary<ulong, Hotbar8System>();

        [Header("Co-op Identity")]
        public ulong ownerClientId;
        public ServerAuthorityBus authorityBusOverride;

        [Header("State")]
        [SerializeField] private BackpackTier backpackTier = BackpackTier.None;
        [SerializeField] private int selectedSlotIndex;
        [SerializeField] private List<HotbarSlotV5> slots = new List<HotbarSlotV5>(MaxHotbarSlots);

        public int SlotCount => MaxHotbarSlots;
        public bool HasGridInventory => false;
        public BackpackTier CurrentBackpackTier => backpackTier;
        public int SelectedSlotIndex => selectedSlotIndex;
        public IReadOnlyList<HotbarSlotV5> Slots => slots;

        public bool IsTwoHandCarrying { get; private set; }
        public string TwoHandCarriedItemId { get; private set; } = string.Empty;
        public float TwoHandMoveSpeedMultiplier => IsTwoHandCarrying ? TwoHandCarrySlowMultiplier : 1f;

        public event Action OnHotbarChanged;
        public event Action<int> OnSelectedSlotChanged;
        public event Action<string, int, Vector3> OnItemDropped;
        public event Action<string, int, Vector3> OnItemThrown;
        public event Action<ulong, ulong, string, int> OnPeerHandoffCompleted;

        private ServerAuthorityBus Bus => authorityBusOverride != null ? authorityBusOverride : ServerAuthorityBus.Instance;

        private void Awake()
        {
            EnsureSlotsInitialized();
            RegisterPeer(ownerClientId, this);
        }

        private void OnDestroy()
        {
            if (PeerRegistry.TryGetValue(ownerClientId, out var existing) && existing == this)
                PeerRegistry.Remove(ownerClientId);
        }

        public static void RegisterPeer(ulong clientId, Hotbar8System hotbar)
        {
            if (hotbar == null) return;
            hotbar.ownerClientId = clientId;
            PeerRegistry[clientId] = hotbar;
        }

        public static void UnregisterPeer(ulong clientId)
        {
            PeerRegistry.Remove(clientId);
        }

        public static Hotbar8System GetPeerHotbar(ulong clientId)
        {
            return PeerRegistry.TryGetValue(clientId, out var hb) ? hb : null;
        }

        private void EnsureSlotsInitialized()
        {
            if (slots == null)
                slots = new List<HotbarSlotV5>(MaxHotbarSlots);

            while (slots.Count < MaxHotbarSlots)
                slots.Add(new HotbarSlotV5());

            while (slots.Count > MaxHotbarSlots)
                slots.RemoveAt(slots.Count - 1);
        }

        public void SetBackpackTier(BackpackTier tier)
        {
            backpackTier = tier;
            EnsureSlotsInitialized(); // Never adds slots; strictly 8 slots always.
            OnHotbarChanged?.Invoke();
        }

        public float GetBackpackStackBonusPercent()
        {
            switch (backpackTier)
            {
                case BackpackTier.Small: return 0.25f;
                case BackpackTier.Medium: return 0.50f;
                case BackpackTier.Large: return 1.00f;
                default: return 0f;
            }
        }

        public int GetMaxStackForSizeClass(string sizeClass)
        {
            int baseMax = VehicleStorageSystem.GetMaxStackForSizeClass(sizeClass);
            string norm = string.IsNullOrEmpty(sizeClass) ? "medium" : sizeClass.Trim().ToLowerInvariant();
            if (norm == "bulky")
                return 1;

            float bonus = GetBackpackStackBonusPercent();
            return Mathf.Max(1, Mathf.FloorToInt(baseMax * (1f + bonus)));
        }

        public static ItemHoldProfile ParseHoldProfile(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return ItemHoldProfile.OneHandSmall;
            if (Enum.TryParse(raw, true, out ItemHoldProfile parsed))
                return parsed;
            return ItemHoldProfile.OneHandSmall;
        }

        public bool SelectSlot(int slotIndex)
        {
            EnsureSlotsInitialized();
            if (slotIndex < 0 || slotIndex >= MaxHotbarSlots)
                return false;

            selectedSlotIndex = slotIndex;
            OnSelectedSlotChanged?.Invoke(selectedSlotIndex);
            return true;
        }

        public HotbarSlotV5 GetSlot(int slotIndex)
        {
            EnsureSlotsInitialized();
            if (slotIndex < 0 || slotIndex >= MaxHotbarSlots)
                return null;
            return slots[slotIndex];
        }

        public ItemHoldProfile GetSelectedHoldProfile()
        {
            EnsureSlotsInitialized();
            if (IsTwoHandCarrying)
                return ItemHoldProfile.TwoHandBox;

            var slot = slots[Mathf.Clamp(selectedSlotIndex, 0, MaxHotbarSlots - 1)];
            return slot.IsEmpty ? ItemHoldProfile.None : slot.holdProfile;
        }

        public bool TryAddItem(string itemId, int quantity, string sizeClass = null, ItemHoldProfile? holdProfileOverride = null)
        {
            EnsureSlotsInitialized();
            if (string.IsNullOrEmpty(itemId) || quantity <= 0)
                return false;

            string resolvedSize = string.IsNullOrEmpty(sizeClass)
                ? ItemSizeClassCatalogV5.GetSizeClass(itemId, "medium")
                : sizeClass.Trim().ToLowerInvariant();

            ItemHoldProfile resolvedHold = holdProfileOverride.HasValue
                ? holdProfileOverride.Value
                : ParseHoldProfile(ItemSizeClassCatalogV5.GetHoldProfile(itemId, "OneHandSmall"));

            int maxStack = GetMaxStackForSizeClass(resolvedSize);

            // Atomic capacity check before mutating any slot.
            int capacity = 0;
            for (int i = 0; i < MaxHotbarSlots; i++)
            {
                var s = slots[i];
                if (s.IsEmpty)
                    capacity += maxStack;
                else if (string.Equals(s.itemId, itemId, StringComparison.OrdinalIgnoreCase))
                    capacity += Mathf.Max(0, maxStack - s.quantity);
            }

            if (capacity < quantity)
                return false;

            int remaining = quantity;

            for (int i = 0; i < MaxHotbarSlots && remaining > 0; i++)
            {
                var s = slots[i];
                if (s.IsEmpty || !string.Equals(s.itemId, itemId, StringComparison.OrdinalIgnoreCase))
                    continue;

                int space = Mathf.Max(0, maxStack - s.quantity);
                if (space <= 0) continue;

                int add = Mathf.Min(space, remaining);
                s.quantity += add;
                remaining -= add;
            }

            for (int i = 0; i < MaxHotbarSlots && remaining > 0; i++)
            {
                var s = slots[i];
                if (!s.IsEmpty) continue;

                int add = Mathf.Min(maxStack, remaining);
                s.itemId = itemId;
                s.sizeClass = resolvedSize;
                s.holdProfile = resolvedHold;
                s.quantity = add;
                remaining -= add;
            }

            OnHotbarChanged?.Invoke();
            return remaining == 0;
        }

        public bool TryRemoveFromSlot(int slotIndex, int quantity, out string removedItemId, out int removedQuantity)
        {
            EnsureSlotsInitialized();
            removedItemId = string.Empty;
            removedQuantity = 0;

            if (slotIndex < 0 || slotIndex >= MaxHotbarSlots || quantity <= 0)
                return false;

            var slot = slots[slotIndex];
            if (slot.IsEmpty)
                return false;

            int take = Mathf.Min(slot.quantity, quantity);
            removedItemId = slot.itemId;
            removedQuantity = take;
            slot.quantity -= take;
            if (slot.quantity <= 0)
                slot.Clear();

            OnHotbarChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// Starts two-hand carry (slows movement by 20%) without occupying any of the 8 hotbar slots.
        /// </summary>
        public bool TryStartTwoHandCarry(string itemId)
        {
            if (string.IsNullOrEmpty(itemId) || IsTwoHandCarrying)
                return false;

            IsTwoHandCarrying = true;
            TwoHandCarriedItemId = itemId;
            OnHotbarChanged?.Invoke();
            return true;
        }

        public string StopTwoHandCarry()
        {
            string carried = TwoHandCarriedItemId;
            IsTwoHandCarrying = false;
            TwoHandCarriedItemId = string.Empty;
            OnHotbarChanged?.Invoke();
            return carried;
        }

        public bool TryDropSlot(int slotIndex, int quantity, out string droppedItemId, out int droppedQuantity)
        {
            if (!TryRemoveFromSlot(slotIndex, quantity, out droppedItemId, out droppedQuantity))
                return false;

            Vector3 dropPos = transform.position + transform.forward * 1.1f;
            OnItemDropped?.Invoke(droppedItemId, droppedQuantity, dropPos);
            return true;
        }

        public bool TryThrowSlot(int slotIndex, Vector3 throwVelocity, out string thrownItemId, out int thrownQuantity)
        {
            if (!TryRemoveFromSlot(slotIndex, 1, out thrownItemId, out thrownQuantity))
                return false;

            OnItemThrown?.Invoke(thrownItemId, thrownQuantity, throwVelocity);
            return true;
        }

        /// <summary>
        /// Server-authoritative co-op handoff from one peer's hotbar slot to another peer's hotbar.
        /// Uses ServerAuthorityBus.TryClaimLock to guarantee zero item duplication on concurrent ticks.
        /// </summary>
        public bool TryHandoffToPeer(ulong from, ulong to, int slot)
        {
            if (from == to || slot < 0 || slot >= MaxHotbarSlots)
                return false;

            Hotbar8System sourceHotbar = ownerClientId == from ? this : GetPeerHotbar(from);
            Hotbar8System targetHotbar = GetPeerHotbar(to);
            if (sourceHotbar == null || targetHotbar == null)
                return false;

            return TryHandoffBetween(sourceHotbar, targetHotbar, from, to, slot);
        }

        /// <summary>
        /// Explicit overload for direct unit testing with two Hotbar8System instances.
        /// </summary>
        public bool TryHandoffToPeer(ulong from, ulong to, int slot, Hotbar8System targetHotbar)
        {
            if (from == to || targetHotbar == null || slot < 0 || slot >= MaxHotbarSlots)
                return false;

            Hotbar8System sourceHotbar = ownerClientId == from ? this : GetPeerHotbar(from);
            if (sourceHotbar == null)
                sourceHotbar = this;

            return TryHandoffBetween(sourceHotbar, targetHotbar, from, to, slot);
        }

        private bool TryHandoffBetween(Hotbar8System source, Hotbar8System target, ulong from, ulong to, int slotIndex)
        {
            source.EnsureSlotsInitialized();
            target.EnsureSlotsInitialized();

            if (source == target)
                return false;

            var srcSlot = source.slots[slotIndex];
            if (srcSlot.IsEmpty)
                return false;

            var bus = Bus ?? target.Bus;
            string lockKey = $"hotbar_handoff:{from}:{slotIndex}";
            if (bus != null && !bus.TryClaimLock(lockKey, from))
                return false;

            string itemId = srcSlot.itemId;
            string sizeClass = srcSlot.sizeClass;
            ItemHoldProfile holdProfile = srcSlot.holdProfile;
            int qty = srcSlot.quantity;

            // Attempt atomic add to receiver before clearing sender.
            if (!target.TryAddItem(itemId, qty, sizeClass, holdProfile))
            {
                if (bus != null)
                    bus.ReleaseLock(lockKey);
                return false;
            }

            srcSlot.Clear();
            source.OnHotbarChanged?.Invoke();

            if (bus != null)
                bus.ReleaseLock(lockKey);

            OnPeerHandoffCompleted?.Invoke(from, to, itemId, qty);
            return true;
        }
    }
}
