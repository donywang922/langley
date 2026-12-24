using UdonSharp;
using UnityEngine;
namespace Langley {
 [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
 public class FlexLead : UdonSharpBehaviour {
    public Transform plug;
    public Renderer jacket;
    public bool soft;
    public Vector3 origin;
    private Material wire;
    private Vector3 offset,velocity,last;
    private bool active, queued;
    void Start(){wire=jacket.material;last=origin;Queue();}
    public void Begin(){active=true;Queue();}
    public void End(){active=false;Queue();}
    private void Queue(){
        if(queued)return;
        queued=true;
        SendCustomEventDelayedFrames(nameof(_Follow),1,VRC.Udon.Common.Enums.EventTiming.LateUpdate);
    }
    public void _Follow(){
        queued=false;
        if(active)Queue();
        Vector3 p=plug.position;
        Vector3 delta=p-origin;
        if((p-last).sqrMagnitude<1e-10f && offset.sqrMagnitude<1e-8f && velocity.sqrMagnitude<1e-8f)return;
        if(p!=last)wire.SetVector("_Delta",delta);
        if(soft){
            Queue();
            float dt=Mathf.Min(Time.deltaTime,.03f);
            velocity-=Vector3.ClampMagnitude(p-last,.15f)*6;
            velocity-=dt*(offset*110+velocity*10);
            offset=Vector3.ClampMagnitude(offset+velocity*dt,.115f);
            float sag=Mathf.Min(.127f,Mathf.Max(0,delta.y)*.45f);
            wire.SetVector("_Bend",offset-Vector3.up*sag);
        }
        last=p;
    }
 }
}
