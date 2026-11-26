#if !UNITY_EDITOR
using UnityEngine;

namespace ScheduleI.Core
{
    internal static class ScheduleIBoot
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void LogStartupContent()
        {
            var registry = GameDataRegistry.Instance;
            if (registry != null && !registry.IsLoaded)
                registry.LoadAllData();

            var localization = LocalizationManager.Instance;
            if (localization != null && !localization.IsLoaded)
                localization.LoadAll();

            var catalog = ScheduleIAssetCatalog.Instance;

            int dataFiles = ScheduleIDataLocator.LoadedFileCount;
            int apps = registry != null ? registry.AppsById.Count : 0;
            int machines = registry != null ? registry.MachinesById.Count : 0;
            int vietnameseKeys = localization != null ? localization.VietnameseKeyCount : 0;

            int audio = 0;
            int icons = 0;
            if (catalog != null)
            {
                var audioEntries = catalog.AudioEntries;
                if (audioEntries != null)
                {
                    for (int i = 0; i < audioEntries.Count; i++)
                    {
                        var entry = audioEntries[i];
                        if (entry != null && entry.clip != null)
                            audio++;
                    }
                }

                var iconEntries = catalog.IconEntries;
                if (iconEntries != null)
                {
                    for (int i = 0; i < iconEntries.Count; i++)
                    {
                        var entry = iconEntries[i];
                        if (entry != null && (entry.texture != null || entry.sprite != null))
                            icons++;
                    }
                }
            }

            Debug.Log($"[ScheduleI.Boot] data={dataFiles} apps={apps} machines={machines} " +
                $"loc_vi={vietnameseKeys} audio={audio} icons={icons}");
        }
    }
}
#endif
