#if !UNITY_EDITOR
using System.Linq;
using UnityEngine;

namespace ScheduleI.Core
{
    internal static class ScheduleIBoot
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void LogStartupContent()
        {
            var registry = GameDataRegistry.Instance;
            var localization = LocalizationManager.Instance;
            var catalog = ScheduleIAssetCatalog.Instance;

            int dataFiles = ScheduleIDataLocator.LoadedFileCount;
            int apps = registry?.AppsById.Count ?? 0;
            int machines = registry?.MachinesById.Count ?? 0;
            int vietnameseKeys = localization?.VietnameseKeyCount ?? 0;
            int audio = catalog?.AudioEntries?.Count(entry => entry != null && entry.clip != null) ?? 0;
            int icons = catalog?.IconEntries?.Count(entry =>
                entry != null && (entry.texture != null || entry.sprite != null)) ?? 0;

            Debug.Log($"[ScheduleI.Boot] data={dataFiles} apps={apps} machines={machines} " +
                $"loc_vi={vietnameseKeys} audio={audio} icons={icons}");
        }
    }
}
#endif
