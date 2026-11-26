using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_NETCODE
using Unity.Netcode;
#endif

namespace ScheduleI.Core
{
    [Serializable]
    public class PlayerEconomyState
    {
        public ulong clientId;
        public float cleanCash = 500f;
        public float dirtyCash = 0f;
        public float heat = 0f;
        public int rank = 1;

        public Dictionary<string, int> npcTrust = new Dictionary<string, int>(StringComparer.Ordinal);
        public Dictionary<string, int> factionReputation = new Dictionary<string, int>(StringComparer.Ordinal);
        public HashSet<string> unlocks = new HashSet<string>(StringComparer.Ordinal);

        public int GetNpcTrust(string npcId)
        {
            if (string.IsNullOrEmpty(npcId)) return 0;
            return npcTrust.TryGetValue(npcId, out var val) ? val : 0;
        }

        public int GetFactionRep(string factionId)
        {
            if (string.IsNullOrEmpty(factionId)) return 0;
            return factionReputation.TryGetValue(factionId, out var val) ? val : 0;
        }

        public bool HasUnlock(string unlockId)
        {
            if (string.IsNullOrEmpty(unlockId)) return true;
            return unlocks.Contains(unlockId);
        }
    }

    /// <summary>
    /// Server-authoritative 8-player co-op transaction & anti-dupe lock service.
    /// Compiles cleanly with or without Unity Netcode for GameObjects (wrapped under #if UNITY_NETCODE).
    /// </summary>
    public class ServerAuthorityBus :
#if UNITY_NETCODE
        NetworkBehaviour
#else
        MonoBehaviour
#endif
    {
        public static ServerAuthorityBus Instance { get; private set; }

        [Header("Co-op Settings")]
        public int maxCoopPlayers = 8;
        public float defaultLockTimeoutSeconds = 15f;

        private struct LockRecord
        {
            public ulong OwnerClientId;
            public float ExpiresAtRealtime;
        }

        private readonly Dictionary<string, LockRecord> _activeLocks = new Dictionary<string, LockRecord>(StringComparer.Ordinal);
        private readonly Dictionary<ulong, PlayerEconomyState> _playerStates = new Dictionary<ulong, PlayerEconomyState>();

        public PlayerEconomyState LocalPlayerState => GetOrCreatePlayerState(LocalClientId);

        public ulong LocalClientId
        {
            get
            {
#if UNITY_NETCODE
                if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                    return NetworkManager.Singleton.LocalClientId;
#endif
                return 0UL;
            }
        }

        public bool IsAuthorityServer
        {
            get
            {
#if UNITY_NETCODE
                if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                    return NetworkManager.Singleton.IsServer;
#endif
                return true;
            }
        }

        public event Action<ulong, PlayerEconomyState> OnEconomyChanged;
        public event Action<ulong, string, int> OnNpcTrustChanged;
        public event Action<ulong, string, int> OnFactionRepChanged;
        public event Action<ulong, float> OnHeatChanged;
        public event Action<ulong, string> OnUnlockGranted;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            var local = GetOrCreatePlayerState(0UL);
            local.unlocks.Add("unlock_starter");
        }

        public PlayerEconomyState GetOrCreatePlayerState(ulong clientId)
        {
            if (!_playerStates.TryGetValue(clientId, out var state))
            {
                state = new PlayerEconomyState { clientId = clientId };
                state.unlocks.Add("unlock_starter");
                _playerStates[clientId] = state;
            }
            return state;
        }

        /// <summary>
        /// Server-authoritative atomic lock preventing 2 co-op clients from duping the same depot slot or machine output on the same tick.
        /// </summary>
        public bool TryClaimLock(string lockKey, ulong clientId)
        {
            return TryClaimLock(lockKey, clientId, defaultLockTimeoutSeconds);
        }

        public bool TryClaimLock(string lockKey, ulong clientId, float timeoutSeconds)
        {
            if (string.IsNullOrEmpty(lockKey)) return false;

            float now = Time.realtimeSinceStartup;
            if (_activeLocks.TryGetValue(lockKey, out var existing))
            {
                if (existing.ExpiresAtRealtime > now && existing.OwnerClientId != clientId)
                {
                    return false;
                }
            }

            _activeLocks[lockKey] = new LockRecord
            {
                OwnerClientId = clientId,
                ExpiresAtRealtime = now + Mathf.Max(0.5f, timeoutSeconds)
            };
            return true;
        }

        public void ReleaseLock(string lockKey)
        {
            if (string.IsNullOrEmpty(lockKey)) return;
            _activeLocks.Remove(lockKey);
        }

        public bool IsLockedByOther(string lockKey, ulong clientId)
        {
            if (string.IsNullOrEmpty(lockKey)) return false;
            if (!_activeLocks.TryGetValue(lockKey, out var existing)) return false;
            if (existing.ExpiresAtRealtime <= Time.realtimeSinceStartup)
            {
                _activeLocks.Remove(lockKey);
                return false;
            }
            return existing.OwnerClientId != clientId;
        }

        public bool TrySpendCleanCash(ulong clientId, float amount)
        {
            if (amount < 0f) return false;
            var state = GetOrCreatePlayerState(clientId);
            if (state.cleanCash < amount) return false;
            state.cleanCash -= amount;
            OnEconomyChanged?.Invoke(clientId, state);
            return true;
        }

        public bool TrySpendDirtyCash(ulong clientId, float amount)
        {
            if (amount < 0f) return false;
            var state = GetOrCreatePlayerState(clientId);
            if (state.dirtyCash < amount) return false;
            state.dirtyCash -= amount;
            OnEconomyChanged?.Invoke(clientId, state);
            return true;
        }

        public bool TrySpendAnyCash(ulong clientId, float amount)
        {
            if (amount < 0f) return false;
            var state = GetOrCreatePlayerState(clientId);
            if (state.dirtyCash + state.cleanCash < amount) return false;

            float fromDirty = Mathf.Min(state.dirtyCash, amount);
            state.dirtyCash -= fromDirty;
            state.cleanCash -= (amount - fromDirty);
            OnEconomyChanged?.Invoke(clientId, state);
            return true;
        }

        public void AddCash(ulong clientId, float cleanDelta, float dirtyDelta)
        {
            var state = GetOrCreatePlayerState(clientId);
            state.cleanCash = Mathf.Max(0f, state.cleanCash + cleanDelta);
            state.dirtyCash = Mathf.Max(0f, state.dirtyCash + dirtyDelta);
            OnEconomyChanged?.Invoke(clientId, state);
        }

        public void AddHeat(ulong clientId, float delta)
        {
            var state = GetOrCreatePlayerState(clientId);
            state.heat = Mathf.Clamp(state.heat + delta, 0f, 100f);
            OnHeatChanged?.Invoke(clientId, state.heat);
            OnEconomyChanged?.Invoke(clientId, state);
        }

        public void ModifyNpcTrust(ulong clientId, string npcId, int delta)
        {
            if (string.IsNullOrEmpty(npcId)) return;
            var state = GetOrCreatePlayerState(clientId);
            int next = Mathf.Clamp(state.GetNpcTrust(npcId) + delta, -100, 100);
            state.npcTrust[npcId] = next;
            OnNpcTrustChanged?.Invoke(clientId, npcId, next);
            OnEconomyChanged?.Invoke(clientId, state);
        }

        public void ModifyFactionRep(ulong clientId, string factionId, int delta)
        {
            if (string.IsNullOrEmpty(factionId)) return;
            var state = GetOrCreatePlayerState(clientId);
            int next = Mathf.Clamp(state.GetFactionRep(factionId) + delta, -100, 100);
            state.factionReputation[factionId] = next;
            OnFactionRepChanged?.Invoke(clientId, factionId, next);
            OnEconomyChanged?.Invoke(clientId, state);
        }

        public bool GrantUnlock(ulong clientId, string unlockId)
        {
            if (string.IsNullOrEmpty(unlockId)) return false;
            var state = GetOrCreatePlayerState(clientId);
            if (!state.unlocks.Add(unlockId)) return false;
            OnUnlockGranted?.Invoke(clientId, unlockId);
            OnEconomyChanged?.Invoke(clientId, state);
            return true;
        }
    }
}
