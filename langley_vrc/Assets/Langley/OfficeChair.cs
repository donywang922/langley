using UdonSharp;
using UnityEngine;

namespace Langley
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class OfficeChair : UdonSharpBehaviour
    {
        public Transform carriage, swivel;
        public Vector3 headrest;
        public Vector4 roomEdges;
        public Vector4[] obstacles;
        public ReflectionProbe room;
        public Material finish, fleece, solver;
        public CustomRenderTexture motion;

        private bool held, spin, dark;
        private float handYaw, spinOffset, wake, previousTurn;
        private Vector3 lastHand, previousSpeed;
        private Vector3 remaining;

        private void Start()
        {
            solver.SetVector("_Inertia", Vector4.zero);
            motion.Initialize();
            SetLighting();
            AlignGrip();
        }

        private void SetLighting()
        {
            dark = room.intensity < .01f;
            finish.SetFloat("_Light", dark ? .07f : 1);
            fleece.SetFloat("_Light", dark ? .07f : 1);
        }

        private void AlignGrip()
        {
            transform.SetPositionAndRotation(swivel.TransformPoint(headrest), swivel.rotation);
        }

        public override void OnPickup()
        {
            held = true;
            spin = false;
            lastHand = transform.position;
            handYaw = transform.eulerAngles.y;
            remaining = Vector3.zero;
            spinOffset = 0;
        }

        public override void OnPickupUseDown() { spin = true; }
        public override void OnPickupUseUp() { spin = false; }

        public override void OnDrop()
        {
            held = spin = false;
            AlignGrip();
        }

        // Rectangles are (min x, min z, max x, max z). Small steps keep
        // the disc centre outside each rectangle, even on a tracking jump.
        private Vector3 Constrain(Vector3 p, float radius)
        {
            p.x = Mathf.Clamp(p.x, roomEdges.x + radius, roomEdges.z - radius);
            p.z = Mathf.Clamp(p.z, roomEdges.y + radius, roomEdges.w - radius);
            for (int i = 0; i < obstacles.Length; ++i)
            {
                Vector4 b = obstacles[i];
                float x = p.x - Mathf.Clamp(p.x, b.x, b.z);
                float z = p.z - Mathf.Clamp(p.z, b.y, b.w);
                float d = x*x + z*z;
                if (d >= radius*radius || d < .000001f) continue;
                float push = radius / Mathf.Sqrt(d) - 1;
                p.x += x * push;
                p.z += z * push;
            }
            return p;
        }

        private void MoveChair(float dt)
        {
            Vector3 hand = transform.position;
            remaining += hand - lastHand;
            lastHand = hand;
            remaining.y = 0;
            float angle = transform.eulerAngles.y;
            spinOffset += Mathf.DeltaAngle(handYaw, angle);
            handYaw = angle;
            if (spin) spinOffset += 95 * dt;
            float turn = Mathf.Clamp(spinOffset, -230 * dt, 230 * dt);
            spinOffset -= turn;
            Vector3 move = Vector3.ClampMagnitude(remaining, 2.4f * dt);
            remaining -= move;
            if (move.sqrMagnitude < .000000001f && Mathf.Abs(turn) < .001f) return;

            Quaternion rotation = Quaternion.Euler(0, turn, 0) * swivel.rotation;
            Vector3 hem = rotation * new Vector3(0,0,.05f);
            Vector3 rear = rotation * new Vector3(0,0,.236f);
            Vector3 p = carriage.position + move;
            // The lower disc encloses the non-swivelling wheels and most of the
            // soft hem. The second disc sweeps with the upholstered backrest.
            for (int pass = 0; pass < 2; pass++)
            {
                p = Constrain(p + hem, .405f) - hem;
                p = Constrain(p + rear, .348f) - rear;
            }
            if ((Constrain(p + hem, .405f) - hem - p).sqrMagnitude > .0000001f ||
                (Constrain(p + rear, .348f) - rear - p).sqrMagnitude > .0000001f) return;
            carriage.position = p;
            swivel.rotation = rotation;
        }

        public override void PostLateUpdate()
        {
            if (dark != (room.intensity < .01f)) SetLighting();
            if (!held && wake <= 0) return;
            float dt = Mathf.Clamp(Time.deltaTime, .003f, .04f);
            Vector3 start = carriage.position;
            float yaw = swivel.eulerAngles.y;
            if (held) MoveChair(dt);

            Vector3 speed = (carriage.position - start) / dt;
            float turn = Mathf.DeltaAngle(yaw, swivel.eulerAngles.y) * Mathf.Deg2Rad / dt;
            Vector3 impulse = Quaternion.Inverse(swivel.rotation) * (previousSpeed - speed);
            float twist = previousTurn - turn;
            previousSpeed = speed;
            previousTurn = turn;
            if (speed.sqrMagnitude > .000001f || Mathf.Abs(turn) > .001f) wake = 2.4f;
            if (wake <= 0) return;
            wake -= dt;
            solver.SetVector("_Inertia", new Vector4(impulse.x, impulse.z, twist, wake > 0 ? dt : 0));
            motion.Update(1);
        }
    }
}
