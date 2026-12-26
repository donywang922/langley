using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common;
using VRC.Udon.Common.Enums;

namespace Langley.Unified
{
    /// <summary>
    /// Wall mirror controller with guaranteed 0.94s cyan circular sweep reveal/hide animation
    /// driven via MaterialPropertyBlock (immune to VRC_MirrorReflection material re-instancing),
    /// plus button click, VR palm hold/push ripple gesture, and _Lighting() dimming.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedWallMirror : UdonSharpBehaviour
    {
        public Renderer reflection, ripple, button;
        public Texture2D offIcon, onIcon;
        public Transform wall;
        public ReflectionProbe room;
        public Animator mirrorAnimator;
        public Vector2 size;
        public Vector4 bedZone;
        public float holdSeconds = 1f, pushDistance = 0.03f;

        private bool grabLeft, grabRight, useLeft, useRight;
        private int hand;
        private bool armed, releasedRequired, visible;
        private float started, armedDepth;
        private float sweepStartAt, sweepEndAt;
        private bool sweeping, sweepQueued;
        private Vector4 sweepOrigin;
        private float sweepRadius;
        private Vector3 palm, contact;
        private Material water, ink;
        private MaterialPropertyBlock mpb;
        private bool dark;
        private int digits, straight;

        private const float SweepDuration = 0.94f;

        public void _Lighting()
        {
            bool night = room && room.intensity < 0.01f;
            if (night != dark)
            {
                dark = night;
                if (ink && ink.HasProperty("_Intensity")) ink.SetFloat("_Intensity", dark ? 0.03f : 0.55f);
            }
        }

        private void Start()
        {
            if (ripple) water = ripple.material;
            if (button) ink = button.material;
            mpb = new MaterialPropertyBlock();
            if (mirrorAnimator) mirrorAnimator.enabled = false; // driven directly via MPB so VRC_MirrorReflection never drops _Sweep
            if (reflection) reflection.gameObject.SetActive(false);
            if (ripple) ripple.gameObject.SetActive(false);
            _Lighting();
            UpdateButton();
        }

        private void UpdateButton()
        {
            if (ink) ink.mainTexture = visible ? onIcon : offIcon;
            InteractionText = visible ? "关闭镜子" : "打开镜子";
        }

        public override void Interact()
        {
            if (Time.time >= sweepEndAt) Toggle(transform.position);
        }

        private void ApplySweep(float sweepVal)
        {
            if (!reflection) return;
            if (mpb == null) mpb = new MaterialPropertyBlock();
            reflection.GetPropertyBlock(mpb);
            mpb.SetVector("_Origin", sweepOrigin);
            mpb.SetFloat("_Radius", sweepRadius);
            mpb.SetFloat("_Sweep", sweepVal);
            reflection.SetPropertyBlock(mpb);
            // Also update shared/instance material so both Editor and VRChat customShader pick it up
            Material sm = reflection.sharedMaterial;
            if (sm)
            {
                sm.SetVector("_Origin", sweepOrigin);
                sm.SetFloat("_Radius", sweepRadius);
                sm.SetFloat("_Sweep", sweepVal);
            }
        }

        private void Toggle(Vector3 origin)
        {
            ResetTouch();
            releasedRequired = true;
            visible = !visible;
            UpdateButton();
            sweepStartAt = Time.time;
            sweepEndAt = sweepStartAt + SweepDuration;
            Vector3 delta = wall ? (origin - wall.position) : Vector3.zero;
            sweepRadius = new Vector2(size.x * 0.5f + Mathf.Abs(delta.z), size.y * 0.5f + Mathf.Abs(delta.y)).magnitude + 0.12f;
            sweepOrigin = new Vector4(origin.z, origin.y, visible ? 1f : -1f, 0f);
            if (reflection) reflection.gameObject.SetActive(true);
            ApplySweep(0f);
            sweeping = true;
            QueueSweep();
        }

        private void QueueSweep()
        {
            if (sweepQueued) return;
            sweepQueued = true;
            SendCustomEventDelayedFrames(nameof(_StepSweep), 1, EventTiming.LateUpdate);
        }

        public void _StepSweep()
        {
            sweepQueued = false;
            if (!sweeping) return;
            float u = Mathf.Clamp01((Time.time - sweepStartAt) / SweepDuration);
            // Exact smooth ease-out curve matching WallMirror_Opening.anim: 1 - (1 - u)^2
            float eased = 1f - (1f - u) * (1f - u);
            ApplySweep(eased);
            if (u >= 1f)
            {
                sweeping = false;
                if (!visible && reflection) reflection.gameObject.SetActive(false);
                else ApplySweep(1f);
                return;
            }
            QueueSweep();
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
            if (basePoint == Vector3.zero || tip == Vector3.zero || (tip - basePoint).sqrMagnitude < 0.000001f) return;
            digits++;
            palm += basePoint;
            if (Vector3.Dot((basePoint - wrist).normalized, (tip - basePoint).normalized) > 0.45f)
                straight++;
        }

        private bool ReadHand(VRCPlayerApi player, bool left)
        {
            if (!wall) return false;
            if (left ? grabLeft || useLeft : grabRight || useRight) return false;
            palm = player.GetTrackingData(left ? VRCPlayerApi.TrackingDataType.LeftHand : VRCPlayerApi.TrackingDataType.RightHand).position;
            if (Mathf.Abs(palm.x - wall.position.x) > 0.35f ||
                Utilities.IsValid(player.GetPickupInHand(left ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right)))
                return false;

            Vector3 wrist = player.GetBonePosition(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (wrist != Vector3.zero && (wrist - palm).sqrMagnitude < 0.09f)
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
                palm = digits == 0 ? tracking : Vector3.Lerp(wrist, palm / digits, 0.65f);
            }

            Vector3 offset = palm - wall.position;
            if (Mathf.Abs(offset.z) > size.x * 0.5f || Mathf.Abs(offset.y) > size.y * 0.5f) return false;
            if (palm.z >= bedZone.x && palm.z <= bedZone.y && palm.y >= bedZone.z && palm.y <= bedZone.w)
                return false;
            return offset.x >= -0.035f && offset.x <= 0.16f;
        }

        private void ResetTouch()
        {
            hand = 0;
            armed = false;
            if (ripple) ripple.gameObject.SetActive(false);
        }

        public override void PostLateUpdate()
        {
            if (Time.time < sweepEndAt) return;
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
                if (releasedRequired || palm.x - wall.position.x > 0.025f) return;
                hand = left ? 1 : 2;
                started = Time.time;
                contact = palm;
                if (ripple) ripple.gameObject.SetActive(true);
            }
            else if (!ReadHand(player, hand == 1) || (palm - contact).sqrMagnitude > 0.15f * 0.15f)
            {
                ResetTouch();
                return;
            }

            float elapsed = Time.time - started;
            float depth = palm.x - wall.position.x;
            if (water) water.SetVector("_Touch", new Vector4(palm.z, palm.y, elapsed, Mathf.Clamp01(elapsed / holdSeconds)));
            if (!armed)
            {
                if (depth > 0.025f)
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
            if (depth < Mathf.Max(0.022f, armedDepth + pushDistance)) return;
            Toggle(palm);
        }
    }
}
