using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;
using ScheduleI.Depots;
using ScheduleI.Production.Automation;

namespace ScheduleI.Phone
{
    public enum ColorblindMode
    {
        Off,
        Protanopia,
        Deuteranopia,
        Tritanopia
    }

    public enum FontScaleMode
    {
        Small,
        Normal,
        Large
    }

    /// <summary>
    /// Shared accessibility & OS preferences controlled by SettingsApp.
    /// </summary>
    public static class PhoneAccessibilitySettings
    {
        public static ColorblindMode Colorblind = ColorblindMode.Off;
        public static FontScaleMode FontScale = FontScaleMode.Normal;
        public static bool StreamerMode = false;

        public static float GetFontScaleMultiplier()
        {
            switch (FontScale)
            {
                case FontScaleMode.Small: return 0.85f;
                case FontScaleMode.Large: return 1.25f;
                default: return 1.0f;
            }
        }
    }

    // =========================================================================
    // 6. BANK APP (app_bank) — Clean/Dirty balance, laundering & ledger
    // =========================================================================
    public class BankApp : IPhoneApp
    {
        public string AppId => "app_bank";
        public AppDef Definition { get; private set; }

        private PhoneOSController _os;
        private readonly List<string> _ledger = new List<string>();
        private Vector2 _scroll;
        private float _launderFeeRate = 0.15f;

        public IReadOnlyList<string> Ledger => _ledger;

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;
            _ledger.Add("Account initialized — Clean & Off-Book ledgers active.");
        }

        public void OnOpen() { }
        public void OnClose() { }
        public void Tick(float deltaTime) { }

        public bool TryLaunderDirtyCash(float amount)
        {
            if (amount <= 0f || ServerAuthorityBus.Instance == null) return false;
            ulong cid = ServerAuthorityBus.Instance.LocalClientId;
            if (!ServerAuthorityBus.Instance.TrySpendDirtyCash(cid, amount))
            {
                _os?.ShowToast("Insufficient dirty cash.");
                return false;
            }

            float cleanOut = Mathf.Round(amount * (1f - _launderFeeRate));
            ServerAuthorityBus.Instance.AddCash(cid, cleanOut, 0f);
            string time = WorldClock.Instance != null ? WorldClock.Instance.GetFormattedTime() : "08:00";
            _ledger.Insert(0, $"[{time}] Laundered ${amount:F0} dirty -> +${cleanOut:F0} clean (15% fee)");
            SimpleAudioPlayer.PlaySfx2D("SFX_UI_Cash_Register");
            _os?.ShowToast($"Laundered +${cleanOut:F0} clean!");
            return true;
        }

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>City Bank & Ledger</b>");

            var state = ServerAuthorityBus.Instance?.LocalPlayerState;
            float clean = state != null ? state.cleanCash : 0f;
            float dirty = state != null ? state.dirtyCash : 0f;

            GUILayout.BeginVertical("box");
            GUILayout.Label($"Clean Balance: <b>${clean:F0}</b>");
            GUILayout.Label($"Dirty Cash on Hand: <b>${dirty:F0}</b>");
            GUILayout.Label($"Launder Fee: {Mathf.RoundToInt(_launderFeeRate * 100f)}%");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Launder $100", GUILayout.Height(24f))) TryLaunderDirtyCash(100f);
            if (GUILayout.Button("Launder All", GUILayout.Height(24f)) && dirty > 0f) TryLaunderDirtyCash(dirty);
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.Label("<b>Recent Transactions:</b>");
            _scroll = GUILayout.BeginScrollView(_scroll);
            for (int i = 0; i < _ledger.Count; i++)
            {
                GUILayout.Label("- " + _ledger[i]);
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 7. CONTRACTS APP (app_contracts) — Depot Orders & Faction Trade Contracts
    // =========================================================================
    public class ContractsApp : IPhoneApp
    {
        public string AppId => "app_contracts";
        public AppDef Definition { get; private set; }

        private PhoneOSController _os;
        private readonly HashSet<string> _acceptedOfferIds = new HashSet<string>(StringComparer.Ordinal);
        private Vector2 _scroll;

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;
        }

        public void OnOpen() { }
        public void OnClose() { }
        public void Tick(float deltaTime) { }

        public bool AcceptFactionOffer(FactionOfferDef offer)
        {
            if (offer == null || _acceptedOfferIds.Contains(offer.id)) return false;
            _acceptedOfferIds.Add(offer.id);
            if (ServerAuthorityBus.Instance != null)
            {
                ulong cid = ServerAuthorityBus.Instance.LocalClientId;
                ServerAuthorityBus.Instance.ModifyFactionRep(cid, offer.factionId, offer.repDelta);
            }
            _os?.ShowToast($"Contract accepted: {offer.id}");
            return true;
        }

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>Contracts & Active Orders</b>");
            _scroll = GUILayout.BeginScrollView(_scroll);

            var orders = OrderDepotManager.Instance?.ActiveOrders;
            GUILayout.Label($"<b>Active Depot Orders ({orders?.Count ?? 0}):</b>");
            if (orders != null && orders.Count > 0)
            {
                for (int i = 0; i < orders.Count; i++)
                {
                    var o = orders[i];
                    GUILayout.BeginVertical("box");
                    GUILayout.Label($"{o.orderId}: {o.quantity}x {o.itemId} (${o.agreedPrice:F0})");
                    GUILayout.Label($"State: {o.state} | Pay: {o.payDepotId} -> Drop: {o.dropDepotId}");
                    GUILayout.EndVertical();
                }
            }
            else
            {
                GUILayout.Label("No active depot orders.");
            }

            GUILayout.Space(6f);
            var offers = GameDataRegistry.Instance?.FactionTradeData?.sampleOffers;
            GUILayout.Label($"<b>Faction Trade Contracts ({offers?.Count ?? 0}):</b>");
            if (offers != null)
            {
                for (int i = 0; i < offers.Count; i++)
                {
                    var offer = offers[i];
                    bool accepted = _acceptedOfferIds.Contains(offer.id);
                    GUILayout.BeginHorizontal("box");
                    GUILayout.Label($"{offer.factionId}: {offer.dealType} (${offer.cashValue:F0}, +{offer.repDelta} Rep)");
                    if (!accepted)
                    {
                        if (GUILayout.Button("Accept", GUILayout.Width(64f)))
                            AcceptFactionOffer(offer);
                    }
                    else
                    {
                        GUILayout.Label("[Active]", GUILayout.Width(64f));
                    }
                    GUILayout.EndHorizontal();
                }
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 8. JOURNAL APP (app_journal) — Quests + Unlock History
    // =========================================================================
    public class JournalApp : IPhoneApp
    {
        public string AppId => "app_journal";
        public AppDef Definition { get; private set; }

        private PhoneOSController _os;
        private int _tabIndex; // 0 = Quests, 1 = Unlock History
        private Vector2 _scroll;

        private readonly string[] _activeQuests =
        {
            "Establish First Production Line (Verdis Botanical)",
            "Complete a 2-Depot Pay + Drop Order via SMS",
            "Install a Carbon Filter or Odor Scrubber to Control Heat",
            "Place Security CCTV & Paper Shredder to Protect Ops",
            "Unlock Tier 2 Phone & DarkNet Access"
        };

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;
        }

        public void OnOpen() { }
        public void OnClose() { }
        public void Tick(float deltaTime) { }

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>Journal, Quests & Unlock History</b>");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(_tabIndex == 0 ? "[Quests]" : "Quests", GUILayout.Height(24f))) _tabIndex = 0;
            if (GUILayout.Button(_tabIndex == 1 ? "[Unlock History]" : "Unlock History", GUILayout.Height(24f))) _tabIndex = 1;
            GUILayout.EndHorizontal();

            _scroll = GUILayout.BeginScrollView(_scroll);
            if (_tabIndex == 0)
            {
                for (int i = 0; i < _activeQuests.Length; i++)
                {
                    GUILayout.BeginVertical("box");
                    GUILayout.Label($"• {_activeQuests[i]}");
                    GUILayout.EndVertical();
                }
            }
            else
            {
                var state = ServerAuthorityBus.Instance?.LocalPlayerState;
                var unlocks = GameDataRegistry.Instance?.UnlocksData?.unlocks;
                int ownedCount = state != null ? state.unlocks.Count : 0;
                GUILayout.Label($"Unlocked Milestones: <b>{ownedCount}</b> / {unlocks?.Count ?? 0}");

                if (unlocks != null)
                {
                    for (int i = 0; i < unlocks.Count; i++)
                    {
                        var u = unlocks[i];
                        bool has = state != null && state.HasUnlock(u.id);
                        string tag = has ? "[UNLOCKED]" : $"[Rank {u.requiredRank}]";
                        string name = LocalizationManager.GetText(u.nameKey);
                        if (name == u.nameKey) name = u.id;
                        GUILayout.Label($"{tag} {name} ({u.category})");
                    }
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 9. NEWS APP (app_news) — City Headlines & World Events (events.json)
    // =========================================================================
    public class NewsApp : IPhoneApp
    {
        public string AppId => "app_news";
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

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>Harbor City News & World Alerts</b>");

            if (UtilityGridManager.Instance != null && UtilityGridManager.Instance.IsBlackoutActive)
            {
                Color prev = GUI.contentColor;
                GUI.contentColor = Color.red;
                GUILayout.Label("<b>BREAKING: CITYWIDE POWER BLACKOUT IN EFFECT!</b>");
                GUI.contentColor = prev;
            }

            _scroll = GUILayout.BeginScrollView(_scroll);
            var events = GameDataRegistry.Instance?.EventsData?.events;
            if (events != null && events.Count > 0)
            {
                for (int i = 0; i < events.Count; i++)
                {
                    var ev = events[i];
                    string title = LocalizationManager.GetText(ev.nameKey);
                    if (title == ev.nameKey) title = ev.id;
                    GUILayout.BeginVertical("box");
                    GUILayout.Label($"<b>[{ev.severity?.ToUpperInvariant()}] {title}</b>");
                    GUILayout.Label($"Category: {ev.category} | Duration: {ev.durationHours:F0}h");
                    GUILayout.EndVertical();
                }
            }
            else
            {
                GUILayout.Label("No active headlines.");
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 10. CALENDAR APP (app_calendar) — Day/Time, Deadlines & Restocks
    // =========================================================================
    public class CalendarApp : IPhoneApp
    {
        public string AppId => "app_calendar";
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

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            string dayTime = WorldClock.Instance != null ? WorldClock.Instance.GetFormattedDayTime() : "Day 1 08:00";
            string period = (WorldClock.Instance != null && WorldClock.Instance.IsNight) ? "Night" : "Daytime";
            GUILayout.Label($"<b>Calendar — {dayTime} ({period})</b>");

            _scroll = GUILayout.BeginScrollView(_scroll);
            var orders = OrderDepotManager.Instance?.ActiveOrders;
            GUILayout.Label($"<b>Order Deadlines ({orders?.Count ?? 0}):</b>");
            if (orders != null && orders.Count > 0)
            {
                for (int i = 0; i < orders.Count; i++)
                {
                    var o = orders[i];
                    GUILayout.Label($"• {o.orderId} ({o.itemId}) — Expires @ Hour {o.expiryDeadlineHour:F1}");
                }
            }
            else
            {
                GUILayout.Label("No pending order deadlines.");
            }

            GUILayout.Space(6f);
            var deliveries = OrderDepotManager.Instance?.PendingDeliveries;
            GUILayout.Label($"<b>Incoming DropBox Deliveries ({deliveries?.Count ?? 0}):</b>");
            if (deliveries != null && deliveries.Count > 0)
            {
                for (int i = 0; i < deliveries.Count; i++)
                {
                    var d = deliveries[i];
                    GUILayout.Label($"• {d.quantity}x {d.itemId} — Arrives @ Hour {d.arrivalAtHour:F1}");
                }
            }
            else
            {
                GUILayout.Label("No scheduled DropBox deliveries.");
            }

            GUILayout.Space(6f);
            GUILayout.Label("<b>Daily Schedule Reminders:</b>");
            GUILayout.Label("• 06:00 — Solar Arrays Online & Morning Shop Restock");
            GUILayout.Label("• 20:00 — Night Shift / Black Market Doors Open");
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 11. MARKET APP (app_market) — Live Commodity Prices across 11 Chains
    // =========================================================================
    public class MarketApp : IPhoneApp
    {
        public string AppId => "app_market";
        public AppDef Definition { get; private set; }

        private PhoneOSController _os;
        private Vector2 _scroll;
        private float _marketSeed = 1f;

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;
        }

        public void OnOpen()
        {
            int day = WorldClock.Instance != null ? WorldClock.Instance.CurrentDay : 1;
            _marketSeed = day * 1.37f;
        }

        public void OnClose() { }
        public void Tick(float deltaTime) { }

        public float GetPriceMultiplierForChain(string chainId)
        {
            int hash = string.IsNullOrEmpty(chainId) ? 1 : Mathf.Abs(chainId.GetHashCode());
            float wave = Mathf.Sin(_marketSeed + (hash % 17));
            return Mathf.Clamp(1f + wave * 0.22f, 0.78f, 1.28f);
        }

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>Market Prices & Chain Demand</b>");
            _scroll = GUILayout.BeginScrollView(_scroll);

            for (int i = 0; i < FullProductionChainsManager.AllChainIds.Length; i++)
            {
                string cid = FullProductionChainsManager.AllChainIds[i];
                float mult = GetPriceMultiplierForChain(cid);
                string trend = mult >= 1.05f ? "▲ HIGH" : (mult <= 0.95f ? "▼ LOW" : "• STABLE");
                GUILayout.BeginHorizontal("box");
                GUILayout.Label(FullProductionChainsManager.FormatChainDisplayName(cid));
                GUILayout.Label($"{mult:F2}x {trend}", GUILayout.Width(100f));
                GUILayout.EndHorizontal();
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 12. PROPERTIES & VEHICLES APP (app_properties)
    // =========================================================================
    public class PropertiesApp : IPhoneApp
    {
        public string AppId => "app_properties";
        public AppDef Definition { get; private set; }

        private PhoneOSController _os;
        private Vector2 _scroll;
        private readonly List<string> _ownedProperties = new List<string> { "Starter Motel Room (400W Grid)" };
        private readonly HashSet<string> _ownedVehicles = new HashSet<string>(StringComparer.Ordinal);

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;
        }

        public void OnOpen() { }
        public void OnClose() { }
        public void Tick(float deltaTime) { }

        public bool TryBuyVehicle(MachineDef vehicleDef)
        {
            if (vehicleDef == null || _ownedVehicles.Contains(vehicleDef.id)) return false;
            var bus = ServerAuthorityBus.Instance;
            if (bus != null && !bus.TrySpendCleanCash(bus.LocalClientId, vehicleDef.price))
            {
                _os?.ShowToast($"Need ${vehicleDef.price:F0} clean cash.");
                return false;
            }
            _ownedVehicles.Add(vehicleDef.id);
            SimpleAudioPlayer.PlaySfx2D("SFX_UI_Cash_Register");
            _os?.ShowToast($"Purchased vehicle: {vehicleDef.id}");
            return true;
        }

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>Properties & Vehicles</b>");
            _scroll = GUILayout.BeginScrollView(_scroll);

            GUILayout.Label("<b>Owned Properties:</b>");
            for (int i = 0; i < _ownedProperties.Count; i++)
            {
                GUILayout.Label("• " + _ownedProperties[i]);
            }

            GUILayout.Space(6f);
            GUILayout.Label("<b>Fleet & Vehicles (machines.json):</b>");
            var vehicles = GridPlacementSystem.Instance != null
                ? GridPlacementSystem.Instance.GetMachinesByCategory("vehicles")
                : null;

            if (vehicles != null && vehicles.Count > 0)
            {
                for (int i = 0; i < vehicles.Count; i++)
                {
                    var v = vehicles[i];
                    bool owned = _ownedVehicles.Contains(v.id);
                    GUILayout.BeginHorizontal("box");
                    GUILayout.Label($"{v.id} (T{v.tier}) — ${v.price:F0}");
                    if (owned)
                    {
                        GUILayout.Label("[Owned]", GUILayout.Width(64f));
                    }
                    else if (GUILayout.Button("Buy", GUILayout.Width(64f)))
                    {
                        TryBuyVehicle(v);
                    }
                    GUILayout.EndHorizontal();
                }
            }
            else
            {
                GUILayout.Label("No vehicle catalog loaded.");
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 13. EMPLOYEES APP (app_employees) — Workers & Hiring Channels
    // =========================================================================
    [Serializable]
    public class HiredEmployeeRecord
    {
        public string employeeId;
        public string roleId;
        public float dailyWage;
        public float informantRisk;
        public string assignedStation;
    }

    public class EmployeesApp : IPhoneApp
    {
        public string AppId => "app_employees";
        public AppDef Definition { get; private set; }

        private PhoneOSController _os;
        private readonly List<HiredEmployeeRecord> _roster = new List<HiredEmployeeRecord>();
        private Vector2 _scroll;
        private int _hireSeq;

        public IReadOnlyList<HiredEmployeeRecord> Roster => _roster;

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;
        }

        public void OnOpen() { }
        public void OnClose() { }
        public void Tick(float deltaTime) { }

        public bool TryHireRole(WorkerRoleDef role)
        {
            if (role == null) return false;
            var bus = ServerAuthorityBus.Instance;
            if (bus != null && !bus.TrySpendAnyCash(bus.LocalClientId, role.dailyWage))
            {
                _os?.ShowToast($"Need ${role.dailyWage:F0} to hire.");
                return false;
            }

            _hireSeq++;
            _roster.Add(new HiredEmployeeRecord
            {
                employeeId = $"EMP-{_hireSeq:D3}",
                roleId = role.id,
                dailyWage = role.dailyWage,
                informantRisk = role.baseInformantChance,
                assignedStation = "Unassigned"
            });
            _os?.ShowToast($"Hired {role.id} (EMP-{_hireSeq:D3})");
            return true;
        }

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label($"<b>Employees & Hiring ({_roster.Count} Active)</b>");
            _scroll = GUILayout.BeginScrollView(_scroll);

            if (_roster.Count > 0)
            {
                GUILayout.Label("<b>Active Crew:</b>");
                for (int i = _roster.Count - 1; i >= 0; i--)
                {
                    var emp = _roster[i];
                    GUILayout.BeginHorizontal("box");
                    GUILayout.Label($"{emp.employeeId} ({emp.roleId}) — ${emp.dailyWage:F0}/d");
                    if (GUILayout.Button("Fire", GUILayout.Width(50f)))
                    {
                        _roster.RemoveAt(i);
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.Space(6f);
            }

            GUILayout.Label("<b>Available Worker Roles:</b>");
            var roles = GameDataRegistry.Instance?.WorkersData?.roles;
            if (roles != null)
            {
                for (int i = 0; i < roles.Count; i++)
                {
                    var role = roles[i];
                    GUILayout.BeginHorizontal("box");
                    GUILayout.Label($"{role.id} (${role.dailyWage:F0}/d | Risk {Mathf.RoundToInt(role.baseInformantChance * 100f)}%)");
                    if (GUILayout.Button("Hire", GUILayout.Width(56f)))
                    {
                        TryHireRole(role);
                    }
                    GUILayout.EndHorizontal();
                }
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 14. PRODUCTION DASHBOARD APP (app_production) — RED BLACKOUT WARNING + 11 Chains
    // =========================================================================
    public class ProductionDashboardApp : IPhoneApp
    {
        public string AppId => "app_production";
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

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>Production & Utility Dashboard</b>");

            var util = UtilityGridManager.Instance;
            if (util != null && util.IsBlackoutActive)
            {
                Color prevBg = GUI.backgroundColor;
                Color prevContent = GUI.contentColor;
                GUI.backgroundColor = new Color(0.85f, 0.10f, 0.10f, 1f);
                GUI.contentColor = Color.white;
                GUILayout.BeginVertical("box");
                GUILayout.Label("<b>[!] BLACKOUT WARNING — MUNICIPAL GRID OFFLINE [!]</b>");
                GUILayout.Label($"Backup Power: {util.EffectivePowerCapacityWatts:F0}W | Draw: {util.TotalPowerDrawWatts:F0}W");
                GUILayout.EndVertical();
                GUI.backgroundColor = prevBg;
                GUI.contentColor = prevContent;
            }

            _scroll = GUILayout.BeginScrollView(_scroll);

            if (util != null)
            {
                GUILayout.BeginVertical("box");
                string gridStatus = util.IsBreakerTripped
                    ? "BREAKER TRIPPED"
                    : (util.IsOverloaded ? "OVERLOADED" : "STABLE");
                GUILayout.Label($"Power: <b>{util.TotalPowerDrawWatts:F0}W / {util.EffectivePowerCapacityWatts:F0}W</b> [{gridStatus}]");
                GUILayout.Label($"Generators: {util.GeneratorCapacityWatts:F0}W | Solar: {util.SolarCapacityWatts:F0}W | Bat: {util.BatteryReserveWh:F0}/{util.MaxBatteryCapacityWh:F0}Wh");
                GUILayout.Label($"Odor: {util.AccumulatedOdor:F0}% (Net {util.NetOdorRate:+0.0;-0.0;0.0}) | Fire Risk: {util.FireRisk:F0}%");

                if (util.IsBreakerTripped && GUILayout.Button("Reset Circuit Breaker", GUILayout.Height(24f)))
                {
                    util.ResetBreaker();
                    _os?.ShowToast("Breaker reset!");
                }
                GUILayout.EndVertical();
            }

            var sec = SecuritySystemManager.Instance;
            if (sec != null)
            {
                GUILayout.BeginVertical("box");
                GUILayout.Label($"Security Rating: <b>{sec.SecurityRating:F0}/100</b> | Raid Red: -{sec.RaidRiskReduction * 100f:F0}% | Evidence Red: -{sec.EvidenceRiskReduction * 100f:F0}%");
                GUILayout.Label($"CCTV:{sec.CctvCount} Sensors:{sec.MotionSensorCount} Doors:{sec.SteelDoorCount} Panic:{sec.PanicRoomCount} Dogs:{sec.GuardDogCount} Shred:{sec.PaperShredderCount}");
                GUILayout.EndVertical();
            }

            var chainsMgr = FullProductionChainsManager.Instance;
            GUILayout.Label("<b>All 11 Production Chains:</b>");
            if (chainsMgr != null)
            {
                if (chainsMgr.AllChains.Count == 0) chainsMgr.InitializeChainsFromRegistry();
                for (int i = 0; i < chainsMgr.AllChains.Count; i++)
                {
                    var c = chainsMgr.AllChains[i];
                    GUILayout.BeginHorizontal("box");
                    GUILayout.Label($"{c.displayName} (Act:{c.activeBatchCount} Done:{c.completedBatchCount})");
                    if (GUILayout.Button("Run", GUILayout.Width(48f)))
                    {
                        var b = chainsMgr.StartDefaultBatchForChain(c.chainId);
                        if (b != null) _os?.ShowToast($"Started {c.displayName}");
                    }
                    GUILayout.EndHorizontal();
                }
            }
            else
            {
                GUILayout.Label("FullProductionChainsManager not present in scene.");
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 15. FACTIONS & RELATIONS APP (app_factions)
    // =========================================================================
    public class FactionsApp : IPhoneApp
    {
        public string AppId => "app_factions";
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

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>Factions & Underground Relations</b>");
            _scroll = GUILayout.BeginScrollView(_scroll);

            var reg = GameDataRegistry.Instance;
            var state = ServerAuthorityBus.Instance?.LocalPlayerState;
            var factions = reg?.FactionsData?.factions;

            if (factions != null && factions.Count > 0)
            {
                for (int i = 0; i < factions.Count; i++)
                {
                    var f = factions[i];
                    int rep = state != null ? state.GetFactionRep(f.id) : f.startingRep;
                    string name = LocalizationManager.GetText(f.nameKey);
                    if (name == f.nameKey) name = f.id;

                    GUILayout.BeginVertical("box");
                    GUILayout.Label($"<b>{name}</b> | Rep: {rep}");
                    GUILayout.Label($"HQ: {f.hqDistrictId} | Specialty: {f.specialty}");
                    if (GUILayout.Button("Send Tribute ($100 -> +5 Rep)", GUILayout.Height(22f)))
                    {
                        var bus = ServerAuthorityBus.Instance;
                        if (bus != null && bus.TrySpendAnyCash(bus.LocalClientId, 100f))
                        {
                            bus.ModifyFactionRep(bus.LocalClientId, f.id, 5);
                            _os?.ShowToast($"+5 Rep with {name}");
                        }
                        else
                        {
                            _os?.ShowToast("Need $100 cash.");
                        }
                    }
                    GUILayout.EndVertical();
                }
            }
            else
            {
                GUILayout.Label("No factions loaded.");
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 16. LAW & HEAT APP (app_law_heat)
    // =========================================================================
    public class LawHeatApp : IPhoneApp
    {
        public string AppId => "app_law_heat";
        public AppDef Definition { get; private set; }

        private PhoneOSController _os;

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;
        }

        public void OnOpen() { }
        public void OnClose() { }
        public void Tick(float deltaTime) { }

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>Law Enforcement & Heat Monitor</b>");

            float heat = ServerAuthorityBus.Instance != null ? ServerAuthorityBus.Instance.LocalPlayerState.heat : 0f;
            bool tapped = _os?.Hardware != null && _os.Hardware.isWiretapped;
            float tapRisk = _os?.Hardware != null ? _os.Hardware.wiretapRisk : 0f;

            GUILayout.BeginVertical("box");
            GUILayout.Label($"Police Heat: <b>{heat:F1} / 100</b>");
            GUILayout.Label($"Wiretap Risk: {tapRisk:F0}% {(tapped ? "[WIRETAPPED!]" : "[Clean]")}");

            var sec = SecuritySystemManager.Instance;
            if (sec != null)
            {
                GUILayout.Label($"Raid Risk: {sec.EffectiveRaidRisk:F0}% (Lead Warning: {sec.RaidWarningLeadSeconds:F0}s)");
                GUILayout.Label($"Evidence Risk: {sec.EffectiveEvidenceRisk:F0}% | Hot Machines: {sec.HotMachineCount}");
            }
            GUILayout.EndVertical();

            if (GUILayout.Button("Shred Paper Trail (Requires Shredder)", GUILayout.Height(26f)))
            {
                if (SecuritySystemManager.Instance != null && SecuritySystemManager.Instance.TryShredEvidence(25f))
                    _os?.ShowToast("Evidence shredded (-3 Heat)!");
                else
                    _os?.ShowToast("No powered Paper Shredder placed!");
            }

            if (GUILayout.Button("Retain Defense Lawyer ($250 -> -15 Heat)", GUILayout.Height(26f)))
            {
                var bus = ServerAuthorityBus.Instance;
                if (bus != null && bus.TrySpendCleanCash(bus.LocalClientId, 250f))
                {
                    bus.AddHeat(bus.LocalClientId, -15f);
                    _os?.ShowToast("Lawyer reduced Heat by 15.");
                }
                else
                {
                    _os?.ShowToast("Need $250 clean cash.");
                }
            }

            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 17. CO-OP CREW APP (app_crew) — 8-Player Co-op Management
    // =========================================================================
    public class CoopCrewApp : IPhoneApp
    {
        public string AppId => "app_crew";
        public AppDef Definition { get; private set; }

        private PhoneOSController _os;
        private bool _sharedProfitPool = true;
        private int _selectedRoleIndex;
        private readonly string[] _crewRoles = { "Boss", "Chemist", "Runner", "Lookout", "Mechanic" };

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;
        }

        public void OnOpen() { }
        public void OnClose() { }
        public void Tick(float deltaTime) { }

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            int maxPlayers = ServerAuthorityBus.Instance != null ? ServerAuthorityBus.Instance.maxCoopPlayers : 8;
            ulong localId = ServerAuthorityBus.Instance != null ? ServerAuthorityBus.Instance.LocalClientId : 0UL;
            string displayId = PhoneAccessibilitySettings.StreamerMode ? "HIDDEN" : localId.ToString();

            GUILayout.Label($"<b>Co-op Crew (1 / {maxPlayers} Online)</b>");
            GUILayout.BeginVertical("box");
            GUILayout.Label($"Local Client ID: {displayId}");
            GUILayout.Label($"Authority: {(ServerAuthorityBus.Instance != null && ServerAuthorityBus.Instance.IsAuthorityServer ? "Host / Server" : "Client")}");
            GUILayout.Label($"Assigned Role: <b>{_crewRoles[_selectedRoleIndex]}</b>");
            if (GUILayout.Button("Cycle Crew Role", GUILayout.Height(24f)))
            {
                _selectedRoleIndex = (_selectedRoleIndex + 1) % _crewRoles.Length;
                _os?.ShowToast($"Role set to {_crewRoles[_selectedRoleIndex]}");
            }
            _sharedProfitPool = GUILayout.Toggle(_sharedProfitPool, "Shared Crew Profit Split");
            GUILayout.EndVertical();

            if (GUILayout.Button("Open Crew Chat (Messages)", GUILayout.Height(26f)))
            {
                _os?.OpenApp("app_messages");
            }

            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 18. FISHING MINI-GAME APP (app_fishing)
    // =========================================================================
    public class FishingApp : IPhoneApp
    {
        public string AppId => "app_fishing";
        public AppDef Definition { get; private set; }

        private PhoneOSController _os;
        private bool _lineCast;
        private float _cursor;
        private float _cursorDir = 1f;
        private int _totalCatches;
        private string _lastCatch = "Cast your line at the harbor!";

        public int TotalCatches => _totalCatches;

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;
        }

        public void OnOpen() { }
        public void OnClose() { _lineCast = false; }

        public void Tick(float deltaTime)
        {
            if (!_lineCast) return;
            _cursor += _cursorDir * deltaTime * 1.45f;
            if (_cursor >= 1f) { _cursor = 1f; _cursorDir = -1f; }
            else if (_cursor <= 0f) { _cursor = 0f; _cursorDir = 1f; }
        }

        public void ReelIn()
        {
            if (!_lineCast) return;
            _lineCast = false;

            float distFromCenter = Mathf.Abs(_cursor - 0.5f);
            string caughtId;
            float rewardCash;
            if (distFromCenter <= 0.06f)
            {
                caughtId = "exotic_fish";
                rewardCash = 180f;
            }
            else if (distFromCenter <= 0.14f)
            {
                caughtId = "rare_fish";
                rewardCash = 85f;
            }
            else if (distFromCenter <= 0.28f)
            {
                caughtId = "common_fish";
                rewardCash = 30f;
            }
            else
            {
                _lastCatch = "Line snapped! Aim for the center [0.50].";
                SimpleAudioPlayer.PlaySfx2D("SFX_Machine_Fault_Buzz");
                return;
            }

            _totalCatches++;
            _lastCatch = $"Caught {caughtId}! (+${rewardCash:F0} clean value)";
            if (ServerAuthorityBus.Instance != null)
            {
                ServerAuthorityBus.Instance.AddCash(ServerAuthorityBus.Instance.LocalClientId, rewardCash, 0f);
            }
            SimpleAudioPlayer.PlaySfx2D("SFX_UI_Unlock_Card");
            _os?.ShowToast($"Caught {caughtId}!");
        }

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label($"<b>Harbor Fishing Mini-Game (Catches: {_totalCatches})</b>");
            GUILayout.Label(_lastCatch);
            GUILayout.Space(8f);

            if (_lineCast)
            {
                int pos = Mathf.RoundToInt(_cursor * 20f);
                char[] bar = new char[21];
                for (int i = 0; i < 21; i++) bar[i] = (i >= 8 && i <= 12) ? '=' : '-';
                bar[Mathf.Clamp(pos, 0, 20)] = '|';
                GUILayout.Label($"Sweet Spot [=]: [{new string(bar)}]");
                if (GUILayout.Button("REEL IN NOW!", GUILayout.Height(36f)))
                {
                    ReelIn();
                }
            }
            else
            {
                if (GUILayout.Button("Cast Fishing Line", GUILayout.Height(36f)))
                {
                    _lineCast = true;
                    _cursor = 0f;
                    _cursorDir = 1f;
                }
            }

            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 19. MINI-GAMES & HELP GLOSSARY APP (app_minigames)
    // =========================================================================
    public class MiniGamesHelpApp : IPhoneApp
    {
        public string AppId => "app_minigames";
        public AppDef Definition { get; private set; }

        private PhoneOSController _os;
        private int _tabIndex; // 0 = Street Dice, 1 = Help Glossary
        private string _diceResult = "Roll Street Dice ($25 bet, 7+ wins $50)";
        private Vector2 _scroll;

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;
        }

        public void OnOpen() { }
        public void OnClose() { }
        public void Tick(float deltaTime) { }

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>Mini-Games & Help Glossary</b>");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(_tabIndex == 0 ? "[Street Dice]" : "Street Dice", GUILayout.Height(24f))) _tabIndex = 0;
            if (GUILayout.Button(_tabIndex == 1 ? "[Help Glossary]" : "Help Glossary", GUILayout.Height(24f))) _tabIndex = 1;
            GUILayout.EndHorizontal();

            if (_tabIndex == 0)
            {
                GUILayout.Space(8f);
                GUILayout.Label(_diceResult);
                if (GUILayout.Button("Roll 2d6 ($25)", GUILayout.Height(32f)))
                {
                    var bus = ServerAuthorityBus.Instance;
                    if (bus == null || bus.TrySpendAnyCash(bus.LocalClientId, 25f))
                    {
                        int d1 = UnityEngine.Random.Range(1, 7);
                        int d2 = UnityEngine.Random.Range(1, 7);
                        int sum = d1 + d2;
                        if (sum >= 7)
                        {
                            bus?.AddCash(bus.LocalClientId, 50f, 0f);
                            _diceResult = $"Rolled {d1}+{d2} = {sum}! YOU WIN $50!";
                        }
                        else
                        {
                            _diceResult = $"Rolled {d1}+{d2} = {sum}. House wins.";
                        }
                    }
                    else
                    {
                        _os?.ShowToast("Need $25 to roll.");
                    }
                }
            }
            else
            {
                _scroll = GUILayout.BeginScrollView(_scroll);
                GUILayout.Label("<b>• 2-Depot Pay + Drop:</b> Accept SMS deal -> Drop cash at Pay Depot -> Collect goods at Drop Depot.");
                GUILayout.Label("<b>• 11 Production Chains:</b> Verdis, Powder, Crystal, Tablets, Energy Drink, Spirits, Cigars, Apparel, Electronics, Antiques, Fishing.");
                GUILayout.Label("<b>• Utilities & Blackouts:</b> Keep draw under grid+generator capacity or breakers trip & fire risk spikes.");
                GUILayout.Label("<b>• Odor & Heat:</b> Install Carbon Filters / Odor Scrubbers to prevent fumes from raising Police Heat.");
                GUILayout.Label("<b>• Security:</b> CCTV, Motion Sensors, Steel Doors, Panic Rooms, Guard Dogs, and Paper Shredders reduce raid & evidence risk.");
                GUILayout.Label("<b>• No-Signal Zones:</b> Offline apps work; SMS/DarkNet queue until signal returns.");
                GUILayout.EndScrollView();
            }

            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 20. CAMERA APP (app_camera) — Photo Capture & Gallery
    // =========================================================================
    [Serializable]
    public class CapturedPhotoRecord
    {
        public string photoId;
        public string timestamp;
        public Vector3 worldPosition;
        public string caption;
    }

    public class CameraApp : IPhoneApp
    {
        public string AppId => "app_camera";
        public AppDef Definition { get; private set; }

        private PhoneOSController _os;
        private readonly List<CapturedPhotoRecord> _photos = new List<CapturedPhotoRecord>();
        private Vector2 _scroll;

        public IReadOnlyList<CapturedPhotoRecord> Photos => _photos;

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;
        }

        public void OnOpen() { }
        public void OnClose() { }
        public void Tick(float deltaTime) { }

        public CapturedPhotoRecord CapturePhoto(string caption = null)
        {
            string time = WorldClock.Instance != null ? WorldClock.Instance.GetFormattedDayTime() : "Day 1 08:00";
            Vector3 pos = _os != null ? _os.transform.position : Vector3.zero;
            var rec = new CapturedPhotoRecord
            {
                photoId = $"IMG_{_photos.Count + 1:D3}",
                timestamp = time,
                worldPosition = pos,
                caption = string.IsNullOrEmpty(caption) ? $"Snapshot @ ({pos.x:F0},{pos.z:F0})" : caption
            };
            _photos.Insert(0, rec);
            SimpleAudioPlayer.PlaySfx2D("SFX_Phone_Tap");
            _os?.ShowToast($"Photo saved: {rec.photoId}");
            return rec;
        }

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label($"<b>Phone Camera ({_photos.Count} Photos)</b>");
            if (GUILayout.Button("Capture Photo", GUILayout.Height(34f)))
            {
                CapturePhoto();
            }

            _scroll = GUILayout.BeginScrollView(_scroll);
            for (int i = 0; i < _photos.Count; i++)
            {
                var p = _photos[i];
                GUILayout.Label($"[{p.photoId}] {p.timestamp} — {p.caption}");
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 21. NOTES APP (app_notes) — Passwords, Mix Recipes & Door Numbers
    // =========================================================================
    public class NotesApp : IPhoneApp
    {
        public string AppId => "app_notes";
        public AppDef Definition { get; private set; }

        private PhoneOSController _os;
        private readonly List<string> _notes = new List<string>
        {
            "Tip: Wash HOT black-market machine serials before inspection.",
            "Mix Idea: cured_verdis + mint_essence = high margin."
        };
        private string _draft = string.Empty;
        private Vector2 _scroll;

        public IReadOnlyList<string> Notes => _notes;

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;
        }

        public void OnOpen() { }
        public void OnClose() { }
        public void Tick(float deltaTime) { }

        public void AddNote(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            _notes.Insert(0, text.Trim());
        }

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>Personal Notes</b>");

            GUILayout.BeginHorizontal();
            _draft = GUILayout.TextField(_draft);
            if (GUILayout.Button("Add", GUILayout.Width(50f)))
            {
                AddNote(_draft);
                _draft = string.Empty;
            }
            GUILayout.EndHorizontal();

            _scroll = GUILayout.BeginScrollView(_scroll);
            for (int i = _notes.Count - 1; i >= 0; i--)
            {
                GUILayout.BeginHorizontal("box");
                GUILayout.Label(_notes[i]);
                if (GUILayout.Button("X", GUILayout.Width(24f)))
                {
                    _notes.RemoveAt(i);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 22. WEATHER APP (app_weather)
    // =========================================================================
    public class WeatherApp : IPhoneApp
    {
        public string AppId => "app_weather";
        public AppDef Definition { get; private set; }

        private PhoneOSController _os;
        private readonly string[] _conditions = { "Clear Skies", "Coastal Fog", "Heavy Rain", "Thunderstorm" };

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;
        }

        public void OnOpen() { }
        public void OnClose() { }
        public void Tick(float deltaTime) { }

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            int day = WorldClock.Instance != null ? WorldClock.Instance.CurrentDay : 1;
            bool isNight = WorldClock.Instance != null && WorldClock.Instance.IsNight;
            string current = _conditions[(day - 1) % _conditions.Length];
            string tomorrow = _conditions[day % _conditions.Length];
            int solarEff = isNight ? 0 : (current == "Clear Skies" ? 100 : (current == "Coastal Fog" ? 65 : 30));

            GUILayout.Label("<b>Harbor Weather Forecast</b>");
            GUILayout.BeginVertical("box");
            GUILayout.Label($"Current: <b>{current}</b> ({(isNight ? "Night" : "Day")})");
            GUILayout.Label($"Solar Array Output: {solarEff}%");
            GUILayout.Label($"Odor Dispersion: {(current == "Heavy Rain" || current == "Thunderstorm" ? "Fast (Rain masks fumes)" : "Normal")}");
            GUILayout.Label($"Tomorrow: {tomorrow}");
            GUILayout.EndVertical();
            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 23. RADIO / MUSIC APP (app_music)
    // =========================================================================
    public class MusicRadioApp : IPhoneApp
    {
        public string AppId => "app_music";
        public AppDef Definition { get; private set; }

        private PhoneOSController _os;
        private readonly string[] _stations =
        {
            "98.5 FM — Harbor Lo-Fi",
            "101.3 FM — Neon Synthwave",
            "104.7 FM — Dockyard Hip-Hop",
            "107.9 FM — Night Drive Jazz"
        };
        private int _stationIndex;
        private bool _isPlaying;
        private float _volume = 0.7f;

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            Definition = definition;
        }

        public void OnOpen() { }
        public void OnClose() { }
        public void Tick(float deltaTime) { }

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>Pocket Radio</b>");
            GUILayout.BeginVertical("box");
            GUILayout.Label($"Station: <b>{_stations[_stationIndex]}</b>");
            GUILayout.Label($"Status: {(_isPlaying ? "Playing ♪" : "Paused")}");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("< Prev", GUILayout.Height(26f)))
                _stationIndex = (_stationIndex - 1 + _stations.Length) % _stations.Length;
            if (GUILayout.Button(_isPlaying ? "Pause" : "Play", GUILayout.Height(26f)))
                _isPlaying = !_isPlaying;
            if (GUILayout.Button("Next >", GUILayout.Height(26f)))
                _stationIndex = (_stationIndex + 1) % _stations.Length;
            GUILayout.EndHorizontal();

            GUILayout.Label($"Volume: {Mathf.RoundToInt(_volume * 100f)}%");
            _volume = GUILayout.HorizontalSlider(_volume, 0f, 1f);
            GUILayout.EndVertical();
            GUILayout.EndArea();
        }
    }

    // =========================================================================
    // 24. ACHIEVEMENTS APP (app_achievements)
    // =========================================================================
    public class AchievementsApp : IPhoneApp
    {
        public string AppId => "app_achievements";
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

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>Empire Achievements</b>");

            float cleanCash = ServerAuthorityBus.Instance != null ? ServerAuthorityBus.Instance.LocalPlayerState.cleanCash : 0f;
            int batches = FullProductionChainsManager.Instance != null ? FullProductionChainsManager.Instance.TotalCompletedBatches : 0;
            float secRating = SecuritySystemManager.Instance != null ? SecuritySystemManager.Instance.SecurityRating : 0f;
            int placed = GridPlacementSystem.Instance != null ? GridPlacementSystem.Instance.PlacedMachines.Count : 0;

            _scroll = GUILayout.BeginScrollView(_scroll);
            DrawAchievement("First Batch", "Complete 1 production batch", batches >= 1);
            DrawAchievement("Industrialist", "Place 5+ machines on the 0.5m grid", placed >= 5);
            DrawAchievement("Clean Empire", "Hold $2,500+ clean cash", cleanCash >= 2500f);
            DrawAchievement("Fortress OpSec", "Reach 50+ Security Rating", secRating >= 50f);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private static void DrawAchievement(string title, string desc, bool unlocked)
        {
            GUILayout.BeginVertical("box");
            GUILayout.Label($"{(unlocked ? "[★]" : "[ ]")} <b>{title}</b>");
            GUILayout.Label(desc);
            GUILayout.EndVertical();
        }
    }

    // =========================================================================
    // 25. SETTINGS APP (app_settings) — Colorblind, Font Scale, Streamer Mode, Help
    // =========================================================================
    public class SettingsApp : IPhoneApp
    {
        public string AppId => "app_settings";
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

        public void RenderAppGUI(Rect r)
        {
            GUILayout.BeginArea(r);
            GUILayout.Label("<b>Phone & Accessibility Settings</b>");
            _scroll = GUILayout.BeginScrollView(_scroll);

            // Colorblind Mode
            GUILayout.BeginVertical("box");
            GUILayout.Label($"Colorblind Filter: <b>{PhoneAccessibilitySettings.Colorblind}</b>");
            if (GUILayout.Button("Cycle Colorblind Mode", GUILayout.Height(24f)))
            {
                int next = ((int)PhoneAccessibilitySettings.Colorblind + 1) % 4;
                PhoneAccessibilitySettings.Colorblind = (ColorblindMode)next;
                _os?.ShowToast($"Colorblind: {PhoneAccessibilitySettings.Colorblind}");
            }
            GUILayout.EndVertical();

            // Font Scale
            GUILayout.BeginVertical("box");
            GUILayout.Label($"Font Scale: <b>{PhoneAccessibilitySettings.FontScale}</b> ({PhoneAccessibilitySettings.GetFontScaleMultiplier():F2}x)");
            if (GUILayout.Button("Cycle Font Scale", GUILayout.Height(24f)))
            {
                int next = ((int)PhoneAccessibilitySettings.FontScale + 1) % 3;
                PhoneAccessibilitySettings.FontScale = (FontScaleMode)next;
                _os?.ShowToast($"Font Scale: {PhoneAccessibilitySettings.FontScale}");
            }
            GUILayout.EndVertical();

            // Streamer Mode & DND & Language
            GUILayout.BeginVertical("box");
            PhoneAccessibilitySettings.StreamerMode = GUILayout.Toggle(PhoneAccessibilitySettings.StreamerMode, "Streamer Mode (Hide Co-op IDs & Sensitive Tags)");
            if (NotificationService.Instance != null)
            {
                bool dnd = GUILayout.Toggle(NotificationService.Instance.isDndEnabled, "Do Not Disturb (Emergency always bypasses)");
                if (dnd != NotificationService.Instance.isDndEnabled)
                    NotificationService.Instance.SetDnd(dnd);
            }
            if (LocalizationManager.Instance != null)
            {
                if (GUILayout.Button($"Language: {LocalizationManager.Instance.CurrentLanguage} (Toggle VI/EN)", GUILayout.Height(24f)))
                {
                    LocalizationManager.Instance.ToggleLanguage();
                    _os?.ShowToast($"Language: {LocalizationManager.Instance.CurrentLanguage}");
                }
            }
            GUILayout.EndVertical();

            if (GUILayout.Button("Open Help Glossary", GUILayout.Height(26f)))
            {
                _os?.OpenApp("app_minigames");
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }
}
