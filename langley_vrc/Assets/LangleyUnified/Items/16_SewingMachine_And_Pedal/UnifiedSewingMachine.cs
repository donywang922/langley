using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace Langley.Unified
{
    /// <summary>
    /// Controls the Brother HC3010 sewing machine: power switch, LCD, motor SFX, needle bar,
    /// VR/Desktop avatar foot-step detection on Pedal, AND direct click-toggle from UnifiedSewingPedal!
    /// Zero idle overhead when powered off and pedal released.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedSewingMachine : UdonSharpBehaviour
    {
        public Animator animator;
        public Animator pedalAnimator;
        public Transform pedal;
        public Renderer screen;
        public AudioSource speaker;
        public AudioSource motor;
        public AudioClip onClip, offClip, stopClip;

        private bool queued;
        private bool power;
        private bool running;
        private bool lastPushed;
        private bool clickPushed;
        private float startTime;
        private Material panel;

        private void SetScreenLit(bool on)
        {
            if (!panel) return;
            if (panel.HasProperty("_EmissionColor"))
                panel.SetColor("_EmissionColor", on ? new Color(1.35f, 1.85f, 2.15f, 1f) : Color.black);
            if (panel.HasProperty("_On"))
                panel.SetFloat("_On", on ? 1f : 0f);
        }

        private void Start()
        {
            if (screen) panel = screen.material;
            SetScreenLit(false);
        }

        private void Queue()
        {
            if (queued) return;
            queued = true;
            SendCustomEventDelayedFrames(nameof(_Advance), 1);
        }

        public override void Interact()
        {
            power = !power;
            startTime = Time.time;
            SetScreenLit(power);
            if (speaker)
            {
                speaker.Stop();
                speaker.clip = power ? onClip : offClip;
                speaker.Play();
            }
            if (animator)
            {
                animator.SetBool("Power", power);
                if (!power) animator.SetBool("Running", false);
            }
            if (!power)
            {
                if (running)
                {
                    running = false;
                    if (motor) motor.Stop();
                    if (speaker && stopClip) speaker.PlayOneShot(stopClip);
                }
                clickPushed = false;
                if (lastPushed)
                {
                    lastPushed = false;
                    if (pedalAnimator) pedalAnimator.SetBool("Pushed", false);
                }
            }
            else
            {
                Queue();
            }
        }

        /// <summary>Called when user clicks/interacts with the floor sewing pedal.</summary>
        public void TogglePedal()
        {
            clickPushed = !clickPushed;
            if (!power)
            {
                // Still animate the physical pedal visually even if sewing machine power is off
                lastPushed = clickPushed;
                if (pedalAnimator) pedalAnimator.SetBool("Pushed", clickPushed);
                return;
            }
            ApplyPedalState(clickPushed);
            Queue();
        }

        private bool Step(Vector3 world)
        {
            if (!pedal) return false;
            Vector3 p = pedal.InverseTransformPoint(world);
            return Mathf.Abs(p.x) < 0.072f && Mathf.Abs(p.z) < 0.12f && p.y < 0.095f && p.y > -0.025f;
        }

        private void ApplyPedalState(bool pushed)
        {
            if (lastPushed != pushed)
            {
                lastPushed = pushed;
                if (pedalAnimator) pedalAnimator.SetBool("Pushed", pushed);
            }
            float waitLen = onClip ? onClip.length : 0.5f;
            bool ready = (Time.time - startTime) > waitLen;
            bool nowRunning = power && pushed && ready;
            if (running != nowRunning)
            {
                running = nowRunning;
                if (animator) animator.SetBool("Running", running);
                if (running)
                {
                    if (motor) motor.Play();
                }
                else
                {
                    if (motor) motor.Stop();
                    if (speaker && stopClip) speaker.PlayOneShot(stopClip);
                }
            }
        }

        public void _Advance()
        {
            queued = false;
            if (!power) return;

            bool footPushed = false;
            var player = Networking.LocalPlayer;
            if (pedal && Utilities.IsValid(player) && (player.GetPosition() - pedal.position).sqrMagnitude < 4f)
            {
                footPushed = Step(player.GetBonePosition(HumanBodyBones.LeftFoot)) ||
                             Step(player.GetBonePosition(HumanBodyBones.RightFoot)) ||
                             Step(player.GetPosition());
            }

            ApplyPedalState(clickPushed || footPushed);
            if (power) Queue();
        }
    }
}
