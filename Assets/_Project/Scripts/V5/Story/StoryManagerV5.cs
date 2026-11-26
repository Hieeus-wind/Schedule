using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ScheduleI.Core;
using UnityEngine;

namespace ScheduleI.V5.Story
{
    /// <summary>
    /// Snapshot of a co-op group vote tally for a major story choice.
    /// </summary>
    [Serializable]
    public sealed class CoopVoteResolution
    {
        public string ChoiceId;
        public int TotalVotes;
        public string WinningOption;
        public int WinningVoteCount;
        public bool IsSplit;
        public bool IsDeepSplit;
        public Dictionary<string, int> Tally = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Runtime progress record for a single quest's objectives.
    /// </summary>
    [Serializable]
    public sealed class QuestProgressSnapshot
    {
        public string QuestId;
        public bool IsActive;
        public bool IsCompleted;
        public int CompletedObjectivesCount;
        public int TotalObjectivesCount;
        public List<string> CompletedObjectiveIds = new List<string>();
    }

    /// <summary>
    /// V5 Phase 5 Main Story Director.
    /// Manages Prologue + 5 Acts across 7 Play Days (M01..M48), 12 Major Choices,
    /// Co-op Group Voting (including deep split detection for ending_fractured_blood),
    /// evaluation &amp; triggering of all 6 Main + 2 Secret Endings, Post-Game Freeplay,
    /// and full JSON Save/Load state serialization.
    /// </summary>
    public sealed class StoryManagerV5 : MonoBehaviour
    {
        public const string FlagCrewUnited = "flag_crew_united";
        public const string FlagCrewFractured = "flag_crew_fractured";
        public const string ChoiceCrewUnityId = "choice_12_crew_unity";
        public const string EndingFracturedBloodId = "ending_fractured_blood";

        private static StoryManagerV5 _instance;

        public static StoryManagerV5 Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindFirstObjectByType<StoryManagerV5>();
                }
                return _instance;
            }
        }

        private StoryDataBundleV5 _data;
        private bool _initialized;

        private string _currentActId = "prologue";
        private int _currentPlayDay = 1;
        private string _activeQuestId = string.Empty;
        private string _activeEndingId = string.Empty;
        private bool _postGameFreeplayActive;
        private int _fame;

        private readonly List<string> _activeQuestIds = new List<string>();
        private readonly HashSet<string> _completedQuestIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, HashSet<string>> _completedObjectivesByQuest =
            new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        private readonly HashSet<string> _storyFlags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _recordedMajorChoices =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<string, Dictionary<ulong, string>> _coopVotesByChoice =
            new Dictionary<string, Dictionary<ulong, string>>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _splitVoteChoiceIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<string, int> _npcTrust =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _factionReputation =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        private readonly HashSet<string> _collectedLedgerPageIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _completedArcIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _unlockedDistricts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _unlockedFeatures = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _unlockedEndingIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _postGameUnlocks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Events
        public event Action<MainQuestData> OnQuestStarted;
        public event Action<string, string> OnObjectiveCompleted;
        public event Action<MainQuestData> OnQuestCompleted;
        public event Action<string, string> OnMajorChoiceRecorded;
        public event Action<string, bool> OnStoryFlagChanged;
        public event Action<CoopVoteResolution> OnCoopVoteSubmitted;
        public event Action<string> OnCoopDeepSplitDetected;
        public event Action<StoryEndingData> OnEndingTriggered;
        public event Action OnPostGameFreeplayUnlocked;
        public event Action OnStateRestored;

        // Public Read-Only State
        public StoryDataBundleV5 Data => _data;
        public bool IsInitialized => _initialized;
        public string CurrentActId => _currentActId;
        public int CurrentPlayDay => _currentPlayDay;
        public string ActiveQuestId => _activeQuestId;
        public string ActiveEndingId => _activeEndingId;
        public bool PostGameFreeplayActive => _postGameFreeplayActive;
        public int Fame => _fame;

        public IReadOnlyList<string> ActiveQuestIds => _activeQuestIds;
        public IReadOnlyCollection<string> CompletedQuestIds => _completedQuestIds;
        public IReadOnlyCollection<string> StoryFlags => _storyFlags;
        public IReadOnlyDictionary<string, string> RecordedMajorChoices => _recordedMajorChoices;
        public IReadOnlyCollection<string> CollectedLedgerPageIds => _collectedLedgerPageIds;
        public IReadOnlyCollection<string> CompletedArcIds => _completedArcIds;
        public IReadOnlyCollection<string> UnlockedDistricts => _unlockedDistricts;
        public IReadOnlyCollection<string> UnlockedFeatures => _unlockedFeatures;
        public IReadOnlyCollection<string> UnlockedEndingIds => _unlockedEndingIds;
        public IReadOnlyCollection<string> PostGameUnlocks => _postGameUnlocks;
        public int CoopSplitVoteCount => _splitVoteChoiceIds.Count;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                if (Application.isPlaying) Destroy(gameObject);
                else DestroyImmediate(gameObject);
                return;
            }
            _instance = this;
            Initialize();
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        /// <summary>
        /// Initializes the story director with an optional pre-loaded bundle (otherwise loads via <see cref="StoryDataLoaderV5.LoadAll"/>).
        /// </summary>
        public void Initialize(StoryDataBundleV5 data = null)
        {
            _data = data ?? StoryDataLoaderV5.LoadAll();
            _initialized = _data != null;
        }

        /// <summary>
        /// Resets all campaign progress and starts the Prologue at M01.
        /// </summary>
        public bool StartCampaign()
        {
            EnsureInitialized();
            ResetState();

            string entryQuestId = _data?.MainQuestsCatalog?.EntryQuestId;
            if (string.IsNullOrEmpty(entryQuestId))
            {
                entryQuestId = "M01";
            }

            if (_data != null && _data.ActsById.TryGetValue("prologue", out var prologue))
            {
                ApplyActUnlocks(prologue);
            }

            return StartQuest(entryQuestId);
        }

        /// <summary>
        /// Clears all runtime story state without starting a quest.
        /// </summary>
        public void ResetState()
        {
            _currentActId = "prologue";
            _currentPlayDay = 1;
            _activeQuestId = string.Empty;
            _activeEndingId = string.Empty;
            _postGameFreeplayActive = false;
            _fame = 0;

            _activeQuestIds.Clear();
            _completedQuestIds.Clear();
            _completedObjectivesByQuest.Clear();
            _storyFlags.Clear();
            _recordedMajorChoices.Clear();
            _coopVotesByChoice.Clear();
            _splitVoteChoiceIds.Clear();
            _npcTrust.Clear();
            _factionReputation.Clear();
            _collectedLedgerPageIds.Clear();
            _completedArcIds.Clear();
            _unlockedDistricts.Clear();
            _unlockedFeatures.Clear();
            _unlockedEndingIds.Clear();
            _postGameUnlocks.Clear();
        }

        #region Quest & Objective Progression

        public bool StartQuest(string questId, bool ignorePrerequisites = false)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(questId) || _data == null) return false;
            if (!_data.MainQuestsById.TryGetValue(questId, out var quest)) return false;
            if (_completedQuestIds.Contains(questId)) return false;

            if (!ignorePrerequisites)
            {
                for (int i = 0; i < quest.PrerequisiteQuestIds.Count; i++)
                {
                    if (!_completedQuestIds.Contains(quest.PrerequisiteQuestIds[i]))
                    {
                        return false;
                    }
                }
            }

            if (!_activeQuestIds.Contains(questId))
            {
                _activeQuestIds.Add(questId);
            }

            if (!_completedObjectivesByQuest.ContainsKey(questId))
            {
                _completedObjectivesByQuest[questId] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            _activeQuestId = questId;
            if (!string.IsNullOrEmpty(quest.Act))
            {
                _currentActId = quest.Act;
                if (_data.ActsById.TryGetValue(quest.Act, out var act))
                {
                    ApplyActUnlocks(act);
                }
            }
            if (quest.Day > 0)
            {
                _currentPlayDay = quest.Day;
            }

            OnQuestStarted?.Invoke(quest);
            return true;
        }

        public bool CompleteObjective(string questId, string objectiveId, bool autoCompleteQuest = true)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(questId) || string.IsNullOrEmpty(objectiveId) || _data == null) return false;
            if (!_data.MainQuestsById.TryGetValue(questId, out var quest)) return false;

            bool objectiveExists = false;
            for (int i = 0; i < quest.Objectives.Count; i++)
            {
                if (string.Equals(quest.Objectives[i].Id, objectiveId, StringComparison.OrdinalIgnoreCase))
                {
                    objectiveExists = true;
                    break;
                }
            }
            if (!objectiveExists) return false;

            if (!_activeQuestIds.Contains(questId) && !_completedQuestIds.Contains(questId))
            {
                StartQuest(questId, ignorePrerequisites: true);
            }

            if (!_completedObjectivesByQuest.TryGetValue(questId, out var completedSet))
            {
                completedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                _completedObjectivesByQuest[questId] = completedSet;
            }

            if (!completedSet.Add(objectiveId))
            {
                return false;
            }

            OnObjectiveCompleted?.Invoke(questId, objectiveId);

            if (autoCompleteQuest && quest.Objectives.Count > 0 && completedSet.Count >= quest.Objectives.Count)
            {
                CompleteQuest(questId);
            }

            return true;
        }

        public bool IsObjectiveCompleted(string questId, string objectiveId)
        {
            if (string.IsNullOrEmpty(questId) || string.IsNullOrEmpty(objectiveId)) return false;
            return _completedObjectivesByQuest.TryGetValue(questId, out var set) && set.Contains(objectiveId);
        }

        public QuestProgressSnapshot GetQuestProgress(string questId)
        {
            EnsureInitialized();
            var snapshot = new QuestProgressSnapshot
            {
                QuestId = questId,
                IsActive = _activeQuestIds.Contains(questId),
                IsCompleted = _completedQuestIds.Contains(questId)
            };

            if (_data != null && _data.MainQuestsById.TryGetValue(questId, out var quest))
            {
                snapshot.TotalObjectivesCount = quest.Objectives.Count;
            }

            if (_completedObjectivesByQuest.TryGetValue(questId, out var completed))
            {
                snapshot.CompletedObjectivesCount = completed.Count;
                snapshot.CompletedObjectiveIds.AddRange(completed);
            }

            return snapshot;
        }

        public bool CompleteQuest(string questId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(questId) || _data == null) return false;
            if (!_data.MainQuestsById.TryGetValue(questId, out var quest)) return false;
            if (_completedQuestIds.Contains(questId)) return false;

            _activeQuestIds.Remove(questId);
            _completedQuestIds.Add(questId);

            if (!_completedObjectivesByQuest.TryGetValue(questId, out var set))
            {
                set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                _completedObjectivesByQuest[questId] = set;
            }
            for (int i = 0; i < quest.Objectives.Count; i++)
            {
                if (!string.IsNullOrEmpty(quest.Objectives[i].Id))
                {
                    set.Add(quest.Objectives[i].Id);
                }
            }

            ApplyQuestRewards(quest.Rewards);
            for (int i = 0; i < quest.UnlocksDistricts.Count; i++)
            {
                _unlockedDistricts.Add(quest.UnlocksDistricts[i]);
            }
            for (int i = 0; i < quest.UnlocksFeatures.Count; i++)
            {
                _unlockedFeatures.Add(quest.UnlocksFeatures[i]);
            }

            // Check if entire act is now completed
            if (!string.IsNullOrEmpty(quest.Act) && _data.ActsById.TryGetValue(quest.Act, out var act))
            {
                bool allActQuestsDone = true;
                for (int i = 0; i < act.QuestIds.Count; i++)
                {
                    if (!_completedQuestIds.Contains(act.QuestIds[i]))
                    {
                        allActQuestsDone = false;
                        break;
                    }
                }
                if (allActQuestsDone)
                {
                    _completedArcIds.Add(act.Id);
                }
            }

            OnQuestCompleted?.Invoke(quest);

            // Advance to next quests
            bool startedNext = false;
            for (int i = 0; i < quest.NextQuestIds.Count; i++)
            {
                if (StartQuest(quest.NextQuestIds[i]))
                {
                    startedNext = true;
                }
            }

            if (!startedNext && string.Equals(_activeQuestId, questId, StringComparison.OrdinalIgnoreCase))
            {
                _activeQuestId = _activeQuestIds.Count > 0 ? _activeQuestIds[0] : string.Empty;
            }

            return true;
        }

        public bool IsQuestCompleted(string questId)
        {
            return !string.IsNullOrEmpty(questId) && _completedQuestIds.Contains(questId);
        }

        public bool IsQuestActive(string questId)
        {
            return !string.IsNullOrEmpty(questId) && _activeQuestIds.Contains(questId);
        }

        #endregion

        #region Major Choices & Story Flags

        /// <summary>
        /// Records one of the 12 Major Choices and sets persistent StoryFlags (along with matching option trust/reputation deltas).
        /// <paramref name="branchFlag"/> may be either a flag ID (e.g. "flag_kiko_ally") or an option ID (e.g. "spare_kiko").
        /// </summary>
        public bool RecordMajorChoice(string choiceId, string branchFlag)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(choiceId) || string.IsNullOrEmpty(branchFlag)) return false;

            _recordedMajorChoices[choiceId] = branchFlag;

            MajorChoiceOptionData matchedOption = null;
            if (_data != null && _data.MajorChoicesById.TryGetValue(choiceId, out var choiceData))
            {
                for (int i = 0; i < choiceData.Options.Count; i++)
                {
                    var opt = choiceData.Options[i];
                    if (string.Equals(opt.Id, branchFlag, StringComparison.OrdinalIgnoreCase) ||
                        opt.SetsFlags.Exists(f => string.Equals(f, branchFlag, StringComparison.OrdinalIgnoreCase)))
                    {
                        matchedOption = opt;
                        break;
                    }
                }
            }

            if (matchedOption != null)
            {
                for (int i = 0; i < matchedOption.SetsFlags.Count; i++)
                {
                    SetStoryFlag(matchedOption.SetsFlags[i], true);
                }
                foreach (var kv in matchedOption.Trust)
                {
                    ModifyNpcTrust(kv.Key, kv.Value);
                }
                foreach (var kv in matchedOption.Reputation)
                {
                    ModifyFactionReputation(kv.Key, kv.Value);
                }
            }
            else
            {
                SetStoryFlag(branchFlag, true);
            }

            OnMajorChoiceRecorded?.Invoke(choiceId, branchFlag);
            return true;
        }

        public bool HasRecordedMajorChoice(string choiceId)
        {
            return !string.IsNullOrEmpty(choiceId) && _recordedMajorChoices.ContainsKey(choiceId);
        }

        public string GetRecordedMajorChoice(string choiceId)
        {
            if (string.IsNullOrEmpty(choiceId)) return null;
            return _recordedMajorChoices.TryGetValue(choiceId, out var val) ? val : null;
        }

        public void SetStoryFlag(string flag, bool value = true)
        {
            if (string.IsNullOrEmpty(flag)) return;

            bool changed = value ? _storyFlags.Add(flag) : _storyFlags.Remove(flag);
            if (changed)
            {
                OnStoryFlagChanged?.Invoke(flag, value);
            }
        }

        public bool HasStoryFlag(string flag)
        {
            return !string.IsNullOrEmpty(flag) && _storyFlags.Contains(flag);
        }

        #endregion

        #region Co-op Group Voting

        /// <summary>
        /// Submits or updates a co-op client's vote for a major choice.
        /// Detects split votes and deep splits (unlocking <see cref="EndingFracturedBloodId"/> via <see cref="FlagCrewFractured"/>).
        /// </summary>
        public CoopVoteResolution SubmitCoopVote(ulong clientId, string choiceId, string option)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(choiceId) || string.IsNullOrEmpty(option))
            {
                return new CoopVoteResolution { ChoiceId = choiceId ?? string.Empty };
            }

            if (!_coopVotesByChoice.TryGetValue(choiceId, out var votes))
            {
                votes = new Dictionary<ulong, string>();
                _coopVotesByChoice[choiceId] = votes;
            }

            votes[clientId] = option;
            var resolution = EvaluateCoopVotes(choiceId);

            if (resolution.IsSplit)
            {
                _splitVoteChoiceIds.Add(choiceId);
            }
            else
            {
                _splitVoteChoiceIds.Remove(choiceId);
            }

            // Deep split condition:
            // - 50/50 deadlock (tied top options with >= 2 voters) on any major choice, OR
            // - any split vote on choice_12_crew_unity, OR
            // - accumulated >= 2 split votes across distinct major choices.
            bool isDeadlock = IsDeadlock(resolution);
            bool isUnitySplit = resolution.IsSplit && string.Equals(choiceId, ChoiceCrewUnityId, StringComparison.OrdinalIgnoreCase);
            bool isDeepSplit = isDeadlock || isUnitySplit || _splitVoteChoiceIds.Count >= 2;
            resolution.IsDeepSplit = isDeepSplit;

            if (isDeepSplit)
            {
                SetStoryFlag(FlagCrewFractured, true);
                SetStoryFlag(FlagCrewUnited, false);
                OnCoopDeepSplitDetected?.Invoke(choiceId);
            }

            OnCoopVoteSubmitted?.Invoke(resolution);
            return resolution;
        }

        /// <summary>
        /// Evaluates and optionally commits the winning option of a co-op group vote to <see cref="RecordMajorChoice"/>.
        /// </summary>
        public CoopVoteResolution ResolveCoopVote(string choiceId, bool applyWinningChoice = true)
        {
            EnsureInitialized();
            var resolution = EvaluateCoopVotes(choiceId);
            resolution.IsDeepSplit = IsDeadlock(resolution) ||
                                     (resolution.IsSplit && string.Equals(choiceId, ChoiceCrewUnityId, StringComparison.OrdinalIgnoreCase)) ||
                                     _splitVoteChoiceIds.Count >= 2;

            if (resolution.IsDeepSplit)
            {
                SetStoryFlag(FlagCrewFractured, true);
                SetStoryFlag(FlagCrewUnited, false);
            }

            if (applyWinningChoice && !string.IsNullOrEmpty(resolution.WinningOption))
            {
                RecordMajorChoice(choiceId, resolution.WinningOption);
            }

            return resolution;
        }

        public Dictionary<ulong, string> GetCoopVotes(string choiceId)
        {
            if (string.IsNullOrEmpty(choiceId) || !_coopVotesByChoice.TryGetValue(choiceId, out var votes))
            {
                return new Dictionary<ulong, string>();
            }
            return new Dictionary<ulong, string>(votes);
        }

        private CoopVoteResolution EvaluateCoopVotes(string choiceId)
        {
            var resolution = new CoopVoteResolution { ChoiceId = choiceId ?? string.Empty };
            if (string.IsNullOrEmpty(choiceId) || !_coopVotesByChoice.TryGetValue(choiceId, out var votes) || votes.Count == 0)
            {
                return resolution;
            }

            resolution.TotalVotes = votes.Count;
            foreach (var kv in votes)
            {
                string opt = kv.Value;
                if (!resolution.Tally.TryGetValue(opt, out int count)) count = 0;
                resolution.Tally[opt] = count + 1;
            }

            string bestOption = string.Empty;
            int bestCount = -1;
            foreach (var kv in resolution.Tally)
            {
                if (kv.Value > bestCount || (kv.Value == bestCount && string.CompareOrdinal(kv.Key, bestOption) < 0))
                {
                    bestCount = kv.Value;
                    bestOption = kv.Key;
                }
            }

            resolution.WinningOption = bestOption;
            resolution.WinningVoteCount = bestCount;

            int nonWinningVotes = resolution.TotalVotes - bestCount;
            resolution.IsSplit = resolution.TotalVotes >= 2 &&
                                 resolution.Tally.Count >= 2 &&
                                 nonWinningVotes * 100 >= resolution.TotalVotes * 40;

            return resolution;
        }

        private static bool IsDeadlock(CoopVoteResolution resolution)
        {
            if (resolution == null || resolution.TotalVotes < 2 || resolution.Tally.Count < 2)
            {
                return false;
            }

            int tiedTopCount = 0;
            foreach (var kv in resolution.Tally)
            {
                if (kv.Value == resolution.WinningVoteCount)
                {
                    tiedTopCount++;
                }
            }
            return tiedTopCount >= 2;
        }

        #endregion

        #region Trust, Reputation, Fame, Ledger & Arcs

        public void SetNpcTrust(string npcId, int trust)
        {
            if (string.IsNullOrEmpty(npcId)) return;
            _npcTrust[npcId] = Mathf.Clamp(trust, -100, 100);
        }

        public void ModifyNpcTrust(string npcId, int delta)
        {
            if (string.IsNullOrEmpty(npcId)) return;
            SetNpcTrust(npcId, GetNpcTrust(npcId) + delta);
        }

        public int GetNpcTrust(string npcId)
        {
            if (string.IsNullOrEmpty(npcId)) return 0;
            return _npcTrust.TryGetValue(npcId, out int val) ? val : 0;
        }

        public void SetFactionReputation(string factionId, int reputation)
        {
            if (string.IsNullOrEmpty(factionId)) return;
            _factionReputation[factionId] = Mathf.Clamp(reputation, -100, 100);
        }

        public void ModifyFactionReputation(string factionId, int delta)
        {
            if (string.IsNullOrEmpty(factionId)) return;
            SetFactionReputation(factionId, GetFactionReputation(factionId) + delta);
        }

        public int GetFactionReputation(string factionId)
        {
            if (string.IsNullOrEmpty(factionId)) return 0;
            return _factionReputation.TryGetValue(factionId, out int val) ? val : 0;
        }

        public void SetFame(int fame)
        {
            _fame = Mathf.Max(0, fame);
        }

        public void AddFame(int delta)
        {
            _fame = Mathf.Max(0, _fame + delta);
        }

        public bool RegisterCollectedLedgerPage(string pageId)
        {
            if (string.IsNullOrEmpty(pageId)) return false;
            return _collectedLedgerPageIds.Add(pageId);
        }

        public bool RegisterCompletedArc(string arcId)
        {
            if (string.IsNullOrEmpty(arcId)) return false;
            return _completedArcIds.Add(arcId);
        }

        #endregion

        #region Endings Evaluation & Triggering

        /// <summary>
        /// Evaluates all 8 endings (6 Main + 2 Secret) against current StoryFlags, NPC Trust,
        /// collected Meridian Ledger Pages, and Fame.
        /// </summary>
        public List<StoryEndingData> EvaluateAvailableEndings()
        {
            EnsureInitialized();
            var available = new List<StoryEndingData>();
            if (_data?.EndingsCatalog == null) return available;

            for (int i = 0; i < _data.EndingsCatalog.Endings.Count; i++)
            {
                var ending = _data.EndingsCatalog.Endings[i];
                if (MeetsEndingRequirements(ending))
                {
                    available.Add(ending);
                }
            }

            return available;
        }

        public bool IsEndingAvailable(string endingId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(endingId) || _data == null) return false;
            if (!_data.EndingsById.TryGetValue(endingId, out var ending)) return false;
            return MeetsEndingRequirements(ending);
        }

        /// <summary>
        /// Triggers the specified ending if its requirements are met (or when <paramref name="ignoreRequirements"/> is true),
        /// applies post-game unlocks, and activates <see cref="PostGameFreeplayActive"/>.
        /// </summary>
        public bool TriggerEnding(string endingId, bool ignoreRequirements = false)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(endingId) || _data == null) return false;
            if (!_data.EndingsById.TryGetValue(endingId, out var ending)) return false;
            if (!ignoreRequirements && !MeetsEndingRequirements(ending)) return false;

            _activeEndingId = ending.Id;
            _unlockedEndingIds.Add(ending.Id);

            for (int i = 0; i < ending.PostGameUnlocks.Count; i++)
            {
                _postGameUnlocks.Add(ending.PostGameUnlocks[i]);
            }

            bool wasFreeplay = _postGameFreeplayActive;
            bool freeplayEnabled = _data.EndingsCatalog == null || _data.EndingsCatalog.PostGameFreeplayEnabled;
            if (freeplayEnabled)
            {
                _postGameFreeplayActive = true;
            }

            OnEndingTriggered?.Invoke(ending);
            if (!wasFreeplay && _postGameFreeplayActive)
            {
                OnPostGameFreeplayUnlocked?.Invoke();
            }

            return true;
        }

        private bool MeetsEndingRequirements(StoryEndingData ending)
        {
            if (ending == null) return false;

            for (int i = 0; i < ending.RequiredFlags.Count; i++)
            {
                if (!_storyFlags.Contains(ending.RequiredFlags[i]))
                {
                    return false;
                }
            }

            if (ending.AnyOfFlags.Count > 0)
            {
                bool anyMet = false;
                for (int i = 0; i < ending.AnyOfFlags.Count; i++)
                {
                    if (_storyFlags.Contains(ending.AnyOfFlags[i]))
                    {
                        anyMet = true;
                        break;
                    }
                }
                if (!anyMet) return false;
            }

            for (int i = 0; i < ending.ForbiddenFlags.Count; i++)
            {
                if (_storyFlags.Contains(ending.ForbiddenFlags[i]))
                {
                    return false;
                }
            }

            foreach (var kv in ending.RequiredTrust)
            {
                if (GetNpcTrust(kv.Key) < kv.Value)
                {
                    return false;
                }
            }

            if (_collectedLedgerPageIds.Count < ending.RequiredLedgerPages)
            {
                return false;
            }

            if (_fame < ending.RequiredFame)
            {
                return false;
            }

            return true;
        }

        #endregion

        #region Save / Load JSON Serialization

        /// <summary>
        /// Serializes full mid-quest progress, story flags, major choices, co-op votes,
        /// trust/reputation, collected ledger pages, completed arcs, and ending/post-game state to JSON.
        /// </summary>
        public string SerializeState()
        {
            var sb = new StringBuilder(2048);
            sb.Append('{');
            StoryJsonWriter.AppendStringField(sb, "version", "5.0.0", first: true);
            StoryJsonWriter.AppendStringField(sb, "currentActId", _currentActId);
            StoryJsonWriter.AppendIntField(sb, "currentPlayDay", _currentPlayDay);
            StoryJsonWriter.AppendStringField(sb, "activeQuestId", _activeQuestId);
            StoryJsonWriter.AppendStringField(sb, "activeEndingId", _activeEndingId);
            StoryJsonWriter.AppendBoolField(sb, "postGameFreeplayActive", _postGameFreeplayActive);
            StoryJsonWriter.AppendIntField(sb, "fame", _fame);

            StoryJsonWriter.AppendStringListField(sb, "activeQuestIds", _activeQuestIds);
            StoryJsonWriter.AppendStringListField(sb, "completedQuestIds", _completedQuestIds);

            // Mid-quest objective progress
            sb.Append(",\"completedObjectivesByQuest\":{");
            bool firstQuest = true;
            foreach (var kv in _completedObjectivesByQuest)
            {
                if (!firstQuest) sb.Append(',');
                firstQuest = false;
                StoryJsonWriter.AppendEscapedString(sb, kv.Key);
                sb.Append(':');
                StoryJsonWriter.AppendStringArray(sb, kv.Value);
            }
            sb.Append('}');

            StoryJsonWriter.AppendStringListField(sb, "storyFlags", _storyFlags);
            StoryJsonWriter.AppendStringDictField(sb, "recordedMajorChoices", _recordedMajorChoices);

            // Co-op votes
            sb.Append(",\"coopVotesByChoice\":{");
            bool firstChoice = true;
            foreach (var kv in _coopVotesByChoice)
            {
                if (!firstChoice) sb.Append(',');
                firstChoice = false;
                StoryJsonWriter.AppendEscapedString(sb, kv.Key);
                sb.Append(":{");
                bool firstClient = true;
                foreach (var cv in kv.Value)
                {
                    if (!firstClient) sb.Append(',');
                    firstClient = false;
                    StoryJsonWriter.AppendEscapedString(sb, cv.Key.ToString(CultureInfo.InvariantCulture));
                    sb.Append(':');
                    StoryJsonWriter.AppendEscapedString(sb, cv.Value);
                }
                sb.Append('}');
            }
            sb.Append('}');

            StoryJsonWriter.AppendStringListField(sb, "splitVoteChoiceIds", _splitVoteChoiceIds);
            StoryJsonWriter.AppendIntDictField(sb, "npcTrust", _npcTrust);
            StoryJsonWriter.AppendIntDictField(sb, "factionReputation", _factionReputation);
            StoryJsonWriter.AppendStringListField(sb, "collectedLedgerPageIds", _collectedLedgerPageIds);
            StoryJsonWriter.AppendStringListField(sb, "completedArcIds", _completedArcIds);
            StoryJsonWriter.AppendStringListField(sb, "unlockedDistricts", _unlockedDistricts);
            StoryJsonWriter.AppendStringListField(sb, "unlockedFeatures", _unlockedFeatures);
            StoryJsonWriter.AppendStringListField(sb, "unlockedEndingIds", _unlockedEndingIds);
            StoryJsonWriter.AppendStringListField(sb, "postGameUnlocks", _postGameUnlocks);
            sb.Append('}');
            return sb.ToString();
        }

        /// <summary>
        /// Restores full story state from JSON produced by <see cref="SerializeState"/>.
        /// </summary>
        public bool DeserializeState(string json)
        {
            EnsureInitialized();
            var root = SimpleJson.DeserializeObject(json);
            if (root == null) return false;

            ResetState();

            _currentActId = SimpleJson.GetString(root, "currentActId", "prologue");
            _currentPlayDay = SimpleJson.GetInt(root, "currentPlayDay", 1);
            _activeQuestId = SimpleJson.GetString(root, "activeQuestId", string.Empty);
            _activeEndingId = SimpleJson.GetString(root, "activeEndingId", string.Empty);
            _postGameFreeplayActive = SimpleJson.GetBool(root, "postGameFreeplayActive", false);
            _fame = SimpleJson.GetInt(root, "fame", 0);

            _activeQuestIds.AddRange(StoryDataLoaderV5.GetStringList(root, "activeQuestIds"));
            AddAll(_completedQuestIds, StoryDataLoaderV5.GetStringList(root, "completedQuestIds"));

            var objMap = StoryDataLoaderV5.GetDict(root, "completedObjectivesByQuest");
            if (objMap != null)
            {
                foreach (var kv in objMap)
                {
                    var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (kv.Value is List<object> list)
                    {
                        for (int i = 0; i < list.Count; i++)
                        {
                            if (list[i] != null) set.Add(list[i].ToString());
                        }
                    }
                    _completedObjectivesByQuest[kv.Key] = set;
                }
            }

            AddAll(_storyFlags, StoryDataLoaderV5.GetStringList(root, "storyFlags"));

            var choicesDict = StoryDataLoaderV5.GetDict(root, "recordedMajorChoices");
            if (choicesDict != null)
            {
                foreach (var kv in choicesDict)
                {
                    if (kv.Value != null) _recordedMajorChoices[kv.Key] = kv.Value.ToString();
                }
            }

            var coopDict = StoryDataLoaderV5.GetDict(root, "coopVotesByChoice");
            if (coopDict != null)
            {
                foreach (var kv in coopDict)
                {
                    if (kv.Value is Dictionary<string, object> clientDict)
                    {
                        var perChoice = new Dictionary<ulong, string>();
                        foreach (var cv in clientDict)
                        {
                            if (ulong.TryParse(cv.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong cid) && cv.Value != null)
                            {
                                perChoice[cid] = cv.Value.ToString();
                            }
                        }
                        _coopVotesByChoice[kv.Key] = perChoice;
                    }
                }
            }

            AddAll(_splitVoteChoiceIds, StoryDataLoaderV5.GetStringList(root, "splitVoteChoiceIds"));

            foreach (var kv in StoryDataLoaderV5.GetIntDict(root, "npcTrust"))
            {
                _npcTrust[kv.Key] = kv.Value;
            }
            foreach (var kv in StoryDataLoaderV5.GetIntDict(root, "factionReputation"))
            {
                _factionReputation[kv.Key] = kv.Value;
            }

            AddAll(_collectedLedgerPageIds, StoryDataLoaderV5.GetStringList(root, "collectedLedgerPageIds"));
            AddAll(_completedArcIds, StoryDataLoaderV5.GetStringList(root, "completedArcIds"));
            AddAll(_unlockedDistricts, StoryDataLoaderV5.GetStringList(root, "unlockedDistricts"));
            AddAll(_unlockedFeatures, StoryDataLoaderV5.GetStringList(root, "unlockedFeatures"));
            AddAll(_unlockedEndingIds, StoryDataLoaderV5.GetStringList(root, "unlockedEndingIds"));
            AddAll(_postGameUnlocks, StoryDataLoaderV5.GetStringList(root, "postGameUnlocks"));

            OnStateRestored?.Invoke();
            return true;
        }

        #endregion

        #region Internal Helpers

        private void EnsureInitialized()
        {
            if (!_initialized || _data == null)
            {
                Initialize();
            }
        }

        private void ApplyActUnlocks(StoryActData act)
        {
            if (act == null) return;
            for (int i = 0; i < act.UnlocksDistricts.Count; i++)
            {
                _unlockedDistricts.Add(act.UnlocksDistricts[i]);
            }
            for (int i = 0; i < act.UnlocksFeatures.Count; i++)
            {
                _unlockedFeatures.Add(act.UnlocksFeatures[i]);
            }
        }

        private void ApplyQuestRewards(QuestRewardData rewards)
        {
            if (rewards == null) return;
            if (rewards.Fame != 0) AddFame(rewards.Fame);
            foreach (var kv in rewards.Trust)
            {
                ModifyNpcTrust(kv.Key, kv.Value);
            }
            foreach (var kv in rewards.Reputation)
            {
                ModifyFactionReputation(kv.Key, kv.Value);
            }
        }

        private static void AddAll(HashSet<string> target, List<string> source)
        {
            if (source == null) return;
            for (int i = 0; i < source.Count; i++)
            {
                if (!string.IsNullOrEmpty(source[i])) target.Add(source[i]);
            }
        }

        #endregion
    }

    /// <summary>
    /// Internal zero-dependency JSON serialization helpers shared by V5 Story managers.
    /// </summary>
    internal static class StoryJsonWriter
    {
        public static void AppendEscapedString(StringBuilder sb, string value)
        {
            sb.Append('"');
            if (!string.IsNullOrEmpty(value))
            {
                for (int i = 0; i < value.Length; i++)
                {
                    char c = value[i];
                    switch (c)
                    {
                        case '"': sb.Append("\\\""); break;
                        case '\\': sb.Append("\\\\"); break;
                        case '\b': sb.Append("\\b"); break;
                        case '\f': sb.Append("\\f"); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        default:
                            if (c < ' ')
                            {
                                sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            }
                            else
                            {
                                sb.Append(c);
                            }
                            break;
                    }
                }
            }
            sb.Append('"');
        }

        public static void AppendStringField(StringBuilder sb, string key, string value, bool first = false)
        {
            if (!first) sb.Append(',');
            AppendEscapedString(sb, key);
            sb.Append(':');
            AppendEscapedString(sb, value ?? string.Empty);
        }

        public static void AppendIntField(StringBuilder sb, string key, int value, bool first = false)
        {
            if (!first) sb.Append(',');
            AppendEscapedString(sb, key);
            sb.Append(':');
            sb.Append(value.ToString(CultureInfo.InvariantCulture));
        }

        public static void AppendFloatField(StringBuilder sb, string key, float value, bool first = false)
        {
            if (!first) sb.Append(',');
            AppendEscapedString(sb, key);
            sb.Append(':');
            sb.Append(value.ToString("R", CultureInfo.InvariantCulture));
        }

        public static void AppendBoolField(StringBuilder sb, string key, bool value, bool first = false)
        {
            if (!first) sb.Append(',');
            AppendEscapedString(sb, key);
            sb.Append(value ? ":true" : ":false");
        }

        public static void AppendStringArray(StringBuilder sb, IEnumerable<string> items)
        {
            sb.Append('[');
            bool first = true;
            if (items != null)
            {
                foreach (var item in items)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    AppendEscapedString(sb, item);
                }
            }
            sb.Append(']');
        }

        public static void AppendStringListField(StringBuilder sb, string key, IEnumerable<string> items, bool first = false)
        {
            if (!first) sb.Append(',');
            AppendEscapedString(sb, key);
            sb.Append(':');
            AppendStringArray(sb, items);
        }

        public static void AppendStringDictField(StringBuilder sb, string key, IDictionary<string, string> dict, bool first = false)
        {
            if (!first) sb.Append(',');
            AppendEscapedString(sb, key);
            sb.Append(":{");
            bool firstItem = true;
            if (dict != null)
            {
                foreach (var kv in dict)
                {
                    if (!firstItem) sb.Append(',');
                    firstItem = false;
                    AppendEscapedString(sb, kv.Key);
                    sb.Append(':');
                    AppendEscapedString(sb, kv.Value);
                }
            }
            sb.Append('}');
        }

        public static void AppendIntDictField(StringBuilder sb, string key, IDictionary<string, int> dict, bool first = false)
        {
            if (!first) sb.Append(',');
            AppendEscapedString(sb, key);
            sb.Append(":{");
            bool firstItem = true;
            if (dict != null)
            {
                foreach (var kv in dict)
                {
                    if (!firstItem) sb.Append(',');
                    firstItem = false;
                    AppendEscapedString(sb, kv.Key);
                    sb.Append(':');
                    sb.Append(kv.Value.ToString(CultureInfo.InvariantCulture));
                }
            }
            sb.Append('}');
        }
    }
}
