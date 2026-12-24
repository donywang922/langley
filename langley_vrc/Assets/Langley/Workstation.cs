using UdonSharp;
using UnityEngine;
using UnityEngine.Animations;
using VRC.SDKBase;

namespace Langley
{
    // Each visitor has their own workspace. Page 0 is standby, 1..3 are media,
    // 4..6 are the tablet, trackball and synthesizer.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class Workstation : UdonSharpBehaviour
    {
        public Transform[] rig, parts, keys;
        public FlexLead keyboardLead, mouseLead;
        public Animator rigAnimator, keyAnimator;
        public Transform mouseAnchor, stylusAnchor, ballAnchor;
        public ParentConstraint mouseConstraint, stylusConstraint;
        public PositionConstraint ballConstraint;
        public Renderer display, videoScreen;
        public GameObject videoUI;
        public Animator videoControls;
        public Yamadev.YamaStream.Controller videoPlayer;
        public BoxCollider power;
        public Texture[] pages;
        public GameObject pads, canvas;
        public Transform panel;
        public VRC_Pickup mouse, stylus, ball;
        public Rigidbody sphere;
        public BoxCollider midiHit, tabletHit;
        public Collider[] keyHits;
        public AudioSource[] voices;
        public LineRenderer[] ink;
        [HideInInspector] public bool drawing;

        private int screenLight;
        private Material lcd;
        private int page, currentLine = -1, voice;
        private float lastNote, poweredAt;
        private bool movingLeads, pending;
        private bool holdingMouse, holdingPen, loose, writing;
        private Vector3 lastPoint;
        private Vector2 lastRub;
        private int contact;
        private Vector4 orbit = new Vector4(.48f, -.65f, 0, 0);

        private void Queue()
        {
            if (pending) return;
            pending = true;
            SendCustomEventDelayedFrames(nameof(_AdvanceDesk), 1, VRC.Udon.Common.Enums.EventTiming.LateUpdate);
        }

        private void TrackLeads(bool movingNow)
        {
            if (movingLeads == movingNow) return;
            movingLeads = movingNow;
            if (movingNow) { keyboardLead.Begin(); mouseLead.Begin(); }
            else { keyboardLead.End(); if (!holdingMouse) mouseLead.End(); }
        }

        void Start()
        {
            screenLight = VRCShader.PropertyToID("_UdonLangleyScreen");
            VRCShader.SetGlobalVector(screenLight, Vector4.zero);
            for (int i = 0; i < rig.Length; i++)
                parts[i].SetParent(rig[i], true);
            // While seated, the constraint owns the ball pose every rendered frame.
            // Rigidbody interpolation would restore an older physics pose over it.
            sphere.interpolation = RigidbodyInterpolation.None;
            lcd = display.material;
            if (mouseConstraint) mouseConstraint.constraintActive = true;
            if (stylusConstraint) stylusConstraint.constraintActive = true;
            if (ballConstraint) ballConstraint.constraintActive = true;
            if (rigAnimator) rigAnimator.SetInteger("Target", 0);
            stylus.pickupable = false;
            ball.pickupable = false;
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

        public void SelectPage(int id)
        {
            if (id == 0) id = page == 0 ? 1 : 0;
            else if (id == page && id >= 4) id = 1;
            if (id == page) return;
            if (page == 4)
            {
                if (stylus.IsHeld) stylus.Drop();
                holdingPen = drawing = writing = false;
                if (stylusConstraint) stylusConstraint.constraintActive = true;
                if (stylusAnchor) rig[6].SetPositionAndRotation(stylusAnchor.position, stylusAnchor.rotation);
            }
            if (page == 5)
            {
                if (ball.IsHeld) ball.Drop();
                loose = false;
                contact = 0;
                if (!sphere.isKinematic)
                {
                    sphere.velocity = Vector3.zero;
                    sphere.angularVelocity = Vector3.zero;
                }
                sphere.interpolation = RigidbodyInterpolation.None;
                sphere.isKinematic = true;
                sphere.useGravity = false;
                ball.transform.rotation = Quaternion.identity;
                if (ballConstraint) ballConstraint.constraintActive = true;
                if (ballAnchor)
                {
                    sphere.position = ballAnchor.position;
                    rig[7].position = ballAnchor.position;
                }
            }
            if (page == 6)
            {
                for (int i = 0; i < voices.Length; i++) voices[i].Stop();
                lcd.SetFloat("_Note", -1);
            }
            if (page == 0) poweredAt = Time.time;
            page = id;
            int target = page >= 4 ? page : 0;
            if (rigAnimator) rigAnimator.SetInteger("Target", target);
            stylus.pickupable = false;
            ball.pickupable = false;
            Queue();
            bool video = page == 2;
            if (videoScreen.enabled && !video) videoPlayer.Stopped = true;
            videoScreen.enabled = video;
            videoUI.SetActive(video);
            if (video) videoControls.Play("ToggleUI.UIOn", 0, 1f);
            display.enabled = page != 0 && !video;
            // Leave the URL field and playback controls unobstructed.
            power.center = video ? new Vector3(0, -.18f, 0) : Vector3.zero;
            power.size = new Vector3(.597f, video ? .022f : .336f, .012f);
            // X is the synchronised keyboard cycle start. Y approximates the
            // amount of light returned by the current application.
            VRCShader.SetGlobalVector(screenLight, page == 0 ? Vector4.zero :
                new Vector4(poweredAt, page == 4 ? 1 : page == 3 ? .26f : page == 6 ? .36f : .52f, 1, 0));
            canvas.SetActive(page == 4);
            lcd.SetFloat("_Mode", page);
            lcd.SetTexture("_MainTex", pages[page]);
        }

        public void Lift(int id)
        {
            if (id == 1)
            {
                holdingMouse = true;
                if (mouseConstraint) mouseConstraint.constraintActive = false;
                mouseLead.Begin();
                SelectPage(1);
            }
            if (id == 4)
            {
                holdingPen = true;
                if (stylusConstraint) stylusConstraint.constraintActive = false;
                Queue();
            }
            if (id == 5)
            {
                loose = true;
                contact = 0;
                if (ballConstraint) ballConstraint.constraintActive = false;
                sphere.isKinematic = !ball.IsHeld;
                sphere.useGravity = false;
            }
        }

        public void Release(int id)
        {
            if (id == 1)
            {
                holdingMouse = false;
                if (mouseConstraint) mouseConstraint.constraintActive = true;
                if (mouseAnchor) rig[1].SetPositionAndRotation(mouseAnchor.position, mouseAnchor.rotation);
                if (!movingLeads) mouseLead.End();
            }
            if (id == 4)
            {
                holdingPen = drawing = writing = false;
                if (stylusConstraint) stylusConstraint.constraintActive = true;
                if (stylusAnchor) rig[6].SetPositionAndRotation(stylusAnchor.position, stylusAnchor.rotation);
            }
            if (id == 5 && page == 5)
            {
                sphere.interpolation = RigidbodyInterpolation.Interpolate;
                sphere.isKinematic = false;
                sphere.useGravity = true;
            }
        }

        public void PlayKey(int key)
        {
            if (page != 6 || !IsSettled(6)) return;
            if (keyAnimator) keyAnimator.Play("Press", key, 0f);
            var source = voices[voice];
            source.Stop();
            source.pitch = Mathf.Pow(2f, (key - 12) / 12f);
            source.Play();
            voice = (voice + 1) % voices.Length;
            lcd.SetFloat("_Note", key);
            lastNote = Time.time;
            SendCustomEventDelayedSeconds(nameof(_ClearNote), .21f);
        }

        public void _ClearNote()
        {
            if (Time.time - lastNote >= .195f) lcd.SetFloat("_Note", -1);
        }

        // Desktop uses the sight line through the tablet. In VR the nib is
        // sampled directly, so lifting it breaks the current stroke.
        private void Write()
        {
            if (!drawing) { writing = false; return; }
            var player = Networking.LocalPlayer;
            Vector3 point = stylus.transform.position - stylus.transform.right * .07165f;
            if (!player.IsUserInVR())
            {
                var look = player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
                Vector3 ray = look.rotation * Vector3.forward;
                if (ray.y >= -.001f) { writing = false; return; }
                point = look.position + ray * ((.743f - look.position.y) / ray.y);
            }
            point -= rig[3].position + new Vector3(0, .01f, .016f);
            float x = -point.x / .152f, y = -point.z / .095f;
            if (Mathf.Abs(x) > .5f || Mathf.Abs(y) > .5f || Mathf.Abs(point.y) > .022f)
            { writing = false; return; }
            Stroke(x, y);
        }

        public void Stroke(float x, float y)
        {
            Vector3 p = panel.TransformPoint(new Vector3((.06f - .70f * x) * .5976f, (.768f * y - .02f) * .33615f, .0018f));
            if (writing && (p - lastPoint).sqrMagnitude < .000002f) return;
            if (!writing || ink[currentLine].positionCount >= 512)
            {
                currentLine = (currentLine + 1) % ink.Length;
                ink[currentLine].positionCount = 1;
                ink[currentLine].SetPosition(0, writing ? lastPoint : p + Vector3.up * .00025f);
            }
            var line = ink[currentLine];
            int n = line.positionCount;
            line.positionCount = n + 1;
            line.SetPosition(n, p);
            writing = true;
            lastPoint = p;
        }

        private void Rub()
        {
            var player = Networking.LocalPlayer;
            Vector3 center = ball.transform.position;
            Vector3 d;
            int hand = 1;
            if (player.IsUserInVR())
            {
                d = player.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand).position - center;
                Vector3 left = player.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand).position - center;
                if (left.sqrMagnitude < d.sqrMagnitude) { hand = 2; d = left; }
                if (d.sqrMagnitude > .0081f) { contact = 0; return; }
            }
            else
            {
                var head = player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
                Vector3 aim = head.rotation * Vector3.forward;
                if (aim.y >= -.001f) { contact = 0; return; }
                d = head.position + aim * ((center.y - head.position.y) / aim.y) - center;
                if (d.sqrMagnitude > .0025f) { contact = 0; return; }
            }
            Vector2 now = new Vector2(d.z, d.x);
            if (contact == hand) Spin(now - lastRub);
            lastRub = now;
            contact = hand;
        }

        public void Spin(Vector2 delta)
        {
            orbit.x += delta.x * 32;
            orbit.y += delta.y * 32;
            lcd.SetVector("_Orbit", orbit);
            ball.transform.Rotate(delta.x * 1833, 0, -delta.y * 1833, Space.World);
        }

        public void _AdvanceDesk()
        {
            pending = false;
            int target = page >= 4 ? page : 0;
            bool settled = IsSettled(target);
            TrackLeads(!settled);
            if (!loose && !settled && ballAnchor) sphere.position = ballAnchor.position;
            stylus.pickupable = settled && page == 4;
            ball.pickupable = settled && page == 5;
            if (page == 4 && holdingPen) Write();
            if (page == 5 && settled && !loose) Rub();
            if (!settled || (page == 4 && holdingPen) || (page == 5 && !loose)) Queue();
        }
    }
}
