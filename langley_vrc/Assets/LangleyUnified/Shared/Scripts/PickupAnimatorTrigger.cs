using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace Langley.Unified
{
    /// <summary>
    /// Item-scoped grab & trigger controller (0 Update loops).
    /// Drives a native Animator bool parameter and optional AudioSource one-shots.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PickupAnimatorTrigger : UdonSharpBehaviour
    {
        public Animator animator;
        public string boolParam = "Active";
        public bool toggleMode;
        public AudioSource audioSource;
        public AudioClip downClip;
        public AudioClip upClip;
        public bool returnHomeOnDrop;
        public Rigidbody body;
        public Langley.FlexLead flexLead;

        private Vector3 homePos;
        private Quaternion homeRot;
        private bool active;

        private void Start()
        {
            homePos = transform.position;
            homeRot = transform.rotation;
        }

        public override void OnPickup()
        {
            if (flexLead) flexLead.Begin();
        }

        private void PlayClip(AudioClip clip)
        {
            if (audioSource && clip) audioSource.PlayOneShot(clip);
        }

        private void SetState(bool next)
        {
            if (active == next) return;
            active = next;
            if (animator && !string.IsNullOrEmpty(boolParam))
                animator.SetBool(boolParam, active);
            PlayClip(active ? downClip : upClip);
        }

        public override void OnPickupUseDown()
        {
            if (toggleMode) SetState(!active);
            else SetState(true);
        }

        public override void OnPickupUseUp()
        {
            if (!toggleMode) SetState(false);
        }

        public override void Interact()
        {
            SetState(!active);
        }

        public override void OnDrop()
        {
            if (flexLead) flexLead.End();
            if (!toggleMode && active) SetState(false);
            if (returnHomeOnDrop)
            {
                if (body)
                {
                    if (!body.isKinematic)
                    {
                        body.velocity = Vector3.zero;
                        body.angularVelocity = Vector3.zero;
                    }
                    body.isKinematic = true;
                    body.useGravity = false;
                }
                transform.SetPositionAndRotation(homePos, homeRot);
            }
        }
    }
}
