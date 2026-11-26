using System;
using System.Collections.Generic;

namespace ScheduleI.Core
{
    // ======================== 1. ITEMS (items.json) ========================
    [Serializable]
    public class ItemsFile
    {
        public int version;
        public List<ItemDef> items = new List<ItemDef>();
    }

    [Serializable]
    public class ItemDef
    {
        public string id;
        public string nameKey;
        public string descKey;
        public string category;
        public string chainId;
        public float basePrice;
        public int stackSize;
        public float weight;
        public string iconId;
        public string modelId;
        public List<string> sources = new List<string>();
    }

    // ======================== 2. MACHINES (machines.json) ========================
    [Serializable]
    public class MachinesFile
    {
        public int version;
        public List<string> chassisTemplates = new List<string>();
        public List<MachineDef> machines = new List<MachineDef>();
    }

    [Serializable]
    public class MachineDef
    {
        public string id;
        public string nameKey;
        public string descKey;
        public string category;
        public int tier;
        public string chassisTemplate;
        public string modelId;
        public string iconId;
        public List<string> inputs = new List<string>();
        public List<string> outputs = new List<string>();
        public float power;
        public float noise;
        public float smell;
        public float heat;
        public int unlockRank;
        public string unlockId;
        public float price;
        public string upgradeTo;
        public bool isHeavy;
        public bool canAppearBlackMarket;
    }

    // ======================== 3. RECIPES & MIXING (recipes.json) ========================
    [Serializable]
    public class RecipesFile
    {
        public int version;
        public List<RecipeDef> recipes = new List<RecipeDef>();
        public List<MixingRuleDef> mixingRules = new List<MixingRuleDef>();
    }

    [Serializable]
    public class RecipeItemAmount
    {
        public string itemId;
        public int qty;
    }

    [Serializable]
    public class RecipeDef
    {
        public string id;
        public string nameKey;
        public string descKey;
        public string chainId;
        public string stationCategory;
        public List<RecipeItemAmount> inputs = new List<RecipeItemAmount>();
        public List<RecipeItemAmount> outputs = new List<RecipeItemAmount>();
        public float durationSeconds;
        public int qualityBase;
        public float smellDelta;
        public float heatDelta;
        public float noiseDelta;
        public int unlockRank;
    }

    [Serializable]
    public class MixingRuleDef
    {
        public string id;
        public string additiveItemId;
        public List<string> validBaseItems = new List<string>();
        public int qualityBonus;
        public string colorTintHex;
        public float priceMultiplier;
        public string namePrefixKey;
        public string nameSuffixKey;
        public string effectTag;
        public float smellModifier;
    }

    // ======================== 4. APPS (apps.json) ========================
    [Serializable]
    public class AppsFile
    {
        public string schemaVersion;
        public List<AppDef> apps = new List<AppDef>();
    }

    [Serializable]
    public class AppDef
    {
        public string id;
        public string nameKey;
        public string descKey;
        public string iconId;
        public string unlockId;
        public string category;
        public bool requiresSignal;
        public int minPhoneTier;
    }

    // ======================== 5. NOTIFICATIONS (notifications.json) ========================
    [Serializable]
    public class NotificationsFile
    {
        public string schemaVersion;
        public List<NotificationPriorityDef> priorities = new List<NotificationPriorityDef>();
        public DndRulesDef dndRules = new DndRulesDef();
        public AntiSpamRulesDef antiSpamRules = new AntiSpamRulesDef();
        public List<NotificationChannelDef> channels = new List<NotificationChannelDef>();
        public List<NotificationTemplateDef> templates = new List<NotificationTemplateDef>();
    }

    [Serializable]
    public class NotificationPriorityDef
    {
        public string id;
        public int rank;
        public float bannerDurationSec;
        public bool bypassesDnd;
        public string vibratePattern;
        public string sfxId;
        public bool showOnLockScreen;
    }

    [Serializable]
    public class DndRulesDef
    {
        public bool defaultEnabled;
        public List<string> alwaysAllowPriorities = new List<string>();
        public List<string> userAllowlistChannels = new List<string>();
        public int quietHoursStart;
        public int quietHoursEnd;
    }

    [Serializable]
    public class AntiSpamRulesDef
    {
        public float defaultGroupCooldownSec;
        public float minCooldownSec;
        public float maxCooldownSec;
        public int collapseThreshold;
        public string collapsedTitleKey;
        public string collapsedBodyKey;
    }

    [Serializable]
    public class NotificationChannelDef
    {
        public string id;
        public string nameKey;
        public string appId;
        public string defaultPriority;
        public float groupCooldownSec;
        public bool canMute;
    }

    [Serializable]
    public class NotificationTemplateDef
    {
        public string id;
        public string channelId;
        public string priority;
        public string groupKey;
        public string cardStyle;
        public string titleKey;
        public string bodyKey;
        public List<string> actions = new List<string>();
    }

    // ======================== 6. DEPOTS (depots.json) ========================
    [Serializable]
    public class DepotsFile
    {
        public string version;
        public List<string> districts = new List<string>();
        public List<DepotTypeDef> depotTypes = new List<DepotTypeDef>();
        public List<DepotDef> depots = new List<DepotDef>();
    }

    [Serializable]
    public class DepotTypeDef
    {
        public string id;
        public string nameKey;
        public string modelId;
        public int defaultCapacity;
        public float defaultHoldHours;
    }

    [Serializable]
    public class DepotPositionHint
    {
        public float x;
        public float y;
        public float z;
        public string landmarkKey;
    }

    [Serializable]
    public class DepotDef
    {
        public string id;
        public string nameKey;
        public string districtId;
        public string depotType;
        public string modelId;
        public int capacity;
        public float holdHours;
        public float cameraRisk;
        public int burnThreshold;
        public DepotPositionHint positionHint = new DepotPositionHint();
    }

    // ======================== 7. ORDERS (orders.json) ========================
    [Serializable]
    public class OrdersFile
    {
        public string version;
        public OrderRulesDef rules = new OrderRulesDef();
        public List<OrderTemplateDef> orderTemplates = new List<OrderTemplateDef>();
    }

    [Serializable]
    public class OrderExpiryRules
    {
        public float defaultExpiryHours;
        public float gracePeriodMinutes;
        public bool autoCancelOnExpiry;
        public float expiredOrderCooldownHours;
    }

    [Serializable]
    public class OrderTrustPenalties
    {
        public int latePaymentTrustPenalty;
        public int missedPaymentTrustPenalty;
        public int wrongItemDropTrustPenalty;
        public int abandonedDropTrustPenalty;
        public float heatSpikeOnBurnedDepot;
    }

    [Serializable]
    public class OrderRulesDef
    {
        public string flow;
        public OrderExpiryRules expiryRules = new OrderExpiryRules();
        public OrderTrustPenalties trustPenalties = new OrderTrustPenalties();
    }

    [Serializable]
    public class OrderTemplateDef
    {
        public string id;
        public string nameKey;
        public string descKey;
        public string tier;
        public int minTrust;
        public string payDepotId;
        public string dropDepotId;
        public float expiryHours;
        public float paymentWindowHours;
        public int latePaymentTrustPenalty;
        public float baseRewardMultiplier;
        public int minQuantity;
        public int maxQuantity;
        public string smsTemplateId;
        public float antiDupeLockSeconds;
    }

    // ======================== 8. MESSAGE TEMPLATES (message_templates.json) ========================
    [Serializable]
    public class MessageTemplatesFile
    {
        public string version;
        public List<MessageTemplateDef> templates = new List<MessageTemplateDef>();
    }

    [Serializable]
    public class QuickReplyDef
    {
        public string id;
        public string labelKey;
        public string action;
        public int trustDelta;
    }

    [Serializable]
    public class MessageTemplateDef
    {
        public string id;
        public string category;
        public string bodyKey;
        public List<QuickReplyDef> quickReplies = new List<QuickReplyDef>();
    }

    // ======================== 9. NPC HOUSES & SCHEDULES (npc_houses_schedules.json) ========================
    [Serializable]
    public class NpcHousesSchedulesFile
    {
        public string version;
        public KnockRulesDef knockRules = new KnockRulesDef();
        public List<NpcHouseDef> houses = new List<NpcHouseDef>();
    }

    [Serializable]
    public class KnockRulesDef
    {
        public int lateNightStartHour;
        public int lateNightEndHour;
        public int spamKnockThreshold;
        public float spamKnockWindowSeconds;
        public float lateNightHeatPenalty;
        public int spamKnockTrustPenalty;
    }

    [Serializable]
    public class HourRangeDef
    {
        public int startHour;
        public int endHour;
    }

    [Serializable]
    public class NpcScheduleSlotDef
    {
        public int startHour;
        public int endHour;
        public string state; // Home, Sleep, Out, Work, Away
    }

    [Serializable]
    public class NpcHouseDef
    {
        public string doorId;
        public string ownerNpcId;
        public string districtId;
        public string buildingType;
        public string buildingModelId;
        public bool hasPeephole;
        public string doorNumber;
        public HourRangeDef windowLightHours = new HourRangeDef();
        public List<NpcScheduleSlotDef> schedule = new List<NpcScheduleSlotDef>();
    }

    // ======================== 10. SPECIAL NPCS (special_npcs.json) ========================
    [Serializable]
    public class SpecialNpcsFile
    {
        public string version;
        public List<string> uiThemes = new List<string>();
        public List<SpecialNpcDef> npcs = new List<SpecialNpcDef>();
    }

    [Serializable]
    public class SpecialNpcDef
    {
        public string id;
        public string nameKey;
        public string role;
        public string group;
        public string visualPreset;
        public string modelId;
        public string idleAnimId;
        public string portraitIconId;
        public string uiThemeId;
        public string homeDoorId;
        public bool doorPasswordRequired;
        public List<string> weeklyPasswordPool = new List<string>();
    }

    // ======================== 11. SHOPS & SUPPLIERS (shops_suppliers.json) ========================
    [Serializable]
    public class ShopsSuppliersFile
    {
        public int version;
        public List<ShopDef> shops = new List<ShopDef>();
        public List<ShopDef> suppliers = new List<ShopDef>();
    }

    [Serializable]
    public class ShopDef
    {
        public string shopId;
        public string nameKey;
        public string descKey;
        public string type;
        public string buildingModelId;
        public float restockHours;
        public float dropBoxDeliveryHours;
        public float deliveryFee;
        public List<string> inventory = new List<string>();
    }

    // ======================== 12. WORKERS (workers.json) ========================
    [Serializable]
    public class WorkersFile
    {
        public string version;
        public List<WorkerRoleDef> roles = new List<WorkerRoleDef>();
        public List<WorkerVisualVariantDef> visualVariants = new List<WorkerVisualVariantDef>();
    }

    [Serializable]
    public class WorkerRoleDef
    {
        public string id;
        public string nameKey;
        public string descKey;
        public float dailyWage;
        public int unlockRank;
        public string workAnimId;
        public List<string> hiringChannelIds = new List<string>();
        public float baseInformantChance;
        public float baseSpyChance;
    }

    [Serializable]
    public class WorkerVisualVariantDef
    {
        public string id;
        public string modelId;
        public string portraitIconId;
        public string outfitStyle;
    }

    // ======================== 13. HIRING CHANNELS (hiring_channels.json) ========================
    [Serializable]
    public class HiringChannelsFile
    {
        public string version;
        public List<HiringChannelDef> channels = new List<HiringChannelDef>();
    }

    [Serializable]
    public class HiringChannelDef
    {
        public string id;
        public string nameKey;
        public string descKey;
        public int unlockRank;
        public float listingFee;
        public float refreshHours;
        public int candidateCountMin;
        public int candidateCountMax;
        public float informantRiskModifier;
        public float spyRiskModifier;
        public List<string> availableRoles = new List<string>();
    }

    // ======================== 14. FACTIONS (factions.json) ========================
    [Serializable]
    public class FactionsFile
    {
        public string version;
        public List<ReputationTierDef> reputationTiers = new List<ReputationTierDef>();
        public List<FactionDef> factions = new List<FactionDef>();
    }

    [Serializable]
    public class ReputationTierDef
    {
        public string id;
        public string nameKey;
        public int minRep;
        public int maxRep;
        public float priceMultiplier;
        public bool embargoActive;
    }

    [Serializable]
    public class FactionDef
    {
        public string id;
        public string nameKey;
        public string descKey;
        public string bossNpcId;
        public string bossPersonality;
        public string hqDistrictId;
        public string hqBuildingModelId;
        public string crestIconId;
        public string uiThemeId;
        public int startingRep;
        public string specialty;
        public List<string> controlledDepots = new List<string>();
    }

    // ======================== 15. FACTION TRADE (faction_trade.json) ========================
    [Serializable]
    public class FactionTradeFile
    {
        public string version;
        public List<FactionDealTypeDef> dealTypes = new List<FactionDealTypeDef>();
        public List<FactionOfferDef> sampleOffers = new List<FactionOfferDef>();
    }

    [Serializable]
    public class FactionDealTypeDef
    {
        public string id;
        public string nameKey;
        public string descKey;
        public string minRepTier;
        public int repGainOnComplete;
    }

    [Serializable]
    public class FactionOfferDef
    {
        public string id;
        public string factionId;
        public string dealType;
        public string nameKey;
        public string descKey;
        public int minRep;
        public float cashValue;
        public int repDelta;
        public float durationHours;
    }

    // ======================== 16. BLACK MARKET (blackmarket.json) ========================
    [Serializable]
    public class BlackMarketFile
    {
        public string version;
        public List<BlackMarketLocationDef> locations = new List<BlackMarketLocationDef>();
        public List<BlackMarketServiceDef> services = new List<BlackMarketServiceDef>();
    }

    [Serializable]
    public class BlackMarketLocationDef
    {
        public string id;
        public string locationType;
        public string nameKey;
        public string descKey;
        public string districtId;
        public string buildingModelId;
        public string doorId;
        public string hostNpcId;
        public int openHour;
        public int closeHour;
        public string signalLamp;
        public string graffitiMark;
    }

    [Serializable]
    public class BlackMarketServiceDef
    {
        public string id;
        public string nameKey;
        public string descKey;
        public string providerNpcId;
        public float baseCost;
        public float cooldownHours;
        public float heatDelta;
        public float successRate;
    }

    // ======================== 17. BLACK MARKET MACHINES (blackmarket_machines.json) ========================
    [Serializable]
    public class BlackMarketMachinesFile
    {
        public string version;
        public List<BlackMarketMachineListingDef> listings = new List<BlackMarketMachineListingDef>();
    }

    [Serializable]
    public class BlackMarketMachineListingDef
    {
        public string id;
        public string machineId;
        public string condition;
        public bool hot;
        public string serialNumber;
        public bool requiresSerialWash;
        public bool requiresHeavyCrew;
        public float blackMarketPrice;
        public float rotationWeight;
        public string brokerNpcId;
    }

    // ======================== 18. EVENTS (events.json) ========================
    [Serializable]
    public class EventsFile
    {
        public string schemaVersion;
        public List<WorldEventDef> events = new List<WorldEventDef>();
    }

    [Serializable]
    public class WorldEventDef
    {
        public string id;
        public string nameKey;
        public string descKey;
        public string category;
        public string severity;
        public float durationHours;
        public List<string> affectedDistricts = new List<string>();
        public float cooldownDays;
    }

    // ======================== 19. UNLOCKS (unlocks.json) ========================
    [Serializable]
    public class UnlocksFile
    {
        public string schemaVersion;
        public List<UnlockDef> unlocks = new List<UnlockDef>();
    }

    [Serializable]
    public class UnlockDef
    {
        public string id;
        public string nameKey;
        public string descKey;
        public string category;
        public int requiredRank;
        public float cost;
        public List<string> prerequisiteIds = new List<string>();
        public string notificationTemplateId;
    }

    // ======================== 20. LOOT TABLES (loot_tables.json) ========================
    [Serializable]
    public class LootTablesFile
    {
        public string schemaVersion;
        public List<LootTableDef> lootTables = new List<LootTableDef>();
    }

    [Serializable]
    public class LootEntryDef
    {
        public string itemId;
        public float weight;
        public int minQty;
        public int maxQty;
    }

    [Serializable]
    public class LootTableDef
    {
        public string id;
        public string nameKey;
        public string descKey;
        public float respawnHours;
        public int minRolls;
        public int maxRolls;
        public float riskHeat;
        public string modelId;
        public List<LootEntryDef> entries = new List<LootEntryDef>();
    }
}
