using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using ScheduleI.Core;
using ScheduleI.Player;

namespace ScheduleI.UI
{
    public enum PortraitExpression
    {
        Neutral = 0,
        Stern = 1,
        Suspicious = 2,
        Pleased = 3,
        Urgent = 4
    }

    [Serializable]
    public class StoryDialogueChoice
    {
        public string choiceId;
        public string label;
        public string clueTag;
        public int trustDelta;
        public PortraitExpression resultingExpression;
        public string npcReply;
    }

    /// <summary>
    /// Special NPC Dialogue & Faction/BlackMarket/Story UI Controller.
    /// OpenForNpc(string npcId) reads special_npcs.json, resolves the EXACT NPCUIThemeConfig for npc.uiThemeId,
    /// NEVER falls back to generic default UI for any of the 8 Special NPC themes, loads the NPC portrait icon
    /// from Assets/_Project/Art/Icons/, and renders specialized panels per theme.
    /// </summary>
    public class SpecialNPCDialogueUI : MonoBehaviour
    {
        public static SpecialNPCDialogueUI Instance { get; private set; }

        [Header("UI Settings")]
        public bool renderGUI = true;
        public float stockRotationDurationSeconds = 1800f;
        public float containerAuctionDurationSeconds = 420f;

        // Required public runtime state properties
        public string ActiveNpcId { get; private set; }
        public string ActiveThemeId { get; private set; }
        public NPCUIThemeConfig ActiveThemeConfig { get; private set; }
        public SpecialNpcDef ActiveNpcDef { get; private set; }
        public FactionDef ActiveFactionDef { get; private set; }
        public bool IsOpen { get; private set; }
        public bool UsedFallbackUI { get; private set; }

        // Portrait, Camera & Story State
        public Texture2D ActivePortraitTexture { get; private set; }
        public PortraitExpression CurrentExpression { get; private set; } = PortraitExpression.Neutral;
        public NPCCameraFramingPreset ActiveCameraFraming { get; private set; } = NPCCameraFramingPreset.StandardDoorstep;
        public bool IsDepthOfFieldActive { get; private set; }
        public bool IsRuleOfThirdsActive => ActiveCameraFraming == NPCCameraFramingPreset.RuleOfThirdsCinematic;

        public event Action<string, NPCUIThemeConfig> OnDialogueOpened;
        public event Action<string> OnDialogueClosed;
        public event Action<string, StoryDialogueChoice> OnStoryChoiceSelected;

        private readonly Dictionary<string, Texture2D> _portraitCache = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private readonly Dictionary<string, SpecialNpcDef> _fallbackNpcCache = new Dictionary<string, SpecialNpcDef>(StringComparer.Ordinal);
        private readonly Dictionary<string, Texture2D> _solidTexCache = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private readonly List<StoryDialogueChoice> _activeStoryChoices = new List<StoryDialogueChoice>();

        private NegotiationMinigame _negotiation;
        private string _statusMessage = string.Empty;
        private float _stockTimerRemaining;
        private float _auctionTimerRemaining;
        private float _auctionCurrentBid = 4500f;
        private float _launderAmount = 1000f;
        private float _cartelTurfSplitRatio = 0.25f;
        private int _scamStingRiskPercent = 18;
        private Vector2 _panelScroll;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            _stockTimerRemaining = stockRotationDurationSeconds;
            _auctionTimerRemaining = containerAuctionDurationSeconds;
            EnsureNegotiationComponent();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            foreach (var kv in _solidTexCache)
            {
                if (kv.Value != null)
                    Destroy(kv.Value);
            }
            _solidTexCache.Clear();
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _stockTimerRemaining -= dt;
            if (_stockTimerRemaining <= 0f)
                _stockTimerRemaining = stockRotationDurationSeconds;

            _auctionTimerRemaining -= dt;
            if (_auctionTimerRemaining <= 0f)
            {
                _auctionTimerRemaining = containerAuctionDurationSeconds;
                _auctionCurrentBid = 4500f;
            }

            if (IsOpen && WasEscapePressed())
            {
                Close();
            }
        }

        /// <summary>
        /// Opens the Special NPC UI for the specified npcId from special_npcs.json.
        /// Resolves the exact NPCUIThemeConfig for npc.uiThemeId and never falls back to generic UI
        /// for any of the 8 Special NPC themes.
        /// </summary>
        public bool OpenForNpc(string npcId)
        {
            if (string.IsNullOrEmpty(npcId))
            {
                Debug.LogWarning("[SpecialNPCDialogueUI] OpenForNpc called with empty npcId.");
                return false;
            }

            SpecialNpcDef npcDef = ResolveSpecialNpcDef(npcId);
            if (npcDef == null)
            {
                Debug.LogWarning($"[SpecialNPCDialogueUI] NPC '{npcId}' not found in special_npcs.json.");
                return false;
            }

            NPCUIThemeConfig themeConfig = NPCUIThemeRegistry.GetTheme(npcDef.uiThemeId);
            if (themeConfig == null)
            {
                // For any of the 8 Special NPC themes, NPCUIThemeRegistry guarantees a non-null config.
                // Only truly unknown non-registered custom IDs could ever reach here.
                Debug.LogError($"[SpecialNPCDialogueUI] Unregistered uiThemeId '{npcDef.uiThemeId}' for NPC '{npcId}'.");
                return false;
            }

            ActiveNpcDef = npcDef;
            ActiveNpcId = npcDef.id;
            ActiveThemeId = themeConfig.themeId;
            ActiveThemeConfig = themeConfig;
            ActiveFactionDef = ResolveFactionForNpc(npcDef);
            UsedFallbackUI = false; // Exact registered theme loaded; NEVER generic fallback for Special NPCs
            IsOpen = true;

            ActivePortraitTexture = LoadPortraitIcon(npcDef.portraitIconId);
            CurrentExpression = PortraitExpression.Neutral;
            ActiveCameraFraming = themeConfig.cameraFramingPreset;
            IsDepthOfFieldActive = themeConfig.enableDepthOfField;
            _panelScroll = Vector2.zero;

            EnsureNegotiationComponent();
            if (_negotiation != null && _negotiation.IsActive)
                _negotiation.CancelNegotiation();

            InitializeNpcSessionState(npcDef, themeConfig);

            SimpleAudioPlayer.PlaySfx2D(themeConfig.openSfxId, 0.85f);

            if (FPSController.Instance != null)
            {
                FPSController.Instance.SetInputLocked(true, true);
                FPSController.Instance.SetCameraZoom(true, themeConfig.cameraFov);
            }

            OnDialogueOpened?.Invoke(ActiveNpcId, ActiveThemeConfig);
            return true;
        }

        public void Close()
        {
            if (!IsOpen) return;

            string closingNpcId = ActiveNpcId;
            if (_negotiation != null && _negotiation.IsActive)
                _negotiation.CancelNegotiation();

            IsOpen = false;
            IsDepthOfFieldActive = false;

            if (FPSController.Instance != null)
            {
                FPSController.Instance.SetCameraZoom(false);
                FPSController.Instance.SetInputLocked(false, false);
            }

            OnDialogueClosed?.Invoke(closingNpcId);
        }

        public void SetPortraitExpression(PortraitExpression expression)
        {
            CurrentExpression = expression;
        }

        public void SelectStoryChoice(int index)
        {
            if (index < 0 || index >= _activeStoryChoices.Count) return;
            StoryDialogueChoice choice = _activeStoryChoices[index];
            CurrentExpression = choice.resultingExpression;
            _statusMessage = choice.npcReply;

            if (ServerAuthorityBus.Instance != null && choice.trustDelta != 0)
            {
                ServerAuthorityBus.Instance.ModifyNpcTrust(
                    ServerAuthorityBus.Instance.LocalClientId,
                    ActiveNpcId,
                    choice.trustDelta);
            }

            if (ActiveThemeConfig != null)
                SimpleAudioPlayer.PlaySfx2D(ActiveThemeConfig.actionSfxId, 0.8f);

            OnStoryChoiceSelected?.Invoke(ActiveNpcId, choice);
        }

        public IReadOnlyList<StoryDialogueChoice> GetActiveStoryChoices()
        {
            return _activeStoryChoices;
        }

        public Texture2D LoadPortraitIcon(string portraitIconId)
        {
            if (string.IsNullOrEmpty(portraitIconId)) return null;
            if (_portraitCache.TryGetValue(portraitIconId, out var cached) && cached != null)
                return cached;

            // Player builds: icons ship via the Resources/ScheduleIAssetCatalog asset.
            Texture2D tex = null;
            var catalog = ScheduleIAssetCatalog.Instance;
            if (catalog != null)
                tex = catalog.GetIconTexture(portraitIconId);
            if (tex == null)
                tex = Resources.Load<Texture2D>("Art/Icons/" + portraitIconId);
            if (tex == null)
                tex = Resources.Load<Texture2D>("Icons/" + portraitIconId);

#if UNITY_EDITOR
            if (tex == null)
            {
                string assetPath = $"Assets/_Project/Art/Icons/{portraitIconId}.png";
                tex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            }

            if (tex == null)
            {
                string diskPath = Path.Combine(Application.dataPath, "_Project", "Art", "Icons", portraitIconId + ".png");
                if (File.Exists(diskPath))
                {
                    try
                    {
                        byte[] bytes = File.ReadAllBytes(diskPath);
                        var runtimeTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        if (runtimeTex.LoadImage(bytes))
                        {
                            runtimeTex.name = portraitIconId;
                            tex = runtimeTex;
                        }
                        else
                        {
                            Destroy(runtimeTex);
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[SpecialNPCDialogueUI] Failed reading icon '{portraitIconId}': {ex.Message}");
                    }
                }
            }
#endif

            if (tex != null)
                _portraitCache[portraitIconId] = tex;
            return tex;
        }

        private void EnsureNegotiationComponent()
        {
            if (_negotiation != null) return;
            _negotiation = NegotiationMinigame.Instance;
            if (_negotiation == null)
                _negotiation = GetComponent<NegotiationMinigame>();
            if (_negotiation == null)
                _negotiation = gameObject.AddComponent<NegotiationMinigame>();
        }

        private SpecialNpcDef ResolveSpecialNpcDef(string npcId)
        {
            if (GameDataRegistry.Instance != null)
            {
                if (!GameDataRegistry.Instance.IsLoaded)
                    GameDataRegistry.Instance.LoadAllData();
                var fromReg = GameDataRegistry.Instance.GetSpecialNpc(npcId);
                if (fromReg != null)
                    return fromReg;
            }

            if (_fallbackNpcCache.Count == 0)
                LoadSpecialNpcsFallback();

            return _fallbackNpcCache.TryGetValue(npcId, out var def) ? def : null;
        }

        private void LoadSpecialNpcsFallback()
        {
            string json = ScheduleIDataLocator.ReadDataText("special_npcs.json");
            if (string.IsNullOrEmpty(json)) return;

            try
            {
                var parsed = JsonUtility.FromJson<SpecialNpcsFile>(json);
                if (parsed == null || parsed.npcs == null) return;

                foreach (var npc in parsed.npcs)
                {
                    if (npc != null && !string.IsNullOrEmpty(npc.id))
                        _fallbackNpcCache[npc.id] = npc;
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SpecialNPCDialogueUI] Failed parsing special_npcs.json: {ex.Message}");
            }
        }

        private static FactionDef ResolveFactionForNpc(SpecialNpcDef npcDef)
        {
            if (npcDef == null || GameDataRegistry.Instance == null) return null;
            if (GameDataRegistry.Instance.FactionsById.TryGetValue(npcDef.group, out var byGroup))
                return byGroup;
            if (GameDataRegistry.Instance.FactionsData != null && GameDataRegistry.Instance.FactionsData.factions != null)
            {
                foreach (var f in GameDataRegistry.Instance.FactionsData.factions)
                {
                    if (f != null && string.Equals(f.bossNpcId, npcDef.id, StringComparison.Ordinal))
                        return f;
                }
            }
            return null;
        }

        private void InitializeNpcSessionState(SpecialNpcDef npcDef, NPCUIThemeConfig theme)
        {
            string npcDisplay = LocalizationManager.GetText(npcDef.nameKey);
            _statusMessage = $"Connected to {npcDisplay} ({theme.displayName}).";

            int trust = GetCurrentNpcTrust(npcDef.id);
            _scamStingRiskPercent = Mathf.Clamp(32 - Mathf.RoundToInt(trust * 0.25f), 4, 65);

            _activeStoryChoices.Clear();
            if (theme.specializedPanelType == NPCSpecializedPanelType.CinematicStoryDialogue)
            {
                _activeStoryChoices.Add(new StoryDialogueChoice
                {
                    choiceId = "story_trust_honest",
                    label = "[Main Quest / Clue] Share the verified ledger clue openly",
                    clueTag = "[Main Quest / Clue]",
                    trustDelta = 6,
                    resultingExpression = PortraitExpression.Pleased,
                    npcReply = "That confirms what I suspected. Keep this line quiet and I'll back your next move."
                });
                _activeStoryChoices.Add(new StoryDialogueChoice
                {
                    choiceId = "story_press_intel",
                    label = "Press for district heat & faction weakness intel",
                    clueTag = "[Clue]",
                    trustDelta = 2,
                    resultingExpression = PortraitExpression.Stern,
                    npcReply = "You want leverage? Watch the harbor cameras after midnight—someone is tipping off the precinct."
                });
                _activeStoryChoices.Add(new StoryDialogueChoice
                {
                    choiceId = "story_cautious_deflect",
                    label = "Keep your cards close and ask for protection",
                    clueTag = "[Trust]",
                    trustDelta = -2,
                    resultingExpression = PortraitExpression.Suspicious,
                    npcReply = "Careful is smart, but half-truths get people burned in this city."
                });
                _activeStoryChoices.Add(new StoryDialogueChoice
                {
                    choiceId = "story_urgent_warning",
                    label = "Warn them about an imminent rival move",
                    clueTag = "[Main Quest / Clue]",
                    trustDelta = 4,
                    resultingExpression = PortraitExpression.Urgent,
                    npcReply = "If they're moving tonight, we're already behind. I'll alert our contacts immediately."
                });
            }
        }

        private int GetCurrentNpcTrust(string npcId)
        {
            return ServerAuthorityBus.Instance != null
                ? ServerAuthorityBus.Instance.LocalPlayerState.GetNpcTrust(npcId)
                : 0;
        }

        private int GetCurrentFactionRep(string factionId)
        {
            return ServerAuthorityBus.Instance != null && !string.IsNullOrEmpty(factionId)
                ? ServerAuthorityBus.Instance.LocalPlayerState.GetFactionRep(factionId)
                : 0;
        }

        private void OnGUI()
        {
            if (!renderGUI || !IsOpen || ActiveThemeConfig == null || ActiveNpcDef == null)
                return;

            NPCUIThemeConfig theme = ActiveThemeConfig;

            // Cinematic letterbox bars + Rule-of-Thirds overlay when in cinematic_story_dialogue
            if (theme.specializedPanelType == NPCSpecializedPanelType.CinematicStoryDialogue)
            {
                DrawCinematicLetterboxAndRuleOfThirds(theme);
            }

            float panelWidth = Mathf.Min(860f, Screen.width - 80f);
            float panelHeight = Mathf.Min(560f, Screen.height - 100f);
            float x = theme.specializedPanelType == NPCSpecializedPanelType.CinematicStoryDialogue
                ? Screen.width * 0.33f - (panelWidth * 0.35f) // Rule-of-thirds composition offset
                : (Screen.width - panelWidth) * 0.5f;
            x = Mathf.Clamp(x, 24f, Mathf.Max(24f, Screen.width - panelWidth - 24f));
            float y = theme.specializedPanelType == NPCSpecializedPanelType.CinematicStoryDialogue
                ? Screen.height - panelHeight - 48f
                : (Screen.height - panelHeight) * 0.5f;

            Rect outerRect = new Rect(x, y, panelWidth, panelHeight);
            DrawBorderedBox(outerRect, theme.BackgroundColor, theme.BorderColor, 3f);

            Rect innerRect = new Rect(outerRect.x + 14f, outerRect.y + 14f, outerRect.width - 28f, outerRect.height - 28f);
            GUILayout.BeginArea(innerRect);

            DrawHeader(theme);
            GUILayout.Space(8f);

            GUILayout.BeginHorizontal();
            DrawPortraitColumn(theme);
            GUILayout.Space(12f);

            GUILayout.BeginVertical();
            _panelScroll = GUILayout.BeginScrollView(_panelScroll);
            DrawSpecializedPanel(theme);

            if (_negotiation != null && _negotiation.Status != NegotiationStatus.Idle)
            {
                GUILayout.Space(8f);
                _negotiation.DrawEmbeddedGUI(theme.PrimaryAccentColor, theme.TextColor);
            }

            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();

            GUILayout.FlexibleSpace();
            DrawFooterStatus(theme);

            GUILayout.EndArea();
        }

        private void DrawCinematicLetterboxAndRuleOfThirds(NPCUIThemeConfig theme)
        {
            Texture2D black = GetSolidTexture("#050608", new Color(0.02f, 0.02f, 0.03f, 0.92f));
            float barH = Mathf.Clamp(Screen.height * 0.06f, 28f, 56f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, barH), black);
            GUI.DrawTexture(new Rect(0f, Screen.height - barH, Screen.width, barH), black);

            // Subtle Rule-of-Thirds framing indicator + DoF tag
            Color prev = GUI.contentColor;
            GUI.contentColor = theme.PrimaryAccentColor;
            string dofLabel = IsDepthOfFieldActive ? "DoF: ACTIVE" : "DoF: OFF";
            GUI.Label(new Rect(18f, 6f, 420f, 24f), $"CINEMATIC FRAMING: RULE OF THIRDS  |  {dofLabel}  |  {theme.badgeStampText}");
            GUI.contentColor = prev;
        }

        private void DrawHeader(NPCUIThemeConfig theme)
        {
            Color prev = GUI.contentColor;

            GUILayout.BeginHorizontal();
            GUI.contentColor = theme.PrimaryAccentColor;
            string npcName = LocalizationManager.GetText(ActiveNpcDef.nameKey);
            GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 20,
                fontStyle = FontStyle.Bold
            };
            GUILayout.Label($"{npcName}  //  {theme.displayName.ToUpperInvariant()}", titleStyle);

            GUILayout.FlexibleSpace();

            // Badge / Stamp
            GUI.contentColor = theme.StampColor;
            GUIStyle stampStyle = new GUIStyle(GUI.skin.box)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 12
            };
            GUILayout.Label(theme.badgeStampText, stampStyle);

            GUILayout.Space(8f);
            GUI.contentColor = theme.TextColor;
            if (GUILayout.Button("X Close", GUILayout.Width(76f), GUILayout.Height(26f)))
            {
                Close();
            }
            GUILayout.EndHorizontal();

            GUI.contentColor = theme.MutedTextColor;
            string factionLabel = ActiveFactionDef != null ? $"Faction: {ActiveFactionDef.id} ({ActiveFactionDef.bossPersonality})" : $"Group: {ActiveNpcDef.group}";
            GUILayout.Label($"Theme: {theme.themeId}  |  Role: {ActiveNpcDef.role}  |  {factionLabel}  |  Camera: {theme.cameraFramingPreset}");

            GUI.contentColor = prev;
        }

        private void DrawPortraitColumn(NPCUIThemeConfig theme)
        {
            Color prev = GUI.contentColor;
            GUILayout.BeginVertical(GUILayout.Width(176f));

            Rect portraitBox = GUILayoutUtility.GetRect(168f, 168f, GUILayout.Width(168f), GUILayout.Height(168f));
            DrawBorderedBox(portraitBox, theme.PanelColor, theme.BorderColor, 2f);

            if (ActivePortraitTexture != null)
            {
                Rect inner = new Rect(portraitBox.x + 4f, portraitBox.y + 4f, portraitBox.width - 8f, portraitBox.height - 8f);
                GUI.DrawTexture(inner, ActivePortraitTexture, ScaleMode.ScaleToFit);
            }
            else
            {
                GUI.contentColor = theme.MutedTextColor;
                GUI.Label(new Rect(portraitBox.x + 12f, portraitBox.y + 72f, portraitBox.width - 24f, 32f), ActiveNpcDef.portraitIconId);
            }

            GUI.contentColor = theme.TextColor;
            if (theme.showTrustMeter)
            {
                int trust = GetCurrentNpcTrust(ActiveNpcId);
                GUILayout.Label($"NPC Trust: {trust}/100");
            }

            if (theme.showReputationMeter && ActiveFactionDef != null)
            {
                int rep = GetCurrentFactionRep(ActiveFactionDef.id);
                GUILayout.Label($"Faction Rep: {rep}/100");
            }

            if (theme.supportsExpressivePortraits)
            {
                GUI.contentColor = theme.PrimaryAccentColor;
                GUILayout.Label($"Mood: {CurrentExpression}");
                GUI.contentColor = theme.TextColor;
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Calm")) SetPortraitExpression(PortraitExpression.Neutral);
                if (GUILayout.Button("Stern")) SetPortraitExpression(PortraitExpression.Stern);
                if (GUILayout.Button("Pleased")) SetPortraitExpression(PortraitExpression.Pleased);
                GUILayout.EndHorizontal();
            }

            GUILayout.EndVertical();
            GUI.contentColor = prev;
        }

        private void DrawSpecializedPanel(NPCUIThemeConfig theme)
        {
            Color prev = GUI.contentColor;
            GUI.contentColor = theme.TextColor;

            switch (theme.specializedPanelType)
            {
                case NPCSpecializedPanelType.BlackMarketTerminal:
                    DrawBlackMarketTerminalPanel(theme);
                    break;
                case NPCSpecializedPanelType.MafiaHonorLedger:
                    DrawMafiaHonorLedgerPanel(theme);
                    break;
                case NPCSpecializedPanelType.CartelFreightManifest:
                    DrawCartelFreightManifestPanel(theme);
                    break;
                case NPCSpecializedPanelType.StreetBarterIntel:
                    DrawStreetBarterIntelPanel(theme);
                    break;
                case NPCSpecializedPanelType.CorporateAuditLaundering:
                    DrawCorporateAuditPanel(theme);
                    break;
                case NPCSpecializedPanelType.MaritimeAuctionManifest:
                    DrawMaritimeAuctionPanel(theme);
                    break;
                case NPCSpecializedPanelType.PoliceConfidentialDossier:
                    DrawPoliceDossierPanel(theme);
                    break;
                case NPCSpecializedPanelType.CinematicStoryDialogue:
                    DrawCinematicStoryPanel(theme);
                    break;
                default:
                    GUILayout.Label("Standard interaction panel.");
                    break;
            }

            GUI.contentColor = prev;
        }

        private void DrawBlackMarketTerminalPanel(NPCUIThemeConfig theme)
        {
            GUI.contentColor = theme.PrimaryAccentColor;
            GUILayout.Label(">> UNDERGROUND TERMINAL // ROTATING BLACK MARKET STOCK");
            GUI.contentColor = theme.SecondaryAccentColor;
            int mins = Mathf.FloorToInt(_stockTimerRemaining / 60f);
            int secs = Mathf.FloorToInt(_stockTimerRemaining % 60f);
            GUILayout.Label($"[STOCK ROTATION TIMER: {mins:00}:{secs:00}]   [SCAM / STING RISK: {_scamStingRiskPercent}%]");
            GUI.contentColor = theme.TextColor;

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Haggle Black Market Lot ($3,200)"))
            {
                string personality = ActiveFactionDef != null ? ActiveFactionDef.bossPersonality : "paranoid";
                _negotiation.StartNegotiation(ActiveNpcId, ActiveFactionDef?.id ?? string.Empty, personality, 3200f, true);
            }
            if (GUILayout.Button("Serial Wash Service ($750)"))
            {
                ExecuteCashAction(750f, 0f, -3f, "Serial number scrubbed. Hot machine heat signature cleared.");
            }
            GUILayout.EndHorizontal();
        }

        private void DrawMafiaHonorLedgerPanel(NPCUIThemeConfig theme)
        {
            GUI.contentColor = theme.PrimaryAccentColor;
            GUILayout.Label("HONOR LEDGER // LONG-TERM FAMILY CONTRACTS");
            GUI.contentColor = theme.TextColor;
            GUILayout.Label("• Weekly Aged Spirits & Cigar Consignment — $12,000 / 7 Days (+8 Rep)");
            GUILayout.Label("• Old Town Depot Protection Pact — -25% Police Raid Chance (+5 Rep)");

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Negotiate Contract Terms ($12,000)"))
            {
                _negotiation.StartNegotiation(ActiveNpcId, ActiveFactionDef?.id ?? "italian_mafia", "proud", 12000f, false);
            }
            if (GUILayout.Button("Sign Weekly Honor Contract"))
            {
                ApplyFactionRepAction("italian_mafia", 6, "Long-term Mafia contract sealed in the velvet ledger.");
            }
            GUILayout.EndHorizontal();
        }

        private void DrawCartelFreightManifestPanel(NPCUIThemeConfig theme)
        {
            GUI.contentColor = theme.PrimaryAccentColor;
            GUILayout.Label("FREIGHT MANIFEST // BULK CASH & TURF SPLIT");
            GUI.contentColor = theme.TextColor;
            GUILayout.Label($"Manifest #MX-409: 40x Bulk Crates  |  Turf Split Share: {Mathf.RoundToInt(_cartelTurfSplitRatio * 100f)}%");

            GUILayout.BeginHorizontal();
            GUILayout.Label("Turf Split:", GUILayout.Width(80f));
            _cartelTurfSplitRatio = GUILayout.HorizontalSlider(_cartelTurfSplitRatio, 0.10f, 0.50f);
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Negotiate Bulk Freight ($18,500)"))
            {
                _negotiation.StartNegotiation(ActiveNpcId, ActiveFactionDef?.id ?? "mexico_cartel", "impatient", 18500f, false);
            }
            if (GUILayout.Button("Dispatch Freight Manifest"))
            {
                ApplyFactionRepAction("mexico_cartel", 5, $"Freight dispatched with {Mathf.RoundToInt(_cartelTurfSplitRatio * 100f)}% turf split.");
            }
            GUILayout.EndHorizontal();
        }

        private void DrawStreetBarterIntelPanel(NPCUIThemeConfig theme)
        {
            GUI.contentColor = theme.PrimaryAccentColor;
            GUILayout.Label("BLOCK ZERO // STREET BARTER & STREET INTEL");
            GUI.contentColor = theme.SecondaryAccentColor;
            GUILayout.Label("NEON BOARD: Swap surplus product for burner phones, spray tags, or patrol routes.");
            GUI.contentColor = theme.TextColor;

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Barter Street Bundle ($2,400)"))
            {
                _negotiation.StartNegotiation(ActiveNpcId, ActiveFactionDef?.id ?? "street_gang", "greedy", 2400f, true);
            }
            if (GUILayout.Button("Buy Street Intel ($400)"))
            {
                ExecuteCashAction(400f, 0f, -2f, "Street Intel acquired: Police patrol shifted away from Residential North.");
            }
            GUILayout.EndHorizontal();
        }

        private void DrawCorporateAuditPanel(NPCUIThemeConfig theme)
        {
            GUI.contentColor = theme.PrimaryAccentColor;
            GUILayout.Label("CORPORATE AUDIT TRAIL // SHELL COMPANY LAUNDERING");
            GUI.contentColor = theme.MutedTextColor;
            float legalFeeRate = 0.18f;
            float cleanYield = Mathf.Round(_launderAmount * (1f - legalFeeRate));
            GUILayout.Label($"Compliance Fee: {legalFeeRate * 100f:0}%  |  Dirty Input: ${_launderAmount:N0} -> Clean Output: ${cleanYield:N0}");
            GUI.contentColor = theme.TextColor;

            GUILayout.BeginHorizontal();
            GUILayout.Label("Launder Amt:", GUILayout.Width(95f));
            _launderAmount = Mathf.Round(GUILayout.HorizontalSlider(_launderAmount, 500f, 25000f) / 100f) * 100f;
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"Execute Audited Launder (${_launderAmount:N0})"))
            {
                ExecuteLaunderAction(_launderAmount, legalFeeRate);
            }
            if (GUILayout.Button("Negotiate Fee Rate ($9,500)"))
            {
                _negotiation.StartNegotiation(ActiveNpcId, ActiveFactionDef?.id ?? "corporate_syndicate", "cold", 9500f, true);
            }
            GUILayout.EndHorizontal();
        }

        private void DrawMaritimeAuctionPanel(NPCUIThemeConfig theme)
        {
            GUI.contentColor = theme.PrimaryAccentColor;
            GUILayout.Label("HARBOR SHIP SCHEDULE // LIVE CONTAINER AUCTION");
            GUI.contentColor = theme.SecondaryAccentColor;
            int mins = Mathf.FloorToInt(_auctionTimerRemaining / 60f);
            int secs = Mathf.FloorToInt(_auctionTimerRemaining % 60f);
            GUILayout.Label($"Vessel MV-CORSAIR Berth #7  |  Container Auction Ends In: {mins:00}:{secs:00}  |  Top Bid: ${_auctionCurrentBid:N0}");
            GUI.contentColor = theme.TextColor;

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"Place Auction Bid (+${500:N0})"))
            {
                _auctionCurrentBid += 500f;
                SimpleAudioPlayer.PlaySfx2D("SFX_BlackMarket_Auction_Gavel", 0.9f);
                _statusMessage = $"Bid placed: ${_auctionCurrentBid:N0} on sealed Container #7-B.";
            }
            if (GUILayout.Button("Negotiate Pier Slot ($6,000)"))
            {
                _negotiation.StartNegotiation(ActiveNpcId, ActiveFactionDef?.id ?? "dock_pirates", "pragmatic", 6000f, true);
            }
            GUILayout.EndHorizontal();
        }

        private void DrawPoliceDossierPanel(NPCUIThemeConfig theme)
        {
            GUI.contentColor = theme.StampColor;
            GUILayout.Label("[CONFIDENTIAL / REDACTED]  PRECINCT INVESTIGATION FILE #404-B");
            GUI.contentColor = theme.TextColor;
            float heat = ServerAuthorityBus.Instance != null ? ServerAuthorityBus.Instance.LocalPlayerState.heat : 0f;
            GUILayout.Label($"Subject Heat Index: {heat:0.0}/100  |  Active Warrants: {(heat >= 60f ? "ACTIVE" : "SEALED")}");

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Erase Evidence (-20 Heat / $2,500)"))
            {
                ExecuteCashAction(2500f, 0f, -20f, "Evidence dossier shredded. Heat reduced by 20.");
            }
            if (GUILayout.Button("Seized Goods Auction ($4,200)"))
            {
                _negotiation.StartNegotiation(ActiveNpcId, ActiveFactionDef?.id ?? "corrupt_police", "cautious", 4200f, true);
            }
            GUILayout.EndHorizontal();
        }

        private void DrawCinematicStoryPanel(NPCUIThemeConfig theme)
        {
            GUI.contentColor = theme.PrimaryAccentColor;
            GUILayout.Label($"{theme.badgeStampText}  //  STORY DIALOGUE");
            GUI.contentColor = theme.TextColor;
            GUILayout.Label(_statusMessage);
            GUILayout.Space(8f);

            for (int i = 0; i < _activeStoryChoices.Count; i++)
            {
                var choice = _activeStoryChoices[i];
                string trustPreview = choice.trustDelta >= 0 ? $"+{choice.trustDelta} Trust" : $"{choice.trustDelta} Trust";
                if (GUILayout.Button($"{i + 1}. {choice.label}  ({trustPreview})", GUILayout.Height(30f)))
                {
                    SelectStoryChoice(i);
                }
            }
        }

        private void DrawFooterStatus(NPCUIThemeConfig theme)
        {
            Color prev = GUI.contentColor;
            GUI.contentColor = theme.MutedTextColor;
            GUILayout.Label($"Status: {_statusMessage}  [ESC to close]");
            GUI.contentColor = prev;
        }

        private void ExecuteCashAction(float cost, float cleanDelta, float heatDelta, string successMsg)
        {
            if (ServerAuthorityBus.Instance != null)
            {
                ulong cid = ServerAuthorityBus.Instance.LocalClientId;
                if (cost > 0f && !ServerAuthorityBus.Instance.TrySpendAnyCash(cid, cost))
                {
                    _statusMessage = $"Insufficient funds (need ${cost:N0}).";
                    return;
                }
                if (!Mathf.Approximately(cleanDelta, 0f))
                    ServerAuthorityBus.Instance.AddCash(cid, cleanDelta, 0f);
                if (!Mathf.Approximately(heatDelta, 0f))
                    ServerAuthorityBus.Instance.AddHeat(cid, heatDelta);
            }
            if (ActiveThemeConfig != null)
                SimpleAudioPlayer.PlaySfx2D(ActiveThemeConfig.actionSfxId, 0.85f);
            _statusMessage = successMsg;
        }

        private void ExecuteLaunderAction(float dirtyAmount, float feeRate)
        {
            float cleanYield = Mathf.Round(dirtyAmount * (1f - feeRate));
            if (ServerAuthorityBus.Instance != null)
            {
                ulong cid = ServerAuthorityBus.Instance.LocalClientId;
                if (!ServerAuthorityBus.Instance.TrySpendDirtyCash(cid, dirtyAmount))
                {
                    _statusMessage = $"Need ${dirtyAmount:N0} in dirty cash to launder.";
                    return;
                }
                ServerAuthorityBus.Instance.AddCash(cid, cleanYield, 0f);
            }
            if (ActiveThemeConfig != null)
                SimpleAudioPlayer.PlaySfx2D(ActiveThemeConfig.actionSfxId, 0.85f);
            _statusMessage = $"Laundered ${dirtyAmount:N0} dirty -> ${cleanYield:N0} clean via shell audit.";
        }

        private void ApplyFactionRepAction(string factionId, int repDelta, string message)
        {
            if (ServerAuthorityBus.Instance != null)
            {
                ServerAuthorityBus.Instance.ModifyFactionRep(ServerAuthorityBus.Instance.LocalClientId, factionId, repDelta);
            }
            if (ActiveThemeConfig != null)
                SimpleAudioPlayer.PlaySfx2D(ActiveThemeConfig.actionSfxId, 0.85f);
            _statusMessage = message;
        }

        private void DrawBorderedBox(Rect rect, Color fillColor, Color borderColor, float borderThickness)
        {
            Texture2D borderTex = GetSolidTexture("b_" + ColorUtility.ToHtmlStringRGBA(borderColor), borderColor);
            Texture2D fillTex = GetSolidTexture("f_" + ColorUtility.ToHtmlStringRGBA(fillColor), fillColor);

            GUI.DrawTexture(rect, borderTex);
            Rect inner = new Rect(
                rect.x + borderThickness,
                rect.y + borderThickness,
                rect.width - borderThickness * 2f,
                rect.height - borderThickness * 2f);
            GUI.DrawTexture(inner, fillTex);
        }

        private Texture2D GetSolidTexture(string key, Color color)
        {
            if (_solidTexCache.TryGetValue(key, out var tex) && tex != null)
                return tex;

            var created = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            created.SetPixel(0, 0, color);
            created.Apply();
            _solidTexCache[key] = created;
            return created;
        }

        private static bool WasEscapePressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
                return Keyboard.current.escapeKey.wasPressedThisFrame;
            return false;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }
    }
}
