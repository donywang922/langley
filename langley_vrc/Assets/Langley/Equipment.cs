using UnityEngine;
using UdonSharp;
using VRC.SDKBase;

namespace Langley {
 [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
 public class Equipment : UdonSharpBehaviour {
    public int mode;
    public Transform part,other,pedal;
    public GameObject folded,unfolded;
    public Camera scanner;
    public Renderer screen;
    public AudioSource speaker,motor;
    public AudioClip onClip,offClip,stopClip;
    private bool power,running;
    private float start,amount;
    private Vector3 first,second;
    private void Start(){
        first=part.position;
        if(other)second=other.position;
    }
    public override void Interact(){
        power=!power;
        start=Time.time;
        if(mode==1)scanner.enabled=power;
        if(mode==2){
            speaker.Stop();
            speaker.clip=power?onClip:offClip;
            speaker.Play();
        }
    }
    private bool Step(Vector3 world){
        Vector3 p=pedal.InverseTransformPoint(world);
        return Mathf.Abs(p.x)<.072f && Mathf.Abs(p.z)<.12f && p.y<.095f && p.y>-.025f;
    }
    private void Update(){
        float dt=Time.deltaTime;
        if(mode==2){
            bool ready=power && Time.time-start>onClip.length;
            bool pushed=false;
            var player=Networking.LocalPlayer;
            if(Utilities.IsValid(player)){
                pushed=Step(player.GetBonePosition(HumanBodyBones.LeftFoot))||
                  Step(player.GetBonePosition(HumanBodyBones.RightFoot))||Step(player.GetPosition());
            }
            if(running!=(pushed && ready)){
                running=pushed && ready;
                if(running)motor.Play();
                else{motor.Stop();speaker.PlayOneShot(stopClip);}
            }
            amount=Mathf.MoveTowards(amount,pushed?1:0,dt*8);
            other.localRotation=Quaternion.Euler(amount*7,0,0);
            float stroke=running?.5f+.5f*Mathf.Sin(Time.time*49):power&&!ready?Mathf.Pow(Mathf.Sin((Time.time-start)*6),2):0;
            part.localPosition=Vector3.down*(.015f*stroke);
            screen.material.SetFloat("_On",power?1:0);
            return;
        }
        float goal=power?1:0;
        if(amount==goal)return;
        amount=Mathf.MoveTowards(amount,goal,dt*1.35f);
        float f=Mathf.SmoothStep(0,1,amount);
        if(mode==1){
            part.localRotation=Quaternion.Euler(108*f,0,0);
            screen.material.SetFloat("_On",f);
        }else{
            float slide=Mathf.SmoothStep(0,1,Mathf.Min(1,f*1.4f));
            Vector3 arc=Vector3.up*(Mathf.Sin(Mathf.PI*slide)*.097f);
            part.position=Vector3.Lerp(first,new Vector3(.447f,.003f,1.719f),slide)+arc;
            other.position=Vector3.Lerp(second,new Vector3(.445f,.003f,1.409f),slide)+arc;
            folded.SetActive(f<.66f);
            unfolded.SetActive(f>=.66f);
        }
    }
 }
}
