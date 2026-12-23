using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UdonSharpEditor;
using VRC.SDK3.Components;
using VRC.SDKBase;
using Object=UnityEngine.Object;

namespace Langley.Editor {
 public static partial class AssemblySetup {
    static Dictionary<string,RoomTool> tools=new Dictionary<string,RoomTool>();
    static AudioClip Clip(string name){
        if(name==null)return null;
        return AssetDatabase.LoadAssetAtPath<AudioClip>(Dir+name+".wav")??throw new Exception(name);
    }
    static AudioSource Audio(Transform t,float distance=.9f){
        var a=t.gameObject.AddComponent<AudioSource>();
        a.playOnAwake=false;a.spatialBlend=1;a.minDistance=.13f;a.maxDistance=distance;
        a.rolloffMode=AudioRolloffMode.Linear;a.volume=.39f;
        return a;
    }
    static BoxCollider Box(Transform t){
        var b=t.gameObject.AddComponent<BoxCollider>();
        var filters=t.GetComponentsInChildren<MeshFilter>(true);
        var bounds=filters[0].sharedMesh.bounds;
        foreach(var mf in filters){
            if(mf.transform.parent!=t)continue;
            bounds.Encapsulate(mf.sharedMesh.bounds);
        }
        b.center=bounds.center;b.size=Vector3.Max(bounds.size,Vector3.one*.009f);
        b.contactOffset=.0006f;
        return b;
    }
    static Renderer Panel(string key,int id,int mode,string tex=null){
        var r=items[key].Find("Part"+id).GetComponent<Renderer>();
        var mat=r.sharedMaterial;
        mat.SetFloat("_Mode",mode);
        if(tex!=null)mat.SetTexture("_Panel",AssetDatabase.LoadAssetAtPath<Texture2D>(Dir+tex+".png"));
        EditorUtility.SetDirty(mat);return r;
    }
    static RoomTool Tool(string k,string label,string down=null,string up=null){
        var t=items[k];var g=t.gameObject;
        g.layer=LayerMask.NameToLayer("Pickup");
        var b=Box(t);
        if(k=="Case"){b.size=new Vector3(.248f,.013f,.092f);b.center=Vector3.up*.0065f;}
        if(k=="Pouch"){b.center+=Vector3.up*.097f;b.size=new Vector3(.095f,.071f,.085f);}
        if(k=="Meter"){b.center=Vector3.up*.014f;b.size=new Vector3(.142f,.028f,.084f);}
        if(k=="Square"){b.size=new Vector3(.098f,.017f,.105f);b.center=new Vector3(-.045f,.008f,0);}
        var rb=g.AddComponent<Rigidbody>();rb.mass=.08f;rb.isKinematic=true;rb.useGravity=false;
        rb.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
        var grip=g.AddComponent<VRCPickup>();
        grip.InteractionText=label;grip.proximity=1.4f;grip.AutoHold=VRC_Pickup.AutoHoldMode.Yes;
        grip.allowManipulationWhenEquipped=true;
        var a=tools[k]=g.AddUdonSharpComponent<RoomTool>();
        a.body=rb;a.grip=grip;a.kind=k;a.rest=t.position;a.orientation=t.rotation;
        a.magnet=k=="Odd"||k=="Round"||k=="SquareMag";
        
        a.resetOnDrop=new[]{"Gamepad","Gemini","Tracker","Quest","Infrared"}.Contains(k);
        a.throwable=!a.resetOnDrop;
        a.axis=Vector3.up;
        if(down!=null){a.sound=Audio(t);a.down=Clip(down);a.up=Clip(up);}
        return a;
    }
    static void Socket(string key,string parent,bool locked=false){
        var a=tools[key];var p=tools[parent];
        p.insert=a;a.support=p;a.socket=Node("Seat "+key,p.transform);
        a.socket.SetPositionAndRotation(a.rest,a.orientation);
        a.docked=true;a.grip.pickupable=!locked;
    }
    static RoomTool Motion(string key,Vector3 pivot,float angle,Vector3 travel=default){
        var a=tools[key];
        a.pivot=pivot;a.degrees=angle;a.travel=travel;a.moving=items[key].Find("Part10");
        if(!a.moving)throw new Exception("No moving part "+key);
        return a;
    }
    static void Pickups(){
        tools.Clear();
        Tool("Gamepad","GameSir G7 SE");
        Tool("Gemini","Gemini 335");
        Tool("Quest","Quest 3 · 靠近面部佩戴");
        Tool("Tracker","SlimeVR · 按住开机").lamp=Panel("Tracker",10,1);
        Tool("Infrared","红外补光灯");Panel("Infrared",10,2);
        Tool("Meter","DM40C · 按住测量").lamp=Panel("Meter",1,5,"Voltage");
        Tool("TI84","TI-84 · 抽出滑盖","Calculator_SlideOff_01","Calculator_SnapOn_01").lamp=Panel("TI84",1,3,"Smile");
        Motion("TI84",default,0,Vector3.back*.108f);
        Tool("Cushion","条纹靠垫");
        Tool("Mannequin","裁缝人台");
        Tool("Scissors","裁缝剪刀","Scissors_Snip_01");
        Motion("Scissors",new Vector3(-.005f,0,-.022f),12);
        Tool("Tweezers","反作用镊子");
        Motion("Tweezers",new Vector3(-.05f,.005f,0),2.2f).axis=Vector3.forward;
        Tool("Case","卡尺盒 · 打开或合上","CaliperBox_Open_01","CaliperBox_Close_01");
        Motion("Case",new Vector3(0,.014f,.044f),108).axis=Vector3.right;
        Tool("Caliper","数显卡尺 · 0–150 mm");
        Motion("Caliper",default,0,Vector3.right*.15f);
        Socket("Caliper","Case");
        Tool("Square","组合角尺");
        var rule=items["Rule"]=Node("Rule",group);
        rule.SetPositionAndRotation(items["Square"].position,items["Square"].rotation);
        items["Square"].Find("Part10").SetParent(rule,false);
        Tool("Rule","钢直尺");Socket("Rule","Square");
        Tool("Basket1","镂空线篮");
        Tool("Basket2","镂空线篮");
        Tool("Bobbin","梭芯收纳盒");
        Socket("Basket2","Basket1");Socket("Bobbin","Basket2");
        Tool("Pins","珠针盘");Motion("Pins",default,0);
        Tool("Swatch","色卡座 · 转动","ColorSwatch_Click_01");
        Motion("Swatch",default,1);
        Tool("Lens","放大镜");
        Tool("Sleeve","外壳 · 弹出支架");
        Tool("Tray","支架 · 弹出螺丝刀","Screwdriver_TrayPopOut_01","Screwdriver_TrayPushIn_01");
        Tool("Driver","螺丝刀","Screwdriver_HandlePopOut_01","Screwdriver_HandlePushIn_01");
        Socket("Tray","Sleeve",true);Socket("Driver","Tray",true);
        Tool("Pouch","束口袋");
        Tool("Crimper","端子钳 · 按到底释放","Crimper_Ratchet_01","Crimper_Release_01");
        Motion("Crimper",new Vector3(-.021f,0,.009f),12);
        Tool("Stripper","剥线钳");Motion("Stripper",Vector3.forward*.041f,-7);
        Tool("Odd","异形磁铁");Tool("Round","圆形磁铁");Tool("SquareMag","方形磁铁");
        var magnets=tools.Values.Where(a=>a.magnet).ToArray();
        foreach(var m in magnets){m.magnets=magnets;m.body.mass=.006f;}
        Tool("Dragon","龙泡泡","BlueSwitch_Click_01");
        Motion("Dragon",default,0,Vector3.down*.0035f);
        Tool("Melon","星见雅 · 吃瓜");
        Motion("Melon",new Vector3(.008f,.026f,-.015f),-17,Vector3.up*.012f).axis=Vector3.right;
        Tool("RockA","晶洞");Tool("RockB","晶洞");Tool("Shell","白色海螺");
        var fox=GameObject.Find("P_WineFox");
        var holder=items["Fox"]=Node("Fox",group);
        holder.position=fox.GetComponent<Renderer>().bounds.center;
        var copy=Node("Part0",holder);
        copy.localScale=fox.transform.lossyScale;copy.rotation=fox.transform.rotation;copy.position=fox.transform.position;
        copy.gameObject.AddComponent<MeshFilter>().sharedMesh=fox.GetComponent<MeshFilter>().sharedMesh;
        copy.gameObject.AddComponent<MeshRenderer>().sharedMaterial=fox.GetComponent<Renderer>().sharedMaterial;
        fox.SetActive(false);PrefabUtility.RecordPrefabInstancePropertyModifications(fox);
        var fb=Tool("Fox","酒狐").GetComponent<BoxCollider>();
        fb.center=Vector3.zero;fb.size=copy.GetComponent<Renderer>().bounds.size;
        var quest=tools["Quest"];
        quest.spawn=GameObject.Find("Spawn").transform;
        var overlay=quest.overlay=GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(overlay.GetComponent<Collider>());
        overlay.name="Loading";overlay.transform.SetParent(group,false);overlay.transform.localScale=new Vector3(1.6f,.8f,1);
        var mat=new Material(Shader.Find("Unlit/Texture")){name="Loading",mainTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(Dir+"Loading.png")};
        overlay.GetComponent<Renderer>().sharedMaterial=Persist(mat,"Loading.mat");overlay.SetActive(false);
        foreach(var tool in tools.Values)UdonSharpEditorUtility.CopyProxyToUdon(tool);
        items["Caliper"].gameObject.SetActive(false);
        Debug.Log("Installed pickups "+tools.Count);
    }
 }
}
