using UdonSharp;
using UnityEngine;
using UnityEngine.UI;

namespace Langley.Unified
{
    /// <summary>
    /// Interactive World-Space UI controller for the Music Player (Page 3):
    /// - Draggable Slider seeking audio playback time seamlessly.
    /// - Play/Pause Button with live glyph toggle.
    /// - Live elapsed ("0:MM:SS") and remaining ("-0:MM:SS") Text readouts.
    /// Zero Update cost when Page 3 Canvas is inactive!
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedMusicUI : UdonSharpBehaviour
    {
        public UnifiedWorkstation desk;
        public Slider progressSlider;
        public Text elapsedText;
        public Text remainingText;
        public Text playPauseLabel;

        private bool syncing;
        private int lastSec = -1;
        private bool lastPlaying;

        private void OnEnable()
        {
            lastSec = -1;
            RefreshUI(true);
        }

        private void Update()
        {
            RefreshUI(false);
        }

        private string FormatTime(float sec, bool negative)
        {
            int s = Mathf.Max(0, Mathf.FloorToInt(sec));
            int h = s / 3600;
            int m = (s % 3600) / 60;
            int r = s % 60;
            string pfx = negative ? "-" : "";
            string ms = m < 10 ? "0" + m.ToString() : m.ToString();
            string rs = r < 10 ? "0" + r.ToString() : r.ToString();
            return pfx + h.ToString() + ":" + ms + ":" + rs;
        }

        public void RefreshUI(bool force)
        {
            if (!desk) return;
            float dur = Mathf.Max(0.1f, desk.GetMusicDuration());
            float cur = Mathf.Clamp(desk.GetMusicTime(), 0f, dur);
            bool playing = desk.IsMusicPlaying();

            if (progressSlider)
            {
                syncing = true;
                progressSlider.SetValueWithoutNotify(cur / dur);
                syncing = false;
            }

            int secInt = Mathf.FloorToInt(cur);
            if (force || secInt != lastSec)
            {
                lastSec = secInt;
                if (elapsedText) elapsedText.text = FormatTime(cur, false);
                if (remainingText) remainingText.text = FormatTime(Mathf.Max(0f, dur - cur), true);
            }
            if (force || playing != lastPlaying)
            {
                lastPlaying = playing;
                if (playPauseLabel) playPauseLabel.text = playing ? "||" : ">";
            }
        }

        public void OnPlayPauseClick()
        {
            if (!desk) return;
            desk.ToggleMusic();
            RefreshUI(true);
        }

        public void OnSeekChanged()
        {
            if (syncing || !desk || !progressSlider) return;
            desk.SeekMusic(progressSlider.value);
            RefreshUI(true);
        }
    }
}
