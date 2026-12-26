using UdonSharp;
using UnityEngine;

namespace Langley.Unified
{
    /// <summary>
    /// Subtle 850nm deep-red IR LED emitter glow when room lights are OFF and the lamp is resting plugged-in.
    /// Picking up the lamp immediately turns the red glow off; dropping it back restores glow if lights are off.
    /// Zero idle CPU overhead (event-driven via UnifiedLightSwitch._Lighting + VRC_Pickup OnPickup/OnDrop).
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedInfraredGlow : UdonSharpBehaviour
    {
        public Renderer lampRenderer;
        public ReflectionProbe room;
        [ColorUsage(false, true)]
        public Color nightRedEmission = new Color(0.65f, 0.015f, 0.008f, 1f);

        private bool dark;
        private bool held;
        private MaterialPropertyBlock mpb;

        private void Start()
        {
            held = false;
            _Lighting();
        }

        public void _Lighting()
        {
            dark = room && room.intensity < 0.01f;
            Apply();
        }

        public override void OnPickup()
        {
            held = true;
            Apply();
        }

        public override void OnDrop()
        {
            held = false;
            Apply();
        }

        private void Apply()
        {
            if (!lampRenderer) return;
            if (mpb == null) mpb = new MaterialPropertyBlock();
            lampRenderer.GetPropertyBlock(mpb);
            mpb.SetColor("_EmissionColor", (dark && !held) ? nightRedEmission : Color.black);
            lampRenderer.SetPropertyBlock(mpb);
        }
    }
}
