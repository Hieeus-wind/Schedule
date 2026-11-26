using UnityEngine;

namespace ScheduleI.Core
{
    /// <summary>
    /// Standard interaction contract implemented by doors, depots, machines, drop boxes, shops, and NPCs.
    /// </summary>
    public interface IInteractable
    {
        string InteractionPrompt { get; }
        bool RequiresHold { get; }
        float HoldDuration { get; }
        void Interact(GameObject interactor);
        void SetHighlighted(bool on);
    }
}
