using UdonSharp;
using UnityEngine;
using UnityEngine.Animations;
using VRC.SDKBase;

namespace Langley.Unified
{
    /// <summary>
    /// Coordinates Caliper docking inside Case when dropped close to the box socket,
    /// and hides/drops Caliper when Case is closed via trigger.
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
        private bool caseOpen;

        private void Start()
        {
            if (!pickup) pickup = (VRC_Pickup)GetComponent(typeof(VRC_Pickup));
            if (!body) body = GetComponent<Rigidbody>();
            if (!isCase && seatConstraint) seatConstraint.constraintActive = docked;
        }

        public override void OnPickup()
        {
            if (!isCase)
            {
                docked = false;
                if (seatConstraint) seatConstraint.constraintActive = false;
            }
        }

        public override void OnDrop()
        {
            if (!isCase && socket && Vector3.Distance(transform.position, socket.position) < 0.065f)
            {
                Seat();
            }
        }

        public override void OnPickupUseDown()
        {
            if (!isCase || !caliperHelper) return;
            caseOpen = !caseOpen;
            if (caseOpen)
            {
                caliperHelper.gameObject.SetActive(true);
                caliperHelper.Seat();
            }
            else
            {
                if (caliperHelper.pickup && caliperHelper.pickup.IsHeld) caliperHelper.pickup.Drop();
                caliperHelper.gameObject.SetActive(false);
            }
        }

        public void Seat()
        {
            if (!socket) return;
            docked = true;
            if (pickup && pickup.IsHeld) pickup.Drop();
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
            if (seatConstraint) seatConstraint.constraintActive = true;
        }
    }
}
