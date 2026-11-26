using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.V5.City
{
    // ======================== DATA MODELS (access_rules.json) ========================

    [Serializable]
    public class AccessRulesV5File
    {
        public string schemaVersion;
        public bool usesPassword;
        public AccessGlobalPolicyDef globalPolicy = new AccessGlobalPolicyDef();
        public List<AccessRuleV5Def> rules = new List<AccessRuleV5Def>();
    }

    [Serializable]
    public class AccessGlobalPolicyDef
    {
        public bool usesPassword;
        public bool passwordSystemDeprecated = true;
        public bool requireReferralOrTrustFame = true;
        public int defaultMinTrust = 60;
        public int defaultMinFame = 40;
        public bool blacklistPermanentlyBlocks = true;
    }

    [Serializable]
    public class ReferralOptionDef
    {
        public bool enabled = true;
        public List<string> validReferrerNpcIds = new List<string>();
        public bool escortRequiredFirstVisit = true;
        public float firstVisitPriceMultiplier = 1.15f;
    }

    [Serializable]
    public class ReputationOptionDef
    {
        public bool enabled = true;
        public int minTrust = 60;
        public int minFame = 40;
        public bool escortRequiredFirstVisit;
        public float firstVisitPriceMultiplier = 1f;
    }

    [Serializable]
    public class BlacklistPolicyDef
    {
        public bool permanentlyBlocked = true;
        public List<string> triggers = new List<string>();
    }

    [Serializable]
    public class AccessDialoguesDef
    {
        public string grantedReferralKey;
        public string grantedRepKey;
        public string deniedKey;
        public string blacklistedKey;
    }

    [Serializable]
    public class AccessRuleV5Def
    {
        public string id;
        public string targetId;
        public string factionId;
        public string nameKey;
        public bool usesPassword;
        public bool peepholeEnabled = true;
        public string peepholeAnimId = "NPC_Door_Peek_Suspicious";
        public string entryConditionMode = "OR";
        public ReferralOptionDef referralOption = new ReferralOptionDef();
        public ReputationOptionDef reputationOption = new ReputationOptionDef();
        public BlacklistPolicyDef blacklistPolicy = new BlacklistPolicyDef();
        public AccessDialoguesDef dialogues = new AccessDialoguesDef();
    }

    // ======================== RUNTIME ACCESS EVALUATION ========================

    public enum AccessDecisionReason
    {
        GrantedByReferral = 0,
        GrantedByReputation = 1,
        DeniedInsufficientStanding = 2,
        DeniedBlacklisted = 3,
        DeniedRuleNotFound = 4
    }

    public struct AccessEvaluationResult
    {
        public bool Allowed;
        public bool UsesPassword;
        public AccessDecisionReason Reason;
        public string RuleId;
        public string TargetId;
        public string DialogueKey;
        public bool EscortRequiredFirstVisit;
        public float FirstVisitPriceMultiplier;
        public bool PeepholeEnabled;
        public string PeepholeAnimId;
    }

    /// <summary>
    /// V5 Phase 4 Night Market &amp; Faction HQ Access Gate.
    /// Evaluates entry strictly by Referral (hasReferral) OR (trust >= 60 &amp;&amp; fame >= 40),
    /// permanently blocks blacklisted players, and strictly enforces UsesPassword == false (NO passwords).
    /// </summary>
    public class NightMarketAccessGate : MonoBehaviour
    {
        public const string UndergroundNightMarketRuleId = "access_underground_night_market";
        public const int CanonicalMinTrust = 60;
        public const int CanonicalMinFame = 40;

        public static NightMarketAccessGate Instance { get; private set; }

        /// <summary>V5 strictly deprecates door passwords across Underground Night Market &amp; all Faction HQs.</summary>
        public bool UsesPassword => false;

        public bool IsLoaded { get; private set; }
        public int RuleCount => _rules.Count;

        public event Action<ulong, string, string> OnPlayerBlacklisted;

        private AccessRulesV5File _data;
        private readonly List<AccessRuleV5Def> _rules = new List<AccessRuleV5Def>();
        private readonly Dictionary<string, AccessRuleV5Def> _rulesByKey = new Dictionary<string, AccessRuleV5Def>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _permanentBlacklistKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            if (!IsLoaded)
                LoadData();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public bool LoadData()
        {
            string json = ScheduleIDataLocator.ReadDataText("access_rules.json");
            return LoadFromJson(json);
        }

        public bool LoadFromJson(string accessRulesJson)
        {
            if (string.IsNullOrEmpty(accessRulesJson))
                return false;

            try
            {
                _data = JsonUtility.FromJson<AccessRulesV5File>(accessRulesJson);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[NightMarketAccessGate] Failed parsing access_rules.json: {ex.Message}");
                return false;
            }

            if (_data == null || _data.rules == null)
                return false;

            // Enforce NO password policy even if JSON were tampered with
            _data.usesPassword = false;
            if (_data.globalPolicy != null)
                _data.globalPolicy.usesPassword = false;

            _rules.Clear();
            _rulesByKey.Clear();

            for (int i = 0; i < _data.rules.Count; i++)
            {
                AccessRuleV5Def rule = _data.rules[i];
                if (rule == null || string.IsNullOrEmpty(rule.id)) continue;

                rule.usesPassword = false;
                _rules.Add(rule);
                _rulesByKey[rule.id] = rule;
                if (!string.IsNullOrEmpty(rule.targetId))
                    _rulesByKey[rule.targetId] = rule;
                if (!string.IsNullOrEmpty(rule.factionId))
                    _rulesByKey[rule.factionId] = rule;
            }

            IsLoaded = _rules.Count > 0;
            return IsLoaded;
        }

        public IReadOnlyList<AccessRuleV5Def> GetAllRules() => _rules;

        public AccessRuleV5Def GetRule(string ruleOrTargetId)
        {
            if (string.IsNullOrEmpty(ruleOrTargetId)) return null;
            return _rulesByKey.TryGetValue(ruleOrTargetId, out var rule) ? rule : null;
        }

        public AccessEvaluationResult EvaluateUndergroundAccess(bool hasReferral, int trust, int fame, bool isBlacklisted, string referrerNpcId = null)
        {
            return EvaluateAccess(UndergroundNightMarketRuleId, hasReferral, trust, fame, isBlacklisted, referrerNpcId);
        }

        public AccessEvaluationResult EvaluateAccess(
            string ruleOrTargetId,
            bool hasReferral,
            int trust,
            int fame,
            bool isBlacklisted,
            string referrerNpcId = null)
        {
            if (!IsLoaded)
                LoadData();

            AccessRuleV5Def rule = GetRule(ruleOrTargetId);
            if (rule == null)
            {
                // Fallback to canonical V5 rule (Referral OR Trust>=60 & Fame>=40, no password, blacklist blocks)
                return EvaluateCanonicalFallback(ruleOrTargetId, hasReferral, trust, fame, isBlacklisted);
            }

            if (isBlacklisted)
            {
                return new AccessEvaluationResult
                {
                    Allowed = false,
                    UsesPassword = false,
                    Reason = AccessDecisionReason.DeniedBlacklisted,
                    RuleId = rule.id,
                    TargetId = rule.targetId,
                    DialogueKey = rule.dialogues != null ? rule.dialogues.blacklistedKey : "access.blacklisted",
                    EscortRequiredFirstVisit = false,
                    FirstVisitPriceMultiplier = 1f,
                    PeepholeEnabled = rule.peepholeEnabled,
                    PeepholeAnimId = rule.peepholeAnimId
                };
            }

            // Condition 1: Referral
            bool referralEnabled = rule.referralOption == null || rule.referralOption.enabled;
            if (referralEnabled && hasReferral && IsValidReferrer(rule.referralOption, referrerNpcId))
            {
                return new AccessEvaluationResult
                {
                    Allowed = true,
                    UsesPassword = false,
                    Reason = AccessDecisionReason.GrantedByReferral,
                    RuleId = rule.id,
                    TargetId = rule.targetId,
                    DialogueKey = rule.dialogues != null ? rule.dialogues.grantedReferralKey : "access.granted_referral",
                    EscortRequiredFirstVisit = rule.referralOption != null && rule.referralOption.escortRequiredFirstVisit,
                    FirstVisitPriceMultiplier = rule.referralOption != null && rule.referralOption.firstVisitPriceMultiplier > 0f
                        ? rule.referralOption.firstVisitPriceMultiplier
                        : 1.15f,
                    PeepholeEnabled = rule.peepholeEnabled,
                    PeepholeAnimId = rule.peepholeAnimId
                };
            }

            // Condition 2: Trust >= minTrust AND Fame >= minFame (default 60 / 40)
            bool repEnabled = rule.reputationOption == null || rule.reputationOption.enabled;
            int minTrust = rule.reputationOption != null && rule.reputationOption.minTrust > 0
                ? rule.reputationOption.minTrust
                : CanonicalMinTrust;
            int minFame = rule.reputationOption != null && rule.reputationOption.minFame > 0
                ? rule.reputationOption.minFame
                : CanonicalMinFame;

            if (repEnabled && trust >= minTrust && fame >= minFame)
            {
                return new AccessEvaluationResult
                {
                    Allowed = true,
                    UsesPassword = false,
                    Reason = AccessDecisionReason.GrantedByReputation,
                    RuleId = rule.id,
                    TargetId = rule.targetId,
                    DialogueKey = rule.dialogues != null ? rule.dialogues.grantedRepKey : "access.granted_rep",
                    EscortRequiredFirstVisit = rule.reputationOption != null && rule.reputationOption.escortRequiredFirstVisit,
                    FirstVisitPriceMultiplier = rule.reputationOption != null && rule.reputationOption.firstVisitPriceMultiplier > 0f
                        ? rule.reputationOption.firstVisitPriceMultiplier
                        : 1f,
                    PeepholeEnabled = rule.peepholeEnabled,
                    PeepholeAnimId = rule.peepholeAnimId
                };
            }

            return new AccessEvaluationResult
            {
                Allowed = false,
                UsesPassword = false,
                Reason = AccessDecisionReason.DeniedInsufficientStanding,
                RuleId = rule.id,
                TargetId = rule.targetId,
                DialogueKey = rule.dialogues != null ? rule.dialogues.deniedKey : "access.denied",
                EscortRequiredFirstVisit = false,
                FirstVisitPriceMultiplier = 1f,
                PeepholeEnabled = rule.peepholeEnabled,
                PeepholeAnimId = rule.peepholeAnimId
            };
        }

        public void BlacklistPlayer(ulong clientId, string ruleOrTargetId, string triggerReason)
        {
            string normalizedRule = ResolveCanonicalRuleId(ruleOrTargetId);
            string key = BuildBlacklistKey(clientId, normalizedRule);
            if (_permanentBlacklistKeys.Add(key))
            {
                OnPlayerBlacklisted?.Invoke(clientId, normalizedRule, triggerReason ?? "betrayal");
            }
        }

        public bool IsPlayerBlacklisted(ulong clientId, string ruleOrTargetId)
        {
            string normalizedRule = ResolveCanonicalRuleId(ruleOrTargetId);
            return _permanentBlacklistKeys.Contains(BuildBlacklistKey(clientId, normalizedRule));
        }

        public AccessEvaluationResult EvaluatePlayerAccess(
            ulong clientId,
            string ruleOrTargetId,
            bool hasReferral,
            int trust,
            int fame,
            string referrerNpcId = null)
        {
            bool blacklisted = IsPlayerBlacklisted(clientId, ruleOrTargetId);
            return EvaluateAccess(ruleOrTargetId, hasReferral, trust, fame, blacklisted, referrerNpcId);
        }

        private static bool IsValidReferrer(ReferralOptionDef referralOpt, string referrerNpcId)
        {
            if (string.IsNullOrEmpty(referrerNpcId))
                return true;
            if (referralOpt == null || referralOpt.validReferrerNpcIds == null || referralOpt.validReferrerNpcIds.Count == 0)
                return true;

            for (int i = 0; i < referralOpt.validReferrerNpcIds.Count; i++)
            {
                if (string.Equals(referralOpt.validReferrerNpcIds[i], referrerNpcId, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static AccessEvaluationResult EvaluateCanonicalFallback(
            string ruleOrTargetId,
            bool hasReferral,
            int trust,
            int fame,
            bool isBlacklisted)
        {
            if (isBlacklisted)
            {
                return new AccessEvaluationResult
                {
                    Allowed = false,
                    UsesPassword = false,
                    Reason = AccessDecisionReason.DeniedBlacklisted,
                    RuleId = ruleOrTargetId,
                    TargetId = ruleOrTargetId,
                    DialogueKey = "access.blacklisted",
                    FirstVisitPriceMultiplier = 1f,
                    PeepholeEnabled = true,
                    PeepholeAnimId = "NPC_Door_Peek_Suspicious"
                };
            }

            if (hasReferral)
            {
                return new AccessEvaluationResult
                {
                    Allowed = true,
                    UsesPassword = false,
                    Reason = AccessDecisionReason.GrantedByReferral,
                    RuleId = ruleOrTargetId,
                    TargetId = ruleOrTargetId,
                    DialogueKey = "access.granted_referral",
                    EscortRequiredFirstVisit = true,
                    FirstVisitPriceMultiplier = 1.15f,
                    PeepholeEnabled = true,
                    PeepholeAnimId = "NPC_Door_Peek_Suspicious"
                };
            }

            if (trust >= CanonicalMinTrust && fame >= CanonicalMinFame)
            {
                return new AccessEvaluationResult
                {
                    Allowed = true,
                    UsesPassword = false,
                    Reason = AccessDecisionReason.GrantedByReputation,
                    RuleId = ruleOrTargetId,
                    TargetId = ruleOrTargetId,
                    DialogueKey = "access.granted_rep",
                    EscortRequiredFirstVisit = false,
                    FirstVisitPriceMultiplier = 1f,
                    PeepholeEnabled = true,
                    PeepholeAnimId = "NPC_Door_Peek_Suspicious"
                };
            }

            return new AccessEvaluationResult
            {
                Allowed = false,
                UsesPassword = false,
                Reason = AccessDecisionReason.DeniedInsufficientStanding,
                RuleId = ruleOrTargetId,
                TargetId = ruleOrTargetId,
                DialogueKey = "access.denied",
                FirstVisitPriceMultiplier = 1f,
                PeepholeEnabled = true,
                PeepholeAnimId = "NPC_Door_Peek_Suspicious"
            };
        }

        private string ResolveCanonicalRuleId(string ruleOrTargetId)
        {
            AccessRuleV5Def rule = GetRule(ruleOrTargetId);
            return rule != null ? rule.id : (ruleOrTargetId ?? string.Empty);
        }

        private static string BuildBlacklistKey(ulong clientId, string ruleId)
        {
            return $"{clientId}:{ruleId}";
        }
    }
}
