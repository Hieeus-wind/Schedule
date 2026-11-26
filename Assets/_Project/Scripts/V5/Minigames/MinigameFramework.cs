using System;
using System.Collections.Generic;
using ScheduleI.Core;
using UnityEngine;

namespace ScheduleI.V5.Minigames
{
    public enum MinigameGroupId
    {
        A_ProductionCraft = 0,
        B_UnderworldLegal = 1,
        C_StardewFishing = 2,
        D_StreetPubCoop = 3
    }

    public enum MinigameQualityTier
    {
        Scrap = 0,
        Standard = 1,
        Silver = 2,
        Gold = 3,
        Perfect = 4
    }

    [Serializable]
    public sealed class MinigameGroupDefinition
    {
        public string id;
        public string nameKey;
        public int count;
    }

    [Serializable]
    public sealed class MinigameDefinition
    {
        public string id;
        public int number;
        public string group;
        public MinigameGroupId groupId;
        public string nameKey;
        public string descKey;
        public string mechanicType;
        public string fpsAnimId;
        public float minQuality = 0f;
        public float maxQuality = 1f;
        public int minDifficulty = 1;
        public int maxDifficulty = 10;
        public int maxPlayers = 1;
        public List<string> requiredTools = new List<string>();
        public Dictionary<string, object> rawParams = new Dictionary<string, object>(StringComparer.Ordinal);

        public float GetParamFloat(string key, float fallback = 0f)
        {
            return SimpleJson.GetFloat(rawParams, key, fallback);
        }

        public int GetParamInt(string key, int fallback = 0)
        {
            return SimpleJson.GetInt(rawParams, key, fallback);
        }

        public bool GetParamBool(string key, bool fallback = false)
        {
            return SimpleJson.GetBool(rawParams, key, fallback);
        }

        public string GetParamString(string key, string fallback = "")
        {
            return SimpleJson.GetString(rawParams, key, fallback);
        }

        public Dictionary<string, object> GetParamObject(string key)
        {
            if (rawParams != null && rawParams.TryGetValue(key, out var val))
            {
                return val as Dictionary<string, object>;
            }
            return null;
        }

        public List<string> GetParamStringList(string key)
        {
            var result = new List<string>();
            if (rawParams != null && rawParams.TryGetValue(key, out var val) && val is List<object> list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] != null) result.Add(list[i].ToString());
                }
            }
            return result;
        }

        public Vector2 GetParamFloatRange(string key, float fallbackMin, float fallbackMax)
        {
            if (rawParams != null && rawParams.TryGetValue(key, out var val) && val is List<object> list && list.Count >= 2)
            {
                float a = ToFloat(list[0], fallbackMin);
                float b = ToFloat(list[1], fallbackMax);
                return new Vector2(a, b);
            }
            return new Vector2(fallbackMin, fallbackMax);
        }

        private static float ToFloat(object val, float fallback)
        {
            if (val is double d) return (float)d;
            if (val is long l) return l;
            if (val != null && float.TryParse(val.ToString(), out float parsed)) return parsed;
            return fallback;
        }
    }

    [Serializable]
    public sealed class MinigameReward
    {
        public float cleanCash;
        public float dirtyCash;
        public float heatDelta;
        public int trustDelta;
        public int factionRepDelta;
        public float qualityScore;
        public int starRating = 1;
        public List<string> bonusItems = new List<string>();
        public List<string> unlockedTags = new List<string>();
        public string summary = string.Empty;
    }

    [Serializable]
    public sealed class MinigameSessionResult
    {
        public string minigameId;
        public bool success;
        public bool isPerfect;
        public float qualityScore;
        public float elapsedSeconds;
        public MinigameReward reward = new MinigameReward();
        public Dictionary<string, string> metadata = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    public interface IMinigameSession
    {
        string MinigameId { get; }
        bool IsActive { get; }
        bool IsComplete { get; }
        bool IsSuccess { get; }
        float QualityScore { get; }
        float ElapsedSeconds { get; }
        void Tick(float deltaTime);
        void Cancel();
        MinigameSessionResult BuildResult();
    }

    public abstract class MinigameSessionBase : IMinigameSession
    {
        public string MinigameId { get; protected set; }
        public bool IsActive { get; protected set; }
        public bool IsComplete { get; protected set; }
        public bool IsSuccess { get; protected set; }
        public bool IsPerfect { get; protected set; }
        public float QualityScore { get; protected set; }
        public float ElapsedSeconds { get; protected set; }
        public int Difficulty { get; protected set; }

        protected MinigameSessionBase(string minigameId, int difficulty = 1)
        {
            MinigameId = minigameId ?? string.Empty;
            Difficulty = Mathf.Clamp(difficulty, 1, 10);
            IsActive = true;
            IsComplete = false;
            IsSuccess = false;
            IsPerfect = false;
            QualityScore = 0f;
            ElapsedSeconds = 0f;
        }

        public virtual void Tick(float deltaTime)
        {
            if (!IsActive || IsComplete) return;
            if (deltaTime > 0f)
            {
                ElapsedSeconds += deltaTime;
            }
        }

        public virtual void Cancel()
        {
            if (IsComplete) return;
            IsActive = false;
            IsComplete = true;
            IsSuccess = false;
            IsPerfect = false;
            QualityScore = 0f;
        }

        protected void CompleteSession(bool success, float quality01, bool isPerfect = false)
        {
            IsActive = false;
            IsComplete = true;
            IsSuccess = success;
            QualityScore = Mathf.Clamp01(quality01);
            IsPerfect = success && (isPerfect || QualityScore >= 0.95f);
        }

        public virtual MinigameSessionResult BuildResult()
        {
            float clampedQuality = Mathf.Clamp01(QualityScore);
            var reward = BuildReward(clampedQuality);
            var result = new MinigameSessionResult
            {
                minigameId = MinigameId,
                success = IsSuccess,
                isPerfect = IsPerfect,
                qualityScore = clampedQuality,
                elapsedSeconds = ElapsedSeconds,
                reward = reward
            };
            PopulateMetadata(result.metadata);
            return result;
        }

        protected virtual MinigameReward BuildReward(float clampedQuality)
        {
            return new MinigameReward
            {
                qualityScore = clampedQuality,
                starRating = MinigameFramework.GetStarRating(clampedQuality, IsPerfect),
                summary = IsSuccess ? "Completed" : "Failed"
            };
        }

        protected virtual void PopulateMetadata(Dictionary<string, string> metadata)
        {
        }
    }

    public sealed class MinigameCatalog
    {
        public const string DefaultDataFile = "minigames.json";

        private readonly List<MinigameGroupDefinition> _groups = new List<MinigameGroupDefinition>();
        private readonly List<MinigameDefinition> _definitions = new List<MinigameDefinition>();
        private readonly Dictionary<string, MinigameDefinition> _byId = new Dictionary<string, MinigameDefinition>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, MinigameDefinition> _byNumber = new Dictionary<int, MinigameDefinition>();

        public string Version { get; private set; } = "5.0.0";
        public bool IsLoaded { get; private set; }
        public int Count => _definitions.Count;
        public IReadOnlyList<MinigameGroupDefinition> Groups => _groups;
        public IReadOnlyList<MinigameDefinition> Definitions => _definitions;

        public bool LoadFromDataLocator(string fileName = DefaultDataFile)
        {
            string json = ScheduleIDataLocator.ReadDataText(fileName);
            if (string.IsNullOrEmpty(json)) return false;
            return LoadFromJson(json);
        }

        public bool LoadFromJson(string json)
        {
            _groups.Clear();
            _definitions.Clear();
            _byId.Clear();
            _byNumber.Clear();
            IsLoaded = false;

            if (string.IsNullOrEmpty(json)) return false;

            var root = SimpleJson.DeserializeObject(json);
            if (root == null) return false;

            Version = SimpleJson.GetString(root, "version", "5.0.0");

            if (root.TryGetValue("groups", out var groupsObj) && groupsObj is List<object> groupList)
            {
                for (int i = 0; i < groupList.Count; i++)
                {
                    if (groupList[i] is Dictionary<string, object> gd)
                    {
                        _groups.Add(new MinigameGroupDefinition
                        {
                            id = SimpleJson.GetString(gd, "id"),
                            nameKey = SimpleJson.GetString(gd, "nameKey"),
                            count = SimpleJson.GetInt(gd, "count")
                        });
                    }
                }
            }

            if (root.TryGetValue("minigames", out var mgsObj) && mgsObj is List<object> mgList)
            {
                for (int i = 0; i < mgList.Count; i++)
                {
                    if (!(mgList[i] is Dictionary<string, object> md)) continue;

                    var def = ParseDefinition(md);
                    if (string.IsNullOrEmpty(def.id)) continue;

                    _definitions.Add(def);
                    _byId[def.id] = def;
                    _byNumber[def.number] = def;
                }
            }

            IsLoaded = _definitions.Count > 0;
            return IsLoaded;
        }

        public MinigameDefinition GetById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return _byId.TryGetValue(id, out var def) ? def : null;
        }

        public MinigameDefinition GetByNumber(int number)
        {
            return _byNumber.TryGetValue(number, out var def) ? def : null;
        }

        public List<MinigameDefinition> GetByGroup(string groupId)
        {
            var result = new List<MinigameDefinition>();
            if (string.IsNullOrEmpty(groupId)) return result;

            for (int i = 0; i < _definitions.Count; i++)
            {
                if (string.Equals(_definitions[i].group, groupId, StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(_definitions[i]);
                }
            }
            return result;
        }

        public List<MinigameDefinition> GetByGroup(MinigameGroupId groupId)
        {
            var result = new List<MinigameDefinition>();
            for (int i = 0; i < _definitions.Count; i++)
            {
                if (_definitions[i].groupId == groupId)
                {
                    result.Add(_definitions[i]);
                }
            }
            return result;
        }

        private static MinigameDefinition ParseDefinition(Dictionary<string, object> md)
        {
            string groupStr = SimpleJson.GetString(md, "group");
            var def = new MinigameDefinition
            {
                id = SimpleJson.GetString(md, "id"),
                number = SimpleJson.GetInt(md, "number"),
                group = groupStr,
                groupId = ParseGroupId(groupStr),
                nameKey = SimpleJson.GetString(md, "nameKey"),
                descKey = SimpleJson.GetString(md, "descKey"),
                mechanicType = SimpleJson.GetString(md, "mechanicType"),
                fpsAnimId = SimpleJson.GetString(md, "fpsAnimId"),
                maxPlayers = SimpleJson.GetInt(md, "maxPlayers", 1)
            };

            if (md.TryGetValue("qualityOutputRange", out var qrObj) && qrObj is List<object> qr && qr.Count >= 2)
            {
                def.minQuality = ConvertToFloat(qr[0], 0f);
                def.maxQuality = ConvertToFloat(qr[1], 1f);
            }

            if (md.TryGetValue("difficultyRange", out var drObj) && drObj is List<object> dr && dr.Count >= 2)
            {
                def.minDifficulty = Mathf.RoundToInt(ConvertToFloat(dr[0], 1f));
                def.maxDifficulty = Mathf.RoundToInt(ConvertToFloat(dr[1], 10f));
            }

            if (md.TryGetValue("requiredTools", out var toolsObj) && toolsObj is List<object> toolsList)
            {
                for (int i = 0; i < toolsList.Count; i++)
                {
                    if (toolsList[i] != null) def.requiredTools.Add(toolsList[i].ToString());
                }
            }

            if (md.TryGetValue("params", out var paramsObj) && paramsObj is Dictionary<string, object> paramDict)
            {
                def.rawParams = paramDict;
            }

            return def;
        }

        private static MinigameGroupId ParseGroupId(string group)
        {
            if (string.IsNullOrEmpty(group)) return MinigameGroupId.A_ProductionCraft;
            if (group.StartsWith("B_", StringComparison.OrdinalIgnoreCase)) return MinigameGroupId.B_UnderworldLegal;
            if (group.StartsWith("C_", StringComparison.OrdinalIgnoreCase)) return MinigameGroupId.C_StardewFishing;
            if (group.StartsWith("D_", StringComparison.OrdinalIgnoreCase)) return MinigameGroupId.D_StreetPubCoop;
            return MinigameGroupId.A_ProductionCraft;
        }

        private static float ConvertToFloat(object val, float fallback)
        {
            if (val is double d) return (float)d;
            if (val is long l) return l;
            if (val != null && float.TryParse(val.ToString(), out float parsed)) return parsed;
            return fallback;
        }
    }

    /// <summary>
    /// Central V5 runtime manager for all 22 minigames: catalog loading, active session lifecycle,
    /// quality score (0..1) tracking, and reward settlement.
    /// </summary>
    public class MinigameFramework : MonoBehaviour
    {
        public static MinigameFramework Instance { get; private set; }

        [Header("Catalog")]
        public string minigamesFileName = MinigameCatalog.DefaultDataFile;
        public bool autoLoadOnAwake = true;
        public bool autoTickActiveSession = true;

        private readonly MinigameCatalog _catalog = new MinigameCatalog();
        private readonly List<MinigameSessionResult> _completedHistory = new List<MinigameSessionResult>();

        public MinigameCatalog Catalog => _catalog;
        public IMinigameSession ActiveSession { get; private set; }
        public MinigameDefinition ActiveDefinition { get; private set; }
        public bool HasActiveSession => ActiveSession != null && ActiveSession.IsActive && !ActiveSession.IsComplete;
        public float ActiveQualityScore => ActiveSession != null ? Mathf.Clamp01(ActiveSession.QualityScore) : 0f;
        public MinigameSessionResult LastResult { get; private set; }
        public IReadOnlyList<MinigameSessionResult> CompletedHistory => _completedHistory;

        public event Action<int> OnCatalogLoaded;
        public event Action<IMinigameSession, MinigameDefinition> OnSessionStarted;
        public event Action<IMinigameSession, float> OnSessionUpdated;
        public event Action<MinigameSessionResult> OnSessionCompleted;
        public event Action<string> OnSessionCancelled;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            if (autoLoadOnAwake)
            {
                EnsureLoaded();
            }
        }

        private void Update()
        {
            if (!autoTickActiveSession || ActiveSession == null) return;
            TickActiveSession(Time.deltaTime);
        }

        public bool EnsureLoaded()
        {
            if (_catalog.IsLoaded) return true;
            bool ok = _catalog.LoadFromDataLocator(minigamesFileName);
            if (ok)
            {
                OnCatalogLoaded?.Invoke(_catalog.Count);
            }
            return ok;
        }

        public bool BeginSession(IMinigameSession session)
        {
            if (session == null) return false;
            if (HasActiveSession) return false;

            EnsureLoaded();
            ActiveSession = session;
            ActiveDefinition = _catalog.GetById(session.MinigameId);
            OnSessionStarted?.Invoke(session, ActiveDefinition);
            return true;
        }

        public MinigameSessionResult TickActiveSession(float deltaTime)
        {
            if (ActiveSession == null) return null;

            if (!ActiveSession.IsComplete)
            {
                ActiveSession.Tick(deltaTime);
                OnSessionUpdated?.Invoke(ActiveSession, Mathf.Clamp01(ActiveSession.QualityScore));
            }

            if (ActiveSession.IsComplete)
            {
                return FinalizeActiveSession();
            }

            return null;
        }

        public MinigameSessionResult CompleteActiveSession()
        {
            if (ActiveSession == null) return null;
            return FinalizeActiveSession();
        }

        public void CancelActiveSession()
        {
            if (ActiveSession == null) return;
            string id = ActiveSession.MinigameId;
            ActiveSession.Cancel();
            ActiveSession = null;
            ActiveDefinition = null;
            OnSessionCancelled?.Invoke(id);
        }

        public void ApplyRewardsToEconomy(MinigameSessionResult result, ulong clientId = 0UL, string npcId = null, string factionId = null)
        {
            if (result == null || result.reward == null) return;
            var bus = ServerAuthorityBus.Instance;
            if (bus == null) return;

            var r = result.reward;
            if (!Mathf.Approximately(r.cleanCash, 0f) || !Mathf.Approximately(r.dirtyCash, 0f))
            {
                bus.AddCash(clientId, r.cleanCash, r.dirtyCash);
            }
            if (!Mathf.Approximately(r.heatDelta, 0f))
            {
                bus.AddHeat(clientId, r.heatDelta);
            }
            if (r.trustDelta != 0 && !string.IsNullOrEmpty(npcId))
            {
                bus.ModifyNpcTrust(clientId, npcId, r.trustDelta);
            }
            if (r.factionRepDelta != 0 && !string.IsNullOrEmpty(factionId))
            {
                bus.ModifyFactionRep(clientId, factionId, r.factionRepDelta);
            }
            for (int i = 0; i < r.unlockedTags.Count; i++)
            {
                bus.GrantUnlock(clientId, r.unlockedTags[i]);
            }
        }

        public static MinigameQualityTier EvaluateQualityTier(float qualityScore)
        {
            float q = Mathf.Clamp01(qualityScore);
            if (q >= 0.95f) return MinigameQualityTier.Perfect;
            if (q >= 0.80f) return MinigameQualityTier.Gold;
            if (q >= 0.60f) return MinigameQualityTier.Silver;
            if (q >= 0.35f) return MinigameQualityTier.Standard;
            return MinigameQualityTier.Scrap;
        }

        public static int GetStarRating(float qualityScore, bool upgradeStar = false)
        {
            float q = Mathf.Clamp01(qualityScore);
            int stars;
            if (q >= 0.90f) stars = 5;
            else if (q >= 0.72f) stars = 4;
            else if (q >= 0.52f) stars = 3;
            else if (q >= 0.30f) stars = 2;
            else stars = 1;

            if (upgradeStar)
            {
                stars = Mathf.Min(5, stars + 1);
            }
            return stars;
        }

        private MinigameSessionResult FinalizeActiveSession()
        {
            var result = ActiveSession.BuildResult();
            if (result != null)
            {
                result.qualityScore = Mathf.Clamp01(result.qualityScore);
                if (result.reward != null)
                {
                    result.reward.qualityScore = result.qualityScore;
                }
                LastResult = result;
                _completedHistory.Add(result);
                OnSessionCompleted?.Invoke(result);
            }

            ActiveSession = null;
            ActiveDefinition = null;
            return result;
        }
    }
}
