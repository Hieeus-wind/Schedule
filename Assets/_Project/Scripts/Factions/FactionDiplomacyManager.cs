using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;
using ScheduleI.Phone;

namespace ScheduleI.Factions
{
    public enum FactionReputationTier
    {
        Hostile = 0,
        Wary = 1,
        Neutral = 2,
        Friendly = 3,
        Allied = 4
    }

    [Serializable]
    public class FactionEmbargoRules
    {
        public int triggerRepThreshold = -50;
        public int liftRepThreshold = -25;
        public bool blocksFactionTrade = true;
        public bool blocksFactionDepots = true;
        public float depotAmbushChance = 0.35f;
        public float heatSpilloverMultiplier = 1.4f;
        public float diplomaticBribeBaseCost = 15000f;
        public int cooldownDaysAfterLift = 3;
    }

    [Serializable]
    public class FactionDailyOfferConfig
    {
        public int minOffersPerDay = 0;
        public int maxOffersPerDay = 3;
        public int refreshHour = 6;
        public float offerExpiryHours = 24f;
        public int bonusOfferAtFriendly = 1;
        public int bonusOfferAtAllied = 1;
    }

    [Serializable]
    public class FactionClientState
    {
        public string factionId;
        public int reputation;
        public FactionReputationTier tier = FactionReputationTier.Neutral;
        public bool embargoActive;
        public int embargoLiftCooldownUntilDay;
        public int witnessPenaltiesRecorded;
    }

    [Serializable]
    public class ReputationChangeResult
    {
        public ulong clientId;
        public string primaryFactionId;
        public int primaryDelta;
        public int newPrimaryReputation;
        public FactionReputationTier newPrimaryTier;
        public Dictionary<string, int> spilloverDeltas = new Dictionary<string, int>(StringComparer.Ordinal);
    }

    [Serializable]
    public class ActiveFactionOffer
    {
        public string offerId;
        public string templateId;
        public string factionId;
        public string dealType;
        public string nameKey;
        public string descKey;
        public int minRep;
        public float cashValue;
        public int repDelta;
        public float durationHours;
        public int generatedDay;
        public double expiresAtGameHour;
        public bool isClaimed;
        public ulong claimedByClientId;
    }

    /// <summary>
    /// Daily offer generator producing 0-3 offers/day per faction across all 10 deal types
    /// defined in faction_trade.json.
    /// </summary>
    public class FactionOfferGenerator
    {
        private readonly FactionDiplomacyManager _manager;

        public FactionOfferGenerator(FactionDiplomacyManager manager)
        {
            _manager = manager;
        }

        public List<ActiveFactionOffer> GenerateDailyOffers(
            int currentDay,
            ulong referenceClientId = 0UL,
            double currentGameHours = 0.0,
            int? seed = null)
        {
            var generated = new List<ActiveFactionOffer>();
            if (_manager == null) return generated;

            var config = _manager.DailyOfferConfig;
            var factions = _manager.AllFactions;
            var dealTypes = _manager.AllDealTypes;
            var sampleOffers = _manager.SampleOffers;

            var rng = seed.HasValue
                ? new System.Random(seed.Value)
                : new System.Random(unchecked(currentDay * 15485863 + 97));

            int minBase = Mathf.Clamp(config.minOffersPerDay, 0, 3);
            int maxBase = Mathf.Clamp(config.maxOffersPerDay, minBase, 3);

            for (int f = 0; f < factions.Count; f++)
            {
                var faction = factions[f];
                int rep = _manager.GetReputation(referenceClientId, faction.id);
                var tier = _manager.GetReputationTier(rep);
                bool embargoed = _manager.IsEmbargoActive(referenceClientId, faction.id);

                int count = rng.Next(minBase, maxBase + 1);
                if (tier == FactionReputationTier.Friendly && count < 3)
                    count = Mathf.Min(3, count + config.bonusOfferAtFriendly);
                else if (tier == FactionReputationTier.Allied && count < 3)
                    count = Mathf.Min(3, count + config.bonusOfferAtAllied);

                if (embargoed && count == 0)
                {
                    // Ensure an embargoed faction can still surface a diplomatic_bribe offer
                    count = 1;
                }

                // Collect eligible sample offers for this faction
                var eligibleSamples = new List<FactionOfferDef>();
                for (int s = 0; s < sampleOffers.Count; s++)
                {
                    var sample = sampleOffers[s];
                    if (!string.Equals(sample.factionId, faction.id, StringComparison.Ordinal))
                        continue;
                    if (embargoed && !string.Equals(sample.dealType, "diplomatic_bribe", StringComparison.Ordinal))
                        continue;
                    if (rep >= sample.minRep || string.Equals(sample.dealType, "diplomatic_bribe", StringComparison.Ordinal))
                        eligibleSamples.Add(sample);
                }

                // Collect eligible deal types across all 10 deal types
                var eligibleDealTypes = new List<FactionDealTypeDef>();
                for (int d = 0; d < dealTypes.Count; d++)
                {
                    var dt = dealTypes[d];
                    if (embargoed)
                    {
                        if (string.Equals(dt.id, "diplomatic_bribe", StringComparison.Ordinal))
                            eligibleDealTypes.Add(dt);
                    }
                    else if (_manager.MeetsMinTier(tier, dt.minRepTier))
                    {
                        eligibleDealTypes.Add(dt);
                    }
                }

                for (int slot = 0; slot < count; slot++)
                {
                    ActiveFactionOffer offer;
                    if (eligibleSamples.Count > 0 && rng.NextDouble() < 0.65)
                    {
                        int pick = rng.Next(0, eligibleSamples.Count);
                        var sample = eligibleSamples[pick];
                        eligibleSamples.RemoveAt(pick);

                        offer = new ActiveFactionOffer
                        {
                            offerId = $"offer_{faction.id}_d{currentDay}_{slot}",
                            templateId = sample.id,
                            factionId = faction.id,
                            dealType = sample.dealType,
                            nameKey = sample.nameKey,
                            descKey = sample.descKey,
                            minRep = sample.minRep,
                            cashValue = sample.cashValue,
                            repDelta = sample.repDelta,
                            durationHours = sample.durationHours > 0f ? sample.durationHours : config.offerExpiryHours,
                            generatedDay = currentDay,
                            expiresAtGameHour = currentGameHours + (sample.durationHours > 0f ? sample.durationHours : config.offerExpiryHours)
                        };
                    }
                    else if (eligibleDealTypes.Count > 0)
                    {
                        var dt = eligibleDealTypes[rng.Next(0, eligibleDealTypes.Count)];
                        float baseCash = EstimateCashForDealType(dt.id, rng);
                        offer = new ActiveFactionOffer
                        {
                            offerId = $"offer_{faction.id}_d{currentDay}_{slot}",
                            templateId = $"gen_{dt.id}",
                            factionId = faction.id,
                            dealType = dt.id,
                            nameKey = dt.nameKey,
                            descKey = dt.descKey,
                            minRep = _manager.GetMinRepForTierId(dt.minRepTier),
                            cashValue = baseCash,
                            repDelta = dt.repGainOnComplete,
                            durationHours = config.offerExpiryHours,
                            generatedDay = currentDay,
                            expiresAtGameHour = currentGameHours + config.offerExpiryHours
                        };
                    }
                    else
                    {
                        continue;
                    }

                    generated.Add(offer);
                }
            }

            return generated;
        }

        private static float EstimateCashForDealType(string dealTypeId, System.Random rng)
        {
            switch (dealTypeId)
            {
                case "district_monopoly": return rng.Next(14000, 22000);
                case "recurring_contract": return rng.Next(10000, 16000);
                case "diplomatic_bribe": return rng.Next(12000, 16000);
                case "buy_formula": return rng.Next(7500, 11500);
                case "wholesale_sell": return rng.Next(4500, 9000);
                case "hire_service": return rng.Next(4000, 7500);
                case "turf_split": return rng.Next(3500, 6000);
                case "protection": return rng.Next(2000, 4500);
                case "barter": return rng.Next(1800, 4000);
                default: return rng.Next(2500, 5000);
            }
        }
    }

    /// <summary>
    /// Phase 4.3 7-Faction Diplomacy Manager.
    /// Manages all 7 factions from factions.json (reputation -100..+100, 5 tiers Hostile/Wary/Neutral/Friendly/Allied,
    /// embargo rules, witness penalties), Domino Matrix spillover, daily OfferGenerator across all 10 deal types
    /// from faction_trade.json, and server-authoritative co-op contract claiming via ServerAuthorityBus.TryClaimLock.
    /// </summary>
    public class FactionDiplomacyManager : MonoBehaviour
    {
        public static FactionDiplomacyManager Instance { get; private set; }

        public const int MinReputation = -100;
        public const int MaxReputation = 100;

        private readonly List<FactionDef> _factions = new List<FactionDef>();
        private readonly Dictionary<string, FactionDef> _factionsById =
            new Dictionary<string, FactionDef>(StringComparer.Ordinal);
        private readonly List<ReputationTierDef> _reputationTiers = new List<ReputationTierDef>();
        private readonly Dictionary<string, Dictionary<string, float>> _dominoMatrix =
            new Dictionary<string, Dictionary<string, float>>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _depotToFactionId =
            new Dictionary<string, string>(StringComparer.Ordinal);

        private readonly List<FactionDealTypeDef> _dealTypes = new List<FactionDealTypeDef>();
        private readonly Dictionary<string, FactionDealTypeDef> _dealTypesById =
            new Dictionary<string, FactionDealTypeDef>(StringComparer.Ordinal);
        private readonly List<FactionOfferDef> _sampleOffers = new List<FactionOfferDef>();

        // Per-client faction states: clientId -> (factionId -> FactionClientState)
        private readonly Dictionary<ulong, Dictionary<string, FactionClientState>> _clientFactionStates =
            new Dictionary<ulong, Dictionary<string, FactionClientState>>();

        // Active & claimed daily offers (shared across co-op session, server-authoritative)
        private readonly List<ActiveFactionOffer> _activeOffers = new List<ActiveFactionOffer>();
        private readonly Dictionary<string, ActiveFactionOffer> _offersById =
            new Dictionary<string, ActiveFactionOffer>(StringComparer.Ordinal);
        private readonly HashSet<string> _claimedOfferIds = new HashSet<string>(StringComparer.Ordinal);

        private bool _isInitialized;
        private int _lastOfferDay = -1;

        public FactionEmbargoRules EmbargoRules { get; private set; } = new FactionEmbargoRules();
        public FactionDailyOfferConfig DailyOfferConfig { get; private set; } = new FactionDailyOfferConfig();
        public FactionOfferGenerator OfferGenerator { get; private set; }

        public IReadOnlyList<FactionDef> AllFactions => _factions;
        public IReadOnlyList<ReputationTierDef> ReputationTiers => _reputationTiers;
        public IReadOnlyList<FactionDealTypeDef> AllDealTypes => _dealTypes;
        public IReadOnlyList<FactionOfferDef> SampleOffers => _sampleOffers;
        public IReadOnlyList<ActiveFactionOffer> ActiveOffers => _activeOffers;

        // Events
        public event Action<ulong, string, int, FactionReputationTier> OnReputationChanged;
        public event Action<ReputationChangeResult> OnDominoSpilloverApplied;
        public event Action<ulong, string, bool> OnEmbargoStatusChanged;
        public event Action<IReadOnlyList<ActiveFactionOffer>> OnDailyOffersGenerated;
        public event Action<ulong, ActiveFactionOffer> OnFactionOfferAccepted;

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
                if (_activeOffers.Count == 0)
                {
                    GenerateDailyOffers(WorldClock.Instance.CurrentDay);
                }
            }
            else if (_activeOffers.Count == 0)
            {
                GenerateDailyOffers(1);
            }
        }

        public void EnsureInitialized()
        {
            if (_isInitialized) return;
            _isInitialized = true;

            OfferGenerator = new FactionOfferGenerator(this);
            LoadFactionsConfig();
            LoadFactionTradeConfig();
        }

        // =========================================================================
        // 1. REPUTATION, TIERS, EMBARGO & WITNESS PENALTIES
        // =========================================================================

        public FactionClientState GetOrCreateFactionState(ulong clientId, string factionId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(factionId)) return null;

            if (!_clientFactionStates.TryGetValue(clientId, out var map))
            {
                map = new Dictionary<string, FactionClientState>(StringComparer.Ordinal);
                _clientFactionStates[clientId] = map;
            }

            if (!map.TryGetValue(factionId, out var state))
            {
                int startingRep = _factionsById.TryGetValue(factionId, out var def) ? def.startingRep : 0;
                startingRep = Mathf.Clamp(startingRep, MinReputation, MaxReputation);
                state = new FactionClientState
                {
                    factionId = factionId,
                    reputation = startingRep,
                    tier = GetReputationTier(startingRep),
                    embargoActive = startingRep <= EmbargoRules.triggerRepThreshold
                };
                map[factionId] = state;

                SyncBusReputation(clientId, factionId, startingRep);
            }

            return state;
        }

        public int GetReputation(ulong clientId, string factionId)
        {
            var state = GetOrCreateFactionState(clientId, factionId);
            return state != null ? state.reputation : 0;
        }

        public FactionReputationTier GetReputationTier(ulong clientId, string factionId)
        {
            return GetReputationTier(GetReputation(clientId, factionId));
        }

        public FactionReputationTier GetReputationTier(int reputation)
        {
            int clamped = Mathf.Clamp(reputation, MinReputation, MaxReputation);
            if (clamped <= -50) return FactionReputationTier.Hostile;
            if (clamped <= -10) return FactionReputationTier.Wary;
            if (clamped <= 19) return FactionReputationTier.Neutral;
            if (clamped <= 59) return FactionReputationTier.Friendly;
            return FactionReputationTier.Allied;
        }

        public float GetPriceMultiplier(ulong clientId, string factionId)
        {
            EnsureInitialized();
            int rep = GetReputation(clientId, factionId);
            for (int i = 0; i < _reputationTiers.Count; i++)
            {
                var t = _reputationTiers[i];
                if (rep >= t.minRep && rep <= t.maxRep)
                    return t.priceMultiplier;
            }

            switch (GetReputationTier(rep))
            {
                case FactionReputationTier.Hostile: return 1.6f;
                case FactionReputationTier.Wary: return 1.25f;
                case FactionReputationTier.Friendly: return 0.9f;
                case FactionReputationTier.Allied: return 0.78f;
                default: return 1.0f;
            }
        }

        public bool IsEmbargoActive(ulong clientId, string factionId)
        {
            var state = GetOrCreateFactionState(clientId, factionId);
            return state != null && state.embargoActive;
        }

        public bool CanAccessFactionDepot(ulong clientId, string depotId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(depotId)) return true;
            if (!_depotToFactionId.TryGetValue(depotId, out var ownerFactionId))
                return true;

            if (EmbargoRules.blocksFactionDepots && IsEmbargoActive(clientId, ownerFactionId))
                return false;

            return true;
        }

        public bool TryLiftEmbargoWithBribe(ulong clientId, string factionId, bool chargeCost = true)
        {
            EnsureInitialized();
            var state = GetOrCreateFactionState(clientId, factionId);
            if (state == null || !state.embargoActive)
                return false;

            if (chargeCost && ServerAuthorityBus.Instance != null)
            {
                if (!ServerAuthorityBus.Instance.TrySpendAnyCash(clientId, EmbargoRules.diplomaticBribeBaseCost))
                    return false;
            }

            state.embargoActive = false;
            int currentDay = WorldClock.Instance != null ? WorldClock.Instance.CurrentDay : 1;
            state.embargoLiftCooldownUntilDay = currentDay + EmbargoRules.cooldownDaysAfterLift;
            if (state.reputation < EmbargoRules.liftRepThreshold)
            {
                SetDirectReputation(clientId, factionId, EmbargoRules.liftRepThreshold);
            }

            OnEmbargoStatusChanged?.Invoke(clientId, factionId, false);
            return true;
        }

        public ReputationChangeResult ApplyWitnessPenalty(
            ulong clientId,
            string factionId,
            int witnessCount = 1,
            int penaltyPerWitness = -8)
        {
            EnsureInitialized();
            int clampedWitnesses = Mathf.Max(1, witnessCount);
            int totalPenalty = -Mathf.Abs(penaltyPerWitness) * clampedWitnesses;

            var state = GetOrCreateFactionState(clientId, factionId);
            if (state != null)
            {
                state.witnessPenaltiesRecorded += clampedWitnesses;
            }

            var result = ApplyReputationChange(clientId, factionId, totalPenalty);

            // Heat spillover amplified when faction embargo is active
            if (ServerAuthorityBus.Instance != null)
            {
                float baseHeat = 5f * clampedWitnesses;
                float mult = IsEmbargoActive(clientId, factionId) ? EmbargoRules.heatSpilloverMultiplier : 1f;
                ServerAuthorityBus.Instance.AddHeat(clientId, baseHeat * mult);
            }

            return result;
        }

        // =========================================================================
        // 2. DOMINO MATRIX REPUTATION SPILLOVER
        // =========================================================================

        /// <summary>
        /// Applies a reputation delta to the target faction AND automatically propagates spillover
        /// to rival/allied factions strictly according to factions.json dominoMatrix.
        /// </summary>
        public ReputationChangeResult ApplyReputationChange(ulong clientId, string factionId, int delta)
        {
            EnsureInitialized();
            var result = new ReputationChangeResult
            {
                clientId = clientId,
                primaryFactionId = factionId,
                primaryDelta = delta
            };

            if (string.IsNullOrEmpty(factionId) || !_factionsById.ContainsKey(factionId))
                return result;

            var primaryState = ApplyDirectDelta(clientId, factionId, delta);
            result.newPrimaryReputation = primaryState.reputation;
            result.newPrimaryTier = primaryState.tier;

            if (delta != 0 && _dominoMatrix.TryGetValue(factionId, out var spilloverMap))
            {
                foreach (var kv in spilloverMap)
                {
                    string affectedFactionId = kv.Key;
                    float coeff = kv.Value;
                    if (string.Equals(affectedFactionId, factionId, StringComparison.Ordinal))
                        continue;
                    if (!_factionsById.ContainsKey(affectedFactionId))
                        continue;

                    int spilloverDelta = (int)Math.Round(delta * (double)coeff, MidpointRounding.AwayFromZero);
                    if (spilloverDelta == 0)
                        continue;

                    ApplyDirectDelta(clientId, affectedFactionId, spilloverDelta);
                    result.spilloverDeltas[affectedFactionId] = spilloverDelta;
                }
            }

            OnDominoSpilloverApplied?.Invoke(result);
            return result;
        }

        public float GetDominoCoefficient(string sourceFactionId, string targetFactionId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(sourceFactionId) || string.IsNullOrEmpty(targetFactionId))
                return 0f;
            if (_dominoMatrix.TryGetValue(sourceFactionId, out var row) && row.TryGetValue(targetFactionId, out float coeff))
                return coeff;
            return 0f;
        }

        private FactionClientState ApplyDirectDelta(ulong clientId, string factionId, int delta)
        {
            var state = GetOrCreateFactionState(clientId, factionId);
            int targetRep = Mathf.Clamp(state.reputation + delta, MinReputation, MaxReputation);
            return SetDirectReputation(clientId, factionId, targetRep);
        }

        private FactionClientState SetDirectReputation(ulong clientId, string factionId, int targetRep)
        {
            var state = GetOrCreateFactionState(clientId, factionId);
            int clamped = Mathf.Clamp(targetRep, MinReputation, MaxReputation);
            state.reputation = clamped;
            state.tier = GetReputationTier(clamped);

            SyncBusReputation(clientId, factionId, clamped);
            EvaluateEmbargoTransition(clientId, state);

            OnReputationChanged?.Invoke(clientId, factionId, state.reputation, state.tier);
            return state;
        }

        private void EvaluateEmbargoTransition(ulong clientId, FactionClientState state)
        {
            int currentDay = WorldClock.Instance != null ? WorldClock.Instance.CurrentDay : 1;
            bool wasEmbargoed = state.embargoActive;

            if (!wasEmbargoed && state.reputation <= EmbargoRules.triggerRepThreshold && currentDay >= state.embargoLiftCooldownUntilDay)
            {
                state.embargoActive = true;
                OnEmbargoStatusChanged?.Invoke(clientId, state.factionId, true);

                if (NotificationService.Instance != null)
                {
                    NotificationService.Instance.PushNotification(
                        "ch_factions",
                        $"faction_embargo_{state.factionId}",
                        "Faction Embargo Active",
                        $"{state.factionId} has imposed a trade & depot embargo.",
                        NotificationPriority.High,
                        requiresSignal: false,
                        targetAppId: "app_factions");
                }
            }
            else if (wasEmbargoed && state.reputation >= EmbargoRules.liftRepThreshold)
            {
                state.embargoActive = false;
                state.embargoLiftCooldownUntilDay = currentDay + EmbargoRules.cooldownDaysAfterLift;
                OnEmbargoStatusChanged?.Invoke(clientId, state.factionId, false);
            }
        }

        private static void SyncBusReputation(ulong clientId, string factionId, int exactRep)
        {
            if (ServerAuthorityBus.Instance == null) return;
            var pState = ServerAuthorityBus.Instance.GetOrCreatePlayerState(clientId);
            int currentBusRep = pState.GetFactionRep(factionId);
            int diff = exactRep - currentBusRep;
            if (diff != 0)
            {
                ServerAuthorityBus.Instance.ModifyFactionRep(clientId, factionId, diff);
            }
        }

        // =========================================================================
        // 3. DAILY OFFER GENERATOR & SERVER-AUTHORITATIVE CO-OP CONTRACT CLAIM
        // =========================================================================

        public IReadOnlyList<ActiveFactionOffer> GenerateDailyOffers(int currentDay, ulong referenceClientId = 0UL, int? seed = null)
        {
            EnsureInitialized();
            _lastOfferDay = currentDay;

            double nowHours = WorldClock.Instance != null ? WorldClock.Instance.TotalGameHours : (currentDay - 1) * 24.0;
            var fresh = OfferGenerator.GenerateDailyOffers(currentDay, referenceClientId, nowHours, seed);

            _activeOffers.Clear();
            _offersById.Clear();
            for (int i = 0; i < fresh.Count; i++)
            {
                var offer = fresh[i];
                _activeOffers.Add(offer);
                _offersById[offer.offerId] = offer;
            }

            OnDailyOffersGenerated?.Invoke(_activeOffers);
            return _activeOffers;
        }

        public void RegisterOffer(ActiveFactionOffer offer)
        {
            EnsureInitialized();
            if (offer == null || string.IsNullOrEmpty(offer.offerId)) return;

            if (_offersById.TryGetValue(offer.offerId, out var existing))
            {
                _activeOffers.Remove(existing);
            }

            _offersById[offer.offerId] = offer;
            _activeOffers.Add(offer);
        }

        public ActiveFactionOffer GetOffer(string offerId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(offerId)) return null;
            return _offersById.TryGetValue(offerId, out var offer) ? offer : null;
        }

        /// <summary>
        /// Server-authoritative co-op contract claim.
        /// Uses ServerAuthorityBus.TryClaimLock($"faction_offer:{offerId}", clientId) so if 2 clients call
        /// TryAcceptFactionOffer on the same tick, ONLY 1 succeeds and assets are NEVER duplicated.
        /// </summary>
        public bool TryAcceptFactionOffer(ulong clientId, string offerId)
        {
            return TryAcceptFactionOffer(clientId, offerId, out _);
        }

        public bool TryAcceptFactionOffer(ulong clientId, string offerId, out ActiveFactionOffer acceptedOffer)
        {
            EnsureInitialized();
            acceptedOffer = null;

            if (string.IsNullOrEmpty(offerId))
                return false;

            if (!_offersById.TryGetValue(offerId, out var offer) || offer == null)
                return false;

            if (offer.isClaimed || _claimedOfferIds.Contains(offerId))
                return false;

            // Embargo check: only diplomatic_bribe is allowed under embargo
            if (EmbargoRules.blocksFactionTrade &&
                IsEmbargoActive(clientId, offer.factionId) &&
                !string.Equals(offer.dealType, "diplomatic_bribe", StringComparison.Ordinal))
            {
                return false;
            }

            // Server-authoritative anti-dupe lock
            string lockKey = $"faction_offer:{offerId}";
            if (ServerAuthorityBus.Instance != null)
            {
                if (!ServerAuthorityBus.Instance.IsAuthorityServer)
                    return false;

                if (!ServerAuthorityBus.Instance.TryClaimLock(lockKey, clientId))
                    return false;
            }

            // Re-check claim state inside lock
            if (offer.isClaimed || !_claimedOfferIds.Add(offerId))
                return false;

            offer.isClaimed = true;
            offer.claimedByClientId = clientId;
            acceptedOffer = offer;

            // Apply reputation gain (with Domino Matrix spillover!)
            if (offer.repDelta != 0)
            {
                ApplyReputationChange(clientId, offer.factionId, offer.repDelta);
            }

            // Apply deal-type specific reward/payout once (never duplicated)
            ApplyOfferDealEffects(clientId, offer);

            if (NotificationService.Instance != null)
            {
                NotificationService.Instance.PushNotification(
                    "ch_factions",
                    $"faction_offer_{offer.offerId}",
                    "Faction Contract Accepted",
                    $"Claimed {offer.dealType} contract with {offer.factionId} (${offer.cashValue:0}).",
                    NotificationPriority.Normal,
                    requiresSignal: false,
                    targetAppId: "app_factions");
            }

            OnFactionOfferAccepted?.Invoke(clientId, offer);
            return true;
        }

        private void ApplyOfferDealEffects(ulong clientId, ActiveFactionOffer offer)
        {
            if (ServerAuthorityBus.Instance == null || offer == null)
                return;

            switch (offer.dealType)
            {
                case "wholesale_sell":
                case "recurring_contract":
                case "district_monopoly":
                case "turf_split":
                    ServerAuthorityBus.Instance.AddCash(clientId, 0f, offer.cashValue);
                    break;
                case "diplomatic_bribe":
                    TryLiftEmbargoWithBribe(clientId, offer.factionId, chargeCost: false);
                    break;
                case "buy_formula":
                    ServerAuthorityBus.Instance.GrantUnlock(clientId, $"formula_{offer.factionId}_{offer.templateId}");
                    break;
                default:
                    // buy, barter, protection, hire_service: handled via contract fulfillment/payout
                    break;
            }
        }

        public bool MeetsMinTier(FactionReputationTier currentTier, string minTierId)
        {
            if (string.IsNullOrEmpty(minTierId)) return true;
            var required = ParseTier(minTierId);
            return (int)currentTier >= (int)required;
        }

        public int GetMinRepForTierId(string tierId)
        {
            switch (ParseTier(tierId))
            {
                case FactionReputationTier.Hostile: return -100;
                case FactionReputationTier.Wary: return -49;
                case FactionReputationTier.Neutral: return -9;
                case FactionReputationTier.Friendly: return 20;
                case FactionReputationTier.Allied: return 60;
                default: return -100;
            }
        }

        private static FactionReputationTier ParseTier(string tierId)
        {
            if (string.IsNullOrEmpty(tierId)) return FactionReputationTier.Hostile;
            switch (tierId.Trim().ToLowerInvariant())
            {
                case "hostile": return FactionReputationTier.Hostile;
                case "wary": return FactionReputationTier.Wary;
                case "neutral": return FactionReputationTier.Neutral;
                case "friendly": return FactionReputationTier.Friendly;
                case "allied": return FactionReputationTier.Allied;
                default: return FactionReputationTier.Neutral;
            }
        }

        // =========================================================================
        // CLOCK & DATA LOADING
        // =========================================================================

        private void HandleDayChanged(int newDay)
        {
            if (newDay != _lastOfferDay)
            {
                ulong localId = ServerAuthorityBus.Instance != null ? ServerAuthorityBus.Instance.LocalClientId : 0UL;
                GenerateDailyOffers(newDay, localId);
            }
        }

        private void LoadFactionsConfig()
        {
            _factions.Clear();
            _factionsById.Clear();
            _reputationTiers.Clear();
            _dominoMatrix.Clear();
            _depotToFactionId.Clear();

            string json = ReadDataJson("factions.json");
            var root = !string.IsNullOrEmpty(json) ? SimpleJson.DeserializeObject(json) : null;

            if (root != null)
            {
                if (root.TryGetValue("reputationTiers", out var tiersObj) && tiersObj is List<object> tiersList)
                {
                    for (int i = 0; i < tiersList.Count; i++)
                    {
                        if (!(tiersList[i] is Dictionary<string, object> td)) continue;
                        _reputationTiers.Add(new ReputationTierDef
                        {
                            id = SimpleJson.GetString(td, "id"),
                            nameKey = SimpleJson.GetString(td, "nameKey"),
                            minRep = SimpleJson.GetInt(td, "minRep", -100),
                            maxRep = SimpleJson.GetInt(td, "maxRep", 100),
                            priceMultiplier = SimpleJson.GetFloat(td, "priceMultiplier", 1f),
                            embargoActive = SimpleJson.GetBool(td, "embargoActive", false)
                        });
                    }
                }

                if (root.TryGetValue("embargoRules", out var embObj) && embObj is Dictionary<string, object> embDict)
                {
                    EmbargoRules = new FactionEmbargoRules
                    {
                        triggerRepThreshold = SimpleJson.GetInt(embDict, "triggerRepThreshold", -50),
                        liftRepThreshold = SimpleJson.GetInt(embDict, "liftRepThreshold", -25),
                        blocksFactionTrade = SimpleJson.GetBool(embDict, "blocksFactionTrade", true),
                        blocksFactionDepots = SimpleJson.GetBool(embDict, "blocksFactionDepots", true),
                        depotAmbushChance = SimpleJson.GetFloat(embDict, "depotAmbushChance", 0.35f),
                        heatSpilloverMultiplier = SimpleJson.GetFloat(embDict, "heatSpilloverMultiplier", 1.4f),
                        diplomaticBribeBaseCost = SimpleJson.GetFloat(embDict, "diplomaticBribeBaseCost", 15000f),
                        cooldownDaysAfterLift = SimpleJson.GetInt(embDict, "cooldownDaysAfterLift", 3)
                    };
                }

                if (root.TryGetValue("factions", out var facObj) && facObj is List<object> facList)
                {
                    for (int i = 0; i < facList.Count; i++)
                    {
                        if (!(facList[i] is Dictionary<string, object> fd)) continue;
                        var faction = new FactionDef
                        {
                            id = SimpleJson.GetString(fd, "id"),
                            nameKey = SimpleJson.GetString(fd, "nameKey"),
                            descKey = SimpleJson.GetString(fd, "descKey"),
                            bossNpcId = SimpleJson.GetString(fd, "bossNpcId"),
                            bossPersonality = SimpleJson.GetString(fd, "bossPersonality"),
                            hqDistrictId = SimpleJson.GetString(fd, "hqDistrictId"),
                            hqBuildingModelId = SimpleJson.GetString(fd, "hqBuildingModelId"),
                            crestIconId = SimpleJson.GetString(fd, "crestIconId"),
                            uiThemeId = SimpleJson.GetString(fd, "uiThemeId"),
                            startingRep = SimpleJson.GetInt(fd, "startingRep", 0),
                            specialty = SimpleJson.GetString(fd, "specialty"),
                            controlledDepots = new List<string>()
                        };

                        if (fd.TryGetValue("controlledDepots", out var depObj) && depObj is List<object> depList)
                        {
                            for (int d = 0; d < depList.Count; d++)
                            {
                                string depId = depList[d]?.ToString();
                                if (!string.IsNullOrEmpty(depId))
                                {
                                    faction.controlledDepots.Add(depId);
                                    _depotToFactionId[depId] = faction.id;
                                }
                            }
                        }

                        if (!string.IsNullOrEmpty(faction.id))
                        {
                            _factions.Add(faction);
                            _factionsById[faction.id] = faction;
                        }
                    }
                }

                if (root.TryGetValue("dominoMatrix", out var domObj) && domObj is Dictionary<string, object> domDict)
                {
                    foreach (var srcKv in domDict)
                    {
                        if (!(srcKv.Value is Dictionary<string, object> rowDict)) continue;
                        var row = new Dictionary<string, float>(StringComparer.Ordinal);
                        foreach (var dstKv in rowDict)
                        {
                            row[dstKv.Key] = SimpleJson.GetFloat(rowDict, dstKv.Key, 0f);
                        }
                        _dominoMatrix[srcKv.Key] = row;
                    }
                }
            }

            if (_factions.Count == 0)
            {
                SeedFallbackFactions();
            }

            if (_reputationTiers.Count == 0)
            {
                SeedFallbackTiers();
            }

            if (_dominoMatrix.Count == 0)
            {
                SeedFallbackDominoMatrix();
            }
        }

        private void LoadFactionTradeConfig()
        {
            _dealTypes.Clear();
            _dealTypesById.Clear();
            _sampleOffers.Clear();

            string json = ReadDataJson("faction_trade.json");
            var root = !string.IsNullOrEmpty(json) ? SimpleJson.DeserializeObject(json) : null;

            if (root != null)
            {
                if (root.TryGetValue("dailyOfferGenerator", out var genObj) && genObj is Dictionary<string, object> genDict)
                {
                    DailyOfferConfig = new FactionDailyOfferConfig
                    {
                        minOffersPerDay = SimpleJson.GetInt(genDict, "minOffersPerDay", 0),
                        maxOffersPerDay = SimpleJson.GetInt(genDict, "maxOffersPerDay", 3),
                        refreshHour = SimpleJson.GetInt(genDict, "refreshHour", 6),
                        offerExpiryHours = SimpleJson.GetFloat(genDict, "offerExpiryHours", 24f),
                        bonusOfferAtFriendly = SimpleJson.GetInt(genDict, "bonusOfferAtFriendly", 1),
                        bonusOfferAtAllied = SimpleJson.GetInt(genDict, "bonusOfferAtAllied", 1)
                    };
                }

                if (root.TryGetValue("dealTypes", out var dtObj) && dtObj is List<object> dtList)
                {
                    for (int i = 0; i < dtList.Count; i++)
                    {
                        if (!(dtList[i] is Dictionary<string, object> d)) continue;
                        var dealType = new FactionDealTypeDef
                        {
                            id = SimpleJson.GetString(d, "id"),
                            nameKey = SimpleJson.GetString(d, "nameKey"),
                            descKey = SimpleJson.GetString(d, "descKey"),
                            minRepTier = SimpleJson.GetString(d, "minRepTier", "neutral"),
                            repGainOnComplete = SimpleJson.GetInt(d, "repGainOnComplete", 3)
                        };

                        if (!string.IsNullOrEmpty(dealType.id))
                        {
                            _dealTypes.Add(dealType);
                            _dealTypesById[dealType.id] = dealType;
                        }
                    }
                }

                if (root.TryGetValue("sampleOffers", out var soObj) && soObj is List<object> soList)
                {
                    for (int i = 0; i < soList.Count; i++)
                    {
                        if (!(soList[i] is Dictionary<string, object> o)) continue;
                        var offer = new FactionOfferDef
                        {
                            id = SimpleJson.GetString(o, "id"),
                            factionId = SimpleJson.GetString(o, "factionId"),
                            dealType = SimpleJson.GetString(o, "dealType"),
                            nameKey = SimpleJson.GetString(o, "nameKey"),
                            descKey = SimpleJson.GetString(o, "descKey"),
                            minRep = SimpleJson.GetInt(o, "minRep", 0),
                            cashValue = SimpleJson.GetFloat(o, "cashValue", 1000f),
                            repDelta = SimpleJson.GetInt(o, "repDelta", 3),
                            durationHours = SimpleJson.GetFloat(o, "durationHours", 24f)
                        };

                        if (!string.IsNullOrEmpty(offer.id))
                            _sampleOffers.Add(offer);
                    }
                }
            }

            if (_dealTypes.Count == 0)
            {
                SeedFallbackDealTypes();
            }
        }

        private void SeedFallbackFactions()
        {
            var defaults = new[]
            {
                new FactionDef { id = "italian_mafia", bossNpcId = "npc_boss_mafia", startingRep = 0, controlledDepots = new List<string> { "depot_old_town_04", "depot_old_town_05" } },
                new FactionDef { id = "mexico_cartel", bossNpcId = "npc_boss_cartel", startingRep = -5, controlledDepots = new List<string> { "depot_highway_04", "depot_rail_yard_01" } },
                new FactionDef { id = "street_gang", bossNpcId = "npc_boss_street", startingRep = 5, controlledDepots = new List<string> { "depot_res_north_03", "depot_ind_east_02" } },
                new FactionDef { id = "corporate_syndicate", bossNpcId = "npc_boss_corp", startingRep = 0, controlledDepots = new List<string> { "depot_downtown_04", "depot_suburbs_04" } },
                new FactionDef { id = "dock_pirates", bossNpcId = "npc_boss_dock", startingRep = 0, controlledDepots = new List<string> { "depot_docks_01", "depot_docks_04" } },
                new FactionDef { id = "corrupt_police", bossNpcId = "npc_boss_cop", startingRep = -10, controlledDepots = new List<string> { "depot_downtown_01", "depot_chinatown_04" } },
                new FactionDef { id = "alchemist_guild", bossNpcId = "npc_boss_syndicate", startingRep = 0, controlledDepots = new List<string> { "depot_sewers_03", "depot_sewers_04" } }
            };

            for (int i = 0; i < defaults.Length; i++)
            {
                _factions.Add(defaults[i]);
                _factionsById[defaults[i].id] = defaults[i];
                for (int d = 0; d < defaults[i].controlledDepots.Count; d++)
                    _depotToFactionId[defaults[i].controlledDepots[d]] = defaults[i].id;
            }
        }

        private void SeedFallbackTiers()
        {
            _reputationTiers.Add(new ReputationTierDef { id = "hostile", minRep = -100, maxRep = -50, priceMultiplier = 1.6f, embargoActive = true });
            _reputationTiers.Add(new ReputationTierDef { id = "wary", minRep = -49, maxRep = -10, priceMultiplier = 1.25f, embargoActive = false });
            _reputationTiers.Add(new ReputationTierDef { id = "neutral", minRep = -9, maxRep = 19, priceMultiplier = 1.0f, embargoActive = false });
            _reputationTiers.Add(new ReputationTierDef { id = "friendly", minRep = 20, maxRep = 59, priceMultiplier = 0.9f, embargoActive = false });
            _reputationTiers.Add(new ReputationTierDef { id = "allied", minRep = 60, maxRep = 100, priceMultiplier = 0.78f, embargoActive = false });
        }

        private void SeedFallbackDominoMatrix()
        {
            _dominoMatrix["italian_mafia"] = new Dictionary<string, float>(StringComparer.Ordinal)
            {
                { "mexico_cartel", -0.35f }, { "street_gang", -0.25f }, { "corporate_syndicate", 0.20f },
                { "dock_pirates", 0.15f }, { "corrupt_police", 0.25f }, { "alchemist_guild", -0.10f }
            };
            _dominoMatrix["mexico_cartel"] = new Dictionary<string, float>(StringComparer.Ordinal)
            {
                { "italian_mafia", -0.35f }, { "street_gang", 0.20f }, { "corporate_syndicate", -0.25f },
                { "dock_pirates", 0.10f }, { "corrupt_police", -0.30f }, { "alchemist_guild", 0.25f }
            };
            _dominoMatrix["street_gang"] = new Dictionary<string, float>(StringComparer.Ordinal)
            {
                { "italian_mafia", -0.25f }, { "mexico_cartel", 0.20f }, { "corporate_syndicate", -0.30f },
                { "dock_pirates", 0.10f }, { "corrupt_police", -0.40f }, { "alchemist_guild", 0.15f }
            };
            _dominoMatrix["corporate_syndicate"] = new Dictionary<string, float>(StringComparer.Ordinal)
            {
                { "italian_mafia", 0.20f }, { "mexico_cartel", -0.25f }, { "street_gang", -0.30f },
                { "dock_pirates", -0.15f }, { "corrupt_police", 0.35f }, { "alchemist_guild", 0.10f }
            };
            _dominoMatrix["dock_pirates"] = new Dictionary<string, float>(StringComparer.Ordinal)
            {
                { "italian_mafia", 0.15f }, { "mexico_cartel", 0.10f }, { "street_gang", 0.10f },
                { "corporate_syndicate", -0.15f }, { "corrupt_police", -0.25f }, { "alchemist_guild", 0.20f }
            };
            _dominoMatrix["corrupt_police"] = new Dictionary<string, float>(StringComparer.Ordinal)
            {
                { "italian_mafia", 0.25f }, { "mexico_cartel", -0.30f }, { "street_gang", -0.40f },
                { "corporate_syndicate", 0.35f }, { "dock_pirates", -0.25f }, { "alchemist_guild", -0.20f }
            };
            _dominoMatrix["alchemist_guild"] = new Dictionary<string, float>(StringComparer.Ordinal)
            {
                { "italian_mafia", -0.10f }, { "mexico_cartel", 0.25f }, { "street_gang", 0.15f },
                { "corporate_syndicate", 0.10f }, { "dock_pirates", 0.20f }, { "corrupt_police", -0.20f }
            };
        }

        private void SeedFallbackDealTypes()
        {
            var types = new[]
            {
                new FactionDealTypeDef { id = "buy", minRepTier = "wary", repGainOnComplete = 3 },
                new FactionDealTypeDef { id = "wholesale_sell", minRepTier = "neutral", repGainOnComplete = 5 },
                new FactionDealTypeDef { id = "barter", minRepTier = "neutral", repGainOnComplete = 4 },
                new FactionDealTypeDef { id = "recurring_contract", minRepTier = "friendly", repGainOnComplete = 8 },
                new FactionDealTypeDef { id = "district_monopoly", minRepTier = "allied", repGainOnComplete = 12 },
                new FactionDealTypeDef { id = "turf_split", minRepTier = "friendly", repGainOnComplete = 7 },
                new FactionDealTypeDef { id = "protection", minRepTier = "neutral", repGainOnComplete = 4 },
                new FactionDealTypeDef { id = "buy_formula", minRepTier = "friendly", repGainOnComplete = 6 },
                new FactionDealTypeDef { id = "hire_service", minRepTier = "neutral", repGainOnComplete = 3 },
                new FactionDealTypeDef { id = "diplomatic_bribe", minRepTier = "hostile", repGainOnComplete = 15 }
            };

            for (int i = 0; i < types.Length; i++)
            {
                _dealTypes.Add(types[i]);
                _dealTypesById[types[i].id] = types[i];
            }
        }

        private static string ReadDataJson(string fileName)
        {
            return ScheduleIDataLocator.ReadDataText(fileName);
        }
    }
}
