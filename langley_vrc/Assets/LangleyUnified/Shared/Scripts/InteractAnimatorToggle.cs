using UdonSharp;
using UnityEngine;

namespace Langley.Unified
{
    /// <summary>
    /// Item-scoped stationary toggle controller (0 Update loops).
    /// Drives native Animator, AudioSource one-shot/loop, child GameObjects/Behaviours, and optional emission.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class InteractAnimatorToggle : UdonSharpBehaviour
    {
        public Animator animator;
        public string boolParam = "Active";
        public AudioSource sfxSource;
        public AudioClip onClip;
        public AudioClip offClip;
        public AudioSource loopSource;
        public GameObject[] toggleObjects;
        public Behaviour[] toggleBehaviours;
        public Renderer emissionTarget;
        public string emissionProp = "_EmissionColor";
        public Color onEmission = Color.white;
        public Color offEmission = Color.black;
        public bool startActive;

        private bool active;
        private MaterialPropertyBlock mpb;

        private void Start()
        {
            active = startActive;
            ApplyState(false);
        }

        public override void Interact()
        {
            active = !active;
            ApplyState(true);
        }

        private void ApplyState(bool playAudio)
        {
            if (animator && !string.IsNullOrEmpty(boolParam))
                animator.SetBool(boolParam, active);

            if (playAudio && sfxSource)
            {
                AudioClip clip = active ? onClip : offClip;
                if (clip) sfxSource.PlayOneShot(clip);
            }

            if (loopSource)
            {
                if (active)
                {
                    if (!loopSource.isPlaying) loopSource.Play();
                }
                else
                {
                    if (loopSource.isPlaying) loopSource.Stop();
                }
            }

            if (toggleObjects != null)
            {
                for (int i = 0; i < toggleObjects.Length; i++)
                {
                    if (toggleObjects[i]) toggleObjects[i].SetActive(active);
                }
            }

            if (toggleBehaviours != null)
            {
                for (int i = 0; i < toggleBehaviours.Length; i++)
                {
                    if (toggleBehaviours[i]) toggleBehaviours[i].enabled = active;
                }
            }

            if (emissionTarget && !string.IsNullOrEmpty(emissionProp))
            {
                if (mpb == null) mpb = new MaterialPropertyBlock();
                emissionTarget.GetPropertyBlock(mpb);
                mpb.SetColor(emissionProp, active ? onEmission : offEmission);
                emissionTarget.SetPropertyBlock(mpb);
            }
        }
    }
}
