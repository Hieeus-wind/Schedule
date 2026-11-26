using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;
using ScheduleI.Phone;

namespace ScheduleI.Depots
{
    public enum DepotOrderState
    {
        Offered,
        AwaitingPayment,
        PaymentDeposited,
        ReadyForPickup,
        Completed,
        Expired,
        Cancelled
    }

    [Serializable]
    public class ActiveDepotOrder
    {
        public string orderId;
        public string templateId;
        public string supplierNpcId;
        public string itemId;
        public int quantity;
        public float agreedPrice;
        public string payDepotId;
        public string dropDepotId;
        public DepotOrderState state;
        public double createdAtHour;
        public double paymentDeadlineHour;
        public double expiryDeadlineHour;
        public int latePaymentTrustPenalty;
        public float antiDupeLockSeconds;
        public string claimNonce;
        public bool latePenaltyApplied;
        public bool isHotMachine;
        public string machineSerialNumber;
    }

    [Serializable]
    public class PendingShopDelivery
    {
        public string deliveryId;
        public string shopId;
        public string itemId;
        public int quantity;
        public float costPaid;
        public double arrivalAtHour;
    }

    /// <summary>
    /// Orchestrates the full SMS -> Pay Depot (cash envelope) -> Drop Depot (goods pickup) lifecycle,
    /// late-payment expiry (-Trust / cancel), server-authoritative anti-dupe locking,
    /// and OrderingApp legal shop Drop Box deliveries.
    /// </summary>
    public class OrderDepotManager : MonoBehaviour
    {
        public static OrderDepotManager Instance { get; private set; }

        private readonly List<ActiveDepotOrder> _activeOrders = new List<ActiveDepotOrder>();
        private readonly List<PendingShopDelivery> _pendingDeliveries = new List<PendingShopDelivery>();
        private readonly List<DepotInteractable> _registeredDepots = new List<DepotInteractable>();
        private readonly List<DropBoxInteractable> _registeredDropBoxes = new List<DropBoxInteractable>();

        public IReadOnlyList<ActiveDepotOrder> ActiveOrders => _activeOrders;
        public IReadOnlyList<PendingShopDelivery> PendingDeliveries => _pendingDeliveries;
        public IReadOnlyList<DepotInteractable> RegisteredDepots => _registeredDepots;

        public event Action<ActiveDepotOrder> OnOrderStateChanged;
        public event Action<ulong, string, int, ActiveDepotOrder> OnOrderItemAwarded;
        public event Action<PendingShopDelivery> OnShopDeliveryArrived;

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

        private void Start()
        {
            if (WorldClock.Instance != null)
            {
                WorldClock.Instance.OnHourChanged += HandleHourChanged;
            }
        }

        public void RegisterDepot(DepotInteractable depot)
        {
            if (depot != null && !_registeredDepots.Contains(depot))
                _registeredDepots.Add(depot);
        }

        public void UnregisterDepot(DepotInteractable depot)
        {
            if (depot != null)
                _registeredDepots.Remove(depot);
        }

        public void RegisterDropBox(DropBoxInteractable dropBox)
        {
            if (dropBox != null && !_registeredDropBoxes.Contains(dropBox))
                _registeredDropBoxes.Add(dropBox);
        }

        public void UnregisterDropBox(DropBoxInteractable dropBox)
        {
            if (dropBox != null)
                _registeredDropBoxes.Remove(dropBox);
        }

        public DepotInteractable GetDepotById(string depotId)
        {
            for (int i = 0; i < _registeredDepots.Count; i++)
            {
                if (_registeredDepots[i] != null && _registeredDepots[i].depotId == depotId)
                    return _registeredDepots[i];
            }
            return null;
        }

        /// <summary>
        /// Creates a 2-Depot order from an orders.json template and pushes an SMS offer to MessagesApp.
        /// </summary>
        public ActiveDepotOrder CreateOfferFromTemplate(
            string orderTemplateId,
            string supplierNpcId,
            string itemId,
            int quantity,
            float unitPrice)
        {
            var reg = GameDataRegistry.Instance;
            var tpl = reg?.GetOrderTemplate(orderTemplateId);

            string payId = ResolveAvailableDepotId(tpl != null ? tpl.payDepotId : null, null);
            string dropId = ResolveAvailableDepotId(tpl != null ? tpl.dropDepotId : null, payId);

            double nowHour = WorldClock.Instance != null ? WorldClock.Instance.TotalGameHours : 8d;
            float payWin = tpl != null && tpl.paymentWindowHours > 0f ? tpl.paymentWindowHours : 4f;
            float expWin = tpl != null && tpl.expiryHours > 0f ? tpl.expiryHours : 12f;
            float rewardMult = tpl != null && tpl.baseRewardMultiplier > 0f ? tpl.baseRewardMultiplier : 1f;

            var order = new ActiveDepotOrder
            {
                orderId = "ORD-" + Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant(),
                templateId = orderTemplateId ?? "custom",
                supplierNpcId = string.IsNullOrEmpty(supplierNpcId) ? "npc_fixer_hung" : supplierNpcId,
                itemId = itemId,
                quantity = Mathf.Max(1, quantity),
                agreedPrice = Mathf.Round(unitPrice * Mathf.Max(1, quantity) * rewardMult),
                payDepotId = payId,
                dropDepotId = dropId,
                state = DepotOrderState.Offered,
                createdAtHour = nowHour,
                paymentDeadlineHour = nowHour + payWin,
                expiryDeadlineHour = nowHour + expWin,
                latePaymentTrustPenalty = tpl != null ? tpl.latePaymentTrustPenalty : -8,
                antiDupeLockSeconds = tpl != null && tpl.antiDupeLockSeconds > 0f ? tpl.antiDupeLockSeconds : 10f,
                claimNonce = Guid.NewGuid().ToString("N")
            };

            _activeOrders.Add(order);
            OnOrderStateChanged?.Invoke(order);

            PhoneOSController.Instance?.Messages?.ReceiveSms(
                order.supplierNpcId,
                order.supplierNpcId,
                $"Offer: {order.itemId} x{order.quantity} for ${order.agreedPrice:F0}. Pay at {order.payDepotId}, Drop at {order.dropDepotId}.",
                tpl != null ? tpl.smsTemplateId : "sms_deal_street_offer",
                order.orderId,
                order.agreedPrice);

            return order;
        }

        /// <summary>
        /// Creates a DarkNet underground machine order using the 2-Depot Pay + Drop flow.
        /// </summary>
        public ActiveDepotOrder CreateDarkNetMachineOrder(BlackMarketMachineListingDef listing)
        {
            if (listing == null) return null;

            string payId = ResolveAvailableDepotId(null, null);
            string dropId = ResolveAvailableDepotId(null, payId);
            double nowHour = WorldClock.Instance != null ? WorldClock.Instance.TotalGameHours : 8d;

            var order = new ActiveDepotOrder
            {
                orderId = "BM-" + Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant(),
                templateId = listing.id,
                supplierNpcId = string.IsNullOrEmpty(listing.brokerNpcId) ? "npc_broker_kane" : listing.brokerNpcId,
                itemId = listing.machineId,
                quantity = 1,
                agreedPrice = listing.blackMarketPrice,
                payDepotId = payId,
                dropDepotId = dropId,
                state = DepotOrderState.Offered,
                createdAtHour = nowHour,
                paymentDeadlineHour = nowHour + 4d,
                expiryDeadlineHour = nowHour + 12d,
                latePaymentTrustPenalty = -10,
                antiDupeLockSeconds = 12f,
                claimNonce = Guid.NewGuid().ToString("N"),
                isHotMachine = listing.hot,
                machineSerialNumber = listing.serialNumber
            };

            _activeOrders.Add(order);
            OnOrderStateChanged?.Invoke(order);
            return order;
        }

        public bool AcceptOrder(string orderId, float finalPrice)
        {
            var order = FindOrder(orderId);
            if (order == null || order.state != DepotOrderState.Offered)
                return false;

            if (finalPrice > 0f)
                order.agreedPrice = finalPrice;

            order.state = DepotOrderState.AwaitingPayment;
            OnOrderStateChanged?.Invoke(order);

            NotificationService.Instance?.PushNotification(
                "ch_orders",
                "order_pay_" + order.orderId,
                "Pay Depot Assigned",
                $"Deposit ${order.agreedPrice:F0} cash envelope at {order.payDepotId}.",
                NotificationPriority.High,
                targetAppId: "app_map");

            return true;
        }

        public bool DeclineOrder(string orderId)
        {
            var order = FindOrder(orderId);
            if (order == null) return false;

            order.state = DepotOrderState.Cancelled;
            OnOrderStateChanged?.Invoke(order);
            return true;
        }

        public bool ExtendOrderWindow(string orderId, float extraHours)
        {
            var order = FindOrder(orderId);
            if (order == null) return false;

            order.paymentDeadlineHour += extraHours;
            order.expiryDeadlineHour += extraHours;
            return true;
        }

        /// <summary>
        /// Step 1 of 2-Depot flow: Player deposits cash envelope at the Pay Depot.
        /// Server-authoritative lock prevents double-payment or race conditions in Co-op.
        /// </summary>
        public bool TryDepositPayment(string orderId, ulong clientId)
        {
            var order = FindOrder(orderId);
            if (order == null || order.state != DepotOrderState.AwaitingPayment)
                return false;

            string lockKey = $"order:{order.orderId}:pay";
            if (ServerAuthorityBus.Instance != null &&
                !ServerAuthorityBus.Instance.TryClaimLock(lockKey, clientId, order.antiDupeLockSeconds))
            {
                return false;
            }

            try
            {
                if (order.state != DepotOrderState.AwaitingPayment)
                    return false;

                if (ServerAuthorityBus.Instance != null &&
                    !ServerAuthorityBus.Instance.TrySpendAnyCash(clientId, order.agreedPrice))
                {
                    NotificationService.Instance?.PushNotification(
                        "ch_orders",
                        "insufficient_cash_" + order.orderId,
                        "Insufficient Cash",
                        $"Need ${order.agreedPrice:F0} to deposit into {order.payDepotId}.",
                        NotificationPriority.High);
                    return false;
                }

                order.state = DepotOrderState.PaymentDeposited;
                OnOrderStateChanged?.Invoke(order);
                SimpleAudioPlayer.PlaySfx2D("SFX_UI_Cash_Register");

                // Immediately spawn goods at the Drop Depot
                SpawnDropAtDropDepot(order, clientId);
                return true;
            }
            finally
            {
                ServerAuthorityBus.Instance?.ReleaseLock(lockKey);
            }
        }

        /// <summary>
        /// Step 2 of 2-Depot flow: Player picks up goods at the Drop Depot.
        /// Protected by server-authoritative anti-dupe lock so 2 co-op clients cannot both claim the goods!
        /// </summary>
        public bool TryPickupDrop(string orderId, ulong clientId)
        {
            var order = FindOrder(orderId);
            if (order == null || order.state != DepotOrderState.ReadyForPickup)
                return false;

            string lockKey = $"order:{order.orderId}:pickup:{order.claimNonce}";
            if (ServerAuthorityBus.Instance != null &&
                !ServerAuthorityBus.Instance.TryClaimLock(lockKey, clientId, order.antiDupeLockSeconds))
            {
                Debug.LogWarning($"[OrderDepotManager] Anti-dupe lock blocked concurrent pickup of {orderId} by client {clientId}");
                return false;
            }

            try
            {
                if (order.state != DepotOrderState.ReadyForPickup)
                    return false;

                order.state = DepotOrderState.Completed;
                order.claimNonce = "CLAIMED_" + clientId;

                var dropDepot = GetDepotById(order.dropDepotId);
                dropDepot?.RemoveOrderPayload(order.orderId);

                // Reward small trust bonus for completing on time
                if (!order.latePenaltyApplied && ServerAuthorityBus.Instance != null)
                {
                    ServerAuthorityBus.Instance.ModifyNpcTrust(clientId, order.supplierNpcId, 4);
                }

                OnOrderItemAwarded?.Invoke(clientId, order.itemId, order.quantity, order);
                OnOrderStateChanged?.Invoke(order);

                NotificationService.Instance?.PushNotification(
                    "ch_orders",
                    "order_complete_" + order.orderId,
                    "Drop Collected!",
                    $"Picked up {order.itemId} x{order.quantity} from {order.dropDepotId}.",
                    NotificationPriority.High);

                return true;
            }
            finally
            {
                ServerAuthorityBus.Instance?.ReleaseLock(lockKey);
            }
        }

        public ActiveDepotOrder FindActivePayOrderForDepot(string depotId)
        {
            for (int i = 0; i < _activeOrders.Count; i++)
            {
                var o = _activeOrders[i];
                if (o.state == DepotOrderState.AwaitingPayment && o.payDepotId == depotId)
                    return o;
            }
            return null;
        }

        public ActiveDepotOrder FindReadyDropOrderForDepot(string depotId)
        {
            for (int i = 0; i < _activeOrders.Count; i++)
            {
                var o = _activeOrders[i];
                if (o.state == DepotOrderState.ReadyForPickup && o.dropDepotId == depotId)
                    return o;
            }
            return null;
        }

        public PendingShopDelivery PlaceLegalShopOrder(string shopId, string itemId, int quantity, float totalCost)
        {
            var shop = GameDataRegistry.Instance?.GetShop(shopId);
            float hours = shop != null && shop.dropBoxDeliveryHours > 0f ? shop.dropBoxDeliveryHours : 4f;
            double now = WorldClock.Instance != null ? WorldClock.Instance.TotalGameHours : 8d;

            var delivery = new PendingShopDelivery
            {
                deliveryId = "DLV-" + Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant(),
                shopId = shopId,
                itemId = itemId,
                quantity = Mathf.Max(1, quantity),
                costPaid = totalCost,
                arrivalAtHour = now + hours
            };

            _pendingDeliveries.Add(delivery);
            return delivery;
        }

        private void SpawnDropAtDropDepot(ActiveDepotOrder order, ulong clientId)
        {
            var dropDepot = GetDepotById(order.dropDepotId);
            if (dropDepot != null)
            {
                dropDepot.TryDepositItem(clientId, new DepotItemPayload
                {
                    itemId = order.itemId,
                    quantity = order.quantity,
                    orderId = order.orderId,
                    claimNonce = order.claimNonce
                });
            }

            order.state = DepotOrderState.ReadyForPickup;
            OnOrderStateChanged?.Invoke(order);

            PhoneOSController.Instance?.Messages?.ReceiveSms(
                order.supplierNpcId,
                order.supplierNpcId,
                $"Cash received. Your {order.itemId} x{order.quantity} is ready at Drop Depot {order.dropDepotId}.",
                null,
                order.orderId);

            NotificationService.Instance?.PushNotification(
                "ch_orders",
                "order_drop_" + order.orderId,
                "Drop Depot Ready",
                $"Pick up {order.itemId} x{order.quantity} at {order.dropDepotId}.",
                NotificationPriority.High,
                targetAppId: "app_map");
        }

        private void HandleHourChanged(int _)
        {
            double now = WorldClock.Instance != null ? WorldClock.Instance.TotalGameHours : 0d;
            ulong localClient = ServerAuthorityBus.Instance != null ? ServerAuthorityBus.Instance.LocalClientId : 0;

            // 1. Check late payments and expired 2-Depot orders
            for (int i = 0; i < _activeOrders.Count; i++)
            {
                var o = _activeOrders[i];
                if (o.state == DepotOrderState.AwaitingPayment)
                {
                    if (!o.latePenaltyApplied && now > o.paymentDeadlineHour)
                    {
                        o.latePenaltyApplied = true;
                        int penalty = o.latePaymentTrustPenalty != 0 ? o.latePaymentTrustPenalty : -8;
                        ServerAuthorityBus.Instance?.ModifyNpcTrust(localClient, o.supplierNpcId, penalty);

                        NotificationService.Instance?.PushNotification(
                            "ch_orders",
                            "late_pay_" + o.orderId,
                            "Late Payment!",
                            $"Missed payment window for {o.orderId} ({penalty} Trust). Pay ASAP before cancellation!",
                            NotificationPriority.High);
                    }

                    if (now > o.expiryDeadlineHour)
                    {
                        o.state = DepotOrderState.Expired;
                        int missPenalty = GameDataRegistry.Instance?.OrdersData?.rules?.trustPenalties?.missedPaymentTrustPenalty ?? -18;
                        ServerAuthorityBus.Instance?.ModifyNpcTrust(localClient, o.supplierNpcId, missPenalty);
                        OnOrderStateChanged?.Invoke(o);

                        NotificationService.Instance?.PushNotification(
                            "ch_orders",
                            "expired_" + o.orderId,
                            "Order Cancelled (Expired)",
                            $"Order {o.orderId} expired without payment ({missPenalty} Trust).",
                            NotificationPriority.High);
                    }
                }
                else if (o.state == DepotOrderState.ReadyForPickup && now > o.expiryDeadlineHour)
                {
                    o.state = DepotOrderState.Expired;
                    GetDepotById(o.dropDepotId)?.RemoveOrderPayload(o.orderId);
                    int abandonPenalty = GameDataRegistry.Instance?.OrdersData?.rules?.trustPenalties?.abandonedDropTrustPenalty ?? -12;
                    ServerAuthorityBus.Instance?.ModifyNpcTrust(localClient, o.supplierNpcId, abandonPenalty);
                    OnOrderStateChanged?.Invoke(o);
                }
            }

            // 2. Deliver ready OrderingApp packages to player Drop Box
            for (int i = _pendingDeliveries.Count - 1; i >= 0; i--)
            {
                var dlv = _pendingDeliveries[i];
                if (now >= dlv.arrivalAtHour)
                {
                    bool delivered = false;
                    for (int b = 0; b < _registeredDropBoxes.Count; b++)
                    {
                        if (_registeredDropBoxes[b] != null &&
                            _registeredDropBoxes[b].ReceiveDelivery(dlv.itemId, dlv.quantity, dlv.shopId))
                        {
                            delivered = true;
                            break;
                        }
                    }

                    if (delivered || _registeredDropBoxes.Count == 0)
                    {
                        _pendingDeliveries.RemoveAt(i);
                        OnShopDeliveryArrived?.Invoke(dlv);
                    }
                }
            }
        }

        private ActiveDepotOrder FindOrder(string orderId)
        {
            for (int i = 0; i < _activeOrders.Count; i++)
            {
                if (_activeOrders[i].orderId == orderId)
                    return _activeOrders[i];
            }
            return null;
        }

        private string ResolveAvailableDepotId(string preferredId, string excludeId)
        {
            if (!string.IsNullOrEmpty(preferredId) && preferredId != excludeId)
            {
                var dep = GetDepotById(preferredId);
                if (dep != null && !dep.isBurned)
                    return dep.depotId;
            }

            for (int i = 0; i < _registeredDepots.Count; i++)
            {
                var d = _registeredDepots[i];
                if (d != null && !d.isBurned && d.depotId != excludeId)
                    return d.depotId;
            }

            return !string.IsNullOrEmpty(preferredId) ? preferredId : "depot_res_north_01";
        }
    }
}
