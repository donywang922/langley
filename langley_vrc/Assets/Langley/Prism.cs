using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace Langley
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class Prism : UdonSharpBehaviour
    {
        public ReflectionProbe room;
        public Renderer glass, projection;
        public Vector3 lamp;
        public Rigidbody body;
        public VRC_Pickup grip;
        public Animator lightAnimator;

        private Vector3 home;
        private Quaternion rotation;
        private float nextCheck;
        private bool dark, lit = true;

        public void _Lighting()
        {
            dark = room && room.intensity < .01f;
            if (dark && lit) SetLit(false);
        }

        void Start()
        {
            home = transform.position;
            rotation = transform.rotation;
            _Lighting();
            if (lightAnimator) lightAnimator.SetBool("Lit", lit);
        }

        void LateUpdate()
        {
            if (!grip.IsHeld && transform.position.y < -.3f)
            {
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                transform.SetPositionAndRotation(home, rotation);
            }
            if (dark)
            {
                if (lit) SetLit(false);
                nextCheck = 0;
                return;
            }
            if (Time.time >= nextCheck)
            {
                Vector3 toLamp = lamp - transform.position;
                bool unblocked = !Physics.Raycast(transform.position, toLamp.normalized, toLamp.magnitude,
                    (1 << 0) | (1 << 11) | (1 << 17), QueryTriggerInteraction.Ignore);
                if (unblocked != lit) SetLit(unblocked);
                nextCheck = Time.time + (grip.IsHeld || !body.IsSleeping() ? .033f : .4f);
            }
        }

        private void SetLit(bool state)
        {
            lit = state;
            if (lightAnimator) lightAnimator.SetBool("Lit", lit);
        }
    }
}
