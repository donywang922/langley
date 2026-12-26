using UdonSharp;
using UnityEngine;
using UnityEngine.Animations;

namespace Langley.Unified
{
    /// <summary>
    /// On-demand phone boom arm IK controller (0 idle CPU, replaces dual Update + PostLateUpdate).
    /// Drives the exact PhoneStandIK.controller + AimConstraint/ParentConstraint rig while dragged.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PhoneBoomController : UdonSharpBehaviour
    {
        public Transform swivel, lower, upper, head;
        public Vector3 gripOffset;
        public Animator ikAnimator;
        public Transform headTarget;
        public string distParam = "Dist";
        public AimConstraint swivelAim;
        public AimConstraint axisAim;
        public ParentConstraint gripConstraint;
        public float minDist = 0.2f;
        public float maxDist = 0.655f;

        private bool dragging;

        private void Start()
        {
            if (swivelAim) swivelAim.constraintActive = false;
            if (axisAim) axisAim.constraintActive = false;
            if (gripConstraint) gripConstraint.constraintActive = true;
            if (ikAnimator && lower && head)
            {
                float d = Mathf.Clamp(Vector3.Distance(lower.position, head.position), minDist, maxDist);
                ikAnimator.SetFloat(distParam, (d - minDist) / Mathf.Max(0.001f, maxDist - minDist));
            }
        }

        public override void OnPickup()
        {
            dragging = true;
            if (gripConstraint) gripConstraint.constraintActive = false;
            if (swivelAim) swivelAim.constraintActive = true;
            if (axisAim) axisAim.constraintActive = true;
            SendCustomEventDelayedFrames(nameof(_TickDrag), 1, VRC.Udon.Common.Enums.EventTiming.PostLateUpdate);
        }

        public override void OnDrop()
        {
            dragging = false;
            if (swivelAim) swivelAim.constraintActive = false;
            if (axisAim) axisAim.constraintActive = false;
            if (gripConstraint) gripConstraint.constraintActive = true;
        }

        public void _TickDrag()
        {
            if (!dragging) return;
            UpdateDist();
            SendCustomEventDelayedFrames(nameof(_TickDrag), 1, VRC.Udon.Common.Enums.EventTiming.PostLateUpdate);
        }

        private void UpdateDist()
        {
            if (!ikAnimator || !lower || !headTarget) return;
            float d = Mathf.Clamp(Vector3.Distance(lower.position, headTarget.position), minDist, maxDist);
            ikAnimator.SetFloat(distParam, (d - minDist) / Mathf.Max(0.001f, maxDist - minDist));
        }
    }
}
