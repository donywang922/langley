using UdonSharp;
using UnityEngine;
using UnityEngine.Animations;
using VRC.SDKBase;

namespace Langley.Unified
{
    /// <summary>
    /// Self-contained SlimBlade trackball + Blender 3D orbit controller (Page 5).
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedTrackball : UdonSharpBehaviour
    {
        public Transform ballPivot, ballAnchor;
        public PositionConstraint ballConstraint;
        public VRC_Pickup ball;
        public Rigidbody sphere;
        public Renderer display;

        private Material lcd;
        private bool modeActive, settled, loose, pending;
        private int contact;
        private Vector2 lastRub;
        private Vector4 orbit = new Vector4(0.48f, -0.65f, 0f, 0f);

        private void Start()
        {
            if (sphere) sphere.interpolation = RigidbodyInterpolation.None;
            if (display) lcd = display.material;
            if (ballConstraint) ballConstraint.constraintActive = true;
            if (ball) ball.pickupable = false;
        }

        public void SetModeActive(bool active)
        {
            modeActive = active;
            if (!active)
            {
                settled = false;
                if (ball && ball.IsHeld) ball.Drop();
                loose = false;
                contact = 0;
                if (ball) ball.pickupable = false;
                if (sphere)
                {
                    if (!sphere.isKinematic)
                    {
                        sphere.velocity = Vector3.zero;
                        sphere.angularVelocity = Vector3.zero;
                    }
                    sphere.interpolation = RigidbodyInterpolation.None;
                    sphere.isKinematic = true;
                    sphere.useGravity = false;
                }
                if (ball) ball.transform.rotation = Quaternion.identity;
                if (ballConstraint) ballConstraint.constraintActive = true;
                SyncToAnchor();
            }
            else
            {
                Queue();
            }
        }

        public void SetSettled(bool isSettled)
        {
            settled = isSettled;
            if (ball) ball.pickupable = modeActive && settled;
            if (!loose && !settled) SyncToAnchor();
            if (modeActive && settled && !loose) Queue();
        }

        public void SyncToAnchor()
        {
            if (!ballAnchor) return;
            if (sphere) sphere.position = ballAnchor.position;
            if (ballPivot) ballPivot.position = ballAnchor.position;
        }

        public void LiftBall()
        {
            loose = true;
            contact = 0;
            if (ballConstraint) ballConstraint.constraintActive = false;
            if (sphere)
            {
                sphere.isKinematic = !(ball && ball.IsHeld);
                sphere.useGravity = false;
            }
        }

        public void ReleaseBall()
        {
            if (modeActive && sphere)
            {
                sphere.interpolation = RigidbodyInterpolation.Interpolate;
                sphere.isKinematic = false;
                sphere.useGravity = true;
            }
        }

        private void Queue()
        {
            if (pending) return;
            pending = true;
            SendCustomEventDelayedFrames(nameof(_StepRub), 1, VRC.Udon.Common.Enums.EventTiming.LateUpdate);
        }

        public void _StepRub()
        {
            pending = false;
            if (!modeActive || loose) return;
            if (settled) Rub();
            Queue();
        }

        private void Rub()
        {
            var player = Networking.LocalPlayer;
            if (!Utilities.IsValid(player) || !ball) return;
            Vector3 center = ball.transform.position;
            Vector3 d;
            int hand = 1;
            if (player.IsUserInVR())
            {
                d = player.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand).position - center;
                Vector3 left = player.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand).position - center;
                if (left.sqrMagnitude < d.sqrMagnitude) { hand = 2; d = left; }
                if (d.sqrMagnitude > 0.0081f) { contact = 0; return; }
            }
            else
            {
                var head = player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
                Vector3 aim = head.rotation * Vector3.forward;
                if (aim.y >= -0.001f) { contact = 0; return; }
                d = head.position + aim * ((center.y - head.position.y) / aim.y) - center;
                if (d.sqrMagnitude > 0.0025f) { contact = 0; return; }
            }
            Vector2 now = new Vector2(d.z, d.x);
            if (contact == hand) Spin(now - lastRub);
            lastRub = now;
            contact = hand;
        }

        public void Spin(Vector2 delta)
        {
            orbit.x += delta.x * 32f;
            orbit.y += delta.y * 32f;
            if (!lcd && display) lcd = display.material;
            if (lcd) lcd.SetVector("_Orbit", orbit);
            if (ball) ball.transform.Rotate(delta.x * 1833f, 0f, -delta.y * 1833f, Space.World);
        }
    }
}
