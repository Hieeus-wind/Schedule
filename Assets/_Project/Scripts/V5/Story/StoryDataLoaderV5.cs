using System;
using System.Collections.Generic;
using System.IO;
using ScheduleI.Core;
using UnityEngine;

namespace ScheduleI.V5.Story
{
    #region Acts & Play Days Data

    [Serializable]
    public sealed class PacingLockData
    {
        public string Type;
        public float Target;
        public string DescKey;
    }

    [Serializable]
    public sealed class StoryActData
    {
        public string Id;
        public int Order;
        public string TitleKey;
        public string TitleEn;
        public string TitleVi;
        public string SubtitleKey;
        public List<int> Days = new List<int>();
        public List<string> QuestIds = new List<string>();
        public string SummaryKey;
        public List<string> UnlocksDistricts = new List<string>();
        public List<string> UnlocksFeatures = new List<string>();
    }

    [Serializable]
    public sealed class RealPlayDayData
    {
        public int Day;
        public string Id;
        public List<string> ActIds = new List<string>();
        public string TitleKey;
        public string TitleEn;
        public string TitleVi;
        public int EstimatedHoursMin;
        public int EstimatedHoursMax;
        public string DominantTone;
        public List<string> QuestIds = new List<string>();
        public List<PacingLockData> PacingLocks = new List<PacingLockData>();
        public string SetPieceQuestId;
        public string SetPieceKey;
        public string CliffhangerKey;
    }

    [Serializable]
    public sealed class ActsCatalogV5
    {
        public string Version;
        public string CampaignTitleKey;
        public string CampaignTitleEn;
        public string CampaignTitleVi;
        public int TotalPlayDays;
        public int EstimatedMainHoursMin;
        public int EstimatedMainHoursMax;
        public int EstimatedTotalWithEndgameHoursMin;
        public int EstimatedTotalWithEndgameHoursMax;
        public List<StoryActData> Acts = new List<StoryActData>();
        public List<RealPlayDayData> RealPlayDays = new List<RealPlayDayData>();
    }

    #endregion

    #region Main Quests Data

    [Serializable]
    public sealed class QuestObjectiveData
    {
        public string Id;
        public string Type;
        public string Location;
        public string Target;
        public string MinigameId;
        public string NpcId;
        public int Count;
        public string DescKey;
    }

    [Serializable]
    public sealed class MajorChoiceOptionData
    {
        public string Id;
        public string LabelKey;
        public List<string> SetsFlags = new List<string>();
        public Dictionary<string, int> Reputation = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> Trust = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public int BonusCleanCash;
        public int BonusDirtyCash;
    }

    [Serializable]
    public sealed class MajorChoiceData
    {
        public string Id;
        public string QuestId;
        public string TitleKey;
        public List<MajorChoiceOptionData> Options = new List<MajorChoiceOptionData>();
    }

    [Serializable]
    public sealed class QuestRewardData
    {
        public int CleanCash;
        public int DirtyCash;
        public int Fame;
        public List<string> Items = new List<string>();
        public Dictionary<string, int> Trust = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> Reputation = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public string UnlockItem;
        public string CollectibleId;
    }

    [Serializable]
    public sealed class MainQuestData
    {
        public string Id;
        public int Day;
        public string Act;
        public string TitleKey;
        public string TitleEn;
        public string TitleVi;
        public string SummaryKey;
        public string SummaryEn;
        public string SummaryVi;
        public List<string> PrerequisiteQuestIds = new List<string>();
        public List<string> NextQuestIds = new List<string>();
        public bool IsSetPiece;
        public bool IsCliffhanger;
        public string DialogueId;
        public List<QuestObjectiveData> Objectives = new List<QuestObjectiveData>();
        public string MajorChoiceId;
        public MajorChoiceData MajorChoice;
        public QuestRewardData Rewards = new QuestRewardData();
        public List<string> UnlocksDistricts = new List<string>();
        public List<string> UnlocksFeatures = new List<string>();
    }

    [Serializable]
    public sealed class MainQuestsCatalogV5
    {
        public string Version;
        public int TotalMainQuests;
        public string EntryQuestId;
        public string FinaleQuestId;
        public int MajorChoiceCount;
        public List<MainQuestData> Quests = new List<MainQuestData>();
    }

    #endregion

    #region Endings Data

    [Serializable]
    public sealed class StoryEndingData
    {
        public string Id;
        public string Category;
        public int Order;
        public string TitleKey;
        public string TitleEn;
        public string TitleVi;
        public string EpilogueKey;
        public string EpilogueEn;
        public string EpilogueVi;
        public List<string> RequiredFlags = new List<string>();
        public List<string> AnyOfFlags = new List<string>();
        public List<string> ForbiddenFlags = new List<string>();
        public Dictionary<string, int> RequiredTrust = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public int RequiredLedgerPages;
        public int RequiredFame;
        public List<string> PostGameUnlocks = new List<string>();
    }

    [Serializable]
    public sealed class EndingsCatalogV5
    {
        public string Version;
        public int TotalEndings;
        public int MainEndingCount;
        public int SecretEndingCount;
        public bool PostGameFreeplayEnabled;
        public List<StoryEndingData> Endings = new List<StoryEndingData>();
    }

    #endregion

    #region Origins, Factions, Districts, Regulars, Ledger Data

    [Serializable]
    public sealed class OriginPerkData
    {
        public string PerkKey;
        public Dictionary<string, float> NumericModifiers = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, bool> BoolModifiers = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
    }

    [Serializable]
    public sealed class OriginQuestData
    {
        public string Id;
        public string OriginId;
        public int Step;
        public string ActHook;
        public string TitleKey;
        public string TitleEn;
        public string TitleVi;
        public string SummaryKey;
        public string SummaryEn;
        public string SummaryVi;
        public string MentorNpcId;
        public string DistrictId;
        public List<string> PrerequisiteQuestIds = new List<string>();
        public List<string> NextQuestIds = new List<string>();
        public QuestRewardData Rewards = new QuestRewardData();
    }

    [Serializable]
    public sealed class OriginArcData
    {
        public string Id;
        public string NameKey;
        public string NameEn;
        public string NameVi;
        public string MentorNpcId;
        public string HomeDistrictId;
        public OriginPerkData StartingPerk = new OriginPerkData();
        public string DialogueId;
        public List<OriginQuestData> Quests = new List<OriginQuestData>();
    }

    [Serializable]
    public sealed class OriginsCatalogV5
    {
        public string Version;
        public int TotalOrigins;
        public int TotalOriginQuests;
        public List<OriginArcData> Origins = new List<OriginArcData>();
    }

    [Serializable]
    public sealed class FactionFinalUnlocksData
    {
        public string ExclusiveFormula;
        public string T4Machine;
        public string CustomVehicle;
    }

    [Serializable]
    public sealed class FactionQuestData
    {
        public string Id;
        public string FactionId;
        public int Step;
        public int RequiredReputation;
        public string TitleKey;
        public string TitleEn;
        public string TitleVi;
        public string SummaryKey;
        public string SummaryEn;
        public string BossNpcId;
        public string DistrictId;
        public List<string> PrerequisiteQuestIds = new List<string>();
        public List<string> NextQuestIds = new List<string>();
        public QuestRewardData Rewards = new QuestRewardData();
    }

    [Serializable]
    public sealed class FactionArcData
    {
        public string FactionId;
        public string NameKey;
        public string NameEn;
        public string NameVi;
        public string BossNpcId;
        public string HqDistrictId;
        public List<int> ReputationMilestones = new List<int>();
        public FactionFinalUnlocksData FinalUnlocks = new FactionFinalUnlocksData();
        public List<FactionQuestData> Quests = new List<FactionQuestData>();
    }

    [Serializable]
    public sealed class FactionsCatalogV5
    {
        public string Version;
        public int TotalFactionArcs;
        public int TotalFactionQuests;
        public List<int> ReputationMilestones = new List<int>();
        public List<FactionArcData> FactionArcs = new List<FactionArcData>();
    }

    [Serializable]
    public sealed class DistrictQuestData
    {
        public string Id;
        public string DistrictId;
        public int Step;
        public string TitleKey;
        public string TitleEn;
        public string TitleVi;
        public string SummaryKey;
        public string SummaryEn;
        public string ContactNpcId;
        public List<string> PrerequisiteQuestIds = new List<string>();
        public List<string> NextQuestIds = new List<string>();
        public List<string> SetsFlags = new List<string>();
        public QuestRewardData Rewards = new QuestRewardData();
    }

    [Serializable]
    public sealed class DistrictArcData
    {
        public string DistrictId;
        public string NameKey;
        public string NameEn;
        public string NameVi;
        public string ContactNpcId;
        public List<DistrictQuestData> Quests = new List<DistrictQuestData>();
    }

    [Serializable]
    public sealed class DistrictsCatalogV5
    {
        public string Version;
        public int TotalDistrictArcs;
        public int TotalDistrictQuests;
        public List<DistrictArcData> DistrictArcs = new List<DistrictArcData>();
    }

    [Serializable]
    public sealed class DoorstepEventRewardData
    {
        public int DirtyCash;
        public int TrustDelta;
        public int FameDelta;
    }

    [Serializable]
    public sealed class DoorstepEventData
    {
        public string Id;
        public string NpcId;
        public int Step;
        public int RequiredTrust;
        public string TitleKey;
        public string TitleEn;
        public string DescKey;
        public string DescVi;
        public string TriggerType;
        public DoorstepEventRewardData Rewards = new DoorstepEventRewardData();
    }

    [Serializable]
    public sealed class RegularCustomerData
    {
        public string NpcId;
        public string NameKey;
        public string NameEn;
        public string NameVi;
        public bool IsAdult;
        public string DistrictId;
        public string Occupation;
        public List<string> FavoriteEffects = new List<string>();
        public string DialogueId;
        public List<DoorstepEventData> Events = new List<DoorstepEventData>();
    }

    [Serializable]
    public sealed class RegularsCatalogV5
    {
        public string Version;
        public int TotalRegulars;
        public int TotalDoorstepEvents;
        public List<RegularCustomerData> Regulars = new List<RegularCustomerData>();
    }

    [Serializable]
    public sealed class LedgerPageData
    {
        public string Id;
        public int PageNumber;
        public string DistrictId;
        public string DiscoveryMethod;
        public string PuzzleHintKey;
        public string PuzzleHintEn;
        public string TitleKey;
        public string TitleEn;
        public string TitleVi;
        public string LoreTextKey;
        public string LoreTextEn;
        public string LoreTextVi;
        public List<string> ImplicatedNpcIds = new List<string>();
        public string JournalAppSection;
    }

    [Serializable]
    public sealed class LedgerPagesCatalogV5
    {
        public string Version;
        public int TotalPages;
        public int GoldenEndingRequiredPages;
        public List<LedgerPageData> Pages = new List<LedgerPageData>();
    }

    #endregion

    #region Endgame Weekly, Turf, Tax Audit & Achievements Data

    [Serializable]
    public sealed class DistrictDefenseSlotsData
    {
        public int ShiftManagers;
        public int Guards;
        public int ExclusiveContracts;
    }

    [Serializable]
    public sealed class DistrictTurfConfigData
    {
        public string DistrictId;
        public string InitialController;
        public float InfluenceMin;
        public float InfluenceMax = 100f;
        public int WeeklyTributeDirtyCash;
        public float BasePolicePresence;
        public List<string> ContestEvents = new List<string>();
        public DistrictDefenseSlotsData DefenseSlots = new DistrictDefenseSlotsData();
    }

    [Serializable]
    public sealed class DynamicTurfConfigData
    {
        public int TotalDistricts;
        public float VictoryThresholdPercent = 100f;
        public int WeeklyTickEventsPerDistrict = 2;
        public List<DistrictTurfConfigData> Districts = new List<DistrictTurfConfigData>();
    }

    [Serializable]
    public sealed class WeeklyOpRewardsData
    {
        public int CleanCash;
        public int DirtyCash;
        public int Fame;
        public bool HeatReset;
        public List<string> ExclusiveRewardPool = new List<string>();
    }

    [Serializable]
    public sealed class WeeklyOpTemplateData
    {
        public string Id;
        public string TitleKey;
        public string TitleEn;
        public string TitleVi;
        public int DifficultyTier;
        public string DistrictId;
        public List<string> RequiredVehicles = new List<string>();
        public List<string> RequiredMinigames = new List<string>();
        public List<string> Objectives = new List<string>();
        public WeeklyOpRewardsData Rewards = new WeeklyOpRewardsData();
    }

    [Serializable]
    public sealed class WeeklySyndicateOpsConfigData
    {
        public int OpsPerWeek = 3;
        public float ScalingDifficultyPerWeek = 0.15f;
        public List<WeeklyOpTemplateData> Templates = new List<WeeklyOpTemplateData>();
    }

    [Serializable]
    public sealed class MonthlyTaxAuditConfigData
    {
        public int CycleDays = 28;
        public int WarningDaysBefore = 3;
        public int MinFrontBusinessesForLateEmpire = 5;
        public float MaxSafeAuditRisk = 0.65f;
        public string MinigameId;
        public int PassAuditImmunityDays = 14;
        public float PassCleanCashBonusMultiplier = 1.1f;
        public int PassFame = 15;
        public float FailFinePercentOfBank = 0.25f;
        public int FailEvidenceAdded = 35;
        public int FailFrontFreezeDays = 3;
        public bool SurvivalHungerEnabled = true;
        public float SurvivalAuditRiskMultiplier = 1.35f;
        public float SurvivalHeatDecayMultiplier = 0.65f;
        public bool SurvivalWorkerPermadeath = true;
    }

    [Serializable]
    public sealed class AchievementData
    {
        public string Id;
        public string Category;
        public string TitleKey;
        public string TitleEn;
        public string TitleVi;
        public string DescKey;
        public string DescEn;
        public List<string> SetsFlags = new List<string>();
        public int Points;
    }

    [Serializable]
    public sealed class EndgameWeeklyCatalogV5
    {
        public string Version;
        public int LoopDurationWeeks;
        public int EstimatedEndgameHoursMin;
        public int EstimatedEndgameHoursMax;
        public DynamicTurfConfigData DynamicTurfControl = new DynamicTurfConfigData();
        public WeeklySyndicateOpsConfigData WeeklySyndicateOps = new WeeklySyndicateOpsConfigData();
        public MonthlyTaxAuditConfigData MonthlyTaxAudit = new MonthlyTaxAuditConfigData();
        public int TotalAchievements;
        public List<AchievementData> Achievements = new List<AchievementData>();
    }

    #endregion

    /// <summary>
    /// Aggregated in-memory catalog of all 9 V5 story &amp; endgame JSON files with O(1) lookup indices.
    /// </summary>
    public sealed class StoryDataBundleV5
    {
        public ActsCatalogV5 ActsCatalog { get; internal set; }
        public MainQuestsCatalogV5 MainQuestsCatalog { get; internal set; }
        public EndingsCatalogV5 EndingsCatalog { get; internal set; }
        public OriginsCatalogV5 OriginsCatalog { get; internal set; }
        public FactionsCatalogV5 FactionsCatalog { get; internal set; }
        public DistrictsCatalogV5 DistrictsCatalog { get; internal set; }
        public RegularsCatalogV5 RegularsCatalog { get; internal set; }
        public LedgerPagesCatalogV5 LedgerPagesCatalog { get; internal set; }
        public EndgameWeeklyCatalogV5 EndgameWeeklyCatalog { get; internal set; }

        public Dictionary<string, StoryActData> ActsById { get; } = new Dictionary<string, StoryActData>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<int, RealPlayDayData> PlayDaysByNumber { get; } = new Dictionary<int, RealPlayDayData>();
        public Dictionary<string, MainQuestData> MainQuestsById { get; } = new Dictionary<string, MainQuestData>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, MajorChoiceData> MajorChoicesById { get; } = new Dictionary<string, MajorChoiceData>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, StoryEndingData> EndingsById { get; } = new Dictionary<string, StoryEndingData>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, OriginArcData> OriginsById { get; } = new Dictionary<string, OriginArcData>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, OriginQuestData> OriginQuestsById { get; } = new Dictionary<string, OriginQuestData>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, FactionArcData> FactionArcsById { get; } = new Dictionary<string, FactionArcData>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, FactionQuestData> FactionQuestsById { get; } = new Dictionary<string, FactionQuestData>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, DistrictArcData> DistrictArcsById { get; } = new Dictionary<string, DistrictArcData>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, DistrictQuestData> DistrictQuestsById { get; } = new Dictionary<string, DistrictQuestData>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, RegularCustomerData> RegularsByNpcId { get; } = new Dictionary<string, RegularCustomerData>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, DoorstepEventData> DoorstepEventsById { get; } = new Dictionary<string, DoorstepEventData>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, LedgerPageData> LedgerPagesById { get; } = new Dictionary<string, LedgerPageData>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, DistrictTurfConfigData> DistrictTurfById { get; } = new Dictionary<string, DistrictTurfConfigData>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, WeeklyOpTemplateData> WeeklyOpsById { get; } = new Dictionary<string, WeeklyOpTemplateData>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, AchievementData> AchievementsById { get; } = new Dictionary<string, AchievementData>(StringComparer.OrdinalIgnoreCase);

        public int LoadedCatalogCount { get; internal set; }

        public bool IsComplete =>
            ActsCatalog != null &&
            MainQuestsCatalog != null &&
            EndingsCatalog != null &&
            OriginsCatalog != null &&
            FactionsCatalog != null &&
            DistrictsCatalog != null &&
            RegularsCatalog != null &&
            LedgerPagesCatalog != null &&
            EndgameWeeklyCatalog != null;

        internal void RebuildIndices()
        {
            ActsById.Clear();
            PlayDaysByNumber.Clear();
            MainQuestsById.Clear();
            MajorChoicesById.Clear();
            EndingsById.Clear();
            OriginsById.Clear();
            OriginQuestsById.Clear();
            FactionArcsById.Clear();
            FactionQuestsById.Clear();
            DistrictArcsById.Clear();
            DistrictQuestsById.Clear();
            RegularsByNpcId.Clear();
            DoorstepEventsById.Clear();
            LedgerPagesById.Clear();
            DistrictTurfById.Clear();
            WeeklyOpsById.Clear();
            AchievementsById.Clear();

            if (ActsCatalog != null)
            {
                foreach (var act in ActsCatalog.Acts)
                {
                    if (!string.IsNullOrEmpty(act.Id)) ActsById[act.Id] = act;
                }
                foreach (var day in ActsCatalog.RealPlayDays)
                {
                    PlayDaysByNumber[day.Day] = day;
                }
            }

            if (MainQuestsCatalog != null)
            {
                foreach (var quest in MainQuestsCatalog.Quests)
                {
                    if (!string.IsNullOrEmpty(quest.Id)) MainQuestsById[quest.Id] = quest;
                    if (quest.MajorChoice != null && !string.IsNullOrEmpty(quest.MajorChoice.Id))
                    {
                        quest.MajorChoice.QuestId = quest.Id;
                        MajorChoicesById[quest.MajorChoice.Id] = quest.MajorChoice;
                    }
                }
            }

            if (EndingsCatalog != null)
            {
                foreach (var ending in EndingsCatalog.Endings)
                {
                    if (!string.IsNullOrEmpty(ending.Id)) EndingsById[ending.Id] = ending;
                }
            }

            if (OriginsCatalog != null)
            {
                foreach (var origin in OriginsCatalog.Origins)
                {
                    if (!string.IsNullOrEmpty(origin.Id)) OriginsById[origin.Id] = origin;
                    foreach (var q in origin.Quests)
                    {
                        if (!string.IsNullOrEmpty(q.Id)) OriginQuestsById[q.Id] = q;
                    }
                }
            }

            if (FactionsCatalog != null)
            {
                foreach (var arc in FactionsCatalog.FactionArcs)
                {
                    if (!string.IsNullOrEmpty(arc.FactionId)) FactionArcsById[arc.FactionId] = arc;
                    foreach (var q in arc.Quests)
                    {
                        if (!string.IsNullOrEmpty(q.Id)) FactionQuestsById[q.Id] = q;
                    }
                }
            }

            if (DistrictsCatalog != null)
            {
                foreach (var arc in DistrictsCatalog.DistrictArcs)
                {
                    if (!string.IsNullOrEmpty(arc.DistrictId)) DistrictArcsById[arc.DistrictId] = arc;
                    foreach (var q in arc.Quests)
                    {
                        if (!string.IsNullOrEmpty(q.Id)) DistrictQuestsById[q.Id] = q;
                    }
                }
            }

            if (RegularsCatalog != null)
            {
                foreach (var reg in RegularsCatalog.Regulars)
                {
                    if (!string.IsNullOrEmpty(reg.NpcId)) RegularsByNpcId[reg.NpcId] = reg;
                    foreach (var evt in reg.Events)
                    {
                        evt.NpcId = reg.NpcId;
                        if (!string.IsNullOrEmpty(evt.Id)) DoorstepEventsById[evt.Id] = evt;
                    }
                }
            }

            if (LedgerPagesCatalog != null)
            {
                foreach (var page in LedgerPagesCatalog.Pages)
                {
                    if (!string.IsNullOrEmpty(page.Id)) LedgerPagesById[page.Id] = page;
                }
            }

            if (EndgameWeeklyCatalog != null)
            {
                if (EndgameWeeklyCatalog.DynamicTurfControl != null)
                {
                    foreach (var d in EndgameWeeklyCatalog.DynamicTurfControl.Districts)
                    {
                        if (!string.IsNullOrEmpty(d.DistrictId)) DistrictTurfById[d.DistrictId] = d;
                    }
                }
                if (EndgameWeeklyCatalog.WeeklySyndicateOps != null)
                {
                    foreach (var op in EndgameWeeklyCatalog.WeeklySyndicateOps.Templates)
                    {
                        if (!string.IsNullOrEmpty(op.Id)) WeeklyOpsById[op.Id] = op;
                    }
                }
                foreach (var ach in EndgameWeeklyCatalog.Achievements)
                {
                    if (!string.IsNullOrEmpty(ach.Id)) AchievementsById[ach.Id] = ach;
                }
            }
        }
    }

    /// <summary>
    /// Loads and caches all 9 V5 story &amp; endgame JSON files via <see cref="ScheduleIDataLocator"/>
    /// (supporting Assets/_Project/Data, StreamingAssets/Data, and Resources/Data).
    /// </summary>
    public static class StoryDataLoaderV5
    {
        public const string ActsFile = "story/acts.json";
        public const string MainQuestsFile = "story/quests_main.json";
        public const string EndingsFile = "story/endings.json";
        public const string OriginsFile = "story/quests_origins.json";
        public const string FactionsFile = "story/quests_factions.json";
        public const string DistrictsFile = "story/quests_districts.json";
        public const string RegularsFile = "story/quests_regulars.json";
        public const string LedgerPagesFile = "story/ledger_pages.json";
        public const string EndgameWeeklyFile = "story/endgame_weekly.json";

        private static StoryDataBundleV5 _cachedBundle;

        public static bool IsLoaded => _cachedBundle != null && _cachedBundle.IsComplete;
        public static StoryDataBundleV5 CachedBundle => _cachedBundle;

        public static void ClearCache()
        {
            _cachedBundle = null;
        }

        /// <summary>
        /// Loads all 9 V5 story JSON files via <see cref="ScheduleIDataLocator.ReadDataText"/>.
        /// </summary>
        public static StoryDataBundleV5 LoadAll(bool forceReload = false)
        {
            if (!forceReload && _cachedBundle != null)
            {
                return _cachedBundle;
            }

            _cachedBundle = LoadWithReader(ScheduleIDataLocator.ReadDataText);
            return _cachedBundle;
        }

        /// <summary>
        /// Loads all 9 V5 story JSON files from an explicit data root directory (useful for headless tests).
        /// </summary>
        public static StoryDataBundleV5 LoadFromDirectory(string dataRootPath)
        {
            if (string.IsNullOrEmpty(dataRootPath))
            {
                throw new ArgumentException("Data root path must not be null or empty.", nameof(dataRootPath));
            }

            return LoadWithReader(relativePath =>
            {
                string fullPath = Path.Combine(dataRootPath, relativePath);
                return File.Exists(fullPath) ? File.ReadAllText(fullPath) : null;
            });
        }

        private static StoryDataBundleV5 LoadWithReader(Func<string, string> readText)
        {
            var bundle = new StoryDataBundleV5();
            int loaded = 0;

            bundle.ActsCatalog = ParseActs(readText(ActsFile));
            if (bundle.ActsCatalog != null) loaded++;

            bundle.MainQuestsCatalog = ParseMainQuests(readText(MainQuestsFile));
            if (bundle.MainQuestsCatalog != null) loaded++;

            bundle.EndingsCatalog = ParseEndings(readText(EndingsFile));
            if (bundle.EndingsCatalog != null) loaded++;

            bundle.OriginsCatalog = ParseOrigins(readText(OriginsFile));
            if (bundle.OriginsCatalog != null) loaded++;

            bundle.FactionsCatalog = ParseFactions(readText(FactionsFile));
            if (bundle.FactionsCatalog != null) loaded++;

            bundle.DistrictsCatalog = ParseDistricts(readText(DistrictsFile));
            if (bundle.DistrictsCatalog != null) loaded++;

            bundle.RegularsCatalog = ParseRegulars(readText(RegularsFile));
            if (bundle.RegularsCatalog != null) loaded++;

            bundle.LedgerPagesCatalog = ParseLedgerPages(readText(LedgerPagesFile));
            if (bundle.LedgerPagesCatalog != null) loaded++;

            bundle.EndgameWeeklyCatalog = ParseEndgameWeekly(readText(EndgameWeeklyFile));
            if (bundle.EndgameWeeklyCatalog != null) loaded++;

            bundle.LoadedCatalogCount = loaded;
            bundle.RebuildIndices();
            return bundle;
        }

        public static ActsCatalogV5 LoadActs() => ParseActs(ScheduleIDataLocator.ReadDataText(ActsFile));
        public static MainQuestsCatalogV5 LoadMainQuests() => ParseMainQuests(ScheduleIDataLocator.ReadDataText(MainQuestsFile));
        public static EndingsCatalogV5 LoadEndings() => ParseEndings(ScheduleIDataLocator.ReadDataText(EndingsFile));
        public static OriginsCatalogV5 LoadOrigins() => ParseOrigins(ScheduleIDataLocator.ReadDataText(OriginsFile));
        public static FactionsCatalogV5 LoadFactions() => ParseFactions(ScheduleIDataLocator.ReadDataText(FactionsFile));
        public static DistrictsCatalogV5 LoadDistricts() => ParseDistricts(ScheduleIDataLocator.ReadDataText(DistrictsFile));
        public static RegularsCatalogV5 LoadRegulars() => ParseRegulars(ScheduleIDataLocator.ReadDataText(RegularsFile));
        public static LedgerPagesCatalogV5 LoadLedgerPages() => ParseLedgerPages(ScheduleIDataLocator.ReadDataText(LedgerPagesFile));
        public static EndgameWeeklyCatalogV5 LoadEndgameWeekly() => ParseEndgameWeekly(ScheduleIDataLocator.ReadDataText(EndgameWeeklyFile));

        #region Parsers

        public static ActsCatalogV5 ParseActs(string json)
        {
            var root = SimpleJson.DeserializeObject(json);
            if (root == null) return null;

            var catalog = new ActsCatalogV5
            {
                Version = SimpleJson.GetString(root, "version"),
                CampaignTitleKey = SimpleJson.GetString(root, "campaignTitleKey"),
                CampaignTitleEn = SimpleJson.GetString(root, "campaignTitleEn"),
                CampaignTitleVi = SimpleJson.GetString(root, "campaignTitleVi"),
                TotalPlayDays = SimpleJson.GetInt(root, "totalPlayDays", 7)
            };

            var estMain = GetDict(root, "estimatedMainHours");
            if (estMain != null)
            {
                catalog.EstimatedMainHoursMin = SimpleJson.GetInt(estMain, "min");
                catalog.EstimatedMainHoursMax = SimpleJson.GetInt(estMain, "max");
            }

            var estTotal = GetDict(root, "estimatedTotalWithEndgameHours");
            if (estTotal != null)
            {
                catalog.EstimatedTotalWithEndgameHoursMin = SimpleJson.GetInt(estTotal, "min");
                catalog.EstimatedTotalWithEndgameHoursMax = SimpleJson.GetInt(estTotal, "max");
            }

            foreach (var obj in GetObjectList(root, "acts"))
            {
                catalog.Acts.Add(new StoryActData
                {
                    Id = SimpleJson.GetString(obj, "id"),
                    Order = SimpleJson.GetInt(obj, "order"),
                    TitleKey = SimpleJson.GetString(obj, "titleKey"),
                    TitleEn = SimpleJson.GetString(obj, "titleEn"),
                    TitleVi = SimpleJson.GetString(obj, "titleVi"),
                    SubtitleKey = SimpleJson.GetString(obj, "subtitleKey"),
                    Days = GetIntList(obj, "days"),
                    QuestIds = GetStringList(obj, "questIds"),
                    SummaryKey = SimpleJson.GetString(obj, "summaryKey"),
                    UnlocksDistricts = GetStringList(obj, "unlocksDistricts"),
                    UnlocksFeatures = GetStringList(obj, "unlocksFeatures")
                });
            }

            foreach (var obj in GetObjectList(root, "realPlayDays"))
            {
                var dayData = new RealPlayDayData
                {
                    Day = SimpleJson.GetInt(obj, "day"),
                    Id = SimpleJson.GetString(obj, "id"),
                    ActIds = GetStringList(obj, "actIds"),
                    TitleKey = SimpleJson.GetString(obj, "titleKey"),
                    TitleEn = SimpleJson.GetString(obj, "titleEn"),
                    TitleVi = SimpleJson.GetString(obj, "titleVi"),
                    DominantTone = SimpleJson.GetString(obj, "dominantTone"),
                    QuestIds = GetStringList(obj, "questIds"),
                    SetPieceQuestId = SimpleJson.GetString(obj, "setPieceQuestId"),
                    SetPieceKey = SimpleJson.GetString(obj, "setPieceKey"),
                    CliffhangerKey = SimpleJson.GetString(obj, "cliffhangerKey")
                };

                var estHours = GetDict(obj, "estimatedHours");
                if (estHours != null)
                {
                    dayData.EstimatedHoursMin = SimpleJson.GetInt(estHours, "min");
                    dayData.EstimatedHoursMax = SimpleJson.GetInt(estHours, "max");
                }

                foreach (var lockObj in GetObjectList(obj, "pacingLocks"))
                {
                    dayData.PacingLocks.Add(new PacingLockData
                    {
                        Type = SimpleJson.GetString(lockObj, "type"),
                        Target = SimpleJson.GetFloat(lockObj, "target"),
                        DescKey = SimpleJson.GetString(lockObj, "descKey")
                    });
                }

                catalog.RealPlayDays.Add(dayData);
            }

            return catalog;
        }

        public static MainQuestsCatalogV5 ParseMainQuests(string json)
        {
            var root = SimpleJson.DeserializeObject(json);
            if (root == null) return null;

            var catalog = new MainQuestsCatalogV5
            {
                Version = SimpleJson.GetString(root, "version"),
                TotalMainQuests = SimpleJson.GetInt(root, "totalMainQuests"),
                EntryQuestId = SimpleJson.GetString(root, "entryQuestId", "M01"),
                FinaleQuestId = SimpleJson.GetString(root, "finaleQuestId", "M48"),
                MajorChoiceCount = SimpleJson.GetInt(root, "majorChoiceCount", 12)
            };

            foreach (var obj in GetObjectList(root, "quests"))
            {
                var quest = new MainQuestData
                {
                    Id = SimpleJson.GetString(obj, "id"),
                    Day = SimpleJson.GetInt(obj, "day", 1),
                    Act = SimpleJson.GetString(obj, "act"),
                    TitleKey = SimpleJson.GetString(obj, "titleKey"),
                    TitleEn = SimpleJson.GetString(obj, "titleEn"),
                    TitleVi = SimpleJson.GetString(obj, "titleVi"),
                    SummaryKey = SimpleJson.GetString(obj, "summaryKey"),
                    SummaryEn = SimpleJson.GetString(obj, "summaryEn"),
                    SummaryVi = SimpleJson.GetString(obj, "summaryVi"),
                    PrerequisiteQuestIds = GetStringList(obj, "prerequisiteQuestIds"),
                    NextQuestIds = GetStringList(obj, "nextQuestIds"),
                    IsSetPiece = SimpleJson.GetBool(obj, "isSetPiece"),
                    IsCliffhanger = SimpleJson.GetBool(obj, "isCliffhanger"),
                    DialogueId = SimpleJson.GetString(obj, "dialogueId"),
                    MajorChoiceId = SimpleJson.GetString(obj, "majorChoiceId"),
                    Rewards = ParseQuestRewards(GetDict(obj, "rewards")),
                    UnlocksDistricts = GetStringList(obj, "unlocksDistricts"),
                    UnlocksFeatures = GetStringList(obj, "unlocksFeatures")
                };

                foreach (var objDict in GetObjectList(obj, "objectives"))
                {
                    quest.Objectives.Add(new QuestObjectiveData
                    {
                        Id = SimpleJson.GetString(objDict, "id"),
                        Type = SimpleJson.GetString(objDict, "type"),
                        Location = SimpleJson.GetString(objDict, "location"),
                        Target = SimpleJson.GetString(objDict, "target"),
                        MinigameId = SimpleJson.GetString(objDict, "minigameId"),
                        NpcId = SimpleJson.GetString(objDict, "npcId"),
                        Count = SimpleJson.GetInt(objDict, "count", 1),
                        DescKey = SimpleJson.GetString(objDict, "descKey")
                    });
                }

                var choiceDict = GetDict(obj, "majorChoice");
                if (choiceDict != null)
                {
                    var choice = new MajorChoiceData
                    {
                        Id = SimpleJson.GetString(choiceDict, "id"),
                        QuestId = quest.Id,
                        TitleKey = SimpleJson.GetString(choiceDict, "titleKey")
                    };

                    foreach (var optDict in GetObjectList(choiceDict, "options"))
                    {
                        choice.Options.Add(new MajorChoiceOptionData
                        {
                            Id = SimpleJson.GetString(optDict, "id"),
                            LabelKey = SimpleJson.GetString(optDict, "labelKey"),
                            SetsFlags = GetStringList(optDict, "setsFlags"),
                            Reputation = GetIntDict(optDict, "reputation"),
                            Trust = GetIntDict(optDict, "trust"),
                            BonusCleanCash = SimpleJson.GetInt(optDict, "bonusCleanCash"),
                            BonusDirtyCash = SimpleJson.GetInt(optDict, "bonusDirtyCash")
                        });
                    }

                    quest.MajorChoice = choice;
                }

                catalog.Quests.Add(quest);
            }

            return catalog;
        }

        public static EndingsCatalogV5 ParseEndings(string json)
        {
            var root = SimpleJson.DeserializeObject(json);
            if (root == null) return null;

            var catalog = new EndingsCatalogV5
            {
                Version = SimpleJson.GetString(root, "version"),
                TotalEndings = SimpleJson.GetInt(root, "totalEndings", 8),
                MainEndingCount = SimpleJson.GetInt(root, "mainEndingCount", 6),
                SecretEndingCount = SimpleJson.GetInt(root, "secretEndingCount", 2),
                PostGameFreeplayEnabled = SimpleJson.GetBool(root, "postGameFreeplayEnabled", true)
            };

            foreach (var obj in GetObjectList(root, "endings"))
            {
                catalog.Endings.Add(new StoryEndingData
                {
                    Id = SimpleJson.GetString(obj, "id"),
                    Category = SimpleJson.GetString(obj, "category"),
                    Order = SimpleJson.GetInt(obj, "order"),
                    TitleKey = SimpleJson.GetString(obj, "titleKey"),
                    TitleEn = SimpleJson.GetString(obj, "titleEn"),
                    TitleVi = SimpleJson.GetString(obj, "titleVi"),
                    EpilogueKey = SimpleJson.GetString(obj, "epilogueKey"),
                    EpilogueEn = SimpleJson.GetString(obj, "epilogueEn"),
                    EpilogueVi = SimpleJson.GetString(obj, "epilogueVi"),
                    RequiredFlags = GetStringList(obj, "requiredFlags"),
                    AnyOfFlags = GetStringList(obj, "anyOfFlags"),
                    ForbiddenFlags = GetStringList(obj, "forbiddenFlags"),
                    RequiredTrust = GetIntDict(obj, "requiredTrust"),
                    RequiredLedgerPages = SimpleJson.GetInt(obj, "requiredLedgerPages"),
                    RequiredFame = SimpleJson.GetInt(obj, "requiredFame"),
                    PostGameUnlocks = GetStringList(obj, "postGameUnlocks")
                });
            }

            return catalog;
        }

        public static OriginsCatalogV5 ParseOrigins(string json)
        {
            var root = SimpleJson.DeserializeObject(json);
            if (root == null) return null;

            var catalog = new OriginsCatalogV5
            {
                Version = SimpleJson.GetString(root, "version"),
                TotalOrigins = SimpleJson.GetInt(root, "totalOrigins", 8),
                TotalOriginQuests = SimpleJson.GetInt(root, "totalOriginQuests", 32)
            };

            foreach (var obj in GetObjectList(root, "origins"))
            {
                var origin = new OriginArcData
                {
                    Id = SimpleJson.GetString(obj, "id"),
                    NameKey = SimpleJson.GetString(obj, "nameKey"),
                    NameEn = SimpleJson.GetString(obj, "nameEn"),
                    NameVi = SimpleJson.GetString(obj, "nameVi"),
                    MentorNpcId = SimpleJson.GetString(obj, "mentorNpcId"),
                    HomeDistrictId = SimpleJson.GetString(obj, "homeDistrictId"),
                    DialogueId = SimpleJson.GetString(obj, "dialogueId")
                };

                var perkDict = GetDict(obj, "startingPerk");
                if (perkDict != null)
                {
                    origin.StartingPerk.PerkKey = SimpleJson.GetString(perkDict, "perkKey");
                    foreach (var kv in perkDict)
                    {
                        if (string.Equals(kv.Key, "perkKey", StringComparison.OrdinalIgnoreCase) || kv.Value == null)
                            continue;

                        if (kv.Value is bool b)
                        {
                            origin.StartingPerk.BoolModifiers[kv.Key] = b;
                        }
                        else if (kv.Value is long l)
                        {
                            origin.StartingPerk.NumericModifiers[kv.Key] = l;
                        }
                        else if (kv.Value is double d)
                        {
                            origin.StartingPerk.NumericModifiers[kv.Key] = (float)d;
                        }
                    }
                }

                foreach (var qObj in GetObjectList(obj, "quests"))
                {
                    origin.Quests.Add(new OriginQuestData
                    {
                        Id = SimpleJson.GetString(qObj, "id"),
                        OriginId = SimpleJson.GetString(qObj, "originId", origin.Id),
                        Step = SimpleJson.GetInt(qObj, "step"),
                        ActHook = SimpleJson.GetString(qObj, "actHook"),
                        TitleKey = SimpleJson.GetString(qObj, "titleKey"),
                        TitleEn = SimpleJson.GetString(qObj, "titleEn"),
                        TitleVi = SimpleJson.GetString(qObj, "titleVi"),
                        SummaryKey = SimpleJson.GetString(qObj, "summaryKey"),
                        SummaryEn = SimpleJson.GetString(qObj, "summaryEn"),
                        SummaryVi = SimpleJson.GetString(qObj, "summaryVi"),
                        MentorNpcId = SimpleJson.GetString(qObj, "mentorNpcId"),
                        DistrictId = SimpleJson.GetString(qObj, "districtId"),
                        PrerequisiteQuestIds = GetStringList(qObj, "prerequisiteQuestIds"),
                        NextQuestIds = GetStringList(qObj, "nextQuestIds"),
                        Rewards = ParseQuestRewards(GetDict(qObj, "rewards"))
                    });
                }

                catalog.Origins.Add(origin);
            }

            return catalog;
        }

        public static FactionsCatalogV5 ParseFactions(string json)
        {
            var root = SimpleJson.DeserializeObject(json);
            if (root == null) return null;

            var catalog = new FactionsCatalogV5
            {
                Version = SimpleJson.GetString(root, "version"),
                TotalFactionArcs = SimpleJson.GetInt(root, "totalFactionArcs", 7),
                TotalFactionQuests = SimpleJson.GetInt(root, "totalFactionQuests", 42),
                ReputationMilestones = GetIntList(root, "reputationMilestones")
            };

            foreach (var obj in GetObjectList(root, "factionArcs"))
            {
                var arc = new FactionArcData
                {
                    FactionId = SimpleJson.GetString(obj, "factionId"),
                    NameKey = SimpleJson.GetString(obj, "nameKey"),
                    NameEn = SimpleJson.GetString(obj, "nameEn"),
                    NameVi = SimpleJson.GetString(obj, "nameVi"),
                    BossNpcId = SimpleJson.GetString(obj, "bossNpcId"),
                    HqDistrictId = SimpleJson.GetString(obj, "hqDistrictId"),
                    ReputationMilestones = GetIntList(obj, "reputationMilestones")
                };

                var unlocksDict = GetDict(obj, "finalUnlocks");
                if (unlocksDict != null)
                {
                    arc.FinalUnlocks = new FactionFinalUnlocksData
                    {
                        ExclusiveFormula = SimpleJson.GetString(unlocksDict, "exclusiveFormula"),
                        T4Machine = SimpleJson.GetString(unlocksDict, "t4Machine"),
                        CustomVehicle = SimpleJson.GetString(unlocksDict, "customVehicle")
                    };
                }

                foreach (var qObj in GetObjectList(obj, "quests"))
                {
                    arc.Quests.Add(new FactionQuestData
                    {
                        Id = SimpleJson.GetString(qObj, "id"),
                        FactionId = SimpleJson.GetString(qObj, "factionId", arc.FactionId),
                        Step = SimpleJson.GetInt(qObj, "step"),
                        RequiredReputation = SimpleJson.GetInt(qObj, "requiredReputation"),
                        TitleKey = SimpleJson.GetString(qObj, "titleKey"),
                        TitleEn = SimpleJson.GetString(qObj, "titleEn"),
                        TitleVi = SimpleJson.GetString(qObj, "titleVi"),
                        SummaryKey = SimpleJson.GetString(qObj, "summaryKey"),
                        SummaryEn = SimpleJson.GetString(qObj, "summaryEn"),
                        BossNpcId = SimpleJson.GetString(qObj, "bossNpcId"),
                        DistrictId = SimpleJson.GetString(qObj, "districtId"),
                        PrerequisiteQuestIds = GetStringList(qObj, "prerequisiteQuestIds"),
                        NextQuestIds = GetStringList(qObj, "nextQuestIds"),
                        Rewards = ParseQuestRewards(GetDict(qObj, "rewards"))
                    });
                }

                catalog.FactionArcs.Add(arc);
            }

            return catalog;
        }

        public static DistrictsCatalogV5 ParseDistricts(string json)
        {
            var root = SimpleJson.DeserializeObject(json);
            if (root == null) return null;

            var catalog = new DistrictsCatalogV5
            {
                Version = SimpleJson.GetString(root, "version"),
                TotalDistrictArcs = SimpleJson.GetInt(root, "totalDistrictArcs", 16),
                TotalDistrictQuests = SimpleJson.GetInt(root, "totalDistrictQuests", 48)
            };

            foreach (var obj in GetObjectList(root, "districtArcs"))
            {
                var arc = new DistrictArcData
                {
                    DistrictId = SimpleJson.GetString(obj, "districtId"),
                    NameKey = SimpleJson.GetString(obj, "nameKey"),
                    NameEn = SimpleJson.GetString(obj, "nameEn"),
                    NameVi = SimpleJson.GetString(obj, "nameVi"),
                    ContactNpcId = SimpleJson.GetString(obj, "contactNpcId")
                };

                foreach (var qObj in GetObjectList(obj, "quests"))
                {
                    arc.Quests.Add(new DistrictQuestData
                    {
                        Id = SimpleJson.GetString(qObj, "id"),
                        DistrictId = SimpleJson.GetString(qObj, "districtId", arc.DistrictId),
                        Step = SimpleJson.GetInt(qObj, "step"),
                        TitleKey = SimpleJson.GetString(qObj, "titleKey"),
                        TitleEn = SimpleJson.GetString(qObj, "titleEn"),
                        TitleVi = SimpleJson.GetString(qObj, "titleVi"),
                        SummaryKey = SimpleJson.GetString(qObj, "summaryKey"),
                        SummaryEn = SimpleJson.GetString(qObj, "summaryEn"),
                        ContactNpcId = SimpleJson.GetString(qObj, "contactNpcId"),
                        PrerequisiteQuestIds = GetStringList(qObj, "prerequisiteQuestIds"),
                        NextQuestIds = GetStringList(qObj, "nextQuestIds"),
                        SetsFlags = GetStringList(qObj, "setsFlags"),
                        Rewards = ParseQuestRewards(GetDict(qObj, "rewards"))
                    });
                }

                catalog.DistrictArcs.Add(arc);
            }

            return catalog;
        }

        public static RegularsCatalogV5 ParseRegulars(string json)
        {
            var root = SimpleJson.DeserializeObject(json);
            if (root == null) return null;

            var catalog = new RegularsCatalogV5
            {
                Version = SimpleJson.GetString(root, "version"),
                TotalRegulars = SimpleJson.GetInt(root, "totalRegulars", 12),
                TotalDoorstepEvents = SimpleJson.GetInt(root, "totalDoorstepEvents", 41)
            };

            foreach (var obj in GetObjectList(root, "regulars"))
            {
                var reg = new RegularCustomerData
                {
                    NpcId = SimpleJson.GetString(obj, "npcId"),
                    NameKey = SimpleJson.GetString(obj, "nameKey"),
                    NameEn = SimpleJson.GetString(obj, "nameEn"),
                    NameVi = SimpleJson.GetString(obj, "nameVi"),
                    IsAdult = SimpleJson.GetBool(obj, "isAdult", true),
                    DistrictId = SimpleJson.GetString(obj, "districtId"),
                    Occupation = SimpleJson.GetString(obj, "occupation"),
                    FavoriteEffects = GetStringList(obj, "favoriteEffects"),
                    DialogueId = SimpleJson.GetString(obj, "dialogueId")
                };

                foreach (var eObj in GetObjectList(obj, "events"))
                {
                    var rewDict = GetDict(eObj, "rewards");
                    reg.Events.Add(new DoorstepEventData
                    {
                        Id = SimpleJson.GetString(eObj, "id"),
                        NpcId = reg.NpcId,
                        Step = SimpleJson.GetInt(eObj, "step"),
                        RequiredTrust = SimpleJson.GetInt(eObj, "requiredTrust"),
                        TitleKey = SimpleJson.GetString(eObj, "titleKey"),
                        TitleEn = SimpleJson.GetString(eObj, "titleEn"),
                        DescKey = SimpleJson.GetString(eObj, "descKey"),
                        DescVi = SimpleJson.GetString(eObj, "descVi"),
                        TriggerType = SimpleJson.GetString(eObj, "triggerType"),
                        Rewards = new DoorstepEventRewardData
                        {
                            DirtyCash = SimpleJson.GetInt(rewDict, "dirtyCash"),
                            TrustDelta = SimpleJson.GetInt(rewDict, "trustDelta"),
                            FameDelta = SimpleJson.GetInt(rewDict, "fameDelta")
                        }
                    });
                }

                catalog.Regulars.Add(reg);
            }

            return catalog;
        }

        public static LedgerPagesCatalogV5 ParseLedgerPages(string json)
        {
            var root = SimpleJson.DeserializeObject(json);
            if (root == null) return null;

            var catalog = new LedgerPagesCatalogV5
            {
                Version = SimpleJson.GetString(root, "version"),
                TotalPages = SimpleJson.GetInt(root, "totalPages", 12),
                GoldenEndingRequiredPages = SimpleJson.GetInt(root, "goldenEndingRequiredPages", 12)
            };

            foreach (var obj in GetObjectList(root, "pages"))
            {
                catalog.Pages.Add(new LedgerPageData
                {
                    Id = SimpleJson.GetString(obj, "id"),
                    PageNumber = SimpleJson.GetInt(obj, "pageNumber"),
                    DistrictId = SimpleJson.GetString(obj, "districtId"),
                    DiscoveryMethod = SimpleJson.GetString(obj, "discoveryMethod"),
                    PuzzleHintKey = SimpleJson.GetString(obj, "puzzleHintKey"),
                    PuzzleHintEn = SimpleJson.GetString(obj, "puzzleHintEn"),
                    TitleKey = SimpleJson.GetString(obj, "titleKey"),
                    TitleEn = SimpleJson.GetString(obj, "titleEn"),
                    TitleVi = SimpleJson.GetString(obj, "titleVi"),
                    LoreTextKey = SimpleJson.GetString(obj, "loreTextKey"),
                    LoreTextEn = SimpleJson.GetString(obj, "loreTextEn"),
                    LoreTextVi = SimpleJson.GetString(obj, "loreTextVi"),
                    ImplicatedNpcIds = GetStringList(obj, "implicatedNpcIds"),
                    JournalAppSection = SimpleJson.GetString(obj, "journalAppSection")
                });
            }

            return catalog;
        }

        public static EndgameWeeklyCatalogV5 ParseEndgameWeekly(string json)
        {
            var root = SimpleJson.DeserializeObject(json);
            if (root == null) return null;

            var catalog = new EndgameWeeklyCatalogV5
            {
                Version = SimpleJson.GetString(root, "version"),
                LoopDurationWeeks = SimpleJson.GetInt(root, "loopDurationWeeks", 4),
                TotalAchievements = SimpleJson.GetInt(root, "totalAchievements", 84)
            };

            var estEnd = GetDict(root, "estimatedEndgameHours");
            if (estEnd != null)
            {
                catalog.EstimatedEndgameHoursMin = SimpleJson.GetInt(estEnd, "min");
                catalog.EstimatedEndgameHoursMax = SimpleJson.GetInt(estEnd, "max");
            }

            var turfDict = GetDict(root, "dynamicTurfControl");
            if (turfDict != null)
            {
                catalog.DynamicTurfControl.TotalDistricts = SimpleJson.GetInt(turfDict, "totalDistricts", 16);
                catalog.DynamicTurfControl.VictoryThresholdPercent = SimpleJson.GetFloat(turfDict, "victoryThresholdPercent", 100f);
                catalog.DynamicTurfControl.WeeklyTickEventsPerDistrict = SimpleJson.GetInt(turfDict, "weeklyTickEventsPerDistrict", 2);

                foreach (var dObj in GetObjectList(turfDict, "districts"))
                {
                    var rangeDict = GetDict(dObj, "influenceRange");
                    var slotsDict = GetDict(dObj, "defenseSlots");
                    catalog.DynamicTurfControl.Districts.Add(new DistrictTurfConfigData
                    {
                        DistrictId = SimpleJson.GetString(dObj, "districtId"),
                        InitialController = SimpleJson.GetString(dObj, "initialController"),
                        InfluenceMin = rangeDict != null ? SimpleJson.GetFloat(rangeDict, "min", 0f) : 0f,
                        InfluenceMax = rangeDict != null ? SimpleJson.GetFloat(rangeDict, "max", 100f) : 100f,
                        WeeklyTributeDirtyCash = SimpleJson.GetInt(dObj, "weeklyTributeDirtyCash"),
                        BasePolicePresence = SimpleJson.GetFloat(dObj, "basePolicePresence"),
                        ContestEvents = GetStringList(dObj, "contestEvents"),
                        DefenseSlots = new DistrictDefenseSlotsData
                        {
                            ShiftManagers = SimpleJson.GetInt(slotsDict, "shiftManagers", 1),
                            Guards = SimpleJson.GetInt(slotsDict, "guards", 2),
                            ExclusiveContracts = SimpleJson.GetInt(slotsDict, "exclusiveContracts", 2)
                        }
                    });
                }
            }

            var opsDict = GetDict(root, "weeklySyndicateOps");
            if (opsDict != null)
            {
                catalog.WeeklySyndicateOps.OpsPerWeek = SimpleJson.GetInt(opsDict, "opsPerWeek", 3);
                catalog.WeeklySyndicateOps.ScalingDifficultyPerWeek = SimpleJson.GetFloat(opsDict, "scalingDifficultyPerWeek", 0.15f);

                foreach (var opObj in GetObjectList(opsDict, "templates"))
                {
                    var rewDict = GetDict(opObj, "rewards");
                    catalog.WeeklySyndicateOps.Templates.Add(new WeeklyOpTemplateData
                    {
                        Id = SimpleJson.GetString(opObj, "id"),
                        TitleKey = SimpleJson.GetString(opObj, "titleKey"),
                        TitleEn = SimpleJson.GetString(opObj, "titleEn"),
                        TitleVi = SimpleJson.GetString(opObj, "titleVi"),
                        DifficultyTier = SimpleJson.GetInt(opObj, "difficultyTier", 1),
                        DistrictId = SimpleJson.GetString(opObj, "districtId"),
                        RequiredVehicles = GetStringList(opObj, "requiredVehicles"),
                        RequiredMinigames = GetStringList(opObj, "requiredMinigames"),
                        Objectives = GetStringList(opObj, "objectives"),
                        Rewards = new WeeklyOpRewardsData
                        {
                            CleanCash = SimpleJson.GetInt(rewDict, "cleanCash"),
                            DirtyCash = SimpleJson.GetInt(rewDict, "dirtyCash"),
                            Fame = SimpleJson.GetInt(rewDict, "fame"),
                            HeatReset = SimpleJson.GetBool(rewDict, "heatReset"),
                            ExclusiveRewardPool = GetStringList(rewDict, "exclusiveRewardPool")
                        }
                    });
                }
            }

            var auditDict = GetDict(root, "monthlyTaxAudit");
            if (auditDict != null)
            {
                var passDict = GetDict(auditDict, "passRewards");
                var failDict = GetDict(auditDict, "failPenalties");
                var survDict = GetDict(auditDict, "survivalModeModifiers");

                catalog.MonthlyTaxAudit = new MonthlyTaxAuditConfigData
                {
                    CycleDays = SimpleJson.GetInt(auditDict, "cycleDays", 28),
                    WarningDaysBefore = SimpleJson.GetInt(auditDict, "warningDaysBefore", 3),
                    MinFrontBusinessesForLateEmpire = SimpleJson.GetInt(auditDict, "minFrontBusinessesForLateEmpire", 5),
                    MaxSafeAuditRisk = SimpleJson.GetFloat(auditDict, "maxSafeAuditRisk", 0.65f),
                    MinigameId = SimpleJson.GetString(auditDict, "minigameId", "mg_ledger_audit"),
                    PassAuditImmunityDays = SimpleJson.GetInt(passDict, "auditImmunityDays", 14),
                    PassCleanCashBonusMultiplier = SimpleJson.GetFloat(passDict, "cleanCashBonusMultiplier", 1.1f),
                    PassFame = SimpleJson.GetInt(passDict, "fame", 15),
                    FailFinePercentOfBank = SimpleJson.GetFloat(failDict, "finePercentOfBank", 0.25f),
                    FailEvidenceAdded = SimpleJson.GetInt(failDict, "evidenceAdded", 35),
                    FailFrontFreezeDays = SimpleJson.GetInt(failDict, "frontFreezeDays", 3),
                    SurvivalHungerEnabled = SimpleJson.GetBool(survDict, "hungerEnabled", true),
                    SurvivalAuditRiskMultiplier = SimpleJson.GetFloat(survDict, "auditRiskMultiplier", 1.35f),
                    SurvivalHeatDecayMultiplier = SimpleJson.GetFloat(survDict, "heatDecayMultiplier", 0.65f),
                    SurvivalWorkerPermadeath = SimpleJson.GetBool(survDict, "workerPermadeath", true)
                };
            }

            foreach (var achObj in GetObjectList(root, "achievements"))
            {
                catalog.Achievements.Add(new AchievementData
                {
                    Id = SimpleJson.GetString(achObj, "id"),
                    Category = SimpleJson.GetString(achObj, "category"),
                    TitleKey = SimpleJson.GetString(achObj, "titleKey"),
                    TitleEn = SimpleJson.GetString(achObj, "titleEn"),
                    TitleVi = SimpleJson.GetString(achObj, "titleVi"),
                    DescKey = SimpleJson.GetString(achObj, "descKey"),
                    DescEn = SimpleJson.GetString(achObj, "descEn"),
                    SetsFlags = GetStringList(achObj, "setsFlags"),
                    Points = SimpleJson.GetInt(achObj, "points", 15)
                });
            }

            return catalog;
        }

        private static QuestRewardData ParseQuestRewards(Dictionary<string, object> dict)
        {
            var rewards = new QuestRewardData();
            if (dict == null) return rewards;

            rewards.CleanCash = SimpleJson.GetInt(dict, "cleanCash");
            rewards.DirtyCash = SimpleJson.GetInt(dict, "dirtyCash");
            rewards.Fame = SimpleJson.GetInt(dict, "fame");
            rewards.Items = GetStringList(dict, "items");
            rewards.Trust = GetIntDict(dict, "trust");
            rewards.Reputation = GetIntDict(dict, "reputation");
            rewards.UnlockItem = SimpleJson.GetString(dict, "unlockItem");
            rewards.CollectibleId = SimpleJson.GetString(dict, "collectibleId");
            return rewards;
        }

        #endregion

        #region JSON Helper Utilities

        internal static Dictionary<string, object> GetDict(Dictionary<string, object> parent, string key)
        {
            if (parent == null || !parent.TryGetValue(key, out var value)) return null;
            return value as Dictionary<string, object>;
        }

        internal static List<Dictionary<string, object>> GetObjectList(Dictionary<string, object> parent, string key)
        {
            var result = new List<Dictionary<string, object>>();
            if (parent == null || !parent.TryGetValue(key, out var value)) return result;
            if (value is List<object> list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] is Dictionary<string, object> dict)
                    {
                        result.Add(dict);
                    }
                }
            }
            return result;
        }

        internal static List<string> GetStringList(Dictionary<string, object> parent, string key)
        {
            var result = new List<string>();
            if (parent == null || !parent.TryGetValue(key, out var value)) return result;
            if (value is List<object> list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] != null)
                    {
                        result.Add(list[i].ToString());
                    }
                }
            }
            return result;
        }

        internal static List<int> GetIntList(Dictionary<string, object> parent, string key)
        {
            var result = new List<int>();
            if (parent == null || !parent.TryGetValue(key, out var value)) return result;
            if (value is List<object> list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var item = list[i];
                    if (item is long l) result.Add((int)l);
                    else if (item is double d) result.Add((int)d);
                    else if (item != null && int.TryParse(item.ToString(), out var parsed)) result.Add(parsed);
                }
            }
            return result;
        }

        internal static Dictionary<string, int> GetIntDict(Dictionary<string, object> parent, string key)
        {
            var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var dict = GetDict(parent, key);
            if (dict == null) return result;

            foreach (var kv in dict)
            {
                if (kv.Value is long l) result[kv.Key] = (int)l;
                else if (kv.Value is double d) result[kv.Key] = (int)d;
                else if (kv.Value != null && int.TryParse(kv.Value.ToString(), out var parsed)) result[kv.Key] = parsed;
            }
            return result;
        }

        #endregion
    }
}
