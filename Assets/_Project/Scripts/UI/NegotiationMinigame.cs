using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.UI
{
    public enum BossPersonality
    {
        Proud = 0,
        Greedy = 1,
        Cautious = 2,
        Impatient = 3,
        Cold = 4,
        Pragmatic = 5,
        Paranoid = 6
    }

    public enum NegotiationTactic
    {
        Standard = 0,
        ShowRespect = 1,
        CashSweetener = 2,
        DataLogic = 3,
        BulkPromise = 4,
        SplitDifference = 5,
        BluffWalkAway = 6
    }

    public enum NegotiationStatus
    {
        Idle = 0,
        Active = 1,
        DealClosed = 2,
        BossWalkedOut = 3,
        Cancelled = 4
    }

    [Serializable]
    public class BossPersonalityProfile
    {
        public BossPersonality personality;
        public string personalityId;
        public string displayLabel;
        public int maxPatience;
        [Tooltip("Maximum discount (when buying) or markup (when selling) the boss will tolerate, as a fraction of base price.")]
        public float maxConcessionRatio;
        [Tooltip("How much of the gap the boss concedes per valid round (0..1).")]
        public float counterStepRatio;
        [Tooltip("Extra patience lost when the player makes an insulting/extreme offer.")]
        public int extremeOfferPatiencePenalty;
        public int trustBonusOnSuccess;
        public int repBonusOnSuccess;
        public int repPenaltyOnWalkout;
        public NegotiationTactic favoredTactic;
        public NegotiationTactic dislikedTactic;
    }

    [Serializable]
    public class NegotiationTurnResult
    {
        public bool accepted;
        public bool walkedOut;
        public float bossCounterPrice;
        public int remainingPatience;
        public int trustDelta;
        public int repDelta;
        public string bossResponseLine;
    }

    [Serializable]
    public class NegotiationOutcome
    {
        public string npcId;
        public string factionId;
        public BossPersonality personality;
        public NegotiationStatus status;
        public float basePrice;
        public float finalPrice;
        public int roundsTaken;
        public int trustDelta;
        public int repDelta;
    }

    /// <summary>
    /// Boss personality-aware negotiation minigame supporting all 7 faction boss personalities:
    /// proud, greedy, cautious, impatient, cold, pragmatic, paranoid.
    /// Adjusts patience, counter-offer margin, and Trust/Reputation bonuses dynamically.
    /// </summary>
    public class NegotiationMinigame : MonoBehaviour
    {
        public static NegotiationMinigame Instance { get; private set; }

        [Header("Display")]
        public bool renderStandaloneOverlay = false;

        public NegotiationStatus Status { get; private set; } = NegotiationStatus.Idle;
        public string ActiveNpcId { get; private set; }
        public string ActiveFactionId { get; private set; }
        public BossPersonality ActivePersonality { get; private set; } = BossPersonality.Pragmatic;
        public BossPersonalityProfile ActiveProfile { get; private set; }
        public bool PlayerIsBuying { get; private set; } = true;

        public float BasePrice { get; private set; }
        public float CurrentBossOffer { get; private set; }
        public float ReservationPrice { get; private set; }
        public float LastPlayerOffer { get; private set; }
        public int MaxPatience { get; private set; }
        public int CurrentPatience { get; private set; }
        public int RoundsTaken { get; private set; }
        public string LastBossLine { get; private set; } = string.Empty;

        public bool IsActive => Status == NegotiationStatus.Active;

        public event Action<NegotiationTurnResult> OnTurnResolved;
        public event Action<NegotiationOutcome> OnNegotiationCompleted;

        private float _uiProposedPrice;
        private NegotiationTactic _uiSelectedTactic = NegotiationTactic.Standard;

        private static readonly Dictionary<BossPersonality, BossPersonalityProfile> s_profiles = BuildProfiles();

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

        public static BossPersonality ParsePersonality(string personalityName)
        {
            if (string.IsNullOrEmpty(personalityName))
                return BossPersonality.Pragmatic;

            switch (personalityName.Trim().ToLowerInvariant())
            {
                case "proud": return BossPersonality.Proud;
                case "greedy": return BossPersonality.Greedy;
                case "cautious": return BossPersonality.Cautious;
                case "impatient": return BossPersonality.Impatient;
                case "cold": return BossPersonality.Cold;
                case "pragmatic": return BossPersonality.Pragmatic;
                case "paranoid": return BossPersonality.Paranoid;
                default: return BossPersonality.Pragmatic;
            }
        }

        public static BossPersonalityProfile GetProfile(BossPersonality personality)
        {
            return s_profiles.TryGetValue(personality, out var p) ? p : s_profiles[BossPersonality.Pragmatic];
        }

        public static BossPersonalityProfile GetProfile(string personalityName)
        {
            return GetProfile(ParsePersonality(personalityName));
        }

        public static IReadOnlyCollection<BossPersonalityProfile> GetAllProfiles()
        {
            return s_profiles.Values;
        }

        public void StartNegotiation(
            string npcId,
            string factionId,
            string personalityName,
            float baseAskPrice,
            bool playerIsBuying = true)
        {
            StartNegotiation(npcId, factionId, ParsePersonality(personalityName), baseAskPrice, playerIsBuying);
        }

        public void StartNegotiation(
            string npcId,
            string factionId,
            BossPersonality personality,
            float baseAskPrice,
            bool playerIsBuying = true)
        {
            ActiveNpcId = npcId ?? string.Empty;
            ActiveFactionId = factionId ?? string.Empty;
            ActivePersonality = personality;
            ActiveProfile = GetProfile(personality);
            PlayerIsBuying = playerIsBuying;

            BasePrice = Mathf.Max(10f, baseAskPrice);
            CurrentBossOffer = BasePrice;
            LastPlayerOffer = BasePrice;

            // Adjust concession margin slightly by existing Faction Rep / NPC Trust if available
            float repBonusMargin = 0f;
            if (ServerAuthorityBus.Instance != null)
            {
                var state = ServerAuthorityBus.Instance.LocalPlayerState;
                int rep = !string.IsNullOrEmpty(ActiveFactionId)
                    ? state.GetFactionRep(ActiveFactionId)
                    : state.GetNpcTrust(ActiveNpcId);
                repBonusMargin = Mathf.Clamp(rep / 100f, -0.08f, 0.10f);
            }

            float effectiveConcession = Mathf.Clamp(ActiveProfile.maxConcessionRatio + repBonusMargin, 0.05f, 0.45f);
            ReservationPrice = playerIsBuying
                ? Mathf.Round(BasePrice * (1f - effectiveConcession))
                : Mathf.Round(BasePrice * (1f + effectiveConcession));

            MaxPatience = ActiveProfile.maxPatience;
            CurrentPatience = MaxPatience;
            RoundsTaken = 0;
            Status = NegotiationStatus.Active;

            _uiProposedPrice = playerIsBuying
                ? Mathf.Round(BasePrice * 0.88f)
                : Mathf.Round(BasePrice * 1.12f);
            _uiSelectedTactic = NegotiationTactic.Standard;

            LastBossLine = $"[{ActiveProfile.displayLabel}] Opening terms: ${CurrentBossOffer:N0}. Make your move.";
            SimpleAudioPlayer.PlaySfx2D("SFX_Phone_Tap", 0.7f);
        }

        public NegotiationTurnResult SubmitOffer(float offeredPrice, NegotiationTactic tactic = NegotiationTactic.Standard)
        {
            var result = new NegotiationTurnResult();
            if (Status != NegotiationStatus.Active || ActiveProfile == null)
            {
                result.bossCounterPrice = CurrentBossOffer;
                result.remainingPatience = CurrentPatience;
                result.bossResponseLine = "No active negotiation.";
                return result;
            }

            offeredPrice = Mathf.Max(1f, Mathf.Round(offeredPrice));
            LastPlayerOffer = offeredPrice;
            RoundsTaken++;

            // Evaluate tactic synergy
            int patienceDelta = -1;
            float concessionBoost = 0f;
            int bonusTrust = 0;
            int bonusRep = 0;

            if (tactic == ActiveProfile.favoredTactic)
            {
                patienceDelta = 0; // Favored tactic preserves patience!
                concessionBoost = 0.12f;
                bonusTrust += 2;
                bonusRep += 2;
            }
            else if (tactic == ActiveProfile.dislikedTactic)
            {
                patienceDelta -= 1;
                concessionBoost = -0.10f;
            }

            // Check if offer is insulting/extreme relative to reservation price
            float extremeDistance = PlayerIsBuying
                ? (ReservationPrice - offeredPrice) / Mathf.Max(1f, BasePrice)
                : (offeredPrice - ReservationPrice) / Mathf.Max(1f, BasePrice);

            if (extremeDistance > 0.22f)
            {
                patienceDelta -= ActiveProfile.extremeOfferPatiencePenalty;
            }

            // Check if offer is immediately within acceptable reservation price
            bool withinReservation = PlayerIsBuying
                ? offeredPrice >= ReservationPrice
                : offeredPrice <= ReservationPrice;

            // Even if slightly outside reservation, a favored tactic on a close offer can seal the deal
            float closeTolerance = Mathf.Max(5f, BasePrice * (0.02f + Mathf.Max(0f, concessionBoost * 0.25f)));
            bool closeEnough = PlayerIsBuying
                ? offeredPrice >= (ReservationPrice - closeTolerance)
                : offeredPrice <= (ReservationPrice + closeTolerance);

            if (withinReservation || (closeEnough && tactic == ActiveProfile.favoredTactic))
            {
                CurrentBossOffer = offeredPrice;
                Status = NegotiationStatus.DealClosed;

                int totalTrust = ActiveProfile.trustBonusOnSuccess + bonusTrust;
                int totalRep = ActiveProfile.repBonusOnSuccess + bonusRep;
                ApplyReputationOutcome(totalTrust, totalRep);

                result.accepted = true;
                result.walkedOut = false;
                result.bossCounterPrice = CurrentBossOffer;
                result.remainingPatience = CurrentPatience;
                result.trustDelta = totalTrust;
                result.repDelta = totalRep;
                result.bossResponseLine = $"Deal struck at ${CurrentBossOffer:N0}. (+{totalTrust} Trust, +{totalRep} Rep)";
                LastBossLine = result.bossResponseLine;

                SimpleAudioPlayer.PlaySfx2D("SFX_Faction_Deal_Stamp", 0.9f);
                OnTurnResolved?.Invoke(result);
                RaiseCompleted(totalTrust, totalRep);
                return result;
            }

            // Otherwise drain patience and compute counter-offer
            CurrentPatience = Mathf.Max(0, CurrentPatience + patienceDelta);

            if (CurrentPatience <= 0)
            {
                Status = NegotiationStatus.BossWalkedOut;
                int repPenalty = ActiveProfile.repPenaltyOnWalkout;
                ApplyReputationOutcome(-2, repPenalty);

                result.accepted = false;
                result.walkedOut = true;
                result.bossCounterPrice = CurrentBossOffer;
                result.remainingPatience = 0;
                result.trustDelta = -2;
                result.repDelta = repPenalty;
                result.bossResponseLine = $"Negotiation collapsed! Boss walked out ({repPenalty} Rep).";
                LastBossLine = result.bossResponseLine;

                SimpleAudioPlayer.PlaySfx2D("SFX_Door_Angry_Shout", 0.9f);
                OnTurnResolved?.Invoke(result);
                RaiseCompleted(-2, repPenalty);
                return result;
            }

            // Move boss counter-offer toward reservation price based on personality counterStepRatio
            float step = Mathf.Clamp(ActiveProfile.counterStepRatio + concessionBoost, 0.12f, 0.65f);
            float target = PlayerIsBuying
                ? Mathf.Max(ReservationPrice, offeredPrice)
                : Mathf.Min(ReservationPrice, offeredPrice);

            CurrentBossOffer = Mathf.Round(Mathf.Lerp(CurrentBossOffer, target, step));
            _uiProposedPrice = PlayerIsBuying
                ? Mathf.Round(Mathf.Lerp(offeredPrice, CurrentBossOffer, 0.5f))
                : Mathf.Round(Mathf.Lerp(CurrentBossOffer, offeredPrice, 0.5f));

            result.accepted = false;
            result.walkedOut = false;
            result.bossCounterPrice = CurrentBossOffer;
            result.remainingPatience = CurrentPatience;
            result.trustDelta = 0;
            result.repDelta = 0;
            result.bossResponseLine = tactic == ActiveProfile.favoredTactic
                ? $"That approach works. Counter-offer: ${CurrentBossOffer:N0} (Patience {CurrentPatience}/{MaxPatience})."
                : tactic == ActiveProfile.dislikedTactic
                    ? $"Don't push your luck. Counter-offer: ${CurrentBossOffer:N0} (Patience {CurrentPatience}/{MaxPatience})."
                    : $"Counter-offer: ${CurrentBossOffer:N0} (Patience {CurrentPatience}/{MaxPatience}).";
            LastBossLine = result.bossResponseLine;

            SimpleAudioPlayer.PlaySfx2D("SFX_Cash_Count_Paper", 0.7f);
            OnTurnResolved?.Invoke(result);
            return result;
        }

        public NegotiationOutcome AcceptCurrentOffer()
        {
            if (Status != NegotiationStatus.Active || ActiveProfile == null)
                return null;

            Status = NegotiationStatus.DealClosed;
            int trust = Mathf.Max(1, ActiveProfile.trustBonusOnSuccess);
            int rep = Mathf.Max(1, ActiveProfile.repBonusOnSuccess);
            ApplyReputationOutcome(trust, rep);

            LastBossLine = $"Accepted boss terms at ${CurrentBossOffer:N0}. (+{trust} Trust, +{rep} Rep)";
            SimpleAudioPlayer.PlaySfx2D("SFX_Faction_Deal_Stamp", 0.9f);
            return RaiseCompleted(trust, rep);
        }

        public void CancelNegotiation()
        {
            if (Status != NegotiationStatus.Active) return;
            Status = NegotiationStatus.Cancelled;
            LastBossLine = "Negotiation paused / exited.";
            RaiseCompleted(0, 0);
        }

        private void ApplyReputationOutcome(int trustDelta, int repDelta)
        {
            if (ServerAuthorityBus.Instance == null) return;
            ulong clientId = ServerAuthorityBus.Instance.LocalClientId;
            if (!string.IsNullOrEmpty(ActiveNpcId) && trustDelta != 0)
                ServerAuthorityBus.Instance.ModifyNpcTrust(clientId, ActiveNpcId, trustDelta);
            if (!string.IsNullOrEmpty(ActiveFactionId) && repDelta != 0)
                ServerAuthorityBus.Instance.ModifyFactionRep(clientId, ActiveFactionId, repDelta);
        }

        private NegotiationOutcome RaiseCompleted(int trustDelta, int repDelta)
        {
            var outcome = new NegotiationOutcome
            {
                npcId = ActiveNpcId,
                factionId = ActiveFactionId,
                personality = ActivePersonality,
                status = Status,
                basePrice = BasePrice,
                finalPrice = CurrentBossOffer,
                roundsTaken = RoundsTaken,
                trustDelta = trustDelta,
                repDelta = repDelta
            };
            OnNegotiationCompleted?.Invoke(outcome);
            return outcome;
        }

        /// <summary>
        /// Draws the negotiation minigame inside a host panel (e.g., SpecialNPCDialogueUI).
        /// </summary>
        public void DrawEmbeddedGUI(Color accentColor, Color textColor)
        {
            if (Status == NegotiationStatus.Idle || ActiveProfile == null) return;

            Color prevColor = GUI.contentColor;
            GUI.contentColor = textColor;

            GUILayout.BeginVertical("box");
            GUI.contentColor = accentColor;
            GUILayout.Label($"NEGOTIATION // Personality: {ActiveProfile.displayLabel} (Favored: {ActiveProfile.favoredTactic})");
            GUI.contentColor = textColor;

            GUILayout.Label($"Base: ${BasePrice:N0}  |  Boss Offer: ${CurrentBossOffer:N0}  |  Patience: {CurrentPatience}/{MaxPatience}  |  Status: {Status}");
            GUILayout.Label(LastBossLine);

            if (Status == NegotiationStatus.Active)
            {
                float minSlider = PlayerIsBuying ? Mathf.Round(BasePrice * 0.50f) : BasePrice;
                float maxSlider = PlayerIsBuying ? BasePrice : Mathf.Round(BasePrice * 1.50f);

                GUILayout.BeginHorizontal();
                GUILayout.Label($"Your Offer: ${_uiProposedPrice:N0}", GUILayout.Width(160));
                _uiProposedPrice = Mathf.Round(GUILayout.HorizontalSlider(_uiProposedPrice, minSlider, maxSlider));
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                DrawTacticButton(NegotiationTactic.Standard, "Standard");
                DrawTacticButton(NegotiationTactic.ShowRespect, "Respect");
                DrawTacticButton(NegotiationTactic.CashSweetener, "Sweetener");
                DrawTacticButton(NegotiationTactic.DataLogic, "Logic");
                DrawTacticButton(NegotiationTactic.BulkPromise, "Bulk");
                DrawTacticButton(NegotiationTactic.SplitDifference, "Split");
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                if (GUILayout.Button($"Submit Offer (${_uiProposedPrice:N0})"))
                    SubmitOffer(_uiProposedPrice, _uiSelectedTactic);
                if (GUILayout.Button($"Accept (${CurrentBossOffer:N0})"))
                    AcceptCurrentOffer();
                if (GUILayout.Button("Walk Away", GUILayout.Width(95)))
                    CancelNegotiation();
                GUILayout.EndHorizontal();
            }

            GUILayout.EndVertical();
            GUI.contentColor = prevColor;
        }

        private void DrawTacticButton(NegotiationTactic tactic, string label)
        {
            string text = _uiSelectedTactic == tactic ? $"[{label}]" : label;
            if (GUILayout.Button(text))
                _uiSelectedTactic = tactic;
        }

        private void OnGUI()
        {
            if (!renderStandaloneOverlay || !IsActive) return;
            float w = 520f;
            float h = 210f;
            Rect rect = new Rect((Screen.width - w) * 0.5f, Screen.height - h - 40f, w, h);
            GUILayout.BeginArea(rect, GUI.skin.window);
            DrawEmbeddedGUI(Color.yellow, Color.white);
            GUILayout.EndArea();
        }

        private static Dictionary<BossPersonality, BossPersonalityProfile> BuildProfiles()
        {
            return new Dictionary<BossPersonality, BossPersonalityProfile>
            {
                [BossPersonality.Proud] = new BossPersonalityProfile
                {
                    personality = BossPersonality.Proud,
                    personalityId = "proud",
                    displayLabel = "PROUD (Honor-Driven)",
                    maxPatience = 3,
                    maxConcessionRatio = 0.16f,
                    counterStepRatio = 0.30f,
                    extremeOfferPatiencePenalty = 2,
                    trustBonusOnSuccess = 4,
                    repBonusOnSuccess = 6,
                    repPenaltyOnWalkout = -6,
                    favoredTactic = NegotiationTactic.ShowRespect,
                    dislikedTactic = NegotiationTactic.BluffWalkAway
                },
                [BossPersonality.Greedy] = new BossPersonalityProfile
                {
                    personality = BossPersonality.Greedy,
                    personalityId = "greedy",
                    displayLabel = "GREEDY (Cash-Hungry)",
                    maxPatience = 3,
                    maxConcessionRatio = 0.14f,
                    counterStepRatio = 0.25f,
                    extremeOfferPatiencePenalty = 1,
                    trustBonusOnSuccess = 3,
                    repBonusOnSuccess = 5,
                    repPenaltyOnWalkout = -4,
                    favoredTactic = NegotiationTactic.CashSweetener,
                    dislikedTactic = NegotiationTactic.ShowRespect
                },
                [BossPersonality.Cautious] = new BossPersonalityProfile
                {
                    personality = BossPersonality.Cautious,
                    personalityId = "cautious",
                    displayLabel = "CAUTIOUS (Risk-Averse)",
                    maxPatience = 4,
                    maxConcessionRatio = 0.18f,
                    counterStepRatio = 0.28f,
                    extremeOfferPatiencePenalty = 1,
                    trustBonusOnSuccess = 4,
                    repBonusOnSuccess = 5,
                    repPenaltyOnWalkout = -5,
                    favoredTactic = NegotiationTactic.SplitDifference,
                    dislikedTactic = NegotiationTactic.BluffWalkAway
                },
                [BossPersonality.Impatient] = new BossPersonalityProfile
                {
                    personality = BossPersonality.Impatient,
                    personalityId = "impatient",
                    displayLabel = "IMPATIENT (Fast-Close)",
                    maxPatience = 2,
                    maxConcessionRatio = 0.20f,
                    counterStepRatio = 0.45f,
                    extremeOfferPatiencePenalty = 2,
                    trustBonusOnSuccess = 3,
                    repBonusOnSuccess = 5,
                    repPenaltyOnWalkout = -5,
                    favoredTactic = NegotiationTactic.BulkPromise,
                    dislikedTactic = NegotiationTactic.DataLogic
                },
                [BossPersonality.Cold] = new BossPersonalityProfile
                {
                    personality = BossPersonality.Cold,
                    personalityId = "cold",
                    displayLabel = "COLD (Analytical)",
                    maxPatience = 3,
                    maxConcessionRatio = 0.15f,
                    counterStepRatio = 0.35f,
                    extremeOfferPatiencePenalty = 1,
                    trustBonusOnSuccess = 3,
                    repBonusOnSuccess = 6,
                    repPenaltyOnWalkout = -4,
                    favoredTactic = NegotiationTactic.DataLogic,
                    dislikedTactic = NegotiationTactic.ShowRespect
                },
                [BossPersonality.Pragmatic] = new BossPersonalityProfile
                {
                    personality = BossPersonality.Pragmatic,
                    personalityId = "pragmatic",
                    displayLabel = "PRAGMATIC (Bottom-Line)",
                    maxPatience = 4,
                    maxConcessionRatio = 0.22f,
                    counterStepRatio = 0.40f,
                    extremeOfferPatiencePenalty = 1,
                    trustBonusOnSuccess = 4,
                    repBonusOnSuccess = 5,
                    repPenaltyOnWalkout = -3,
                    favoredTactic = NegotiationTactic.SplitDifference,
                    dislikedTactic = NegotiationTactic.CashSweetener
                },
                [BossPersonality.Paranoid] = new BossPersonalityProfile
                {
                    personality = BossPersonality.Paranoid,
                    personalityId = "paranoid",
                    displayLabel = "PARANOID (Suspicious)",
                    maxPatience = 3,
                    maxConcessionRatio = 0.17f,
                    counterStepRatio = 0.25f,
                    extremeOfferPatiencePenalty = 2,
                    trustBonusOnSuccess = 5,
                    repBonusOnSuccess = 6,
                    repPenaltyOnWalkout = -6,
                    favoredTactic = NegotiationTactic.DataLogic,
                    dislikedTactic = NegotiationTactic.CashSweetener
                }
            };
        }
    }
}
