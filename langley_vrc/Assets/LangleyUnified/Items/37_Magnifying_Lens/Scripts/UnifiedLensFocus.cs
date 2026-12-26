using UdonSharp;
using UnityEngine;
using VRC.Udon.Common.Enums;

namespace Langley.Unified
{
    /// <summary>
    /// Magnifying lens ceiling-lamp focal spot projector (raycast cannot be done in Animator).
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedLensFocus : UdonSharpBehaviour
    {
        public Transform spot;
        public Rigidbody body;
        private bool held;
        private bool queued;
        private float nextRay;

        private void Start()
        {
            if (!body) body = GetComponent<Rigidbody>();
            UpdateSpot();
            Schedule();
        }

        public override void OnPickup()
        {
            held = true;
            nextRay = 0f;
            Schedule();
        }

        public override void OnDrop()
        {
            held = false;
            Schedule();
        }

        private void Schedule()
        {
            if (queued || !spot) return;
            queued = true;
            if (held || (body && !body.isKinematic && !body.IsSleeping()))
                SendCustomEventDelayedFrames(nameof(_Step), 1, EventTiming.LateUpdate);
            else
                SendCustomEventDelayedSeconds(nameof(_Step), 0.35f);
        }

        public void _Step()
        {
            queued = false;
            if (!gameObject.activeInHierarchy || !spot) return;
            if (Time.time >= nextRay)
            {
                nextRay = Time.time + (held ? 0.033f : 0.35f);
                UpdateSpot();
            }
            Schedule();
        }

        private void UpdateSpot()
        {
            if (!spot) return;
            Vector3 center = transform.TransformPoint(new Vector3(-0.02917f, 0.04094f, -0.04851f));
            Vector3 normal = transform.TransformDirection(new Vector3(-0.2571f, 0.8561f, -0.4484f));
            Vector3 source = new Vector3(1.54f, 2.43f, 1.79f) - center;
            float dot = Mathf.Abs(Vector3.Dot(normal, source.normalized));
            int mask = (1 << 0) | (1 << 11) | (1 << 17);
            RaycastHit hit;
            if (dot > 0.32f
                && !Physics.Raycast(center, source.normalized, source.magnitude - 0.07f, mask, QueryTriggerInteraction.Ignore)
                && Physics.Raycast(center, -source.normalized, out hit, 0.6f, mask, QueryTriggerInteraction.Ignore))
            {
                spot.gameObject.SetActive(true);
                spot.SetPositionAndRotation(hit.point + hit.normal * 0.001f, Quaternion.LookRotation(-hit.normal));
                float size = 0.05f + 0.19f * Mathf.Abs(hit.distance - 0.14f);
                spot.localScale = new Vector3(size * dot, size, 1f);
            }
            else
            {
                spot.gameObject.SetActive(false);
            }
        }
    }
}
