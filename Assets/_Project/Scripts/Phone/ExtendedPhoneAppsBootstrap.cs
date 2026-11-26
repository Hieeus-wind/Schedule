using System;
using System.Collections.Generic;
using System.Reflection;
using ScheduleI.Core;
using UnityEngine;

namespace ScheduleI.Phone
{
    /// <summary>
    /// Auto-registers all 20 extended IPhoneApp implementations into PhoneOSController
    /// without modifying PhoneOSController.cs, bringing all 25/25 apps from apps.json live.
    /// </summary>
    public class ExtendedPhoneAppsBootstrap : MonoBehaviour
    {
        private bool _registered;

        private void Awake()
        {
            TryRegister();
        }

        private void Start()
        {
            TryRegister();
        }

        private void LateUpdate()
        {
            if (!_registered)
            {
                TryRegister();
                return;
            }

            // Guard against PhoneOSController.Start() re-initializing after our Start()
            var os = PhoneOSController.Instance;
            if (os != null && os.GetApp("app_bank") is GenericPlaceholderApp)
            {
                RegisterAllExtendedApps(os);
            }
        }

        private void TryRegister()
        {
            var os = GetComponent<PhoneOSController>();
            if (os == null) os = PhoneOSController.Instance;
            if (os == null) return;

            if (os.RegisteredApps == null || os.RegisteredApps.Count == 0)
            {
                os.InitializeRegistry();
            }

            if (RegisterAllExtendedApps(os))
            {
                _registered = true;
            }
        }

        public static bool RegisterAllExtendedApps(PhoneOSController os)
        {
            if (os == null) return false;

            FieldInfo appsField = typeof(PhoneOSController).GetField("_appsById", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo defsField = typeof(PhoneOSController).GetField("_registeredAppDefs", BindingFlags.Instance | BindingFlags.NonPublic);
            if (appsField == null || defsField == null) return false;

            var appsById = appsField.GetValue(os) as Dictionary<string, IPhoneApp>;
            var registeredDefs = defsField.GetValue(os) as List<AppDef>;
            if (appsById == null || registeredDefs == null) return false;

            var extendedApps = CreateAll20ExtendedApps();
            var reg = GameDataRegistry.Instance;

            foreach (var kv in extendedApps)
            {
                string appId = kv.Key;
                IPhoneApp appInstance = kv.Value;

                AppDef def = reg != null ? reg.GetApp(appId) : null;
                if (def == null)
                {
                    def = registeredDefs.Find(d => d != null && d.id == appId);
                }
                if (def == null)
                {
                    def = new AppDef
                    {
                        id = appId,
                        nameKey = appId,
                        descKey = appId,
                        unlockId = "unlock_starter",
                        category = "extended",
                        requiresSignal = false,
                        minPhoneTier = 1
                    };
                    registeredDefs.Add(def);
                }

                appInstance.Initialize(os, def);
                appsById[appId] = appInstance;
            }

            return true;
        }

        public static Dictionary<string, IPhoneApp> CreateAll20ExtendedApps()
        {
            return new Dictionary<string, IPhoneApp>(StringComparer.Ordinal)
            {
                { "app_bank", new BankApp() },
                { "app_contracts", new ContractsApp() },
                { "app_journal", new JournalApp() },
                { "app_news", new NewsApp() },
                { "app_calendar", new CalendarApp() },
                { "app_market", new MarketApp() },
                { "app_properties", new PropertiesApp() },
                { "app_employees", new EmployeesApp() },
                { "app_production", new ProductionDashboardApp() },
                { "app_factions", new FactionsApp() },
                { "app_law_heat", new LawHeatApp() },
                { "app_crew", new CoopCrewApp() },
                { "app_fishing", new FishingApp() },
                { "app_minigames", new MiniGamesHelpApp() },
                { "app_camera", new CameraApp() },
                { "app_notes", new NotesApp() },
                { "app_weather", new WeatherApp() },
                { "app_music", new MusicRadioApp() },
                { "app_achievements", new AchievementsApp() },
                { "app_settings", new SettingsApp() }
            };
        }
    }
}
