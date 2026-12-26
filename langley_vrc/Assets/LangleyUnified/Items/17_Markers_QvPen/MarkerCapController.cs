using QvPen.UdonScript;
using UdonSharp;
using UnityEngine;

namespace Langley.Unified
{
    /// <summary>
    /// Event-driven marker cap & LidInk menu controller (0 idle Update loops).
    /// Placed directly on QvPen Pen GameObject so OnPickup/OnDrop fire reliably;
    /// toggles cap Posted state and shows/hides the individual pen's LidInk Clear/Respawn UI.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class MarkerCapController : UdonSharpBehaviour
    {
        public QvPen_Pen pen;
        public Animator capAnimator;
        public string postedParam = "Posted";
        public Transform box;
        public GameObject menu;
        public Renderer[] tintRenderers;
        public Color inkColor = Color.white;
        public bool applyTintOnStart;

        private bool posted;
        private bool polling;

        private void Start()
        {
            if (applyTintOnStart && tintRenderers != null)
            {
                var mpb = new MaterialPropertyBlock();
                mpb.SetColor("_Color", inkColor);
                for (int i = 0; i < tintRenderers.Length; i++)
                {
                    if (tintRenderers[i]) tintRenderers[i].SetPropertyBlock(mpb);
                }
            }
            if (menu) menu.SetActive(false);
        }

        private void SetPosted(bool value)
        {
            if (posted == value) return;
            posted = value;
            if (capAnimator && !string.IsNullOrEmpty(postedParam))
                capAnimator.SetBool(postedParam, posted);
        }

        private void UpdateMenuState()
        {
            if (!menu || !box || !pen) return;
            Vector3 delta = pen.transform.position - box.position;
            bool inside = Mathf.Abs(delta.x) < 0.046f && Mathf.Abs(delta.z) < 0.077f
                          && delta.y > -0.01f && delta.y < 0.176f;
            bool wantActive = !inside || posted;
            if (menu.activeSelf != wantActive)
                menu.SetActive(wantActive);
        }

        public override void OnPickup()
        {
            SetPosted(true);
            UpdateMenuState();
        }

        public override void OnDrop()
        {
            SetPosted(false);
            UpdateMenuState();
            if (!polling)
            {
                polling = true;
                SendCustomEventDelayedSeconds(nameof(_CheckSettled), 0.25f);
            }
        }

        public void _CheckSettled()
        {
            polling = false;
            bool held = pen && (pen.isHeld || pen.IsUser);
            SetPosted(held);
            UpdateMenuState();
            // If still outside box (e.g. player might click Respawn on lid), check slowly until back in box
            if (menu && menu.activeSelf && !held)
            {
                polling = true;
                SendCustomEventDelayedSeconds(nameof(_CheckSettled), 0.5f);
            }
        }
    }
}
