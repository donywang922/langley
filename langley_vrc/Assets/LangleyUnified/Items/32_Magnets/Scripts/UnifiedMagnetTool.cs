using UdonSharp;
using UnityEngine;
using UnityEngine.Animations;
using VRC.SDKBase;
using VRC.Udon.Common.Enums;

namespace Langley.Unified
{
    /// <summary>
    /// Magnet stack controller for Odd, Round, and SquareMag.
    /// - Links initial stack at Start so removing the middle/base magnet immediately releases any child above it (no floating!).
    /// - Checks both logical face occupancy and real 3D spatial overlap before snapping (no overlapping in the middle!).
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedMagnetTool : UdonSharpBehaviour
    {
        public Rigidbody body;
        public VRC_Pickup grip;
        public ParentConstraint magnetConstraint;
        public UnifiedMagnetTool[] magnets;
        public UnifiedMagnetTool[] magnetPartners;
        public Transform[] partnerPosFaces;
        public Transform[] partnerNegFaces;
        public UnifiedMagnetTool initialParent;
        public int initialSide = 1;
        public Vector3 rest;
        public Quaternion orientation;

        [HideInInspector] public bool held;
        [HideInInspector] public UnifiedMagnetTool attached;
        [HideInInspector] public int side;

        private float lockUntil;
        private Vector3 previousPoint, releaseVelocity, releaseSpin;
        private Quaternion previousRotation;
        private float lastSample;
        private bool queued, watching;

        private void Start()
        {
            if (initialParent)
            {
                attached = initialParent;
                side = initialSide;
                var col = GetComponent<Collider>();
                if (col) col.isTrigger = true;
                Freeze(true);
                ActivateMagnetConstraint(initialParent, initialSide);
            }
            else
            {
                if (magnetConstraint) magnetConstraint.constraintActive = false;
                Freeze(true);
            }
        }

        private void Freeze(bool fixedPose)
        {
            if (!body) return;
            body.useGravity = !fixedPose;
            body.isKinematic = fixedPose;
        }

        private void SampleMotion()
        {
            if (!body) return;
            float dt = Time.time - lastSample;
            Vector3 p = transform.TransformPoint(body.centerOfMass);
            if (dt < 0.001f)
            {
                if ((p - previousPoint).sqrMagnitude < 1e-9f) return;
                dt = Mathf.Max(0.008f, Time.deltaTime);
            }
            Quaternion q = transform.rotation;
            Quaternion d = q * Quaternion.Inverse(previousRotation);
            float f = 1f - Mathf.Exp(-dt * 32f);
            releaseVelocity = Vector3.Lerp(releaseVelocity, Vector3.ClampMagnitude((p - previousPoint) / dt, 9f), f);
            releaseSpin = Vector3.Lerp(releaseSpin, Vector3.ClampMagnitude(new Vector3(d.x, d.y, d.z) * (Mathf.Sign(d.w) * 2f / dt), 24f), f);
            previousPoint = p;
            previousRotation = q;
            lastSample = Time.time;
        }

        // Reject both a blocked approach and a final pose inside the IKEA box.
        public BoxCollider ikeaBox;
        private bool Blocked(Vector3 from, Vector3 to)
        {
            if (!ikeaBox) return false;
            Bounds bounds = ikeaBox.bounds;
            bounds.Expand(.008f);
            if (bounds.Contains(from) || bounds.Contains(to)) return true;
            Vector3 path = to - from;
            float distance = path.magnitude;
            if (distance < .0001f) return false;
            float hit;
            return bounds.IntersectRay(new Ray(from, path / distance), out hit) && hit <= distance;
        }

        public Vector3 Center()
        {
            return transform.position + transform.up * .00445f;
        }

        // Project the case radius and half-thickness onto each box axis.
        private float Margin(float axis)
        {
            return .00445f * Mathf.Abs(axis) + .0178f * Mathf.Sqrt(Mathf.Max(0f,1f-axis*axis));
        }

        private bool KeepOutside()
        {
            if (!ikeaBox || !body) return false;
            Bounds b = ikeaBox.bounds;
            Vector3 n = transform.up;
            b.Expand(2f * new Vector3(Margin(n.x), Margin(n.y), Margin(n.z)));
            Vector3 c = Center();
            if (!b.Contains(c)) return false;
            Vector3 local = c - b.center;
            Vector3 gap = b.extents - new Vector3(Mathf.Abs(local.x), Mathf.Abs(local.y), Mathf.Abs(local.z));
            Vector3 push;
            if (gap.z <= gap.x && gap.z <= gap.y) push = Vector3.forward * Mathf.Sign(local.z) * (gap.z + .001f);
            else if (gap.x <= gap.y) push = Vector3.right * Mathf.Sign(local.x) * (gap.x + .001f);
            else push = Vector3.up * Mathf.Sign(local.y) * (gap.y + .001f);
            transform.position += push;
            body.position = transform.position;
            lockUntil = Time.time + .2f;
            return true;
        }


        private bool IsPositionOccupied(Vector3 worldPos, UnifiedMagnetTool ignoreA, UnifiedMagnetTool ignoreB)
        {
            if (magnets == null) return false;
            for (int i = 0; i < magnets.Length; i++)
            {
                UnifiedMagnetTool o = magnets[i];
                if (!o || o == this || o == ignoreA || o == ignoreB) continue;
                if (Vector3.Distance(o.transform.position, worldPos) < 0.0072f)
                    return true;
            }
            return false;
        }

        private void Home()
        {
            var col = GetComponent<Collider>();
            if (col) col.isTrigger = false;
            Freeze(true);
            attached = null;
            side = 0;
            if (magnetConstraint) magnetConstraint.constraintActive = false;
            transform.SetPositionAndRotation(rest, orientation);
        }

        public void DetachAndFall()
        {
            if (held) return;
            attached = null;
            side = 0;
            lockUntil = Time.time + 0.14f;
            if (magnetConstraint) magnetConstraint.constraintActive = false;
            var col = GetComponent<Collider>();
            if (col) col.isTrigger = false;
            Freeze(false);
            if (body) body.WakeUp();
            Wake();
            // Cascade: any magnet attached to THIS one should also detach if it would float unsupported
            ReleaseChildren();
        }

        private void ReleaseChildren()
        {
            if (magnets == null) return;
            for (int i = 0; i < magnets.Length; i++)
            {
                UnifiedMagnetTool m = magnets[i];
                if (m && m != this && m.attached == this)
                {
                    m.DetachAndFall();
                }
            }
        }

        public override void OnPickup()
        {
            held = true;
            attached = null;
            side = 0;
            lockUntil = Time.time + 0.22f;
            if (magnetConstraint) magnetConstraint.constraintActive = false;
            ReleaseChildren();

            if (body)
            {
                previousPoint = transform.TransformPoint(body.centerOfMass);
                previousRotation = transform.rotation;
                lastSample = Time.time;
                releaseVelocity = releaseSpin = Vector3.zero;
                var col = GetComponent<Collider>();
                if (col) col.isTrigger = false;
                body.isKinematic = !(grip && grip.IsHeld);
                body.useGravity = false;
            }
            WakeAll();
        }

        public override void OnDrop()
        {
            held = false;
            SampleMotion();
            bool corrected = KeepOutside();
            Freeze(false);
            if (corrected && body)
            {
                releaseVelocity = body.velocity = Vector3.zero;
                releaseSpin = body.angularVelocity = Vector3.zero;
            }
            if (Time.time >= lockUntil)
            {
                Attraction();
                if (body && body.isKinematic) { WakeAll(); return; }
            }
            if (body)
            {
                if (body.velocity.sqrMagnitude < 0.015f) body.velocity = releaseVelocity;
                if (body.angularVelocity.sqrMagnitude < 0.015f) body.angularVelocity = releaseSpin;
                body.velocity = Vector3.ClampMagnitude(body.velocity, 10f);
                body.angularVelocity = Vector3.ClampMagnitude(body.angularVelocity, 24f);
                body.WakeUp();
            }
            WakeAll();
        }

        private int FindPartnerSlot(UnifiedMagnetTool target)
        {
            if (magnetPartners == null) return -1;
            for (int i = 0; i < magnetPartners.Length; i++)
                if (magnetPartners[i] == target) return i;
            return -1;
        }

        private void ActivateMagnetConstraint(UnifiedMagnetTool target, int face)
        {
            if (!magnetConstraint) return;
            int slot = FindPartnerSlot(target);
            if (slot < 0) return;
            int activeIdx = slot * 2 + (face > 0 ? 0 : 1);
            int count = magnetConstraint.sourceCount;
            for (int i = 0; i < count; i++)
            {
                ConstraintSource src = magnetConstraint.GetSource(i);
                src.weight = (i == activeIdx) ? 1f : 0f;
                magnetConstraint.SetSource(i, src);
            }
            magnetConstraint.constraintActive = true;
        }

        private bool IsFaceFree(UnifiedMagnetTool target, int face)
        {
            // Check logical attachments on BOTH target's face and spatial occupancy at target's face transform
            if (magnets != null)
            {
                for (int j = 0; j < magnets.Length; j++)
                {
                    UnifiedMagnetTool other = magnets[j];
                    if (!other || other == this) continue;
                    if (other.attached == target && other.side == face) return false;
                    if (target.attached == other && target.side == -face) return false;
                }
            }
            int slot = FindPartnerSlot(target);
            if (slot >= 0)
            {
                Transform fTr = (face > 0)
                    ? (partnerPosFaces != null && slot < partnerPosFaces.Length ? partnerPosFaces[slot] : null)
                    : (partnerNegFaces != null && slot < partnerNegFaces.Length ? partnerNegFaces[slot] : null);
                if (!fTr) return false;
                Vector3 normal = fTr.up;
                Vector3 goal = fTr.position + normal * .00445f;
                if (ikeaBox)
                {
                    Bounds volume = ikeaBox.bounds;
                    volume.Expand(2f * new Vector3(Margin(normal.x), Margin(normal.y), Margin(normal.z)));
                    if (volume.Contains(goal)) return false;
                }
                if (Blocked(Center(), goal) || IsPositionOccupied(fTr.position, target, null))
                    return false;
            }
            return true;
        }

        private bool CreatesCycle(UnifiedMagnetTool candidate)
        {
            UnifiedMagnetTool cur = candidate;
            for (int step = 0; step < 6 && cur; step++)
            {
                if (cur == this) return true;
                cur = cur.attached;
            }
            return false;
        }

        private void Attraction()
        {
            if (held || Time.time < lockUntil || attached) return;
            if (body && body.isKinematic) return;

            // Only snap back to the Ikea base rest slot if it's the base magnet (initialParent == null) AND unoccupied!
            if (!initialParent && !Blocked(Center(), rest + orientation * Vector3.up * .00445f) && Vector3.Distance(transform.position, rest) < 0.024f && !IsPositionOccupied(rest, null, null))
            {
                Home();
                return;
            }

            if (magnets == null) return;
            UnifiedMagnetTool bestTarget = null;
            int bestFace = 0;
            float bestDist = 0.043f;

            for (int i = 0; i < magnets.Length; i++)
            {
                UnifiedMagnetTool m = magnets[i];
                if (!m || m == this || CreatesCycle(m)) continue;
                float d = Vector3.Distance(m.transform.position, transform.position);
                if (d > bestDist || Blocked(Center(), m.Center())) continue;

                int preferred = Vector3.Dot(transform.position - m.transform.position, m.transform.up) > 0f ? 1 : -1;
                int chosen = 0;
                if (IsFaceFree(m, preferred)) chosen = preferred;
                else if (IsFaceFree(m, -preferred)) chosen = -preferred;
                if (chosen == 0) continue;

                bestDist = d;
                bestTarget = m;
                bestFace = chosen;
            }

            if (bestTarget)
            {
                attached = bestTarget;
                side = bestFace;
                var col = GetComponent<Collider>();
                if (col) col.isTrigger = true;
                Freeze(true);
                ActivateMagnetConstraint(bestTarget, bestFace);
                Wake();
            }
        }

        public void Wake()
        {
            if (queued) return;
            queued = true;
            SendCustomEventDelayedFrames(nameof(_Tick), 1, EventTiming.LateUpdate);
        }

        private void WakeAll()
        {
            Wake();
            if (magnets == null) return;
            for (int i = 0; i < magnets.Length; i++)
                if (magnets[i] && magnets[i] != this) magnets[i].Wake();
        }

        private bool AnyOtherMoving()
        {
            if (magnets == null) return false;
            for (int i = 0; i < magnets.Length; i++)
            {
                var m = magnets[i];
                if (m && m != this && (m.held || (m.body && !m.body.isKinematic && !m.body.IsSleeping())))
                    return true;
            }
            return false;
        }

        public void _Watch()
        {
            watching = false;
            if (!gameObject.activeInHierarchy || queued) return;
            if (body && !body.isKinematic)
            {
                if (transform.position.y < -0.45f) { Home(); return; }
                if (!body.IsSleeping()) { WakeAll(); return; }
            }
            Watch();
        }

        private void Watch()
        {
            if (watching || (body && body.isKinematic)) return;
            watching = true;
            SendCustomEventDelayedSeconds(nameof(_Watch), 0.3f);
        }

        public void _Tick()
        {
            queued = false;
            if (!gameObject.activeInHierarchy) return;
            if (held) SampleMotion();
            if (attached)
            {
                // A snapped child uses a trigger. Recheck it while the parent moves.
                if (Blocked(Center(), attached.Center()))
                {
                    DetachAndFall();
                    KeepOutside();
                    return;
                }
                if (AnyOtherMoving()) Wake();
                return;
            }
            if (!held && body && !body.isKinematic && transform.position.y < -0.45f) { Home(); return; }
            Attraction();
            if (held || (body && !body.isKinematic && !body.IsSleeping()) || (!body.isKinematic && AnyOtherMoving()))
                Wake();
            else
                Watch();
        }
    }
}
