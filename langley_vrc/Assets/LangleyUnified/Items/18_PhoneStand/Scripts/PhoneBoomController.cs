using UdonSharp;
using UnityEngine;
using VRC.Udon.Common.Enums;

namespace Langley.Unified
{
    /// <summary>
    /// Exact double-parallelogram boom-arm IK controller (zero idle CPU, zero Constraints/Animator).
    /// Keeps both lower (.20/.21) and upper (.40/.41) parallel rods locked to equal angles,
    /// keeps elbow (.30) and head hinge (.50) strictly upright, drives ball-joint head (.80),
    /// and stretches both helical springs (.22/.42) along their exact hook axes.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PhoneBoomController : UdonSharpBehaviour
    {
        [Header("Kinematic Hierarchy")]
        public Transform swivel;          // .10 (yaw around world +Y)
        public Transform lowerBack;       // .20
        public Transform lowerFront;      // .21
        public Transform elbow;           // .30 (upright child of .10)
        public Transform upperBack;       // .40
        public Transform upperFront;      // .41
        public Transform headHinge;       // .50 (upright child of .30)
        public Transform head;            // .80 (ball-joint center)

        [Header("Springs")]
        public Transform lowerSpringPivot;
        public Transform lowerSpringTip;
        public float lowerSpringRestLen = 0.10591f;
        public Transform upperSpringPivot;
        public Transform upperSpringTip;
        public float upperSpringRestLen = 0.17793f;

        [Header("Solved Link Geometry (in Swivel local space)")]
        public Quaternion swivelRestRot = Quaternion.identity;
        public Vector3 p20Local;          // .20 origin in .10 local
        public Vector3 p40LocalInElbow;   // .40 origin in .30 local
        public Vector2 constOffset2D;     // (fwd, up) constant offset from .10 to .80 excluding V1+V2
        public float lowerLen = 0.32010f;
        public float upperLen = 0.33508f;
        public float restAng1Rad;         // atan2(up1, fwd1)
        public float restAng2Rad;         // atan2(up2, fwd2)
        public float minReach = 0.16f;
        public float maxReach = 0.64f;

        private bool dragging;

        private void Start()
        {
            if (head) transform.SetPositionAndRotation(head.position, head.rotation);
            _FitSprings();
        }

        public override void OnPickup()
        {
            dragging = true;
            SendCustomEventDelayedFrames(nameof(_TickDrag), 1, EventTiming.PostLateUpdate);
        }

        public override void OnDrop()
        {
            dragging = false;
            _Solve();
            if (head) transform.SetPositionAndRotation(head.position, head.rotation);
        }

        public void _TickDrag()
        {
            if (!dragging) return;
            _Solve();
            SendCustomEventDelayedFrames(nameof(_TickDrag), 1, EventTiming.PostLateUpdate);
        }

        public void _Solve()
        {
            if (!swivel || !elbow || !headHinge || !head) return;

            // 1. Base swivel yaw around world vertical +Y to align arm plane with target
            Vector3 relWorld = transform.position - swivel.position;
            Vector3 horiz = new Vector3(relWorld.x, 0f, relWorld.z);
            if (horiz.sqrMagnitude > 0.0004f)
            {
                // At rest, arm forward points along world -Z (Vector3.back)
                float yawDeg = Mathf.Atan2(-horiz.x, -horiz.z) * Mathf.Rad2Deg;
                swivel.rotation = Quaternion.AngleAxis(yawDeg, Vector3.up) * swivelRestRot;
            }

            // 2. Express target in Swivel local space -> 2D arm plane (fwd = -lx, up = -lz)
            Vector3 tLoc = swivel.InverseTransformPoint(transform.position);
            float df = (-tLoc.x) - constOffset2D.x;
            float du = (-tLoc.z) - constOffset2D.y;

            float d = Mathf.Sqrt(df * df + du * du);
            if (d < 0.0001f) { df = 0f; du = minReach; d = minReach; }
            else
            {
                float dc = Mathf.Clamp(d, minReach, maxReach);
                if (dc != d) { float s = dc / d; df *= s; du *= s; d = dc; }
            }

            // 3. Exact 2-link analytical cosine-law IK (elbow-UP branch)
            float phi = Mathf.Atan2(du, df);
            float cosA = Mathf.Clamp((lowerLen * lowerLen + d * d - upperLen * upperLen) / (2f * lowerLen * d), -1f, 1f);
            float ang1 = phi + Mathf.Acos(cosA);

            // Soft physical stop so lower arm doesn't crash into the desk
            ang1 = Mathf.Clamp(ang1, 15f * Mathf.Deg2Rad, 135f * Mathf.Deg2Rad);

            float ef = lowerLen * Mathf.Cos(ang1);
            float eu = lowerLen * Mathf.Sin(ang1);
            float ang2 = Mathf.Atan2(du - eu, df - ef);

            // 4. Apply equal angles to both parallelogram bars; keep elbow & headHinge strictly upright
            float deg1 = (restAng1Rad - ang1) * Mathf.Rad2Deg;
            float deg2 = (restAng2Rad - ang2) * Mathf.Rad2Deg;
            Quaternion q1 = Quaternion.Euler(0f, deg1, 0f);
            Quaternion q2 = Quaternion.Euler(0f, deg2, 0f);

            if (lowerBack) lowerBack.localRotation = q1;
            if (lowerFront) lowerFront.localRotation = q1;
            elbow.localPosition = p20Local + new Vector3(-ef, 0f, -eu);
            elbow.localRotation = Quaternion.identity;

            if (upperBack) upperBack.localRotation = q2;
            if (upperFront) upperFront.localRotation = q2;
            headHinge.localPosition = p40LocalInElbow + new Vector3(-upperLen * Mathf.Cos(ang2), 0f, -upperLen * Mathf.Sin(ang2));
            headHinge.localRotation = Quaternion.identity;

            // 5. Ball-joint phone head tracks dragged orientation
            head.rotation = transform.rotation;

            // 6. Stretch both springs along their exact hook-to-hook axes
            _FitSprings();
        }

        public void _FitSprings()
        {
            Vector3 upRef = swivel ? swivel.up : Vector3.right;
            FitSpring(lowerSpringPivot, lowerSpringTip, lowerSpringRestLen, upRef);
            FitSpring(upperSpringPivot, upperSpringTip, upperSpringRestLen, upRef);
        }

        private void FitSpring(Transform pivot, Transform tip, float restLen, Vector3 upRef)
        {
            if (!pivot || !tip || restLen < 0.001f) return;
            Vector3 dir = tip.position - pivot.position;
            float len = dir.magnitude;
            if (len < 0.001f) return;
            pivot.rotation = Quaternion.LookRotation(dir, upRef);
            pivot.localScale = new Vector3(1f, 1f, len / restLen);
        }
    }
}
