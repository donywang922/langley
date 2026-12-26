using UdonSharp;
using UnityEngine;
using UnityEngine.Animations;
using VRC.SDKBase;

namespace Langley.Unified
{
    /// <summary>
    /// Self-contained Intuos drawing tablet + stylus controller (Page 4).
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedDrawingTablet : UdonSharpBehaviour
    {
        public Transform tabletPivot;
        public Transform stylusPivot, stylusAnchor;
        public ParentConstraint stylusConstraint;
        public VRC_Pickup stylus;
        public GameObject canvas;
        public Transform panel;
        public LineRenderer[] ink;

        [HideInInspector] public bool drawing;

        private bool modeActive, settled, holdingPen, writing, pending;
        private int currentLine = -1;
        private Vector3 lastPoint;

        private void Start()
        {
            if (stylusConstraint) stylusConstraint.constraintActive = true;
            if (stylus) stylus.pickupable = false;
            if (canvas) canvas.SetActive(false);
        }

        public void SetModeActive(bool active)
        {
            modeActive = active;
            if (!active)
            {
                settled = false;
                if (stylus && stylus.IsHeld) stylus.Drop();
                holdingPen = drawing = writing = false;
                if (stylus) stylus.pickupable = false;
                if (stylusConstraint) stylusConstraint.constraintActive = true;
                if (stylusAnchor && stylusPivot)
                    stylusPivot.SetPositionAndRotation(stylusAnchor.position, stylusAnchor.rotation);
            }
            if (canvas) canvas.SetActive(active);
        }

        public void SetSettled(bool isSettled)
        {
            settled = isSettled;
            if (stylus) stylus.pickupable = modeActive && settled;
        }

        public void LiftStylus()
        {
            holdingPen = true;
            if (stylusConstraint) stylusConstraint.constraintActive = false;
            Queue();
        }

        public void ReleaseStylus()
        {
            holdingPen = drawing = writing = false;
            if (stylusConstraint) stylusConstraint.constraintActive = true;
            if (stylusAnchor && stylusPivot)
                stylusPivot.SetPositionAndRotation(stylusAnchor.position, stylusAnchor.rotation);
        }

        private void Queue()
        {
            if (pending) return;
            pending = true;
            SendCustomEventDelayedFrames(nameof(_StepDraw), 1, VRC.Udon.Common.Enums.EventTiming.LateUpdate);
        }

        public void _StepDraw()
        {
            pending = false;
            if (!modeActive || !holdingPen) { writing = false; return; }
            Write();
            Queue();
        }

        private void Write()
        {
            if (!drawing || !stylus || !tabletPivot) { writing = false; return; }
            var player = Networking.LocalPlayer;
            Vector3 point = stylus.transform.position - stylus.transform.right * 0.07165f;
            if (Utilities.IsValid(player) && !player.IsUserInVR())
            {
                var look = player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
                Vector3 ray = look.rotation * Vector3.forward;
                if (ray.y >= -0.001f) { writing = false; return; }
                point = look.position + ray * ((0.743f - look.position.y) / ray.y);
            }
            point -= tabletPivot.position + new Vector3(0f, 0.01f, 0.016f);
            float x = -point.x / 0.152f;
            float y = -point.z / 0.095f;
            if (Mathf.Abs(x) > 0.5f || Mathf.Abs(y) > 0.5f || Mathf.Abs(point.y) > 0.024f)
            {
                writing = false;
                return;
            }
            Stroke(x, y);
        }

        public void Stroke(float x, float y)
        {
            if (!panel || ink == null || ink.Length == 0) return;
            Vector3 p = panel.TransformPoint(new Vector3(
                (0.0638f - 0.495f * x) * 0.5976f,
                (0.735f * y - 0.0468f) * 0.33615f,
                0.0018f));
            if (writing && (p - lastPoint).sqrMagnitude < 0.000002f) return;
            if (!writing || ink[currentLine].positionCount >= 512)
            {
                currentLine = (currentLine + 1) % ink.Length;
                ink[currentLine].positionCount = 1;
                ink[currentLine].SetPosition(0, writing ? lastPoint : p + Vector3.up * 0.00025f);
            }
            var line = ink[currentLine];
            int n = line.positionCount;
            line.positionCount = n + 1;
            line.SetPosition(n, p);
            writing = true;
            lastPoint = p;
        }
    }
}
