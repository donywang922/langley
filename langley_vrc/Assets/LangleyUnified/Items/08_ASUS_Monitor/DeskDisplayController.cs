using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace Langley.Unified
{
    /// <summary>
    /// Decoupled main display controller (replaces monolithic Workstation screen logic, 0 Update loops).
    /// Cycles local desktop/page textures, toggles YamaStream video plane, and updates global _UdonLangleyScreen spill.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class DeskDisplayController : UdonSharpBehaviour
    {
        public Renderer displayRenderer;
        public Texture[] pages;
        public int videoPageIndex = 2;
        public GameObject videoScreen;
        public GameObject videoUI;
        public string screenTexProp = "_MainTex";
        public string emissionTexProp = "_EmissionMap";

        private int page;
        private int screenGlobalId;
        private float poweredAt;
        private MaterialPropertyBlock mpb;

        private void Start()
        {
            screenGlobalId = VRCShader.PropertyToID("_UdonLangleyScreen");
            mpb = new MaterialPropertyBlock();
            ApplyPage(0);
        }

        public override void Interact()
        {
            int count = (pages != null && pages.Length > 0) ? pages.Length : 1;
            SelectPage((page + 1) % count);
        }

        public void SelectPage(int id)
        {
            if (pages == null || pages.Length == 0) return;
            id = Mathf.Clamp(id, 0, pages.Length - 1);
            if (page == 0 && id != 0) poweredAt = Time.time;
            page = id;
            ApplyPage(page);
        }

        public void NotifyMidiKey(int key)
        {
            if (page == 0) SelectPage(1);
        }

        private void ApplyPage(int id)
        {
            bool isVideo = (id == videoPageIndex) && videoScreen != null;
            if (videoScreen) videoScreen.SetActive(isVideo);
            if (videoUI) videoUI.SetActive(isVideo);

            if (displayRenderer)
            {
                displayRenderer.enabled = (id != 0) && !isVideo;
                if (pages != null && id >= 0 && id < pages.Length && pages[id])
                {
                    if (mpb == null) mpb = new MaterialPropertyBlock();
                    displayRenderer.GetPropertyBlock(mpb);
                    mpb.SetTexture(screenTexProp, pages[id]);
                    mpb.SetTexture(emissionTexProp, pages[id]);
                    displayRenderer.SetPropertyBlock(mpb);
                }
            }

            float intensity = id == 0 ? 0f : (id == videoPageIndex ? 0.55f : 0.42f);
            VRCShader.SetGlobalVector(screenGlobalId, id == 0 ? Vector4.zero : new Vector4(poweredAt, intensity, 1f, 0f));
        }
    }
}
