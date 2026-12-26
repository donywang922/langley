using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;

namespace Langley.Unified
{
    /// <summary>
    /// Room light switch driven by native Animator + global _UdonLangleyNight shader property (0 Update loops).
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedLightSwitch : UdonSharpBehaviour
    {
        public Animator rockerAnimator;
        public string offParam = "Off";
        public ReflectionProbe roomProbe;
        public ReflectionProbe deskProbe;
        public float litRoomReflection = 1f;
        public float litDeskReflection = 1f;
        public AudioSource clickSource;
        public AudioClip offClip;
        public AudioClip onClip;
        public Renderer lampRenderer;
        public Color litLampEmission = Color.white;
        public Renderer blindsRenderer;
        public Material blindsDay;
        public Material blindsNight;
        public Light[] dynamicLights;
        public UdonBehaviour[] listeners;

        private bool lightsOff;
        private int nightPropId;
        private MaterialPropertyBlock lampMpb;

        private void Start()
        {
            nightPropId = VRCShader.PropertyToID("_UdonLangleyNight");
            VRCShader.SetGlobalFloat(nightPropId, 0f);
        }

        public override void Interact()
        {
            lightsOff = !lightsOff;
            if (clickSource)
            {
                AudioClip c = lightsOff ? offClip : onClip;
                if (c) clickSource.PlayOneShot(c);
            }
            if (rockerAnimator && !string.IsNullOrEmpty(offParam))
                rockerAnimator.SetBool(offParam, lightsOff);

            VRCShader.SetGlobalFloat(nightPropId, lightsOff ? 1f : 0f);

            if (roomProbe) roomProbe.intensity = lightsOff ? 0f : litRoomReflection;
            if (deskProbe) deskProbe.intensity = lightsOff ? 0f : litDeskReflection;

            if (dynamicLights != null)
            {
                for (int i = 0; i < dynamicLights.Length; i++)
                {
                    if (dynamicLights[i]) dynamicLights[i].enabled = !lightsOff;
                }
            }

            if (lampRenderer)
            {
                if (lampMpb == null) lampMpb = new MaterialPropertyBlock();
                lampRenderer.GetPropertyBlock(lampMpb);
                lampMpb.SetColor("_EmissionColor", lightsOff ? Color.black : litLampEmission);
                lampRenderer.SetPropertyBlock(lampMpb);
            }

            if (blindsRenderer && blindsDay && blindsNight)
            {
                blindsRenderer.sharedMaterial = lightsOff ? blindsNight : blindsDay;
            }

            if (listeners != null)
            {
                for (int i = 0; i < listeners.Length; i++)
                {
                    if (listeners[i]) listeners[i].SendCustomEvent("_Lighting");
                }
            }
        }
    }
}
