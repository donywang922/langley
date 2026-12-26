using UdonSharp;
using UnityEngine;
using UnityEngine.Animations;
using VRC.SDKBase;

namespace Langley.Unified
{
    /// <summary>
    /// Coordinates Caliper docking inside Case when dropped close to the box socket,
    /// and shows/hides Caliper when Case is opened/closed via trigger.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedCaliperCaseSocket : UdonSharpBehaviour
    {
        public bool isCase = false;
        // On Case: reference to Caliper's socket helper
        public UnifiedCaliperCaseSocket caliperHelper;
        // On Caliper: references to socket/constraint/components
        public Transform socket;
        public ParentConstraint seatConstraint;
        public VRC_Pickup pickup;
        public Rigidbody body;

        [HideInInspector] public bool docked;
        [HideInInspector] public bool caseOpen;

        private Collider myCollider;
        private Collider supportCollider;

        private void EnsureRefs()
        {
            if (!pickup) pickup = (VRC_Pickup)GetComponent(typeof(VRC_Pickup));
            if (!body) body = GetComponent<Rigidbody>();
            if (!myCollider) myCollider = GetComponent<Collider>();
            if (!isCase)
            {
                if (!seatConstraint) seatConstraint = GetComponent<ParentConstraint>();
                if (!supportCollider && socket && socket.parent)
                    supportCollider = socket.parent.GetComponent<Collider>();
            }
        }

        private void Start()
        {
            EnsureRefs();
            if (!isCase)
            {
                if (myCollider) myCollider.isTrigger = false;
                if (myCollider && supportCollider) Physics.IgnoreCollision(myCollider, supportCollider, docked);
                if (seatConstraint) seatConstraint.constraintActive = docked;
            }
        }

        public override void OnPickup()
        {
            if (!isCase)
            {
                EnsureRefs();
                docked = false;
                if (seatConstraint) seatConstraint.constraintActive = false;
                if (myCollider) myCollider.isTrigger = false;
                if (myCollider && supportCollider) Physics.IgnoreCollision(myCollider, supportCollider, true);
            }
        }

        public override void OnDrop()
        {
            if (!isCase)
            {
                EnsureRefs();
                if (socket && Vector3.Distance(transform.position, socket.position) < 0.065f)
                {
                    Seat();
                }
                else
                {
                    if (myCollider) myCollider.isTrigger = false;
                    if (myCollider && supportCollider) Physics.IgnoreCollision(myCollider, supportCollider, false);
                }
            }
        }

        public override void OnPickupUseDown()
        {
            if (!isCase || !caliperHelper) return;
            caseOpen = !caseOpen;
            if (caseOpen)
            {
                if (!caliperHelper.gameObject.activeSelf)
                {
                    caliperHelper.gameObject.SetActive(true);
                    caliperHelper.Seat();
                }
            }
            else
            {
                if (caliperHelper.docked)
                {
                    if (caliperHelper.pickup && caliperHelper.pickup.IsHeld) caliperHelper.pickup.Drop();
                    caliperHelper.gameObject.SetActive(false);
                }
            }
        }

        public void Seat()
        {
            EnsureRefs();
            if (!socket) return;
            docked = true;
            if (pickup && pickup.IsHeld) pickup.Drop();
            if (myCollider) myCollider.isTrigger = false;
            if (myCollider && supportCollider) Physics.IgnoreCollision(myCollider, supportCollider, true);
            _EnforceSeat();
            SendCustomEventDelayedFrames(nameof(_EnforceSeat), 1);
        }

        public void _EnforceSeat()
        {
            if (!docked || !socket) return;
            if (body)
            {
                body.useGravity = false;
                body.isKinematic = true;
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            transform.SetPositionAndRotation(socket.position, socket.rotation);
            if (seatConstraint) seatConstraint.constraintActive = true;
        }
    }
}
