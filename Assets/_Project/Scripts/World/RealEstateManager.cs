using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;
using ScheduleI.Phone;
using ScheduleI.Workers;

namespace ScheduleI.World
{
    public enum PropertyOwnershipType
    {
        Unowned = 0,
        Rented = 1,
        Owned = 2
    }

    [Serializable]
    public class PlacedFurnitureRecord
    {
        public string instanceId;
        public string furnitureId;
        public Vector3 position;
        public Vector3 rotationEuler;
    }

    [Serializable]
    public class PropertyRuntimeState
    {
        public string propertyId;
        public string displayName;
        public string districtId;
        public float buyPrice;
        public float dailyRent;
        public int capacitySlots = 8;
        public PropertyOwnershipType ownership = PropertyOwnershipType.Unowned;

        public bool canOpenFrontBusiness;
        public string frontBusinessName;
        public bool frontBusinessOpen;
        public float frontBusinessOpenCost = 2500f;
        public float dailyLaunderCap = 5000f;
        public float launderFeePercent = 0.15f;
        public float launderedToday;

        public List<PlacedFurnitureRecord> placedFurniture = new List<PlacedFurnitureRecord>();
    }

    [Serializable]
    public class DaySummaryReport
    {
        public int dayCompleted;
        public int newDay;
        public float cleanCash;
        public float dirtyCash;
        public float heat;
        public float rentPaid;
        public float workerWagesDue;
        public int ownedOrRentedPropertyCount;
        public int activeEventCount;
    }

    [Serializable]
    public class PlayerOutfitEntry
    {
        public ulong clientId;
        public string outfitId;
    }

    [Serializable]
    public class RealEstateSaveState
    {
        public List<PropertyRuntimeState> properties = new List<PropertyRuntimeState>();
        public List<PlayerOutfitEntry> playerOutfits = new List<PlayerOutfitEntry>();
    }

    /// <summary>
    /// Phase 5.3 Real Estate, Legal Front Business Money Laundering, Furniture Placement,
    /// Sleep Bed (SleepToNextDay -> Day Summary), and Outfit Mirror manager.
    /// </summary>
    public class RealEstateManager : MonoBehaviour
    {
        public static RealEstateManager Instance { get; private set; }

        [Header("Sleep & Outfit Settings")]
        public float wakeUpHour = 7f;
        public List<string> availableOutfits = new List<string>
        {
            "outfit_street_hoodie",
            "outfit_warehouse_workwear",
            "outfit_sharp_suit",
            "outfit_night_runner",
            "outfit_tactical_jacket"
        };

        public IReadOnlyList<PropertyRuntimeState> Properties => _properties;
        public DaySummaryReport LastDaySummary { get; private set; }

        public event Action<PropertyRuntimeState> OnPropertyOwnershipChanged;
        public event Action<PropertyRuntimeState, float, float> OnCashLaundered;
        public event Action<PropertyRuntimeState, PlacedFurnitureRecord> OnFurniturePlaced;
        public event Action<DaySummaryReport> OnDaySummaryGenerated;
        public event Action<ulong, string> OnOutfitChanged;

        private readonly List<PropertyRuntimeState> _properties = new List<PropertyRuntimeState>();
        private readonly Dictionary<string, PropertyRuntimeState> _propertiesById =
            new Dictionary<string, PropertyRuntimeState>(StringComparer.Ordinal);
        private readonly Dictionary<ulong, string> _playerOutfits = new Dictionary<ulong, string>();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            InitializeDefaultProperties();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void InitializeDefaultProperties()
        {
            _properties.Clear();
            _propertiesById.Clear();

            AddDefaultProperty("prop_motel_room", "Motel Room #4", "residential_north", 3500f, 120f, 6, false, 0f, 0f, PropertyOwnershipType.Rented);
            AddDefaultProperty("prop_industrial_warehouse", "Eastside Warehouse", "industrial_east", 18000f, 650f, 24, false, 0f, 0f, PropertyOwnershipType.Unowned);
            AddDefaultProperty("prop_laundromat_front", "SpinCycle Laundromat", "old_town", 12500f, 450f, 10, true, 4000f, 0.14f, PropertyOwnershipType.Unowned);
            AddDefaultProperty("prop_carwash_front", "Harbor Shine Car Wash", "highway_strip", 22000f, 750f, 14, true, 8500f, 0.12f, PropertyOwnershipType.Unowned);
            AddDefaultProperty("prop_downtown_loft", "Downtown Penthouse Loft", "downtown", 32000f, 950f, 16, true, 12000f, 0.10f, PropertyOwnershipType.Unowned);
            AddDefaultProperty("prop_docks_storage", "Pier 7 Cold Storage", "docks", 15000f, 520f, 20, false, 0f, 0f, PropertyOwnershipType.Unowned);
            AddDefaultProperty("prop_suburbs_villa", "Hillcrest Villa", "suburbs", 55000f, 1500f, 30, true, 18000f, 0.08f, PropertyOwnershipType.Unowned);
        }

        private void AddDefaultProperty(
            string id,
            string displayName,
            string districtId,
            float buyPrice,
            float dailyRent,
            int capacitySlots,
            bool canOpenFront,
            float dailyLaunderCap,
            float launderFeePercent,
            PropertyOwnershipType initialOwnership)
        {
            var prop = new PropertyRuntimeState
            {
                propertyId = id,
                displayName = displayName,
                districtId = districtId,
                buyPrice = buyPrice,
                dailyRent = dailyRent,
                capacitySlots = capacitySlots,
                ownership = initialOwnership,
                canOpenFrontBusiness = canOpenFront,
                frontBusinessOpenCost = Mathf.Round(buyPrice * 0.2f),
                dailyLaunderCap = dailyLaunderCap,
                launderFeePercent = launderFeePercent
            };
            _properties.Add(prop);
            _propertiesById[prop.propertyId] = prop;
        }

        public PropertyRuntimeState GetProperty(string propertyId)
        {
            if (string.IsNullOrEmpty(propertyId)) return null;
            return _propertiesById.TryGetValue(propertyId, out var prop) ? prop : null;
        }

        // ======================== RENT / BUY PROPERTIES ========================

        public bool RentProperty(string propertyId, ulong clientId = 0)
        {
            var prop = GetProperty(propertyId);
            if (prop == null || prop.ownership != PropertyOwnershipType.Unowned)
                return false;

            if (ServerAuthorityBus.Instance != null &&
                !ServerAuthorityBus.Instance.TrySpendAnyCash(clientId, prop.dailyRent))
            {
                return false;
            }

            prop.ownership = PropertyOwnershipType.Rented;
            OnPropertyOwnershipChanged?.Invoke(prop);
            SimpleAudioPlayer.PlaySfx2D("SFX_UI_Cash_Register");
            return true;
        }

        public bool BuyProperty(string propertyId, ulong clientId = 0)
        {
            var prop = GetProperty(propertyId);
            if (prop == null || prop.ownership == PropertyOwnershipType.Owned)
                return false;

            if (ServerAuthorityBus.Instance != null &&
                !ServerAuthorityBus.Instance.TrySpendAnyCash(clientId, prop.buyPrice))
            {
                return false;
            }

            prop.ownership = PropertyOwnershipType.Owned;
            OnPropertyOwnershipChanged?.Invoke(prop);
            SimpleAudioPlayer.PlaySfx2D("SFX_UI_Cash_Register");

            NotificationService.Instance?.PushNotification(
                "ch_system",
                "prop_bought_" + prop.propertyId,
                "Property Purchased!",
                $"You now own {prop.displayName} ({prop.districtId}).",
                NotificationPriority.High);

            return true;
        }

        public bool TerminateLease(string propertyId)
        {
            var prop = GetProperty(propertyId);
            if (prop == null || prop.ownership != PropertyOwnershipType.Rented)
                return false;

            prop.ownership = PropertyOwnershipType.Unowned;
            prop.frontBusinessOpen = false;
            OnPropertyOwnershipChanged?.Invoke(prop);
            return true;
        }

        // ======================== LEGAL FRONT BUSINESS & MONEY LAUNDERING ========================

        public bool OpenFrontBusiness(string propertyId, string businessName, ulong clientId = 0)
        {
            var prop = GetProperty(propertyId);
            if (prop == null || prop.ownership == PropertyOwnershipType.Unowned || !prop.canOpenFrontBusiness || prop.frontBusinessOpen)
                return false;

            if (prop.frontBusinessOpenCost > 0f && ServerAuthorityBus.Instance != null &&
                !ServerAuthorityBus.Instance.TrySpendAnyCash(clientId, prop.frontBusinessOpenCost))
            {
                return false;
            }

            prop.frontBusinessOpen = true;
            prop.frontBusinessName = string.IsNullOrEmpty(businessName) ? prop.displayName : businessName;

            NotificationService.Instance?.PushNotification(
                "ch_system",
                "front_open_" + prop.propertyId,
                "Legal Front Opened",
                $"{prop.frontBusinessName} is now open! Daily launder cap: ${prop.dailyLaunderCap:F0}.",
                NotificationPriority.High);

            return true;
        }

        public bool LaunderCash(string propertyId, float dirtyAmount, ulong clientId, out float cleanReceived)
        {
            cleanReceived = 0f;
            if (dirtyAmount <= 0f) return false;

            var prop = GetProperty(propertyId);
            if (prop == null || prop.ownership == PropertyOwnershipType.Unowned || !prop.frontBusinessOpen)
                return false;

            float remainingCap = Mathf.Max(0f, prop.dailyLaunderCap - prop.launderedToday);
            if (remainingCap <= 0f) return false;

            float amountToLaunder = Mathf.Min(dirtyAmount, remainingCap);
            if (ServerAuthorityBus.Instance != null &&
                !ServerAuthorityBus.Instance.TrySpendDirtyCash(clientId, amountToLaunder))
            {
                return false;
            }

            float eventFeeMult = WorldEventManager.Instance != null
                ? WorldEventManager.Instance.GetEffectValue("launderFee", 1f)
                : 1f;
            float effectiveFee = Mathf.Clamp(prop.launderFeePercent * eventFeeMult, 0.02f, 0.65f);
            cleanReceived = Mathf.Round(amountToLaunder * (1f - effectiveFee));

            prop.launderedToday += amountToLaunder;
            ServerAuthorityBus.Instance?.AddCash(clientId, cleanReceived, 0f);
            ServerAuthorityBus.Instance?.AddHeat(clientId, (amountToLaunder / 5000f) * 2.5f);

            OnCashLaundered?.Invoke(prop, amountToLaunder, cleanReceived);
            SimpleAudioPlayer.PlaySfx2D("SFX_UI_Cash_Register");
            return true;
        }

        // ======================== FURNITURE PLACEMENT ========================

        public PlacedFurnitureRecord PlaceFurniture(
            string propertyId,
            string furnitureId,
            Vector3 position,
            Vector3 rotationEuler)
        {
            var prop = GetProperty(propertyId);
            if (prop == null || prop.ownership == PropertyOwnershipType.Unowned || string.IsNullOrEmpty(furnitureId))
                return null;

            if (prop.placedFurniture.Count >= prop.capacitySlots)
                return null;

            var record = new PlacedFurnitureRecord
            {
                instanceId = "FRN-" + Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant(),
                furnitureId = furnitureId,
                position = position,
                rotationEuler = rotationEuler
            };

            prop.placedFurniture.Add(record);
            OnFurniturePlaced?.Invoke(prop, record);
            return record;
        }

        public bool RemoveFurniture(string propertyId, string instanceId)
        {
            var prop = GetProperty(propertyId);
            if (prop == null || string.IsNullOrEmpty(instanceId)) return false;

            for (int i = 0; i < prop.placedFurniture.Count; i++)
            {
                if (string.Equals(prop.placedFurniture[i].instanceId, instanceId, StringComparison.Ordinal))
                {
                    prop.placedFurniture.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        // ======================== SLEEP BED -> DAY SUMMARY ========================

        /// <summary>
        /// Advances WorldClock to the next day (07:00), settles daily rent, resets daily launder caps,
        /// and emits a full DaySummaryReport.
        /// </summary>
        public DaySummaryReport SleepToNextDay(ulong clientId = 0)
        {
            int completedDay = WorldClock.Instance != null ? WorldClock.Instance.CurrentDay : 1;
            int nextDay = completedDay + 1;

            if (WorldClock.Instance != null)
            {
                WorldClock.Instance.SetTime(nextDay, wakeUpHour);
            }

            float rentPaid = 0f;
            int ownedOrRented = 0;

            for (int i = 0; i < _properties.Count; i++)
            {
                var prop = _properties[i];
                if (prop == null) continue;
                prop.launderedToday = 0f;

                if (prop.ownership != PropertyOwnershipType.Unowned)
                    ownedOrRented++;

                if (prop.ownership == PropertyOwnershipType.Rented && prop.dailyRent > 0f)
                {
                    if (ServerAuthorityBus.Instance == null ||
                        ServerAuthorityBus.Instance.TrySpendAnyCash(clientId, prop.dailyRent))
                    {
                        rentPaid += prop.dailyRent;
                    }
                }
            }

            var econ = ServerAuthorityBus.Instance != null
                ? ServerAuthorityBus.Instance.GetOrCreatePlayerState(clientId)
                : null;

            float wagesDue = WorkerSimulationManager.Instance != null
                ? WorkerSimulationManager.Instance.CalculateTotalUnpaidWages()
                : 0f;
            int activeEvents = WorldEventManager.Instance != null
                ? WorldEventManager.Instance.ActiveEvents.Count
                : 0;

            var report = new DaySummaryReport
            {
                dayCompleted = completedDay,
                newDay = nextDay,
                cleanCash = econ != null ? econ.cleanCash : 0f,
                dirtyCash = econ != null ? econ.dirtyCash : 0f,
                heat = econ != null ? econ.heat : 0f,
                rentPaid = rentPaid,
                workerWagesDue = wagesDue,
                ownedOrRentedPropertyCount = ownedOrRented,
                activeEventCount = activeEvents
            };

            LastDaySummary = report;
            OnDaySummaryGenerated?.Invoke(report);

            NotificationService.Instance?.PushNotification(
                "ch_system",
                "day_summary_" + completedDay,
                $"Day {completedDay} Summary",
                $"Clean ${report.cleanCash:F0} | Dirty ${report.dirtyCash:F0} | Rent -${report.rentPaid:F0} | Wages Due ${report.workerWagesDue:F0}",
                NotificationPriority.High);

            return report;
        }

        // ======================== OUTFIT MIRROR ========================

        public bool SetPlayerOutfit(ulong clientId, string outfitId)
        {
            if (string.IsNullOrEmpty(outfitId)) return false;
            _playerOutfits[clientId] = outfitId;
            OnOutfitChanged?.Invoke(clientId, outfitId);
            return true;
        }

        public string GetPlayerOutfit(ulong clientId)
        {
            if (_playerOutfits.TryGetValue(clientId, out string outfit) && !string.IsNullOrEmpty(outfit))
                return outfit;
            return availableOutfits.Count > 0 ? availableOutfits[0] : "outfit_street_hoodie";
        }

        public string CycleNextOutfit(ulong clientId = 0)
        {
            if (availableOutfits.Count == 0) return "outfit_street_hoodie";
            string current = GetPlayerOutfit(clientId);
            int idx = availableOutfits.IndexOf(current);
            string next = availableOutfits[(idx + 1) % availableOutfits.Count];
            SetPlayerOutfit(clientId, next);
            return next;
        }

        // ======================== SAVE / LOAD ========================

        public RealEstateSaveState ExportSaveData()
        {
            var save = new RealEstateSaveState();
            for (int i = 0; i < _properties.Count; i++)
            {
                if (_properties[i] != null)
                    save.properties.Add(_properties[i]);
            }
            foreach (var kv in _playerOutfits)
            {
                save.playerOutfits.Add(new PlayerOutfitEntry
                {
                    clientId = kv.Key,
                    outfitId = kv.Value
                });
            }
            return save;
        }

        public void ImportSaveData(RealEstateSaveState state)
        {
            if (state == null) return;

            if (state.properties != null && state.properties.Count > 0)
            {
                _properties.Clear();
                _propertiesById.Clear();
                for (int i = 0; i < state.properties.Count; i++)
                {
                    var p = state.properties[i];
                    if (p == null || string.IsNullOrEmpty(p.propertyId)) continue;
                    if (p.placedFurniture == null) p.placedFurniture = new List<PlacedFurnitureRecord>();
                    _properties.Add(p);
                    _propertiesById[p.propertyId] = p;
                }
            }

            _playerOutfits.Clear();
            if (state.playerOutfits != null)
            {
                for (int i = 0; i < state.playerOutfits.Count; i++)
                {
                    var e = state.playerOutfits[i];
                    if (e != null && !string.IsNullOrEmpty(e.outfitId))
                        _playerOutfits[e.clientId] = e.outfitId;
                }
            }
        }
    }

    /// <summary>
    /// World-interactable Sleep Bed triggering RealEstateManager.SleepToNextDay().
    /// </summary>
    public class SleepBedInteractable : MonoBehaviour, IInteractable
    {
        public string InteractionPrompt => "[E] Sleep Until Next Morning (Day Summary)";
        public bool RequiresHold => false;
        public float HoldDuration => 0f;

        public void Interact(GameObject interactor)
        {
            ulong clientId = ServerAuthorityBus.Instance != null ? ServerAuthorityBus.Instance.LocalClientId : 0UL;
            RealEstateManager.Instance?.SleepToNextDay(clientId);
        }

        public void SetHighlighted(bool on) { }
    }

    /// <summary>
    /// World-interactable Outfit Mirror cycling player outfit via RealEstateManager.
    /// </summary>
    public class OutfitMirrorInteractable : MonoBehaviour, IInteractable
    {
        public string InteractionPrompt => "[E] Change Outfit (Mirror)";
        public bool RequiresHold => false;
        public float HoldDuration => 0f;

        public void Interact(GameObject interactor)
        {
            ulong clientId = ServerAuthorityBus.Instance != null ? ServerAuthorityBus.Instance.LocalClientId : 0UL;
            string outfit = RealEstateManager.Instance?.CycleNextOutfit(clientId);
            if (!string.IsNullOrEmpty(outfit))
            {
                NotificationService.Instance?.PushNotification(
                    "ch_system",
                    "outfit_changed",
                    "Outfit Updated",
                    $"Equipped {outfit}.",
                    NotificationPriority.Low);
            }
        }

        public void SetHighlighted(bool on) { }
    }
}
