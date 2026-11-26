using System.Collections.Generic;
using UnityEngine;

namespace ScheduleI.Player
{
    /// <summary>
    /// Drives FPS_Arms_Animator triggers and manages Socket_Phone_L & Socket_Item_R.
    /// Includes safe trigger lookup (no Animator warnings if controller lacks a parameter)
    /// and a subtle procedural arm motion fallback when no Animator clips are assigned.
    /// </summary>
    public class FPSArmsController : MonoBehaviour
    {
        public static readonly string Trigger_RaisePhone = "RaisePhone";
        public static readonly string Trigger_LowerPhone = "LowerPhone";
        public static readonly string Trigger_TapPhone = "TapPhone";
        public static readonly string Trigger_SwipePhone = "SwipePhone";
        public static readonly string Trigger_TossBurner = "TossBurner";
        public static readonly string Trigger_Knock = "Knock";
        public static readonly string Trigger_Use = "Use";
        public static readonly string Trigger_Deposit = "Deposit";
        public static readonly string Trigger_Watering = "Watering";
        public static readonly string Trigger_Harvest = "Harvest";
        public static readonly string Trigger_MixPour = "MixPour";
        public static readonly string Trigger_PackBag = "PackBag";

        [Header("References")]
        public Animator armsAnimator;
        public Transform socketPhoneL;
        public Transform socketItemR;

        [Header("Procedural Fallback")]
        public bool enableProceduralFallback = true;
        public float knockPunchDistance = 0.08f;

        private readonly HashSet<string> _validTriggers = new HashSet<string>();
        private Vector3 _initialLocalPos;
        private float _punchTimer;
        private GameObject _currentPhoneObj;
        private GameObject _currentRightItemObj;

        public GameObject CurrentPhoneObject => _currentPhoneObj;
        public GameObject CurrentRightItemObject => _currentRightItemObj;
        public string LastTriggerFired { get; private set; }

        private void Awake()
        {
            _initialLocalPos = transform.localPosition;
            ResolveReferences();
            CacheAnimatorTriggers();
        }

        private void Update()
        {
            if (!enableProceduralFallback) return;

            if (_punchTimer > 0f)
            {
                _punchTimer -= Time.deltaTime;
                float t = Mathf.Clamp01(_punchTimer / 0.22f);
                float offset = Mathf.Sin(t * Mathf.PI) * knockPunchDistance;
                transform.localPosition = _initialLocalPos + new Vector3(0f, 0f, offset);
            }
            else if ((transform.localPosition - _initialLocalPos).sqrMagnitude > 0.00001f)
            {
                transform.localPosition = Vector3.Lerp(transform.localPosition, _initialLocalPos, Time.deltaTime * 12f);
            }
        }

        public void ResolveReferences()
        {
            if (armsAnimator == null)
                armsAnimator = GetComponentInChildren<Animator>();

            if (socketPhoneL == null)
                socketPhoneL = FindDeepChild(transform, "Socket_Phone_L");

            if (socketItemR == null)
                socketItemR = FindDeepChild(transform, "Socket_Item_R");
        }

        public void CacheAnimatorTriggers()
        {
            _validTriggers.Clear();
            if (armsAnimator == null || armsAnimator.runtimeAnimatorController == null) return;

            foreach (var param in armsAnimator.parameters)
            {
                if (param.type == AnimatorControllerParameterType.Trigger)
                    _validTriggers.Add(param.name);
            }
        }

        public void FireTrigger(string triggerName)
        {
            if (string.IsNullOrEmpty(triggerName)) return;
            LastTriggerFired = triggerName;

            if (armsAnimator != null && armsAnimator.runtimeAnimatorController != null)
            {
                if (_validTriggers.Count == 0)
                    CacheAnimatorTriggers();

                if (_validTriggers.Contains(triggerName))
                    armsAnimator.SetTrigger(triggerName);
            }

            if (enableProceduralFallback)
                _punchTimer = 0.22f;
        }

        // ======================== TYPED TRIGGER SHORTCUTS ========================

        public void TriggerRaisePhone() => FireTrigger(Trigger_RaisePhone);
        public void TriggerLowerPhone() => FireTrigger(Trigger_LowerPhone);
        public void TriggerTapPhone() => FireTrigger(Trigger_TapPhone);
        public void TriggerSwipePhone() => FireTrigger(Trigger_SwipePhone);
        public void TriggerTossBurner() => FireTrigger(Trigger_TossBurner);
        public void TriggerKnock() => FireTrigger(Trigger_Knock);
        public void TriggerUse() => FireTrigger(Trigger_Use);
        public void TriggerDeposit() => FireTrigger(Trigger_Deposit);
        public void TriggerWatering() => FireTrigger(Trigger_Watering);
        public void TriggerHarvest() => FireTrigger(Trigger_Harvest);
        public void TriggerMixPour() => FireTrigger(Trigger_MixPour);
        public void TriggerPackBag() => FireTrigger(Trigger_PackBag);

        // ======================== SOCKET MANAGEMENT ========================

        public void AttachPhone(GameObject phoneObject)
        {
            ResolveReferences();
            _currentPhoneObj = phoneObject;
            if (phoneObject == null) return;

            Transform parent = socketPhoneL != null ? socketPhoneL : transform;
            phoneObject.transform.SetParent(parent, false);
            phoneObject.transform.localPosition = Vector3.zero;
            phoneObject.transform.localRotation = Quaternion.identity;
        }

        public void AttachItemToRightHand(GameObject itemObject, bool destroyPrevious = false)
        {
            ResolveReferences();
            if (destroyPrevious && _currentRightItemObj != null && _currentRightItemObj != itemObject)
                Destroy(_currentRightItemObj);

            _currentRightItemObj = itemObject;
            if (itemObject == null) return;

            Transform parent = socketItemR != null ? socketItemR : transform;
            itemObject.transform.SetParent(parent, false);
            itemObject.transform.localPosition = Vector3.zero;
            itemObject.transform.localRotation = Quaternion.identity;
        }

        public void ClearRightHand(bool destroyObject = false)
        {
            if (_currentRightItemObj != null)
            {
                if (destroyObject)
                    Destroy(_currentRightItemObj);
                else
                    _currentRightItemObj.transform.SetParent(null, true);
                _currentRightItemObj = null;
            }
        }

        private static Transform FindDeepChild(Transform root, string name)
        {
            if (root == null) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (child.name == name) return child;
                Transform found = FindDeepChild(child, name);
                if (found != null) return found;
            }
            return null;
        }
    }
}
