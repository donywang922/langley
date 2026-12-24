using UnityEngine;
using UdonSharp;
using VRC.SDKBase;

namespace Langley
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class Equipment : UdonSharpBehaviour
    {
        public int mode;
        public FlexLead keyboardLead, mouseLead;
        public Animator animator, pedalAnimator;
        public Transform part, other, pedal;
        public GameObject folded, unfolded;
        public Camera scanner;
        public Renderer screen;
        public AudioSource speaker, motor;
        public AudioClip onClip, offClip, stopClip;

        private bool queued, power, running, lastPushed;
        private int toggleGen;
        private float start;
        private Material panel;

        private void Queue()
        {
            if (queued) return;
            queued = true;
            SendCustomEventDelayedFrames(nameof(_Advance), 1);
        }

        private void Start()
        {
            if (screen) panel = screen.material;
            if (mode == 2 && panel) panel.SetFloat("_On", 0);
        }

        public override void Interact()
        {
            power = !power;
            start = Time.time;
            if (mode == 0)
            {
                toggleGen++;
                if (animator) animator.SetBool("Open", power);
                if (keyboardLead) keyboardLead.Begin();
                if (mouseLead) mouseLead.Begin();
                SendCustomEventDelayedSeconds(nameof(_SwapDisplay), power ? .45f : .29f);
                SendCustomEventDelayedSeconds(nameof(_StopLeads), .78f);
                return;
            }
            if (mode == 1)
            {
                scanner.enabled = power;
                if (animator) animator.SetBool("Open", power);
                return;
            }
            if (mode == 2)
            {
                if (panel) panel.SetFloat("_On", power ? 1 : 0);
                speaker.Stop();
                speaker.clip = power ? onClip : offClip;
                speaker.Play();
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
                        motor.Stop();
                        speaker.PlayOneShot(stopClip);
                    }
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
        }

        public void _SwapDisplay()
        {
            if (mode != 0) return;
            if (folded) folded.SetActive(!power);
            if (unfolded) unfolded.SetActive(power);
        }

        public void _StopLeads()
        {
            if (mode != 0) return;
            if (Time.time - start < .75f) return;
            if (keyboardLead) keyboardLead.End();
            if (mouseLead) mouseLead.End();
        }

        private bool Step(Vector3 world)
        {
            Vector3 p = pedal.InverseTransformPoint(world);
            return Mathf.Abs(p.x) < .072f && Mathf.Abs(p.z) < .12f && p.y < .095f && p.y > -.025f;
        }

        public void _Advance()
        {
            queued = false;
            if (mode != 2 || !power) return;
            bool ready = Time.time - start > onClip.length;
            bool pushed = false;
            var player = Networking.LocalPlayer;
            if (Utilities.IsValid(player) && (player.GetPosition() - pedal.position).sqrMagnitude < 4)
            {
                pushed = Step(player.GetBonePosition(HumanBodyBones.LeftFoot)) ||
                         Step(player.GetBonePosition(HumanBodyBones.RightFoot)) ||
                         Step(player.GetPosition());
            }
            if (lastPushed != pushed)
            {
                lastPushed = pushed;
                if (pedalAnimator) pedalAnimator.SetBool("Pushed", pushed);
            }
            bool nowRunning = pushed && ready;
            if (running != nowRunning)
            {
                running = nowRunning;
                if (animator) animator.SetBool("Running", running);
                if (running) motor.Play();
                else { motor.Stop(); speaker.PlayOneShot(stopClip); }
            }
            if (power) Queue();
        }
    }
}
