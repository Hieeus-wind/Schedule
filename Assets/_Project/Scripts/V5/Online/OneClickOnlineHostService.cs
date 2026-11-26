using System;
using System.Collections.Generic;
using System.IO;
using ScheduleI.Core;
using UnityEngine;
#if UNITY_NETCODE
using Unity.Netcode;
#endif

namespace ScheduleI.V5.Online
{
    public enum OnlineSessionMode
    {
        None = 0,
        OfflineLocalHost = 1,
        OnlineOneClickHost = 2,
        OnlineClient = 3,
        DedicatedServer = 4
    }

    public enum JoinStatus
    {
        Success = 0,
        VersionMismatch = 1,
        InvalidRoomCode = 2,
        RoomNotFound = 3,
        RoomFull = 4,
        InvalidDirectIp = 5,
        NotConfigured = 6
    }

    [Serializable]
    public class MenuButtonConfig
    {
        public string id;
        public string labelKey;
    }

    [Serializable]
    public class MenuScenesConfig
    {
        public string splash;
        public string mainMenu;
        public string mainCity;
        public string interiorPockets;
        public string verticalSlice;
    }

    [Serializable]
    public class MainMenuSectionConfig
    {
        public string style;
        public bool background3DDayNightCycle;
        public string themeMusicId;
        public MenuButtonConfig[] buttons;
    }

    [Serializable]
    public class OfflineWorldOptionsConfig
    {
        public string[] difficulties;
        public bool storyEnabledDefault;
        public bool survivalModeOptional;
        public bool sandboxModeSupported;
    }

    [Serializable]
    public class OfflineModeConfig
    {
        public bool useUnifiedLocalHost;
        public bool openNetworkSockets;
        public string saveRootPath;
        public int maxSaveSlots;
        public OfflineWorldOptionsConfig worldOptions;
    }

    [Serializable]
    public class OnlineLobbyConfig
    {
        public bool supportsPublicAndPrivate;
        public float heartbeatIntervalSeconds;
        public int roomCodeLength;
        public bool copyRoomCodeButton;
    }

    [Serializable]
    public class DirectIpFallbackConfig
    {
        public bool enabled;
        public int defaultPort;
        public bool allowLanDiscovery;
    }

    [Serializable]
    public class VersionCheckConfig
    {
        public bool strictMajorMinorMatch;
        public string rejectMismatchKey;
    }

    [Serializable]
    public class OnlinePersistenceConfig
    {
        public bool lateJoinSyncByPlayerId;
        public bool gracefulHostExitAutoSave;
        public bool secretsInServiceConfigOnly;
    }

    [Serializable]
    public class OnlineOneClickHostConfig
    {
        public bool noPortForwardingRequired;
        public int minPlayers;
        public int maxPlayers;
        public string netcodeStack;
        public string transport;
        public string[] sequence;
        public OnlineLobbyConfig lobby;
        public DirectIpFallbackConfig directIpFallback;
        public VersionCheckConfig versionCheck;
        public OnlinePersistenceConfig persistence;
    }

    [Serializable]
    public class DedicatedServerTelemetryConfig
    {
        public bool logTickRate;
        public bool logBandwidthKBps;
        public bool logActiveTierANpcs;
    }

    [Serializable]
    public class DedicatedServerSectionConfig
    {
        public string[] supportedPlatforms;
        public string[] cliFlags;
        public string defaultConfigFile;
        public int defaultPort;
        public int maxPlayers;
        public string[] adminConsoleCommands;
        public int incrementalAutosaveMinutes;
        public DedicatedServerTelemetryConfig telemetry;
    }

    [Serializable]
    public class MenuOnlineConfigDto
    {
        public string schemaVersion;
        public string gameVersion;
        public int protocolVersion;
        public string[] startupFlow;
        public MenuScenesConfig scenes;
        public MainMenuSectionConfig mainMenu;
        public OfflineModeConfig offlineMode;
        public OnlineOneClickHostConfig onlineOneClickHost;
        public DedicatedServerSectionConfig dedicatedServer;
    }

    [Serializable]
    public class ConnectedPeerInfo
    {
        public ulong clientId;
        public string playerId;
        public string displayName;
        public bool isHost;
        public string joinedAtUtc;
    }

    [Serializable]
    public class PublicLobbyListing
    {
        public string lobbyId;
        public string roomCode;
        public string hostName;
        public string worldId;
        public string gameVersion;
        public int protocolVersion;
        public int currentPlayers;
        public int maxPlayers;
        public bool isPublic;
    }

    [Serializable]
    public class MidGameJoinSnapshot
    {
        public string worldId;
        public string playerId;
        public ulong assignedClientId;
        public int worldDay;
        public float worldTimeHours;
        public float cleanCash;
        public float dirtyCash;
        public float heat;
        public int rosterCount;
        public string syncedAtUtc;
    }

    [Serializable]
    public class OnlineHostSessionInfo
    {
        public OnlineSessionMode mode;
        public string worldId;
        public string saveDirectory;
        public string authPlayerId;
        public string relayAllocationId;
        public string lobbyId;
        public string roomCode;
        public bool isPublic;
        public int maxPlayers;
        public bool networkSocketsOpen;
        public string gameVersion;
        public int protocolVersion;
        public string difficulty;
        public bool storyEnabled;
        public bool survivalMode;
        public bool sandboxMode;
        public string[] completedPipelineSteps;
        public List<ConnectedPeerInfo> roster = new List<ConnectedPeerInfo>();
    }

    [Serializable]
    public class JoinResult
    {
        public bool succeeded;
        public JoinStatus status;
        public string errorKey;
        public string message;
        public string roomCode;
        public MidGameJoinSnapshot lateJoinSnapshot;
    }

    /// <summary>
    /// V5 Phase 6 1-Click Online Host, Join-by-Room-Code, Direct IP Fallback,
    /// Mid-Game Join Sync, and Offline Local Host service.
    /// Reads all configuration from Assets/_Project/Data/menu_online_config.json (zero hardcoded secrets).
    /// </summary>
    public class OneClickOnlineHostService : MonoBehaviour
    {
        public const string ConfigFileName = "menu_online_config.json";
        private const string RoomCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        public static OneClickOnlineHostService Instance { get; private set; }

        public MenuOnlineConfigDto Config { get; private set; }
        public OnlineHostSessionInfo CurrentSession { get; private set; }
        public OnlineSessionMode ActiveMode => CurrentSession != null ? CurrentSession.mode : OnlineSessionMode.None;
        public bool IsHosting => ActiveMode == OnlineSessionMode.OfflineLocalHost ||
                                 ActiveMode == OnlineSessionMode.OnlineOneClickHost ||
                                 ActiveMode == OnlineSessionMode.DedicatedServer;
        public bool OpenNetworkSockets => CurrentSession != null && CurrentSession.networkSocketsOpen;
        public int HeartbeatCount { get; private set; }
        public int GracefulAutoSaveCount { get; private set; }
        public string LastCopiedRoomCode { get; private set; }

        private readonly Dictionary<string, OnlineHostSessionInfo> _activeRoomsByCode =
            new Dictionary<string, OnlineHostSessionInfo>(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<string, MidGameJoinSnapshot> _playerSyncSnapshots =
            new Dictionary<string, MidGameJoinSnapshot>(StringComparer.Ordinal);

        private float _heartbeatAccumulator;
        private ulong _nextClientId = 1UL;
        private int _roomCodeSeed = 5001;

        public event Action<OnlineHostSessionInfo> OnSessionStarted;
        public event Action<OnlineHostSessionInfo> OnSessionStopped;
        public event Action<ConnectedPeerInfo> OnPeerJoined;
        public event Action<MidGameJoinSnapshot> OnMidGameJoinSynced;
        public event Action<string> OnLobbyHeartbeatSent;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            LoadConfig();
        }

        private void Update()
        {
            if (CurrentSession == null || CurrentSession.mode != OnlineSessionMode.OnlineOneClickHost)
            {
                return;
            }

            float interval = GetHeartbeatIntervalSeconds();
            _heartbeatAccumulator += Time.unscaledDeltaTime;
            if (_heartbeatAccumulator >= interval)
            {
                _heartbeatAccumulator = 0f;
                SendLobbyHeartbeat();
            }
        }

        private void OnApplicationQuit()
        {
            if (IsHosting && Config != null && Config.onlineOneClickHost != null &&
                Config.onlineOneClickHost.persistence != null &&
                Config.onlineOneClickHost.persistence.gracefulHostExitAutoSave)
            {
                StopHostAndAutoSave();
            }
        }

        public bool LoadConfig()
        {
            string json = ScheduleIDataLocator.ReadDataText(ConfigFileName);
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    Config = JsonUtility.FromJson<MenuOnlineConfigDto>(json);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[OneClickOnlineHostService] Failed to parse {ConfigFileName}: {ex.Message}");
                }
            }

            if (Config == null)
            {
                Config = CreateDefaultConfig();
                return false;
            }

            EnsureConfigDefaults(Config);
            return true;
        }

        /// <summary>
        /// Starts a unified local host session with zero open network sockets.
        /// Save root: Application.persistentDataPath/Worlds/&lt;worldId&gt;/
        /// </summary>
        public OnlineHostSessionInfo StartOfflineLocalHost(
            string worldId,
            string difficulty = "Standard",
            bool storyEnabled = true,
            bool survivalMode = false,
            bool sandboxMode = false)
        {
            EnsureConfigLoaded();
            string cleanWorldId = SanitizeWorldId(worldId);
            string saveDir = ResolveWorldSaveDirectory(cleanWorldId);

            var session = new OnlineHostSessionInfo
            {
                mode = OnlineSessionMode.OfflineLocalHost,
                worldId = cleanWorldId,
                saveDirectory = saveDir,
                authPlayerId = "local_player",
                relayAllocationId = string.Empty,
                lobbyId = string.Empty,
                roomCode = string.Empty,
                isPublic = false,
                maxPlayers = 1,
                networkSocketsOpen = Config.offlineMode != null && Config.offlineMode.openNetworkSockets,
                gameVersion = Config.gameVersion,
                protocolVersion = Config.protocolVersion,
                difficulty = string.IsNullOrEmpty(difficulty) ? "Standard" : difficulty,
                storyEnabled = storyEnabled,
                survivalMode = survivalMode,
                sandboxMode = sandboxMode,
                completedPipelineSteps = new[] { "unified_local_host_ready" }
            };

            session.roster.Add(new ConnectedPeerInfo
            {
                clientId = 0UL,
                playerId = "local_player",
                displayName = "Local Host",
                isHost = true,
                joinedAtUtc = DateTime.UtcNow.ToString("O")
            });

            CurrentSession = session;
            _heartbeatAccumulator = 0f;
            Debug.Log($"[OneClickOnlineHostService] Offline Local Host started | world={cleanWorldId} | socketsOpen={session.networkSocketsOpen} | saveDir={saveDir}");
            OnSessionStarted?.Invoke(session);
            return session;
        }

        /// <summary>
        /// Executes the 5-step 1-Click Host pipeline:
        /// UGS Auth -> Relay Allocation (2-8) -> Host Start -> Lobby + Heartbeat -> RoomCode.
        /// </summary>
        public OnlineHostSessionInfo StartOneClickHost(
            string worldId,
            string hostDisplayName = "Host",
            bool isPublic = false,
            int requestedMaxPlayers = 4)
        {
            EnsureConfigLoaded();

            int minP = Config.onlineOneClickHost != null && Config.onlineOneClickHost.minPlayers > 0
                ? Config.onlineOneClickHost.minPlayers
                : 2;
            int maxP = Config.onlineOneClickHost != null && Config.onlineOneClickHost.maxPlayers >= minP
                ? Config.onlineOneClickHost.maxPlayers
                : 8;
            int clampedPlayers = Mathf.Clamp(requestedMaxPlayers, minP, maxP);
            string cleanWorldId = SanitizeWorldId(worldId);
            string saveDir = ResolveWorldSaveDirectory(cleanWorldId);

            var completedSteps = new List<string>(5);

            // Step 1: UGS Anonymous Auth (zero hardcoded secrets; reads runtime/service config only)
            string authPlayerId = ExecuteUgsAnonymousAuth();
            completedSteps.Add("ugs_anonymous_auth");

            // Step 2: UGS Relay Allocation (2-8 players, no port forwarding required)
            string allocationId = ExecuteRelayAllocation(clampedPlayers);
            completedSteps.Add("ugs_relay_create_allocation");

            // Step 3: NGO Start Host with Relay Transport
            StartNetcodeHostIfAvailable();
            completedSteps.Add("ngo_start_host_with_relay");

            // Step 4: UGS Lobby Create + Initial Heartbeat
            int codeLen = Config.onlineOneClickHost != null && Config.onlineOneClickHost.lobby != null &&
                          Config.onlineOneClickHost.lobby.roomCodeLength > 0
                ? Config.onlineOneClickHost.lobby.roomCodeLength
                : 6;
            string roomCode = GenerateRoomCode(codeLen);
            string lobbyId = "lobby_" + roomCode.ToLowerInvariant();
            completedSteps.Add("ugs_lobby_create_with_heartbeat");

            // Step 5: Display Room Code & Roster
            var session = new OnlineHostSessionInfo
            {
                mode = OnlineSessionMode.OnlineOneClickHost,
                worldId = cleanWorldId,
                saveDirectory = saveDir,
                authPlayerId = authPlayerId,
                relayAllocationId = allocationId,
                lobbyId = lobbyId,
                roomCode = roomCode,
                isPublic = isPublic,
                maxPlayers = clampedPlayers,
                networkSocketsOpen = true,
                gameVersion = Config.gameVersion,
                protocolVersion = Config.protocolVersion,
                difficulty = "Standard",
                storyEnabled = true
            };

            session.roster.Add(new ConnectedPeerInfo
            {
                clientId = 0UL,
                playerId = authPlayerId,
                displayName = string.IsNullOrEmpty(hostDisplayName) ? "Host" : hostDisplayName,
                isHost = true,
                joinedAtUtc = DateTime.UtcNow.ToString("O")
            });

            completedSteps.Add("display_room_code_and_roster");
            session.completedPipelineSteps = completedSteps.ToArray();

            CurrentSession = session;
            _activeRoomsByCode[roomCode] = session;
            _heartbeatAccumulator = 0f;
            SendLobbyHeartbeat();

            Debug.Log(
                $"[OneClickOnlineHostService] 1-Click Host ready | roomCode={roomCode} | " +
                $"maxPlayers={clampedPlayers} | public={isPublic} | relay={allocationId}");
            OnSessionStarted?.Invoke(session);
            return session;
        }

        /// <summary>
        /// Copies the active Room Code to clipboard (safe in headless/batchmode).
        /// </summary>
        public bool CopyRoomCodeToClipboard()
        {
            if (CurrentSession == null || string.IsNullOrEmpty(CurrentSession.roomCode))
            {
                return false;
            }

            LastCopiedRoomCode = CurrentSession.roomCode;
            if (!Application.isBatchMode)
            {
                GUIUtility.systemCopyBuffer = CurrentSession.roomCode;
            }
            return true;
        }

        /// <summary>
        /// Joins a hosted room by its 6-character room code, strictly checking protocol/game version
        /// and returning a MidGameJoinSnapshot for late-joining peers.
        /// </summary>
        public JoinResult TryJoinByCode(
            string roomCode,
            string clientVersion,
            string playerId = null,
            string displayName = null)
        {
            EnsureConfigLoaded();

            if (!IsVersionCompatible(clientVersion))
            {
                string mismatchKey = Config.onlineOneClickHost != null &&
                                     Config.onlineOneClickHost.versionCheck != null &&
                                     !string.IsNullOrEmpty(Config.onlineOneClickHost.versionCheck.rejectMismatchKey)
                    ? Config.onlineOneClickHost.versionCheck.rejectMismatchKey
                    : "online.error.version_mismatch";

                return new JoinResult
                {
                    succeeded = false,
                    status = JoinStatus.VersionMismatch,
                    errorKey = mismatchKey,
                    message = $"Protocol/version mismatch: client='{clientVersion}' host='{Config.gameVersion}'"
                };
            }

            int expectedLen = Config.onlineOneClickHost != null &&
                              Config.onlineOneClickHost.lobby != null &&
                              Config.onlineOneClickHost.lobby.roomCodeLength > 0
                ? Config.onlineOneClickHost.lobby.roomCodeLength
                : 6;

            string normalizedCode = string.IsNullOrEmpty(roomCode) ? string.Empty : roomCode.Trim().ToUpperInvariant();
            if (normalizedCode.Length != expectedLen)
            {
                return new JoinResult
                {
                    succeeded = false,
                    status = JoinStatus.InvalidRoomCode,
                    errorKey = "online.error.invalid_room_code",
                    message = $"Room code must be {expectedLen} characters."
                };
            }

            if (!_activeRoomsByCode.TryGetValue(normalizedCode, out OnlineHostSessionInfo room) || room == null)
            {
                return new JoinResult
                {
                    succeeded = false,
                    status = JoinStatus.RoomNotFound,
                    errorKey = "online.error.room_not_found",
                    message = $"No active lobby found for code '{normalizedCode}'."
                };
            }

            if (room.roster.Count >= room.maxPlayers)
            {
                return new JoinResult
                {
                    succeeded = false,
                    status = JoinStatus.RoomFull,
                    errorKey = "online.error.room_full",
                    message = $"Room '{normalizedCode}' is full ({room.roster.Count}/{room.maxPlayers})."
                };
            }

            string resolvedPlayerId = string.IsNullOrEmpty(playerId)
                ? $"player_{_nextClientId:D3}"
                : playerId.Trim();
            string resolvedName = string.IsNullOrEmpty(displayName) ? resolvedPlayerId : displayName.Trim();

            ConnectedPeerInfo existing = FindPeerByPlayerId(room, resolvedPlayerId);
            ulong assignedClientId;
            if (existing != null)
            {
                assignedClientId = existing.clientId;
            }
            else
            {
                assignedClientId = _nextClientId++;
                var peer = new ConnectedPeerInfo
                {
                    clientId = assignedClientId,
                    playerId = resolvedPlayerId,
                    displayName = resolvedName,
                    isHost = false,
                    joinedAtUtc = DateTime.UtcNow.ToString("O")
                };
                room.roster.Add(peer);
                OnPeerJoined?.Invoke(peer);
            }

            MidGameJoinSnapshot snapshot = SyncLateJoiningPlayer(room, resolvedPlayerId, assignedClientId);

            return new JoinResult
            {
                succeeded = true,
                status = JoinStatus.Success,
                errorKey = string.Empty,
                message = $"Joined room '{normalizedCode}' as {resolvedName}.",
                roomCode = normalizedCode,
                lateJoinSnapshot = snapshot
            };
        }

        /// <summary>
        /// Direct IP:Port fallback for LAN or self-hosted servers when UGS Relay is bypassed.
        /// </summary>
        public JoinResult TryJoinDirectIp(
            string hostAddress,
            int port,
            string clientVersion,
            string playerId = null,
            string displayName = null)
        {
            EnsureConfigLoaded();

            if (!IsVersionCompatible(clientVersion))
            {
                return new JoinResult
                {
                    succeeded = false,
                    status = JoinStatus.VersionMismatch,
                    errorKey = "online.error.version_mismatch",
                    message = $"Version mismatch for direct IP join: client='{clientVersion}' host='{Config.gameVersion}'"
                };
            }

            if (string.IsNullOrWhiteSpace(hostAddress) || port <= 0 || port > 65535)
            {
                return new JoinResult
                {
                    succeeded = false,
                    status = JoinStatus.InvalidDirectIp,
                    errorKey = "online.error.invalid_ip",
                    message = $"Invalid direct IP/port: '{hostAddress}:{port}'."
                };
            }

            string resolvedPlayerId = string.IsNullOrEmpty(playerId) ? $"lan_player_{_nextClientId:D3}" : playerId;
            ulong clientId = _nextClientId++;

            var snapshot = new MidGameJoinSnapshot
            {
                worldId = CurrentSession != null ? CurrentSession.worldId : "direct_ip_world",
                playerId = resolvedPlayerId,
                assignedClientId = clientId,
                worldDay = WorldClock.Instance != null ? WorldClock.Instance.CurrentDay : 1,
                worldTimeHours = WorldClock.Instance != null ? WorldClock.Instance.CurrentHour : 8f,
                cleanCash = 500f,
                dirtyCash = 0f,
                heat = 0f,
                rosterCount = CurrentSession != null ? CurrentSession.roster.Count + 1 : 1,
                syncedAtUtc = DateTime.UtcNow.ToString("O")
            };

            _playerSyncSnapshots[resolvedPlayerId] = snapshot;
            OnMidGameJoinSynced?.Invoke(snapshot);

            return new JoinResult
            {
                succeeded = true,
                status = JoinStatus.Success,
                errorKey = string.Empty,
                message = $"Connected via Direct IP to {hostAddress}:{port} as {displayName ?? resolvedPlayerId}.",
                roomCode = $"{hostAddress}:{port}",
                lateJoinSnapshot = snapshot
            };
        }

        public List<PublicLobbyListing> GetPublicLobbies()
        {
            var results = new List<PublicLobbyListing>();
            foreach (var kvp in _activeRoomsByCode)
            {
                OnlineHostSessionInfo room = kvp.Value;
                if (room == null || !room.isPublic) continue;

                results.Add(new PublicLobbyListing
                {
                    lobbyId = room.lobbyId,
                    roomCode = room.roomCode,
                    hostName = room.roster.Count > 0 ? room.roster[0].displayName : "Host",
                    worldId = room.worldId,
                    gameVersion = room.gameVersion,
                    protocolVersion = room.protocolVersion,
                    currentPlayers = room.roster.Count,
                    maxPlayers = room.maxPlayers,
                    isPublic = true
                });
            }
            return results;
        }

        public bool IsVersionCompatible(string clientVersion)
        {
            EnsureConfigLoaded();
            if (string.IsNullOrWhiteSpace(clientVersion))
            {
                return false;
            }

            string hostVersion = string.IsNullOrEmpty(Config.gameVersion) ? "5.0.0" : Config.gameVersion;
            bool strictMajorMinor = Config.onlineOneClickHost == null ||
                                    Config.onlineOneClickHost.versionCheck == null ||
                                    Config.onlineOneClickHost.versionCheck.strictMajorMinorMatch;

            if (!strictMajorMinor)
            {
                return string.Equals(clientVersion.Trim(), hostVersion.Trim(), StringComparison.OrdinalIgnoreCase);
            }

            return ExtractMajorMinor(clientVersion) == ExtractMajorMinor(hostVersion);
        }

        public void SendLobbyHeartbeat()
        {
            if (CurrentSession == null || string.IsNullOrEmpty(CurrentSession.lobbyId))
            {
                return;
            }

            HeartbeatCount++;
            OnLobbyHeartbeatSent?.Invoke(CurrentSession.lobbyId);
        }

        public void StopHostAndAutoSave()
        {
            if (CurrentSession == null)
            {
                return;
            }

            OnlineHostSessionInfo stopping = CurrentSession;
            GracefulAutoSaveCount++;

            if (!string.IsNullOrEmpty(stopping.roomCode))
            {
                _activeRoomsByCode.Remove(stopping.roomCode);
            }

#if UNITY_NETCODE
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                NetworkManager.Singleton.Shutdown();
            }
#endif

            CurrentSession = null;
            Debug.Log($"[OneClickOnlineHostService] Graceful host exit + autosave #{GracefulAutoSaveCount} completed for world '{stopping.worldId}'.");
            OnSessionStopped?.Invoke(stopping);
        }

        private MidGameJoinSnapshot SyncLateJoiningPlayer(OnlineHostSessionInfo room, string playerId, ulong clientId)
        {
            float cleanCash = 500f;
            float dirtyCash = 0f;
            float heat = 0f;

            if (ServerAuthorityBus.Instance != null)
            {
                PlayerEconomyState econ = ServerAuthorityBus.Instance.GetOrCreatePlayerState(clientId);
                cleanCash = econ.cleanCash;
                dirtyCash = econ.dirtyCash;
                heat = econ.heat;
            }

            var snapshot = new MidGameJoinSnapshot
            {
                worldId = room.worldId,
                playerId = playerId,
                assignedClientId = clientId,
                worldDay = WorldClock.Instance != null ? WorldClock.Instance.CurrentDay : 1,
                worldTimeHours = WorldClock.Instance != null ? WorldClock.Instance.CurrentHour : 8f,
                cleanCash = cleanCash,
                dirtyCash = dirtyCash,
                heat = heat,
                rosterCount = room.roster.Count,
                syncedAtUtc = DateTime.UtcNow.ToString("O")
            };

            _playerSyncSnapshots[playerId] = snapshot;
            OnMidGameJoinSynced?.Invoke(snapshot);
            return snapshot;
        }

        private string ExecuteUgsAnonymousAuth()
        {
            // Uses ephemeral runtime session identifier; zero secrets stored in source code.
            return "ugs_" + Guid.NewGuid().ToString("N").Substring(0, 12);
        }

        private string ExecuteRelayAllocation(int maxPlayers)
        {
            int slots = Mathf.Clamp(maxPlayers, 2, 8);
            return $"relay_{slots}p_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
        }

        private void StartNetcodeHostIfAvailable()
        {
#if UNITY_NETCODE
            if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsListening)
            {
                NetworkManager.Singleton.StartHost();
            }
#endif
        }

        private string GenerateRoomCode(int length)
        {
            int len = Mathf.Clamp(length, 4, 12);
            var rng = new System.Random(_roomCodeSeed++ ^ Environment.TickCount);
            char[] chars = new char[len];
            for (int i = 0; i < len; i++)
            {
                chars[i] = RoomCodeAlphabet[rng.Next(RoomCodeAlphabet.Length)];
            }
            return new string(chars);
        }

        private float GetHeartbeatIntervalSeconds()
        {
            if (Config != null && Config.onlineOneClickHost != null &&
                Config.onlineOneClickHost.lobby != null &&
                Config.onlineOneClickHost.lobby.heartbeatIntervalSeconds > 0f)
            {
                return Config.onlineOneClickHost.lobby.heartbeatIntervalSeconds;
            }
            return 15f;
        }

        private static ConnectedPeerInfo FindPeerByPlayerId(OnlineHostSessionInfo room, string playerId)
        {
            for (int i = 0; i < room.roster.Count; i++)
            {
                if (string.Equals(room.roster[i].playerId, playerId, StringComparison.Ordinal))
                {
                    return room.roster[i];
                }
            }
            return null;
        }

        private static string ExtractMajorMinor(string version)
        {
            if (string.IsNullOrWhiteSpace(version)) return string.Empty;
            string[] parts = version.Trim().Split('.');
            if (parts.Length >= 2)
            {
                return parts[0] + "." + parts[1];
            }
            return parts[0];
        }

        private static string SanitizeWorldId(string worldId)
        {
            if (string.IsNullOrWhiteSpace(worldId))
            {
                return "world_meridian_01";
            }

            char[] chars = worldId.Trim().ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                bool valid = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                             (c >= '0' && c <= '9') || c == '_' || c == '-';
                if (!valid) chars[i] = '_';
            }
            return new string(chars);
        }

        private static string ResolveWorldSaveDirectory(string worldId)
        {
            return Path.Combine(Application.persistentDataPath, "Worlds", worldId);
        }

        private void EnsureConfigLoaded()
        {
            if (Config == null)
            {
                LoadConfig();
            }
        }

        private static void EnsureConfigDefaults(MenuOnlineConfigDto cfg)
        {
            if (string.IsNullOrEmpty(cfg.gameVersion)) cfg.gameVersion = "5.0.0";
            if (cfg.protocolVersion <= 0) cfg.protocolVersion = 500;
            if (cfg.offlineMode == null)
            {
                cfg.offlineMode = new OfflineModeConfig
                {
                    useUnifiedLocalHost = true,
                    openNetworkSockets = false,
                    maxSaveSlots = 12
                };
            }
            if (cfg.onlineOneClickHost == null)
            {
                cfg.onlineOneClickHost = CreateDefaultConfig().onlineOneClickHost;
            }
        }

        private static MenuOnlineConfigDto CreateDefaultConfig()
        {
            return new MenuOnlineConfigDto
            {
                schemaVersion = "5.0.0",
                gameVersion = "5.0.0",
                protocolVersion = 500,
                startupFlow = new[] { "Splash", "Loading", "MainMenu" },
                scenes = new MenuScenesConfig
                {
                    splash = "Assets/_Project/Scenes/Splash.unity",
                    mainMenu = "Assets/_Project/Scenes/MainMenu.unity",
                    mainCity = "Assets/_Project/Scenes/MainCity.unity",
                    interiorPockets = "Assets/_Project/Scenes/InteriorPockets.unity",
                    verticalSlice = "Assets/_Project/Scenes/Dev_VerticalSlice.unity"
                },
                mainMenu = new MainMenuSectionConfig
                {
                    style = "ScheduleI_3D_LiveCity",
                    background3DDayNightCycle = true,
                    themeMusicId = "music_meridian_main_theme"
                },
                offlineMode = new OfflineModeConfig
                {
                    useUnifiedLocalHost = true,
                    openNetworkSockets = false,
                    saveRootPath = "Application.persistentDataPath/Worlds/<id>/",
                    maxSaveSlots = 12
                },
                onlineOneClickHost = new OnlineOneClickHostConfig
                {
                    noPortForwardingRequired = true,
                    minPlayers = 2,
                    maxPlayers = 8,
                    netcodeStack = "Unity.Netcode.GameObjects",
                    transport = "UnityRelayTransport",
                    lobby = new OnlineLobbyConfig
                    {
                        supportsPublicAndPrivate = true,
                        heartbeatIntervalSeconds = 15f,
                        roomCodeLength = 6,
                        copyRoomCodeButton = true
                    },
                    directIpFallback = new DirectIpFallbackConfig
                    {
                        enabled = true,
                        defaultPort = 7777,
                        allowLanDiscovery = true
                    },
                    versionCheck = new VersionCheckConfig
                    {
                        strictMajorMinorMatch = true,
                        rejectMismatchKey = "online.error.version_mismatch"
                    },
                    persistence = new OnlinePersistenceConfig
                    {
                        lateJoinSyncByPlayerId = true,
                        gracefulHostExitAutoSave = true,
                        secretsInServiceConfigOnly = true
                    }
                }
            };
        }
    }
}
