using UnityEngine;
using UdonSharp;

namespace Langley
{
    /// <summary>
    /// Minimal Dell PC kit toggle: flips a single Animator bool ("Open") to deploy/stow
    /// the portable monitor, keyboard and mouse, while waking the two cables during transition.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class Equipment : UdonSharpBehaviour
    {
        public Animator animator;
        public FlexLead keyboardLead, mouseLead;

        private bool open;
        private float toggledAt;

        public override void Interact()
        {
            open = !open;
            toggledAt = Time.time;
            if (animator) animator.SetBool("Open", open);
            if (keyboardLead) keyboardLead.Begin();
            if (mouseLead) mouseLead.Begin();
            SendCustomEventDelayedSeconds(nameof(_StopLeads), 0.60f);
        }

        public void _StopLeads()
        {
            if (Time.time - toggledAt < 0.55f) return;
            if (keyboardLead) keyboardLead.End();
            if (mouseLead) mouseLead.End();
        }
    }
}
