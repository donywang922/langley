using UnityEngine;
using UdonSharp;

namespace Langley
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PhoneStand : UdonSharpBehaviour
    {
        public Transform swivel, lower, upper, head;
        public Vector3 gripOffset;

        private bool dragging;
        private Vector3 first, second;
        private float a, b, restA, restB;

        void Start()
        {
            first = upper.position - lower.position;
            second = head.position - upper.position;
            a = first.magnitude;
            b = second.magnitude;
            restA = Mathf.Atan2(first.y, -first.z) * Mathf.Rad2Deg;
            restB = Mathf.Atan2(second.y, -second.z) * Mathf.Rad2Deg;
        }

        public override void OnPickup() { dragging = true; }

        public override void OnDrop()
        {
            dragging = false;
            transform.SetPositionAndRotation(head.position + head.rotation * gripOffset, head.rotation);
        }

        public override void PostLateUpdate()
        {
            if (!dragging) return;

            // The pickup follows the hand freely. Solve only the visible linkage.
            Vector3 goal = transform.position - swivel.position;
            float yaw = Mathf.Atan2(-goal.x, -goal.z) - Mathf.Atan2(-gripOffset.x, -gripOffset.z + .4119f);
            Quaternion turn = Quaternion.Euler(0, Mathf.Clamp(yaw * Mathf.Rad2Deg, -78f, 19f), 0);
            Vector3 target = Quaternion.Inverse(turn) * goal - gripOffset;
            float reach = Mathf.Max(.15f, -target.z);
            float height = Mathf.Max(-.018f, target.y);
            float d = Mathf.Clamp(Mathf.Sqrt(reach * reach + height * height), .2f, a + b - .002f);
            float direction = Mathf.Atan2(height, reach);
            float bend = Mathf.Acos(Mathf.Clamp((d*d + a*a - b*b) / (2f*d*a), -1f, 1f));
            float elbow = Mathf.Acos(Mathf.Clamp((d*d - a*a - b*b) / (2f*a*b), -1f, 1f));
            float pitch = Mathf.Clamp((direction + bend) * Mathf.Rad2Deg, 18f, 96f);
            float forearm = Mathf.Clamp(pitch - elbow * Mathf.Rad2Deg, -73f, 42f);

            swivel.rotation = turn;
            lower.rotation = turn * Quaternion.Euler(pitch - restA, 0, 0);
            upper.SetPositionAndRotation(lower.position + lower.rotation * first,
                turn * Quaternion.Euler(forearm - restB, 0, 0));
            head.SetPositionAndRotation(upper.position + upper.rotation * second, turn);
        }
    }
}
