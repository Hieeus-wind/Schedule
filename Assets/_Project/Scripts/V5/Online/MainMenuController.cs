using System;
using System.Collections.Generic;
using ScheduleI.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScheduleI.V5.Online
{
    public enum MenuFlowState
    {
        Splash = 0,
        Loading = 1,
        MainMenu = 2,
        OfflineSetup = 3,
        OnlineHub = 4,
        CharacterCreator = 5,
        Settings = 6,
        Credits = 7,
        TransitioningToWorld = 8
    }

    /// <summary>
    /// Full V5 Splash -> Loading -> MainMenu controller.
    /// Supports Play Offline, Play Online (1-Click Host / Join by Room Code / Public Lobby / Direct IP:Port),
    /// Continue, Character Creator, Settings, Credits, and Quit, plus 3D Meridian backdrop day/night cycle.
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        public static MainMenuController Instance { get; private set; }

        [Header("Startup Flow")]
        public MenuFlowState initialState = MenuFlowState.Splash;
        public float splashDurationSeconds = 1.5f;
        public float loadingMinimumSeconds = 0.5f;
        public bool autoAdvanceStartupFlow = true;

        [Header("3D Live City Backdrop")]
        public Light backdropSunLight;
        public Transform backdropCameraPivot;
        public float dayNightCycleDegreesPerSecond = 2.5f;
        public float cameraOrbitDegreesPerSecond = 1.2f;

        [Header("Runtime Overlay")]
        public bool showFallbackOnGui = false;

        public MenuFlowState CurrentState { get; private set; }
        public float LoadingProgress { get; private set; }
        public string ActiveWorldSlotId { get; private set; } = "world_meridian_01";
        public string SelectedDifficulty { get; private set; } = "Standard";
        public bool StoryEnabled { get; private set; } = true;
        public bool SurvivalModeEnabled { get; private set; }
        public bool SandboxModeEnabled { get; private set; }
        public string SelectedGraphicsPreset { get; private set; } = "Medium";
        public string SelectedLanguage { get; private set; } = "vi";
        public string LastStatusMessage { get; private set; } = string.Empty;

        public OneClickOnlineHostService OnlineService { get; private set; }

        private float _stateTimer;
        private bool _dataPreloaded;
        private string _roomCodeInput = string.Empty;
        private string _directIpInput = "127.0.0.1";
        private string _directPortInput = "7777";

        public event Action<MenuFlowState, MenuFlowState> OnFlowStateChanged;
        public event Action<string> OnWorldLaunchRequested;
        public event Action OnCharacterCreatorOpened;
        public event Action<string> OnGraphicsPresetChanged;
        public event Action OnQuitRequested;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            OnlineService = GetComponent<OneClickOnlineHostService>();
            if (OnlineService == null)
            {
                OnlineService = FindFirstObjectByType<OneClickOnlineHostService>();
            }
            if (OnlineService == null)
            {
                OnlineService = gameObject.AddComponent<OneClickOnlineHostService>();
            }

            TransitionTo(initialState);
        }

        private void Update()
        {
            _stateTimer += Time.unscaledDeltaTime;

            if (autoAdvanceStartupFlow)
            {
                UpdateStartupFlow();
            }

            Update3DBackdrop();
        }

        public void TransitionTo(MenuFlowState nextState)
        {
            MenuFlowState prev = CurrentState;
            CurrentState = nextState;
            _stateTimer = 0f;

            if (nextState == MenuFlowState.Loading)
            {
                LoadingProgress = 0f;
                PreloadGameData();
            }

            OnFlowStateChanged?.Invoke(prev, nextState);
        }

        public void AdvanceFromSplashToLoading()
        {
            if (CurrentState == MenuFlowState.Splash)
            {
                TransitionTo(MenuFlowState.Loading);
            }
        }

        public void CompleteLoadingToMainMenu()
        {
            LoadingProgress = 1f;
            TransitionTo(MenuFlowState.MainMenu);
        }

        // ======================== MAIN MENU ACTIONS ========================

        public void OpenOfflineSetup()
        {
            TransitionTo(MenuFlowState.OfflineSetup);
        }

        public OnlineHostSessionInfo StartOfflineGame(
            string worldId = null,
            string difficulty = null,
            bool? storyEnabled = null,
            bool? survivalMode = null,
            bool? sandboxMode = null)
        {
            ActiveWorldSlotId = string.IsNullOrWhiteSpace(worldId) ? ActiveWorldSlotId : worldId.Trim();
            SelectedDifficulty = string.IsNullOrWhiteSpace(difficulty) ? SelectedDifficulty : difficulty.Trim();
            StoryEnabled = storyEnabled ?? StoryEnabled;
            SurvivalModeEnabled = survivalMode ?? SurvivalModeEnabled;
            SandboxModeEnabled = sandboxMode ?? SandboxModeEnabled;

            OnlineHostSessionInfo session = OnlineService.StartOfflineLocalHost(
                ActiveWorldSlotId,
                SelectedDifficulty,
                StoryEnabled,
                SurvivalModeEnabled,
                SandboxModeEnabled);

            LastStatusMessage = $"Offline world '{session.worldId}' ready ({session.difficulty}).";
            LaunchMainCityScene();
            return session;
        }

        public void OpenOnlineHub()
        {
            TransitionTo(MenuFlowState.OnlineHub);
        }

        public OnlineHostSessionInfo HostOnlineOneClick(
            string worldId = null,
            string hostName = "Host",
            bool isPublic = false,
            int maxPlayers = 4)
        {
            string targetWorld = string.IsNullOrWhiteSpace(worldId) ? ActiveWorldSlotId : worldId.Trim();
            OnlineHostSessionInfo session = OnlineService.StartOneClickHost(targetWorld, hostName, isPublic, maxPlayers);
            LastStatusMessage = $"Hosting room {session.roomCode} (1/{session.maxPlayers}).";
            return session;
        }

        public JoinResult JoinOnlineByRoomCode(string roomCode, string clientVersion = null, string playerId = null, string displayName = null)
        {
            string version = string.IsNullOrWhiteSpace(clientVersion)
                ? (OnlineService.Config != null ? OnlineService.Config.gameVersion : "5.0.0")
                : clientVersion;

            JoinResult result = OnlineService.TryJoinByCode(roomCode, version, playerId, displayName);
            LastStatusMessage = result.message;
            if (result.succeeded)
            {
                LaunchMainCityScene();
            }
            return result;
        }

        public List<PublicLobbyListing> RefreshPublicLobbies()
        {
            return OnlineService.GetPublicLobbies();
        }

        public JoinResult JoinOnlineDirectIp(string hostAddress, int port, string clientVersion = null, string playerId = null, string displayName = null)
        {
            string version = string.IsNullOrWhiteSpace(clientVersion)
                ? (OnlineService.Config != null ? OnlineService.Config.gameVersion : "5.0.0")
                : clientVersion;

            JoinResult result = OnlineService.TryJoinDirectIp(hostAddress, port, version, playerId, displayName);
            LastStatusMessage = result.message;
            if (result.succeeded)
            {
                LaunchMainCityScene();
            }
            return result;
        }

        public OnlineHostSessionInfo ContinueLastWorld()
        {
            string worldId = string.IsNullOrWhiteSpace(ActiveWorldSlotId) ? "world_meridian_01" : ActiveWorldSlotId;
            return StartOfflineGame(worldId, SelectedDifficulty, StoryEnabled, SurvivalModeEnabled, SandboxModeEnabled);
        }

        public void OpenCharacterCreator()
        {
            TransitionTo(MenuFlowState.CharacterCreator);
            OnCharacterCreatorOpened?.Invoke();
        }

        public void OpenSettings()
        {
            TransitionTo(MenuFlowState.Settings);
        }

        public void ApplySettings(string graphicsPreset, string languageCode)
        {
            if (!string.IsNullOrWhiteSpace(graphicsPreset))
            {
                SelectedGraphicsPreset = graphicsPreset.Trim();
                OnGraphicsPresetChanged?.Invoke(SelectedGraphicsPreset);
            }

            if (!string.IsNullOrWhiteSpace(languageCode))
            {
                SelectedLanguage = languageCode.Trim().ToLowerInvariant();
            }

            LastStatusMessage = $"Settings applied: preset={SelectedGraphicsPreset}, lang={SelectedLanguage}.";
        }

        public void OpenCredits()
        {
            TransitionTo(MenuFlowState.Credits);
        }

        public void BackToMainMenu()
        {
            TransitionTo(MenuFlowState.MainMenu);
        }

        public void QuitGame()
        {
            if (OnlineService != null && OnlineService.IsHosting)
            {
                OnlineService.StopHostAndAutoSave();
            }

            LastStatusMessage = "Quitting Meridian...";
            OnQuitRequested?.Invoke();

            if (!Application.isBatchMode)
            {
                Application.Quit();
            }
        }

        public void LaunchMainCityScene()
        {
            TransitionTo(MenuFlowState.TransitioningToWorld);
            string targetScene = "MainCity";
            OnWorldLaunchRequested?.Invoke(targetScene);

            if (!Application.isBatchMode && Application.CanStreamedLevelBeLoaded(targetScene))
            {
                SceneManager.LoadScene(targetScene);
            }
        }

        private void UpdateStartupFlow()
        {
            if (CurrentState == MenuFlowState.Splash)
            {
                if (_stateTimer >= splashDurationSeconds)
                {
                    TransitionTo(MenuFlowState.Loading);
                }
            }
            else if (CurrentState == MenuFlowState.Loading)
            {
                float minTime = Mathf.Max(0.05f, loadingMinimumSeconds);
                LoadingProgress = Mathf.Clamp01(_stateTimer / minTime);
                if (_dataPreloaded && _stateTimer >= minTime)
                {
                    CompleteLoadingToMainMenu();
                }
            }
        }

        private void PreloadGameData()
        {
            if (_dataPreloaded)
            {
                return;
            }

            if (OnlineService != null && OnlineService.Config == null)
            {
                OnlineService.LoadConfig();
            }

            if (GameDataRegistry.Instance != null && !GameDataRegistry.Instance.IsLoaded)
            {
                GameDataRegistry.Instance.LoadAllData();
            }

            if (LocalizationManager.Instance != null && !LocalizationManager.Instance.IsLoaded)
            {
                LocalizationManager.Instance.LoadAll();
            }

            _dataPreloaded = true;
        }

        private void Update3DBackdrop()
        {
            bool cycleEnabled = OnlineService == null || OnlineService.Config == null ||
                                OnlineService.Config.mainMenu == null ||
                                OnlineService.Config.mainMenu.background3DDayNightCycle;
            if (!cycleEnabled)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            if (backdropSunLight != null)
            {
                backdropSunLight.transform.Rotate(Vector3.right, dayNightCycleDegreesPerSecond * dt, Space.World);
            }

            if (backdropCameraPivot != null)
            {
                backdropCameraPivot.Rotate(Vector3.up, cameraOrbitDegreesPerSecond * dt, Space.World);
            }
        }

        private void OnGUI()
        {
            if (!showFallbackOnGui || Application.isBatchMode)
            {
                return;
            }

            GUILayout.BeginArea(new Rect(24f, 24f, 340f, 520f), GUI.skin.box);
            GUILayout.Label($"SCHEDULE I: MERIDIAN V5 [{CurrentState}]");

            if (CurrentState == MenuFlowState.MainMenu)
            {
                if (GUILayout.Button("Play Offline")) OpenOfflineSetup();
                if (GUILayout.Button("Play Online (Co-op 2-8)")) OpenOnlineHub();
                if (GUILayout.Button("Continue")) ContinueLastWorld();
                if (GUILayout.Button("Character Creator")) OpenCharacterCreator();
                if (GUILayout.Button("Settings")) OpenSettings();
                if (GUILayout.Button("Credits")) OpenCredits();
                if (GUILayout.Button("Quit")) QuitGame();
            }
            else if (CurrentState == MenuFlowState.OfflineSetup)
            {
                if (GUILayout.Button("Start Offline World")) StartOfflineGame();
                if (GUILayout.Button("Back")) BackToMainMenu();
            }
            else if (CurrentState == MenuFlowState.OnlineHub)
            {
                if (GUILayout.Button("1-Click Host (Private)")) HostOnlineOneClick(ActiveWorldSlotId, "Host", false, 4);
                if (GUILayout.Button("1-Click Host (Public)")) HostOnlineOneClick(ActiveWorldSlotId, "Host", true, 8);
                _roomCodeInput = GUILayout.TextField(_roomCodeInput);
                if (GUILayout.Button("Join by Room Code")) JoinOnlineByRoomCode(_roomCodeInput);
                _directIpInput = GUILayout.TextField(_directIpInput);
                _directPortInput = GUILayout.TextField(_directPortInput);
                if (GUILayout.Button("Join Direct IP"))
                {
                    int.TryParse(_directPortInput, out int parsedPort);
                    JoinOnlineDirectIp(_directIpInput, parsedPort > 0 ? parsedPort : 7777);
                }
                if (GUILayout.Button("Back")) BackToMainMenu();
            }
            else
            {
                if (GUILayout.Button("Back to Main Menu")) BackToMainMenu();
            }

            if (!string.IsNullOrEmpty(LastStatusMessage))
            {
                GUILayout.Label(LastStatusMessage);
            }

            GUILayout.EndArea();
        }
    }
}
