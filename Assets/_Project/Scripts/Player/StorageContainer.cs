using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.Player
{
    /// <summary>
    /// World storage container (crates, racks, lockers) with customizable label
    /// and Shift+Click quick-transfer support with InventorySystem.
    /// </summary>
    public class StorageContainer : MonoBehaviour, IInteractable
    {
        [Header("Container Identity")]
        public string containerId = "storage_default";
        public string containerLabel = "Thùng chứa #1";
        public int slotCount = 16;

        [Header("Contents")]
        public List<ItemStack> slots = new List<ItemStack>();

        public event Action OnContainerChanged;

        private bool _isHighlighted;

        public string InteractionPrompt => $"[E] Mở {containerLabel}";
        public bool RequiresHold => false;
        public float HoldDuration => 0f;

        private void Awake()
        {
            EnsureSlotsInitialized();
        }

        public void EnsureSlotsInitialized()
        {
            if (slots == null) slots = new List<ItemStack>();
            while (slots.Count < slotCount)
                slots.Add(new ItemStack());
        }

        public void SetLabel(string newLabel)
        {
            if (!string.IsNullOrWhiteSpace(newLabel))
            {
                containerLabel = newLabel.Trim();
                OnContainerChanged?.Invoke();
            }
        }

        public void Interact(GameObject interactor)
        {
            var inv = interactor != null ? interactor.GetComponentInParent<InventorySystem>() : InventorySystem.Instance;
            if (inv == null) inv = InventorySystem.Instance;
            if (inv != null)
                inv.OpenInventory(this);
        }

        public void SetHighlighted(bool on)
        {
            _isHighlighted = on;
        }

        public bool AddItemStack(ItemStack incoming)
        {
            if (incoming == null || incoming.IsEmpty) return false;
            EnsureSlotsInitialized();

            var def = GameDataRegistry.Instance != null ? GameDataRegistry.Instance.GetItem(incoming.itemId) : null;
            int maxStack = def != null && def.stackSize > 0 ? def.stackSize : 20;
            int remaining = incoming.quantity;

            for (int i = 0; i < slots.Count && remaining > 0; i++)
            {
                if (!slots[i].IsEmpty && slots[i].CanStackWith(incoming) && slots[i].quantity < maxStack)
                {
                    int add = Mathf.Min(remaining, maxStack - slots[i].quantity);
                    slots[i].quantity += add;
                    remaining -= add;
                }
            }

            for (int i = 0; i < slots.Count && remaining > 0; i++)
            {
                if (slots[i].IsEmpty)
                {
                    int put = Mathf.Min(remaining, maxStack);
                    slots[i] = new ItemStack(
                        incoming.itemId,
                        put,
                        incoming.customVariantName,
                        incoming.qualityStars,
                        incoming.colorTintHex,
                        incoming.computedPrice);
                    remaining -= put;
                }
            }

            if (remaining != incoming.quantity)
                NotifyChanged();

            return remaining == 0;
        }

        public bool MoveOrSwapSlot(int fromIndex, int toIndex)
        {
            EnsureSlotsInitialized();
            if (fromIndex < 0 || fromIndex >= slots.Count || toIndex < 0 || toIndex >= slots.Count || fromIndex == toIndex)
                return false;

            var tmp = slots[fromIndex];
            slots[fromIndex] = slots[toIndex];
            slots[toIndex] = tmp;
            NotifyChanged();
            return true;
        }

        public void NotifyChanged()
        {
            OnContainerChanged?.Invoke();
        }
    }
}
