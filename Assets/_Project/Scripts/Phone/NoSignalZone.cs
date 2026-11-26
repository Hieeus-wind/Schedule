using UnityEngine;

namespace ScheduleI.Phone
{
    /// <summary>
    /// Trigger volume (basement, sewer, bunker) that drops PhoneHardwareController signal to 0
    /// and blocks SMS/DarkNet while inside.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class NoSignalZone : MonoBehaviour
    {
        [Tooltip("Optional label for this dead zone (e.g. 'Basement', 'Sewers').")]
        public string zoneName = "Basement Dead Zone";

        private void Reset()
        {
            var col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
        }

        private void Awake()
        {
            var col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            var phone = ResolvePhone(other);
            if (phone != null)
            {
                phone.EnterNoSignalZone(this);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            var phone = ResolvePhone(other);
            if (phone != null)
            {
                phone.ExitNoSignalZone(this);
            }
        }

        private static PhoneHardwareController ResolvePhone(Collider col)
        {
            if (col == null) return null;
            var phone = col.GetComponentInParent<PhoneHardwareController>();
            if (phone == null) phone = col.GetComponentInChildren<PhoneHardwareController>();
            if (phone == null && col.CompareTag("Player")) phone = PhoneHardwareController.Instance;
            return phone;
        }
    }
}
