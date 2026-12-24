using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common;

namespace Langley
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class YoYo : UdonSharpBehaviour
    {
        public VRC_Pickup grip;
        public MeshRenderer spool;
        public LineRenderer cord;
        public ReflectionProbe room;
        public Vector3 home;

        const float Dt = 1f / 120f, Length = .9f, Bearing = .00635f, Pad = .00942f;
        const float Radius = .0284f, HalfGap = .0022f, InertiaPerMass = .00037f;
        const int Segments = 12;
        const int Ready = 0, PayingOut = 1, Sleeping = 2, Returning = 3;

        private Material finish;
        private bool held, left, vr, hooked, mounted, pinched, night;
        private int phase;
        private Vector3 center, velocity, axis, palm, tip, swing, lastHand;
        private float free, spin, angle, tail, feed, timer, armAt, handed;
        private Vector3[] nodes = new Vector3[Segments+1];
        private Vector3[] previous = new Vector3[Segments+1];
        private float[] lambda = new float[Segments];
        private int route = -1;

        public void _Lighting()
        {
            bool dim = room.intensity < .01f;
            if (night != dim)
            {
                night = dim;
                finish.SetFloat("_Light", dim ? .07f : 1f);
                cord.startColor = cord.endColor = dim ? new Color(.27f,.32f,.04f) : new Color(.69f,1,.04f);
            }
        }

        void Start()
        {
            finish = spool.material;
            _Lighting();
        }

        public override void OnPickup()
        {
            held = true;
            left = grip.currentHand == VRC_Pickup.PickupHand.Left;
            vr = Networking.LocalPlayer.IsUserInVR();
            ReadyInHand();
        }

        public override void OnDrop()
        {
            held = false;
            ReadyInHand();
            transform.SetPositionAndRotation(home, Quaternion.identity);
        }

        private void ReadyInHand()
        {
            phase = Ready;
            Unhook();
            spin = angle = timer = free = 0;
            swing = Vector3.zero;
            armAt = Time.time + .28f;
            lastHand = transform.position;
            cord.enabled = false;
            spool.transform.localPosition = Vector3.zero;
            spool.transform.localRotation = Quaternion.identity;
            finish.SetFloat("_Free", 0);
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
            // An empty press is never latched for a future contact.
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
            if (vr)
            {
                var main = player.GetTrackingData(left ? VRCPlayerApi.TrackingDataType.LeftHand : VRCPlayerApi.TrackingDataType.RightHand);
                var other = player.GetTrackingData(left ? VRCPlayerApi.TrackingDataType.RightHand : VRCPlayerApi.TrackingDataType.LeftHand);
                hand = main.position + main.rotation * Vector3.forward * .045f;
                finger = other.position + other.rotation * Vector3.forward * .085f;
            }
            float elapsed = Time.deltaTime;
            if (elapsed <= 0) return;
            if (elapsed > .15f || (hand-lastHand).sqrMagnitude > .64f)
            {
                ReadyInHand();
                lastHand = hand;
                return;
            }
            Vector3 motion = (hand-lastHand) / elapsed;
            lastHand = hand;
            if (phase == Ready)
            {
                spool.transform.position = hand;
                if (Time.time < armAt) return;
                // Release at the end of a flick, keeping its peak direction.
                if (motion.sqrMagnitude > swing.sqrMagnitude) swing = Vector3.ClampMagnitude(motion, 7);
                if (swing.magnitude < 1.45f || Vector3.Dot(motion,swing) > .78f*swing.sqrMagnitude)
                {
                    swing *= Mathf.Exp(-3*elapsed);
                    return;
                }
                Vector3 gaze = player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).rotation * Vector3.forward;
                Throw(hand, finger, gaze, swing);
            }
            timer = Mathf.Min(timer + elapsed, 6*Dt);
            while (timer >= Dt)
            {
                float fraction = Dt / timer;
                Step(Vector3.Lerp(palm, hand, fraction), Vector3.Lerp(tip, finger, fraction));
                if (phase == Ready) return;
                timer -= Dt;
            }
            spool.transform.SetPositionAndRotation(center, Quaternion.AngleAxis(angle,axis) * Quaternion.FromToRotation(Vector3.up,axis));
            finish.SetFloat("_Free", free / Length);
            cord.SetPositions(nodes);
        }

        private void Throw(Vector3 hand, Vector3 finger, Vector3 gaze, Vector3 launch)
        {
            palm = center = hand;
            tip = finger;
            velocity = launch;
            handed = left ? -1 : 1;
            axis = Vector3.ProjectOnPlane(gaze, Vector3.up).normalized;
            if (axis.sqrMagnitude < .5f) axis = Vector3.forward;
            if (Mathf.Abs(Vector3.Dot(axis,launch.normalized)) > .5f)
                axis = Vector3.Cross(Vector3.up,launch).normalized;
            // Wrist flick supplies initial angular momentum. String tension
            // then transfers translational energy into rotation.
            spin = launch.magnitude / .014f;
            free = .035f;
            phase = PayingOut;
            route = -1;
            cord.enabled = true;
            DrawPath();
        }

        private void Step(Vector3 hand, Vector3 finger)
        {
            Vector3 start = center;
            // Once the pads grip, lateral slip against the growing coil
            // damps the orbit. A free bearing must leave the swing alone.
            if (phase == Returning)
                velocity -= .047f * Vector3.ProjectOnPlane(velocity,(center-palm).normalized);
            velocity = velocity * .999f + Vector3.down * (9.81f*Dt);
            center += velocity * Dt;
            spin = Mathf.Max(0, spin * .99985f - .016f);
            float radius = Mathf.Lerp(.012f, Bearing, free / Length);
            if (phase == PayingOut)
                free = Mathf.Min(Length, free + spin*radius*Dt);
            else if (phase == Returning)
                free = Mathf.Max(.035f, free - spin*radius*Dt);

            bool wasMounted = mounted;
            if (phase == Sleeping && vr)
            {
                if (!hooked) TryHook(finger);
                if (hooked) Contact(start, hand, finger);
            }
            palm = hand;
            tip = finger;
            Constrain(radius);

            // Sweep the ball against room colliders, ignoring players and pickups.
            Vector3 move = center-start;
            float distance = move.magnitude;
            RaycastHit hit;
            if (distance > .00001f && Physics.SphereCast(start, Radius, move/distance,
                out hit, distance, 1 | (1 << 11), QueryTriggerInteraction.Ignore))
            {
                center = start + move.normalized * Mathf.Max(0, hit.distance-.0005f);
                spin *= .985f;
            }
            center.y = Mathf.Max(Radius, center.y);
            velocity = Vector3.ClampMagnitude((center-start)/Dt, 10);
            if (!wasMounted && mounted)
                velocity = Vector3.ProjectOnPlane(velocity,axis);
            if (phase == PayingOut && free >= Length) phase = Sleeping;
            if (phase == Returning)
            {
                if (free < .075f && Vector3.Distance(center,palm) < .08f)
                {
                    ReadyInHand();
                    return;
                }
                if (spin < 22) phase = PayingOut;
            }
            angle = (angle + handed * spin * Mathf.Rad2Deg * Dt) % 360;
            DrawPath();
        }

        // The main load travels through massless taut spans. Project the
        // endpoint constraint before solving slack, so the entire chain
        // cannot stretch under a fast tug. I/m converts impulse to spin.
        private void Constrain(float radius)
        {
            float reach = free;
            Vector3 anchor = palm;
            if (hooked && !mounted)
            {
                anchor = tip;
                reach -= Vector3.Distance(palm,tip);
                if (pinched) reach = Mathf.Min(reach,tail);
            }
            if (reach < .035f)
            {
                Unhook();
                anchor = palm;
                reach = free;
            }
            for (int pass=0; pass < (mounted ? 4 : 1); pass++)
            {
                Vector3 delta = center-anchor;
                float stretch = delta.magnitude-reach;
                Vector3 gradient = delta.normalized;
                if (mounted)
                {
                    // The extra pass over the bearing has two legs to the
                    // hook. Only the outer one slides when the loop is held.
                    Vector3 leg = center-tip;
                    float factor = pinched ? 1 : 2;
                    stretch += factor*leg.magnitude + (pinched ? tail : 0);
                    gradient += factor*leg.normalized;
                }
                if (stretch <= .00001f) break;
                float coupling = phase == PayingOut ? radius*radius/InertiaPerMass : 0;
                float impulse = stretch / Mathf.Max(.5f, gradient.sqrMagnitude + coupling);
                center -= gradient * impulse;
                if (phase == PayingOut)
                {
                    free = Mathf.Min(Length, free + impulse*coupling);
                    spin += impulse * radius / (Dt*InertiaPerMass);
                }
                if (phase == Returning)
                    spin = Mathf.Max(0, spin - impulse * radius / (Dt*InertiaPerMass));
            }
            if (mounted && pinched)
                center = Vector3.MoveTowards(center,tip,Mathf.Max(0,Vector3.Distance(center,tip)-tail));
        }

        private Vector3 Nearest(Vector3 a, Vector3 b)
        {
            Vector3 d = b-a;
            return a + d*Mathf.Clamp01(-Vector3.Dot(a,d)/Mathf.Max(.0000001f,d.sqrMagnitude));
        }

        private void TryHook(Vector3 finger)
        {
            if (Vector3.Distance(finger,center)<.055f || Vector3.Distance(finger,palm)<.045f) return;
            for (int i=0; i<Segments; i++)
            {
                Vector3 before = Nearest(nodes[i]-tip,nodes[i+1]-tip);
                Vector3 after = Nearest(nodes[i]-finger,nodes[i+1]-finger);
                if (Nearest(before,after).sqrMagnitude > .018f*.018f) continue;
                hooked = true;
                return;
            }
        }

        private void Contact(Vector3 start, Vector3 hand, Vector3 finger)
        {
            Vector3 loop = finger-center;
            if ((!pinched && Mathf.Abs(Vector3.Dot(loop,axis)) > .075f) ||
                loop.magnitude < .024f || Vector3.Distance(hand,finger) > Length-.035f)
            {
                Unhook();
                return;
            }
            if (!mounted)
            {
                // Sweep the *other* strand across the moving axle. Never
                // count the permanently attached end as a second strand.
                Vector3 a = Nearest(palm-start,tip-start);
                Vector3 b = Nearest(hand-center,loop);
                Vector3 closest = Nearest(a,b);
                float side = Vector3.Dot(closest,axis);
                float radial = (closest-side*axis).magnitude;
                if (radial > Radius || Mathf.Abs(side) > .02135f) return;
                // Opposing bevels guide near misses. A strand hitting
                // either outside face cannot pass through to the bearing.
                float lip = HalfGap + .54f*(Radius-Pad);
                if (Mathf.Abs(side) > lip)
                {
                    center -= axis * Mathf.Sign(side) * (.02135f-Mathf.Abs(side));
                    return;
                }
                // A fast strand can cross the entire bevel in one step.
                // Resolve the guide at closest approach, before testing
                // bearing contact, without turning the correction into a kick.
                float clearance = HalfGap + .54f*Mathf.Max(0,radial-Pad);
                center += axis * (side - Mathf.Clamp(side,-clearance,clearance));
                if (radial > Bearing+.001f) return;
                mounted = true;
                feed = 0;
                return;
            }

            Vector3 u = Vector3.ProjectOnPlane(hand-center,axis).normalized;
            Vector3 v = Vector3.ProjectOnPlane(loop,axis).normalized;
            float wrap = Mathf.PI - Mathf.Acos(Mathf.Clamp(Vector3.Dot(u,v),-1,1));
            float direction = Vector3.Dot(Vector3.Cross(u,v),axis) * handed;
            if (!pinched || direction <= 0 || wrap < .35f || Mathf.Abs(Vector3.Dot(loop,axis)) > .04f)
            {
                feed = 0;
                return;
            }
            // Count new slack on the pinched leg only, never a tug on
            // the main strand or a repeated oscillation of the same slack.
            float inward = Vector3.Dot(tip-finger,v);
            feed = Mathf.Clamp(feed+inward, 0, Mathf.Max(0,tail-loop.magnitude));
            if (feed < .043f || wrap*Pad < .010f || spin < 145) return;
            phase = Returning;
            Unhook();
        }

        // Hand -> [bearing ->] [index ->] axle. Distribute slack only on
        // spans that can slide. Taut spans need no iterative node solver.
        private void DrawPath()
        {
            int next = mounted ? 3 : hooked ? 2 : 1;
            int count = Segments/next;
            float leg = Vector3.Distance(tip,center);
            float main = Vector3.Distance(palm,mounted ? center : tip);
            float spare = free-main-(mounted ? leg : 0)-(pinched ? tail : leg);
            if (next == 1) Span(0,Segments,palm,center,free,next!=route);
            else
            {
                Span(0,count,palm,mounted ? center : tip,main,next!=route);
                if (mounted) Span(count,count,center,tip,leg,next!=route);
                Span(Segments-count,count,tip,center,pinched ? tail : leg+spare,next!=route);
            }
            route = next;
        }

        private void Span(int first,int n,Vector3 a,Vector3 b,float length,bool reset)
        {
            int last = first+n;
            nodes[first] = a;
            nodes[last] = b;
            bool taut = length <= Vector3.Distance(a,b)+.002f;
            for (int j=first+1; j<last; j++)
            {
                Vector3 p = nodes[j];
                if (taut || reset)
                {
                    nodes[j] = Vector3.Lerp(a,b,(float)(j-first)/n);
                    previous[j] = nodes[j];
                }
                else
                {
                    nodes[j] = p+(p-previous[j])*.965f+Vector3.down*(9.81f*Dt*Dt);
                    previous[j] = p;
                }
            }
            if (taut) return;
            // XPBD distance constraints, compliance scaled by dt squared.
            float rest = length/n;
            const float alpha = .000001f/(Dt*Dt);
            for (int j=first; j<last; j++) lambda[j]=0;
            for (int pass=0; pass<4; pass++)
            for (int j=first; j<last; j++)
            {
                Vector3 edge = nodes[j+1]-nodes[j];
                float w = (j==first || j+1==last) ? 1 : 2;
                float change = (rest-edge.magnitude-alpha*lambda[j])/(w+alpha);
                lambda[j] += change;
                Vector3 correction = change*edge.normalized;
                if (j>first) nodes[j] -= correction;
                if (j+1<last) nodes[j+1] += correction;
            }
        }
    }
}
