using UdonSharp;
using UnityEngine;

namespace Langley.Unified
{
    /// <summary>
    /// Item-scoped MIDI key interact trigger (lives on m02 MiniLab 3 keys, 0 Update loops).
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class MidiKeyTrigger : UdonSharpBehaviour
    {
        public int keyIndex;
        public AudioSource voiceSource;
        public Animator keyAnimator;
        public string stateName = "Press";
        public DeskDisplayController optionalDisplay;

        public override void Interact()
        {
            if (voiceSource)
            {
                voiceSource.Stop();
                voiceSource.pitch = Mathf.Pow(2f, (keyIndex - 12) / 12f);
                voiceSource.Play();
            }
            if (keyAnimator && !string.IsNullOrEmpty(stateName))
                keyAnimator.Play(stateName, 0, 0f);
            if (optionalDisplay)
                optionalDisplay.NotifyMidiKey(keyIndex);
        }
    }
}
