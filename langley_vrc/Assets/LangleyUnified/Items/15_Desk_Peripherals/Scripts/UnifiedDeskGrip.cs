using UdonSharp;
using UnityEngine;

namespace Langley.Unified
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedDeskGrip : UdonSharpBehaviour
    {
        public UnifiedWorkstation desk;
        public int device;
        public AudioSource clickSource;
        public AudioClip[] clickClips;

        private void PlayClick()
        {
            if (!clickSource || clickClips == null || clickClips.Length == 0) return;
            AudioClip c = clickClips[Random.Range(0, clickClips.Length)];
            if (c)
            {
                clickSource.pitch = Random.Range(0.97f, 1.03f);
                clickSource.PlayOneShot(c);
            }
        }

        public override void OnPickup()
        {
            if (device == 1) PlayClick();
            if (desk) desk.Lift(device);
        }

        public override void OnDrop()
        {
            if (desk) desk.Release(device);
        }

        public override void OnPickupUseDown()
        {
            if (device == 1) PlayClick();
            if (desk && device == 4) desk.SetDrawing(true);
        }

        public override void OnPickupUseUp()
        {
            if (desk && device == 4) desk.SetDrawing(false);
        }
    }
}
