using UnityEngine;
using ScheduleI.Core;

namespace ScheduleI.Phone
{
    /// <summary>
    /// Player base Charging Dock implementing IInteractable.
    /// Recharges PhoneHardwareController battery to 100% on interact.
    /// </summary>
    public class ChargingDockInteractable : MonoBehaviour, IInteractable
    {
        [Header("Charging Settings")]
        public float chargeAmountPerInteract = 100f;
        public float holdDuration = 1.0f;
        public bool requiresHold = false;
        public Renderer highlightRenderer;

        private Color _originalEmissionColor;
        private bool _hasEmission;

        public string InteractionPrompt => "[E] Charge Phone";
        public bool RequiresHold => requiresHold;
        public float HoldDuration => holdDuration;

        private void Awake()
        {
            if (highlightRenderer == null)
                highlightRenderer = GetComponentInChildren<Renderer>();

            if (highlightRenderer != null && highlightRenderer.material != null &&
                highlightRenderer.material.HasProperty("_EmissionColor"))
            {
                _originalEmissionColor = highlightRenderer.material.GetColor("_EmissionColor");
                _hasEmission = true;
            }
        }

        public void Interact(GameObject interactor)
        {
            PhoneHardwareController phone = null;
            if (interactor != null)
                phone = interactor.GetComponentInChildren<PhoneHardwareController>();

            if (phone == null)
                phone = PhoneHardwareController.Instance;

            if (phone == null)
            {
                Debug.LogWarning("[ChargingDockInteractable] No PhoneHardwareController found.");
                return;
            }

            phone.RechargeBattery(chargeAmountPerInteract);
            SimpleAudioPlayer.PlaySfx3D("SFX_Phone_Notify_Normal", transform.position);

            NotificationService.Instance?.PushNotification(
                "ch_system",
                "phone_charged",
                "Battery Charged",
                $"Phone battery recharged to {Mathf.RoundToInt(phone.battery)}%.",
                NotificationPriority.Low);
        }

        public void SetHighlighted(bool on)
        {
            if (!_hasEmission || highlightRenderer == null || highlightRenderer.material == null)
                return;

            highlightRenderer.material.SetColor(
                "_EmissionColor",
                on ? new Color(0.15f, 0.55f, 0.25f) : _originalEmissionColor);
        }
    }
}
