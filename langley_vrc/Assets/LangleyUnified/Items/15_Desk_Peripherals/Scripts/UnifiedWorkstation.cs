using UdonSharp;
using UnityEngine;
using UnityEngine.Animations;
using VRC.SDKBase;

namespace Langley.Unified
{
    /// <summary>
    /// Minimal computer desk page/mode switcher:
    /// - Drives the single Animator int parameter ("Target") for DeskKit layout (0=Home, 4=Tablet, 5=Trackball, 6=MIDI).
    /// - Switches monitor page texture / video player / music UI / screen spill light.
    /// - Delegates peripheral logic to UnifiedMusicUI, UnifiedDrawingTablet, UnifiedTrackball, and UnifiedMidiKeyboard.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedWorkstation : UdonSharpBehaviour
    {
        public Animator rigAnimator;
        public Langley.FlexLead keyboardLead, mouseLead;
        public Transform mousePivot, mouseAnchor;
        public ParentConstraint mouseConstraint;
        public Renderer display, videoScreen;
        public GameObject videoUI;
        public Animator videoControls;
        public Yamadev.YamaStream.Controller videoPlayer;
        public BoxCollider power;
        public Texture[] pages;

        // Modular per-device controllers
        public UnifiedMusicUI musicUI;
        public UnifiedDrawingTablet tabletModule;
        public UnifiedTrackball trackballModule;
        public UnifiedMidiKeyboard midiModule;

        // Kept for smoke/editor inspection compatibility
        public Transform[] rig;

        private int screenLight;
        private Material lcd;
        private int page;
        private float poweredAt;
        private bool movingLeads, holdingMouse, pending;

        private void Start()
        {
            screenLight = VRCShader.PropertyToID("_UdonLangleyScreen");
            VRCShader.SetGlobalVector(screenLight, Vector4.zero);
            if (display) lcd = display.material;
            if (mouseConstraint) mouseConstraint.constraintActive = true;
            if (rigAnimator) rigAnimator.SetInteger("Target", 0);
            if (musicUI) musicUI.gameObject.SetActive(false);
            if (power)
            {
                power.center = new Vector3(0f, -0.18f, 0f);
                power.size = new Vector3(0.597f, 0.026f, 0.016f);
            }
        }

        private bool IsSettled(int target)
        {
            if (!rigAnimator) return true;
            if (rigAnimator.IsInTransition(0)) return false;
            var st = rigAnimator.GetCurrentAnimatorStateInfo(0);
            if (target == 0) return st.IsName("Home");
            if (target == 4) return st.IsName("Ready4");
            if (target == 5) return st.IsName("Ready5");
            if (target == 6) return st.IsName("Ready6");
            return false;
        }

        private void TrackLeads(bool movingNow)
        {
            if (movingLeads == movingNow) return;
            movingLeads = movingNow;
            if (movingNow)
            {
                if (keyboardLead) keyboardLead.Begin();
                if (mouseLead) mouseLead.Begin();
            }
            else
            {
                if (keyboardLead) keyboardLead.End();
                if (!holdingMouse && mouseLead) mouseLead.End();
            }
        }

        public void SelectPage(int id)
        {
            if (id == 0) id = page == 0 ? 1 : 0;
            else if (id == page && id >= 4) id = 1;
            if (id == page) return;

            if (page == 0) poweredAt = Time.time;
            int prev = page;
            page = id;

            // 1. Set single Animator state parameter
            int target = page >= 4 ? page : 0;
            if (rigAnimator) rigAnimator.SetInteger("Target", target);

            // 2. Notify modular peripherals
            if (prev == 4 && tabletModule) tabletModule.SetModeActive(false);
            if (prev == 5 && trackballModule) trackballModule.SetModeActive(false);
            if (prev == 6 && midiModule) midiModule.SetModeActive(false);
            if (page == 4 && tabletModule) tabletModule.SetModeActive(true);
            if (page == 5 && trackballModule) trackballModule.SetModeActive(true);
            if (page == 6 && midiModule) midiModule.SetModeActive(true);

            // 3. Switch screen / video / music UI
            bool video = page == 2;
            if (videoScreen && videoScreen.enabled && !video && videoPlayer) videoPlayer.Stopped = true;
            if (videoScreen) videoScreen.enabled = video;
            if (videoUI) videoUI.SetActive(video);
            if (video && videoControls) videoControls.Play("ToggleUI.UIOn", 0, 1f);
            if (display) display.enabled = page != 0 && !video;
            if (musicUI) musicUI.gameObject.SetActive(page == 3);

            VRCShader.SetGlobalVector(screenLight, page == 0 ? Vector4.zero :
                new Vector4(poweredAt, page == 4 ? 1f : page == 3 ? 0.62f : page == 6 ? 0.38f : 0.52f, 1f, 0f));

            if (lcd)
            {
                lcd.SetFloat("_Mode", page);
                if (pages != null && page >= 0 && page < pages.Length && pages[page])
                    lcd.SetTexture("_MainTex", pages[page]);
            }

            WaitForSettle();
        }

        private void WaitForSettle()
        {
            if (pending) return;
            pending = true;
            SendCustomEventDelayedFrames(nameof(_CheckSettled), 1, VRC.Udon.Common.Enums.EventTiming.LateUpdate);
        }

        public void _CheckSettled()
        {
            pending = false;
            int target = page >= 4 ? page : 0;
            bool settled = IsSettled(target);
            TrackLeads(!settled);
            if (page == 4 && tabletModule) tabletModule.SetSettled(settled);
            if (page == 5 && trackballModule) trackballModule.SetSettled(settled);
            if (page == 6 && midiModule) midiModule.SetSettled(settled);
            if (!settled) WaitForSettle();
        }

        // Thin forwarding entry points for UnifiedDeskInput / UnifiedDeskGrip / UnifiedMidiKeySensor
        public void ToggleMusic() { if (musicUI) musicUI.TogglePlayPause(); }
        public void PlayKey(int key) { if (midiModule) midiModule.PlayKey(key); }
        public void PlayKeyFromCollision(int key) { if (midiModule) midiModule.PlayKeyFromCollision(key); }
        public void SetDrawing(bool isDrawing) { if (tabletModule) tabletModule.drawing = isDrawing; }

        public void Lift(int id)
        {
            if (id == 1)
            {
                holdingMouse = true;
                if (mouseConstraint) mouseConstraint.constraintActive = false;
                if (mouseLead) mouseLead.Begin();
                SelectPage(1);
            }
            else if (id == 4 && tabletModule) tabletModule.LiftStylus();
            else if (id == 5 && trackballModule) trackballModule.LiftBall();
        }

        public void Release(int id)
        {
            if (id == 1)
            {
                holdingMouse = false;
                if (mouseConstraint) mouseConstraint.constraintActive = true;
                if (mouseAnchor && mousePivot) mousePivot.SetPositionAndRotation(mouseAnchor.position, mouseAnchor.rotation);
                if (!movingLeads && mouseLead) mouseLead.End();
            }
            else if (id == 4 && tabletModule) tabletModule.ReleaseStylus();
            else if (id == 5 && trackballModule) trackballModule.ReleaseBall();
        }
    }
}
