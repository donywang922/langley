using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace Langley.Unified
{
    /// <summary>
    /// Trigger zone gate for WallMirror so palm-touch polling runs only when the local player is nearby.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class MirrorProximityGate : UdonSharpBehaviour
    {
        public Behaviour mirrorBehaviour;

        private void Start()
        {
            if (mirrorBehaviour) mirrorBehaviour.enabled = false;
        }

        public override void OnPlayerTriggerEnter(VRCPlayerApi player)
        {
            if (player != null && player.isLocal && mirrorBehaviour)
                mirrorBehaviour.enabled = true;
        }

        public override void OnPlayerTriggerExit(VRCPlayerApi player)
        {
            if (player != null && player.isLocal && mirrorBehaviour)
                mirrorBehaviour.enabled = false;
        }
    }
}
