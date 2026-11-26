using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.Phone
{
    /// <summary>
    /// Contract for all data-driven apps hosted inside PhoneOSController (loaded from apps.json).
    /// </summary>
    public interface IPhoneApp
    {
        string AppId { get; }
        AppDef Definition { get; }
        void Initialize(PhoneOSController os, AppDef definition);
        void OnOpen();
        void OnClose();
        void Tick(float deltaTime);
        void RenderAppGUI(Rect contentRect);
    }

    /// <summary>
    /// Fallback app implementation for the 20 non-core apps defined in apps.json so all 25 apps
    /// are inspectable in the Phone OS launcher.
    /// </summary>
    public class GenericPlaceholderApp : IPhoneApp
    {
        public string AppId => _def != null ? _def.id : "app_unknown";
        public AppDef Definition => _def;

        private PhoneOSController _os;
        private AppDef _def;

        public void Initialize(PhoneOSController os, AppDef definition)
        {
            _os = os;
            _def = definition;
        }

        public void OnOpen() { }
        public void OnClose() { }
        public void Tick(float deltaTime) { }

        public void RenderAppGUI(Rect r)
        {
            string title = _def != null ? LocalizationManager.GetText(_def.nameKey) : "App";
            string desc = _def != null ? LocalizationManager.GetText(_def.descKey) : string.Empty;

            GUILayout.BeginArea(r);
            GUILayout.Label($"<b>{title}</b>");
            GUILayout.Space(6f);
            GUILayout.Label(desc);
            GUILayout.Space(10f);
            GUILayout.Label($"Category: {_def?.category} | Min Tier: {_def?.minPhoneTier}");
            GUILayout.EndArea();
        }
    }
}
