using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.V5.City
{
    // ======================== DATA MODELS (interiors.json) ========================

    [Serializable]
    public class InteriorsV5File
    {
        public string schemaVersion;
        public InteriorPocketConfigDef pocketConfig = new InteriorPocketConfigDef();
        public int templateCount;
        public List<InteriorTemplateDef> templates = new List<InteriorTemplateDef>();
    }

    [Serializable]
    public class InteriorPocketConfigDef
    {
        public float baseY = -500f;
        public float gridSpacingMeters = 200f;
        public string additiveSceneName = "InteriorPockets";
        public bool disableExteriorRender = true;
        public bool bakedLightingRequired = true;
        public bool coopNetworkSync = true;
        public float fadeTransitionSeconds = 0.35f;
        public int maxIndoorDrawCalls = 700;
        public float maxLoadTimeSeconds = 2f;
    }

    [Serializable]
    public class Vec3Def
    {
        public float x;
        public float y;
        public float z;

        public Vector3 ToVector3() => new Vector3(x, y, z);
    }

    [Serializable]
    public class InteriorTemplateDef
    {
        public string id;
        public string nameKey;
        public string scenePrefabId;
        public List<int> pocketGridCoord = new List<int>();
        public Vec3Def pocketWorldPos = new Vec3Def();
        public Vec3Def spawnOffset = new Vec3Def();
        public Vec3Def exitDoorOffset = new Vec3Def();
        public int maxOccupancy = 8;
        public string bakedLightProfile;
        public List<string> variants = new List<string>();
        public List<string> features = new List<string>();
        public List<string> minigameHooks = new List<string>();
        public string accessRuleId;
        public int openHour;
        public int closeHour;
        public int stallCount;
        public bool isPublic = true;
        public float signalStrength = 1f;
    }

    // ======================== RUNTIME POCKET & SESSION TYPES ========================

    public class InteriorPocketInstance
    {
        public string InteriorId;
        public string ScenePrefabId;
        public Vector3 PocketWorldPos;
        public Vector3 PlayerSpawnAnchor;
        public Vector3 ExitDoorAnchor;
        public float FloorY;
        public int MaxOccupancy;
        public bool IsPublic;
        public string AccessRuleId;
        public InteriorTemplateDef Template;
        public GameObject RootObject;
        public Transform PlayerSpawnTransform;
        public Transform ExitDoorTransform;
        public BoxCollider FloorCollider;
    }

    public class PlayerInteriorSession
    {
        public ulong ClientId;
        public string InteriorId;
        public Vector3 ReturnExteriorPosition;
        public Quaternion ReturnExteriorRotation;
        public GameObject PlayerObject;
    }

    public class SupermarketBasketState
    {
        public ulong ClientId;
        public readonly Dictionary<string, int> Items = new Dictionary<string, int>(StringComparer.Ordinal);
        public float UnpaidTotal;
        public bool IsPaid;
        public bool SecurityAlertTriggered;
        public int AlertLevel;
    }

    /// <summary>
    /// V5 Phase 4 Interior Pocket Manager: manages all 12 Interior Pockets at y = -500m (200m grid),
    /// guarantees floor-grounded Player_Spawn_Anchor / Exit_Door_Anchor teleports (FloorY >= -500.01f),
    /// tracks co-op room occupancy, and handles Supermarket basket/checkout + security alerts.
    /// </summary>
    public class InteriorPocketManager : MonoBehaviour
    {
        public const float DefaultBaseY = -500f;
        public const float DefaultGridSpacingMeters = 200f;
        public const float MinValidFloorY = -500.01f;
        public const string SupermarketInteriorId = "int_supermarket";
        public const string SpawnAnchorNodeName = "Player_Spawn_Anchor";
        public const string ExitAnchorNodeName = "Exit_Door_Anchor";

        public static InteriorPocketManager Instance { get; private set; }

        public bool IsLoaded { get; private set; }
        public int PocketCount => _pockets.Count;
        public float BaseY => _data != null && _data.pocketConfig != null ? _data.pocketConfig.baseY : DefaultBaseY;
        public float GridSpacingMeters => _data != null && _data.pocketConfig != null ? _data.pocketConfig.gridSpacingMeters : DefaultGridSpacingMeters;
        public bool DisableExteriorRender => _data == null || _data.pocketConfig == null || _data.pocketConfig.disableExteriorRender;

        public event Action<ulong, string> OnPlayerEnteredInterior;
        public event Action<ulong, string> OnPlayerExitedInterior;
        public event Action<string, int> OnRoomOccupancyChanged;
        public event Action<ulong, float, int> OnSupermarketSecurityAlert;

        private InteriorsV5File _data;
        private readonly List<InteriorPocketInstance> _pockets = new List<InteriorPocketInstance>();
        private readonly Dictionary<string, InteriorPocketInstance> _pocketsById = new Dictionary<string, InteriorPocketInstance>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, HashSet<ulong>> _occupancyByInterior = new Dictionary<string, HashSet<ulong>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<ulong, PlayerInteriorSession> _activeSessions = new Dictionary<ulong, PlayerInteriorSession>();
        private readonly Dictionary<ulong, SupermarketBasketState> _supermarketBaskets = new Dictionary<ulong, SupermarketBasketState>();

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
            string json = ScheduleIDataLocator.ReadDataText("interiors.json");
            return LoadFromJson(json);
        }

        public bool LoadFromJson(string interiorsJson)
        {
            if (string.IsNullOrEmpty(interiorsJson))
                return false;

            try
            {
                _data = JsonUtility.FromJson<InteriorsV5File>(interiorsJson);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[InteriorPocketManager] Failed parsing interiors.json: {ex.Message}");
                return false;
            }

            if (_data == null || _data.templates == null)
                return false;

            _pockets.Clear();
            _pocketsById.Clear();
            _occupancyByInterior.Clear();

            float baseY = Mathf.Max(BaseY, MinValidFloorY);
            float spacing = GridSpacingMeters > 0f ? GridSpacingMeters : DefaultGridSpacingMeters;

            for (int i = 0; i < _data.templates.Count; i++)
            {
                InteriorTemplateDef tpl = _data.templates[i];
                if (tpl == null || string.IsNullOrEmpty(tpl.id)) continue;

                Vector3 worldPos = tpl.pocketWorldPos != null
                    ? tpl.pocketWorldPos.ToVector3()
                    : new Vector3((i % 4) * spacing, baseY, (i / 4) * spacing);

                // Strictly enforce floor Y >= -500.01f so players never fall into void
                if (worldPos.y < MinValidFloorY)
                    worldPos.y = DefaultBaseY;

                Vector3 spawnOff = tpl.spawnOffset != null ? tpl.spawnOffset.ToVector3() : Vector3.zero;
                Vector3 exitOff = tpl.exitDoorOffset != null ? tpl.exitDoorOffset.ToVector3() : new Vector3(0f, 0f, -1f);

                Vector3 spawnAnchor = worldPos + spawnOff;
                Vector3 exitAnchor = worldPos + exitOff;
                if (spawnAnchor.y < worldPos.y) spawnAnchor.y = worldPos.y;
                if (exitAnchor.y < worldPos.y) exitAnchor.y = worldPos.y;

                var pocket = new InteriorPocketInstance
                {
                    InteriorId = tpl.id,
                    ScenePrefabId = tpl.scenePrefabId,
                    PocketWorldPos = worldPos,
                    PlayerSpawnAnchor = spawnAnchor,
                    ExitDoorAnchor = exitAnchor,
                    FloorY = worldPos.y,
                    MaxOccupancy = tpl.maxOccupancy > 0 ? tpl.maxOccupancy : 8,
                    IsPublic = string.IsNullOrEmpty(tpl.accessRuleId),
                    AccessRuleId = tpl.accessRuleId,
                    Template = tpl
                };

                _pockets.Add(pocket);
                _pocketsById[pocket.InteriorId] = pocket;
                _occupancyByInterior[pocket.InteriorId] = new HashSet<ulong>();
            }

            IsLoaded = _pockets.Count > 0;
            return IsLoaded;
        }

        public IReadOnlyList<InteriorPocketInstance> GetAllPockets() => _pockets;

        public InteriorPocketInstance GetPocket(string interiorId)
        {
            if (string.IsNullOrEmpty(interiorId)) return null;
            return _pocketsById.TryGetValue(interiorId, out var p) ? p : null;
        }

        public bool EnsurePocketGeometry(string interiorId, Transform parent = null)
        {
            InteriorPocketInstance pocket = GetPocket(interiorId);
            if (pocket == null) return false;
            if (pocket.RootObject != null && pocket.FloorCollider != null) return true;

            var root = new GameObject($"Pocket_{pocket.InteriorId}");
            if (parent != null)
                root.transform.SetParent(parent, false);
            else if (transform != null)
                root.transform.SetParent(transform, false);

            root.transform.position = pocket.PocketWorldPos;

            // Solid floor slab whose top surface sits exactly at FloorY (>= -500.01f)
            var floorGo = new GameObject("Pocket_Floor_Collider");
            floorGo.transform.SetParent(root.transform, false);
            floorGo.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            BoxCollider floorCol = floorGo.AddComponent<BoxCollider>();
            floorCol.size = new Vector3(64f, 1f, 64f);

            var spawnGo = new GameObject(SpawnAnchorNodeName);
            spawnGo.transform.SetParent(root.transform, false);
            spawnGo.transform.position = pocket.PlayerSpawnAnchor;

            var exitGo = new GameObject(ExitAnchorNodeName);
            exitGo.transform.SetParent(root.transform, false);
            exitGo.transform.position = pocket.ExitDoorAnchor;

            pocket.RootObject = root;
            pocket.FloorCollider = floorCol;
            pocket.PlayerSpawnTransform = spawnGo.transform;
            pocket.ExitDoorTransform = exitGo.transform;
            return true;
        }

        public bool TryEnterInterior(ulong clientId, string interiorId, GameObject player)
        {
            return TryEnterInterior(clientId, interiorId, player, null, out _);
        }

        public bool TryEnterInterior(ulong clientId, string interiorId, GameObject player, Vector3? exteriorReturnOverride, out string failureReason)
        {
            if (!IsLoaded)
                LoadData();

            InteriorPocketInstance pocket = GetPocket(interiorId);
            if (pocket == null)
            {
                failureReason = $"Unknown interiorId '{interiorId}'.";
                return false;
            }

            if (pocket.FloorY < MinValidFloorY || pocket.PlayerSpawnAnchor.y < MinValidFloorY)
            {
                failureReason = $"Invalid floor height {pocket.FloorY} for interior '{interiorId}'.";
                return false;
            }

            HashSet<ulong> occupants = _occupancyByInterior[pocket.InteriorId];
            if (!occupants.Contains(clientId) && occupants.Count >= pocket.MaxOccupancy)
            {
                failureReason = $"Interior '{interiorId}' is at max occupancy ({pocket.MaxOccupancy}).";
                return false;
            }

            // If switching from another interior, remove from previous room occupancy
            if (_activeSessions.TryGetValue(clientId, out var existingSession)
                && !string.Equals(existingSession.InteriorId, pocket.InteriorId, StringComparison.OrdinalIgnoreCase))
            {
                if (_occupancyByInterior.TryGetValue(existingSession.InteriorId, out var prevSet) && prevSet.Remove(clientId))
                {
                    OnRoomOccupancyChanged?.Invoke(existingSession.InteriorId, prevSet.Count);
                }
            }

            EnsurePocketGeometry(pocket.InteriorId);

            Vector3 returnPos = exteriorReturnOverride
                ?? (player != null ? player.transform.position : Vector3.zero);
            Quaternion returnRot = player != null ? player.transform.rotation : Quaternion.identity;

            if (player != null)
            {
                TeleportPlayerCleanly(player, pocket.PlayerSpawnAnchor, Quaternion.identity);
            }

            occupants.Add(clientId);
            _activeSessions[clientId] = new PlayerInteriorSession
            {
                ClientId = clientId,
                InteriorId = pocket.InteriorId,
                ReturnExteriorPosition = returnPos,
                ReturnExteriorRotation = returnRot,
                PlayerObject = player
            };

            if (string.Equals(pocket.InteriorId, SupermarketInteriorId, StringComparison.OrdinalIgnoreCase))
            {
                _supermarketBaskets[clientId] = new SupermarketBasketState { ClientId = clientId };
            }

            failureReason = null;
            OnRoomOccupancyChanged?.Invoke(pocket.InteriorId, occupants.Count);
            OnPlayerEnteredInterior?.Invoke(clientId, pocket.InteriorId);
            return true;
        }

        public bool TryExitInterior(ulong clientId, GameObject player)
        {
            return TryExitInterior(clientId, null, player, out _);
        }

        public bool TryExitInterior(ulong clientId, string interiorId, GameObject player, out Vector3 exitWorldPosition)
        {
            exitWorldPosition = Vector3.zero;
            if (!_activeSessions.TryGetValue(clientId, out var session))
            {
                if (!string.IsNullOrEmpty(interiorId))
                {
                    InteriorPocketInstance fallbackPocket = GetPocket(interiorId);
                    if (fallbackPocket != null)
                    {
                        exitWorldPosition = fallbackPocket.ExitDoorAnchor;
                        if (player != null)
                            TeleportPlayerCleanly(player, exitWorldPosition, Quaternion.identity);
                        return true;
                    }
                }
                return false;
            }

            string resolvedInteriorId = string.IsNullOrEmpty(interiorId) ? session.InteriorId : interiorId;
            if (string.Equals(resolvedInteriorId, SupermarketInteriorId, StringComparison.OrdinalIgnoreCase))
            {
                CheckSupermarketExitSecurity(clientId);
            }

            InteriorPocketInstance pocket = GetPocket(resolvedInteriorId);
            exitWorldPosition = session.ReturnExteriorPosition;

            GameObject targetPlayer = player != null ? player : session.PlayerObject;
            if (targetPlayer != null)
            {
                TeleportPlayerCleanly(targetPlayer, exitWorldPosition, session.ReturnExteriorRotation);
            }

            _activeSessions.Remove(clientId);
            if (pocket != null && _occupancyByInterior.TryGetValue(pocket.InteriorId, out var occupants) && occupants.Remove(clientId))
            {
                OnRoomOccupancyChanged?.Invoke(pocket.InteriorId, occupants.Count);
            }

            OnPlayerExitedInterior?.Invoke(clientId, resolvedInteriorId);
            return true;
        }

        // ======================== CO-OP ROOM OCCUPANCY ========================

        public int GetOccupancyCount(string interiorId)
        {
            if (string.IsNullOrEmpty(interiorId)) return 0;
            return _occupancyByInterior.TryGetValue(interiorId, out var set) ? set.Count : 0;
        }

        public IReadOnlyCollection<ulong> GetOccupants(string interiorId)
        {
            if (string.IsNullOrEmpty(interiorId)) return Array.Empty<ulong>();
            return _occupancyByInterior.TryGetValue(interiorId, out var set)
                ? (IReadOnlyCollection<ulong>)set
                : Array.Empty<ulong>();
        }

        public bool IsPlayerInInterior(ulong clientId, out string interiorId)
        {
            if (_activeSessions.TryGetValue(clientId, out var session))
            {
                interiorId = session.InteriorId;
                return true;
            }
            interiorId = null;
            return false;
        }

        public void SyncCoopOccupancy(string interiorId, IEnumerable<ulong> clientIds)
        {
            if (string.IsNullOrEmpty(interiorId) || !_occupancyByInterior.TryGetValue(interiorId, out var set))
                return;

            set.Clear();
            if (clientIds != null)
            {
                foreach (ulong id in clientIds)
                    set.Add(id);
            }
            OnRoomOccupancyChanged?.Invoke(interiorId, set.Count);
        }

        // ======================== SUPERMARKET BASKET / CHECKOUT / SECURITY ========================

        public bool AddItemToSupermarketBasket(ulong clientId, string itemId, int quantity, float unitPrice)
        {
            if (string.IsNullOrEmpty(itemId) || quantity <= 0 || unitPrice < 0f)
                return false;

            if (!_supermarketBaskets.TryGetValue(clientId, out var basket))
            {
                basket = new SupermarketBasketState { ClientId = clientId };
                _supermarketBaskets[clientId] = basket;
            }

            basket.Items.TryGetValue(itemId, out int existing);
            basket.Items[itemId] = existing + quantity;
            basket.UnpaidTotal += quantity * unitPrice;
            basket.IsPaid = false;
            return true;
        }

        public bool CheckoutSupermarketBasket(ulong clientId, out float paidTotal)
        {
            paidTotal = 0f;
            if (!_supermarketBaskets.TryGetValue(clientId, out var basket) || basket.UnpaidTotal <= 0f)
                return false;

            paidTotal = basket.UnpaidTotal;
            basket.UnpaidTotal = 0f;
            basket.IsPaid = true;
            basket.SecurityAlertTriggered = false;
            return true;
        }

        public SupermarketBasketState GetSupermarketBasket(ulong clientId)
        {
            return _supermarketBaskets.TryGetValue(clientId, out var basket) ? basket : null;
        }

        public bool CheckSupermarketExitSecurity(ulong clientId)
        {
            if (!_supermarketBaskets.TryGetValue(clientId, out var basket))
                return false;

            if (basket.UnpaidTotal > 0f && !basket.IsPaid)
            {
                basket.SecurityAlertTriggered = true;
                basket.AlertLevel = basket.UnpaidTotal >= 100f ? 2 : 1;
                OnSupermarketSecurityAlert?.Invoke(clientId, basket.UnpaidTotal, basket.AlertLevel);
                return true;
            }

            return false;
        }

        private static void TeleportPlayerCleanly(GameObject player, Vector3 targetPosition, Quaternion targetRotation)
        {
            if (player == null) return;

            var cc = player.GetComponent<CharacterController>();
            bool reenableCc = cc != null && cc.enabled;
            if (reenableCc) cc.enabled = false;

            player.transform.SetPositionAndRotation(targetPosition, targetRotation);

            var rb = player.GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }

            if (reenableCc) cc.enabled = true;
        }
    }
}
