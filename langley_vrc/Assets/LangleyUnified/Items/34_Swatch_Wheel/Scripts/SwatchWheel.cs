using UdonSharp;
using UnityEngine;

namespace Langley.Unified
{
    // UnifiedPickupAnimator continues to handle grabbing, throwing and respawning.
    // The normalised clip covers all 80 detents. No Update or per-chip Udon work.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class SwatchWheel : UdonSharpBehaviour
    {
        public Animator wheel;
        private bool pressed, advancing;
        private int slot;
        private const int Slots = 80;
        private const float StepSeconds = .20f;

        public override void OnPickupUseDown()
        {
            pressed = true;
            if (!advancing) _Index();
        }

        public override void OnPickupUseUp() { pressed = false; }
        public override void OnDrop() { pressed = false; }

        public void _Index()
        {
            // The clip dwells on both sides of the detent, so a frame of timer
            // jitter does not start the following move or cut off the click.
            wheel.SetFloat("Turning", pressed ? 1f : 0f);
            wheel.Play("Turn", 0, (float)slot / Slots);
            advancing = pressed;
            if (!pressed) return;
            slot = (slot + 1) % Slots;
            SendCustomEventDelayedSeconds(nameof(_Index), StepSeconds);
        }
    }
}
