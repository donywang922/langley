using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common;

namespace Langley.Unified
{
    /// <summary>
    /// Unified non-responsive LeShare X3 Light Chaser Yo-Yo controller.
    /// Drives the standardized m25.fbx split meshes (spool body + separate bearing coil)
    /// using Langley/Unified shader (no custom YoYo.shader required), while preserving
    /// full VR two-handed Bind physics and XPBD string simulation.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedYoYo : UdonSharpBehaviour
    {
        public VRC_Pickup grip;
        public Transform spool;
        public Transform coil;
        public LineRenderer cord;
        public ReflectionProbe room;
        public Vector3 home;
        public Quaternion homeRotation = Quaternion.identity;

        const float Dt = 1f / 120f, Length = 0.9f, Bearing = 0.00635f, Pad = 0.00942f;
        const float Radius = 0.0284f, HalfGap = 0.0022f, InertiaPerMass = 0.00037f;
        const int Segments = 12;
        const int Ready = 0, PayingOut = 1, Sleeping = 2, Returning = 3;

        private bool held, left, vr, hooked, mounted, pinched, night;
        private int phase;
        private Vector3 center, velocity, axis, palm, tip, swing, lastHand;
        private Vector3 coilBaseScale = Vector3.one;
        private float free, spin, angle, tail, feed, timer, armAt, handed;
        private Vector3[] nodes = new Vector3[Segments + 1];
        private Vector3[] previous = new Vector3[Segments + 1];
        private float[] lambda = new float[Segments];
        private int route = -1;

        public void _Lighting()
        {
            bool dim = room && room.intensity < 0.01f;
            if (night != dim)
            {
                night = dim;
                if (cord)
                {
                    Color c = dim ? new Color(0.27f, 0.32f, 0.04f) : new Color(0.69f, 1f, 0.04f);
                    cord.startColor = c;
                    cord.endColor = c;
                }
            }
        }

        void Start()
        {
            if (coil) coilBaseScale = coil.localScale;
            if (home == Vector3.zero) home = transform.position;
            homeRotation = transform.rotation;
            _Lighting();
            UpdateCoilVisual(0f);
        }

        private void UpdateCoilVisual(float freeFrac)
        {
            if (!coil) return;
            // Shrink separate bearing string coil radially as string pays out; hide loose loop once thrown
            float remain = Mathf.Sqrt(Mathf.Clamp01(1f - freeFrac));
            float radial = Mathf.Lerp(0.46f, 1.0f, remain);
            bool showCoil = freeFrac < 0.96f;
            if (coil.gameObject.activeSelf != showCoil) coil.gameObject.SetActive(showCoil);
            if (showCoil)
            {
                coil.localScale = new Vector3(
                    coilBaseScale.x * radial,
                    coilBaseScale.y,
                    coilBaseScale.z * radial
                );
            }
        }

        public override void OnPickup()
        {
            held = true;
            left = grip && grip.currentHand == VRC_Pickup.PickupHand.Left;
            vr = Networking.LocalPlayer != null && Networking.LocalPlayer.IsUserInVR();
            ReadyInHand();
        }

        public override void OnDrop()
        {
            held = false;
            ReadyInHand();
            transform.SetPositionAndRotation(home, homeRotation);
        }

        private void ReadyInHand()
        {
            phase = Ready;
            Unhook();
            spin = angle = timer = free = 0;
            swing = Vector3.zero;
            armAt = Time.time + 0.28f;
            lastHand = transform.position;
            if (cord) cord.enabled = false;
            if (spool)
            {
                spool.localPosition = Vector3.zero;
                spool.localRotation = Quaternion.identity;
            }
            UpdateCoilVisual(0f);
        }

        private void Unhook()
        {
            hooked = mounted = pinched = false;
            feed = 0;
        }

        public override void InputUse(bool value, UdonInputEventArgs args)
        {
            if (!held || !vr || (args.handType == HandType.LEFT) == left) return;
            Pinch(value);
        }

        private void Pinch(bool down)
        {
            pinched = down && hooked;
            feed = 0;
            if (pinched) tail = Vector3.Distance(tip, center);
        }

        private void LateUpdate()
        {
            if (!held) return;
            VRCPlayerApi player = Networking.LocalPlayer;
            Vector3 hand = transform.position;
            Vector3 finger = hand;
            if (vr && player != null)
            {
                var main = player.GetTrackingData(left ? VRCPlayerApi.TrackingDataType.LeftHand : VRCPlayerApi.TrackingDataType.RightHand);
                var other = player.GetTrackingData(left ? VRCPlayerApi.TrackingDataType.RightHand : VRCPlayerApi.TrackingDataType.LeftHand);
                hand = main.position + main.rotation * Vector3.forward * 0.045f;
                finger = other.position + other.rotation * Vector3.forward * 0.085f;
            }
            float elapsed = Time.deltaTime;
            if (elapsed <= 0) return;
            if (elapsed > 0.15f || (hand - lastHand).sqrMagnitude > 0.64f)
            {
                ReadyInHand();
                lastHand = hand;
                return;
            }
            Vector3 motion = (hand - lastHand) / elapsed;
            lastHand = hand;
            if (phase == Ready)
            {
                if (spool) spool.position = hand;
                if (Time.time < armAt) return;
                if (motion.sqrMagnitude > swing.sqrMagnitude) swing = Vector3.ClampMagnitude(motion, 7f);
                if (swing.magnitude < 1.45f || Vector3.Dot(motion, swing) > 0.78f * swing.sqrMagnitude)
                {
                    swing *= Mathf.Exp(-3f * elapsed);
                    return;
                }
                Vector3 gaze = player != null
                    ? player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).rotation * Vector3.forward
                    : Vector3.forward;
                Throw(hand, finger, gaze, swing);
            }
            timer = Mathf.Min(timer + elapsed, 6f * Dt);
            while (timer >= Dt)
            {
                float fraction = Dt / timer;
                Step(Vector3.Lerp(palm, hand, fraction), Vector3.Lerp(tip, finger, fraction));
                if (phase == Ready) return;
                timer -= Dt;
            }
            if (spool)
                spool.SetPositionAndRotation(center, Quaternion.AngleAxis(angle, axis) * Quaternion.FromToRotation(Vector3.up, axis));
            UpdateCoilVisual(free / Length);
            if (cord) cord.SetPositions(nodes);
        }

        private void Throw(Vector3 hand, Vector3 finger, Vector3 gaze, Vector3 launch)
        {
            palm = center = hand;
            tip = finger;
            velocity = launch;
            handed = left ? -1 : 1;
            axis = Vector3.ProjectOnPlane(gaze, Vector3.up).normalized;
            if (axis.sqrMagnitude < 0.5f) axis = Vector3.forward;
            if (Mathf.Abs(Vector3.Dot(axis, launch.normalized)) > 0.5f)
                axis = Vector3.Cross(Vector3.up, launch).normalized;
            spin = launch.magnitude / 0.014f;
            free = 0.035f;
            phase = PayingOut;
            route = -1;
            if (cord) cord.enabled = true;
            DrawPath();
        }

        private void Step(Vector3 hand, Vector3 finger)
        {
            Vector3 start = center;
            if (phase == Returning)
                velocity -= 0.047f * Vector3.ProjectOnPlane(velocity, (center - palm).normalized);
            velocity = velocity * 0.999f + Vector3.down * (9.81f * Dt);
            center += velocity * Dt;
            spin = Mathf.Max(0, spin * 0.99985f - 0.016f);
            float radius = Mathf.Lerp(0.012f, Bearing, free / Length);
            if (phase == PayingOut)
                free = Mathf.Min(Length, free + spin * radius * Dt);
            else if (phase == Returning)
                free = Mathf.Max(0.035f, free - spin * radius * Dt);

            bool wasMounted = mounted;
            if (phase == Sleeping && vr)
            {
                if (!hooked) TryHook(finger);
                if (hooked) Contact(start, hand, finger);
            }
            palm = hand;
            tip = finger;
            Constrain(radius);

            Vector3 move = center - start;
            float distance = move.magnitude;
            RaycastHit hit;
            if (distance > 0.00001f && Physics.SphereCast(start, Radius, move / distance,
                out hit, distance, 1 | (1 << 11), QueryTriggerInteraction.Ignore))
            {
                center = start + move.normalized * Mathf.Max(0, hit.distance - 0.0005f);
                spin *= 0.985f;
            }
            center.y = Mathf.Max(Radius, center.y);
            velocity = Vector3.ClampMagnitude((center - start) / Dt, 10f);
            if (!wasMounted && mounted)
                velocity = Vector3.ProjectOnPlane(velocity, axis);
            if (phase == PayingOut && free >= Length) phase = Sleeping;
            if (phase == Returning)
            {
                if (free < 0.075f && Vector3.Distance(center, palm) < 0.08f)
                {
                    ReadyInHand();
                    return;
                }
                if (spin < 22f) phase = PayingOut;
            }
            angle = (angle + handed * spin * Mathf.Rad2Deg * Dt) % 360f;
            DrawPath();
        }

        private void Constrain(float radius)
        {
            float reach = free;
            Vector3 anchor = palm;
            if (hooked && !mounted)
            {
                anchor = tip;
                reach -= Vector3.Distance(palm, tip);
                if (pinched) reach = Mathf.Min(reach, tail);
            }
            if (reach < 0.035f)
            {
                Unhook();
                anchor = palm;
                reach = free;
            }
            for (int pass = 0; pass < (mounted ? 4 : 1); pass++)
            {
                Vector3 delta = center - anchor;
                float stretch = delta.magnitude - reach;
                Vector3 gradient = delta.normalized;
                if (mounted)
                {
                    Vector3 leg = center - tip;
                    float factor = pinched ? 1f : 2f;
                    stretch += factor * leg.magnitude + (pinched ? tail : 0f);
                    gradient += factor * leg.normalized;
                }
                if (stretch <= 0.00001f) break;
                float coupling = phase == PayingOut ? radius * radius / InertiaPerMass : 0f;
                float impulse = stretch / Mathf.Max(0.5f, gradient.sqrMagnitude + coupling);
                center -= gradient * impulse;
                if (phase == PayingOut)
                {
                    free = Mathf.Min(Length, free + impulse * coupling);
                    spin += impulse * radius / (Dt * InertiaPerMass);
                }
                if (phase == Returning)
                    spin = Mathf.Max(0, spin - impulse * radius / (Dt * InertiaPerMass));
            }
            if (mounted && pinched)
                center = Vector3.MoveTowards(center, tip, Mathf.Max(0, Vector3.Distance(center, tip) - tail));
        }

        private Vector3 Nearest(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            return a + d * Mathf.Clamp01(-Vector3.Dot(a, d) / Mathf.Max(0.0000001f, d.sqrMagnitude));
        }

        private void TryHook(Vector3 finger)
        {
            if (Vector3.Distance(finger, center) < 0.055f || Vector3.Distance(finger, palm) < 0.045f) return;
            for (int i = 0; i < Segments; i++)
            {
                Vector3 before = Nearest(nodes[i] - tip, nodes[i + 1] - tip);
                Vector3 after = Nearest(nodes[i] - finger, nodes[i + 1] - finger);
                if (Nearest(before, after).sqrMagnitude > 0.018f * 0.018f) continue;
                hooked = true;
                return;
            }
        }

        private void Contact(Vector3 start, Vector3 hand, Vector3 finger)
        {
            Vector3 loop = finger - center;
            if ((!pinched && Mathf.Abs(Vector3.Dot(loop, axis)) > 0.075f) ||
                loop.magnitude < 0.024f || Vector3.Distance(hand, finger) > Length - 0.035f)
            {
                Unhook();
                return;
            }
            if (!mounted)
            {
                Vector3 a = Nearest(palm - start, tip - start);
                Vector3 b = Nearest(hand - center, loop);
                Vector3 closest = Nearest(a, b);
                float side = Vector3.Dot(closest, axis);
                float radial = (closest - side * axis).magnitude;
                if (radial > Radius || Mathf.Abs(side) > 0.02135f) return;
                float lip = HalfGap + 0.54f * (Radius - Pad);
                if (Mathf.Abs(side) > lip)
                {
                    center -= axis * Mathf.Sign(side) * (0.02135f - Mathf.Abs(side));
                    return;
                }
                float clearance = HalfGap + 0.54f * Mathf.Max(0, radial - Pad);
                center += axis * (side - Mathf.Clamp(side, -clearance, clearance));
                if (radial > Bearing + 0.001f) return;
                mounted = true;
                feed = 0;
                return;
            }

            Vector3 u = Vector3.ProjectOnPlane(hand - center, axis).normalized;
            Vector3 v = Vector3.ProjectOnPlane(loop, axis).normalized;
            float wrap = Mathf.PI - Mathf.Acos(Mathf.Clamp(Vector3.Dot(u, v), -1f, 1f));
            float direction = Vector3.Dot(Vector3.Cross(u, v), axis) * handed;
            if (!pinched || direction <= 0 || wrap < 0.35f || Mathf.Abs(Vector3.Dot(loop, axis)) > 0.04f)
            {
                feed = 0;
                return;
            }
            float inward = Vector3.Dot(tip - finger, v);
            feed = Mathf.Clamp(feed + inward, 0, Mathf.Max(0, tail - loop.magnitude));
            if (feed < 0.043f || wrap * Pad < 0.010f || spin < 145f) return;
            phase = Returning;
            Unhook();
        }

        private void DrawPath()
        {
            int next = mounted ? 3 : hooked ? 2 : 1;
            int count = Segments / next;
            float leg = Vector3.Distance(tip, center);
            float main = Vector3.Distance(palm, mounted ? center : tip);
            float spare = free - main - (mounted ? leg : 0) - (pinched ? tail : leg);
            if (next == 1) Span(0, Segments, palm, center, free, next != route);
            else
            {
                Span(0, count, palm, mounted ? center : tip, main, next != route);
                if (mounted) Span(count, count, center, tip, leg, next != route);
                Span(Segments - count, count, tip, center, pinched ? tail : leg + spare, next != route);
            }
            route = next;
        }

        private void Span(int first, int n, Vector3 a, Vector3 b, float length, bool reset)
        {
            int last = first + n;
            nodes[first] = a;
            nodes[last] = b;
            bool taut = length <= Vector3.Distance(a, b) + 0.002f;
            for (int j = first + 1; j < last; j++)
            {
                Vector3 p = nodes[j];
                if (taut || reset)
                {
                    nodes[j] = Vector3.Lerp(a, b, (float)(j - first) / n);
                    previous[j] = nodes[j];
                }
                else
                {
                    nodes[j] = p + (p - previous[j]) * 0.965f + Vector3.down * (9.81f * Dt * Dt);
                    previous[j] = p;
                }
            }
            if (taut) return;
            float rest = length / n;
            const float alpha = 0.000001f / (Dt * Dt);
            for (int j = first; j < last; j++) lambda[j] = 0;
            for (int pass = 0; pass < 4; pass++)
                for (int j = first; j < last; j++)
                {
                    Vector3 edge = nodes[j + 1] - nodes[j];
                    float w = (j == first || j + 1 == last) ? 1f : 2f;
                    float change = (rest - edge.magnitude - alpha * lambda[j]) / (w + alpha);
                    lambda[j] += change;
                    Vector3 correction = change * edge.normalized;
                    if (j > first) nodes[j] -= correction;
                    if (j + 1 < last) nodes[j + 1] += correction;
                }
        }
    }
}
