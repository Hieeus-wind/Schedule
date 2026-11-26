using System;
using System.Collections.Generic;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.Phone
{
    public enum NotificationPriority
    {
        Low = 1,
        Normal = 2,
        High = 3,
        Emergency = 4
    }

    [Serializable]
    public class NotificationAction
    {
        public string actionId;
        public string label;
        public Action callback;

        public NotificationAction(string actionId, string label, Action callback = null)
        {
            this.actionId = actionId;
            this.label = label;
            this.callback = callback;
        }
    }

    [Serializable]
    public class NotificationCard
    {
        public string id;
        public string channelId;
        public string groupKey;
        public string title;
        public string body;
        public NotificationPriority priority;
        public int count = 1;
        public float createdRealtime;
        public float updatedRealtime;
        public float bannerRemainingSec; // <= 0 and !autoDismiss for Emergency
        public bool autoDismiss = true;
        public bool isRead;
        public bool isDismissed;
        public bool isUnlockCard;
        public string unlockId;
        public string targetAppId;
        public List<NotificationAction> actions = new List<NotificationAction>();
    }

    /// <summary>
    /// Event Bus for all 12 notification channels and 4 priority levels loaded from notifications.json.
    /// Features:
    /// - Emergency priority: non-auto-dismiss + vibrate + siren, ALWAYS bypasses DND.
    /// - Anti-spam grouping: notifications sharing groupKey within 5-10s collapse into 1 batched card with count.
    /// - DND mode: silences Normal/Low (still logged silently), always allows Emergency.
    /// - Batched Unlock Cards with inline "View" action button.
    /// - Offline queue: queues signal-dependent notifications when phone has no signal or 0% battery, flushes on reconnect.
    /// </summary>
    public class NotificationService : MonoBehaviour
    {
        public static NotificationService Instance { get; private set; }

        [Header("DND & Anti-Spam")]
        public bool isDndEnabled;
        [Range(5f, 10f)]
        public float defaultGroupWindowSec = 8f;
        public bool enableFallbackBannerHud = true;

        // Loaded channel & priority definitions
        private readonly Dictionary<string, NotificationChannelDef> _channels = new Dictionary<string, NotificationChannelDef>();
        private readonly Dictionary<string, NotificationPriorityDef> _priorities = new Dictionary<string, NotificationPriorityDef>();
        private readonly HashSet<string> _mutedChannels = new HashSet<string>();
        private readonly HashSet<string> _dndAllowlistChannels = new HashSet<string>();

        // Active banners, full history, and offline queue
        private readonly List<NotificationCard> _activeBanners = new List<NotificationCard>();
        private readonly List<NotificationCard> _history = new List<NotificationCard>();
        private readonly Queue<PendingOfflineNotification> _offlineQueue = new Queue<PendingOfflineNotification>();

        public IReadOnlyList<NotificationCard> ActiveBanners => _activeBanners;
        public IReadOnlyList<NotificationCard> History => _history;
        public int OfflineQueuedCount => _offlineQueue.Count;
        public int UnreadCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < _history.Count; i++)
                    if (!_history[i].isRead) c++;
                return c;
            }
        }

        // Events
        public event Action<NotificationCard> OnNotificationPushed;
        public event Action<NotificationCard> OnNotificationGroupedUpdated;
        public event Action<NotificationCard> OnNotificationDismissed;
        public event Action<bool> OnDndChanged;
        public event Action<string> OnVibrateTriggered;

        private struct PendingOfflineNotification
        {
            public string channelId;
            public string groupKey;
            public string title;
            public string body;
            public NotificationPriority priority;
            public List<NotificationAction> actions;
            public bool isUnlockCard;
            public string unlockId;
            public string targetAppId;
        }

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

        private void Start()
        {
            LoadConfigFromRegistry();

            if (ServerAuthorityBus.Instance != null)
            {
                ServerAuthorityBus.Instance.OnUnlockGranted += HandleUnlockGranted;
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            for (int i = _activeBanners.Count - 1; i >= 0; i--)
            {
                var card = _activeBanners[i];
                if (!card.autoDismiss || card.priority == NotificationPriority.Emergency)
                    continue;

                card.bannerRemainingSec -= dt;
                if (card.bannerRemainingSec <= 0f)
                {
                    _activeBanners.RemoveAt(i);
                }
            }
        }

        public void LoadConfigFromRegistry()
        {
            _channels.Clear();
            _priorities.Clear();
            _dndAllowlistChannels.Clear();

            var reg = GameDataRegistry.Instance;
            if (reg == null) return;
            if (!reg.IsLoaded) reg.LoadAllData();

            var data = reg.NotificationsData;
            if (data == null) return;

            if (data.priorities != null)
            {
                foreach (var p in data.priorities)
                {
                    if (!string.IsNullOrEmpty(p.id))
                        _priorities[p.id.ToLowerInvariant()] = p;
                }
            }

            if (data.channels != null)
            {
                foreach (var ch in data.channels)
                {
                    if (!string.IsNullOrEmpty(ch.id))
                        _channels[ch.id] = ch;
                }
            }

            if (data.dndRules != null)
            {
                isDndEnabled = data.dndRules.defaultEnabled;
                if (data.dndRules.userAllowlistChannels != null)
                {
                    foreach (var chId in data.dndRules.userAllowlistChannels)
                        _dndAllowlistChannels.Add(chId);
                }
            }

            if (data.antiSpamRules != null && data.antiSpamRules.defaultGroupCooldownSec > 0f)
            {
                defaultGroupWindowSec = Mathf.Clamp(
                    data.antiSpamRules.defaultGroupCooldownSec,
                    Mathf.Max(5f, data.antiSpamRules.minCooldownSec),
                    Mathf.Min(10f, data.antiSpamRules.maxCooldownSec > 0f ? data.antiSpamRules.maxCooldownSec : 10f));
            }
        }

        public void SetDnd(bool enabled)
        {
            if (isDndEnabled == enabled) return;
            isDndEnabled = enabled;
            OnDndChanged?.Invoke(isDndEnabled);
        }

        public void ToggleDnd() => SetDnd(!isDndEnabled);

        public void SetChannelMuted(string channelId, bool muted)
        {
            if (string.IsNullOrEmpty(channelId)) return;
            if (_channels.TryGetValue(channelId, out var ch) && !ch.canMute && muted)
                return;

            if (muted) _mutedChannels.Add(channelId);
            else _mutedChannels.Remove(channelId);
        }

        public bool IsChannelMuted(string channelId) => _mutedChannels.Contains(channelId);

        /// <summary>
        /// Pushes a notification through the Event Bus with anti-spam grouping, DND filtering, and offline queueing.
        /// </summary>
        public NotificationCard PushNotification(
            string channelId,
            string groupKey,
            string title,
            string body,
            NotificationPriority priority = NotificationPriority.Normal,
            List<NotificationAction> actions = null,
            bool requiresSignal = false,
            bool isUnlockCard = false,
            string unlockId = null,
            string targetAppId = null)
        {
            if (string.IsNullOrEmpty(channelId))
                channelId = "ch_system";

            // Offline queue check for signal-dependent channels (except Emergency & local system alerts)
            if (requiresSignal && priority != NotificationPriority.Emergency &&
                PhoneHardwareController.Instance != null && !PhoneHardwareController.Instance.HasSignal)
            {
                _offlineQueue.Enqueue(new PendingOfflineNotification
                {
                    channelId = channelId,
                    groupKey = groupKey,
                    title = title,
                    body = body,
                    priority = priority,
                    actions = actions,
                    isUnlockCard = isUnlockCard,
                    unlockId = unlockId,
                    targetAppId = targetAppId
                });
                return null;
            }

            float now = Time.realtimeSinceStartup;
            float groupWindow = GetChannelGroupWindow(channelId);

            // 1. Anti-spam grouping: collapse into existing card sharing groupKey within 5-10s
            if (!string.IsNullOrEmpty(groupKey))
            {
                NotificationCard existing = FindRecentGroupedCard(groupKey, now, groupWindow);
                if (existing != null)
                {
                    existing.count++;
                    existing.title = title;
                    existing.body = $"{body} (+{existing.count - 1} more)";
                    existing.updatedRealtime = now;
                    existing.isRead = false;
                    if (priority > existing.priority)
                        existing.priority = priority;
                    if (existing.priority != NotificationPriority.Emergency)
                        existing.bannerRemainingSec = GetBannerDuration(existing.priority);

                    if (!_activeBanners.Contains(existing) && ShouldShowBanner(channelId, existing.priority))
                        _activeBanners.Insert(0, existing);

                    OnNotificationGroupedUpdated?.Invoke(existing);
                    return existing;
                }
            }

            // 2. Create new NotificationCard
            string resolvedAppId = targetAppId;
            if (string.IsNullOrEmpty(resolvedAppId) && _channels.TryGetValue(channelId, out var chDef))
                resolvedAppId = chDef.appId;

            bool isEmergency = priority == NotificationPriority.Emergency;
            var card = new NotificationCard
            {
                id = Guid.NewGuid().ToString("N").Substring(0, 8),
                channelId = channelId,
                groupKey = groupKey ?? string.Empty,
                title = title,
                body = body,
                priority = priority,
                count = 1,
                createdRealtime = now,
                updatedRealtime = now,
                autoDismiss = !isEmergency,
                bannerRemainingSec = isEmergency ? -1f : GetBannerDuration(priority),
                isUnlockCard = isUnlockCard,
                unlockId = unlockId,
                targetAppId = resolvedAppId,
                actions = actions != null ? new List<NotificationAction>(actions) : new List<NotificationAction>()
            };

            _history.Insert(0, card);
            if (_history.Count > 100)
                _history.RemoveAt(_history.Count - 1);

            // 3. DND & Mute filtering (Emergency ALWAYS bypasses DND & mute!)
            bool showBanner = ShouldShowBanner(channelId, priority);
            if (showBanner)
            {
                _activeBanners.Insert(0, card);
                PlayFeedbackForPriority(priority);
            }

            OnNotificationPushed?.Invoke(card);
            return card;
        }

        /// <summary>
        /// Pushes a batched Unlock Card with an inline "View" action button.
        /// </summary>
        public NotificationCard PushUnlockCard(
            string unlockId,
            string title,
            string body,
            string targetAppId = "app_journal",
            Action onViewCallback = null)
        {
            var actions = new List<NotificationAction>
            {
                new NotificationAction("view_unlock", "View", () =>
                {
                    onViewCallback?.Invoke();
                    if (PhoneOSController.Instance != null && !string.IsNullOrEmpty(targetAppId))
                    {
                        PhoneHardwareController.Instance?.SetPhoneRaised(true);
                        PhoneOSController.Instance.OpenApp(targetAppId);
                    }
                }),
                new NotificationAction("dismiss", "Dismiss", null)
            };

            SimpleAudioPlayer.PlaySfx2D("SFX_UI_Unlock_Card");
            return PushNotification(
                "ch_unlocks",
                "unlock_card",
                title,
                body,
                NotificationPriority.High,
                actions,
                requiresSignal: false,
                isUnlockCard: true,
                unlockId: unlockId,
                targetAppId: targetAppId);
        }

        public void DismissBanner(NotificationCard card)
        {
            if (card == null) return;
            card.isDismissed = true;
            card.isRead = true;
            _activeBanners.Remove(card);
            OnNotificationDismissed?.Invoke(card);
        }

        public void InvokeAction(NotificationCard card, string actionId)
        {
            if (card == null || card.actions == null) return;
            for (int i = 0; i < card.actions.Count; i++)
            {
                if (card.actions[i].actionId == actionId)
                {
                    card.actions[i].callback?.Invoke();
                    DismissBanner(card);
                    return;
                }
            }
        }

        public void FlushOfflineQueueIfReady()
        {
            if (PhoneHardwareController.Instance != null && !PhoneHardwareController.Instance.HasSignal)
                return;

            while (_offlineQueue.Count > 0)
            {
                var item = _offlineQueue.Dequeue();
                PushNotification(
                    item.channelId,
                    item.groupKey,
                    item.title,
                    item.body,
                    item.priority,
                    item.actions,
                    requiresSignal: false,
                    isUnlockCard: item.isUnlockCard,
                    unlockId: item.unlockId,
                    targetAppId: item.targetAppId);
            }
        }

        public void MarkAllRead()
        {
            for (int i = 0; i < _history.Count; i++)
                _history[i].isRead = true;
        }

        private void HandleUnlockGranted(ulong clientId, string unlockId)
        {
            if (ServerAuthorityBus.Instance != null && clientId != ServerAuthorityBus.Instance.LocalClientId)
                return;

            string title = "New Unlock!";
            string body = $"Unlocked: {unlockId}";
            var unlockDef = GameDataRegistry.Instance?.GetUnlock(unlockId);
            if (unlockDef != null)
            {
                title = LocalizationManager.GetText(unlockDef.nameKey);
                body = LocalizationManager.GetText(unlockDef.descKey);
            }

            PushUnlockCard(unlockId, title, body, "app_journal");
        }

        private bool ShouldShowBanner(string channelId, NotificationPriority priority)
        {
            // Emergency ALWAYS bypasses DND and channel mute
            if (priority == NotificationPriority.Emergency)
                return true;

            if (_mutedChannels.Contains(channelId))
                return false;

            if (isDndEnabled)
            {
                // DND silences Normal & Low; High only passes if channel is in user allowlist
                if (priority == NotificationPriority.Low || priority == NotificationPriority.Normal)
                    return false;
                if (priority == NotificationPriority.High && !_dndAllowlistChannels.Contains(channelId))
                    return false;
            }

            return true;
        }

        private float GetChannelGroupWindow(string channelId)
        {
            if (_channels.TryGetValue(channelId, out var ch) && ch.groupCooldownSec > 0f)
                return Mathf.Clamp(ch.groupCooldownSec, 5f, 10f);
            return Mathf.Clamp(defaultGroupWindowSec, 5f, 10f);
        }

        private float GetBannerDuration(NotificationPriority priority)
        {
            string key = priority.ToString().ToLowerInvariant();
            if (_priorities.TryGetValue(key, out var pDef) && pDef.bannerDurationSec > 0f)
                return pDef.bannerDurationSec;

            switch (priority)
            {
                case NotificationPriority.Emergency: return -1f;
                case NotificationPriority.High: return 6.0f;
                case NotificationPriority.Normal: return 4.5f;
                default: return 3.0f;
            }
        }

        private void PlayFeedbackForPriority(NotificationPriority priority)
        {
            string key = priority.ToString().ToLowerInvariant();
            string sfx = "SFX_Phone_Notify_Normal";
            string vibrate = "single_buzz";

            if (_priorities.TryGetValue(key, out var pDef))
            {
                if (!string.IsNullOrEmpty(pDef.sfxId)) sfx = pDef.sfxId;
                if (!string.IsNullOrEmpty(pDef.vibratePattern)) vibrate = pDef.vibratePattern;
            }
            else if (priority == NotificationPriority.Emergency)
            {
                sfx = "SFX_Phone_Alert_Emergency";
                vibrate = "urgent_pulse";
            }
            else if (priority == NotificationPriority.High)
            {
                sfx = "SFX_Phone_Alert_High";
                vibrate = "double_buzz";
            }
            else if (priority == NotificationPriority.Low)
            {
                sfx = "SFX_Phone_Notify_Low";
                vibrate = "none";
            }

            SimpleAudioPlayer.PlaySfx2D(sfx);
            if (!string.IsNullOrEmpty(vibrate) && vibrate != "none")
                OnVibrateTriggered?.Invoke(vibrate);
        }

        private NotificationCard FindRecentGroupedCard(string groupKey, float now, float windowSec)
        {
            for (int i = 0; i < _history.Count; i++)
            {
                var c = _history[i];
                if (c.isDismissed) continue;
                if (c.groupKey == groupKey && (now - c.updatedRealtime) <= windowSec)
                    return c;
            }
            return null;
        }

        private void OnGUI()
        {
            if (!enableFallbackBannerHud || _activeBanners.Count == 0)
                return;

            float width = 340f;
            float x = Screen.width - width - 16f;
            float y = 16f;

            int shown = Mathf.Min(_activeBanners.Count, 4);
            for (int i = 0; i < shown; i++)
            {
                var card = _activeBanners[i];
                bool isEmerg = card.priority == NotificationPriority.Emergency;
                float height = card.actions != null && card.actions.Count > 0 ? 96f : 72f;

                Color prevBg = GUI.backgroundColor;
                GUI.backgroundColor = isEmerg
                    ? new Color(0.85f, 0.15f, 0.15f, 0.95f)
                    : card.isUnlockCard
                        ? new Color(0.15f, 0.55f, 0.35f, 0.95f)
                        : new Color(0.12f, 0.14f, 0.18f, 0.92f);

                Rect boxRect = new Rect(x, y, width, height);
                GUI.Box(boxRect, string.Empty);

                string badge = card.count > 1 ? $" [{card.count}]" : string.Empty;
                string header = isEmerg ? $"[EMERGENCY] {card.title}{badge}" : $"{card.title}{badge}";
                GUI.Label(new Rect(x + 10f, y + 6f, width - 44f, 22f), header);
                GUI.Label(new Rect(x + 10f, y + 26f, width - 20f, 36f), card.body);

                if (GUI.Button(new Rect(x + width - 28f, y + 6f, 22f, 20f), "X"))
                {
                    DismissBanner(card);
                    GUI.backgroundColor = prevBg;
                    break;
                }

                if (card.actions != null && card.actions.Count > 0)
                {
                    float btnX = x + 10f;
                    float btnY = y + height - 28f;
                    for (int a = 0; a < card.actions.Count; a++)
                    {
                        var act = card.actions[a];
                        if (GUI.Button(new Rect(btnX, btnY, 92f, 22f), act.label))
                        {
                            InvokeAction(card, act.actionId);
                            GUI.backgroundColor = prevBg;
                            return;
                        }
                        btnX += 98f;
                    }
                }

                GUI.backgroundColor = prevBg;
                y += height + 8f;
            }
        }
    }
}
