using UdonSharp;
using UnityEngine;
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
        private bool movingLeads, pending;
        private void Queue()
        {
            if(pending)return;
            pending=true;
            SendCustomEventDelayedFrames(nameof(_AdvanceDesk),1);
        }
        private void TrackLeads(bool movingNow)
        {
            if(movingLeads==movingNow)return;
            movingLeads=movingNow;
            if(movingNow){keyboardLead.Begin();mouseLead.Begin();}
            else{keyboardLead.End();if(!holdingMouse)mouseLead.End();}
        }
        public Renderer display, videoScreen;
        public GameObject videoUI;
        public Animator videoControls;
        public Yamadev.YamaStream.Controller videoPlayer;
        public BoxCollider power;
        public Texture[] pages;
        public GameObject pads, canvas;
        private int screenLight;
        public Transform panel;
        public VRC_Pickup mouse, stylus, ball;
        public Rigidbody sphere;
        public BoxCollider midiHit, tabletHit;
        public Collider[] keyHits;
        public AudioSource[] voices;
        public LineRenderer[] ink;
        [HideInInspector] public bool drawing;
        private Vector3[] home, keyHome;
        private Material lcd;
        private int page, moving, currentLine = -1, voice;
        private float travel, lastNote, poweredAt;
        private bool holdingMouse, holdingPen, loose, writing;
        private Vector3 lastPoint;
        private Vector2 lastRub;
        private int contact;
        private Vector4 orbit = new Vector4(.48f,-.65f,0,0);
        private float[] pressure = new float[25];
        private bool playing;

        void Start()
        {
            screenLight = VRCShader.PropertyToID("_UdonLangleyScreen");
            VRCShader.SetGlobalVector(screenLight,Vector4.zero);
            home = new Vector3[rig.Length];
            for (int i=0; i<rig.Length; i++)
            {
                home[i] = rig[i].position;
                parts[i].SetParent(rig[i], true);
            }
            keyHome = new Vector3[25];
            for (int i=0;i<25;i++) keyHome[i]=keys[i].localPosition;
            // While seated, the desk animation owns the ball pose every rendered frame.
            // Rigidbody interpolation would restore an older physics pose over that animation.
            sphere.interpolation = RigidbodyInterpolation.None;
            lcd = display.material;
            Place();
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
            }
            if (page == 6)
            {
                for(int i=0;i<voices.Length;i++) voices[i].Stop();
                lcd.SetFloat("_Note",-1);
            }
            if (page==0) poweredAt=Time.time;
            page = id;
            Queue();
            bool video = page == 2;
            if (videoScreen.enabled && !video) videoPlayer.Stopped = true;
            videoScreen.enabled = video;
            videoUI.SetActive(video);
            if (video) videoControls.Play("ToggleUI.UIOn",0,1f);
            display.enabled = page != 0 && !video;
            // Leave the URL field and playback controls unobstructed.
            power.center = video ? new Vector3(0,-.18f,0) : Vector3.zero;
            power.size = new Vector3(.597f,video ? .022f : .336f,.012f);
            // X is the synchronised keyboard cycle start. Y approximates the
            // amount of light returned by the current application.
            VRCShader.SetGlobalVector(screenLight,page == 0 ? Vector4.zero :
                new Vector4(poweredAt, page==4 ? 1 : page==3 ? .26f : page==6 ? .36f : .52f,1,0));
            canvas.SetActive(page == 4);
            lcd.SetFloat("_Mode",page);
            lcd.SetTexture("_MainTex",pages[page]);
            Place();
        }

        public void Lift(int id)
        {
            if (id == 1) { holdingMouse = true; mouseLead.Begin(); SelectPage(1); }
            if (id == 4) { holdingPen = true; Queue(); }
            if (id == 5)
            {
                loose = true;
                contact = 0;
                sphere.isKinematic = !ball.IsHeld;
                sphere.useGravity = false;
            }
        }

        public void Release(int id)
        {
            if (id == 1) { holdingMouse = false; if(!movingLeads)mouseLead.End(); }
            if (id == 4) holdingPen = drawing = writing = false;
            if (id == 5 && page == 5)
            {
                sphere.interpolation = RigidbodyInterpolation.Interpolate;
                sphere.isKinematic = false;
                sphere.useGravity = true;
            }
            Place();
        }

        private float Ease(float x) { return Mathf.SmoothStep(0,1,Mathf.Clamp01(x)); }

        // Reversible path: clear the mat, pull forward past the riser legs,
        // slide across, then lower onto the glass. Never deploy two at once.
        private void Place()
        {
            float shift = Ease((travel-.36f)*1.57f);
            float clearance = shift * (1-Ease(travel-3));
            rig[0].position = home[0]+new Vector3(.138f*shift,0,.128f*clearance);
            if (!holdingMouse)
            {
                rig[1].position = home[1]+new Vector3(.160f*shift,0,.186f*clearance);
                rig[1].rotation = Quaternion.identity;
            }
            for(int id=4;id<=6;id++)
            {
                int index=id-1;
                float t = id == moving ? travel : 0;
                float pull=Ease(t-1), slide=Ease(t-2), settle=Ease(t-3);
                Vector3 p = home[index];
                if (id == 6)
                {
                    // Slide under the riser before pulling past the headset.
                    p.x = Mathf.Lerp(p.x,.682f,Ease(t));
                    p.z = Mathf.Lerp(p.z,.501f,Ease((t-1)*.5f));
                    p.y += .0032f*pull;
                    rig[index].rotation = Quaternion.Euler(1.07f*pull,0,0);
                }
                else
                {
                    p.z = Mathf.Lerp(p.z,.412f,pull)+.074f*settle;
                    // Clear the Quest shell before crossing the keyboard.
                    if(id==4) p.x-=.026f*Ease(t);
                    p.x = Mathf.Lerp(p.x,.678f,slide);
                    p.y += .004f*pull-.0008f*settle;
                }
                rig[index].position=p;
            }
            if (!holdingPen)
            {
                float front = moving==4 ? Ease(travel-3) : 0;
                rig[6].position = home[6]+rig[3].position-home[3]+new Vector3(.014f*front,.023f*Mathf.Sin(front*Mathf.PI),.190f*front);
                rig[6].rotation = Quaternion.identity;
            }
            if (!loose)
            {
                Vector3 seat = rig[4].position + (home[7] - home[4]);
                // Keep both poses current even on frames without a physics tick.
                sphere.position = seat;
                rig[7].position = seat;
            }
            bool ready = travel>=4 && page==moving;
            stylus.pickupable = ready && page==4;
            tabletHit.size=new Vector3(.2f,.018f,ready && page==4 ? .119f : .197f);
            tabletHit.center=new Vector3(0,0,ready && page==4 ? -.021f : 0);
            ball.pickupable = ready && page==5;
            bool piano = ready && page==6;
            if (pads.activeSelf != piano)
            {
                pads.SetActive(piano);
                midiHit.size = new Vector3(.353f,.049f,piano?.116f:.26f);
                midiHit.center = new Vector3(0,.026f,piano?-.05f:.02f);
                for(int i=0;i<25;i++) keyHits[i].enabled = piano;
            }
        }

        public void PlayKey(int key)
        {
            if (page != 6 || travel < 4) return;
            pressure[key] = .22f;
            playing = true;
            Queue();
            var source=voices[voice];
            source.Stop();
            source.pitch=Mathf.Pow(2f,(key-12)/12f);
            source.Play();
            voice=(voice+1)%voices.Length;
            lcd.SetFloat("_Note",key);
            lastNote=Time.time;
        }

        private void AnimateKeys()
        {
            playing=false;
            for(int i=0;i<25;i++)
            {
                if (pressure[i]<=0) continue;
                pressure[i]=Mathf.Max(0,pressure[i]-Time.deltaTime);
                keys[i].localPosition=keyHome[i]-Vector3.up*(.0045f*Ease(pressure[i]*8f)/keys[i].parent.lossyScale.y);
                playing=true;
            }
            if (Time.time-lastNote>.2f) lcd.SetFloat("_Note",-1);
        }

        // Desktop uses the sight line through the tablet. In VR the nib is
        // sampled directly, so lifting it breaks the current stroke.
        private void Write()
        {
            if (!drawing) { writing=false; return; }
            var player=Networking.LocalPlayer;
            Vector3 point = stylus.transform.position- stylus.transform.right*.07165f;
            if (!player.IsUserInVR())
            {
                var look=player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
                Vector3 ray=look.rotation*Vector3.forward;
                if (ray.y>=-.001f) { writing=false; return; }
                point=look.position+ray*((.743f-look.position.y)/ray.y);
            }
            point-=rig[3].position+new Vector3(0,.01f,.016f);
            float x=-point.x/.152f, y=-point.z/.095f;
            if (Mathf.Abs(x)>.5f || Mathf.Abs(y)>.5f || Mathf.Abs(point.y)>.022f)
            { writing=false; return; }
            Stroke(x,y);
        }

        public void Stroke(float x,float y)
        {
            Vector3 p=panel.TransformPoint(new Vector3((.06f-.70f*x)*.5976f,(.768f*y-.02f)*.33615f,.0018f));
            if (writing && (p-lastPoint).sqrMagnitude<.000002f) return;
            if (!writing || ink[currentLine].positionCount>=512)
            {
                currentLine=(currentLine+1)%ink.Length;
                ink[currentLine].positionCount=1;
                ink[currentLine].SetPosition(0,writing?lastPoint:p+Vector3.up*.00025f);
            }
            var line=ink[currentLine];
            int n=line.positionCount;
            line.positionCount=n+1;
            line.SetPosition(n,p);
            writing=true;
            lastPoint=p;
        }

        private void Rub()
        {
            var player=Networking.LocalPlayer;
            Vector3 center=ball.transform.position;
            Vector3 d;
            int hand=1;
            if (player.IsUserInVR())
            {
                d=player.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand).position-center;
                Vector3 left=player.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand).position-center;
                if (left.sqrMagnitude<d.sqrMagnitude) { hand=2; d=left; }
                if(d.sqrMagnitude>.0081f) { contact=0; return; }
            }
            else
            {
                var head=player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
                Vector3 aim=head.rotation*Vector3.forward;
                if (aim.y>=-.001f) { contact=0; return; }
                d=head.position+aim*((center.y-head.position.y)/aim.y)-center;
                if(d.sqrMagnitude>.0025f) { contact=0; return; }
            }
            Vector2 now=new Vector2(d.z,d.x);
            if (contact==hand) Spin(now-lastRub);
            lastRub=now;
            contact=hand;
        }

        public void Spin(Vector2 delta)
        {
            orbit.x+=delta.x*32;
            orbit.y+=delta.y*32;
            lcd.SetVector("_Orbit",orbit);
            ball.transform.Rotate(delta.x*1833,0,-delta.y*1833,Space.World);
        }

        public void _AdvanceDesk()
        {
            pending=false;
            int target = page>=4 ? page : 0;
            if (travel<=1) moving=target;
            float goal = target==0 ? 0 : moving==target ? 4 : 1;
            TrackLeads(goal!=travel);
            if (goal!=travel)
            {
                travel=Mathf.MoveTowards(travel,goal,Time.deltaTime*3.65f);
                Place();
            }
            if (playing) AnimateKeys();
            if (page==4 && holdingPen) Write();
            if (page==5 && travel==4 && !loose) Rub();
            if (movingLeads || playing || (page==4 && holdingPen) || (page==5 && !loose))Queue();
        }
    }
}
