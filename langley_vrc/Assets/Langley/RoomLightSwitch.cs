using UdonSharp;
using UnityEngine;

namespace Langley
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class RoomLightSwitch : UdonSharpBehaviour
    {
        public Transform rocker;
        public Animator rockerAnimator;
        public Renderer[] surfaces;
        public Material[] lit;
        public Material[] dark;
        public ReflectionProbe roomProbe, deskProbe;
        public float litReflection, deskReflection;
        public AudioSource click;
        public AudioClip offSound, onSound;
        public VRC.Udon.UdonBehaviour[] listeners;
        private bool lightsOff;

        public override void Interact()
        {
            lightsOff = !lightsOff;
            if (click) click.PlayOneShot(lightsOff ? offSound : onSound);
            VRC.SDKBase.VRCShader.SetGlobalFloat(VRC.SDKBase.VRCShader.PropertyToID("_UdonLangleyNight"), lightsOff ? 1f : 0f);
            if (rockerAnimator) rockerAnimator.SetBool("Off", lightsOff);
            else if (rocker) rocker.localRotation = Quaternion.Euler(lightsOff ? -8f : 8f, 0f, 0f);
            roomProbe.intensity = lightsOff ? 0f : litReflection;
            if (deskProbe) deskProbe.intensity = lightsOff ? 0f : deskReflection;
            for (int i = 0; i < surfaces.Length; i++)
                surfaces[i].sharedMaterial = lightsOff ? dark[i] : lit[i];
            if (listeners != null) foreach (var target in listeners) target.SendCustomEvent("_Lighting");
        }
    }
}
