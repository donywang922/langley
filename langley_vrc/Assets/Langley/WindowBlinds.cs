using UdonSharp;
using UnityEngine;
using UnityEngine.Animations;

namespace Langley
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class WindowBlinds : UdonSharpBehaviour
    {
        public Renderer blades;
        public Material moving;
        public Material day, night;
        public Vector3 rest;
        [HideInInspector] public float height;
        public AudioSource clatter;
        public AudioClip[] up, down;
        public Animator blindAnimator;
        public PositionConstraint restConstraint;
        public Transform restAnchor;

        // Travel leaves 30 horizontal slats at 4.6 mm spacing below the pelmet.
        private const float Travel = 1.041f;
        private float lastY, soundAnchor, nextSound;
        private bool held;
        private int direction;

        private void Start()
        {
            moving.SetFloat("_Lift", 0);
            if (blindAnimator) blindAnimator.SetFloat("Lift", 0);
            _Lighting();
            if (restConstraint) restConstraint.constraintActive = true;
        }

        private void Align()
        {
            if (restConstraint) restConstraint.constraintActive = true;
            if (restAnchor) transform.SetPositionAndRotation(restAnchor.position, Quaternion.identity);
            else transform.SetPositionAndRotation(rest + Vector3.up * height, Quaternion.identity);
        }

        public override void OnPickup()
        {
            held = true;
            if (restConstraint) restConstraint.constraintActive = false;
            lastY = transform.position.y;
            soundAnchor = height;
            direction = 0;
        }

        public override void OnDrop()
        {
            held = false;
            Align();
        }

        private void Sound()
        {
            float delta = height - soundAnchor;
            if (Mathf.Abs(delta) < .018f) return;
            int sign = delta > 0 ? 1 : -1;
            soundAnchor = height;
            if (sign == direction && Time.time < nextSound) return;
            direction = sign;
            AudioClip[] clips = sign > 0 ? up : down;
            clatter.clip = clips[Random.Range(0, clips.Length)];
            clatter.Play();
            nextSound = Time.time + clatter.clip.length * .85f;
        }

        public override void PostLateUpdate()
        {
            if (held)
            {
                float y = transform.position.y;
                float target = Mathf.Clamp(height + (y - lastY), 0, Travel);
                lastY = y;
                if (target != height)
                {
                    height = target;
                    moving.SetFloat("_Lift", height);
                    if (blindAnimator) blindAnimator.SetFloat("Lift", height / Travel);
                    _Lighting();
                    Sound();
                }
            }
        }

        public void _Lighting()
        {
            // The room switch replaces shared materials. Preserve its current choice
            // and reuse both baked atlases on the moving slats without a second mesh.
            if (height == 0)
            {
                if (blades.gameObject.layer == 23) blades.gameObject.layer = 0;
                if (blades.sharedMaterial == moving)
                {
                    blades.sharedMaterial = moving.GetFloat("_Dark") > .5f ? night : day;
                }
                return;
            }
            if (blades.sharedMaterial != moving)
            {
                moving.SetFloat("_Dark", blades.sharedMaterial == night ? 1 : 0);
                // Only the lifted slats need the depth camera. The resting position is baked.
                blades.gameObject.layer = 23;
                blades.sharedMaterial = moving;
            }
        }
    }
}
