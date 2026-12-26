using UdonSharp;
using UnityEngine;

namespace Langley.Unified
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedDeskInput : UdonSharpBehaviour
    {
        public UnifiedWorkstation desk;
        public int action;
        public AudioSource clickSource;
        public AudioClip[] clickClips;

        public override void Interact()
        {
            if (clickSource && clickClips != null && clickClips.Length > 0)
            {
                AudioClip c = clickClips[Random.Range(0, clickClips.Length)];
                if (c)
                {
                    clickSource.pitch = Random.Range(0.97f, 1.03f);
                    clickSource.PlayOneShot(c);
                }
            }
            if (!desk) return;
            if (action >= 10) desk.PlayKey(action - 10);
            else if (action == 7) desk.ToggleMusic();
            else desk.SelectPage(action);
        }
    }
}
