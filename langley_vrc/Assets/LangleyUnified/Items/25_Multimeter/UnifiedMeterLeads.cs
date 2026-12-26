using UdonSharp;
using UnityEngine;
using VRC.Udon.Common.Enums;

namespace Langley.Unified
{
    /// <summary>
    /// Syncs flexible multimeter lead shader offsets (_RedDrop/_BlackDrop) while held or settling.
    /// Power toggle and held pose are driven purely by UnifiedPickupAnimator + Animator.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedMeterLeads : UdonSharpBehaviour
    {
        public Transform probeRed;
        public Transform probeBlack;
        public Renderer leads;

        private bool held;
        private float settleUntil;
        private bool queued;
        private MaterialPropertyBlock mpb;

        public override void OnPickup()
        {
            held = true;
            Queue();
        }

        public override void OnDrop()
        {
            held = false;
            settleUntil = Time.time + 0.45f;
            Queue();
        }

        private void Queue()
        {
            if (queued) return;
            queued = true;
            SendCustomEventDelayedFrames(nameof(_Sync), 1, EventTiming.LateUpdate);
        }

        public void _Sync()
        {
            queued = false;
            if (!gameObject.activeInHierarchy) return;
            if (leads && probeRed && probeBlack)
            {
                Vector3 redRest = new Vector3(0.09f, 0.006f, 0.069f);
                Vector3 blackRest = new Vector3(0.084f, 0.006f, 0.047f);
                Vector3 a = probeRed.localPosition + probeRed.localRotation * redRest - redRest;
                Vector3 b = probeBlack.localPosition + probeBlack.localRotation * blackRest - blackRest;
                if (mpb == null) mpb = new MaterialPropertyBlock();
                leads.GetPropertyBlock(mpb);
                mpb.SetVector("_RedDrop", a);
                mpb.SetVector("_BlackDrop", b);
                leads.SetPropertyBlock(mpb);
            }
            if (held || Time.time < settleUntil) Queue();
        }
    }
}
