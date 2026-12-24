using UnityEngine;
using UdonSharp;
using VRC.SDKBase;
using VRC.Udon.Common.Enums;

namespace Langley {
 [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
 public class RoomTool : UdonSharpBehaviour {
    public string kind;
    public Rigidbody body;
    public VRC_Pickup grip;
    public Transform moving, socket, spawn;
    public RoomTool insert, support;
    public RoomTool[] magnets;
    public Renderer lamp;
    public AudioSource sound;
    public AudioClip down, up;
    public GameObject overlay;
    public Vector3 rest, pivot, axis, travel;
    public Quaternion orientation;
    public float degrees;
    public bool docked, throwable, magnet, resetOnDrop;
    [HideInInspector] public bool held;
    [HideInInspector] public RoomTool attached;
    [HideInInspector] public int side;
    private bool pressing, latch, open, touched, lostPin, worn;
    [HideInInspector] public bool pulled;
    [HideInInspector] public float since;
    private float progress, lockUntil, wheel, flash, wearTime;
    private Vector3 prior, swing, velocity;
    private Vector3 previousPoint, releaseVelocity, releaseSpin;
    private Quaternion previousRotation;
    private float lastSample;
    private void SampleMotion(){
        float dt=Time.time-lastSample;
        Vector3 p=transform.TransformPoint(body.centerOfMass);
        if(dt<.001f){
            if((p-previousPoint).sqrMagnitude<1e-9f)return;
            dt=Mathf.Max(.008f,Time.deltaTime);
        }
        Quaternion q=transform.rotation;
        Quaternion d=q*Quaternion.Inverse(previousRotation);
        float f=1-Mathf.Exp(-dt*32);
        releaseVelocity=Vector3.Lerp(releaseVelocity,Vector3.ClampMagnitude((p-previousPoint)/dt,9),f);
        releaseSpin=Vector3.Lerp(releaseSpin,Vector3.ClampMagnitude(new Vector3(d.x,d.y,d.z)*(Mathf.Sign(d.w)*2/dt),24),f);
        previousPoint=p;previousRotation=q;lastSample=Time.time;
    }
    public Transform probeRed,probeBlack,spot;
    public Renderer leads;
    private float lift,nextRay;
    private void Focus(){
        if(Time.time<nextRay)return;
        nextRay=Time.time+(held?.033f:.3f);
        Vector3 center=transform.TransformPoint(new Vector3(-.02917f,.04094f,-.04851f));
        Vector3 normal=transform.TransformDirection(new Vector3(-.2571f,.8561f,-.4484f));
        Vector3 source=new Vector3(1.54f,2.43f,1.79f)-center;
        float dot=Mathf.Abs(Vector3.Dot(normal,source.normalized));
        RaycastHit hit;
        int mask=(1<<0)|(1<<11);
        if(dot>.32f && !Physics.Raycast(center,source.normalized,source.magnitude-.07f,mask,QueryTriggerInteraction.Ignore)
            && Physics.Raycast(center,-source.normalized,out hit,.6f,mask,QueryTriggerInteraction.Ignore)){
            spot.gameObject.SetActive(true);
            spot.SetPositionAndRotation(hit.point+hit.normal*.001f,Quaternion.LookRotation(-hit.normal));
            float size=.05f+.19f*Mathf.Abs(hit.distance-.14f);
            spot.localScale=new Vector3(size*dot,size,1);
        }else spot.gameObject.SetActive(false);
    }
    private void Swing(){
        float dt=Mathf.Min(.032f,Time.deltaTime);
        Vector3 delta=transform.position-prior;
        prior=transform.position;
        if(!held && lift==0){swing=velocity=Vector3.zero;return;}
        animating=true;
        lift=Mathf.MoveTowards(lift,held?1:0,dt*4);
        velocity-=Vector3.ClampMagnitude(delta,.08f)*7;
        velocity-=(swing*65+velocity*6)*dt;
        swing=Vector3.ClampMagnitude(swing+velocity*dt,.13f);
        if(kind=="Pouch"){
            Vector3 down=Vector3.Lerp(Vector3.down,transform.InverseTransformDirection((Vector3.down*.24f+swing).normalized),lift);
            Quaternion q=Quaternion.FromToRotation(Vector3.down,down);
            moving.localRotation=q;
            moving.localPosition=Vector3.up*.24f-q*Vector3.up*.24f;
            return;
        }
        Vector3 red=new Vector3(.09f,.006f,.069f),black=new Vector3(.084f,.006f,.047f);
        Vector3 pull=transform.InverseTransformDirection(Vector3.down*.255f+swing);
        Vector3 a=(pull+new Vector3(.084f,.039f,0)-red)*lift;
        Vector3 b=(pull*.86f+new Vector3(.066f,.04f,-.033f)-black)*lift;
        Quaternion turn=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(new Vector3(1,0,-.25f),pull),lift);
        probeRed.localPosition=red+a-turn*red;
        probeBlack.localPosition=black+b-turn*black;
        probeRed.localRotation=turn;probeBlack.localRotation=turn;
        leads.material.SetVector("_RedDrop",a);leads.material.SetVector("_BlackDrop",b);
    }
    private void Play(AudioClip clip){
        if(sound && clip)sound.PlayOneShot(clip);
    }
    private void Freeze(bool fixedPose){
        body.useGravity=!fixedPose;
        body.isKinematic=fixedPose;
    }
    private void Home(){
        if(throwable)GetComponent<Collider>().isTrigger=false;
        Freeze(true);
        attached=null;
        transform.SetPositionAndRotation(rest,orientation);
        prior=rest;
    }
    public override void OnPickup(){
        Wake();
        WakeParts();
        if(lead)lead.Begin();
        held=true;
        prior=transform.position;
        since=Time.time;
        attached=null;
        docked=false;
        pulled=true;
        lockUntil=Time.time+.18f;
        previousPoint=transform.TransformPoint(body.centerOfMass);
        previousRotation=transform.rotation;
        lastSample=Time.time;
        releaseVelocity=releaseSpin=Vector3.zero;
        if(throwable){
            GetComponent<Collider>().isTrigger=false;
            // ClientSim applies the hand impulse before OnDrop, while the grip is still connected.
            body.isKinematic=!grip.IsHeld;
            body.useGravity=false;
        }else Freeze(true);
    }
    public override void OnDrop(){
        Wake();
        WakeParts();
        if(lead)lead.End();
        held=false;
        pressing=false;
        if(kind=="Quest" && worn)return;
        if(resetOnDrop)Home();
        else if(socket && pulled && Vector3.Distance(transform.position,socket.position)<.065f)Seat();
        else if(throwable){
            SampleMotion();
            Freeze(false);
            // Resolve a deliberate close placement before the next physics step can separate the faces.
            if(magnet && Time.time>=lockUntil){
                Attraction();
                if(body.isKinematic)return;
            }
            if(body.velocity.sqrMagnitude<.015f)body.velocity=releaseVelocity;
            if(body.angularVelocity.sqrMagnitude<.015f)body.angularVelocity=releaseSpin;
            body.velocity=Vector3.ClampMagnitude(body.velocity,10);
            body.angularVelocity=Vector3.ClampMagnitude(body.angularVelocity,24);
            body.WakeUp();
        }
    }
    public void Seat(){
        if(!socket)return;
        Wake();WakeParts();
        pulled=false;
        if(held)grip.Drop();
        docked=true;
        GetComponent<Collider>().isTrigger=true;
        Freeze(true);
        grip.pickupable=kind!="Tray" && kind!="Driver";
        if(!grip.pickupable)GetComponent<Collider>().enabled=false;
        transform.SetPositionAndRotation(socket.position,socket.rotation);
        Play(up);
    }
    public void Eject(){
        if(!docked)return;
        Wake();WakeParts();
        docked=false;
        pulled=false;
        grip.pickupable=true;
        GetComponent<Collider>().enabled=true;
        GetComponent<Collider>().isTrigger=true;
        since=Time.time;
        Play(down);
    }
    public override void OnPickupUseDown(){
        pressing=true;
        if(kind=="Sleeve"||kind=="Tray")insert.Eject();
        if(kind=="Case"){
            open=!open;
            if(open){
                insert.gameObject.SetActive(true);
                insert.Seat();
            }else{
                if(insert.held)insert.grip.Drop();
                insert.gameObject.SetActive(false);
            }
            Play(open?down:up);
        }
        if(kind=="Swatch"){wheel+=45;Play(down);}
        if(kind=="Scissors"||kind=="Dragon"||kind=="TI84")Play(down);
    }
    public override void OnPickupUseUp(){
        pressing=false;
        if(kind=="TI84")Play(up);
    }
    private void Attraction(){
        if(held||Time.time<lockUntil)return;
        if(attached){
            transform.SetPositionAndRotation(attached.transform.position+attached.transform.up*(side*.0092f),attached.transform.rotation);
            return;
        }
        if(Vector3.Distance(transform.position,rest)<.024f && !body.isKinematic){
            Home();
            return;
        }
        if(body.isKinematic)return;
        for(int i=0;i<magnets.Length;i++){
            RoomTool m=magnets[i];
            if(m==this || m.attached==this || (m.attached && m.attached.attached==this))continue;
            if(Vector3.Distance(m.transform.position,transform.position)>.043f)continue;
            int face=Vector3.Dot(transform.position-m.transform.position,m.transform.up)>0?1:-1;
            for(int j=0;j<magnets.Length;j++){
                RoomTool other=magnets[j];
                if(other.attached==m && other.side==face)face=-face;
                if(m.attached==other && m.side==face)face=-face;
                if(other.attached==this && other.side==-face)face=-face;
            }
            bool full=false;
            for(int j=0;j<magnets.Length;j++){
                RoomTool other=magnets[j];
                if(other.attached==m && other.side==face)full=true;
                if(m.attached==other && m.side==face)full=true;
                if(other.attached==this && other.side==-face)full=true;
            }
            if(full)continue;
            attached=m;side=face;
            GetComponent<Collider>().isTrigger=true;
            Freeze(true);
            transform.SetPositionAndRotation(m.transform.position+m.transform.up*(side*.0092f),m.transform.rotation);
            break;
        }
    }
    private void Wear(){
        var player=Networking.LocalPlayer;
        if(!Utilities.IsValid(player))return;
        var head=player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
        if(!worn && held && Vector3.Distance(head.position,transform.position)<.16f){
            worn=true;wearTime=Time.time;grip.Drop();overlay.SetActive(true);
        }
        if(!worn)return;
        overlay.transform.SetPositionAndRotation(head.position+head.rotation*Vector3.forward*.24f,head.rotation);
        if(Time.time-wearTime>1.7f){
            worn=false;overlay.SetActive(false);Home();
            player.TeleportTo(spawn.position,spawn.rotation);
        }
    }
    private float Depth(){
        float value=pressing?1:0;
        if(held && Utilities.IsValid(Networking.LocalPlayer) && Networking.LocalPlayer.IsUserInVR()){
            float trigger=grip.currentHand==VRC_Pickup.PickupHand.Left?
                Input.GetAxisRaw("Oculus_CrossPlatform_PrimaryIndexTrigger"):
                Input.GetAxisRaw("Oculus_CrossPlatform_SecondaryIndexTrigger");
            if(trigger>.025f)value=trigger;
        }
        return Mathf.Clamp01(value);
    }
    // A pending callback belongs to this pickup, even across a quick drop/regrab.
    private bool queued, watching, animating, handContact, hasAction;
    public FlexLead lead;
    private void Start(){
        hasAction=moving || socket || magnet || spot || lamp || overlay;
        handContact=kind=="Dragon" && Utilities.IsValid(Networking.LocalPlayer) && Networking.LocalPlayer.IsUserInVR();
        if(handContact || spot)Wake();
    }
    public void Wake(){
        if(queued)return;
        queued=true;
        SendCustomEventDelayedFrames(nameof(_Tick),1,EventTiming.LateUpdate);
    }
    private void WakeParts(){
        if(insert && insert.gameObject.activeInHierarchy){
            insert.Wake();
            if(insert.insert)insert.insert.Wake();
        }
        if(magnet) for(int i=0;i<magnets.Length;i++)magnets[i].Wake();
    }
    private bool InMotion(RoomTool tool){
        return tool.held || (!tool.body.isKinematic && !tool.body.IsSleeping());
    }
    private bool Following(){
        // The longest stack is three pieces. A stationary middle piece can
        // still be driven by the handle at the other end.
        if(socket && (docked || !pulled)){
            if(!docked && Time.time-since<.2f)return true;
            if(InMotion(support))return true;
            if(support.socket && (support.docked || !support.pulled)){
                if(!support.docked && Time.time-support.since<.2f)return true;
                return InMotion(support.support);
            }
        }
        if(attached)return InMotion(attached) || (attached.attached && InMotion(attached.attached));
        // A loose sleeping magnet/insert must still notice the other half being brought to it.
        if(!body.isKinematic){
            if(socket && kind!="Caliper" && (InMotion(support) || (support.docked && support.support && InMotion(support.support))))return true;
            if(magnet)for(int i=0;i<magnets.Length;i++)if(magnets[i]!=this && InMotion(magnets[i]))return true;
        }
        return false;
    }
    public void _Watch(){
        watching=false;
        if(!gameObject.activeInHierarchy || queued)return;
        if(spot){nextRay=0;Focus();}
        if(!body.isKinematic){
            if(transform.position.y<-.45f){Home();return;}
            if(!body.IsSleeping()){Wake();WakeParts();return;}
        }
        Watch();
    }
    private void Watch(){
        if(watching || (!spot && body.isKinematic))return;
        watching=true;
        SendCustomEventDelayedSeconds(nameof(_Watch),.3f);
    }
    public void _Tick(){
        queued=false;
        if(!gameObject.activeInHierarchy)return;
        animating=false;
        if(held && throwable)SampleMotion();
        if(!held && !body.isKinematic && transform.position.y<-.45f)Home();
        if(hasAction)Animate();
        if(held || worn || animating || handContact || (!body.isKinematic && !body.IsSleeping()) ||
           ((socket || magnet) && Following()))Wake();
        else Watch();
    }
    private void Animate(){
        if(magnet){Attraction();return;}
        if(socket && !held){
            if(docked){
                transform.SetPositionAndRotation(socket.position,socket.rotation);
            }else if(!pulled){
                float t=Mathf.Clamp01((Time.time-since)*6);
                transform.SetPositionAndRotation(socket.position+socket.up*(t*.095f),socket.rotation);
            }else if(kind!="Caliper" && Time.time>lockUntil && Vector3.Distance(transform.position,socket.position)<.045f)Seat();
        }
        if(kind=="Quest" && (held||worn)){Wear();return;}
        if(kind=="Pins" && held && !lostPin && Time.time-since>4){moving.gameObject.SetActive(false);lostPin=true;}
        if(kind=="Tracker" || kind=="Meter"){
            bool on=held&&pressing;
            if(kind=="Tracker")on=on && Time.time% .6f<.28f;
            if(lamp && on!=(flash>0)){lamp.material.SetFloat("_On",on?1:0);flash=on?1:0;}
        }
        if(spot){Focus();return;}
        if(kind=="Pouch"||kind=="Meter"){Swing();return;}
        if(!moving || kind=="Pins")return;
        if(!held && progress==0 && kind!="Dragon" && kind!="Case" && kind!="Swatch")return;
        if(kind=="Case" && progress==(open?1:0))return;
        if(kind=="Swatch" && progress==wheel)return;
        float goal=kind=="Case"?(open?1:0):kind=="Swatch"?wheel:Depth();
        if(kind=="Dragon" && !held && Utilities.IsValid(Networking.LocalPlayer)){
            Vector3 top=transform.position+transform.up*.056f;
            var player=Networking.LocalPlayer;
            bool contact=player.IsUserInVR() && Vector3.Dot(transform.up,Vector3.up)>.93f &&
              (Vector3.Distance(top,player.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand).position)<.055f ||
               Vector3.Distance(top,player.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand).position)<.055f);
            if(contact&&!touched)Play(down);
            touched=contact;goal=contact?1:0;
        }
        if(kind=="Crimper"){
            if(!latch){
                if(pressing && goal>.99f)goal=progress+Time.deltaTime*1.5f;
                goal=Mathf.Max(progress,Mathf.Min(1,goal));
                if(progress>=.999f){latch=true;Play(up);}
            }else if(!pressing){goal=0;if(progress<=.001f)latch=false;}
        }
        float old=progress;
        progress=Mathf.MoveTowards(progress,goal,Time.deltaTime*(kind=="Crimper"?1.7f:6));
        if(kind=="Crimper" && (int)(progress*5)>(int)(old*5))Play(down);
        if(kind=="Swatch")progress=Mathf.MoveTowards(old,wheel,Time.deltaTime*260);
        
        animating=progress!=goal;
        if(old==progress && (kind!="Melon" || progress==0))return;
        if(kind=="TI84" && (old<.5f)!=(progress<.5f)){
            if(old<.5f && progress>=.5f)lamp.material.SetFloat("_Begin",Time.time);
            lamp.material.SetFloat("_On",progress>=.5f?1:0);
        }
        float amount=kind=="Melon"?progress*(.78f+.22f*Mathf.Sin(Time.time*11)):progress;
        Quaternion turn=Quaternion.AngleAxis(degrees*amount,axis);
        moving.localRotation=turn;
        moving.localPosition=pivot-turn*pivot+travel*amount;
    }
 }
}
