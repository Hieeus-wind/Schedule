using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;
using ScheduleI.Phone;

namespace ScheduleI.Depots
{
    public enum DepotKind
    {
        StationLocker,
        LooseBrick,
        ParkBin,
        AbandonedTrunk,
        FrontCounter,
        SewerManhole,
        CustomSafe,
        FactionCrate
    }

    [Serializable]
    public class DepotItemPayload
    {
        public string itemId;
        public int quantity;
        public string orderId;
        public bool isCashEnvelope;
        public float cashAmount;
        public string claimNonce;
    }

    /// <summary>
    /// Universal Depot interactable supporting all 8 depot types from depots.json.
    /// Features smooth Door_Pivot / Lid_Pivot open/close animation, Loot_Anchor attachment,
    /// capacity & hold timer, camera scan risk, burned state, and server-authoritative slot locking
    /// via ServerAuthorityBus.TryClaimLock to prevent co-op item duplication on the same tick.
    /// </summary>
    public class DepotInteractable : MonoBehaviour, IInteractable
    {
        [Header("Depot Definition")]
        [Tooltip("ID matching depots.json (e.g. depot_res_north_01).")]
        public string depotId = "depot_res_north_01";
        [Tooltip("Depot type matching depots.json depotTypes (e.g. station_locker, loose_brick, park_bin).")]
        public string depotType = "station_locker";
        public DepotKind depotKind = DepotKind.StationLocker;

        [Header("Stats (auto-loaded from depots.json if available)")]
        public int capacity = 20;
        public float holdHours = 24f;
        [Range(0f, 1f)]
        public float cameraRisk = 0.15f;
        public int burnThreshold = 6;
        public int usageCount;
        public bool isBurned;

        [Header("Interaction")]
        public bool requiresHold = true;
        public float interactHoldDuration = 0.8f;
        public float antiDupeLockSeconds = 10f;

        [Header("3D Sub-Mesh Pivots & Anchors")]
        public Transform doorPivot;
        public Transform lidPivot;
        public Transform lootAnchor;
        public float doorOpenAngle = 105f;
        public float lidOpenAngle = 85f;
        public float pivotAnimSpeed = 6f;

        [Header("Visuals")]
        public Renderer highlightRenderer;

        public bool IsOpen { get; private set; }
        public IReadOnlyList<DepotItemPayload> StoredItems => _storedItems;

        private readonly List<DepotItemPayload> _storedItems = new List<DepotItemPayload>();
        private Quaternion _doorClosedRot;
        private Quaternion _lidClosedRot;
        private Color _originalEmission;
        private bool _hasEmission;
        private GameObject _lootVisualMarker;

        public event Action<DepotInteractable, DepotItemPayload> OnItemDeposited;
        public event Action<DepotInteractable, DepotItemPayload> OnItemWithdrawn;
        public event Action<DepotInteractable> OnDepotBurned;

        public string InteractionPrompt
        {
            get
            {
                if (isBurned)
                    return $"[BURNED] {depotId} (Compromised)";

                if (OrderDepotManager.Instance != null)
                {
                    var payOrder = OrderDepotManager.Instance.FindActivePayOrderForDepot(depotId);
                    if (payOrder != null)
                        return $"[Hold E] Deposit ${payOrder.agreedPrice:F0} Cash Envelope ({depotId})";

                    var dropOrder = OrderDepotManager.Instance.FindReadyDropOrderForDepot(depotId);
                    if (dropOrder != null)
                        return $"[Hold E] Pick Up {dropOrder.itemId} x{dropOrder.quantity} ({depotId})";
                }

                string state = IsOpen ? "Close" : "Open";
                return $"[E] {state} Depot — {depotId} ({_storedItems.Count}/{capacity})";
            }
        }

        public bool RequiresHold => requiresHold && !isBurned;
        public float HoldDuration => interactHoldDuration;

        private void Awake()
        {
            AutoBindPivots();
            LoadDefinitionFromRegistry();
        }

        private void Start()
        {
            OrderDepotManager.Instance?.RegisterDepot(this);
        }

        private void OnDestroy()
        {
            OrderDepotManager.Instance?.UnregisterDepot(this);
        }

        private void Update()
        {
            if (doorPivot != null)
            {
                Quaternion target = IsOpen
                    ? _doorClosedRot * Quaternion.Euler(0f, doorOpenAngle, 0f)
                    : _doorClosedRot;
                doorPivot.localRotation = Quaternion.Slerp(doorPivot.localRotation, target, Time.deltaTime * pivotAnimSpeed);
            }

            if (lidPivot != null)
            {
                Quaternion target = IsOpen
                    ? _lidClosedRot * Quaternion.Euler(-lidOpenAngle, 0f, 0f)
                    : _lidClosedRot;
                lidPivot.localRotation = Quaternion.Slerp(lidPivot.localRotation, target, Time.deltaTime * pivotAnimSpeed);
            }
        }

        private void AutoBindPivots()
        {
            if (doorPivot == null)
                doorPivot = FindChildRecursive(transform, "Door_Pivot");
            if (lidPivot == null)
                lidPivot = FindChildRecursive(transform, "Lid_Pivot");
            if (lootAnchor == null)
                lootAnchor = FindChildRecursive(transform, "Loot_Anchor");

            if (doorPivot != null) _doorClosedRot = doorPivot.localRotation;
            if (lidPivot != null) _lidClosedRot = lidPivot.localRotation;

            if (highlightRenderer == null)
                highlightRenderer = GetComponentInChildren<Renderer>();

            if (highlightRenderer != null && highlightRenderer.material != null &&
                highlightRenderer.material.HasProperty("_EmissionColor"))
            {
                _originalEmission = highlightRenderer.material.GetColor("_EmissionColor");
                _hasEmission = true;
            }
        }

        public void LoadDefinitionFromRegistry()
        {
            var reg = GameDataRegistry.Instance;
            if (reg == null) return;
            if (!reg.IsLoaded) reg.LoadAllData();

            var def = reg.GetDepot(depotId);
            if (def != null)
            {
                depotType = def.depotType;
                capacity = def.capacity > 0 ? def.capacity : capacity;
                holdHours = def.holdHours > 0f ? def.holdHours : holdHours;
                cameraRisk = def.cameraRisk;
                burnThreshold = def.burnThreshold > 0 ? def.burnThreshold : burnThreshold;
            }

            depotKind = ParseDepotKind(depotType);
        }

        public void Interact(GameObject interactor)
        {
            if (isBurned)
            {
                SimpleAudioPlayer.PlaySfx3D("SFX_Phone_Alert_High", transform.position);
                NotificationService.Instance?.PushNotification(
                    "ch_law_heat",
                    "depot_burned_" + depotId,
                    "Depot Burned",
                    $"Depot {depotId} is under surveillance and cannot be used.",
                    NotificationPriority.High);
                return;
            }

            ulong clientId = ServerAuthorityBus.Instance != null ? ServerAuthorityBus.Instance.LocalClientId : 0;

            // Open the depot door/lid
            SetOpen(true);

            // 1. Check if this depot is an active Pay Depot for an order
            if (OrderDepotManager.Instance != null)
            {
                var payOrder = OrderDepotManager.Instance.FindActivePayOrderForDepot(depotId);
                if (payOrder != null)
                {
                    OrderDepotManager.Instance.TryDepositPayment(payOrder.orderId, clientId);
                    RegisterUsageAndCameraRisk(clientId);
                    return;
                }

                // 2. Check if this depot is an active Drop Depot ready for pickup
                var dropOrder = OrderDepotManager.Instance.FindReadyDropOrderForDepot(depotId);
                if (dropOrder != null)
                {
                    OrderDepotManager.Instance.TryPickupDrop(dropOrder.orderId, clientId);
                    RegisterUsageAndCameraRisk(clientId);
                    return;
                }
            }

            // 3. Generic withdraw of first available stored slot with anti-dupe lock
            if (_storedItems.Count > 0)
            {
                if (TryWithdrawSlot(clientId, 0, out var payload))
                {
                    NotificationService.Instance?.PushNotification(
                        "ch_orders",
                        "depot_withdraw_" + depotId,
                        "Item Collected",
                        $"Collected {payload.itemId} x{payload.quantity} from {depotId}.",
                        NotificationPriority.Normal);
                }
            }
            else
            {
                // Toggle door closed if empty and already open
                SetOpen(!IsOpen);
            }
        }

        public void SetOpen(bool open)
        {
            if (IsOpen == open) return;
            IsOpen = open;
            SimpleAudioPlayer.PlaySfx3D(IsOpen ? "SFX_Depot_Open" : "SFX_Depot_Close", transform.position);
        }

        public bool TryDepositItem(ulong clientId, DepotItemPayload payload)
        {
            if (isBurned || payload == null) return false;
            if (_storedItems.Count >= capacity) return false;

            string lockKey = BuildSlotLockKey(_storedItems.Count);
            if (ServerAuthorityBus.Instance != null &&
                !ServerAuthorityBus.Instance.TryClaimLock(lockKey, clientId, antiDupeLockSeconds))
            {
                return false;
            }

            try
            {
                _storedItems.Add(payload);
                UpdateLootAnchorVisual();
                OnItemDeposited?.Invoke(this, payload);
                return true;
            }
            finally
            {
                ServerAuthorityBus.Instance?.ReleaseLock(lockKey);
            }
        }

        /// <summary>
        /// Server-authoritative slot claim + atomic withdrawal preventing 2 co-op clients
        /// from duping the same depot item on the same tick.
        /// </summary>
        public bool TryWithdrawSlot(ulong clientId, int slotIndex, out DepotItemPayload withdrawn)
        {
            withdrawn = null;
            if (slotIndex < 0 || slotIndex >= _storedItems.Count)
                return false;

            string lockKey = BuildSlotLockKey(slotIndex);
            if (ServerAuthorityBus.Instance != null &&
                !ServerAuthorityBus.Instance.TryClaimLock(lockKey, clientId, antiDupeLockSeconds))
            {
                Debug.LogWarning($"[DepotInteractable] Anti-dupe lock rejected concurrent withdraw on {lockKey} by client {clientId}");
                return false;
            }

            try
            {
                if (slotIndex >= _storedItems.Count)
                    return false;

                withdrawn = _storedItems[slotIndex];
                _storedItems.RemoveAt(slotIndex);
                UpdateLootAnchorVisual();
                OnItemWithdrawn?.Invoke(this, withdrawn);
                return true;
            }
            finally
            {
                ServerAuthorityBus.Instance?.ReleaseLock(lockKey);
            }
        }

        public bool RemoveOrderPayload(string orderId)
        {
            for (int i = _storedItems.Count - 1; i >= 0; i--)
            {
                if (_storedItems[i].orderId == orderId)
                {
                    _storedItems.RemoveAt(i);
                    UpdateLootAnchorVisual();
                    return true;
                }
            }
            return false;
        }

        public void BurnDepot(ulong triggeringClientId)
        {
            if (isBurned) return;
            isBurned = true;
            float heatSpike = GameDataRegistry.Instance?.OrdersData?.rules?.trustPenalties?.heatSpikeOnBurnedDepot ?? 15f;
            ServerAuthorityBus.Instance?.AddHeat(triggeringClientId, heatSpike);
            OnDepotBurned?.Invoke(this);

            NotificationService.Instance?.PushNotification(
                "ch_law_heat",
                "depot_burned_" + depotId,
                "DEPOT COMPROMISED",
                $"Depot {depotId} has been burned by police cameras! (+{heatSpike:F0} Heat)",
                NotificationPriority.Emergency);
        }

        public string GetStatusLabel()
        {
            if (isBurned) return "BURNED";
            if (OrderDepotManager.Instance != null)
            {
                if (OrderDepotManager.Instance.FindActivePayOrderForDepot(depotId) != null) return "PAY DEPOT";
                if (OrderDepotManager.Instance.FindReadyDropOrderForDepot(depotId) != null) return "DROP READY";
            }
            return _storedItems.Count > 0 ? $"LOOT ({_storedItems.Count})" : "IDLE";
        }

        public void SetHighlighted(bool on)
        {
            if (!_hasEmission || highlightRenderer == null || highlightRenderer.material == null)
                return;

            Color tint = isBurned ? new Color(0.6f, 0.1f, 0.1f) : new Color(0.25f, 0.45f, 0.6f);
            highlightRenderer.material.SetColor("_EmissionColor", on ? tint : _originalEmission);
        }

        private void RegisterUsageAndCameraRisk(ulong clientId)
        {
            usageCount++;
            if (UnityEngine.Random.value < cameraRisk)
            {
                ServerAuthorityBus.Instance?.AddHeat(clientId, 4f);
            }

            if (burnThreshold > 0 && usageCount >= burnThreshold)
            {
                BurnDepot(clientId);
            }
        }

        private string BuildSlotLockKey(int slotIndex) => $"depot:{depotId}:slot:{slotIndex}";

        private void UpdateLootAnchorVisual()
        {
            if (lootAnchor == null) return;
            bool hasLoot = _storedItems.Count > 0;

            if (hasLoot && _lootVisualMarker == null)
            {
                _lootVisualMarker = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _lootVisualMarker.name = "Depot_Loot_Package";
                _lootVisualMarker.transform.SetParent(lootAnchor, false);
                _lootVisualMarker.transform.localPosition = Vector3.zero;
                _lootVisualMarker.transform.localScale = new Vector3(0.22f, 0.14f, 0.28f);
                var col = _lootVisualMarker.GetComponent<Collider>();
                if (col != null) Destroy(col);
            }

            if (_lootVisualMarker != null)
                _lootVisualMarker.SetActive(hasLoot);
        }

        private static DepotKind ParseDepotKind(string type)
        {
            switch (type)
            {
                case "loose_brick": return DepotKind.LooseBrick;
                case "park_bin": return DepotKind.ParkBin;
                case "abandoned_trunk": return DepotKind.AbandonedTrunk;
                case "front_counter": return DepotKind.FrontCounter;
                case "sewer_manhole": return DepotKind.SewerManhole;
                case "custom_safe": return DepotKind.CustomSafe;
                case "faction_crate": return DepotKind.FactionCrate;
                default: return DepotKind.StationLocker;
            }
        }

        private static Transform FindChildRecursive(Transform parent, string name)
        {
            if (parent == null) return null;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform c = parent.GetChild(i);
                if (string.Equals(c.name, name, StringComparison.OrdinalIgnoreCase))
                    return c;
                Transform deeper = FindChildRecursive(c, name);
                if (deeper != null) return deeper;
            }
            return null;
        }
    }
}
