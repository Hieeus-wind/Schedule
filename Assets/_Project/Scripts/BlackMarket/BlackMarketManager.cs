using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;
using ScheduleI.Phone;

namespace ScheduleI.BlackMarket
{
    public enum BlackMarketIncidentType
    {
        None = 0,
        Scam = 1,
        PoliceSting = 2,
        Ambush = 3
    }

    [Serializable]
    public class BlackMarketSignalLampConfig
    {
        public string propModelId;
        public string colorHex = "#22FF88";
        public string blinkPattern = "slow_pulse";
    }

    [Serializable]
    public class BlackMarketGraffitiConfig
    {
        public string decalId;
        public string hintKey;
    }

    [Serializable]
    public class BlackMarketLocationRuntime
    {
        public string id;
        public string locationType;
        public string nameKey;
        public string descKey;
        public string districtId;
        public string buildingModelId;
        public string doorId;
        public string hostNpcId;
        public int openHour = 21;
        public int closeHour = 4;
        public BlackMarketSignalLampConfig signalLamp = new BlackMarketSignalLampConfig();
        public BlackMarketGraffitiConfig graffitiMark = new BlackMarketGraffitiConfig();
        public bool isSignalLampLit;
    }

    [Serializable]
    public class BlackMarketConditionRule
    {
        public string condition;
        public float priceMultiplier = 1f;
        public float durabilityMin = 0.5f;
        public float durabilityMax = 0.9f;
        public float repairCostRatio = 0.1f;
        public bool defaultHot;
        public bool requiresSerialWash;
        public float unwashedHeatPerDay;
        public float inspectionHeatRisk;
    }

    [Serializable]
    public class BlackMarketServiceConfig
    {
        public string id;
        public string nameKey;
        public string descKey;
        public string providerNpcId;
        public float baseCost;
        public float cooldownHours;
        public float heatDelta;
        public float successRate = 1f;
        public bool clearsRaidWarrant;
        public bool removesHotFlag;
        public float durationHours;
        public float revealsPolicePatrolsHours;
        public bool revealsNextAuctionLots;
        public bool installsHeavyMachines;
        public float noiseHeatGain;
    }

    [Serializable]
    public class BlackMarketAuctionConfig
    {
        public bool enabled = true;
        public int frequencyDays = 7;
        public string auctionDayOfWeek = "Friday";
        public int startHour = 23;
        public int durationMinutes = 45;
        public float minBidIncrementPercent = 10f;
        public float entryFee = 500f;
        public float antiSnipeExtendSeconds = 30f;
        public List<string> featuredLotTypes = new List<string>
        {
            "rare_machine",
            "sealed_antique_crate",
            "exclusive_formula",
            "stolen_vehicle"
        };
    }

    [Serializable]
    public class BlackMarketStockItem
    {
        public string stockInstanceId;
        public string listingId;
        public string machineId;
        public string condition;
        public bool isHot;
        public bool isSerialWashed;
        public string serialNumber;
        public bool requiresSerialWash;
        public bool requiresHeavyCrew;
        public float basePrice;
        public float durability;
        public string brokerNpcId;
        public bool isPurchased;
        public ulong purchasedByClientId;
    }

    [Serializable]
    public class BlackMarketAuctionState
    {
        public string auctionId;
        public string lotId;
        public string lotType;
        public string itemOrMachineId;
        public float startingBid;
        public float currentBid;
        public bool hasBids;
        public ulong highestBidderClientId;
        public bool isActive;
        public float remainingSeconds;
        public int totalBids;
    }

    [Serializable]
    public class BlackMarketRiskAssessment
    {
        public float scamChance;
        public float stingChance;
        public float ambushChance;
        public float combinedRisk;
    }

    /// <summary>
    /// Phase 4.3 Mobile Black Market Manager.
    /// Drives weekly 5-location mobile rotation with secret signal lamps & SMS coordinate broadcasts,
    /// 1-3 day rotating black-market machine stock (used/lightly_damaged/like_new/unlicensed/stolen),
    /// periodic auctions with anti-snipe, police scan evidence checks, underground services
    /// (serial wash, heavy install crew, bribe officer, erase evidence, buy intel),
    /// scam/sting/ambush risk calculation, and co-op Broker shared discount.
    /// </summary>
    public class BlackMarketManager : MonoBehaviour
    {
        public static BlackMarketManager Instance { get; private set; }

        [Header("Balance & Evidence Settings")]
        public float hotMachineScanEvidence = 35f;
        public int minStockRotationDays = 1;
        public int maxStockRotationDays = 3;
        public int slotsPerStockRotation = 6;
        public float rareSlotChance = 0.35f;
        public float hotItemDiscountPercent = 30f;

        private readonly List<BlackMarketLocationRuntime> _locations = new List<BlackMarketLocationRuntime>();
        private readonly Dictionary<string, BlackMarketLocationRuntime> _locationsById =
            new Dictionary<string, BlackMarketLocationRuntime>(StringComparer.Ordinal);
        private readonly Dictionary<string, BlackMarketConditionRule> _conditionRules =
            new Dictionary<string, BlackMarketConditionRule>(StringComparer.OrdinalIgnoreCase);
        private readonly List<BlackMarketMachineListingDef> _allMachineListings = new List<BlackMarketMachineListingDef>();
        private readonly Dictionary<string, BlackMarketServiceConfig> _servicesById =
            new Dictionary<string, BlackMarketServiceConfig>(StringComparer.Ordinal);
        private readonly Dictionary<string, double> _serviceCooldownUntilHour =
            new Dictionary<string, double>(StringComparer.Ordinal);

        // Scene bindings for secret signal lamps
        private readonly Dictionary<string, Renderer> _signalLampRenderers =
            new Dictionary<string, Renderer>(StringComparer.Ordinal);
        private readonly Dictionary<string, Light> _signalLampLights =
            new Dictionary<string, Light>(StringComparer.Ordinal);

        // Rotating stock & owned hot/washed serials
        private readonly List<BlackMarketStockItem> _currentStock = new List<BlackMarketStockItem>();
        private readonly Dictionary<string, BlackMarketStockItem> _trackedMachinesBySerial =
            new Dictionary<string, BlackMarketStockItem>(StringComparer.Ordinal);
        private readonly HashSet<string> _washedSerialNumbers = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _heavyInstalledMachineIds = new HashSet<string>(StringComparer.Ordinal);

        private static readonly string[] DefaultWeeklyPasswords =
        {
            "OWL-77",
            "AMBER-42",
            "PIPE-19",
            "ANCHOR-88",
            "GEAR-63"
        };

        private bool _isInitialized;
        private int _lastCheckedDay = -1;

        public BlackMarketAuctionConfig AuctionConfig { get; private set; } = new BlackMarketAuctionConfig();
        public BlackMarketAuctionState ActiveAuction { get; private set; }

        public int CurrentWeek { get; private set; } = -1;
        public string CurrentLocationId { get; private set; } = string.Empty;
        public BlackMarketLocationRuntime CurrentLocation { get; private set; }
        public string CurrentWeeklyPassword { get; private set; } = string.Empty;
        public int NextStockRotationDay { get; private set; } = 1;

        // Underground service runtime states
        public bool RaidWarrantCleared { get; private set; }
        public double PolicePatrolsRevealedUntilHour { get; private set; }
        public bool NextAuctionLotsRevealed { get; private set; }

        // Co-op Broker shared state
        public ulong ActiveBrokerClientId { get; private set; }
        public float SharedBrokerDiscountRate { get; private set; }
        public float SharedBrokerDiscountPercent => SharedBrokerDiscountRate * 100f;

        public IReadOnlyList<BlackMarketLocationRuntime> Locations => _locations;
        public IReadOnlyList<BlackMarketStockItem> CurrentStock => _currentStock;
        public IReadOnlyList<BlackMarketMachineListingDef> AllMachineListings => _allMachineListings;

        // Events
        public event Action<int, BlackMarketLocationRuntime, string> OnWeeklyLocationRotated;
        public event Action<IReadOnlyList<BlackMarketStockItem>> OnStockRotated;
        public event Action<BlackMarketAuctionState> OnAuctionStarted;
        public event Action<BlackMarketAuctionState, ulong, float> OnAuctionBidPlaced;
        public event Action<BlackMarketAuctionState> OnAuctionCompleted;
        public event Action<string, ulong> OnMachineSerialWashed;
        public event Action<ulong, float> OnBrokerDiscountChanged;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            EnsureInitialized();
        }

        private void OnDestroy()
        {
            if (WorldClock.Instance != null)
            {
                WorldClock.Instance.OnDayChanged -= HandleDayChanged;
            }

            if (Instance == this)
                Instance = null;
        }

        private void Start()
        {
            EnsureInitialized();

            if (WorldClock.Instance != null)
            {
                WorldClock.Instance.OnDayChanged += HandleDayChanged;
                _lastCheckedDay = WorldClock.Instance.CurrentDay;
                if (CurrentWeek < 0)
                {
                    int week = Mathf.Max(0, (WorldClock.Instance.CurrentDay - 1) / 7);
                    RotateWeeklyLocation(week);
                }

                if (_currentStock.Count == 0)
                {
                    RotateMachineStock(WorldClock.Instance.CurrentDay);
                }
            }
            else
            {
                if (CurrentWeek < 0)
                    RotateWeeklyLocation(0);
                if (_currentStock.Count == 0)
                    RotateMachineStock(1);
            }
        }

        private void Update()
        {
            if (ActiveAuction != null && ActiveAuction.isActive)
            {
                ActiveAuction.remainingSeconds -= Time.deltaTime;
                if (ActiveAuction.remainingSeconds <= 0f)
                {
                    FinalizeAuction();
                }
            }
        }

        public void EnsureInitialized()
        {
            if (_isInitialized) return;
            _isInitialized = true;

            LoadBlackMarketConfig();
            LoadBlackMarketMachinesConfig();
        }

        // =========================================================================
        // 1. WEEKLY MOBILE LOCATION ROTATION & SECRET SIGNAL LAMP + SMS
        // =========================================================================

        public BlackMarketLocationRuntime RotateWeeklyLocation(int week)
        {
            EnsureInitialized();
            if (_locations.Count == 0)
                return null;

            CurrentWeek = week;
            int index = ((week % _locations.Count) + _locations.Count) % _locations.Count;
            var activeLocation = _locations[index];

            CurrentLocationId = activeLocation.id;
            CurrentLocation = activeLocation;
            CurrentWeeklyPassword = ResolveWeeklyPassword(activeLocation, week);

            // Light up ONLY the active location's secret signal lamp
            for (int i = 0; i < _locations.Count; i++)
            {
                var loc = _locations[i];
                bool isLit = string.Equals(loc.id, CurrentLocationId, StringComparison.Ordinal);
                loc.isSignalLampLit = isLit;
                ApplySignalLampVisual(loc, isLit);
            }

            // Broadcast weekly coordinates + password via NotificationService and SMS
            BroadcastWeeklyCoordinatesAndPassword(activeLocation, week, CurrentWeeklyPassword);

            OnWeeklyLocationRotated?.Invoke(week, activeLocation, CurrentWeeklyPassword);
            return activeLocation;
        }

        public void RegisterSignalLamp(string locationId, Renderer lampRenderer, Light lampLight = null)
        {
            if (string.IsNullOrEmpty(locationId)) return;
            if (lampRenderer != null)
                _signalLampRenderers[locationId] = lampRenderer;
            if (lampLight != null)
                _signalLampLights[locationId] = lampLight;

            if (_locationsById.TryGetValue(locationId, out var loc))
            {
                ApplySignalLampVisual(loc, loc.isSignalLampLit);
            }
        }

        public bool IsSignalLampLit(string locationId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(locationId)) return false;
            return _locationsById.TryGetValue(locationId, out var loc) && loc.isSignalLampLit;
        }

        public bool IsCurrentLocationOpenNow()
        {
            if (CurrentLocation == null) return false;
            if (WorldClock.Instance == null) return true;
            return WorldClock.Instance.IsHourInRange(CurrentLocation.openHour, CurrentLocation.closeHour);
        }

        private string ResolveWeeklyPassword(BlackMarketLocationRuntime location, int week)
        {
            var reg = GameDataRegistry.Instance;
            if (reg != null && !string.IsNullOrEmpty(location.hostNpcId))
            {
                var specialNpc = reg.GetSpecialNpc(location.hostNpcId);
                if (specialNpc != null && specialNpc.weeklyPasswordPool != null && specialNpc.weeklyPasswordPool.Count > 0)
                {
                    int idx = ((week % specialNpc.weeklyPasswordPool.Count) + specialNpc.weeklyPasswordPool.Count) % specialNpc.weeklyPasswordPool.Count;
                    return specialNpc.weeklyPasswordPool[idx];
                }
            }

            int fallbackIdx = ((week % DefaultWeeklyPasswords.Length) + DefaultWeeklyPasswords.Length) % DefaultWeeklyPasswords.Length;
            return $"{DefaultWeeklyPasswords[fallbackIdx]}-W{Mathf.Max(0, week)}";
        }

        private void ApplySignalLampVisual(BlackMarketLocationRuntime loc, bool isLit)
        {
            Color lampColor = Color.green;
            if (loc.signalLamp != null && !string.IsNullOrEmpty(loc.signalLamp.colorHex))
            {
                ColorUtility.TryParseHtmlString(loc.signalLamp.colorHex, out lampColor);
            }

            if (_signalLampRenderers.TryGetValue(loc.id, out var rend) && rend != null && rend.material != null)
            {
                if (isLit)
                {
                    rend.material.EnableKeyword("_EMISSION");
                    rend.material.SetColor("_EmissionColor", lampColor * 2.5f);
                }
                else
                {
                    rend.material.SetColor("_EmissionColor", Color.black);
                }
            }

            if (_signalLampLights.TryGetValue(loc.id, out var lightComp) && lightComp != null)
            {
                lightComp.enabled = isLit;
                lightComp.color = lampColor;
            }
        }

        private void BroadcastWeeklyCoordinatesAndPassword(BlackMarketLocationRuntime loc, int week, string password)
        {
            string lampColor = loc.signalLamp != null ? loc.signalLamp.colorHex : "#22FF88";
            string blink = loc.signalLamp != null ? loc.signalLamp.blinkPattern : "slow_pulse";
            string title = $"Black Market Signal (Week {week + 1})";
            string body = $"Site: {loc.id} [{loc.districtId}] ({loc.openHour:00}:00-{loc.closeHour:00}:00). " +
                          $"Lamp: {lampColor} ({blink}). Password: {password}";

            if (NotificationService.Instance != null)
            {
                NotificationService.Instance.PushNotification(
                    "ch_blackmarket",
                    $"bm_weekly_signal_w{week}",
                    title,
                    body,
                    NotificationPriority.High,
                    requiresSignal: false,
                    targetAppId: "app_darknet");
            }

            if (PhoneOSController.Instance != null && PhoneOSController.Instance.Messages != null)
            {
                PhoneOSController.Instance.Messages.ReceiveSms(
                    loc.hostNpcId,
                    "Underground Signal",
                    body,
                    "sms_bm_weekly_signal");
            }
        }

        // =========================================================================
        // 2. 1-3 DAY ROTATING MACHINE STOCK
        // =========================================================================

        public IReadOnlyList<BlackMarketStockItem> RotateMachineStock(int currentDay, int? seed = null)
        {
            EnsureInitialized();
            _currentStock.Clear();

            var rng = seed.HasValue
                ? new System.Random(seed.Value)
                : new System.Random(unchecked(currentDay * 7919 + CurrentWeek * 104729 + 31));

            int minDays = Mathf.Clamp(minStockRotationDays, 1, 3);
            int maxDays = Mathf.Clamp(maxStockRotationDays, minDays, 3);
            int intervalDays = rng.Next(minDays, maxDays + 1);
            NextStockRotationDay = currentDay + intervalDays;

            if (_allMachineListings.Count == 0)
            {
                OnStockRotated?.Invoke(_currentStock);
                return _currentStock;
            }

            int targetCount = Mathf.Min(Mathf.Max(1, slotsPerStockRotation), _allMachineListings.Count);
            var pool = new List<BlackMarketMachineListingDef>(_allMachineListings);

            for (int slot = 0; slot < targetCount && pool.Count > 0; slot++)
            {
                float totalWeight = 0f;
                for (int i = 0; i < pool.Count; i++)
                    totalWeight += Mathf.Max(0.1f, pool[i].rotationWeight);

                double roll = rng.NextDouble() * totalWeight;
                int chosenIndex = pool.Count - 1;
                float accum = 0f;
                for (int i = 0; i < pool.Count; i++)
                {
                    accum += Mathf.Max(0.1f, pool[i].rotationWeight);
                    if (roll <= accum)
                    {
                        chosenIndex = i;
                        break;
                    }
                }

                var listing = pool[chosenIndex];
                pool.RemoveAt(chosenIndex);

                BlackMarketConditionRule condRule = GetConditionRule(listing.condition);
                float durMin = condRule != null ? condRule.durabilityMin : 0.6f;
                float durMax = condRule != null ? condRule.durabilityMax : 0.9f;
                float durability = (float)(durMin + rng.NextDouble() * Mathf.Max(0f, durMax - durMin));

                bool isHot = listing.hot || (condRule != null && condRule.defaultHot);
                string serial = listing.serialNumber;
                if (isHot && string.IsNullOrEmpty(serial))
                {
                    serial = $"SN-BM-{currentDay:000}-{slot:00}-{rng.Next(1000, 9999)}";
                }

                var stockItem = new BlackMarketStockItem
                {
                    stockInstanceId = $"{listing.id}_d{currentDay}_s{slot}",
                    listingId = listing.id,
                    machineId = listing.machineId,
                    condition = listing.condition,
                    isHot = isHot,
                    isSerialWashed = !string.IsNullOrEmpty(serial) && _washedSerialNumbers.Contains(serial),
                    serialNumber = serial,
                    requiresSerialWash = listing.requiresSerialWash || (condRule != null && condRule.requiresSerialWash),
                    requiresHeavyCrew = listing.requiresHeavyCrew,
                    basePrice = listing.blackMarketPrice,
                    durability = durability,
                    brokerNpcId = listing.brokerNpcId,
                    isPurchased = false
                };

                _currentStock.Add(stockItem);
                if (!string.IsNullOrEmpty(stockItem.serialNumber))
                {
                    _trackedMachinesBySerial[stockItem.serialNumber] = stockItem;
                }
            }

            OnStockRotated?.Invoke(_currentStock);
            return _currentStock;
        }

        public bool TryPurchaseStockItem(ulong clientId, string stockInstanceId, out BlackMarketStockItem purchasedItem)
        {
            EnsureInitialized();
            purchasedItem = null;
            if (string.IsNullOrEmpty(stockInstanceId)) return false;

            BlackMarketStockItem item = null;
            for (int i = 0; i < _currentStock.Count; i++)
            {
                if (string.Equals(_currentStock[i].stockInstanceId, stockInstanceId, StringComparison.Ordinal))
                {
                    item = _currentStock[i];
                    break;
                }
            }

            if (item == null || item.isPurchased)
                return false;

            string lockKey = $"bm_stock:{stockInstanceId}";
            if (ServerAuthorityBus.Instance != null && !ServerAuthorityBus.Instance.TryClaimLock(lockKey, clientId))
            {
                return false;
            }

            float effectivePrice = GetEffectivePrice(item.basePrice);
            if (ServerAuthorityBus.Instance != null && !ServerAuthorityBus.Instance.TrySpendAnyCash(clientId, effectivePrice))
            {
                ServerAuthorityBus.Instance.ReleaseLock(lockKey);
                return false;
            }

            item.isPurchased = true;
            item.purchasedByClientId = clientId;
            if (!string.IsNullOrEmpty(item.serialNumber))
            {
                _trackedMachinesBySerial[item.serialNumber] = item;
            }

            purchasedItem = item;
            return true;
        }

        public BlackMarketConditionRule GetConditionRule(string condition)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(condition)) return null;
            return _conditionRules.TryGetValue(condition, out var rule) ? rule : null;
        }

        // =========================================================================
        // 3. PERIODIC BLACK MARKET AUCTION
        // =========================================================================

        public BlackMarketAuctionState StartAuction(
            string lotId,
            string lotType,
            string itemOrMachineId,
            float startingBid,
            float durationSeconds = -1f)
        {
            EnsureInitialized();
            if (!AuctionConfig.enabled) return null;

            float resolvedDuration = durationSeconds > 0f
                ? durationSeconds
                : Mathf.Max(60f, AuctionConfig.durationMinutes * 60f);

            ActiveAuction = new BlackMarketAuctionState
            {
                auctionId = $"auc_{Guid.NewGuid().ToString("N").Substring(0, 8)}",
                lotId = string.IsNullOrEmpty(lotId) ? "lot_featured_01" : lotId,
                lotType = string.IsNullOrEmpty(lotType) ? "rare_machine" : lotType,
                itemOrMachineId = itemOrMachineId ?? string.Empty,
                startingBid = Mathf.Max(1f, startingBid),
                currentBid = Mathf.Max(1f, startingBid),
                hasBids = false,
                highestBidderClientId = 0UL,
                isActive = true,
                remainingSeconds = resolvedDuration,
                totalBids = 0
            };

            if (NotificationService.Instance != null)
            {
                NotificationService.Instance.PushNotification(
                    "ch_blackmarket",
                    $"bm_auction_{ActiveAuction.auctionId}",
                    "Black Market Auction Live",
                    $"Lot {ActiveAuction.lotId} ({ActiveAuction.lotType}) starting at ${ActiveAuction.startingBid:0}.",
                    NotificationPriority.High,
                    requiresSignal: false,
                    targetAppId: "app_darknet");
            }

            OnAuctionStarted?.Invoke(ActiveAuction);
            return ActiveAuction;
        }

        public bool PlaceBid(ulong clientId, float bidAmount)
        {
            EnsureInitialized();
            if (ActiveAuction == null || !ActiveAuction.isActive)
                return false;

            float minRequiredBid = ActiveAuction.hasBids
                ? ActiveAuction.currentBid * (1f + AuctionConfig.minBidIncrementPercent / 100f)
                : ActiveAuction.startingBid;

            if (bidAmount < minRequiredBid)
                return false;

            string lockKey = $"bm_auction:{ActiveAuction.auctionId}";
            if (ServerAuthorityBus.Instance != null && !ServerAuthorityBus.Instance.TryClaimLock(lockKey, clientId, 1f))
                return false;

            try
            {
                // Verify bidder has funds if ServerAuthorityBus is active
                if (ServerAuthorityBus.Instance != null)
                {
                    var state = ServerAuthorityBus.Instance.GetOrCreatePlayerState(clientId);
                    if (state.cleanCash + state.dirtyCash < bidAmount)
                        return false;
                }

                ActiveAuction.currentBid = bidAmount;
                ActiveAuction.highestBidderClientId = clientId;
                ActiveAuction.hasBids = true;
                ActiveAuction.totalBids++;

                // Anti-snipe extension
                if (ActiveAuction.remainingSeconds < AuctionConfig.antiSnipeExtendSeconds)
                {
                    ActiveAuction.remainingSeconds = AuctionConfig.antiSnipeExtendSeconds;
                }

                OnAuctionBidPlaced?.Invoke(ActiveAuction, clientId, bidAmount);
                return true;
            }
            finally
            {
                ServerAuthorityBus.Instance?.ReleaseLock(lockKey);
            }
        }

        public BlackMarketAuctionState FinalizeAuction()
        {
            if (ActiveAuction == null || !ActiveAuction.isActive)
                return ActiveAuction;

            ActiveAuction.isActive = false;
            ActiveAuction.remainingSeconds = 0f;

            if (ActiveAuction.hasBids && ServerAuthorityBus.Instance != null)
            {
                float finalCost = GetEffectivePrice(ActiveAuction.currentBid);
                ServerAuthorityBus.Instance.TrySpendAnyCash(ActiveAuction.highestBidderClientId, finalCost);
            }

            OnAuctionCompleted?.Invoke(ActiveAuction);
            return ActiveAuction;
        }

        // =========================================================================
        // 4. POLICE EVIDENCE SCAN CHECK
        // =========================================================================

        /// <summary>
        /// Evaluates police scan evidence for a black-market machine.
        /// Returns &gt; 0 evidence when the machine is hot and its serial has NOT been washed;
        /// returns 0f once the serial has been washed (or if the machine is not hot).
        /// </summary>
        public float EvaluatePoliceScanEvidence(bool isHot, bool isSerialWashed)
        {
            if (!isHot || isSerialWashed)
                return 0f;

            return Mathf.Max(1f, hotMachineScanEvidence);
        }

        public float EvaluatePoliceScanEvidence(string serialNumber)
        {
            if (string.IsNullOrEmpty(serialNumber))
                return 0f;

            bool isWashed = _washedSerialNumbers.Contains(serialNumber);
            if (_trackedMachinesBySerial.TryGetValue(serialNumber, out var item))
            {
                return EvaluatePoliceScanEvidence(item.isHot, item.isSerialWashed || isWashed);
            }

            // Unknown serial assumed hot unless washed
            return EvaluatePoliceScanEvidence(true, isWashed);
        }

        public bool IsSerialWashed(string serialNumber)
        {
            if (string.IsNullOrEmpty(serialNumber)) return false;
            if (_washedSerialNumbers.Contains(serialNumber)) return true;
            return _trackedMachinesBySerial.TryGetValue(serialNumber, out var item) && item.isSerialWashed;
        }

        // =========================================================================
        // 5. UNDERGROUND SERVICES
        // =========================================================================

        public bool WashMachineSerial(ulong clientId, string serialNumber, bool chargeCost = true)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(serialNumber))
                return false;

            if (!TryConsumeService("serial_wash", clientId, chargeCost, out var service))
                return false;

            _washedSerialNumbers.Add(serialNumber);
            if (_trackedMachinesBySerial.TryGetValue(serialNumber, out var item))
            {
                item.isSerialWashed = true;
                if (service == null || service.removesHotFlag)
                {
                    item.isHot = false;
                }
            }

            OnMachineSerialWashed?.Invoke(serialNumber, clientId);
            return true;
        }

        public bool HireHeavyInstallCrew(ulong clientId, string machineId, bool chargeCost = true)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(machineId))
                return false;

            if (!TryConsumeService("heavy_install_crew", clientId, chargeCost, out var service))
                return false;

            _heavyInstalledMachineIds.Add(machineId);
            if (service != null && service.noiseHeatGain > 0f && ServerAuthorityBus.Instance != null)
            {
                ServerAuthorityBus.Instance.AddHeat(clientId, service.noiseHeatGain);
            }

            return true;
        }

        public bool IsHeavyMachineInstalled(string machineId)
        {
            return !string.IsNullOrEmpty(machineId) && _heavyInstalledMachineIds.Contains(machineId);
        }

        public bool BribeOfficer(ulong clientId, bool chargeCost = true)
        {
            EnsureInitialized();
            if (!TryConsumeService("bribe_officer", clientId, chargeCost, out var service))
                return false;

            float heatDelta = service != null ? service.heatDelta : -25f;
            ServerAuthorityBus.Instance?.AddHeat(clientId, heatDelta);
            return true;
        }

        public bool EraseEvidence(ulong clientId, bool chargeCost = true)
        {
            EnsureInitialized();
            if (!TryConsumeService("erase_evidence", clientId, chargeCost, out var service))
                return false;

            float heatDelta = service != null ? service.heatDelta : -40f;
            ServerAuthorityBus.Instance?.AddHeat(clientId, heatDelta);
            if (service == null || service.clearsRaidWarrant)
            {
                RaidWarrantCleared = true;
            }

            return true;
        }

        public bool BuyIntel(ulong clientId, bool chargeCost = true)
        {
            EnsureInitialized();
            if (!TryConsumeService("intel_buy", clientId, chargeCost, out var service))
                return false;

            double nowHours = GetCurrentGameHours();
            float revealHours = service != null && service.revealsPolicePatrolsHours > 0f
                ? service.revealsPolicePatrolsHours
                : 24f;
            PolicePatrolsRevealedUntilHour = Math.Max(PolicePatrolsRevealedUntilHour, nowHours + revealHours);

            if (service == null || service.revealsNextAuctionLots)
            {
                NextAuctionLotsRevealed = true;
            }

            return true;
        }

        public BlackMarketServiceConfig GetServiceConfig(string serviceId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(serviceId)) return null;
            return _servicesById.TryGetValue(serviceId, out var svc) ? svc : null;
        }

        public bool IsServiceOnCooldown(string serviceId)
        {
            if (string.IsNullOrEmpty(serviceId)) return false;
            if (!_serviceCooldownUntilHour.TryGetValue(serviceId, out double readyHour)) return false;
            return GetCurrentGameHours() < readyHour;
        }

        private bool TryConsumeService(string serviceId, ulong clientId, bool chargeCost, out BlackMarketServiceConfig service)
        {
            _servicesById.TryGetValue(serviceId, out service);

            double nowHours = GetCurrentGameHours();
            if (_serviceCooldownUntilHour.TryGetValue(serviceId, out double readyAt) && nowHours < readyAt)
                return false;

            float baseCost = service != null ? service.baseCost : 1000f;
            float effectiveCost = GetEffectivePrice(baseCost);

            if (chargeCost && ServerAuthorityBus.Instance != null)
            {
                if (!ServerAuthorityBus.Instance.TrySpendAnyCash(clientId, effectiveCost))
                    return false;
            }

            if (service != null && service.cooldownHours > 0f)
            {
                _serviceCooldownUntilHour[serviceId] = nowHours + service.cooldownHours;
            }

            return true;
        }

        // =========================================================================
        // 6. SCAM / STING / AMBUSH RISK CALCULATION
        // =========================================================================

        public BlackMarketRiskAssessment CalculateTransactionRisk(
            ulong clientId,
            float dealValue,
            bool isHotItem,
            float heatOverride = -1f,
            int brokerTrustOverride = int.MinValue)
        {
            EnsureInitialized();

            float heat = heatOverride >= 0f
                ? heatOverride
                : (ServerAuthorityBus.Instance != null ? ServerAuthorityBus.Instance.GetOrCreatePlayerState(clientId).heat : 0f);

            int brokerTrust = brokerTrustOverride != int.MinValue
                ? brokerTrustOverride
                : (ServerAuthorityBus.Instance != null && CurrentLocation != null
                    ? ServerAuthorityBus.Instance.GetOrCreatePlayerState(clientId).GetNpcTrust(CurrentLocation.hostNpcId)
                    : 0);

            float trustMitigation = Mathf.Clamp(brokerTrust / 100f, -0.5f, 0.5f);
            float valueFactor = Mathf.Clamp01(dealValue / 20000f);
            float heatFactor = Mathf.Clamp01(heat / 100f);

            float scam = Mathf.Clamp01(0.08f + valueFactor * 0.12f - trustMitigation * 0.10f);
            float sting = Mathf.Clamp01(0.03f + heatFactor * 0.35f + (isHotItem ? 0.15f : 0f) - (IsPoliceIntelActive() ? 0.12f : 0f));
            float ambush = Mathf.Clamp01(0.04f + valueFactor * 0.18f + heatFactor * 0.12f - trustMitigation * 0.08f);

            float combined = 1f - ((1f - scam) * (1f - sting) * (1f - ambush));

            return new BlackMarketRiskAssessment
            {
                scamChance = scam,
                stingChance = sting,
                ambushChance = ambush,
                combinedRisk = Mathf.Clamp01(combined)
            };
        }

        public BlackMarketIncidentType RollTransactionIncident(BlackMarketRiskAssessment risk, int? seed = null)
        {
            if (risk == null) return BlackMarketIncidentType.None;
            var rng = seed.HasValue ? new System.Random(seed.Value) : new System.Random();
            double roll = rng.NextDouble();

            if (roll < risk.stingChance) return BlackMarketIncidentType.PoliceSting;
            if (roll < risk.stingChance + risk.ambushChance) return BlackMarketIncidentType.Ambush;
            if (roll < risk.stingChance + risk.ambushChance + risk.scamChance) return BlackMarketIncidentType.Scam;
            return BlackMarketIncidentType.None;
        }

        public bool IsPoliceIntelActive()
        {
            return GetCurrentGameHours() < PolicePatrolsRevealedUntilHour;
        }

        // =========================================================================
        // 7. CO-OP BROKER ROLE (SHARED STOCK & DISCOUNT)
        // =========================================================================

        /// <summary>
        /// Sets the co-op Broker discount shared across all clients in the session.
        /// Accepts either a fraction (e.g. 0.15f = 15%) or a percentage (e.g. 15f = 15%).
        /// </summary>
        public void SetBrokerDiscount(ulong brokerClientId, float discount)
        {
            EnsureInitialized();
            float normalizedRate = discount > 1f ? discount / 100f : discount;
            ActiveBrokerClientId = brokerClientId;
            SharedBrokerDiscountRate = Mathf.Clamp(normalizedRate, 0f, 0.50f);
            OnBrokerDiscountChanged?.Invoke(ActiveBrokerClientId, SharedBrokerDiscountRate);
        }

        public float GetEffectivePrice(float basePrice)
        {
            float clampedBase = Mathf.Max(0f, basePrice);
            return Mathf.Round(clampedBase * (1f - SharedBrokerDiscountRate) * 100f) / 100f;
        }

        // =========================================================================
        // CLOCK & DATA LOADING HELPERS
        // =========================================================================

        private void HandleDayChanged(int newDay)
        {
            if (newDay == _lastCheckedDay) return;
            _lastCheckedDay = newDay;

            int newWeek = Mathf.Max(0, (newDay - 1) / 7);
            if (newWeek != CurrentWeek)
            {
                RotateWeeklyLocation(newWeek);
            }

            if (newDay >= NextStockRotationDay)
            {
                RotateMachineStock(newDay);
            }
        }

        private double GetCurrentGameHours()
        {
            if (WorldClock.Instance != null)
                return WorldClock.Instance.TotalGameHours;
            return Time.realtimeSinceStartup / 60.0;
        }

        private void LoadBlackMarketConfig()
        {
            _locations.Clear();
            _locationsById.Clear();
            _servicesById.Clear();

            string json = ReadDataJson("blackmarket.json");
            var root = !string.IsNullOrEmpty(json) ? SimpleJson.DeserializeObject(json) : null;

            if (root != null)
            {
                if (root.TryGetValue("rotatingStockRules", out var rulesObj) && rulesObj is Dictionary<string, object> rulesDict)
                {
                    minStockRotationDays = SimpleJson.GetInt(rulesDict, "minRotationDays", 1);
                    maxStockRotationDays = SimpleJson.GetInt(rulesDict, "maxRotationDays", 3);
                    slotsPerStockRotation = SimpleJson.GetInt(rulesDict, "slotsPerRotation", 6);
                    rareSlotChance = SimpleJson.GetFloat(rulesDict, "rareSlotChance", 0.35f);
                    hotItemDiscountPercent = SimpleJson.GetFloat(rulesDict, "hotItemDiscountPercent", 30f);
                }

                if (root.TryGetValue("auctionConfig", out var aucObj) && aucObj is Dictionary<string, object> aucDict)
                {
                    AuctionConfig = new BlackMarketAuctionConfig
                    {
                        enabled = SimpleJson.GetBool(aucDict, "enabled", true),
                        frequencyDays = SimpleJson.GetInt(aucDict, "frequencyDays", 7),
                        auctionDayOfWeek = SimpleJson.GetString(aucDict, "auctionDayOfWeek", "Friday"),
                        startHour = SimpleJson.GetInt(aucDict, "startHour", 23),
                        durationMinutes = SimpleJson.GetInt(aucDict, "durationMinutes", 45),
                        minBidIncrementPercent = SimpleJson.GetFloat(aucDict, "minBidIncrementPercent", 10f),
                        entryFee = SimpleJson.GetFloat(aucDict, "entryFee", 500f),
                        antiSnipeExtendSeconds = SimpleJson.GetFloat(aucDict, "antiSnipeExtendSeconds", 30f),
                        featuredLotTypes = new List<string>()
                    };

                    if (aucDict.TryGetValue("featuredLotTypes", out var lotsObj) && lotsObj is List<object> lotsList)
                    {
                        for (int i = 0; i < lotsList.Count; i++)
                        {
                            if (lotsList[i] != null)
                                AuctionConfig.featuredLotTypes.Add(lotsList[i].ToString());
                        }
                    }
                }

                if (root.TryGetValue("locations", out var locsObj) && locsObj is List<object> locsList)
                {
                    for (int i = 0; i < locsList.Count; i++)
                    {
                        if (!(locsList[i] is Dictionary<string, object> ld)) continue;
                        var loc = new BlackMarketLocationRuntime
                        {
                            id = SimpleJson.GetString(ld, "id"),
                            locationType = SimpleJson.GetString(ld, "locationType"),
                            nameKey = SimpleJson.GetString(ld, "nameKey"),
                            descKey = SimpleJson.GetString(ld, "descKey"),
                            districtId = SimpleJson.GetString(ld, "districtId"),
                            buildingModelId = SimpleJson.GetString(ld, "buildingModelId"),
                            doorId = SimpleJson.GetString(ld, "doorId"),
                            hostNpcId = SimpleJson.GetString(ld, "hostNpcId"),
                            openHour = SimpleJson.GetInt(ld, "openHour", 21),
                            closeHour = SimpleJson.GetInt(ld, "closeHour", 4)
                        };

                        if (ld.TryGetValue("signalLamp", out var lampObj) && lampObj is Dictionary<string, object> lampDict)
                        {
                            loc.signalLamp = new BlackMarketSignalLampConfig
                            {
                                propModelId = SimpleJson.GetString(lampDict, "propModelId"),
                                colorHex = SimpleJson.GetString(lampDict, "colorHex", "#22FF88"),
                                blinkPattern = SimpleJson.GetString(lampDict, "blinkPattern", "slow_pulse")
                            };
                        }

                        if (ld.TryGetValue("graffitiMark", out var grafObj) && grafObj is Dictionary<string, object> grafDict)
                        {
                            loc.graffitiMark = new BlackMarketGraffitiConfig
                            {
                                decalId = SimpleJson.GetString(grafDict, "decalId"),
                                hintKey = SimpleJson.GetString(grafDict, "hintKey")
                            };
                        }

                        if (!string.IsNullOrEmpty(loc.id))
                        {
                            _locations.Add(loc);
                            _locationsById[loc.id] = loc;
                        }
                    }
                }

                if (root.TryGetValue("services", out var svcsObj) && svcsObj is List<object> svcsList)
                {
                    for (int i = 0; i < svcsList.Count; i++)
                    {
                        if (!(svcsList[i] is Dictionary<string, object> sd)) continue;
                        var svc = new BlackMarketServiceConfig
                        {
                            id = SimpleJson.GetString(sd, "id"),
                            nameKey = SimpleJson.GetString(sd, "nameKey"),
                            descKey = SimpleJson.GetString(sd, "descKey"),
                            providerNpcId = SimpleJson.GetString(sd, "providerNpcId"),
                            baseCost = SimpleJson.GetFloat(sd, "baseCost", 1000f),
                            cooldownHours = SimpleJson.GetFloat(sd, "cooldownHours", 12f),
                            heatDelta = SimpleJson.GetFloat(sd, "heatDelta", 0f),
                            successRate = SimpleJson.GetFloat(sd, "successRate", 1f),
                            clearsRaidWarrant = SimpleJson.GetBool(sd, "clearsRaidWarrant", false),
                            removesHotFlag = SimpleJson.GetBool(sd, "removesHotFlag", false),
                            durationHours = SimpleJson.GetFloat(sd, "durationHours", 0f),
                            revealsPolicePatrolsHours = SimpleJson.GetFloat(sd, "revealsPolicePatrolsHours", 0f),
                            revealsNextAuctionLots = SimpleJson.GetBool(sd, "revealsNextAuctionLots", false),
                            installsHeavyMachines = SimpleJson.GetBool(sd, "installsHeavyMachines", false),
                            noiseHeatGain = SimpleJson.GetFloat(sd, "noiseHeatGain", 0f)
                        };

                        if (!string.IsNullOrEmpty(svc.id))
                            _servicesById[svc.id] = svc;
                    }
                }
            }

            if (_locations.Count == 0)
            {
                SeedFallbackLocations();
            }

            if (_servicesById.Count == 0)
            {
                SeedFallbackServices();
            }
        }

        private void LoadBlackMarketMachinesConfig()
        {
            _conditionRules.Clear();
            _allMachineListings.Clear();

            string json = ReadDataJson("blackmarket_machines.json");
            var root = !string.IsNullOrEmpty(json) ? SimpleJson.DeserializeObject(json) : null;

            if (root != null)
            {
                if (root.TryGetValue("conditionRules", out var crObj) && crObj is Dictionary<string, object> crDict)
                {
                    foreach (var kv in crDict)
                    {
                        if (!(kv.Value is Dictionary<string, object> rd)) continue;
                        _conditionRules[kv.Key] = new BlackMarketConditionRule
                        {
                            condition = kv.Key,
                            priceMultiplier = SimpleJson.GetFloat(rd, "priceMultiplier", 1f),
                            durabilityMin = SimpleJson.GetFloat(rd, "durabilityMin", 0.5f),
                            durabilityMax = SimpleJson.GetFloat(rd, "durabilityMax", 0.9f),
                            repairCostRatio = SimpleJson.GetFloat(rd, "repairCostRatio", 0.1f),
                            defaultHot = SimpleJson.GetBool(rd, "defaultHot", false),
                            requiresSerialWash = SimpleJson.GetBool(rd, "requiresSerialWash", false),
                            unwashedHeatPerDay = SimpleJson.GetFloat(rd, "unwashedHeatPerDay", 0f),
                            inspectionHeatRisk = SimpleJson.GetFloat(rd, "inspectionHeatRisk", 0f)
                        };
                    }
                }

                if (root.TryGetValue("listings", out var listObj) && listObj is List<object> listArr)
                {
                    for (int i = 0; i < listArr.Count; i++)
                    {
                        if (!(listArr[i] is Dictionary<string, object> md)) continue;
                        var listing = new BlackMarketMachineListingDef
                        {
                            id = SimpleJson.GetString(md, "id"),
                            machineId = SimpleJson.GetString(md, "machineId"),
                            condition = SimpleJson.GetString(md, "condition", "used"),
                            hot = SimpleJson.GetBool(md, "hot", false),
                            serialNumber = SimpleJson.GetString(md, "serialNumber", null),
                            requiresSerialWash = SimpleJson.GetBool(md, "requiresSerialWash", false),
                            requiresHeavyCrew = SimpleJson.GetBool(md, "requiresHeavyCrew", false),
                            blackMarketPrice = SimpleJson.GetFloat(md, "blackMarketPrice", 500f),
                            rotationWeight = SimpleJson.GetFloat(md, "rotationWeight", 5f),
                            brokerNpcId = SimpleJson.GetString(md, "brokerNpcId", "npc_broker_kane")
                        };

                        if (string.IsNullOrEmpty(listing.serialNumber))
                            listing.serialNumber = null;

                        if (!string.IsNullOrEmpty(listing.id))
                            _allMachineListings.Add(listing);
                    }
                }
            }

            if (_allMachineListings.Count == 0 && GameDataRegistry.Instance != null && GameDataRegistry.Instance.BlackMarketMachinesData != null)
            {
                _allMachineListings.AddRange(GameDataRegistry.Instance.BlackMarketMachinesData.listings);
            }

            if (_conditionRules.Count == 0)
            {
                SeedFallbackConditionRules();
            }

            if (_allMachineListings.Count == 0)
            {
                SeedFallbackMachineListings();
            }
        }

        private void SeedFallbackLocations()
        {
            var defaults = new[]
            {
                new BlackMarketLocationRuntime { id = "bm_loc_parking_garage", locationType = "parking_garage", districtId = "downtown", doorId = "door_bm_fixer_hung", hostNpcId = "npc_fixer_hung", openHour = 21, closeHour = 4, signalLamp = new BlackMarketSignalLampConfig { propModelId = "PROP_Signal_Lamp_Green", colorHex = "#22FF88", blinkPattern = "slow_pulse" } },
                new BlackMarketLocationRuntime { id = "bm_loc_bar_backdoor", locationType = "bar_backdoor", districtId = "old_town", doorId = "door_bm_fence_linh", hostNpcId = "npc_fence_linh", openHour = 20, closeHour = 3, signalLamp = new BlackMarketSignalLampConfig { propModelId = "PROP_Signal_Lamp_Amber", colorHex = "#FFAA22", blinkPattern = "double_tap" } },
                new BlackMarketLocationRuntime { id = "bm_loc_sewer_entrance", locationType = "sewer_entrance", districtId = "sewers", doorId = "door_hq_alchemist_guild", hostNpcId = "npc_fixer_hung", openHour = 22, closeHour = 5, signalLamp = new BlackMarketSignalLampConfig { propModelId = "PROP_Signal_Lamp_Violet", colorHex = "#AA44FF", blinkPattern = "steady_dim" } },
                new BlackMarketLocationRuntime { id = "bm_loc_night_dock_warehouse", locationType = "night_dock_warehouse", districtId = "docks", doorId = "door_hq_dock_pirates", hostNpcId = "npc_fence_linh", openHour = 22, closeHour = 4, signalLamp = new BlackMarketSignalLampConfig { propModelId = "PROP_Signal_Lamp_Blue", colorHex = "#2299FF", blinkPattern = "morse_three" } },
                new BlackMarketLocationRuntime { id = "bm_loc_abandoned_factory", locationType = "abandoned_factory", districtId = "industrial_east", doorId = "door_bm_broker_kane", hostNpcId = "npc_broker_kane", openHour = 21, closeHour = 5, signalLamp = new BlackMarketSignalLampConfig { propModelId = "PROP_Signal_Lamp_Red", colorHex = "#FF3344", blinkPattern = "triple_flash" } }
            };

            for (int i = 0; i < defaults.Length; i++)
            {
                _locations.Add(defaults[i]);
                _locationsById[defaults[i].id] = defaults[i];
            }
        }

        private void SeedFallbackServices()
        {
            _servicesById["bribe_officer"] = new BlackMarketServiceConfig { id = "bribe_officer", providerNpcId = "npc_fixer_hung", baseCost = 2500f, cooldownHours = 48f, heatDelta = -25f, successRate = 0.90f };
            _servicesById["erase_evidence"] = new BlackMarketServiceConfig { id = "erase_evidence", providerNpcId = "npc_fixer_hung", baseCost = 4200f, cooldownHours = 72f, heatDelta = -40f, clearsRaidWarrant = true, successRate = 0.85f };
            _servicesById["serial_wash"] = new BlackMarketServiceConfig { id = "serial_wash", providerNpcId = "npc_fence_linh", baseCost = 1800f, cooldownHours = 12f, removesHotFlag = true, durationHours = 6f, successRate = 0.95f };
            _servicesById["intel_buy"] = new BlackMarketServiceConfig { id = "intel_buy", providerNpcId = "npc_fixer_hung", baseCost = 950f, cooldownHours = 24f, revealsPolicePatrolsHours = 24f, revealsNextAuctionLots = true, successRate = 1.0f };
            _servicesById["heavy_install_crew"] = new BlackMarketServiceConfig { id = "heavy_install_crew", providerNpcId = "npc_broker_kane", baseCost = 2200f, cooldownHours = 12f, installsHeavyMachines = true, noiseHeatGain = 5f, successRate = 1.0f };
        }

        private void SeedFallbackConditionRules()
        {
            _conditionRules["used"] = new BlackMarketConditionRule { condition = "used", priceMultiplier = 0.72f, durabilityMin = 0.55f, durabilityMax = 0.80f, repairCostRatio = 0.15f };
            _conditionRules["lightly_damaged"] = new BlackMarketConditionRule { condition = "lightly_damaged", priceMultiplier = 0.55f, durabilityMin = 0.30f, durabilityMax = 0.55f, repairCostRatio = 0.28f };
            _conditionRules["like_new"] = new BlackMarketConditionRule { condition = "like_new", priceMultiplier = 0.88f, durabilityMin = 0.85f, durabilityMax = 0.98f, repairCostRatio = 0.05f };
            _conditionRules["unlicensed"] = new BlackMarketConditionRule { condition = "unlicensed", priceMultiplier = 0.80f, durabilityMin = 0.75f, durabilityMax = 0.95f, repairCostRatio = 0.08f, inspectionHeatRisk = 12f };
            _conditionRules["stolen"] = new BlackMarketConditionRule { condition = "stolen", priceMultiplier = 0.58f, durabilityMin = 0.70f, durabilityMax = 0.95f, repairCostRatio = 0.05f, defaultHot = true, requiresSerialWash = true, unwashedHeatPerDay = 8f };
        }

        private void SeedFallbackMachineListings()
        {
            _allMachineListings.Add(new BlackMarketMachineListingDef { id = "bm_mch_01", machineId = "mch_grow_light_t3", condition = "used", hot = false, blackMarketPrice = 490f, rotationWeight = 10f, brokerNpcId = "npc_broker_kane" });
            _allMachineListings.Add(new BlackMarketMachineListingDef { id = "bm_mch_02", machineId = "mch_grow_light_t4", condition = "stolen", hot = true, serialNumber = "SN-QLD-4409-X", requiresSerialWash = true, blackMarketPrice = 1080f, rotationWeight = 7f, brokerNpcId = "npc_fence_linh" });
            _allMachineListings.Add(new BlackMarketMachineListingDef { id = "bm_mch_03", machineId = "mch_hydro_tray_8_t4", condition = "like_new", hot = false, requiresHeavyCrew = true, blackMarketPrice = 2100f, rotationWeight = 6f, brokerNpcId = "npc_broker_kane" });
            _allMachineListings.Add(new BlackMarketMachineListingDef { id = "bm_mch_04", machineId = "mch_greenhouse_pod_t3", condition = "lightly_damaged", hot = false, requiresHeavyCrew = true, blackMarketPrice = 1620f, rotationWeight = 6f, brokerNpcId = "npc_broker_kane" });
            _allMachineListings.Add(new BlackMarketMachineListingDef { id = "bm_mch_05", machineId = "mch_greenhouse_dome_t4", condition = "unlicensed", hot = false, requiresHeavyCrew = true, blackMarketPrice = 6000f, rotationWeight = 3f, brokerNpcId = "npc_broker_kane" });
        }

        private static string ReadDataJson(string fileName)
        {
            return ScheduleIDataLocator.ReadDataText(fileName);
        }
    }
}
