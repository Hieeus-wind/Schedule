using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;
using ScheduleI.Depots;

namespace ScheduleI.Phone
{
    // =========================================================================
    // 1. MESSAGES APP (SMS threads, 2-4 quick replies, haggling, co-op chat)
    // =========================================================================
    [Serializable]
    public class SmsMessageEntry
    {
        public string senderName;
        public string body;
        public bool isFromPlayer;
        public string timestamp;
    }

    [Serializable]
    public class SmsThread
    {
        public string threadId;
        public string contactNpcId;
        public string contactDisplayName;
        public bool isCoopChat;
        public string linkedOrderId;
        public float currentOfferPrice;
        public int haggleRounds;
        public List<SmsMessageEntry> messages = new List<SmsMessageEntry>();
        public List<QuickReplyDef> activeQuickReplies = new List<QuickReplyDef>();
    }

    public class MessagesApp : IPhoneApp
    {
        public string AppId => "app_messages";
        public AppDef Definition { get; private set; }

        private PhoneOSController _os;
        private readonly List<SmsThread> _threads = new List<SmsThread>();
        private SmsThread _selectedThread;
        private Vector2 _scroll;
        private string _coopDraft = string.Empty;

        public IReadOnlyList<SmsThread> Threads => _threads;

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;

            // Create default Co-op Chat thread
            _threads.Add(new SmsThread
            {
                threadId = "coop_squad",
                contactNpcId = "coop",
                contactDisplayName = "Co-op Crew Chat",
                isCoopChat = true,
                messages = new List<SmsMessageEntry>
                {
                    new SmsMessageEntry
                    {
                        senderName = "Crew",
                        body = "Ready for tonight's drops. Pin depots on MapApp!",
                        isFromPlayer = false,
                        timestamp = "08:00"
                    }
                }
            });
        }

        public void OnOpen()
        {
            if (_selectedThread == null && _threads.Count > 0)
                _selectedThread = _threads[0];
        }

        public void OnClose() { }
        public void Tick(float deltaTime) { }

        /// <summary>
        /// Pushes an incoming NPC SMS (optionally tied to a 2-Depot order & message_templates.json quick replies).
        /// </summary>
        public SmsThread ReceiveSms(
            string npcId,
            string displayName,
            string body,
            string smsTemplateId = null,
            string linkedOrderId = null,
            float offerPrice = 0f)
        {
            SmsThread thread = _threads.Find(t => t.contactNpcId == npcId);
            if (thread == null)
            {
                thread = new SmsThread
                {
                    threadId = "sms_" + npcId,
                    contactNpcId = npcId,
                    contactDisplayName = string.IsNullOrEmpty(displayName) ? npcId : displayName
                };
                _threads.Insert(0, thread);
            }

            string time = WorldClock.Instance != null ? WorldClock.Instance.GetFormattedTime() : "08:00";
            thread.messages.Add(new SmsMessageEntry
            {
                senderName = thread.contactDisplayName,
                body = body,
                isFromPlayer = false,
                timestamp = time
            });

            if (!string.IsNullOrEmpty(linkedOrderId))
                thread.linkedOrderId = linkedOrderId;
            if (offerPrice > 0f)
                thread.currentOfferPrice = offerPrice;

            thread.activeQuickReplies.Clear();
            var tpl = !string.IsNullOrEmpty(smsTemplateId)
                ? GameDataRegistry.Instance?.GetMessageTemplate(smsTemplateId)
                : null;

            if (tpl != null && tpl.quickReplies != null && tpl.quickReplies.Count > 0)
            {
                thread.activeQuickReplies.AddRange(tpl.quickReplies);
            }
            else if (!string.IsNullOrEmpty(linkedOrderId))
            {
                // Default 3 quick replies for deals
                thread.activeQuickReplies.Add(new QuickReplyDef { id = "accept", labelKey = "Accept Deal", action = "accept_order", trustDelta = 2 });
                thread.activeQuickReplies.Add(new QuickReplyDef { id = "haggle", labelKey = "Haggle +15%", action = "counter_price_up", trustDelta = 0 });
                thread.activeQuickReplies.Add(new QuickReplyDef { id = "decline", labelKey = "Decline", action = "decline_order", trustDelta = -1 });
            }

            NotificationService.Instance?.PushNotification(
                "ch_messages",
                "sms_" + npcId,
                $"SMS: {thread.contactDisplayName}",
                body,
                NotificationPriority.Normal,
                requiresSignal: true,
                targetAppId: AppId);

            return thread;
        }

        public void SendQuickReply(SmsThread thread, QuickReplyDef reply)
        {
            if (thread == null || reply == null) return;
            if (_os?.Hardware != null && !_os.Hardware.HasSignal)
            {
                _os.ShowToast("No Signal!");
                return;
            }

            string label = LocalizationManager.GetText(reply.labelKey);
            string time = WorldClock.Instance != null ? WorldClock.Instance.GetFormattedTime() : "08:00";
            thread.messages.Add(new SmsMessageEntry
            {
                senderName = "You",
                body = label,
                isFromPlayer = true,
                timestamp = time
            });

            if (reply.trustDelta != 0 && ServerAuthorityBus.Instance != null)
            {
                ServerAuthorityBus.Instance.ModifyNpcTrust(
                    ServerAuthorityBus.Instance.LocalClientId,
                    thread.contactNpcId,
                    reply.trustDelta);
            }

            HandleQuickReplyAction(thread, reply.action);
            _os?.Hardware?.TriggerTapFeedback();
        }

        public void SendCoopMessage(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var coop = _threads.Find(t => t.isCoopChat);
            if (coop == null) return;

            string time = WorldClock.Instance != null ? WorldClock.Instance.GetFormattedTime() : "08:00";
            coop.messages.Add(new SmsMessageEntry
            {
                senderName = "You",
                body = text.Trim(),
                isFromPlayer = true,
                timestamp = time
            });
            _os?.Hardware?.TriggerTapFeedback();
        }

        private void HandleQuickReplyAction(SmsThread thread, string action)
        {
            string time = WorldClock.Instance != null ? WorldClock.Instance.GetFormattedTime() : "08:00";
            switch (action)
            {
                case "accept_order":
                    thread.activeQuickReplies.Clear();
                    if (!string.IsNullOrEmpty(thread.linkedOrderId) && OrderDepotManager.Instance != null)
                    {
                        OrderDepotManager.Instance.AcceptOrder(thread.linkedOrderId, thread.currentOfferPrice);
                    }
                    thread.messages.Add(new SmsMessageEntry
                    {
                        senderName = thread.contactDisplayName,
                        body = $"Deal locked at ${thread.currentOfferPrice:F0}. Drop cash at the Pay Depot before deadline.",
                        isFromPlayer = false,
                        timestamp = time
                    });
                    break;

                case "counter_price_up":
                case "haggle_firm":
                case "haggle_compromise":
                    thread.haggleRounds++;
                    float mult = action == "haggle_compromise" ? 1.08f : 1.15f;
                    thread.currentOfferPrice = Mathf.Round(thread.currentOfferPrice * mult);
                    if (thread.haggleRounds >= 2)
                    {
                        thread.activeQuickReplies.Clear();
                        thread.activeQuickReplies.Add(new QuickReplyDef { id = "accept", labelKey = $"Accept (${thread.currentOfferPrice:F0})", action = "accept_order", trustDelta = 1 });
                        thread.activeQuickReplies.Add(new QuickReplyDef { id = "decline", labelKey = "Walk Away", action = "decline_order", trustDelta = -2 });
                    }
                    thread.messages.Add(new SmsMessageEntry
                    {
                        senderName = thread.contactDisplayName,
                        body = $"Fine, I can move to ${thread.currentOfferPrice:F0}. Take it or leave it.",
                        isFromPlayer = false,
                        timestamp = time
                    });
                    break;

                case "extend_window":
                    if (!string.IsNullOrEmpty(thread.linkedOrderId) && OrderDepotManager.Instance != null)
                    {
                        OrderDepotManager.Instance.ExtendOrderWindow(thread.linkedOrderId, 2f);
                    }
                    thread.messages.Add(new SmsMessageEntry
                    {
                        senderName = thread.contactDisplayName,
                        body = "You get 2 extra hours. Don't waste my time.",
                        isFromPlayer = false,
                        timestamp = time
                    });
                    break;

                case "decline_order":
                    thread.activeQuickReplies.Clear();
                    if (!string.IsNullOrEmpty(thread.linkedOrderId) && OrderDepotManager.Instance != null)
                    {
                        OrderDepotManager.Instance.DeclineOrder(thread.linkedOrderId);
                    }
                    thread.messages.Add(new SmsMessageEntry
                    {
                        senderName = thread.contactDisplayName,
                        body = "Alright, maybe next time.",
                        isFromPlayer = false,
                        timestamp = time
                    });
                    break;
            }
        }

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>Messages (SMS & Co-op)</b>");

            // Thread selector row
            GUILayout.BeginHorizontal();
            for (int i = 0; i < Mathf.Min(_threads.Count, 4); i++)
            {
                var t = _threads[i];
                if (GUILayout.Button(t.contactDisplayName, GUILayout.Height(24f)))
                    _selectedThread = t;
            }
            GUILayout.EndHorizontal();

            if (_selectedThread == null)
            {
                GUILayout.Label("No messages yet.");
                GUILayout.EndArea();
                return;
            }

            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(r.height - 150f));
            for (int i = 0; i < _selectedThread.messages.Count; i++)
            {
                var m = _selectedThread.messages[i];
                string prefix = m.isFromPlayer ? "[You]" : $"[{m.senderName}]";
                GUILayout.Label($"{m.timestamp} {prefix}: {m.body}");
            }
            GUILayout.EndScrollView();

            if (_selectedThread.isCoopChat)
            {
                GUILayout.BeginHorizontal();
                _coopDraft = GUILayout.TextField(_coopDraft);
                if (GUILayout.Button("Send", GUILayout.Width(55f)))
                {
                    SendCoopMessage(_coopDraft);
                    _coopDraft = string.Empty;
                }
                GUILayout.EndHorizontal();
            }
            else if (_selectedThread.activeQuickReplies.Count > 0)
            {
                GUILayout.Label("Quick Replies:");
                for (int i = 0; i < _selectedThread.activeQuickReplies.Count; i++)
                {
                    var qr = _selectedThread.activeQuickReplies[i];
                    string text = LocalizationManager.GetText(qr.labelKey);
                    if (GUILayout.Button(text, GUILayout.Height(24f)))
                    {
                        SendQuickReply(_selectedThread, qr);
                        break;
                    }
                }
            }

            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 2. CONTACTS APP (NPC Trust meter + discovered NPC home schedules)
    // =========================================================================
    public class ContactsApp : IPhoneApp
    {
        public string AppId => "app_contacts";
        public AppDef Definition { get; private set; }

        private PhoneOSController _os;
        private readonly HashSet<string> _discoveredSchedules = new HashSet<string>();
        private Vector2 _scroll;

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;
        }

        public void OnOpen() { }
        public void OnClose() { }
        public void Tick(float deltaTime) { }

        public void DiscoverSchedule(string npcId)
        {
            if (!string.IsNullOrEmpty(npcId))
                _discoveredSchedules.Add(npcId);
        }

        public bool IsScheduleDiscovered(string npcId) => _discoveredSchedules.Contains(npcId);

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>Contacts & NPC Trust</b>");
            _scroll = GUILayout.BeginScrollView(_scroll);

            var reg = GameDataRegistry.Instance;
            var state = ServerAuthorityBus.Instance?.LocalPlayerState;

            if (reg != null && reg.SpecialNpcsData != null && reg.SpecialNpcsData.npcs != null)
            {
                int count = Mathf.Min(reg.SpecialNpcsData.npcs.Count, 12);
                for (int i = 0; i < count; i++)
                {
                    var npc = reg.SpecialNpcsData.npcs[i];
                    int trust = state != null ? state.GetNpcTrust(npc.id) : 0;
                    string name = LocalizationManager.GetText(npc.nameKey);
                    if (name == npc.nameKey) name = npc.id;

                    GUILayout.BeginVertical("box");
                    GUILayout.Label($"<b>{name}</b> ({npc.role}) | Trust: {trust}");

                    var house = reg.GetHouseByNpc(npc.id);
                    if (house != null)
                    {
                        if (_discoveredSchedules.Contains(npc.id))
                        {
                            GUILayout.Label($"Door {house.doorNumber} ({house.districtId}) — Schedule Known");
                        }
                        else
                        {
                            GUILayout.Label($"Door {house.doorNumber} — Schedule Unknown (Visit or ask intel)");
                        }
                    }
                    GUILayout.EndVertical();
                }
            }
            else
            {
                GUILayout.Label("No contacts loaded.");
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 3. MAP APP (Toggleable layers: Depots, Heat, NPC Houses, Co-op 3D Pins)
    // =========================================================================
    [Serializable]
    public class CoopMapPin
    {
        public string label;
        public Vector3 worldPosition;
        public ulong authorClientId;
    }

    public class MapApp : IPhoneApp
    {
        public string AppId => "app_map";
        public AppDef Definition { get; private set; }

        public bool showDepotsLayer = true;
        public bool showHeatLayer = true;
        public bool showNpcHousesLayer = true;
        public bool showCoopPinsLayer = true;

        private PhoneOSController _os;
        private readonly List<CoopMapPin> _coopPins = new List<CoopMapPin>();
        private Vector2 _scroll;

        public IReadOnlyList<CoopMapPin> CoopPins => _coopPins;

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;
        }

        public void OnOpen() { }
        public void OnClose() { }
        public void Tick(float deltaTime) { }

        public void AddCoopPin(string label, Vector3 worldPos)
        {
            ulong cid = ServerAuthorityBus.Instance != null ? ServerAuthorityBus.Instance.LocalClientId : 0;
            _coopPins.Add(new CoopMapPin { label = label, worldPosition = worldPos, authorClientId = cid });
        }

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>City Map & Layers</b>");

            GUILayout.BeginHorizontal();
            showDepotsLayer = GUILayout.Toggle(showDepotsLayer, "Depots", "button");
            showHeatLayer = GUILayout.Toggle(showHeatLayer, "Heat", "button");
            showNpcHousesLayer = GUILayout.Toggle(showNpcHousesLayer, "Houses", "button");
            showCoopPinsLayer = GUILayout.Toggle(showCoopPinsLayer, "Co-op", "button");
            GUILayout.EndHorizontal();

            _scroll = GUILayout.BeginScrollView(_scroll);

            if (showHeatLayer && ServerAuthorityBus.Instance != null)
            {
                float heat = ServerAuthorityBus.Instance.LocalPlayerState.heat;
                GUILayout.Label($"[Heat Layer] Current Police Heat: {heat:F0}/100");
            }

            if (showDepotsLayer && OrderDepotManager.Instance != null)
            {
                GUILayout.Label("<b>Active Depots:</b>");
                var depots = OrderDepotManager.Instance.RegisteredDepots;
                for (int i = 0; i < depots.Count; i++)
                {
                    var d = depots[i];
                    if (d == null) continue;
                    Vector3 p = d.transform.position;
                    GUILayout.Label($"- {d.depotId} ({d.depotType}) [{d.GetStatusLabel()}] @ ({p.x:F0},{p.z:F0})");
                }
            }

            if (showNpcHousesLayer && GameDataRegistry.Instance?.NpcHousesData != null)
            {
                GUILayout.Label($"<b>NPC Houses:</b> {GameDataRegistry.Instance.NpcHousesData.houses.Count} registered");
            }

            if (showCoopPinsLayer)
            {
                GUILayout.Label($"<b>Co-op 3D Pins ({_coopPins.Count}):</b>");
                for (int i = 0; i < _coopPins.Count; i++)
                {
                    var pin = _coopPins[i];
                    GUILayout.Label($"* {pin.label} @ ({pin.worldPosition.x:F1}, {pin.worldPosition.z:F1})");
                }
                if (GUILayout.Button("+ Drop Pin at My Location", GUILayout.Height(24f)))
                {
                    Vector3 pos = _os != null ? _os.transform.position : Vector3.zero;
                    AddCoopPin($"Pin #{_coopPins.Count + 1}", pos);
                }
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 4. ORDERING APP (Legal shops -> DropBox delivery after delivery hours)
    // =========================================================================
    public class OrderingApp : IPhoneApp
    {
        public string AppId => "app_ordering";
        public AppDef Definition { get; private set; }

        private PhoneOSController _os;
        private int _selectedShopIndex;
        private Vector2 _scroll;

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;
        }

        public void OnOpen() { }
        public void OnClose() { }
        public void Tick(float deltaTime) { }

        public bool OrderItemFromShop(string shopId, string itemId, int quantity = 1)
        {
            if (_os?.Hardware != null && !_os.Hardware.HasSignal)
            {
                _os.ShowToast("No Signal!");
                return false;
            }

            var reg = GameDataRegistry.Instance;
            var shop = reg?.GetShop(shopId);
            if (shop == null) return false;

            float unitPrice = 25f;
            var itemDef = reg.GetItem(itemId);
            if (itemDef != null && itemDef.basePrice > 0f)
                unitPrice = itemDef.basePrice;
            else
            {
                var mchDef = reg.GetMachine(itemId);
                if (mchDef != null && mchDef.price > 0f)
                    unitPrice = mchDef.price;
            }

            float totalCost = unitPrice * quantity + shop.deliveryFee;
            ulong cid = ServerAuthorityBus.Instance != null ? ServerAuthorityBus.Instance.LocalClientId : 0;

            if (ServerAuthorityBus.Instance != null && !ServerAuthorityBus.Instance.TrySpendCleanCash(cid, totalCost))
            {
                _os?.ShowToast($"Need ${totalCost:F0} clean cash!");
                return false;
            }

            OrderDepotManager.Instance?.PlaceLegalShopOrder(shopId, itemId, quantity, totalCost);
            SimpleAudioPlayer.PlaySfx2D("SFX_UI_Cash_Register");
            _os?.ShowToast($"Ordered {itemId} -> DropBox ({shop.dropBoxDeliveryHours}h)");
            return true;
        }

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>Legal Supply Ordering -> Drop Box</b>");

            var shops = GameDataRegistry.Instance?.ShopsSuppliersData?.shops;
            if (shops == null || shops.Count == 0)
            {
                GUILayout.Label("No shops loaded.");
                GUILayout.EndArea();
                return;
            }

            GUILayout.BeginHorizontal();
            for (int i = 0; i < Mathf.Min(shops.Count, 4); i++)
            {
                string sName = LocalizationManager.GetText(shops[i].nameKey);
                if (sName == shops[i].nameKey) sName = shops[i].shopId;
                if (GUILayout.Button(sName, GUILayout.Height(24f)))
                    _selectedShopIndex = i;
            }
            GUILayout.EndHorizontal();

            var shop = shops[Mathf.Clamp(_selectedShopIndex, 0, shops.Count - 1)];
            GUILayout.Label($"Delivery: {shop.dropBoxDeliveryHours}h | Fee: ${shop.deliveryFee:F0}");

            _scroll = GUILayout.BeginScrollView(_scroll);
            for (int i = 0; i < shop.inventory.Count; i++)
            {
                string itemId = shop.inventory[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label(itemId);
                if (GUILayout.Button("Order x1", GUILayout.Width(80f)))
                {
                    OrderItemFromShop(shop.shopId, itemId, 1);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 5. DARKNET APP (Underground/machine orders via SMS -> 2-Depot Pay+Drop)
    // =========================================================================
    public class DarkNetApp : IPhoneApp
    {
        public string AppId => "app_darknet";
        public AppDef Definition { get; private set; }

        private PhoneOSController _os;
        private Vector2 _scroll;

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;
        }

        public void OnOpen() { }
        public void OnClose() { }
        public void Tick(float deltaTime) { }

        public ActiveDepotOrder PlaceUndergroundMachineOrder(string listingId)
        {
            if (_os?.Hardware != null && !_os.Hardware.HasSignal)
            {
                _os.ShowToast("No Signal! Cannot reach DarkNet.");
                return null;
            }

            var reg = GameDataRegistry.Instance;
            if (reg == null || !reg.BlackMarketListingsById.TryGetValue(listingId, out var listing))
                return null;

            if (OrderDepotManager.Instance == null)
                return null;

            var order = OrderDepotManager.Instance.CreateDarkNetMachineOrder(listing);
            if (order != null)
            {
                _os?.ShowToast($"Order {order.orderId} sent via SMS!");
                _os?.Messages?.ReceiveSms(
                    listing.brokerNpcId,
                    listing.brokerNpcId,
                    $"DarkNet order for {listing.machineId} (${listing.blackMarketPrice:F0}). Pay at {order.payDepotId}, pickup at {order.dropDepotId}.",
                    "sms_deal_stealth_drop",
                    order.orderId,
                    listing.blackMarketPrice);
            }
            return order;
        }

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>DarkNet Underground Market</b>");
            GUILayout.Label("Orders trigger SMS -> Pay Depot -> Drop Depot flow.");

            var listings = GameDataRegistry.Instance?.BlackMarketMachinesData?.listings;
            if (listings == null || listings.Count == 0)
            {
                GUILayout.Label("No underground listings available.");
                GUILayout.EndArea();
                return;
            }

            _scroll = GUILayout.BeginScrollView(_scroll);
            int count = Mathf.Min(listings.Count, 10);
            for (int i = 0; i < count; i++)
            {
                var l = listings[i];
                string hotTag = l.hot ? " [HOT]" : string.Empty;
                GUILayout.BeginHorizontal("box");
                GUILayout.Label($"{l.machineId} ({l.condition}){hotTag} — ${l.blackMarketPrice:F0}");
                if (GUILayout.Button("Order", GUILayout.Width(64f)))
                {
                    PlaceUndergroundMachineOrder(l.id);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }
}
