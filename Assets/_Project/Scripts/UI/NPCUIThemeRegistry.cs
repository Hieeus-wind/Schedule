using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScheduleI.UI
{
    public enum NPCSpecializedPanelType
    {
        BlackMarketTerminal = 0,
        MafiaHonorLedger = 1,
        CartelFreightManifest = 2,
        StreetBarterIntel = 3,
        CorporateAuditLaundering = 4,
        MaritimeAuctionManifest = 5,
        PoliceConfidentialDossier = 6,
        CinematicStoryDialogue = 7,
        StandardShop = 8,
        StandardCustomer = 9
    }

    public enum NPCCameraFramingPreset
    {
        TightAlleyTerminal = 0,
        BossDeskMedium = 1,
        WarehouseWide = 2,
        StreetCornerLow = 3,
        BoardroomClean = 4,
        HarborOverShoulder = 5,
        InterrogationTight = 6,
        RuleOfThirdsCinematic = 7,
        StandardDoorstep = 8
    }

    public enum NPCTitleStyle
    {
        MonospaceTerminal = 0,
        SerifGoldLedger = 1,
        StencilFreight = 2,
        GraffitiNeon = 3,
        CorporateSansClean = 4,
        MaritimeManifest = 5,
        TypewriterDossier = 6,
        CinematicLetterbox = 7,
        StandardPlain = 8
    }

    [Serializable]
    public class NPCUIThemeConfig
    {
        public string themeId;
        public string displayName;
        public bool isSpecialNpcTheme;

        [Header("Hex Palette")]
        public string backgroundHex;
        public string panelHex;
        public string borderHex;
        public string primaryAccentHex;
        public string secondaryAccentHex;
        public string textHex;
        public string mutedTextHex;
        public string stampHex;

        [Header("Style & Metadata")]
        public NPCTitleStyle titleStyle;
        public string badgeStampText;
        public string openSfxId;
        public string actionSfxId;
        public NPCCameraFramingPreset cameraFramingPreset;
        public float cameraFov;
        public bool enableDepthOfField;
        public bool supportsExpressivePortraits;
        public NPCSpecializedPanelType specializedPanelType;

        [Header("Feature Flags")]
        public bool showTrustMeter;
        public bool showReputationMeter;
        public bool showScamStingRisk;
        public bool showRotatingStockTimer;
        public bool showHaggleAction;
        public bool showSerialWashAction;
        public bool showLongTermContracts;
        public bool showFreightManifest;
        public bool showStreetBarterIntel;
        public bool showAuditLaundering;
        public bool showShipScheduleAuction;
        public bool showEvidenceErasureSeizedAuction;
        public bool showStoryChoices;

        public Color BackgroundColor => NPCUIThemeRegistry.ParseHexColor(backgroundHex, new Color(0.08f, 0.09f, 0.11f, 0.96f));
        public Color PanelColor => NPCUIThemeRegistry.ParseHexColor(panelHex, new Color(0.12f, 0.14f, 0.17f, 0.95f));
        public Color BorderColor => NPCUIThemeRegistry.ParseHexColor(borderHex, Color.white);
        public Color PrimaryAccentColor => NPCUIThemeRegistry.ParseHexColor(primaryAccentHex, Color.yellow);
        public Color SecondaryAccentColor => NPCUIThemeRegistry.ParseHexColor(secondaryAccentHex, Color.green);
        public Color TextColor => NPCUIThemeRegistry.ParseHexColor(textHex, Color.white);
        public Color MutedTextColor => NPCUIThemeRegistry.ParseHexColor(mutedTextHex, new Color(0.7f, 0.72f, 0.76f, 1f));
        public Color StampColor => NPCUIThemeRegistry.ParseHexColor(stampHex, new Color(0.85f, 0.18f, 0.18f, 1f));
    }

    /// <summary>
    /// Data-driven theme registry mapping ALL 8 Special NPC uiThemeId values from special_npcs.json
    /// (plus standard_shop and standard_customer) to complete NPCUIThemeConfig profiles.
    /// </summary>
    public class NPCUIThemeRegistry : MonoBehaviour
    {
        public static NPCUIThemeRegistry Instance { get; private set; }

        public const string ThemeDarkUndergroundTerminal = "dark_underground_terminal";
        public const string ThemeVelvetGoldLedger = "velvet_gold_ledger";
        public const string ThemeDesertStencilFreight = "desert_stencil_freight";
        public const string ThemeGraffitiGrunge = "graffiti_grunge";
        public const string ThemeCleanCorporateAudit = "clean_corporate_audit";
        public const string ThemeMaritimeManifest = "maritime_manifest";
        public const string ThemeConfidentialPoliceDossier = "confidential_police_dossier";
        public const string ThemeCinematicStoryDialogue = "cinematic_story_dialogue";
        public const string ThemeStandardShop = "standard_shop";
        public const string ThemeStandardCustomer = "standard_customer";

        public static readonly string[] AllSpecialNpcThemeIds =
        {
            ThemeDarkUndergroundTerminal,
            ThemeVelvetGoldLedger,
            ThemeDesertStencilFreight,
            ThemeGraffitiGrunge,
            ThemeCleanCorporateAudit,
            ThemeMaritimeManifest,
            ThemeConfidentialPoliceDossier,
            ThemeCinematicStoryDialogue
        };

        private static readonly Dictionary<string, NPCUIThemeConfig> s_themes = BuildDefaultThemes();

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

        public static bool IsSpecialNpcTheme(string uiThemeId)
        {
            if (string.IsNullOrEmpty(uiThemeId)) return false;
            return s_themes.TryGetValue(uiThemeId, out var cfg) && cfg.isSpecialNpcTheme;
        }

        public static bool TryGetTheme(string uiThemeId, out NPCUIThemeConfig config)
        {
            if (!string.IsNullOrEmpty(uiThemeId) && s_themes.TryGetValue(uiThemeId, out config))
                return true;

            config = null;
            return false;
        }

        /// <summary>
        /// Returns the exact registered theme config for uiThemeId, or null if unregistered.
        /// Never silently substitutes a generic theme for a Special NPC theme.
        /// </summary>
        public static NPCUIThemeConfig GetTheme(string uiThemeId)
        {
            return TryGetTheme(uiThemeId, out var cfg) ? cfg : null;
        }

        public static IReadOnlyList<NPCUIThemeConfig> GetAllSpecialThemes()
        {
            var list = new List<NPCUIThemeConfig>(AllSpecialNpcThemeIds.Length);
            for (int i = 0; i < AllSpecialNpcThemeIds.Length; i++)
            {
                if (s_themes.TryGetValue(AllSpecialNpcThemeIds[i], out var cfg))
                    list.Add(cfg);
            }
            return list;
        }

        public static bool HasAllSpecialThemes()
        {
            for (int i = 0; i < AllSpecialNpcThemeIds.Length; i++)
            {
                if (!s_themes.TryGetValue(AllSpecialNpcThemeIds[i], out var cfg) || cfg == null || !cfg.isSpecialNpcTheme)
                    return false;
            }
            return true;
        }

        public static void RegisterOrOverrideTheme(NPCUIThemeConfig config)
        {
            if (config == null || string.IsNullOrEmpty(config.themeId)) return;
            s_themes[config.themeId] = config;
        }

        public static Color ParseHexColor(string hex, Color fallback)
        {
            if (string.IsNullOrEmpty(hex)) return fallback;
            string normalized = hex[0] == '#' ? hex : "#" + hex;
            if (ColorUtility.TryParseHtmlString(normalized, out Color parsed))
                return parsed;
            return fallback;
        }

        private static Dictionary<string, NPCUIThemeConfig> BuildDefaultThemes()
        {
            var map = new Dictionary<string, NPCUIThemeConfig>(StringComparer.Ordinal);

            // 1. dark_underground_terminal
            map[ThemeDarkUndergroundTerminal] = new NPCUIThemeConfig
            {
                themeId = ThemeDarkUndergroundTerminal,
                displayName = "Underground Terminal",
                isSpecialNpcTheme = true,
                backgroundHex = "#0D1117",
                panelHex = "#161B22",
                borderHex = "#F59E0B",
                primaryAccentHex = "#F59E0B",
                secondaryAccentHex = "#22C55E",
                textHex = "#E6EDF3",
                mutedTextHex = "#8B949E",
                stampHex = "#F59E0B",
                titleStyle = NPCTitleStyle.MonospaceTerminal,
                badgeStampText = "ENCRYPTED // DARK TERMINAL",
                openSfxId = "SFX_Phone_Tap",
                actionSfxId = "SFX_Depot_Safe_Beep",
                cameraFramingPreset = NPCCameraFramingPreset.TightAlleyTerminal,
                cameraFov = 50f,
                enableDepthOfField = false,
                supportsExpressivePortraits = false,
                specializedPanelType = NPCSpecializedPanelType.BlackMarketTerminal,
                showTrustMeter = true,
                showScamStingRisk = true,
                showRotatingStockTimer = true,
                showHaggleAction = true,
                showSerialWashAction = true
            };

            // 2. velvet_gold_ledger
            map[ThemeVelvetGoldLedger] = new NPCUIThemeConfig
            {
                themeId = ThemeVelvetGoldLedger,
                displayName = "Velvet & Gold Ledger",
                isSpecialNpcTheme = true,
                backgroundHex = "#2B1216",
                panelHex = "#3A181E",
                borderHex = "#D4AF37",
                primaryAccentHex = "#D4AF37",
                secondaryAccentHex = "#F3E5AB",
                textHex = "#FDF6E3",
                mutedTextHex = "#C9A98D",
                stampHex = "#D4AF37",
                titleStyle = NPCTitleStyle.SerifGoldLedger,
                badgeStampText = "LA FAMIGLIA // HONOR LEDGER",
                openSfxId = "SFX_Faction_Deal_Stamp",
                actionSfxId = "SFX_Cash_Count_Paper",
                cameraFramingPreset = NPCCameraFramingPreset.BossDeskMedium,
                cameraFov = 46f,
                enableDepthOfField = true,
                supportsExpressivePortraits = false,
                specializedPanelType = NPCSpecializedPanelType.MafiaHonorLedger,
                showReputationMeter = true,
                showHaggleAction = true,
                showLongTermContracts = true
            };

            // 3. desert_stencil_freight
            map[ThemeDesertStencilFreight] = new NPCUIThemeConfig
            {
                themeId = ThemeDesertStencilFreight,
                displayName = "Desert Stencil Freight",
                isSpecialNpcTheme = true,
                backgroundHex = "#261C15",
                panelHex = "#33251B",
                borderHex = "#D97706",
                primaryAccentHex = "#D97706",
                secondaryAccentHex = "#FBBF24",
                textHex = "#FEF3C7",
                mutedTextHex = "#BFA78A",
                stampHex = "#D97706",
                titleStyle = NPCTitleStyle.StencilFreight,
                badgeStampText = "FREIGHT MANIFEST // BULK SPLIT",
                openSfxId = "SFX_Door_Knock_Metal",
                actionSfxId = "SFX_Cash_Count_Paper",
                cameraFramingPreset = NPCCameraFramingPreset.WarehouseWide,
                cameraFov = 54f,
                enableDepthOfField = false,
                supportsExpressivePortraits = false,
                specializedPanelType = NPCSpecializedPanelType.CartelFreightManifest,
                showReputationMeter = true,
                showHaggleAction = true,
                showFreightManifest = true
            };

            // 4. graffiti_grunge
            map[ThemeGraffitiGrunge] = new NPCUIThemeConfig
            {
                themeId = ThemeGraffitiGrunge,
                displayName = "Graffiti Grunge",
                isSpecialNpcTheme = true,
                backgroundHex = "#1C1C22",
                panelHex = "#262630",
                borderHex = "#A855F7",
                primaryAccentHex = "#A855F7",
                secondaryAccentHex = "#84CC16",
                textHex = "#F4F4F5",
                mutedTextHex = "#A1A1AA",
                stampHex = "#84CC16",
                titleStyle = NPCTitleStyle.GraffitiNeon,
                badgeStampText = "BLOCK ZERO // STREET BARTER",
                openSfxId = "SFX_Door_Knock_Metal",
                actionSfxId = "SFX_UI_Unlock_Card",
                cameraFramingPreset = NPCCameraFramingPreset.StreetCornerLow,
                cameraFov = 56f,
                enableDepthOfField = false,
                supportsExpressivePortraits = false,
                specializedPanelType = NPCSpecializedPanelType.StreetBarterIntel,
                showTrustMeter = true,
                showReputationMeter = true,
                showHaggleAction = true,
                showStreetBarterIntel = true
            };

            // 5. clean_corporate_audit
            map[ThemeCleanCorporateAudit] = new NPCUIThemeConfig
            {
                themeId = ThemeCleanCorporateAudit,
                displayName = "Clean Corporate Audit",
                isSpecialNpcTheme = true,
                backgroundHex = "#F8FAFC",
                panelHex = "#E2E8F0",
                borderHex = "#0F172A",
                primaryAccentHex = "#0F172A",
                secondaryAccentHex = "#0284C7",
                textHex = "#0F172A",
                mutedTextHex = "#475569",
                stampHex = "#0284C7",
                titleStyle = NPCTitleStyle.CorporateSansClean,
                badgeStampText = "CORPORATE COMPLIANCE // AUDIT TRAIL",
                openSfxId = "SFX_UI_Cash_Register",
                actionSfxId = "SFX_Faction_Deal_Stamp",
                cameraFramingPreset = NPCCameraFramingPreset.BoardroomClean,
                cameraFov = 48f,
                enableDepthOfField = false,
                supportsExpressivePortraits = false,
                specializedPanelType = NPCSpecializedPanelType.CorporateAuditLaundering,
                showReputationMeter = true,
                showHaggleAction = true,
                showAuditLaundering = true
            };

            // 6. maritime_manifest
            map[ThemeMaritimeManifest] = new NPCUIThemeConfig
            {
                themeId = ThemeMaritimeManifest,
                displayName = "Maritime Manifest",
                isSpecialNpcTheme = true,
                backgroundHex = "#0C1F2C",
                panelHex = "#122C3E",
                borderHex = "#38BDF8",
                primaryAccentHex = "#38BDF8",
                secondaryAccentHex = "#F59E0B",
                textHex = "#E0F2FE",
                mutedTextHex = "#7DD3FC",
                stampHex = "#38BDF8",
                titleStyle = NPCTitleStyle.MaritimeManifest,
                badgeStampText = "HARBOR MANIFEST // CONTAINER AUCTION",
                openSfxId = "SFX_BlackMarket_Auction_Gavel",
                actionSfxId = "SFX_BlackMarket_Auction_Gavel",
                cameraFramingPreset = NPCCameraFramingPreset.HarborOverShoulder,
                cameraFov = 52f,
                enableDepthOfField = false,
                supportsExpressivePortraits = false,
                specializedPanelType = NPCSpecializedPanelType.MaritimeAuctionManifest,
                showReputationMeter = true,
                showHaggleAction = true,
                showShipScheduleAuction = true
            };

            // 7. confidential_police_dossier
            map[ThemeConfidentialPoliceDossier] = new NPCUIThemeConfig
            {
                themeId = ThemeConfidentialPoliceDossier,
                displayName = "Confidential Police Dossier",
                isSpecialNpcTheme = true,
                backgroundHex = "#E5DCC5",
                panelHex = "#D8CCB0",
                borderHex = "#991B1B",
                primaryAccentHex = "#B91C1C",
                secondaryAccentHex = "#1E293B",
                textHex = "#1C1917",
                mutedTextHex = "#57534E",
                stampHex = "#DC2626",
                titleStyle = NPCTitleStyle.TypewriterDossier,
                badgeStampText = "CONFIDENTIAL / REDACTED",
                openSfxId = "SFX_Police_Radio_Chatter",
                actionSfxId = "SFX_Faction_Deal_Stamp",
                cameraFramingPreset = NPCCameraFramingPreset.InterrogationTight,
                cameraFov = 45f,
                enableDepthOfField = true,
                supportsExpressivePortraits = false,
                specializedPanelType = NPCSpecializedPanelType.PoliceConfidentialDossier,
                showReputationMeter = true,
                showHaggleAction = true,
                showEvidenceErasureSeizedAuction = true
            };

            // 8. cinematic_story_dialogue
            map[ThemeCinematicStoryDialogue] = new NPCUIThemeConfig
            {
                themeId = ThemeCinematicStoryDialogue,
                displayName = "Cinematic Story Dialogue",
                isSpecialNpcTheme = true,
                backgroundHex = "#111318",
                panelHex = "#1A1E26",
                borderHex = "#EAB308",
                primaryAccentHex = "#EAB308",
                secondaryAccentHex = "#60A5FA",
                textHex = "#F8FAFC",
                mutedTextHex = "#94A3B8",
                stampHex = "#EAB308",
                titleStyle = NPCTitleStyle.CinematicLetterbox,
                badgeStampText = "[Main Quest / Clue]",
                openSfxId = "SFX_UI_Unlock_Card",
                actionSfxId = "SFX_Phone_Tap",
                cameraFramingPreset = NPCCameraFramingPreset.RuleOfThirdsCinematic,
                cameraFov = 42f,
                enableDepthOfField = true,
                supportsExpressivePortraits = true,
                specializedPanelType = NPCSpecializedPanelType.CinematicStoryDialogue,
                showTrustMeter = true,
                showStoryChoices = true
            };

            // Standard (non-special) themes from special_npcs.json
            map[ThemeStandardShop] = new NPCUIThemeConfig
            {
                themeId = ThemeStandardShop,
                displayName = "Standard Shop",
                isSpecialNpcTheme = false,
                backgroundHex = "#1E293B",
                panelHex = "#334155",
                borderHex = "#94A3B8",
                primaryAccentHex = "#38BDF8",
                secondaryAccentHex = "#22C55E",
                textHex = "#F8FAFC",
                mutedTextHex = "#CBD5E1",
                stampHex = "#38BDF8",
                titleStyle = NPCTitleStyle.StandardPlain,
                badgeStampText = "LOCAL SHOP",
                openSfxId = "SFX_UI_Cash_Register",
                actionSfxId = "SFX_UI_Cash_Register",
                cameraFramingPreset = NPCCameraFramingPreset.StandardDoorstep,
                cameraFov = 58f,
                enableDepthOfField = false,
                supportsExpressivePortraits = false,
                specializedPanelType = NPCSpecializedPanelType.StandardShop
            };

            map[ThemeStandardCustomer] = new NPCUIThemeConfig
            {
                themeId = ThemeStandardCustomer,
                displayName = "Standard Customer",
                isSpecialNpcTheme = false,
                backgroundHex = "#1F2937",
                panelHex = "#374151",
                borderHex = "#6B7280",
                primaryAccentHex = "#10B981",
                secondaryAccentHex = "#FBBF24",
                textHex = "#F9FAFB",
                mutedTextHex = "#D1D5DB",
                stampHex = "#10B981",
                titleStyle = NPCTitleStyle.StandardPlain,
                badgeStampText = "CUSTOMER",
                openSfxId = "SFX_Door_Open_Creak",
                actionSfxId = "SFX_Cash_Count_Paper",
                cameraFramingPreset = NPCCameraFramingPreset.StandardDoorstep,
                cameraFov = 58f,
                enableDepthOfField = false,
                supportsExpressivePortraits = false,
                specializedPanelType = NPCSpecializedPanelType.StandardCustomer,
                showTrustMeter = true
            };

            // V5 canonical theme_* aliases mapping to the 8 Special NPC themes
            map["theme_dark_terminal"] = map[ThemeDarkUndergroundTerminal];
            map["theme_velvet_gold"] = map[ThemeVelvetGoldLedger];
            map["theme_desert_freight"] = map[ThemeDesertStencilFreight];
            map["theme_graffiti_grunge"] = map[ThemeGraffitiGrunge];
            map["theme_corporate_audit"] = map[ThemeCleanCorporateAudit];
            map["theme_maritime_manifest"] = map[ThemeMaritimeManifest];
            map["theme_police_dossier"] = map[ThemeConfidentialPoliceDossier];
            map["theme_cinematic_story"] = map[ThemeCinematicStoryDialogue];

            return map;
        }
    }
}
