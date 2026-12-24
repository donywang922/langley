using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UdonSharpEditor;
using Object=UnityEngine.Object;
namespace Langley.Editor {
 public static partial class AssemblySetup {
    static void Lead(string cable,Transform target,Vector3 end,bool soft=false,bool reverse=false){
        var t=items["Cable_"+cable];
        var a=t.gameObject.AddUdonSharpComponent<FlexLead>();
        a.plug=Node("Anchor "+cable,target);
        a.origin=a.plug.position=end;a.soft=soft;
        a.jacket=t.GetComponentInChildren<Renderer>();
        if(reverse)a.jacket.sharedMaterial.SetFloat("_Reverse",1);
        EditorUtility.SetDirty(a.jacket.sharedMaterial);
        UdonSharpEditorUtility.CopyProxyToUdon(a);
    }
    static Equipment Action(Transform t,string label,int mode){
        var a=t.gameObject.AddUdonSharpComponent<Equipment>();a.mode=mode;
        var u=UdonSharpEditorUtility.GetBackingUdonBehaviour(a);
        u.interactText=label;u.proximity=1.65f;
        return a;
    }
    static void Systems(){
        var keys=GameObject.Find("Desk Interaction").GetComponent<Workstation>().rig[0];
        Lead("键盘",keys,new Vector3(1.23002f,.75526f,.37848f));
        Lead("DeathAdder",items["Mouse"],new Vector3(.71526f,.7394f,.45629f),true);
        Lead("手柄",items["Gamepad"],new Vector3(.15597f,.75234f,.63699f),true,true);
        Lead("Gemini",items["Gemini"],new Vector3(.58657f,.1402f,1.84385f));
        Lead("红外灯",items["Infrared"],new Vector3(.55526f,.00561f,.2958f));
        Lead("TravelMouse",items["TravelMouse"],new Vector3(.09444f,.37284f,1.80894f));
        Lead("CompactKeys",items["CompactKeys"],new Vector3(.21196f,.38489f,1.84356f));
        var disk=Audio(items["Dell"],.72f);disk.clip=Clip("HDD_Idle_Loop");disk.loop=disk.playOnAwake=true;
        var stack=Node("Dell accessories",group);
        stack.position=new Vector3(.24f,.374f,1.78f);
        stack.gameObject.AddComponent<BoxCollider>().size=new Vector3(.23f,.052f,.46f);
        var d=Action(stack,"展开或收起便携屏",0);
        d.part=items["CompactKeys"];d.other=items["TravelMouse"];
        d.folded=items["Portable"].gameObject;d.unfolded=items["Unfold"].gameObject;
        Panel("Unfold",1,6,"Debian").sharedMaterial.SetFloat("_On",1);
        UdonSharpEditorUtility.CopyProxyToUdon(d);
        var notebook=items["Notebook"];Box(notebook);
        var n=Action(notebook,"打开或合上笔记本",1);
        n.part=Node("Lid",notebook);n.part.localPosition=new Vector3(0,.021f,.11f);
        notebook.Find("Part10").SetParent(n.part,true);
        n.screen=Panel("Notebook",11,4,"Mapping");n.screen.transform.SetParent(n.part,true);
        var cam=n.scanner=Node("Gemini RGB",items["Gemini"]).gameObject.AddComponent<Camera>();
        cam.enabled=false;cam.transform.localPosition=new Vector3(0,.132f,-.028f);cam.transform.localRotation=Quaternion.Euler(0,180,0);
        cam.nearClipPlane=.045f;cam.farClipPlane=8;cam.fieldOfView=64;
        cam.stereoTargetEye=StereoTargetEyeMask.None;cam.allowHDR=false;cam.allowMSAA=false;
        cam.cullingMask=~((1<<5)|(1<<12)|(1<<18)|(1<<19));
        cam.targetTexture=Persist(new RenderTexture(640,360,16){name="GeminiRGB"},"GeminiRGB.renderTexture");
        n.screen.sharedMaterial.SetTexture("_Live",cam.targetTexture);
        UdonSharpEditorUtility.CopyProxyToUdon(n);
        var power=Node("Machine power",items["Brother"]);
        power.localPosition=new Vector3(.192f,-.015f,-.036f);
        power.gameObject.AddComponent<BoxCollider>().size=new Vector3(.034f,.087f,.106f);
        var machine=Action(power,"缝纫机电源",2);
        machine.part=items["Brother"].Find("Part11");
        machine.screen=Panel("Brother",21,7);
        machine.pedal=items["Pedal"];machine.other=machine.pedal.Find("Part10");
        machine.speaker=Audio(power,2.1f);machine.motor=Audio(machine.part,2.1f);
        machine.motor.clip=Clip("SewingMachine_Run_Fast_Loop");machine.motor.loop=true;
        machine.onClip=Clip("SewingMachine_PowerOn_Full");machine.offClip=Clip("SewingMachine_SwitchOff");machine.stopClip=Clip("SewingMachine_Stop");
        UdonSharpEditorUtility.CopyProxyToUdon(machine);
        // The desk lightmaps still contain the old prop silhouettes. Keep colliders and lightmap data intact.
        foreach(var key in new[]{"ComputerDesk","SewingDesk","MonitorRiser"}){
            var source=GameObject.Find("Room Geometry").GetComponentsInChildren<MeshRenderer>().First(r=>r.name==key);
            var t=Node(key+" surface",group);
            t.SetPositionAndRotation(source.transform.position,source.transform.rotation);t.localScale=source.transform.lossyScale;
            t.gameObject.AddComponent<MeshFilter>().sharedMesh=source.GetComponent<MeshFilter>().sharedMesh;
            var mat=new Material(Shader.Find("Langley/Assembly")){name=key,mainTexture=source.sharedMaterial.mainTexture};
            t.gameObject.AddComponent<MeshRenderer>().sharedMaterial=Persist(mat,key+".mat");
            source.enabled=false;PrefabUtility.RecordPrefabInstancePropertyModifications(source);
        }
    }
    public static void Install(){
        Programs();
        var scene=EditorSceneManager.OpenScene(Scene);
        if(GameObject.Find(Group))throw new Exception("Already installed. Use Verify on an existing scene.");
        ReadMeshes();Replace();Pickups();Systems();Details();ConnectEvents();
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene))throw new Exception("Save failed");
        Verify();
    }
    static void ConnectEvents(){
        var leads=Object.FindObjectsOfType<FlexLead>(true);
        FlexLead For(Transform owner)=>leads.Single(l=>l.plug.parent==owner);
        void Bind(UdonSharp.UdonSharpBehaviour listener){
            UdonSharpEditorUtility.CopyProxyToUdon(listener);
            EditorUtility.SetDirty(listener);
            EditorUtility.SetDirty(UdonSharpEditorUtility.GetBackingUdonBehaviour(listener));
        }
        var desk=Object.FindObjectOfType<Workstation>();
        desk.keyboardLead=For(desk.rig[0]);desk.mouseLead=For(desk.parts[1]);Bind(desk);
        var portable=Object.FindObjectsOfType<Equipment>().Single(e=>e.mode==0);
        portable.keyboardLead=For(portable.part);portable.mouseLead=For(portable.other);Bind(portable);
        foreach(var lead in leads){
            var tool=lead.plug.parent.GetComponent<RoomTool>();
            if(tool){tool.lead=lead;Bind(tool);}
            else if(lead!=desk.keyboardLead && lead!=desk.mouseLead && lead!=portable.keyboardLead && lead!=portable.mouseLead)
                throw new Exception("Unbound cable "+lead.name+" "+lead.plug.parent.name);
        }
        var light=Object.FindObjectOfType<RoomLightSwitch>();
        light.listeners=Object.FindObjectsOfType<UdonSharp.UdonSharpBehaviour>(true)
            .Where(b=>b is OfficeChair || b is WindowHandle || b is Duvet || b is WallMirror || b is YoYo || b is Prism || b is WindowBlinds)
            .Select(b=>UdonSharpEditorUtility.GetBackingUdonBehaviour(b)).ToArray();
        if(light.listeners.Length<7 || light.listeners.Any(b=>!b))throw new Exception("Incomplete lighting listeners");
        Bind(light);
        Debug.Log("EVENT LINKS "+leads.Length+" cables, "+light.listeners.Length+" lighting");
    }
    public static void WireEvents(){
        Programs();
        var scene=EditorSceneManager.OpenScene(Scene);
        ConnectEvents();
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene))throw new Exception("Event wiring save failed");
        AssetDatabase.SaveAssets();
        Play();
    }
    public static void Verify(){
        var scene=EditorSceneManager.OpenScene(Scene);
        var root=GameObject.Find(Group);
        var all=root.GetComponentsInChildren<RoomTool>(true);
        foreach(var a in all){
            var u=UdonSharpEditorUtility.GetBackingUdonBehaviour(a);
            if(!u||!u.programSource||!a.grip||!a.body||!a.GetComponent<Collider>()||!u.publicVariables.TryGetVariableValue("kind",out string id)||id!=a.kind)
                throw new Exception("Pickup binding "+a.name);
        }
        if(all.Length<30||root.GetComponentsInChildren<FlexLead>().Length!=7||root.GetComponentsInChildren<Equipment>().Length!=3)throw new Exception("Incomplete assembly");
        foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true))
            if(!r.sharedMaterial || ShaderUtil.ShaderHasError(r.sharedMaterial.shader))throw new Exception("Material "+r.name);
        var station=Object.FindObjectOfType<Workstation>();
        if(station.parts[1].name!="Mouse"||station.parts[2].name!="Headset")throw new Exception("Lost desk reference");
        Preview();
        var laptop=root.GetComponentsInChildren<Equipment>().First(e=>e.mode==1);
        laptop.part.localRotation=Quaternion.Euler(108,0,0);
        laptop.scanner.Render();
        laptop.screen.sharedMaterial.SetFloat("_On",1);
        Shot("open",new Vector3(.97f,.43f,2.18f),new Vector3(.46f,.20f,2.19f),38);
        laptop.screen.sharedMaterial.SetFloat("_On",0);
        Debug.Log("ASSEMBLY VERIFIED pickups="+all.Length);
    }
 }
}
