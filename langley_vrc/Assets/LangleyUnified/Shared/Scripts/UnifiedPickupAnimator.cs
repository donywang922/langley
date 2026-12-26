using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common.Enums;

namespace Langley.Unified
{
    /// <summary>
    /// Minimal unified pickup controller: only drives Animator "Held" (bool) and "Analog" (float 0..1)
    /// plus floor-fall respawn. Zero Update() overhead when idle.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedPickupAnimator : UdonSharpBehaviour
    {
        public Animator animator;
        public VRC_Pickup pickup;
        public Rigidbody body;
        public bool throwable = true;
        public bool resetOnDrop = false;
        public float desktopDamp = 0.06f;
        public float respawnY = -0.45f;
        public Vector3 restPosition;
        public Quaternion restRotation = Quaternion.identity;
        public bool captureRestAtStart = false;
        public Langley.FlexLead flexLead;

        [HideInInspector] public bool held;

        private int heldId;
        private int analogId;
        private bool hasHeld;
        private bool hasAnalog;
        private bool desktopPress;
        private float analogVal;
        private bool ticking;
        private bool watching;
        private bool isVr;

        private void Start()
        {
            if (!pickup) pickup = (VRC_Pickup)GetComponent(typeof(VRC_Pickup));
            if (!body) body = GetComponent<Rigidbody>();
            if (captureRestAtStart)
            {
                restPosition = transform.position;
                restRotation = transform.rotation;
            }
            var lp = Networking.LocalPlayer;
            isVr = Utilities.IsValid(lp) && lp.IsUserInVR();

            heldId = Animator.StringToHash("Held");
            analogId = Animator.StringToHash("Analog");
            if (animator)
            {
                var ps = animator.parameters;
                for (int i = 0; i < ps.Length; i++)
                {
                    if (ps[i].nameHash == heldId) hasHeld = true;
                    else if (ps[i].nameHash == analogId) hasAnalog = true;
                }
            }
        }

        public void Home()
        {
            if (body)
            {
                body.useGravity = false;
                body.isKinematic = true;
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            transform.SetPositionAndRotation(restPosition, restRotation);
        }

        public override void OnPickup()
        {
            held = true;
            desktopPress = false;
            if (flexLead) flexLead.Begin();
            if (body)
            {
                if (throwable)
                {
                    body.useGravity = false;
                    body.isKinematic = pickup ? !pickup.IsHeld : false;
                }
                else
                {
                    body.useGravity = false;
                    body.isKinematic = true;
                }
            }
            if (animator && hasHeld) animator.SetBool(heldId, true);
            if (animator && hasAnalog) StartTick();
        }

        public override void OnDrop()
        {
            held = false;
            desktopPress = false;
            if (flexLead) flexLead.End();
            if (animator && hasHeld) animator.SetBool(heldId, false);
            if (animator && hasAnalog)
            {
                analogVal = 0f;
                animator.SetFloat(analogId, 0f);
            }

            if (resetOnDrop)
            {
                Home();
                return;
            }

            if (body && throwable)
            {
                body.isKinematic = false;
                body.useGravity = true;
                body.velocity = Vector3.ClampMagnitude(body.velocity, 10f);
                body.angularVelocity = Vector3.ClampMagnitude(body.angularVelocity, 24f);
                body.WakeUp();
                StartWatch();
            }
        }

        public override void OnPickupUseDown()
        {
            desktopPress = true;
            if (animator && hasAnalog)
            {
                if (desktopDamp <= 0.001f)
                {
                    analogVal = 1f;
                    animator.SetFloat(analogId, 1f);
                }
                StartTick();
            }
        }

        public override void OnPickupUseUp()
        {
            desktopPress = false;
            if (animator && hasAnalog)
            {
                if (desktopDamp <= 0.001f)
                {
                    analogVal = 0f;
                    animator.SetFloat(analogId, 0f);
                }
                StartTick();
            }
        }

        private void StartTick()
        {
            if (ticking) return;
            ticking = true;
            SendCustomEventDelayedFrames(nameof(_Tick), 1, EventTiming.Update);
        }

        public void _Tick()
        {
            ticking = false;
            if (!gameObject.activeInHierarchy || !animator || !hasAnalog) return;

            float target = 0f;
            if (held)
            {
                if (isVr && pickup)
                {
                    float trig = pickup.currentHand == VRC_Pickup.PickupHand.Left
                        ? Input.GetAxisRaw("Oculus_CrossPlatform_PrimaryIndexTrigger")
                        : Input.GetAxisRaw("Oculus_CrossPlatform_SecondaryIndexTrigger");
                    target = Mathf.Max(trig, desktopPress ? 1f : 0f);
                }
                else
                {
                    target = desktopPress ? 1f : 0f;
                }
            }

            if (isVr || desktopDamp <= 0.001f)
                analogVal = target;
            else
                analogVal = Mathf.MoveTowards(analogVal, target, Time.deltaTime / desktopDamp);

            animator.SetFloat(analogId, analogVal);

            if (held || Mathf.Abs(analogVal - target) > 0.001f)
                StartTick();
        }

        private void StartWatch()
        {
            if (watching || !body) return;
            watching = true;
            SendCustomEventDelayedSeconds(nameof(_WatchFall), 0.4f);
        }

        public void _WatchFall()
        {
            watching = false;
            if (!gameObject.activeInHierarchy || held || !body || body.isKinematic) return;
            if (transform.position.y < respawnY)
            {
                Home();
                return;
            }
            if (!body.IsSleeping()) StartWatch();
        }
    }
}
