using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common;

namespace Langley
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class WallMirror : UdonSharpBehaviour
    {
        public Renderer reflection, ripple, button;
        public Texture2D offIcon, onIcon;
        public Transform wall;
        public ReflectionProbe room;
        public Vector2 size;
        public Vector4 bedZone; // min Z, max Z, min Y, max Y
        public float holdSeconds = 1f, pushDistance = .03f;
        private bool grabLeft, grabRight, useLeft, useRight;
        private int hand; // 0 idle, 1 left, 2 right
        private bool armed, releasedRequired, visible, sweeping;
        private float started, armedDepth, sweepEnd;
        private Vector3 palm, contact;
        private Material water, glass, ink;
        private bool dark;
        private int digits, straight;

        public void _Lighting()
        {
            bool night = room.intensity < .01f;
            if (night != dark)
            {
                dark = night;
                ink.SetFloat("_Intensity", dark ? .03f : .55f);
            }
        }

        void Start()
        {
            water = ripple.material;
            glass = reflection.material;
            ink = button.material;
            _Lighting();
            UpdateButton();
        }

        private void UpdateButton()
        {
            ink.mainTexture = visible ? onIcon : offIcon;
            InteractionText = visible ? "关闭镜子" : "打开镜子";
        }

        public override void Interact()
        {
            if (!sweeping) Toggle(transform.position);
        }

        private void Toggle(Vector3 origin)
        {
            ResetTouch();
            releasedRequired = true;
            visible = !visible;
            UpdateButton();
            sweeping = true;
            started = Time.time;
            Vector3 delta = origin - wall.position;
            sweepEnd = new Vector2(size.x * .5f + Mathf.Abs(delta.z), size.y * .5f + Mathf.Abs(delta.y)).magnitude + .12f;
            glass.SetVector("_Origin", new Vector4(origin.z, origin.y, visible ? 1 : -1, 0));
            glass.SetFloat("_Radius", 0);
            reflection.gameObject.SetActive(true);
        }

        public override void InputGrab(bool value, UdonInputEventArgs args)
        {
            if (args.handType == HandType.LEFT) grabLeft = value;
            else grabRight = value;
        }

        public override void InputUse(bool value, UdonInputEventArgs args)
        {
            if (args.handType == HandType.LEFT) useLeft = value;
            else useRight = value;
        }

        private void Finger(VRCPlayerApi player, Vector3 wrist, HumanBodyBones first, HumanBodyBones last)
        {
            Vector3 basePoint = player.GetBonePosition(first);
            Vector3 tip = player.GetBonePosition(last);
            if (basePoint == Vector3.zero || tip == Vector3.zero ||
                (tip - basePoint).sqrMagnitude < .000001f) return;
            digits++;
            palm += basePoint;
            if (Vector3.Dot((basePoint - wrist).normalized, (tip - basePoint).normalized) > .45f)
                straight++;
        }

        private bool ReadHand(VRCPlayerApi player, bool left)
        {
            if (left ? grabLeft || useLeft : grabRight || useRight) return false;
            palm = player.GetTrackingData(left ? VRCPlayerApi.TrackingDataType.LeftHand :
                                               VRCPlayerApi.TrackingDataType.RightHand).position;
            if (Mathf.Abs(palm.x - wall.position.x) > .35f ||
                Utilities.IsValid(player.GetPickupInHand(left ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right)))
                return false;

            // Where finger bones are missing, use the empty, released controller.
            Vector3 wrist = player.GetBonePosition(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (wrist != Vector3.zero && (wrist - palm).sqrMagnitude < .09f)
            {
                Vector3 tracking = palm;
                digits = straight = 0;
                palm = Vector3.zero;
                Finger(player, wrist, left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal,
                                      left ? HumanBodyBones.LeftIndexDistal : HumanBodyBones.RightIndexDistal);
                Finger(player, wrist, left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal,
                                      left ? HumanBodyBones.LeftMiddleDistal : HumanBodyBones.RightMiddleDistal);
                Finger(player, wrist, left ? HumanBodyBones.LeftRingProximal : HumanBodyBones.RightRingProximal,
                                      left ? HumanBodyBones.LeftRingDistal : HumanBodyBones.RightRingDistal);
                Finger(player, wrist, left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal,
                                      left ? HumanBodyBones.LeftLittleDistal : HumanBodyBones.RightLittleDistal);
                if (straight < Mathf.Min(digits, 3)) return false;
                palm = digits == 0 ? tracking : Vector3.Lerp(wrist, palm / digits, .65f);
            }

            Vector3 offset = palm - wall.position;
            if (Mathf.Abs(offset.z) > size.x * .5f || Mathf.Abs(offset.y) > size.y * .5f) return false;
            if (palm.z >= bedZone.x && palm.z <= bedZone.y && palm.y >= bedZone.z && palm.y <= bedZone.w)
                return false;
            return offset.x >= -.035f && offset.x <= .16f;
        }

        private void ResetTouch()
        {
            hand = 0;
            armed = false;
            ripple.gameObject.SetActive(false);
        }

        public override void PostLateUpdate()
        {
            if (sweeping)
            {
                float t = Mathf.Clamp01((Time.time - started) / .94f);
                glass.SetFloat("_Radius", sweepEnd * t * (1.6f - .6f * t));
                if (t >= 1)
                {
                    sweeping = false;
                    if (!visible) reflection.gameObject.SetActive(false);
                }
                return;
            }
            var player = Networking.LocalPlayer;
            if (!Utilities.IsValid(player) || !player.IsUserInVR())
            {
                if (hand != 0) ResetTouch();
                return;
            }
            if (hand == 0)
            {
                bool left = ReadHand(player, true);
                if (!left && !ReadHand(player, false))
                {
                    releasedRequired = false;
                    return;
                }
                if (releasedRequired || palm.x - wall.position.x > .025f) return;
                hand = left ? 1 : 2;
                started = Time.time;
                contact = palm;
                ripple.gameObject.SetActive(true);
            }
            else if (!ReadHand(player, hand == 1) || (palm - contact).sqrMagnitude > .15f * .15f)
            {
                ResetTouch();
                return;
            }

            float elapsed = Time.time - started;
            float depth = palm.x - wall.position.x;
            water.SetVector("_Touch", new Vector4(palm.z, palm.y, elapsed, Mathf.Clamp01(elapsed / holdSeconds)));
            if (!armed)
            {
                // Pushing early cannot finish the gesture just by waiting.
                if (depth > .025f)
                {
                    ResetTouch();
                    releasedRequired = true;
                }
                else if (elapsed >= holdSeconds)
                {
                    armed = true;
                    armedDepth = depth;
                }
                return;
            }
            if (depth < Mathf.Max(.022f, armedDepth + pushDistance)) return;

            Toggle(palm);
        }
    }
}
