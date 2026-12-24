using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace Langley
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class Prism : UdonSharpBehaviour
    {
        public ReflectionProbe room;
        public Renderer glass, projection;
        public Vector3 lamp;
        public Rigidbody body;
        public VRC_Pickup grip;

        private Material surface, beams;
        private Vector3 home;
        private Quaternion rotation;
        private float nextCheck, target, power = 1;

        private bool dark;
        public void _Lighting(){dark=room && room.intensity<.01f;}
        void Start()
        {
            _Lighting();
            home = transform.position;
            rotation = transform.rotation;
            surface = glass.material;
            beams = projection.material;
        }

        void LateUpdate()
        {
            if (!grip.IsHeld && transform.position.y < -.3f)
            {
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                transform.SetPositionAndRotation(home, rotation);
            }
            if (dark)
            {
                if (power != 0) ApplyLight(0);
                nextCheck = 0;
                return;
            }
            if (Time.time >= nextCheck)
            {
                Vector3 toLamp = lamp - transform.position;
                target = Physics.Raycast(transform.position, toLamp.normalized, toLamp.magnitude,
                    (1 << 0) | (1 << 11), QueryTriggerInteraction.Ignore) ? 0 : 1;
                nextCheck = Time.time + (grip.IsHeld || !body.IsSleeping() ? .033f : .4f);
            }
            if (target != power) ApplyLight(Mathf.MoveTowards(power, target, Time.deltaTime * 9));
        }

        private void ApplyLight(float amount)
        {
            power = amount;
            projection.gameObject.SetActive(power > 0);
            surface.SetFloat("_Light",power);
            beams.SetFloat("_Light",power);
        }
    }
}
