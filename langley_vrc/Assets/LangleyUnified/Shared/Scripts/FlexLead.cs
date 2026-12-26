using UdonSharp;
using UnityEngine;
namespace Langley {
 [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
 public class FlexLead : UdonSharpBehaviour {
    public Transform plug;
    public Renderer jacket;
    public Langley.Unified.UnifiedMeterLeads simulation;
    public bool isMouse;
    public Vector3 origin;
    private Material wire;
    private Vector3 last;
    private bool active, queued;
    void Start(){if(simulation)return;wire=jacket.material;last=origin;Queue();}
    public void Begin(){if(simulation){if(isMouse)simulation.MouseBegin();else simulation.PadBegin();return;}active=true;Queue();}
    public void End(){if(simulation){if(isMouse)simulation.MouseEnd();else simulation.PadEnd();return;}active=false;Queue();}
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
        if((p-last).sqrMagnitude<1e-10f)return;
        if(p!=last)wire.SetVector("_Delta",delta);
        last=p;
    }
 }
}
