using UdonSharp;
using UnityEngine;

namespace Langley.Unified
{
    /// <summary>
    /// Thin physical trigger collider on top of each MIDI key (C3..C5) so held VRC_Pickups
    /// and dynamic physics objects tapping the keys trigger notes cleanly.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedMidiKeySensor : UdonSharpBehaviour
    {
        public UnifiedWorkstation desk;
        public int keyIndex;
        public Transform keyboardRoot;

        private void OnTriggerEnter(Collider other)
        {
            if (!desk || !other) return;
            if (keyboardRoot && other.transform.IsChildOf(keyboardRoot)) return;
            desk.PlayKeyFromCollision(keyIndex);
        }
    }
}
