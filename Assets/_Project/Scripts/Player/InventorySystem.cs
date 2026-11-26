using System;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using ScheduleI.Core;

namespace ScheduleI.Player
{
    /// <summary>
    /// Represents a single stack of items in a player inventory, storage container, depot, or machine.
    /// Supports custom mixed variants (name, 1..5 quality stars, color tint hex, and computed price).
    /// </summary>
    [Serializable]
    public class ItemStack
    {
        public string itemId;
        public int quantity;
        public string customVariantName;
        [Range(0, 5)]
        public int qualityStars;
        public string colorTintHex;
        public float computedPrice;

        public bool IsEmpty => string.IsNullOrEmpty(itemId) || quantity <= 0;

        public ItemStack() { }

        public ItemStack(string itemId, int quantity, string customVariantName = "", int qualityStars = 0, string colorTintHex = "", float computedPrice = 0f)
        {
            this.itemId = itemId;
            this.quantity = quantity;
            this.customVariantName = customVariantName ?? string.Empty;
            this.qualityStars = Mathf.Clamp(qualityStars, 0, 5);
            this.colorTintHex = colorTintHex ?? string.Empty;
            this.computedPrice = computedPrice;
        }

        public bool CanStackWith(ItemStack other)
        {
            if (other == null || IsEmpty || other.IsEmpty) return false;
            return string.Equals(itemId, other.itemId, StringComparison.OrdinalIgnoreCase)
                && string.Equals(customVariantName ?? string.Empty, other.customVariantName ?? string.Empty, StringComparison.Ordinal)
                && qualityStars == other.qualityStars
                && string.Equals(colorTintHex ?? string.Empty, other.colorTintHex ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }

        public ItemStack Clone()
        {
            return new ItemStack(itemId, quantity, customVariantName, qualityStars, colorTintHex, computedPrice);
        }

        public void Clear()
        {
            itemId = string.Empty;
            quantity = 0;
            customVariantName = string.Empty;
            qualityStars = 0;
            colorTintHex = string.Empty;
            computedPrice = 0f;
        }

        public string GetDisplayName()
        {
            if (IsEmpty) return string.Empty;
            if (!string.IsNullOrEmpty(customVariantName))
                return qualityStars > 0 ? $"{customVariantName} ({qualityStars}*)" : customVariantName;

            var def = GameDataRegistry.Instance != null ? GameDataRegistry.Instance.GetItem(itemId) : null;
            if (def != null)
            {
                string localized = LocalizationManager.GetText(def.nameKey);
                if (!string.IsNullOrEmpty(localized) && localized != def.nameKey)
                    return qualityStars > 0 ? $"{localized} ({qualityStars}*)" : localized;
            }
            return qualityStars > 0 ? $"{itemId} ({qualityStars}*)" : itemId;
        }

        public float GetUnitPrice()
        {
            if (computedPrice > 0f) return computedPrice;
            var def = GameDataRegistry.Instance != null ? GameDataRegistry.Instance.GetItem(itemId) : null;
            return def != null ? def.basePrice : 10f;
        }
    }

    /// <summary>
    /// Grid/slot Player Inventory supporting:
    /// - ItemStack with custom mixed variants
    /// - Drag-and-drop slot move/swap
    /// - Stack split
    /// - Shift + Click quick-transfer between player and open StorageContainer
    /// </summary>
    public class InventorySystem : MonoBehaviour
    {
        public static InventorySystem Instance { get; private set; }

        [Header("Capacity")]
        public int slotCount = 24;
        public int hotbarSize = 8;
        public int selectedHotbarIndex = 0;

        [Header("Data")]
        public List<ItemStack> slots = new List<ItemStack>();

        [Header("UI")]
        public bool enableBuiltinOverlay = true;
        public bool IsInventoryOpen { get; private set; }
        public StorageContainer ActiveContainer { get; private set; }

        public event Action OnInventoryChanged;
        public event Action<int> OnHotbarSelectionChanged;

        private int _dragSourceIndex = -1;
        private bool _dragFromContainer;

        public ItemStack SelectedStack
        {
            get
            {
                EnsureSlotsInitialized();
                if (selectedHotbarIndex < 0 || selectedHotbarIndex >= slots.Count) return null;
                return slots[selectedHotbarIndex];
            }
        }

        private void Awake()
        {
            if (Instance == null)
                Instance = this;
            EnsureSlotsInitialized();
        }

        private void Update()
        {
            if (!enableBuiltinOverlay) return;

            if (WasInventoryTogglePressed())
            {
                if (IsInventoryOpen) CloseInventory();
                else OpenInventory(null);
            }

            // Number keys 1..8 select hotbar
            int hotbarKey = ReadHotbarNumberKeyDown();
            if (hotbarKey >= 0 && hotbarKey < hotbarSize)
                SelectHotbarSlot(hotbarKey);
        }

        public void EnsureSlotsInitialized()
        {
            if (slots == null) slots = new List<ItemStack>();
            while (slots.Count < slotCount)
                slots.Add(new ItemStack());
        }

        public void SelectHotbarSlot(int index)
        {
            EnsureSlotsInitialized();
            selectedHotbarIndex = Mathf.Clamp(index, 0, Mathf.Min(hotbarSize, slots.Count) - 1);
            OnHotbarSelectionChanged?.Invoke(selectedHotbarIndex);
        }

        public int GetMaxStackSize(string itemId)
        {
            var def = GameDataRegistry.Instance != null ? GameDataRegistry.Instance.GetItem(itemId) : null;
            return def != null && def.stackSize > 0 ? def.stackSize : 20;
        }

        // ======================== ADD / REMOVE / QUERY ========================

        public bool AddItem(string itemId, int quantity, string customVariantName = "", int qualityStars = 0, string colorTintHex = "", float computedPrice = 0f)
        {
            return AddItemStack(new ItemStack(itemId, quantity, customVariantName, qualityStars, colorTintHex, computedPrice));
        }

        public bool AddItemStack(ItemStack incoming)
        {
            if (incoming == null || incoming.IsEmpty) return false;
            EnsureSlotsInitialized();

            int maxStack = GetMaxStackSize(incoming.itemId);
            int remaining = incoming.quantity;

            // 1. Merge into existing compatible stacks
            for (int i = 0; i < slots.Count && remaining > 0; i++)
            {
                if (!slots[i].IsEmpty && slots[i].CanStackWith(incoming) && slots[i].quantity < maxStack)
                {
                    int canAdd = Mathf.Min(remaining, maxStack - slots[i].quantity);
                    slots[i].quantity += canAdd;
                    remaining -= canAdd;
                }
            }

            // 2. Place into empty slots
            for (int i = 0; i < slots.Count && remaining > 0; i++)
            {
                if (slots[i].IsEmpty)
                {
                    int toPut = Mathf.Min(remaining, maxStack);
                    slots[i] = new ItemStack(
                        incoming.itemId,
                        toPut,
                        incoming.customVariantName,
                        incoming.qualityStars,
                        incoming.colorTintHex,
                        incoming.computedPrice);
                    remaining -= toPut;
                }
            }

            if (remaining != incoming.quantity)
                OnInventoryChanged?.Invoke();

            return remaining == 0;
        }

        public bool RemoveItem(string itemId, int quantity)
        {
            if (string.IsNullOrEmpty(itemId) || quantity <= 0) return false;
            if (GetItemCount(itemId) < quantity) return false;

            EnsureSlotsInitialized();
            int remaining = quantity;
            for (int i = 0; i < slots.Count && remaining > 0; i++)
            {
                if (!slots[i].IsEmpty && string.Equals(slots[i].itemId, itemId, StringComparison.OrdinalIgnoreCase))
                {
                    int take = Mathf.Min(remaining, slots[i].quantity);
                    slots[i].quantity -= take;
                    remaining -= take;
                    if (slots[i].quantity <= 0)
                        slots[i].Clear();
                }
            }

            OnInventoryChanged?.Invoke();
            return true;
        }

        public bool HasItem(string itemId, int minQuantity = 1)
        {
            return GetItemCount(itemId) >= minQuantity;
        }

        public int GetItemCount(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return 0;
            EnsureSlotsInitialized();
            int total = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                if (!slots[i].IsEmpty && string.Equals(slots[i].itemId, itemId, StringComparison.OrdinalIgnoreCase))
                    total += slots[i].quantity;
            }
            return total;
        }

        public ItemStack FindFirstStackByCategory(string category)
        {
            EnsureSlotsInitialized();
            var reg = GameDataRegistry.Instance;
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].IsEmpty) continue;
                if (reg != null)
                {
                    var def = reg.GetItem(slots[i].itemId);
                    if (def != null && string.Equals(def.category, category, StringComparison.OrdinalIgnoreCase))
                        return slots[i];
                }
            }
            return null;
        }

        public ItemStack FindFirstSellableProduct()
        {
            var finished = FindFirstStackByCategory("finished_good");
            if (finished != null) return finished;

            EnsureSlotsInitialized();
            for (int i = 0; i < slots.Count; i++)
            {
                if (!slots[i].IsEmpty && slots[i].itemId.StartsWith("bagged_", StringComparison.OrdinalIgnoreCase))
                    return slots[i];
            }
            return null;
        }

        // ======================== DRAG-DROP, SPLIT, QUICK-TRANSFER ========================

        public bool MoveOrSwapSlot(int fromIndex, int toIndex)
        {
            EnsureSlotsInitialized();
            if (fromIndex < 0 || fromIndex >= slots.Count || toIndex < 0 || toIndex >= slots.Count || fromIndex == toIndex)
                return false;

            var src = slots[fromIndex];
            var dst = slots[toIndex];
            if (src.IsEmpty) return false;

            if (!dst.IsEmpty && dst.CanStackWith(src))
            {
                int maxStack = GetMaxStackSize(src.itemId);
                int space = maxStack - dst.quantity;
                if (space > 0)
                {
                    int move = Mathf.Min(space, src.quantity);
                    dst.quantity += move;
                    src.quantity -= move;
                    if (src.quantity <= 0) src.Clear();
                    OnInventoryChanged?.Invoke();
                    return true;
                }
            }

            slots[fromIndex] = dst;
            slots[toIndex] = src;
            OnInventoryChanged?.Invoke();
            return true;
        }

        public bool SplitStack(int slotIndex, int targetSlotIndex = -1)
        {
            EnsureSlotsInitialized();
            if (slotIndex < 0 || slotIndex >= slots.Count) return false;
            var src = slots[slotIndex];
            if (src.IsEmpty || src.quantity < 2) return false;

            int destIdx = targetSlotIndex;
            if (destIdx < 0 || destIdx >= slots.Count || !slots[destIdx].IsEmpty)
            {
                destIdx = -1;
                for (int i = 0; i < slots.Count; i++)
                {
                    if (slots[i].IsEmpty)
                    {
                        destIdx = i;
                        break;
                    }
                }
            }

            if (destIdx < 0) return false;

            int half = src.quantity / 2;
            src.quantity -= half;
            var split = src.Clone();
            split.quantity = half;
            slots[destIdx] = split;

            OnInventoryChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// Shift+Click quick-transfer from a player slot into the currently open StorageContainer.
        /// </summary>
        public bool QuickTransferToContainer(int playerSlotIndex, StorageContainer container = null)
        {
            var target = container != null ? container : ActiveContainer;
            if (target == null) return false;

            EnsureSlotsInitialized();
            if (playerSlotIndex < 0 || playerSlotIndex >= slots.Count) return false;
            var src = slots[playerSlotIndex];
            if (src.IsEmpty) return false;

            if (target.AddItemStack(src.Clone()))
            {
                src.Clear();
                OnInventoryChanged?.Invoke();
                return true;
            }
            return false;
        }

        /// <summary>
        /// Shift+Click quick-transfer from a StorageContainer slot into this player inventory.
        /// </summary>
        public bool QuickTransferFromContainer(StorageContainer container, int containerSlotIndex)
        {
            if (container == null) return false;
            container.EnsureSlotsInitialized();
            if (containerSlotIndex < 0 || containerSlotIndex >= container.slots.Count) return false;

            var src = container.slots[containerSlotIndex];
            if (src.IsEmpty) return false;

            if (AddItemStack(src.Clone()))
            {
                src.Clear();
                container.NotifyChanged();
                return true;
            }
            return false;
        }

        // ======================== OVERLAY OPEN / CLOSE ========================

        public void OpenInventory(StorageContainer container = null)
        {
            ActiveContainer = container;
            IsInventoryOpen = true;
            _dragSourceIndex = -1;
            if (FPSController.Instance != null)
                FPSController.Instance.SetInputLocked(true, true);
        }

        public void CloseInventory()
        {
            IsInventoryOpen = false;
            ActiveContainer = null;
            _dragSourceIndex = -1;
            if (FPSController.Instance != null)
                FPSController.Instance.SetInputLocked(false);
        }

        // ======================== INPUT HELPERS ========================

        private bool WasInventoryTogglePressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            return kb != null && (kb.tabKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.I);
#endif
        }

        private bool IsShiftHeld()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            return kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed);
#else
            return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
#endif
        }

        private int ReadHotbarNumberKeyDown()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb == null) return -1;
            if (kb.digit1Key.wasPressedThisFrame) return 0;
            if (kb.digit2Key.wasPressedThisFrame) return 1;
            if (kb.digit3Key.wasPressedThisFrame) return 2;
            if (kb.digit4Key.wasPressedThisFrame) return 3;
            if (kb.digit5Key.wasPressedThisFrame) return 4;
            if (kb.digit6Key.wasPressedThisFrame) return 5;
            if (kb.digit7Key.wasPressedThisFrame) return 6;
            if (kb.digit8Key.wasPressedThisFrame) return 7;
            return -1;
#else
            for (int i = 0; i < 8; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + i)) return i;
            }
            return -1;
#endif
        }

        // ======================== COMPACT IMGUI INVENTORY ========================

        private void OnGUI()
        {
            if (!enableBuiltinOverlay || !IsInventoryOpen) return;

            EnsureSlotsInitialized();
            float panelW = ActiveContainer != null ? 760f : 420f;
            float panelH = 420f;
            Rect panelRect = new Rect((Screen.width - panelW) * 0.5f, (Screen.height - panelH) * 0.5f, panelW, panelH);

            GUI.Box(panelRect, "TÚI ĐỒ (Click: Di chuyển/Đổi | Right-Click: Chia đôi | Shift+Click: Chuyển nhanh)");

            if (GUI.Button(new Rect(panelRect.xMax - 76f, panelRect.y + 6f, 68f, 22f), "Đóng [I]"))
            {
                CloseInventory();
                return;
            }

            DrawSlotGrid(panelRect.x + 14f, panelRect.y + 38f, 4, slots, false, "Player");

            if (ActiveContainer != null)
            {
                ActiveContainer.EnsureSlotsInitialized();
                GUI.Label(new Rect(panelRect.x + 410f, panelRect.y + 34f, 320f, 22f), $"Thùng chứa: {ActiveContainer.containerLabel}");
                DrawSlotGrid(panelRect.x + 410f, panelRect.y + 58f, 4, ActiveContainer.slots, true, ActiveContainer.containerLabel);
            }
        }

        private void DrawSlotGrid(float startX, float startY, int cols, List<ItemStack> list, bool isContainer, string label)
        {
            float cellW = 86f;
            float cellH = 54f;
            float pad = 6f;

            for (int i = 0; i < list.Count; i++)
            {
                int col = i % cols;
                int row = i / cols;
                Rect r = new Rect(startX + col * (cellW + pad), startY + row * (cellH + pad), cellW, cellH);

                var stack = list[i];
                bool isSelectedDrag = _dragSourceIndex == i && _dragFromContainer == isContainer;
                GUI.color = isSelectedDrag ? new Color(1f, 0.9f, 0.4f) : Color.white;

                string text = stack.IsEmpty ? $"[{i + 1}]" : $"{stack.GetDisplayName()}\nx{stack.quantity}";
                if (GUI.Button(r, text))
                {
                    bool rightClick = Event.current != null && Event.current.button == 1;
                    if (IsShiftHeld() && ActiveContainer != null)
                    {
                        if (isContainer) QuickTransferFromContainer(ActiveContainer, i);
                        else QuickTransferToContainer(i, ActiveContainer);
                        _dragSourceIndex = -1;
                    }
                    else if (rightClick && !isContainer)
                    {
                        SplitStack(i);
                        _dragSourceIndex = -1;
                    }
                    else
                    {
                        HandleSlotClick(i, isContainer);
                    }
                }
                GUI.color = Color.white;
            }
        }

        private void HandleSlotClick(int index, bool isContainer)
        {
            if (_dragSourceIndex < 0)
            {
                var list = isContainer ? ActiveContainer?.slots : slots;
                if (list != null && index < list.Count && !list[index].IsEmpty)
                {
                    _dragSourceIndex = index;
                    _dragFromContainer = isContainer;
                }
                return;
            }

            if (_dragFromContainer == isContainer)
            {
                if (!isContainer) MoveOrSwapSlot(_dragSourceIndex, index);
                else if (ActiveContainer != null) ActiveContainer.MoveOrSwapSlot(_dragSourceIndex, index);
            }
            else if (ActiveContainer != null)
            {
                if (_dragFromContainer) QuickTransferFromContainer(ActiveContainer, _dragSourceIndex);
                else QuickTransferToContainer(_dragSourceIndex, ActiveContainer);
            }

            _dragSourceIndex = -1;
        }
    }
}
