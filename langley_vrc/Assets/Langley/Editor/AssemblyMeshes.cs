using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UdonSharpEditor;
using Object=UnityEngine.Object;

namespace Langley.Editor {
public static partial class AssemblySetup {
 const string Dir=Root+"Assembly/";
 const string Group="Room Assembly";
 static Dictionary<string,Transform> items=new Dictionary<string,Transform>();
 static Transform group;
 static Transform Node(string name,Transform parent){
    var g=new GameObject(name).transform;
    g.SetParent(parent,false);
    return g;
 }
 static string Text(BinaryReader r){
    var b=new List<byte>();
    byte c;
    while((c=r.ReadByte())!=0)b.Add(c);
    return System.Text.Encoding.UTF8.GetString(b.ToArray());
 }
 static Vector3 V(BinaryReader r)=>new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
 static T Persist<T>(T obj,string path) where T:Object {
    var old=AssetDatabase.LoadAssetAtPath<T>(Dir+path);
    if(!old){AssetDatabase.CreateAsset(obj,Dir+path);return obj;}
    EditorUtility.CopySerialized(obj,old);
    Object.DestroyImmediate(obj);
    EditorUtility.SetDirty(old);
    return old;
 }
 static Material MaterialFor(string key,string tex,string slot,Vector3 color,int id){
    bool cable=key.StartsWith("Cable_"),rock=key.StartsWith("Rock");
    bool plastic=slot.Contains("ClearPlastic");
    string shader=cable?"Langley/Flex":rock?"Langley/Quartz":key=="Lens" && id==1?"Langley/Optic":plastic?"Standard":"Langley/Assembly";
    var m=new Material(Shader.Find(shader));
    if(tex!=""){
        var t=AssetDatabase.LoadAssetAtPath<Texture2D>(Dir+tex+".png");
        if(!t) throw new Exception("Missing "+tex);
        m.mainTexture=t;
    }else m.color=new Color(color.x,color.y,color.z).gamma;
    if(cable){
        m.color=slot.Contains("米白")?new Color(.91f,.88f,.82f):new Color(.115f,.11f,.12f);
        m.SetFloat("_Braid",tex==""?0:1);
    }
    if(shader=="Standard"||shader=="Langley/Assembly"){
        m.SetFloat("_Glossiness",key=="Mat"?.72f:.33f);
        if(plastic){
            m.SetFloat("_Mode",3);m.SetInt("_SrcBlend",1);m.SetInt("_DstBlend",10);
            m.SetInt("_ZWrite",0);m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.SetOverrideTag("RenderType","Transparent");m.renderQueue=3000;
            m.color=new Color(.86f,.88f,.89f,.23f);
        }
        if(key=="Gamepad"&&id==10){m.SetColor("_Glow",Color.white*2);}
    }
    m.name=key+"_"+id;
    return Persist(m,m.name+".mat");
 }
 static void ReadMeshes(){
    items.Clear();
    group=Node(Group,null);
    using var r=new BinaryReader(File.OpenRead(W+"parts.bin"));
    int count=r.ReadInt32();
    for(int i=0;i<count;i++){
        string k=Text(r);
        var t=items[k]=Node(k,group);
        t.position=V(r);
        var q=V(r);t.rotation=new Quaternion(q.x,q.y,q.z,r.ReadSingle());
        int n=r.ReadInt32();
        for(int j=0;j<n;j++){
            int id=r.ReadInt32();
            string tex=Text(r),slot=Text(r);
            var mat=MaterialFor(k,tex,slot,V(r),id);
            int size=r.ReadInt32();
            var v=new Vector3[size];var norm=new Vector3[size];var uv=new Vector2[size];var c=new Color[size];
            for(int a=0;a<size;a++){
                v[a]=V(r);norm[a]=V(r);uv[a]=new Vector2(r.ReadSingle(),r.ReadSingle());
                var col=V(r);c[a]=new Color(col.x,col.y,col.z);
            }
            int[] tri=new int[r.ReadInt32()];
            Buffer.BlockCopy(r.ReadBytes(4*tri.Length),0,tri,0,4*tri.Length);
            var mesh=new Mesh{name=k+"_"+id};
            if(size>65534)mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices=v;mesh.normals=norm;mesh.uv=uv;
            if(k.StartsWith("Cable")||k.StartsWith("Rock"))mesh.colors=c;
            mesh.triangles=tri;
            if(k.StartsWith("Cable")){var b=mesh.bounds;b.Expand(3);mesh.bounds=b;}
            var p=Node("Part"+id,t);
            p.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh=Persist(mesh,mesh.name+".asset");
            p.gameObject.AddComponent<MeshRenderer>().sharedMaterial=mat;
            if(k=="Lens"&&id==1)mat.SetVector("_Center",mesh.bounds.center);
        }
    }
    if(r.BaseStream.Position!=r.BaseStream.Length)throw new Exception("Unexpected mesh data");
 }
 static void Replace(){
    items["Unfold"].gameObject.SetActive(false);
    var desk=GameObject.Find("Desk Interaction").GetComponent<Workstation>();
    var devices=GameObject.Find("DeskDevices").transform;
    foreach(Transform t in devices){
        string k=t.name;
        if(k=="DeathAdder"||k=="G432"||k=="GameSir"||k=="Sakura"||
           (k.StartsWith("P_")&&!k.StartsWith("P_Key")&&!new[]{"P_WineFox","P_MarkerBox","P_Boom","P_Ball","P_Stylus","P_Pads"}.Contains(k))){
            t.gameObject.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(t.gameObject);
        }
    }
    foreach(int i in new[]{1,2}){
        var t=items[i==1?"Mouse":"Headset"];
        desk.parts[i]=t;
        var p=desk.rig[i];p.position=t.position;
        var box=p.GetComponentInChildren<BoxCollider>();
        var b=t.GetComponentInChildren<Renderer>().bounds;
        if(i==2){
            p.Find("Desk contact").gameObject.SetActive(false);
            box.transform.position=b.center;
            box.size=b.size;
        }else{
            box.center=b.center-p.position;box.size=b.size;
            var sensor=p.Find("Optical sensor");
            if(sensor)sensor.localRotation=Quaternion.Euler(0,-164,0)*Quaternion.Euler(-90,0,0);
        }
    }
    UdonSharpEditorUtility.CopyProxyToUdon(desk);
    var y=Object.FindObjectOfType<YoYo>();
    y.home=new Vector3(.347f,.7715f,1.476f);y.transform.position=y.home;
    UdonSharpEditorUtility.CopyProxyToUdon(y);
    foreach(var pair in new[]{("PadPlug","Gamepad"),("CameraPlug","Gemini"),("KeyPlug","Huntsman Pivot")})
        items[pair.Item1].SetParent(items.TryGetValue(pair.Item2,out var p)?p:desk.rig[0],true);
 }
 static void Shot(string name,Vector3 pos,Vector3 target,float angle){
    var cam=Node("Preview",null).gameObject.AddComponent<Camera>();
    cam.transform.position=pos;cam.transform.LookAt(target);cam.fieldOfView=angle;cam.nearClipPlane=.015f;
    var rt=RenderTexture.GetTemporary(1280,800,24);
    var last=RenderTexture.active;
    cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
    var img=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
    img.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);img.Apply();
    File.WriteAllBytes(W+name+".jpg",img.EncodeToJPG(93));
    RenderTexture.active=last;cam.targetTexture=null;RenderTexture.ReleaseTemporary(rt);
    Object.DestroyImmediate(img);Object.DestroyImmediate(cam.gameObject);
 }
 static void Preview(){
    Shot("desk",new Vector3(.91f,1.47f,1.38f),new Vector3(.75f,.974f,.27f),49);
    Shot("sew",new Vector3(1.18f,1.59f,2.04f),new Vector3(.21f,.82f,2.06f),48);
    Shot("tools",new Vector3(.68f,1.17f,2.26f),new Vector3(.28f,.81f,2.26f),44);
    Shot("floor",new Vector3(1.22f,.76f,2.37f),new Vector3(.35f,.19f,2.06f),53);
 }
}}
