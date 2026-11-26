using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScheduleI.V5.Minigames
{
    // =========================================================================
    // #11 StreetHaggleSession (mg_street_haggle)
    // =========================================================================
    public enum StreetHaggleAction
    {
        OfferFreeSample = 0,
        PitchBrandQuality = 1,
        PushHighPrice = 2,
        CloseFairDeal = 3
    }

    public sealed class StreetHaggleSession : MinigameSessionBase
    {
        public const string Id = "mg_street_haggle";

        public int MaxTurns { get; } = 3;
        public float MaxPriceMarkupPercent { get; } = 35f;
        public int DoorSlamTrustPenalty { get; } = -8;

        public string CustomerNpcId { get; }
        public float BasePrice { get; }
        public float ProductQuality01 { get; }
        public int CurrentTurn { get; private set; }
        public float CustomerPatience { get; private set; } = 100f;
        public float CurrentMarkupPercent { get; private set; }
        public float FinalSalePrice { get; private set; }
        public bool FreeSampleOffered { get; private set; }
        public bool DoorSlammedAngry { get; private set; }
        public int TrustDelta { get; private set; }

        public StreetHaggleSession(string customerNpcId, float basePrice, float productQuality01 = 0.7f, float initialPatience = 100f, int difficulty = 2)
            : base(Id, difficulty)
        {
            CustomerNpcId = customerNpcId ?? string.Empty;
            BasePrice = Mathf.Max(1f, basePrice);
            ProductQuality01 = Mathf.Clamp01(productQuality01);
            CustomerPatience = Mathf.Clamp(initialPatience, 10f, 100f);
            FinalSalePrice = BasePrice;
        }

        public bool ExecuteTurn(StreetHaggleAction action)
        {
            if (!IsActive || IsComplete) return false;

            CurrentTurn++;
            float difficultyDrain = Difficulty * 3.5f;

            switch (action)
            {
                case StreetHaggleAction.OfferFreeSample:
                    FreeSampleOffered = true;
                    CustomerPatience = Mathf.Clamp(CustomerPatience + 25f, 0f, 100f);
                    CurrentMarkupPercent = Mathf.Clamp(CurrentMarkupPercent + 10f + ProductQuality01 * 8f, 0f, MaxPriceMarkupPercent);
                    TrustDelta += 2;
                    break;

                case StreetHaggleAction.PitchBrandQuality:
                    float pitchGain = 8f + ProductQuality01 * 12f;
                    CurrentMarkupPercent = Mathf.Clamp(CurrentMarkupPercent + pitchGain, 0f, MaxPriceMarkupPercent);
                    CustomerPatience = Mathf.Max(0f, CustomerPatience - (12f + difficultyDrain));
                    break;

                case StreetHaggleAction.PushHighPrice:
                    CurrentMarkupPercent = Mathf.Clamp(CurrentMarkupPercent + 16f, 0f, MaxPriceMarkupPercent);
                    float angerHit = 32f + difficultyDrain * 1.4f - (FreeSampleOffered ? 8f : 0f);
                    CustomerPatience = Mathf.Max(0f, CustomerPatience - angerHit);
                    break;

                case StreetHaggleAction.CloseFairDeal:
                    FinalSalePrice = BasePrice * (1f + CurrentMarkupPercent / 100f);
                    TrustDelta += 3;
                    float closeQuality = Mathf.Clamp01(0.45f + (CurrentMarkupPercent / MaxPriceMarkupPercent) * 0.55f);
                    CompleteSession(true, closeQuality, CurrentMarkupPercent >= 30f);
                    return true;
            }

            if (CustomerPatience <= 0f)
            {
                DoorSlammedAngry = true;
                FinalSalePrice = 0f;
                TrustDelta = DoorSlamTrustPenalty;
                CompleteSession(false, 0f, false);
                return false;
            }

            QualityScore = Mathf.Clamp01(0.35f + (CurrentMarkupPercent / MaxPriceMarkupPercent) * 0.65f);

            if (CurrentTurn >= MaxTurns)
            {
                FinalSalePrice = BasePrice * (1f + CurrentMarkupPercent / 100f);
                TrustDelta += 1;
                CompleteSession(true, QualityScore, CurrentMarkupPercent >= 30f);
            }

            return true;
        }

        protected override MinigameReward BuildReward(float clampedQuality)
        {
            var r = base.BuildReward(clampedQuality);
            r.dirtyCash = IsSuccess ? FinalSalePrice : 0f;
            r.trustDelta = TrustDelta;
            r.summary = DoorSlammedAngry ? "Customer slammed door in anger" : $"Sold for {FinalSalePrice:F0}";
            return r;
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["customerNpcId"] = CustomerNpcId;
            metadata["doorSlammedAngry"] = DoorSlammedAngry.ToString();
            metadata["markupPercent"] = CurrentMarkupPercent.ToString("F1");
            metadata["finalSalePrice"] = FinalSalePrice.ToString("F1");
        }
    }

    // =========================================================================
    // #12 SyndicatePokerFaceSession (mg_syndicate_poker_face)
    // =========================================================================
    public enum SyndicateTacticCard
    {
        CleverConcession = 0,
        DropIntel = 1,
        ColdPriceSqueeze = 2,
        AppealToHonor = 3,
        WagerTurf = 4
    }

    [Serializable]
    public struct BossTraitProfile
    {
        public float pride;   // 0..100
        public float greed;   // 0..100
        public float caution; // 0..100

        public BossTraitProfile(float pride, float greed, float caution)
        {
            this.pride = Mathf.Clamp(pride, 0f, 100f);
            this.greed = Mathf.Clamp(greed, 0f, 100f);
            this.caution = Mathf.Clamp(caution, 0f, 100f);
        }
    }

    public sealed class SyndicatePokerFaceSession : MinigameSessionBase
    {
        public const string Id = "mg_syndicate_poker_face";

        public int MaxRounds { get; } = 4;
        public float MinWinDiscountPercent { get; } = 20f;
        public float MaxWinDiscountPercent { get; } = 35f;

        public string FactionId { get; }
        public BossTraitProfile BossTraits { get; }
        public int CurrentRound { get; private set; }
        public float LeverageScore { get; private set; } = 50f;
        public float BossSuspicion { get; private set; }
        public float DiscountPercentEarned { get; private set; }
        public bool TurfWon { get; private set; }
        public bool FactionWarReversed { get; private set; }

        private readonly HashSet<SyndicateTacticCard> _usedCards = new HashSet<SyndicateTacticCard>();

        public SyndicatePokerFaceSession(string factionId, BossTraitProfile bossTraits, int difficulty = 6)
            : base(Id, difficulty)
        {
            FactionId = factionId ?? string.Empty;
            BossTraits = bossTraits;
        }

        public bool PlayTacticCard(SyndicateTacticCard card)
        {
            if (!IsActive || IsComplete) return false;
            if (!_usedCards.Add(card)) return false;

            CurrentRound++;
            float pride01 = BossTraits.pride / 100f;
            float greed01 = BossTraits.greed / 100f;
            float caution01 = BossTraits.caution / 100f;

            float deltaLeverage;
            float deltaSuspicion;

            switch (card)
            {
                case SyndicateTacticCard.CleverConcession:
                    deltaLeverage = 14f + greed01 * 18f - caution01 * 4f;
                    deltaSuspicion = 6f;
                    break;

                case SyndicateTacticCard.DropIntel:
                    deltaLeverage = 12f + caution01 * 22f;
                    deltaSuspicion = 10f;
                    break;

                case SyndicateTacticCard.ColdPriceSqueeze:
                    deltaLeverage = 18f + greed01 * 14f - pride01 * 18f;
                    deltaSuspicion = 16f + pride01 * 12f;
                    break;

                case SyndicateTacticCard.AppealToHonor:
                    deltaLeverage = 10f + pride01 * 24f - greed01 * 6f;
                    deltaSuspicion = 4f;
                    break;

                case SyndicateTacticCard.WagerTurf:
                    deltaLeverage = 20f + (pride01 + greed01) * 10f - caution01 * 16f;
                    deltaSuspicion = 22f + caution01 * 10f;
                    if (LeverageScore + deltaLeverage >= 75f)
                    {
                        TurfWon = true;
                        FactionWarReversed = true;
                    }
                    break;

                default:
                    deltaLeverage = 0f;
                    deltaSuspicion = 0f;
                    break;
            }

            LeverageScore = Mathf.Clamp(LeverageScore + deltaLeverage, 0f, 100f);
            BossSuspicion = Mathf.Clamp(BossSuspicion + deltaSuspicion, 0f, 100f);
            QualityScore = Mathf.Clamp01(LeverageScore / 100f);

            if (BossSuspicion >= 100f)
            {
                DiscountPercentEarned = 0f;
                TurfWon = false;
                FactionWarReversed = false;
                CompleteSession(false, 0.1f, false);
                return false;
            }

            if (CurrentRound >= MaxRounds || LeverageScore >= 95f)
            {
                bool won = LeverageScore >= 65f;
                if (won)
                {
                    float t = Mathf.InverseLerp(65f, 100f, LeverageScore);
                    DiscountPercentEarned = Mathf.Lerp(MinWinDiscountPercent, MaxWinDiscountPercent, t);
                }
                else
                {
                    DiscountPercentEarned = 0f;
                    TurfWon = false;
                    FactionWarReversed = false;
                }
                CompleteSession(won, QualityScore, won && LeverageScore >= 92f);
            }

            return true;
        }

        protected override MinigameReward BuildReward(float clampedQuality)
        {
            var r = base.BuildReward(clampedQuality);
            r.factionRepDelta = IsSuccess ? (TurfWon ? 15 : 8) : -10;
            if (TurfWon) r.unlockedTags.Add("syndicate_turf_won");
            r.summary = IsSuccess
                ? $"Negotiation won: {DiscountPercentEarned:F0}% discount"
                : "Boss walked away";
            return r;
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["factionId"] = FactionId;
            metadata["discountPercent"] = DiscountPercentEarned.ToString("F1");
            metadata["turfWon"] = TurfWon.ToString();
            metadata["factionWarReversed"] = FactionWarReversed.ToString();
        }
    }

    // =========================================================================
    // #13 LedgerAuditSession (mg_ledger_audit)
    // =========================================================================
    [Serializable]
    public sealed class FrontLedgerSlot
    {
        public string categoryId;
        public float revenueCap;
        public float allocatedAmount;
        public bool IsOverCap => allocatedAmount > revenueCap;
    }

    public sealed class LedgerAuditSession : MinigameSessionBase
    {
        public const string Id = "mg_ledger_audit";

        public float AuditRiskRedline { get; } = 0.75f;
        public float OverCapacityAuditSpike { get; } = 0.28f;
        public float FailFinePercent { get; } = 0.25f;
        public int FailEvidenceGain { get; } = 15;

        public float DirtyCashToLaunder { get; }
        public float TotalAllocated { get; private set; }
        public float AuditRisk { get; private set; }
        public float LaunderedCleanCash { get; private set; }
        public float FineAssessed { get; private set; }
        public int EvidenceGained { get; private set; }
        public IReadOnlyList<FrontLedgerSlot> FrontSlots => _slots;

        private readonly List<FrontLedgerSlot> _slots = new List<FrontLedgerSlot>();

        public LedgerAuditSession(float dirtyCashToLaunder, float capPerFront = 2000f, int difficulty = 5)
            : base(Id, difficulty)
        {
            DirtyCashToLaunder = Mathf.Max(100f, dirtyCashToLaunder);
            float scaledCap = Mathf.Max(250f, capPerFront * (1.15f - Difficulty * 0.04f));
            string[] categories =
            {
                "dining_receipts",
                "laundry_tickets",
                "garage_invoices",
                "event_catering",
                "consulting_fees"
            };

            for (int i = 0; i < categories.Length; i++)
            {
                _slots.Add(new FrontLedgerSlot
                {
                    categoryId = categories[i],
                    revenueCap = scaledCap * (0.85f + i * 0.1f),
                    allocatedAmount = 0f
                });
            }
        }

        public bool AllocateDirtyCash(string categoryId, float amount)
        {
            if (!IsActive || IsComplete || amount < 0f) return false;
            FrontLedgerSlot slot = FindSlot(categoryId);
            if (slot == null) return false;

            float otherTotal = TotalAllocated - slot.allocatedAmount;
            float clamped = Mathf.Min(amount, Mathf.Max(0f, DirtyCashToLaunder - otherTotal));
            slot.allocatedAmount = clamped;

            RecalculateLedgerMetrics();
            return true;
        }

        public MinigameSessionResult SubmitLedger()
        {
            if (!IsComplete)
            {
                RecalculateLedgerMetrics();
                bool failedAudit = AuditRisk > AuditRiskRedline;
                if (failedAudit)
                {
                    LaunderedCleanCash = 0f;
                    FineAssessed = TotalAllocated * FailFinePercent;
                    EvidenceGained = FailEvidenceGain;
                    CompleteSession(false, 0.15f, false);
                }
                else
                {
                    LaunderedCleanCash = TotalAllocated;
                    FineAssessed = 0f;
                    EvidenceGained = 0;
                    float coverage = Mathf.Clamp01(TotalAllocated / DirtyCashToLaunder);
                    float safetyBonus = Mathf.Clamp01(1f - AuditRisk / AuditRiskRedline);
                    float q = Mathf.Clamp01(coverage * 0.75f + safetyBonus * 0.25f);
                    CompleteSession(TotalAllocated > 0f, q, coverage >= 0.99f && AuditRisk <= 0.45f);
                }
            }
            return BuildResult();
        }

        private void RecalculateLedgerMetrics()
        {
            float sum = 0f;
            float risk = 0.05f;
            for (int i = 0; i < _slots.Count; i++)
            {
                var s = _slots[i];
                sum += s.allocatedAmount;
                float util = s.revenueCap > 0.01f ? s.allocatedAmount / s.revenueCap : 1f;
                if (util > 1f)
                {
                    risk += OverCapacityAuditSpike + (util - 1f) * 0.35f;
                }
                else if (util > 0.85f)
                {
                    risk += (util - 0.85f) * 0.5f;
                }
            }

            TotalAllocated = sum;
            AuditRisk = Mathf.Clamp01(risk);
            float coverage = Mathf.Clamp01(TotalAllocated / DirtyCashToLaunder);
            QualityScore = AuditRisk > AuditRiskRedline ? 0.1f : Mathf.Clamp01(coverage * (1f - AuditRisk * 0.4f));
        }

        private FrontLedgerSlot FindSlot(string categoryId)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                if (string.Equals(_slots[i].categoryId, categoryId, StringComparison.OrdinalIgnoreCase))
                {
                    return _slots[i];
                }
            }
            return null;
        }

        protected override MinigameReward BuildReward(float clampedQuality)
        {
            var r = base.BuildReward(clampedQuality);
            r.cleanCash = IsSuccess ? LaunderedCleanCash : -FineAssessed;
            r.heatDelta = IsSuccess ? 0f : EvidenceGained;
            return r;
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["auditRisk"] = AuditRisk.ToString("F2");
            metadata["launderedCleanCash"] = LaunderedCleanCash.ToString("F0");
            metadata["fineAssessed"] = FineAssessed.ToString("F0");
            metadata["evidenceGained"] = EvidenceGained.ToString();
        }
    }

    // =========================================================================
    // #14 LockpickAndSafeSession (mg_lockpick_and_safe)
    // =========================================================================
    public enum LockSafeMode
    {
        Lockpick = 0,
        SafeDial = 1
    }

    public sealed class LockpickAndSafeSession : MinigameSessionBase
    {
        public const string Id = "mg_lockpick_and_safe";

        public LockSafeMode Mode { get; }
        public float PickBreakStressLimit { get; } = 1.0f;
        public int DialMaxNumber { get; } = 60;
        public int AcousticClickTolerance { get; } = 2;

        // Lockpick mode state
        public float SweetSpotCenterDegrees { get; }
        public float SweetSpotWidthDegrees { get; }
        public float PickAngleDegrees { get; private set; } = 90f;
        public float TensionProgress { get; private set; }
        public float PickStress { get; private set; }
        public bool PickBroken { get; private set; }

        // Safe dial mode state
        public int CurrentDialNumber { get; private set; }
        public int ConfirmedNumbersCount { get; private set; }
        public bool IsAcousticClickAudible { get; private set; }

        private readonly int[] _safeCombination;

        public LockpickAndSafeSession(LockSafeMode mode, int difficulty = 4, float sweetSpotCenterDeg = 72f, int[] safeCombination = null)
            : base(Id, difficulty)
        {
            Mode = mode;
            SweetSpotCenterDegrees = Mathf.Clamp(sweetSpotCenterDeg, 15f, 165f);
            SweetSpotWidthDegrees = Mathf.Lerp(22f, 8f, Mathf.InverseLerp(2f, 9f, Difficulty));

            if (safeCombination != null && safeCombination.Length == 3)
            {
                _safeCombination = new[]
                {
                    Mathf.Clamp(safeCombination[0], 0, DialMaxNumber),
                    Mathf.Clamp(safeCombination[1], 0, DialMaxNumber),
                    Mathf.Clamp(safeCombination[2], 0, DialMaxNumber)
                };
            }
            else
            {
                _safeCombination = new[] { 14, 42, 27 };
            }
        }

        public void SetPickAngle(float degrees)
        {
            if (!IsActive || IsComplete || Mode != LockSafeMode.Lockpick) return;
            PickAngleDegrees = Mathf.Clamp(degrees, 0f, 180f);
        }

        /// <summary>
        /// Applies tension (A/D key held) while pick is at PickAngleDegrees.
        /// </summary>
        public void ApplyTension(float deltaTime)
        {
            if (!IsActive || IsComplete || Mode != LockSafeMode.Lockpick || deltaTime <= 0f) return;

            float error = Mathf.Abs(PickAngleDegrees - SweetSpotCenterDegrees);
            if (error <= SweetSpotWidthDegrees * 0.5f)
            {
                TensionProgress = Mathf.Clamp01(TensionProgress + deltaTime * 0.85f);
                PickStress = Mathf.Max(0f, PickStress - deltaTime * 0.25f);
                QualityScore = Mathf.Clamp01(TensionProgress * (1f - PickStress * 0.35f));

                if (TensionProgress >= 1f)
                {
                    CompleteSession(true, Mathf.Clamp01(1f - PickStress * 0.4f), PickStress <= 0.1f);
                }
            }
            else
            {
                float stressRate = Mathf.Lerp(0.35f, 1.15f, Mathf.Clamp01(error / 45f));
                PickStress = Mathf.Clamp01(PickStress + deltaTime * stressRate);
                if (PickStress >= PickBreakStressLimit)
                {
                    PickBroken = true;
                    CompleteSession(false, 0f, false);
                }
            }
        }

        public bool RotateDial(int dialNumber)
        {
            if (!IsActive || IsComplete || Mode != LockSafeMode.SafeDial) return false;
            CurrentDialNumber = ((dialNumber % (DialMaxNumber + 1)) + (DialMaxNumber + 1)) % (DialMaxNumber + 1);
            int target = _safeCombination[Mathf.Min(ConfirmedNumbersCount, _safeCombination.Length - 1)];
            IsAcousticClickAudible = Mathf.Abs(CurrentDialNumber - target) <= AcousticClickTolerance;
            return IsAcousticClickAudible;
        }

        public bool ConfirmDialNumber()
        {
            if (!IsActive || IsComplete || Mode != LockSafeMode.SafeDial) return false;
            int target = _safeCombination[ConfirmedNumbersCount];
            if (Mathf.Abs(CurrentDialNumber - target) <= AcousticClickTolerance)
            {
                ConfirmedNumbersCount++;
                QualityScore = (float)ConfirmedNumbersCount / _safeCombination.Length;
                if (ConfirmedNumbersCount >= _safeCombination.Length)
                {
                    CompleteSession(true, 1f, true);
                }
                return true;
            }

            // Wrong dial confirmation resets progress
            ConfirmedNumbersCount = 0;
            QualityScore = 0f;
            return false;
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["mode"] = Mode.ToString();
            metadata["pickBroken"] = PickBroken.ToString();
            metadata["confirmedNumbers"] = ConfirmedNumbersCount.ToString();
        }
    }

    // =========================================================================
    // #15 HotwireAndSerialScrubSession (mg_hotwire_serial_scrub)
    // =========================================================================
    public enum HotwireScrubMode
    {
        Hotwire = 0,
        SerialScrub = 1
    }

    public sealed class HotwireAndSerialScrubSession : MinigameSessionBase
    {
        public const string Id = "mg_hotwire_serial_scrub";

        public HotwireScrubMode Mode { get; }
        public int WirePairsCount { get; } = 3;
        public float AlarmCountdownSeconds { get; } = 18.0f;
        public float MetalHeatRedline { get; } = 0.85f;
        public int ScrubPassesRequired { get; } = 4;
        public float OverheatDurabilityPenalty { get; } = 0.20f;

        // Hotwire state
        public float AlarmTimeRemaining { get; private set; }
        public int MatchedWirePairs { get; private set; }
        public bool AlarmTriggered { get; private set; }

        // Serial scrub state
        public bool IsHot { get; private set; } = true;
        public float GrinderHeat { get; private set; }
        public int CompletedScrubPasses { get; private set; }
        public float CurrentPassProgress { get; private set; }
        public int OverheatCount { get; private set; }
        public float ItemDurability { get; private set; } = 1f;

        private readonly int[] _wireMapping;
        private readonly bool[] _wireMatched;

        public HotwireAndSerialScrubSession(HotwireScrubMode mode, int difficulty = 4, int[] wireMapping = null)
            : base(Id, difficulty)
        {
            Mode = mode;
            AlarmTimeRemaining = AlarmCountdownSeconds;
            _wireMapping = (wireMapping != null && wireMapping.Length == WirePairsCount)
                ? (int[])wireMapping.Clone()
                : new[] { 2, 0, 1 };
            _wireMatched = new bool[WirePairsCount];
        }

        public override void Tick(float deltaTime)
        {
            base.Tick(deltaTime);
            if (!IsActive || IsComplete || deltaTime <= 0f) return;

            if (Mode == HotwireScrubMode.Hotwire)
            {
                AlarmTimeRemaining = Mathf.Max(0f, AlarmTimeRemaining - deltaTime);
                if (AlarmTimeRemaining <= 0f)
                {
                    AlarmTriggered = true;
                    CompleteSession(false, 0f, false);
                }
            }
        }

        public bool ConnectWirePair(int leftIndex, int rightIndex)
        {
            if (!IsActive || IsComplete || Mode != HotwireScrubMode.Hotwire) return false;
            if (leftIndex < 0 || leftIndex >= WirePairsCount || _wireMatched[leftIndex]) return false;

            if (_wireMapping[leftIndex] == rightIndex)
            {
                _wireMatched[leftIndex] = true;
                MatchedWirePairs++;
                QualityScore = (float)MatchedWirePairs / WirePairsCount;
                if (MatchedWirePairs >= WirePairsCount)
                {
                    float speedScore = Mathf.Clamp01(0.6f + (AlarmTimeRemaining / AlarmCountdownSeconds) * 0.4f);
                    CompleteSession(true, speedScore, AlarmTimeRemaining >= AlarmCountdownSeconds * 0.5f);
                }
                return true;
            }

            // Wrong wire connection costs 3 seconds on alarm
            AlarmTimeRemaining = Mathf.Max(0f, AlarmTimeRemaining - 3f);
            if (AlarmTimeRemaining <= 0f)
            {
                AlarmTriggered = true;
                CompleteSession(false, 0f, false);
            }
            return false;
        }

        /// <summary>
        /// Advances serial-number grinder pass. Keep GrinderHeat below 0.85 to clear IsHot = false cleanly.
        /// </summary>
        public void GrindStep(bool holdingGrinder, float deltaTime)
        {
            if (!IsActive || IsComplete || Mode != HotwireScrubMode.SerialScrub || deltaTime <= 0f) return;

            if (holdingGrinder)
            {
                GrinderHeat = Mathf.Clamp01(GrinderHeat + deltaTime * (0.38f + Difficulty * 0.03f));
                if (GrinderHeat >= MetalHeatRedline)
                {
                    OverheatCount++;
                    ItemDurability = Mathf.Max(0.1f, ItemDurability - OverheatDurabilityPenalty);
                    GrinderHeat = 0.55f;
                    CurrentPassProgress = Mathf.Max(0f, CurrentPassProgress - 0.35f);
                    return;
                }

                CurrentPassProgress += deltaTime * 0.75f;
                if (CurrentPassProgress >= 1f)
                {
                    CurrentPassProgress = 0f;
                    CompletedScrubPasses++;
                    QualityScore = Mathf.Clamp01((float)CompletedScrubPasses / ScrubPassesRequired * ItemDurability);

                    if (CompletedScrubPasses >= ScrubPassesRequired)
                    {
                        IsHot = false;
                        bool perfect = OverheatCount == 0;
                        CompleteSession(true, perfect ? 1f : QualityScore, perfect);
                    }
                }
            }
            else
            {
                GrinderHeat = Mathf.Max(0f, GrinderHeat - deltaTime * 0.45f);
            }
        }

        protected override MinigameReward BuildReward(float clampedQuality)
        {
            var r = base.BuildReward(clampedQuality);
            r.heatDelta = AlarmTriggered ? 10f : 0f;
            if (!IsHot && Mode == HotwireScrubMode.SerialScrub)
            {
                r.unlockedTags.Add("serial_scrubbed_clean");
            }
            return r;
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["mode"] = Mode.ToString();
            metadata["isHot"] = IsHot.ToString();
            metadata["alarmTriggered"] = AlarmTriggered.ToString();
            metadata["overheatCount"] = OverheatCount.ToString();
        }
    }

    // =========================================================================
    // #16 BugSweepSession (mg_bug_sweep)
    // =========================================================================
    public enum BugResolutionChoice
    {
        Unresolved = 0,
        Removed = 1,
        PlantedFalseIntel = 2
    }

    public sealed class BugSweepSession : MinigameSessionBase
    {
        public const string Id = "mg_bug_sweep";

        public float MaxScanRadiusMeters { get; } = 12.0f;
        public float MinBeepHz { get; } = 1.0f;
        public float MaxBeepHz { get; } = 14.0f;
        public float RemovalHoldSeconds { get; } = 2.5f;
        public int FalseIntelPoliceMisdirectHours { get; } = 24;

        public Vector3 BugWorldPosition { get; }
        public float LastDistanceMeters { get; private set; }
        public float CurrentBeepFrequencyHz { get; private set; } = 1.0f;
        public bool IsBugLocated { get; private set; }
        public float RemovalHoldProgress { get; private set; }
        public BugResolutionChoice Resolution { get; private set; } = BugResolutionChoice.Unresolved;

        public BugSweepSession(Vector3 bugWorldPosition, int difficulty = 4)
            : base(Id, difficulty)
        {
            BugWorldPosition = bugWorldPosition;
            LastDistanceMeters = MaxScanRadiusMeters;
        }

        public float UpdateScannerPosition(Vector3 scannerPosition)
        {
            if (!IsActive || IsComplete) return CurrentBeepFrequencyHz;

            LastDistanceMeters = Vector3.Distance(scannerPosition, BugWorldPosition);
            float proximity01 = 1f - Mathf.Clamp01(LastDistanceMeters / MaxScanRadiusMeters);
            CurrentBeepFrequencyHz = Mathf.Lerp(MinBeepHz, MaxBeepHz, proximity01 * proximity01);

            if (LastDistanceMeters <= 1.25f)
            {
                IsBugLocated = true;
            }

            QualityScore = Mathf.Clamp01(proximity01 * 0.6f + (IsBugLocated ? 0.2f : 0f));
            return CurrentBeepFrequencyHz;
        }

        public bool HoldRemoveBug(float deltaTime)
        {
            if (!IsActive || IsComplete || !IsBugLocated || deltaTime <= 0f) return false;
            RemovalHoldProgress = Mathf.Clamp01(RemovalHoldProgress + deltaTime / RemovalHoldSeconds);
            QualityScore = Mathf.Clamp01(0.75f + RemovalHoldProgress * 0.25f);

            if (RemovalHoldProgress >= 1f)
            {
                Resolution = BugResolutionChoice.Removed;
                CompleteSession(true, 1f, true);
                return true;
            }
            return false;
        }

        public bool PlantFalseIntel()
        {
            if (!IsActive || IsComplete || !IsBugLocated) return false;
            Resolution = BugResolutionChoice.PlantedFalseIntel;
            CompleteSession(true, 0.96f, true);
            return true;
        }

        protected override MinigameReward BuildReward(float clampedQuality)
        {
            var r = base.BuildReward(clampedQuality);
            r.heatDelta = Resolution == BugResolutionChoice.PlantedFalseIntel ? -12f : -6f;
            if (Resolution == BugResolutionChoice.PlantedFalseIntel)
            {
                r.unlockedTags.Add("police_misdirected_24h");
            }
            return r;
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["resolution"] = Resolution.ToString();
            metadata["beepHz"] = CurrentBeepFrequencyHz.ToString("F1");
            metadata["misdirectHours"] = Resolution == BugResolutionChoice.PlantedFalseIntel
                ? FalseIntelPoliceMisdirectHours.ToString()
                : "0";
        }
    }

    // =========================================================================
    // #17 CourtroomShowdownSession (mg_courtroom_showdown)
    // =========================================================================
    public enum ProsecutorArgumentType
    {
        PhysicalEvidence = 0,
        WitnessTestimony = 1,
        SearchWarrantClaim = 2
    }

    public enum DefenseOptionType
    {
        RebuttalEvidence = 0,
        ProceduralLoophole = 1,
        AlibiWitness = 2,
        PleaBailBargain = 3
    }

    public sealed class CourtroomShowdownSession : MinigameSessionBase
    {
        public const string Id = "mg_courtroom_showdown";
        public const string LawyerAssistNpcId = "npc_story_lawyer";

        public int TotalRounds { get; } = 3;
        public float FullAcquittalHeatReduction { get; } = 40f;

        public bool HasLawyerMira { get; }
        public float MiraAssistBonus { get; }
        public int CurrentRound { get; private set; }
        public float JuryPersuasion { get; private set; } = 50f;
        public float SentenceReductionPercent { get; private set; }
        public float HeatReduction { get; private set; }
        public bool AssetSeizurePrevented { get; private set; }
        public bool PleaBargainAccepted { get; private set; }

        private readonly ProsecutorArgumentType[] _roundArguments;

        public ProsecutorArgumentType CurrentArgument =>
            _roundArguments[Mathf.Clamp(CurrentRound, 0, _roundArguments.Length - 1)];

        public CourtroomShowdownSession(bool hasLawyerMira = true, float miraTrust01 = 0.75f, int difficulty = 6, ProsecutorArgumentType[] arguments = null)
            : base(Id, difficulty)
        {
            HasLawyerMira = hasLawyerMira;
            MiraAssistBonus = hasLawyerMira ? Mathf.Lerp(8f, 18f, Mathf.Clamp01(miraTrust01)) : 0f;
            _roundArguments = (arguments != null && arguments.Length == TotalRounds)
                ? (ProsecutorArgumentType[])arguments.Clone()
                : new[]
                {
                    ProsecutorArgumentType.PhysicalEvidence,
                    ProsecutorArgumentType.SearchWarrantClaim,
                    ProsecutorArgumentType.WitnessTestimony
                };
        }

        public bool SubmitDefense(DefenseOptionType defense)
        {
            if (!IsActive || IsComplete) return false;

            var prosecutorArg = CurrentArgument;
            CurrentRound++;

            if (defense == DefenseOptionType.PleaBailBargain)
            {
                PleaBargainAccepted = true;
                SentenceReductionPercent = Mathf.Clamp(35f + MiraAssistBonus, 35f, 65f);
                HeatReduction = FullAcquittalHeatReduction * 0.45f;
                AssetSeizurePrevented = HasLawyerMira;
                CompleteSession(true, 0.65f, false);
                return true;
            }

            bool isCounterMatch =
                (prosecutorArg == ProsecutorArgumentType.PhysicalEvidence && defense == DefenseOptionType.RebuttalEvidence) ||
                (prosecutorArg == ProsecutorArgumentType.SearchWarrantClaim && defense == DefenseOptionType.ProceduralLoophole) ||
                (prosecutorArg == ProsecutorArgumentType.WitnessTestimony && defense == DefenseOptionType.AlibiWitness);

            float delta = isCounterMatch
                ? (22f + MiraAssistBonus * 0.6f)
                : (-14f - Difficulty * 1.2f + MiraAssistBonus * 0.25f);

            JuryPersuasion = Mathf.Clamp(JuryPersuasion + delta, 0f, 100f);
            QualityScore = Mathf.Clamp01(JuryPersuasion / 100f);

            if (CurrentRound >= TotalRounds)
            {
                bool acquitted = JuryPersuasion >= 65f;
                SentenceReductionPercent = acquitted
                    ? 100f
                    : Mathf.Clamp(JuryPersuasion * 0.6f, 0f, 55f);
                HeatReduction = acquitted
                    ? FullAcquittalHeatReduction
                    : FullAcquittalHeatReduction * (SentenceReductionPercent / 100f) * 0.5f;
                AssetSeizurePrevented = acquitted;
                CompleteSession(acquitted, QualityScore, acquitted && JuryPersuasion >= 90f);
            }

            return isCounterMatch;
        }

        protected override MinigameReward BuildReward(float clampedQuality)
        {
            var r = base.BuildReward(clampedQuality);
            r.heatDelta = -HeatReduction;
            if (AssetSeizurePrevented)
            {
                r.unlockedTags.Add("asset_seizure_prevented");
            }
            r.summary = IsSuccess
                ? $"Verdict favorable: {SentenceReductionPercent:F0}% sentence reduced, -{HeatReduction:F0} Heat"
                : $"Convicted ({SentenceReductionPercent:F0}% mitigated)";
            return r;
        }

        protected override void PopulateMetadata(Dictionary<string, string> metadata)
        {
            metadata["lawyerNpcId"] = HasLawyerMira ? LawyerAssistNpcId : "none";
            metadata["sentenceReductionPercent"] = SentenceReductionPercent.ToString("F0");
            metadata["heatReduction"] = HeatReduction.ToString("F0");
            metadata["assetSeizurePrevented"] = AssetSeizurePrevented.ToString();
        }
    }
}
