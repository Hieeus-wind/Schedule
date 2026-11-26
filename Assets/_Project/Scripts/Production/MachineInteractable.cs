using System;
using System.Reflection;
using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.Production
{
    /// <summary>
    /// Base IInteractable for all production machines (Grow Pots, Drying/Curing, Mixing Station, Packing Table).
    /// Pulls power/noise/smell/heat stats from machines.json via GameDataRegistry and resolves standard Blender sockets.
    /// </summary>
    public class MachineInteractable : MonoBehaviour, IInteractable
    {
        [Header("Machine Identity & Registry")]
        public string machineId = "mch_grow_pot_t1";
        public string displayName = "Production Machine";
        public string category = "cultivation";
        public int tier = 1;

        [Header("Runtime Stats (from machines.json)")]
        public float power = 0f;
        public float noise = 0f;
        public float smell = 0f;
        public float heat = 0f;
        public bool isPowered = true;
        public bool isRunning = false;

        [Header("Serial & Black Market Tracking")]
        public bool isHot = false;
        public string serialNumber = "";

        [Header("Standard Machine Sockets")]
        public Transform Input_Socket_01;
        public Transform Output_Socket_01;
        public Transform Worker_Stand_Anchor;
        public Transform Power_Socket;

        [Header("Interaction Settings")]
        [SerializeField] protected bool requiresHold = false;
        [SerializeField] protected float holdDuration = 0.5f;

        private Renderer[] _cachedRenderers;
        private MaterialPropertyBlock _highlightBlock;
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public event Action<MachineInteractable> OnMachineStateChanged;
        public event Action<MachineInteractable, string> OnSerialWashed;

        public virtual string InteractionPrompt => isHot
            ? $"{displayName} [HOT SERIAL: {serialNumber}]"
            : $"{displayName}";

        public virtual bool RequiresHold => requiresHold;
        public virtual float HoldDuration => holdDuration;

        protected virtual void Awake()
        {
            ResolveSockets();
            EnsureSerialNumber();
            _cachedRenderers = GetComponentsInChildren<Renderer>(true);
            _highlightBlock = new MaterialPropertyBlock();
        }

        protected virtual void Start()
        {
            LoadStatsFromRegistry();
        }

        public void ResolveSockets()
        {
            if (Input_Socket_01 == null) Input_Socket_01 = FindChildRecursive(transform, "Input_Socket_01");
            if (Output_Socket_01 == null) Output_Socket_01 = FindChildRecursive(transform, "Output_Socket_01");
            if (Worker_Stand_Anchor == null) Worker_Stand_Anchor = FindChildRecursive(transform, "Worker_Stand_Anchor");
            if (Power_Socket == null) Power_Socket = FindChildRecursive(transform, "Power_Socket");
        }

        public void EnsureSerialNumber()
        {
            if (string.IsNullOrEmpty(serialNumber))
            {
                int hash = Mathf.Abs(GetInstanceID() ^ (machineId != null ? machineId.GetHashCode() : 0));
                string prefix = isHot ? "HOT" : "SN";
                serialNumber = $"{prefix}-{tier:D1}{(hash % 9000 + 1000):D4}-{(hash / 13 % 900 + 100):D3}";
            }
        }

        public virtual void LoadStatsFromRegistry()
        {
            var registry = GameDataRegistry.Instance;
            if (registry == null) return;
            if (!registry.IsLoaded) registry.LoadAllData();

            MachineDef def = registry.GetMachine(machineId);
            if (def == null) return;

            category = def.category;
            tier = def.tier;
            power = def.power;
            noise = def.noise;
            smell = def.smell;
            heat = def.heat;

            string localized = LocalizationManager.GetText(def.nameKey);
            if (!string.IsNullOrEmpty(localized) && localized != def.nameKey)
            {
                displayName = localized;
            }
            else if (string.IsNullOrEmpty(displayName) || displayName == "Production Machine")
            {
                displayName = def.id;
            }
        }

        /// <summary>
        /// Washes a hot/stolen black-market serial number into a clean serial, removing police inspection risk.
        /// </summary>
        public bool WashSerial(ulong clientId = 0, float washCost = 150f)
        {
            if (!isHot) return true;

            var bus = ServerAuthorityBus.Instance;
            if (bus != null && washCost > 0f)
            {
                ulong effectiveId = clientId != 0 ? clientId : bus.LocalClientId;
                if (!bus.TrySpendAnyCash(effectiveId, washCost))
                {
                    SimpleAudioPlayer.PlaySfx3D("SFX_Machine_Fault_Buzz", transform.position);
                    return false;
                }
            }

            isHot = false;
            int hash = Mathf.Abs(GetInstanceID() ^ DateTime.UtcNow.Millisecond);
            serialNumber = $"CLN-{tier:D1}{(hash % 9000 + 1000):D4}";
            SimpleAudioPlayer.PlaySfx3D("SFX_UI_Unlock_Card", transform.position);
            OnSerialWashed?.Invoke(this, serialNumber);
            NotifyStateChanged();
            return true;
        }

        public virtual void Interact(GameObject interactor)
        {
            isPowered = !isPowered;
            SimpleAudioPlayer.PlaySfx3D(isPowered ? "SFX_Machine_Power_On" : "SFX_Machine_Power_Off", transform.position);
            TriggerFpsAnimation(interactor, "FPS_Interact_Use");
            NotifyStateChanged();
        }

        public virtual void SetHighlighted(bool on)
        {
            if (_cachedRenderers == null || _highlightBlock == null) return;

            Color glow = on ? new Color(0.18f, 0.24f, 0.14f, 1f) : Color.black;
            for (int i = 0; i < _cachedRenderers.Length; i++)
            {
                var r = _cachedRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_highlightBlock);
                _highlightBlock.SetColor(EmissionColorId, glow);
                r.SetPropertyBlock(_highlightBlock);
            }
        }

        protected void NotifyStateChanged()
        {
            OnMachineStateChanged?.Invoke(this);
        }

        protected string GetMachineLockKey()
        {
            return $"machine_{machineId}_{GetInstanceID()}";
        }

        protected bool TryClaimMachineLock(out ulong clientId)
        {
            clientId = 0;
            var bus = ServerAuthorityBus.Instance;
            if (bus == null) return true;
            clientId = bus.LocalClientId;
            return bus.TryClaimLock(GetMachineLockKey(), clientId, 1.5f);
        }

        protected void ReleaseMachineLock()
        {
            var bus = ServerAuthorityBus.Instance;
            if (bus != null)
            {
                bus.ReleaseLock(GetMachineLockKey());
            }
        }

        protected static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (root == null) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (string.Equals(child.name, targetName, StringComparison.OrdinalIgnoreCase))
                    return child;
                Transform found = FindChildRecursive(child, targetName);
                if (found != null) return found;
            }
            return null;
        }

        protected static void TriggerFpsAnimation(GameObject interactor, string triggerOrStateName)
        {
            if (interactor == null || string.IsNullOrEmpty(triggerOrStateName)) return;

            Animator[] animators = interactor.GetComponentsInChildren<Animator>(true);
            for (int i = 0; i < animators.Length; i++)
            {
                Animator anim = animators[i];
                if (anim == null || !anim.isActiveAndEnabled || anim.runtimeAnimatorController == null) continue;

                foreach (var param in anim.parameters)
                {
                    if (param.name == triggerOrStateName && param.type == AnimatorControllerParameterType.Trigger)
                    {
                        anim.SetTrigger(triggerOrStateName);
                        return;
                    }
                }

                int stateHash = Animator.StringToHash(triggerOrStateName);
                if (anim.HasState(0, stateHash))
                {
                    anim.CrossFadeInFixedTime(stateHash, 0.1f, 0);
                    return;
                }
            }
        }

        /// <summary>
        /// Decoupled bridge to Player InventorySystem (checked at runtime so Production compiles independently).
        /// Returns true if inventory is absent (sandbox/demo) or item was successfully consumed.
        /// </summary>
        protected static bool TryConsumeInventoryItem(GameObject interactor, string itemId, int qty, bool allowFallbackIfNoInventory = true)
        {
            Component inv = FindInventoryComponent(interactor);
            if (inv == null) return allowFallbackIfNoInventory;

            Type t = inv.GetType();
            MethodInfo removeMethod = t.GetMethod("RemoveItem", new[] { typeof(string), typeof(int) })
                                   ?? t.GetMethod("TryRemoveItem", new[] { typeof(string), typeof(int) })
                                   ?? t.GetMethod("ConsumeItem", new[] { typeof(string), typeof(int) });
            if (removeMethod != null)
            {
                object res = removeMethod.Invoke(inv, new object[] { itemId, qty });
                if (res is bool b) return b;
                return true;
            }
            return allowFallbackIfNoInventory;
        }

        protected static bool HasInventoryItem(GameObject interactor, string itemId, int qty = 1)
        {
            Component inv = FindInventoryComponent(interactor);
            if (inv == null) return false;

            Type t = inv.GetType();
            MethodInfo hasMethod = t.GetMethod("HasItem", new[] { typeof(string), typeof(int) });
            if (hasMethod != null)
            {
                object res = hasMethod.Invoke(inv, new object[] { itemId, qty });
                if (res is bool b) return b;
            }

            MethodInfo countMethod = t.GetMethod("GetItemCount", new[] { typeof(string) });
            if (countMethod != null)
            {
                object res = countMethod.Invoke(inv, new object[] { itemId });
                if (res is int c) return c >= qty;
            }
            return false;
        }

        protected static bool TryGiveInventoryItem(
            GameObject interactor,
            string itemId,
            int qty,
            int quality = 1,
            string customName = null,
            string colorTintHex = null,
            float retailPrice = 0f)
        {
            Component inv = FindInventoryComponent(interactor);
            if (inv == null) return true;

            Type t = inv.GetType();

            // Try ScheduleI.Player.InventorySystem exact signature: AddItem(string itemId, int quantity, string customVariantName, int qualityStars, string colorTintHex, float computedPrice)
            MethodInfo invExactAdd = t.GetMethod("AddItem", new[] { typeof(string), typeof(int), typeof(string), typeof(int), typeof(string), typeof(float) });
            if (invExactAdd != null)
            {
                object res = invExactAdd.Invoke(inv, new object[] { itemId, qty, customName ?? "", quality, colorTintHex ?? "", retailPrice });
                return !(res is bool b) || b;
            }

            // Try alternate rich signature: AddItem(string itemId, int qty, int quality, string customName, string colorTintHex, float customPrice)
            MethodInfo richAdd = t.GetMethod("AddItem", new[] { typeof(string), typeof(int), typeof(int), typeof(string), typeof(string), typeof(float) })
                              ?? t.GetMethod("AddVariantItem", new[] { typeof(string), typeof(int), typeof(int), typeof(string), typeof(string), typeof(float) });
            if (richAdd != null)
            {
                object res = richAdd.Invoke(inv, new object[] { itemId, qty, quality, customName ?? "", colorTintHex ?? "", retailPrice });
                return !(res is bool b) || b;
            }

            // Try 3-arg signature: AddItem(string itemId, int qty, int quality)
            MethodInfo qualityAdd = t.GetMethod("AddItem", new[] { typeof(string), typeof(int), typeof(int) });
            if (qualityAdd != null)
            {
                object res = qualityAdd.Invoke(inv, new object[] { itemId, qty, quality });
                return !(res is bool b) || b;
            }

            // Standard 2-arg signature: AddItem(string itemId, int qty)
            MethodInfo simpleAdd = t.GetMethod("AddItem", new[] { typeof(string), typeof(int) })
                                ?? t.GetMethod("TryAddItem", new[] { typeof(string), typeof(int) });
            if (simpleAdd != null)
            {
                object res = simpleAdd.Invoke(inv, new object[] { itemId, qty });
                return !(res is bool b) || b;
            }

            return true;
        }

        protected static Component FindInventoryComponent(GameObject interactor)
        {
            if (interactor == null) return null;
            Component[] comps = interactor.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < comps.Length; i++)
            {
                if (comps[i] != null && comps[i].GetType().Name == "InventorySystem")
                    return comps[i];
            }
            return null;
        }
    }
}
