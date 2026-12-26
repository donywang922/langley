using UdonSharp;
using UnityEngine;
using UnityEngine.UI;

namespace Langley.Unified
{
    /// <summary>
    /// Self-contained Music Player (Page 3): owns AudioSource playback, play/pause,
    /// slider seek, and time readouts. Auto-plays on Enable, auto-pauses on Disable.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedMusicUI : UdonSharpBehaviour
    {
        public AudioSource musicSource;
        public Slider progressSlider;
        public Text elapsedText;
        public Text remainingText;
        public Text playPauseLabel;

        private bool syncing;
        private bool playing;
        private float pausedAt;
        private float fallbackDuration = 292f;
        private int lastSec = -1;
        private bool lastPlaying;

        private void OnEnable()
        {
            if (musicSource && musicSource.clip)
            {
                fallbackDuration = musicSource.clip.length;
                musicSource.time = Mathf.Clamp(pausedAt, 0f, Mathf.Max(0.1f, fallbackDuration - 0.1f));
                musicSource.Play();
                playing = true;
            }
            lastSec = -1;
            RefreshUI(true);
        }

        private void OnDisable()
        {
            if (musicSource && musicSource.isPlaying)
            {
                pausedAt = musicSource.time;
                musicSource.Pause();
            }
            playing = false;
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
            float dur = (musicSource && musicSource.clip) ? Mathf.Max(0.1f, musicSource.clip.length) : fallbackDuration;
            float cur = Mathf.Clamp(musicSource ? (playing ? musicSource.time : pausedAt) : pausedAt, 0f, dur);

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

        public void TogglePlayPause()
        {
            if (!musicSource || !musicSource.clip) return;
            if (playing)
            {
                pausedAt = musicSource.time;
                musicSource.Pause();
                playing = false;
            }
            else
            {
                musicSource.time = Mathf.Clamp(pausedAt, 0f, Mathf.Max(0.1f, musicSource.clip.length - 0.1f));
                musicSource.Play();
                playing = true;
            }
            RefreshUI(true);
        }

        public void OnPlayPauseClick()
        {
            TogglePlayPause();
        }

        public void OnSeekChanged()
        {
            if (syncing || !progressSlider || !musicSource || !musicSource.clip) return;
            float dur = Mathf.Max(0.1f, musicSource.clip.length);
            pausedAt = Mathf.Clamp(progressSlider.value, 0f, 0.998f) * dur;
            musicSource.time = pausedAt;
            RefreshUI(true);
        }
    }
}
