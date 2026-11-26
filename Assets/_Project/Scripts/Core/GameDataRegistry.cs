using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ScheduleI.Core
{
    /// <summary>
    /// Central singleton registry that loads all 20 gameplay JSON files from Assets/_Project/Data/
    /// and exposes fast O(1) dictionary lookups and full lists.
    /// </summary>
    public class GameDataRegistry : MonoBehaviour
    {
        public static GameDataRegistry Instance { get; private set; }

        public bool IsLoaded { get; private set; }

        // Parsed file containers
        public ItemsFile ItemsData { get; private set; }
        public MachinesFile MachinesData { get; private set; }
        public RecipesFile RecipesData { get; private set; }
        public AppsFile AppsData { get; private set; }
        public NotificationsFile NotificationsData { get; private set; }
        public DepotsFile DepotsData { get; private set; }
        public OrdersFile OrdersData { get; private set; }
        public MessageTemplatesFile MessageTemplatesData { get; private set; }
        public NpcHousesSchedulesFile NpcHousesData { get; private set; }
        public SpecialNpcsFile SpecialNpcsData { get; private set; }
        public ShopsSuppliersFile ShopsSuppliersData { get; private set; }
        public WorkersFile WorkersData { get; private set; }
        public HiringChannelsFile HiringChannelsData { get; private set; }
        public FactionsFile FactionsData { get; private set; }
        public FactionTradeFile FactionTradeData { get; private set; }
        public BlackMarketFile BlackMarketData { get; private set; }
        public BlackMarketMachinesFile BlackMarketMachinesData { get; private set; }
        public EventsFile EventsData { get; private set; }
        public UnlocksFile UnlocksData { get; private set; }
        public LootTablesFile LootTablesData { get; private set; }

        // Indexed lookups
        public Dictionary<string, ItemDef> ItemsById { get; } = new Dictionary<string, ItemDef>(StringComparer.Ordinal);
        public Dictionary<string, MachineDef> MachinesById { get; } = new Dictionary<string, MachineDef>(StringComparer.Ordinal);
        public Dictionary<string, RecipeDef> RecipesById { get; } = new Dictionary<string, RecipeDef>(StringComparer.Ordinal);
        public Dictionary<string, MixingRuleDef> MixingRulesByAdditive { get; } = new Dictionary<string, MixingRuleDef>(StringComparer.Ordinal);
        public Dictionary<string, AppDef> AppsById { get; } = new Dictionary<string, AppDef>(StringComparer.Ordinal);
        public Dictionary<string, NotificationPriorityDef> NotificationPrioritiesById { get; } = new Dictionary<string, NotificationPriorityDef>(StringComparer.Ordinal);
        public Dictionary<string, NotificationChannelDef> NotificationChannelsById { get; } = new Dictionary<string, NotificationChannelDef>(StringComparer.Ordinal);
        public Dictionary<string, NotificationTemplateDef> NotificationTemplatesById { get; } = new Dictionary<string, NotificationTemplateDef>(StringComparer.Ordinal);
        public Dictionary<string, DepotTypeDef> DepotTypesById { get; } = new Dictionary<string, DepotTypeDef>(StringComparer.Ordinal);
        public Dictionary<string, DepotDef> DepotsById { get; } = new Dictionary<string, DepotDef>(StringComparer.Ordinal);
        public Dictionary<string, OrderTemplateDef> OrderTemplatesById { get; } = new Dictionary<string, OrderTemplateDef>(StringComparer.Ordinal);
        public Dictionary<string, MessageTemplateDef> MessageTemplatesById { get; } = new Dictionary<string, MessageTemplateDef>(StringComparer.Ordinal);
        public Dictionary<string, NpcHouseDef> HousesByDoorId { get; } = new Dictionary<string, NpcHouseDef>(StringComparer.Ordinal);
        public Dictionary<string, NpcHouseDef> HousesByNpcId { get; } = new Dictionary<string, NpcHouseDef>(StringComparer.Ordinal);
        public Dictionary<string, SpecialNpcDef> SpecialNpcsById { get; } = new Dictionary<string, SpecialNpcDef>(StringComparer.Ordinal);
        public Dictionary<string, ShopDef> ShopsById { get; } = new Dictionary<string, ShopDef>(StringComparer.Ordinal);
        public Dictionary<string, WorkerRoleDef> WorkerRolesById { get; } = new Dictionary<string, WorkerRoleDef>(StringComparer.Ordinal);
        public Dictionary<string, HiringChannelDef> HiringChannelsById { get; } = new Dictionary<string, HiringChannelDef>(StringComparer.Ordinal);
        public Dictionary<string, FactionDef> FactionsById { get; } = new Dictionary<string, FactionDef>(StringComparer.Ordinal);
        public Dictionary<string, BlackMarketLocationDef> BlackMarketLocationsById { get; } = new Dictionary<string, BlackMarketLocationDef>(StringComparer.Ordinal);
        public Dictionary<string, BlackMarketMachineListingDef> BlackMarketListingsById { get; } = new Dictionary<string, BlackMarketMachineListingDef>(StringComparer.Ordinal);
        public Dictionary<string, WorldEventDef> EventsById { get; } = new Dictionary<string, WorldEventDef>(StringComparer.Ordinal);
        public Dictionary<string, UnlockDef> UnlocksById { get; } = new Dictionary<string, UnlockDef>(StringComparer.Ordinal);
        public Dictionary<string, LootTableDef> LootTablesById { get; } = new Dictionary<string, LootTableDef>(StringComparer.Ordinal);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            LoadAllData();
        }

        public void LoadAllData()
        {
            ClearIndices();

            ItemsData = LoadJsonFile<ItemsFile>("items.json");
            MachinesData = LoadJsonFile<MachinesFile>("machines.json");
            RecipesData = LoadJsonFile<RecipesFile>("recipes.json");
            AppsData = LoadJsonFile<AppsFile>("apps.json");
            NotificationsData = LoadJsonFile<NotificationsFile>("notifications.json");
            DepotsData = LoadJsonFile<DepotsFile>("depots.json");
            OrdersData = LoadJsonFile<OrdersFile>("orders.json");
            MessageTemplatesData = LoadJsonFile<MessageTemplatesFile>("message_templates.json");
            NpcHousesData = LoadJsonFile<NpcHousesSchedulesFile>("npc_houses_schedules.json");
            SpecialNpcsData = LoadJsonFile<SpecialNpcsFile>("special_npcs.json");
            ShopsSuppliersData = LoadJsonFile<ShopsSuppliersFile>("shops_suppliers.json");
            WorkersData = LoadJsonFile<WorkersFile>("workers.json");
            HiringChannelsData = LoadJsonFile<HiringChannelsFile>("hiring_channels.json");
            FactionsData = LoadJsonFile<FactionsFile>("factions.json");
            FactionTradeData = LoadJsonFile<FactionTradeFile>("faction_trade.json");
            BlackMarketData = LoadJsonFile<BlackMarketFile>("blackmarket.json");
            BlackMarketMachinesData = LoadJsonFile<BlackMarketMachinesFile>("blackmarket_machines.json");
            EventsData = LoadJsonFile<EventsFile>("events.json");
            UnlocksData = LoadJsonFile<UnlocksFile>("unlocks.json");
            LootTablesData = LoadJsonFile<LootTablesFile>("loot_tables.json");

            BuildIndices();
            IsLoaded = true;
        }

        private void ClearIndices()
        {
            ItemsById.Clear();
            MachinesById.Clear();
            RecipesById.Clear();
            MixingRulesByAdditive.Clear();
            AppsById.Clear();
            NotificationPrioritiesById.Clear();
            NotificationChannelsById.Clear();
            NotificationTemplatesById.Clear();
            DepotTypesById.Clear();
            DepotsById.Clear();
            OrderTemplatesById.Clear();
            MessageTemplatesById.Clear();
            HousesByDoorId.Clear();
            HousesByNpcId.Clear();
            SpecialNpcsById.Clear();
            ShopsById.Clear();
            WorkerRolesById.Clear();
            HiringChannelsById.Clear();
            FactionsById.Clear();
            BlackMarketLocationsById.Clear();
            BlackMarketListingsById.Clear();
            EventsById.Clear();
            UnlocksById.Clear();
            LootTablesById.Clear();
        }

        private void BuildIndices()
        {
            foreach (var x in ItemsData.items) if (!string.IsNullOrEmpty(x.id)) ItemsById[x.id] = x;
            foreach (var x in MachinesData.machines) if (!string.IsNullOrEmpty(x.id)) MachinesById[x.id] = x;
            foreach (var x in RecipesData.recipes) if (!string.IsNullOrEmpty(x.id)) RecipesById[x.id] = x;
            foreach (var x in RecipesData.mixingRules) if (!string.IsNullOrEmpty(x.additiveItemId)) MixingRulesByAdditive[x.additiveItemId] = x;
            foreach (var x in AppsData.apps) if (!string.IsNullOrEmpty(x.id)) AppsById[x.id] = x;
            foreach (var x in NotificationsData.priorities) if (!string.IsNullOrEmpty(x.id)) NotificationPrioritiesById[x.id] = x;
            foreach (var x in NotificationsData.channels) if (!string.IsNullOrEmpty(x.id)) NotificationChannelsById[x.id] = x;
            foreach (var x in NotificationsData.templates) if (!string.IsNullOrEmpty(x.id)) NotificationTemplatesById[x.id] = x;
            foreach (var x in DepotsData.depotTypes) if (!string.IsNullOrEmpty(x.id)) DepotTypesById[x.id] = x;
            foreach (var x in DepotsData.depots) if (!string.IsNullOrEmpty(x.id)) DepotsById[x.id] = x;
            foreach (var x in OrdersData.orderTemplates) if (!string.IsNullOrEmpty(x.id)) OrderTemplatesById[x.id] = x;
            foreach (var x in MessageTemplatesData.templates) if (!string.IsNullOrEmpty(x.id)) MessageTemplatesById[x.id] = x;
            foreach (var x in NpcHousesData.houses)
            {
                if (!string.IsNullOrEmpty(x.doorId)) HousesByDoorId[x.doorId] = x;
                if (!string.IsNullOrEmpty(x.ownerNpcId)) HousesByNpcId[x.ownerNpcId] = x;
            }
            foreach (var x in SpecialNpcsData.npcs) if (!string.IsNullOrEmpty(x.id)) SpecialNpcsById[x.id] = x;
            foreach (var x in ShopsSuppliersData.shops) if (!string.IsNullOrEmpty(x.shopId)) ShopsById[x.shopId] = x;
            foreach (var x in ShopsSuppliersData.suppliers) if (!string.IsNullOrEmpty(x.shopId)) ShopsById[x.shopId] = x;
            foreach (var x in WorkersData.roles) if (!string.IsNullOrEmpty(x.id)) WorkerRolesById[x.id] = x;
            foreach (var x in HiringChannelsData.channels) if (!string.IsNullOrEmpty(x.id)) HiringChannelsById[x.id] = x;
            foreach (var x in FactionsData.factions) if (!string.IsNullOrEmpty(x.id)) FactionsById[x.id] = x;
            foreach (var x in BlackMarketData.locations) if (!string.IsNullOrEmpty(x.id)) BlackMarketLocationsById[x.id] = x;
            foreach (var x in BlackMarketMachinesData.listings) if (!string.IsNullOrEmpty(x.id)) BlackMarketListingsById[x.id] = x;
            foreach (var x in EventsData.events) if (!string.IsNullOrEmpty(x.id)) EventsById[x.id] = x;
            foreach (var x in UnlocksData.unlocks) if (!string.IsNullOrEmpty(x.id)) UnlocksById[x.id] = x;
            foreach (var x in LootTablesData.lootTables) if (!string.IsNullOrEmpty(x.id)) LootTablesById[x.id] = x;
        }

        // Convenience lookup helpers
        public ItemDef GetItem(string id) => !string.IsNullOrEmpty(id) && ItemsById.TryGetValue(id, out var v) ? v : null;
        public MachineDef GetMachine(string id) => !string.IsNullOrEmpty(id) && MachinesById.TryGetValue(id, out var v) ? v : null;
        public RecipeDef GetRecipe(string id) => !string.IsNullOrEmpty(id) && RecipesById.TryGetValue(id, out var v) ? v : null;
        public MixingRuleDef GetMixingRuleForAdditive(string additiveItemId) => !string.IsNullOrEmpty(additiveItemId) && MixingRulesByAdditive.TryGetValue(additiveItemId, out var v) ? v : null;
        public AppDef GetApp(string id) => !string.IsNullOrEmpty(id) && AppsById.TryGetValue(id, out var v) ? v : null;
        public DepotDef GetDepot(string id) => !string.IsNullOrEmpty(id) && DepotsById.TryGetValue(id, out var v) ? v : null;
        public OrderTemplateDef GetOrderTemplate(string id) => !string.IsNullOrEmpty(id) && OrderTemplatesById.TryGetValue(id, out var v) ? v : null;
        public MessageTemplateDef GetMessageTemplate(string id) => !string.IsNullOrEmpty(id) && MessageTemplatesById.TryGetValue(id, out var v) ? v : null;
        public NpcHouseDef GetHouseByDoor(string doorId) => !string.IsNullOrEmpty(doorId) && HousesByDoorId.TryGetValue(doorId, out var v) ? v : null;
        public NpcHouseDef GetHouseByNpc(string npcId) => !string.IsNullOrEmpty(npcId) && HousesByNpcId.TryGetValue(npcId, out var v) ? v : null;
        public SpecialNpcDef GetSpecialNpc(string npcId) => !string.IsNullOrEmpty(npcId) && SpecialNpcsById.TryGetValue(npcId, out var v) ? v : null;
        public ShopDef GetShop(string shopId) => !string.IsNullOrEmpty(shopId) && ShopsById.TryGetValue(shopId, out var v) ? v : null;
        public UnlockDef GetUnlock(string unlockId) => !string.IsNullOrEmpty(unlockId) && UnlocksById.TryGetValue(unlockId, out var v) ? v : null;

        private static T LoadJsonFile<T>(string fileName) where T : new()
        {
            string json = ReadDataText(fileName);
            if (string.IsNullOrEmpty(json))
            {
                Debug.LogWarning($"[GameDataRegistry] Could not find data file: {fileName}");
                return new T();
            }

            try
            {
                var parsed = JsonUtility.FromJson<T>(json);
                return parsed != null ? parsed : new T();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[GameDataRegistry] Failed parsing {fileName}: {ex.Message}");
                return new T();
            }
        }

        // Editor: Assets/_Project/Data; player: StreamingAssets/Data (copied by the pre-build step); then Resources/Data.
        private static string ReadDataText(string fileName)
        {
            return ScheduleIDataLocator.ReadDataText(fileName);
        }
    }
}
