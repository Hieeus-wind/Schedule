using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;
using ScheduleI.Phone;

namespace ScheduleI.Depots
{
    [Serializable]
    public class DropBoxDeliveryItem
    {
        public string itemId;
        public int quantity;
        public string shopId;
        public double deliveredAtHour;
        public bool isPerishable;
        public bool isSpoiled;
    }

    /// <summary>
    /// Player Home Drop Box (Tier 1 to Tier 3) with refrigeration & lock upgrades.
    /// Receives OrderingApp legal shop deliveries and protects withdrawals with ServerAuthorityBus anti-dupe locks.
    /// </summary>
    public class DropBoxInteractable : MonoBehaviour, IInteractable
    {
        [Header("Drop Box Upgrades (T1-T3)")]
        [Range(1, 3)]
        public int tier = 1;
        public bool hasRefrigeration;
        [Range(1, 3)]
        public int lockLevel = 1;
        public int maxCapacity = 10;

        [Header("3D Visuals")]
        public Transform lidPivot;
        public float lidOpenAngle = 80f;
        public Renderer highlightRenderer;

        public IReadOnlyList<DropBoxDeliveryItem> Contents => _contents;
        public bool IsOpen { get; private set; }

        private readonly List<DropBoxDeliveryItem> _contents = new List<DropBoxDeliveryItem>();
        private Quaternion _lidClosedRot;
        private Color _originalEmission;
        private bool _hasEmission;

        public event Action<DropBoxDeliveryItem> OnDeliveryReceived;
        public event Action<DropBoxDeliveryItem> OnItemCollected;

        public string InteractionPrompt =>
            _contents.Count > 0
                ? $"[E] Collect Drop Box T{tier} ({_contents.Count} packages)"
                : $"[E] Drop Box T{tier} (Empty{(hasRefrigeration ? " | Refrigerated" : "")})";

        public bool RequiresHold => false;
        public float HoldDuration => 0f;

        private void Awake()
        {
            ApplyTierStats();
            if (lidPivot == null)
                lidPivot = transform.Find("Lid_Pivot") ?? transform.Find("Door_Pivot");
            if (lidPivot != null)
                _lidClosedRot = lidPivot.localRotation;

            if (highlightRenderer == null)
                highlightRenderer = GetComponentInChildren<Renderer>();

            if (highlightRenderer != null && highlightRenderer.material != null &&
                highlightRenderer.material.HasProperty("_EmissionColor"))
            {
                _originalEmission = highlightRenderer.material.GetColor("_EmissionColor");
                _hasEmission = true;
            }
        }

        private void Start()
        {
            OrderDepotManager.Instance?.RegisterDropBox(this);
            if (WorldClock.Instance != null)
                WorldClock.Instance.OnHourChanged += HandleHourChanged;
        }

        private void OnDestroy()
        {
            OrderDepotManager.Instance?.UnregisterDropBox(this);
            if (WorldClock.Instance != null)
                WorldClock.Instance.OnHourChanged -= HandleHourChanged;
        }

        private void Update()
        {
            if (lidPivot != null)
            {
                Quaternion target = IsOpen
                    ? _lidClosedRot * Quaternion.Euler(-lidOpenAngle, 0f, 0f)
                    : _lidClosedRot;
                lidPivot.localRotation = Quaternion.Slerp(lidPivot.localRotation, target, Time.deltaTime * 6f);
            }
        }

        public void UpgradeTier(int newTier)
        {
            tier = Mathf.Clamp(newTier, 1, 3);
            ApplyTierStats();
            SimpleAudioPlayer.PlaySfx3D("SFX_UI_Unlock_Card", transform.position);
        }

        private void ApplyTierStats()
        {
            switch (tier)
            {
                case 3:
                    maxCapacity = 35;
                    hasRefrigeration = true;
                    lockLevel = 3;
                    break;
                case 2:
                    maxCapacity = 20;
                    hasRefrigeration = true;
                    lockLevel = 2;
                    break;
                default:
                    maxCapacity = 10;
                    hasRefrigeration = false;
                    lockLevel = 1;
                    break;
            }
        }

        public bool ReceiveDelivery(string itemId, int quantity, string shopId, bool isPerishable = false)
        {
            if (_contents.Count >= maxCapacity)
                return false;

            var item = new DropBoxDeliveryItem
            {
                itemId = itemId,
                quantity = Mathf.Max(1, quantity),
                shopId = shopId,
                deliveredAtHour = WorldClock.Instance != null ? WorldClock.Instance.TotalGameHours : 0d,
                isPerishable = isPerishable,
                isSpoiled = false
            };

            _contents.Add(item);
            OnDeliveryReceived?.Invoke(item);
            SimpleAudioPlayer.PlaySfx3D("SFX_Depot_Close", transform.position);

            NotificationService.Instance?.PushNotification(
                "ch_orders",
                "dropbox_delivery",
                "Drop Box Delivery Arrived",
                $"{item.itemId} x{item.quantity} from {shopId} is waiting in your Drop Box.",
                NotificationPriority.Normal,
                targetAppId: "app_ordering");

            return true;
        }

        public void Interact(GameObject interactor)
        {
            IsOpen = !IsOpen;
            if (_contents.Count == 0)
            {
                SimpleAudioPlayer.PlaySfx3D("SFX_Depot_Open", transform.position);
                return;
            }

            ulong clientId = ServerAuthorityBus.Instance != null ? ServerAuthorityBus.Instance.LocalClientId : 0;
            string lockKey = $"dropbox:{gameObject.GetInstanceID()}:collect";

            if (ServerAuthorityBus.Instance != null &&
                !ServerAuthorityBus.Instance.TryClaimLock(lockKey, clientId, 3f))
            {
                return;
            }

            try
            {
                int collectedCount = _contents.Count;
                while (_contents.Count > 0)
                {
                    var item = _contents[0];
                    _contents.RemoveAt(0);
                    OnItemCollected?.Invoke(item);
                }

                SimpleAudioPlayer.PlaySfx3D("SFX_Depot_Open", transform.position);
                NotificationService.Instance?.PushNotification(
                    "ch_orders",
                    "dropbox_collected",
                    "Packages Collected",
                    $"Collected {collectedCount} delivery package(s) from Drop Box T{tier}.",
                    NotificationPriority.Low);
            }
            finally
            {
                ServerAuthorityBus.Instance?.ReleaseLock(lockKey);
            }
        }

        private void HandleHourChanged(int _)
        {
            if (hasRefrigeration || WorldClock.Instance == null)
                return;

            double now = WorldClock.Instance.TotalGameHours;
            for (int i = 0; i < _contents.Count; i++)
            {
                var item = _contents[i];
                if (item.isPerishable && !item.isSpoiled && (now - item.deliveredAtHour) >= 24d)
                {
                    item.isSpoiled = true;
                }
            }
        }

        public void SetHighlighted(bool on)
        {
            if (!_hasEmission || highlightRenderer == null || highlightRenderer.material == null)
                return;

            highlightRenderer.material.SetColor(
                "_EmissionColor",
                on ? new Color(0.2f, 0.5f, 0.35f) : _originalEmission);
        }
    }
}
