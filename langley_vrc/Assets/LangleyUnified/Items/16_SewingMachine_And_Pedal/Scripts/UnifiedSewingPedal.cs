using UdonSharp;
using UnityEngine;

namespace Langley.Unified
{
    /// <summary>
    /// Clickable Interact trigger on the Brother sewing machine foot pedal.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedSewingPedal : UdonSharpBehaviour
    {
        public UnifiedSewingMachine machine;

        public override void Interact()
        {
            if (machine) machine.TogglePedal();
        }
    }
}
