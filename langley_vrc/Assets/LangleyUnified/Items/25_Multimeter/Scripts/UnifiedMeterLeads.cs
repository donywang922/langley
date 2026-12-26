using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common.Enums;

namespace Langley.Unified
{
    // Four independent rows in one double-buffered texture. Only endpoint poses cross the CPU/GPU boundary.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedMeterLeads : UdonSharpBehaviour
    {
        public Transform probeRed, probeBlack, cableFrame;
        public Transform padSocket, mouseSocket;
        public Vector3 redRest, blackRest;
        public Material solver;
        public CustomRenderTexture state;
        private bool held, padHeld, mouseHeld, queued;
        private float meterEnd, padEnd, mouseEnd, lastTick;
        private int originId, rightId, upId;
        private int padId, mouseId, redId, blackId, padDirId, mouseDirId, redDirId, blackDirId;

        private void Start()
        {
            originId = VRCShader.PropertyToID("_UdonLangleyOrigin");
            rightId = VRCShader.PropertyToID("_UdonLangleyRight");
            upId = VRCShader.PropertyToID("_UdonLangleyUp");
            padId = VRCShader.PropertyToID("_UdonLangleyPad");
            mouseId = VRCShader.PropertyToID("_UdonLangleyMouse");
            redId = VRCShader.PropertyToID("_UdonLangleyRed");
            blackId = VRCShader.PropertyToID("_UdonLangleyBlack");
            padDirId = VRCShader.PropertyToID("_UdonLangleyPadDir");
            mouseDirId = VRCShader.PropertyToID("_UdonLangleyMouseDir");
            redDirId = VRCShader.PropertyToID("_UdonLangleyRedDir");
            blackDirId = VRCShader.PropertyToID("_UdonLangleyBlackDir");
            if (state) state.Initialize();
            Queue();
        }
        public override void OnPickup() { held = true; Queue(); }
        public override void OnDrop() { held = false; meterEnd = Time.time + 1.3f; Queue(); }
        public void PadBegin() { padHeld = true; Queue(); }
        public void PadEnd() { padHeld = false; padEnd = Time.time + 1f; Queue(); }
        public void MouseBegin() { mouseHeld = true; Queue(); }
        public void MouseEnd() { mouseHeld = false; mouseEnd = Time.time + 1f; Queue(); }

        private void Queue()
        {
            if (queued) return;
            queued = true;
            SendCustomEventDelayedFrames(nameof(_Sync), 1, EventTiming.PostLateUpdate);
        }

        private Vector4 EndPoint(Vector3 point, float blend)
        {
            return new Vector4(point.x, point.y, point.z, blend);
        }

        public void _Sync()
        {
            queued = false;
            if (!state || !solver || !cableFrame) return;
            float now = Time.time;
            float pad = padHeld ? 1f : Mathf.Clamp01((padEnd-now)*2f);
            float mouse = mouseHeld ? 1f : Mathf.Clamp01((mouseEnd-now)*2f);
            float meter = held ? 1f : Mathf.Clamp01((meterEnd-now)*2f);
            // Outlet axes point from the socket into the free cable.
            if (pad > 0f) VRCShader.SetGlobalVector(padDirId, padSocket.forward);
            if (mouse > 0f) VRCShader.SetGlobalVector(mouseDirId, mouseSocket.forward);
            VRCShader.SetGlobalVector(padId, EndPoint(padSocket.position, pad));
            VRCShader.SetGlobalVector(mouseId, EndPoint(mouseSocket.position, mouse));
            VRCShader.SetGlobalVector(originId, EndPoint(cableFrame.position, Mathf.Min(now-lastTick, .032f)));
            lastTick = now;
            if (meter > 0f)
            {
                Vector3 outlet = new Vector3(-.971f, .018f, .238f);
                VRCShader.SetGlobalVector(redDirId, probeRed.TransformDirection(outlet));
                VRCShader.SetGlobalVector(blackDirId, probeBlack.TransformDirection(outlet));
                VRCShader.SetGlobalVector(rightId, cableFrame.right);
                VRCShader.SetGlobalVector(upId, cableFrame.up);
            }
            VRCShader.SetGlobalVector(redId, EndPoint(probeRed.TransformPoint(redRest), meter));
            VRCShader.SetGlobalVector(blackId, EndPoint(probeBlack.TransformPoint(blackRest), meter));
            state.Update(1);
            if (pad + mouse + meter > 0f) Queue();
        }
    }
}
