using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScheduleI.V5.Minigames
{
    // =========================================================================
    // #19 NightMarketRingToss (mg_night_market_ring_toss)
    // =========================================================================
    public sealed class NightMarketRingTossSession : MinigameSessionBase
    {
        public const string Id = "mg_night_market_ring_toss";
        public const string VenueId = "bridge_night_market";

        public int ThrowsPerRound { get; } = 5;
        public int ThrowsTaken { get; private set; }
        public int RingHits { get; private set; }
        public int TotalPoints { get; private set; }
        public List<string> EarnedRewards { get; } = new List<string>();

        private readonly float _targetYawDeg;
        private readonly float _targetPower01;

        public NightMarketRingTossSession(int difficulty = 2, float targetYawDeg = 0f, float targetPower01 = 0.65f)
            : base(Id, difficulty)
        {
            _targetYawDeg = Mathf.Clamp(targetYawDeg, -25f, 25f);
            _targetPower01 = Mathf.Clamp(targetPower01, 0.25f, 0.90f);
        }

        public static bool IsNightMarketOpen(int hour)
        {
            int h = ((hour % 24) + 24) % 24;
            return h >= 18 || h <= 4;
        }

        /// <summary>
        /// Simulates a physics arc ring throw against the target peg.
        /// </summary>
        public bool ThrowRing(float aimYawDeg, float power01, float windFactor = 0f)
        {
            if (!IsActive || IsComplete) return false;
            ThrowsTaken++;

            float effectiveYaw = aimYawDeg + windFactor * 4f;
            float yawErr = Mathf.Abs(effectiveYaw - _targetYawDeg);
            float powerErr = Mathf.Abs(Mathf.Clamp01(power01) - _targetPower01);

            float toleranceYaw = Mathf.Lerp(9f, 4.5f, Mathf.InverseLerp(1f, 5f, Difficulty));
            float tolerancePower = Mathf.Lerp(0.16f, 0.08f, Mathf.InverseLerp(1f, 5f, Difficulty));

            bool hit = yawErr <= toleranceYaw && powerErr <= tolerancePower;
            if (hit)
            {
                RingHits++;
                bool bullseye = yawErr <= toleranceYaw * 0.4f && powerErr <= tolerancePower * 0.4f;
                TotalPoints += bullseye ? 30 : 20;
            }

            QualityScore = Mathf.Clamp01((float)RingHits / ThrowsPerRound);

            if (ThrowsTaken >= ThrowsPerRound)
            {
                EvaluateRewards();
                bool perfect = RingHits == ThrowsPerRound;
                CompleteSession(RingHits > 0, perfect ? 1f : QualityScore, perfect);
            }
            return hit;
        }

        private void EvaluateRewards()
        {
            EarnedRewards.Clear();
            if (RingHits >= 1) EarnedRewards.Add("apartment_decor_tickets");
            if (RingHits >= 3) EarnedRewards.Add("npc_gift_plushie");
            if (RingHits >= 4) EarnedRewards.Add("trust_boost_trinket");
        }

        protected override MinigameReward BuildReward(float clampedQuality)
        {
            var r = base.BuildReward(clampedQuality);
            r.bonusItems.AddRange(EarnedRewards);
            r.trustDelta = RingHits >= 4 ? 5 : (RingHits >= 2 ? 2 : 0);
            return r;
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["venue"] = VenueId;
            metadata["ringHits"] = RingHits.ToString();
            metadata["totalPoints"] = TotalPoints.ToString();
        }
    }

    // =========================================================================
    // #20 PubDartsAndPool (mg_pub_darts_pool)
    // =========================================================================
    public enum PubGameMode
    {
        Darts301 = 0,
        EightBallPool = 1
    }

    public sealed class PubDartsAndPoolSession : MinigameSessionBase
    {
        public const string Id = "mg_pub_darts_pool";

        public PubGameMode Mode { get; }
        public float WagerPot { get; }

        // Darts 301 state
        public int DartsScoreRemaining { get; private set; } = 301;
        public int DartsThrown { get; private set; }
        public float ReticleSwayOffset { get; private set; }

        // 8-Ball Pool state
        public int GroupBallsPocketed { get; private set; }
        public bool EightBallPocketed { get; private set; }
        public int Fouls { get; private set; }

        public PubDartsAndPoolSession(PubGameMode mode, float wagerPot = 100f, int difficulty = 3)
            : base(Id, difficulty)
        {
            Mode = mode;
            WagerPot = Mathf.Max(0f, wagerPot);
        }

        public override void Tick(float deltaTime)
        {
            base.Tick(deltaTime);
            if (!IsActive || IsComplete || deltaTime <= 0f) return;

            float swayAmp = 0.08f + Difficulty * 0.025f;
            ReticleSwayOffset = Mathf.Sin(ElapsedSeconds * (2.2f + Difficulty * 0.25f)) * swayAmp;
        }

        public int ThrowDart(int targetSegment, int multiplier = 1)
        {
            if (!IsActive || IsComplete || Mode != PubGameMode.Darts301) return 0;

            DartsThrown++;
            int seg = Mathf.Clamp(targetSegment, 0, 25);
            int mult = seg == 25 ? Mathf.Clamp(multiplier, 1, 2) : Mathf.Clamp(multiplier, 1, 3);
            int points = seg * mult;

            int next = DartsScoreRemaining - points;
            if (next < 0)
            {
                // Bust
                points = 0;
            }
            else
            {
                DartsScoreRemaining = next;
            }

            QualityScore = Mathf.Clamp01(1f - DartsScoreRemaining / 301f);

            if (DartsScoreRemaining == 0)
            {
                bool perfect = DartsThrown <= 9;
                CompleteSession(true, perfect ? 1f : Mathf.Clamp01(1f - (DartsThrown - 9) * 0.03f), perfect);
            }
            return points;
        }

        public bool TakePoolShot(float aimAccuracy01, float cuePower01, bool targetEightBall = false)
        {
            if (!IsActive || IsComplete || Mode != PubGameMode.EightBallPool) return false;

            float acc = Mathf.Clamp01(aimAccuracy01);
            float power = Mathf.Clamp01(cuePower01);
            bool scratchFoul = power > 0.96f && acc < 0.35f;
            if (scratchFoul)
            {
                Fouls++;
                if (targetEightBall)
                {
                    CompleteSession(false, 0.2f, false);
                }
                return false;
            }

            float threshold = Mathf.Lerp(0.45f, 0.72f, Mathf.InverseLerp(2f, 7f, Difficulty));
            bool pocketed = acc >= threshold && power >= 0.25f;

            if (pocketed)
            {
                if (targetEightBall)
                {
                    if (GroupBallsPocketed >= 7)
                    {
                        EightBallPocketed = true;
                        CompleteSession(true, Fouls == 0 ? 1f : 0.85f, Fouls == 0);
                    }
                    else
                    {
                        // Early 8-ball loss
                        CompleteSession(false, 0.15f, false);
                    }
                }
                else
                {
                    GroupBallsPocketed = Mathf.Min(7, GroupBallsPocketed + 1);
                    QualityScore = Mathf.Clamp01(GroupBallsPocketed / 8f);
                }
            }

            return pocketed;
        }

        protected override MinigameReward BuildReward(float clampedQuality)
        {
            var r = base.BuildReward(clampedQuality);
            if (IsSuccess)
            {
                r.cleanCash = WagerPot;
                r.heatDelta = -5f;
                r.unlockedTags.Add("black_market_rumor");
            }
            return r;
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["mode"] = Mode.ToString();
            metadata["dartsRemaining"] = DartsScoreRemaining.ToString();
            metadata["groupBallsPocketed"] = GroupBallsPocketed.ToString();
            metadata["wagerPot"] = WagerPot.ToString("F0");
        }
    }

    // =========================================================================
    // #21 UndergroundPokerDiceCoop (mg_underground_poker_dice) 4-8 players
    // =========================================================================
    public enum UndergroundTableMode
    {
        TexasHoldemUnderground = 0,
        LiarsDice = 1
    }

    public enum TableWagerType
    {
        Cash = 0,
        IntelDossier = 1,
        SecretDepotLocation = 2
    }

    [Serializable]
    public sealed class TableSeatState
    {
        public ulong playerId;
        public string displayName;
        public float cashCommitted;
        public string intelWagerId = string.Empty;
        public int handRankScore;
        public bool isFolded;
        public int diceCount = 5;
        public int[] diceValues = new int[5];
    }

    public sealed class UndergroundPokerDiceCoopSession : MinigameSessionBase
    {
        public const string Id = "mg_underground_poker_dice";
        public const int MinPlayers = 2;
        public const int MaxPlayersCoop = 8;

        public UndergroundTableMode Mode { get; }
        public TableWagerType WagerType { get; }
        public float TotalCashPot { get; private set; }
        public List<string> WageredIntelItems { get; } = new List<string>();
        public ulong WinnerPlayerId { get; private set; }
        public int CurrentBidQuantity { get; private set; }
        public int CurrentBidFace { get; private set; }
        public ulong LastBidderPlayerId { get; private set; }

        public IReadOnlyList<TableSeatState> Seats => _seats;

        private readonly List<TableSeatState> _seats = new List<TableSeatState>();
        private readonly System.Random _rng;

        public UndergroundPokerDiceCoopSession(UndergroundTableMode mode, TableWagerType wagerType = TableWagerType.Cash, int difficulty = 5, int? seed = null)
            : base(Id, difficulty)
        {
            Mode = mode;
            WagerType = wagerType;
            _rng = seed.HasValue ? new System.Random(seed.Value) : new System.Random();
        }

        public bool AddPlayer(ulong playerId, string displayName)
        {
            if (!IsActive || IsComplete || _seats.Count >= MaxPlayersCoop) return false;
            if (FindSeat(playerId) != null) return false;

            var seat = new TableSeatState
            {
                playerId = playerId,
                displayName = string.IsNullOrEmpty(displayName) ? $"Player_{playerId}" : displayName,
                handRankScore = _rng.Next(100, 1000)
            };
            for (int i = 0; i < seat.diceValues.Length; i++)
            {
                seat.diceValues[i] = _rng.Next(1, 7);
            }
            _seats.Add(seat);
            return true;
        }

        public bool PlaceCashWager(ulong playerId, float amount)
        {
            if (!IsActive || IsComplete || amount <= 0f) return false;
            var seat = FindSeat(playerId);
            if (seat == null || seat.isFolded) return false;

            seat.cashCommitted += amount;
            TotalCashPot += amount;
            return true;
        }

        public bool PlaceIntelWager(ulong playerId, string intelId)
        {
            if (!IsActive || IsComplete || string.IsNullOrEmpty(intelId)) return false;
            var seat = FindSeat(playerId);
            if (seat == null || seat.isFolded) return false;

            seat.intelWagerId = intelId;
            if (!WageredIntelItems.Contains(intelId))
            {
                WageredIntelItems.Add(intelId);
            }
            return true;
        }

        public bool FoldPlayer(ulong playerId)
        {
            if (!IsActive || IsComplete) return false;
            var seat = FindSeat(playerId);
            if (seat == null || seat.isFolded) return false;

            seat.isFolded = true;
            CheckSingleSurvivor();
            return true;
        }

        public bool MakeDiceBid(ulong playerId, int quantity, int faceValue)
        {
            if (!IsActive || IsComplete || Mode != UndergroundTableMode.LiarsDice) return false;
            var seat = FindSeat(playerId);
            if (seat == null || seat.isFolded) return false;
            if (faceValue < 1 || faceValue > 6 || quantity < 1) return false;

            bool higher = quantity > CurrentBidQuantity || (quantity == CurrentBidQuantity && faceValue > CurrentBidFace);
            if (!higher) return false;

            CurrentBidQuantity = quantity;
            CurrentBidFace = faceValue;
            LastBidderPlayerId = playerId;
            return true;
        }

        public bool CallLiar(ulong callerPlayerId, ulong localPlayerId = 0UL)
        {
            if (!IsActive || IsComplete || Mode != UndergroundTableMode.LiarsDice || CurrentBidQuantity <= 0) return false;
            if (FindSeat(callerPlayerId) == null) return false;

            int actualCount = 0;
            for (int i = 0; i < _seats.Count; i++)
            {
                if (_seats[i].isFolded) continue;
                for (int d = 0; d < _seats[i].diceCount; d++)
                {
                    if (_seats[i].diceValues[d] == CurrentBidFace) actualCount++;
                }
            }

            bool bidWasTrue = actualCount >= CurrentBidQuantity;
            WinnerPlayerId = bidWasTrue ? LastBidderPlayerId : callerPlayerId;
            bool localWon = WinnerPlayerId == localPlayerId;
            CompleteSession(localWon, localWon ? 0.92f : 0.25f, localWon && _seats.Count >= 4);
            return !bidWasTrue;
        }

        public ulong ResolveShowdown(ulong localPlayerId = 0UL)
        {
            if (IsComplete) return WinnerPlayerId;
            if (_seats.Count < MinPlayers)
            {
                CompleteSession(false, 0f, false);
                return 0UL;
            }

            TableSeatState best = null;
            for (int i = 0; i < _seats.Count; i++)
            {
                var s = _seats[i];
                if (s.isFolded) continue;
                if (best == null || s.handRankScore > best.handRankScore)
                {
                    best = s;
                }
            }

            WinnerPlayerId = best != null ? best.playerId : 0UL;
            bool localWon = WinnerPlayerId == localPlayerId;
            float quality = localWon ? Mathf.Clamp01(0.75f + (_seats.Count / (float)MaxPlayersCoop) * 0.25f) : 0.2f;
            CompleteSession(localWon, quality, localWon && _seats.Count >= 6);
            return WinnerPlayerId;
        }

        public void SetPlayerHandScore(ulong playerId, int handRankScore)
        {
            var seat = FindSeat(playerId);
            if (seat != null) seat.handRankScore = handRankScore;
        }

        private void CheckSingleSurvivor()
        {
            TableSeatState survivor = null;
            int activeCount = 0;
            for (int i = 0; i < _seats.Count; i++)
            {
                if (!_seats[i].isFolded)
                {
                    survivor = _seats[i];
                    activeCount++;
                }
            }
            if (activeCount == 1 && survivor != null)
            {
                WinnerPlayerId = survivor.playerId;
                CompleteSession(true, 0.85f, false);
            }
        }

        private TableSeatState FindSeat(ulong playerId)
        {
            for (int i = 0; i < _seats.Count; i++)
            {
                if (_seats[i].playerId == playerId) return _seats[i];
            }
            return null;
        }

        protected override MinigameReward BuildReward(float clampedQuality)
        {
            var r = base.BuildReward(clampedQuality);
            if (IsSuccess)
            {
                r.dirtyCash = TotalCashPot;
                r.unlockedTags.AddRange(WageredIntelItems);
            }
            return r;
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["mode"] = Mode.ToString();
            metadata["wagerType"] = WagerType.ToString();
            metadata["playerCount"] = _seats.Count.ToString();
            metadata["winnerPlayerId"] = WinnerPlayerId.ToString();
            metadata["totalCashPot"] = TotalCashPot.ToString("F0");
        }
    }

    // =========================================================================
    // #22 HomeCookingAndStreetRace (mg_cooking_and_street_race)
    // =========================================================================
    public enum LifeRaceMode
    {
        HomeCooking = 0,
        StreetRace = 1
    }

    public sealed class HomeCookingAndStreetRaceSession : MinigameSessionBase
    {
        public const string Id = "mg_cooking_and_street_race";

        public LifeRaceMode Mode { get; }

        // Cooking constants & state
        public float HeatGreenMin { get; } = 0.45f;
        public float HeatGreenMax { get; } = 0.72f;
        public int TossPromptsRequired { get; } = 3;
        public float BuffBonusOnPerfect { get; } = 0.20f;
        public float CookDurationSeconds { get; } = 15f;

        public string FoodRecipeId { get; }
        public float PanHeat { get; private set; } = 0.55f;
        public float BurnerLevel { get; private set; } = 0.55f;
        public int SuccessfulTosses { get; private set; }
        public bool IsTossPromptActive { get; private set; }
        public float FoodBuffBonus { get; private set; }

        // Street race constants & state
        public int CheckpointCount { get; } = 12;
        public string VehicleCategory { get; }
        public int CheckpointsPassed { get; private set; }
        public float RaceTimeSeconds { get; private set; }
        public float TargetGoldTimeSeconds { get; } = 60f;
        public float CleanCashPrize { get; private set; }
        public int FameBonusEarned { get; private set; }

        private float _greenHeatSeconds;

        private static readonly string[] AllowedVehicles = { "skateboard", "scooter", "motorcycle" };

        public HomeCookingAndStreetRaceSession(LifeRaceMode mode, string recipeOrVehicle = "skateboard", int difficulty = 3)
            : base(Id, difficulty)
        {
            Mode = mode;
            if (mode == LifeRaceMode.HomeCooking)
            {
                FoodRecipeId = string.IsNullOrEmpty(recipeOrVehicle) ? "food_street_noodles" : recipeOrVehicle;
                VehicleCategory = string.Empty;
            }
            else
            {
                FoodRecipeId = string.Empty;
                VehicleCategory = string.IsNullOrEmpty(recipeOrVehicle) ? "skateboard" : recipeOrVehicle;
            }
        }

        public static bool IsVehicleAllowed(string vehicleCategory)
        {
            if (string.IsNullOrEmpty(vehicleCategory)) return false;
            for (int i = 0; i < AllowedVehicles.Length; i++)
            {
                if (string.Equals(AllowedVehicles[i], vehicleCategory, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public void SetBurnerLevel(float level01)
        {
            if (!IsActive || IsComplete || Mode != LifeRaceMode.HomeCooking) return;
            BurnerLevel = Mathf.Clamp01(level01);
        }

        public void TriggerTossPrompt()
        {
            if (!IsActive || IsComplete || Mode != LifeRaceMode.HomeCooking) return;
            IsTossPromptActive = true;
        }

        public bool PerformPanToss()
        {
            if (!IsActive || IsComplete || Mode != LifeRaceMode.HomeCooking) return false;
            if (!IsTossPromptActive) return false;

            IsTossPromptActive = false;
            SuccessfulTosses = Mathf.Min(TossPromptsRequired, SuccessfulTosses + 1);
            return true;
        }

        public bool PassCheckpoint(int checkpointIndex, float splitSeconds)
        {
            if (!IsActive || IsComplete || Mode != LifeRaceMode.StreetRace) return false;
            if (!IsVehicleAllowed(VehicleCategory)) return false;
            if (checkpointIndex != CheckpointsPassed) return false;

            CheckpointsPassed++;
            if (splitSeconds > 0f) RaceTimeSeconds += splitSeconds;
            QualityScore = Mathf.Clamp01((float)CheckpointsPassed / CheckpointCount);

            if (CheckpointsPassed >= CheckpointCount)
            {
                float timeScore = Mathf.Clamp01(TargetGoldTimeSeconds / Mathf.Max(10f, RaceTimeSeconds));
                bool perfect = RaceTimeSeconds <= TargetGoldTimeSeconds;
                CleanCashPrize = Mathf.Round(Mathf.Lerp(150f, 600f, timeScore));
                FameBonusEarned = perfect ? 15 : Mathf.RoundToInt(Mathf.Lerp(4f, 12f, timeScore));
                CompleteSession(true, perfect ? 1f : timeScore, perfect);
            }
            return true;
        }

        public override void Tick(float deltaTime)
        {
            base.Tick(deltaTime);
            if (!IsActive || IsComplete || deltaTime <= 0f) return;

            if (Mode == LifeRaceMode.HomeCooking)
            {
                PanHeat = Mathf.MoveTowards(PanHeat, BurnerLevel, deltaTime * 0.45f);
                if (PanHeat >= HeatGreenMin && PanHeat <= HeatGreenMax)
                {
                    _greenHeatSeconds += deltaTime;
                }

                float heatRatio = Mathf.Clamp01(_greenHeatSeconds / CookDurationSeconds);
                float tossRatio = (float)SuccessfulTosses / TossPromptsRequired;
                QualityScore = Mathf.Clamp01(heatRatio * 0.65f + tossRatio * 0.35f);

                if (ElapsedSeconds >= CookDurationSeconds)
                {
                    bool perfect = heatRatio >= 0.80f && SuccessfulTosses >= TossPromptsRequired;
                    FoodBuffBonus = perfect ? BuffBonusOnPerfect : Mathf.Lerp(0f, 0.12f, QualityScore);
                    CompleteSession(heatRatio >= 0.35f, perfect ? 1f : QualityScore, perfect);
                }
            }
            else
            {
                RaceTimeSeconds += deltaTime;
            }
        }

        protected override MinigameReward BuildReward(float clampedQuality)
        {
            var r = base.BuildReward(clampedQuality);
            if (Mode == LifeRaceMode.HomeCooking && IsSuccess)
            {
                r.bonusItems.Add(FoodRecipeId);
            }
            else if (Mode == LifeRaceMode.StreetRace && IsSuccess)
            {
                r.cleanCash = CleanCashPrize;
                r.factionRepDelta = FameBonusEarned;
            }
            return r;
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["mode"] = Mode.ToString();
            if (Mode == LifeRaceMode.HomeCooking)
            {
                metadata["foodRecipeId"] = FoodRecipeId;
                metadata["successfulTosses"] = SuccessfulTosses.ToString();
                metadata["foodBuffBonus"] = FoodBuffBonus.ToString("F2");
            }
            else
            {
                metadata["vehicleCategory"] = VehicleCategory;
                metadata["checkpointsPassed"] = CheckpointsPassed.ToString();
                metadata["raceTimeSeconds"] = RaceTimeSeconds.ToString("F2");
                metadata["fameBonus"] = FameBonusEarned.ToString();
            }
        }
    }
}
