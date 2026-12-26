using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace Langley.Unified
{
    /// <summary>
    /// Slimmed prism light controller (0 idle LateUpdate loops).
    /// Checks lamp occlusion on-demand only while held or moving; sleeps automatically when settled.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedPrism : UdonSharpBehaviour
    {
        public ReflectionProbe room;
        public Vector3 lamp = new Vector3(1.54f, 2.38f, 1.79f);
        public Rigidbody body;
        public VRC_Pickup grip;
        public Animator lightAnimator;
        public string litParam = "Lit";

        private Vector3 home;
        private Quaternion homeRot;
        private bool dark;
        private bool lit = true;
        private bool checking;

        private void Start()
        {
            home = transform.position;
            homeRot = transform.rotation;
            _Lighting();
            CheckOnce();
        }

        public void _Lighting()
        {
            dark = room && room.intensity < 0.01f;
            if (dark && lit) SetLit(false);
            else if (!dark) CheckOnce();
        }

        public override void OnPickup()
        {
            if (checking) return;
            checking = true;
            SendCustomEventDelayedSeconds(nameof(_PollWhileMoving), 0.05f);
        }

        public override void OnDrop()
        {
            if (transform.position.y < -0.3f)
            {
                if (body)
                {
                    body.velocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
                transform.SetPositionAndRotation(home, homeRot);
            }
            if (!checking)
            {
                checking = true;
                SendCustomEventDelayedSeconds(nameof(_PollWhileMoving), 0.08f);
            }
        }

        public void _PollWhileMoving()
        {
            CheckOnce();
            bool moving = (grip && grip.IsHeld) || (body && !body.IsSleeping());
            if (moving && !dark)
            {
                SendCustomEventDelayedSeconds(nameof(_PollWhileMoving), 0.05f);
            }
            else
            {
                checking = false;
            }
        }

        private void CheckOnce()
        {
            if (dark)
            {
                SetLit(false);
                return;
            }
            Vector3 toLamp = lamp - transform.position;
            bool unblocked = !Physics.Raycast(transform.position, toLamp.normalized, toLamp.magnitude,
                (1 << 0) | (1 << 11) | (1 << 17), QueryTriggerInteraction.Ignore);
            SetLit(unblocked);
        }

        private void SetLit(bool state)
        {
            if (lit == state) return;
            lit = state;
            if (lightAnimator && !string.IsNullOrEmpty(litParam))
                lightAnimator.SetBool(litParam, lit);
        }
    }
}
