using System;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.V5.Inventory
{
    [Serializable]
    public struct CashHudSnapshot
    {
        public ulong clientId;
        public float cleanCash;
        public float dirtyCash;
        public float totalCash;
    }

    /// <summary>
    /// Clean / Dirty cash HUD state provider and server-authoritative co-op bank transfer service.
    /// Blocks negative amounts, zero amounts, NaN/Infinity, self-transfers, and overdraft fraud.
    /// </summary>
    public class CurrencyTransferSystem : MonoBehaviour
    {
        public ServerAuthorityBus authorityBusOverride;

        public event Action<ulong, ulong, float> OnBankTransferCompleted;
        public event Action<ulong, ulong, float, string> OnBankTransferRejected;

        private ServerAuthorityBus Bus => authorityBusOverride != null ? authorityBusOverride : ServerAuthorityBus.Instance;

        public float LocalCleanCash
        {
            get
            {
                var bus = Bus;
                return bus != null ? bus.LocalPlayerState.cleanCash : 0f;
            }
        }

        public float LocalDirtyCash
        {
            get
            {
                var bus = Bus;
                return bus != null ? bus.LocalPlayerState.dirtyCash : 0f;
            }
        }

        public float GetCleanCash(ulong clientId)
        {
            var bus = Bus;
            if (bus == null) return 0f;
            return bus.GetOrCreatePlayerState(clientId).cleanCash;
        }

        public float GetDirtyCash(ulong clientId)
        {
            var bus = Bus;
            if (bus == null) return 0f;
            return bus.GetOrCreatePlayerState(clientId).dirtyCash;
        }

        public CashHudSnapshot GetHudSnapshot(ulong clientId)
        {
            float clean = GetCleanCash(clientId);
            float dirty = GetDirtyCash(clientId);
            return new CashHudSnapshot
            {
                clientId = clientId,
                cleanCash = clean,
                dirtyCash = dirty,
                totalCash = clean + dirty
            };
        }

        /// <summary>
        /// Server-authoritative bank transfer between two co-op players (clean cash only).
        /// Strictly rejects negative/zero/non-finite amounts, self-transfers, and overdrafts.
        /// </summary>
        public bool TryTransferCoopBank(ulong from, ulong to, float amount)
        {
            var bus = Bus;
            if (bus == null)
            {
                OnBankTransferRejected?.Invoke(from, to, amount, "authority_bus_missing");
                return false;
            }

            if (!bus.IsAuthorityServer)
            {
                OnBankTransferRejected?.Invoke(from, to, amount, "not_authority_server");
                return false;
            }

            if (float.IsNaN(amount) || float.IsInfinity(amount) || amount <= 0f)
            {
                OnBankTransferRejected?.Invoke(from, to, amount, "invalid_or_negative_amount");
                return false;
            }

            if (from == to)
            {
                OnBankTransferRejected?.Invoke(from, to, amount, "self_transfer_blocked");
                return false;
            }

            string lockKey = $"coop_bank_transfer:{from}";
            if (!bus.TryClaimLock(lockKey, from, 2f))
            {
                OnBankTransferRejected?.Invoke(from, to, amount, "transfer_locked");
                return false;
            }

            try
            {
                var sender = bus.GetOrCreatePlayerState(from);
                if (sender.cleanCash < amount)
                {
                    OnBankTransferRejected?.Invoke(from, to, amount, "insufficient_funds_overdraft");
                    return false;
                }

                if (!bus.TrySpendCleanCash(from, amount))
                {
                    OnBankTransferRejected?.Invoke(from, to, amount, "spend_failed");
                    return false;
                }

                bus.AddCash(to, amount, 0f);
                OnBankTransferCompleted?.Invoke(from, to, amount);
                return true;
            }
            finally
            {
                bus.ReleaseLock(lockKey);
            }
        }
    }
}
