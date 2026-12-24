using UnityEngine;
using UnityEngine.Animations;
using UdonSharp;

namespace Langley
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PhoneStand : UdonSharpBehaviour
    {
        public Transform swivel, lower, upper, head;
        public Vector3 gripOffset;
        public Animator ikAnimator;
        public Transform headTarget;
        public AimConstraint swivelAim, axisAim;
        public ParentConstraint gripConstraint;
        public float minDist = .2f, maxDist = .655f;

        private bool dragging;

        void Start()
        {
            if (swivelAim) swivelAim.constraintActive = false;
            if (axisAim) axisAim.constraintActive = false;
            if (gripConstraint) gripConstraint.constraintActive = true;
            if (ikAnimator && lower && head)
            {
                float d = Mathf.Clamp(Vector3.Distance(lower.position, head.position), minDist, maxDist);
                ikAnimator.SetFloat("Dist", (d - minDist) / (maxDist - minDist));
            }
        }

        public override void OnPickup()
        {
            dragging = true;
            if (gripConstraint) gripConstraint.constraintActive = false;
            if (swivelAim) swivelAim.constraintActive = true;
            if (axisAim) axisAim.constraintActive = true;
        }

        public override void OnDrop()
        {
            dragging = false;
            if (swivelAim) swivelAim.constraintActive = false;
            if (axisAim) axisAim.constraintActive = false;
            if (gripConstraint) gripConstraint.constraintActive = true;
        }

        private void UpdateDist()
        {
            if (!ikAnimator || !lower || !headTarget) return;
            float d = Mathf.Clamp(Vector3.Distance(lower.position, headTarget.position), minDist, maxDist);
            ikAnimator.SetFloat("Dist", (d - minDist) / (maxDist - minDist));
        }

        void Update()
        {
            if (dragging) UpdateDist();
        }

        public override void PostLateUpdate()
        {
            if (dragging) UpdateDist();
        }
    }
}
