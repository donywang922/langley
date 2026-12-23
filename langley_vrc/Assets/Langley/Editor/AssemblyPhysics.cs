using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UdonSharpEditor;
using VRC.SDKBase;
using Object=UnityEngine.Object;

namespace Langley.Editor {
 public static partial class AssemblySetup {
    const string TempPath="../.work/physics/";
    static void Record(Object o){
        EditorUtility.SetDirty(o);
        if(PrefabUtility.IsPartOfPrefabInstance(o))PrefabUtility.RecordPrefabInstancePropertyModifications(o);
    }
    static PhysicMaterial Surface(string name,float friction){
        return Persist(new PhysicMaterial(name){
            dynamicFriction=friction,staticFriction=Mathf.Min(1,friction+.12f),
            frictionCombine=PhysicMaterialCombine.Maximum,bounciness=0,
            bounceCombine=PhysicMaterialCombine.Minimum},name+".physicMaterial");
    }
    static void Contact(Collider c,PhysicMaterial mat){
        c.contactOffset=.00035f;
        c.sharedMaterial=mat;
        Record(c);
    }
    static void Rug(Transform geometry,PhysicMaterial carpet){
        var old=geometry.GetComponentsInChildren<MeshRenderer>(true).Single(r=>r.name=="EntryMat");
        old.gameObject.SetActive(false);Record(old.gameObject);
        var t=geometry.Find("EntryStar")??Node("EntryStar",geometry);
        t.position=new Vector3(2.66f,0,3.624f);
        using var r=new BinaryReader(File.OpenRead(TempPath+"mat.bin"));
        int n=r.ReadInt32(),count=r.ReadInt32();
        var v=new Vector3[n];var normals=new Vector3[n];var uv=new Vector2[n];
        for(int i=0;i<n;i++){v[i]=V(r);normals[i]=V(r);uv[i]=new Vector2(r.ReadSingle(),r.ReadSingle());}
        var tri=new int[count];Buffer.BlockCopy(r.ReadBytes(count*4),0,tri,0,count*4);
        var mesh=new Mesh{name="EntryStar",vertices=v,normals=normals,uv=uv,triangles=tri};
        var mf=t.GetComponent<MeshFilter>()?t.GetComponent<MeshFilter>():t.gameObject.AddComponent<MeshFilter>();
        mf.sharedMesh=Persist(mesh,"EntryStar.asset");
        var renderer=t.GetComponent<MeshRenderer>()?t.GetComponent<MeshRenderer>():t.gameObject.AddComponent<MeshRenderer>();
        var mat=new Material(Shader.Find("Standard")){name="EntryStar",mainTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(Dir+"EntryStar.png")};
        if(!mat.mainTexture)throw new Exception("Missing rug artwork");
        mat.SetFloat("_Glossiness",.1f);renderer.sharedMaterial=Persist(mat,"EntryStar.mat");
        renderer.receiveGI=ReceiveGI.LightProbes;
        var box=t.GetComponent<BoxCollider>()?t.GetComponent<BoxCollider>():t.gameObject.AddComponent<BoxCollider>();
        box.center=new Vector3(0,.00165f,-.192f);box.size=new Vector3(.8f,.0033f,.416f);
        Contact(box,carpet);
    }
    static void BedSwitch(Transform geometry,GameObject[] bed){
        var mark=GameObject.Find("Duvet ink").transform;
        var t=group.Find("Bed collision")??Node("Bed collision",group);
        t.position=mark.position-Vector3.right*.125f;
        t.rotation=mark.rotation;
        var box=t.GetComponent<BoxCollider>()?t.GetComponent<BoxCollider>():t.gameObject.AddComponent<BoxCollider>();
        box.size=new Vector3(.096f,.064f,.012f);box.isTrigger=true;box.center=Vector3.back*.006f;
        var a=t.GetComponent<BedCollision>()?t.GetComponent<BedCollision>():t.gameObject.AddUdonSharpComponent<BedCollision>();
        a.solids=bed;
        a.solidIcon=AssetDatabase.LoadAssetAtPath<Texture2D>(Dir+"BedSolid.png");
        a.passIcon=AssetDatabase.LoadAssetAtPath<Texture2D>(Dir+"BedPass.png");
        if(!a.ink){
            var ink=GameObject.CreatePrimitive(PrimitiveType.Quad);ink.name="Bed ink";
            Object.DestroyImmediate(ink.GetComponent<Collider>());
            ink.transform.SetParent(t,false);ink.transform.localScale=new Vector3(.096f,.064f,1);
            a.ink=ink.GetComponent<Renderer>();a.ink.shadowCastingMode=ShadowCastingMode.Off;
        }
        a.ink.sharedMaterial=Persist(new Material(Shader.Find("Langley/LidInk")){name="BedInk",mainTexture=a.solidIcon},"BedInk.mat");
        UdonSharpEditorUtility.CopyProxyToUdon(a);
        var u=UdonSharpEditorUtility.GetBackingUdonBehaviour(a);
        u.interactText="床 · 切换穿行";u.proximity=2;Record(u);
    }
    static void Hull(RoomTool a,PhysicMaterial mat){
        var box=a.GetComponent<BoxCollider>();
        if(!box)return;
        // Use extreme points of the visible mesh, so the corners of a rotated bounding box do not hold it up.
        var verts=a.GetComponentsInChildren<MeshFilter>().Where(f=>f.name.StartsWith("Part"))
            .SelectMany(f=>f.sharedMesh.vertices.Select(v=>a.transform.InverseTransformPoint(f.transform.TransformPoint(v)))).ToArray();
        var hull=new List<Vector3>();
        for(int x=-2;x<=2;x++)for(int y=-2;y<=2;y++)for(int z=-2;z<=2;z++){
            if(Math.Max(Math.Abs(x),Math.Max(Math.Abs(y),Math.Abs(z)))!=2)continue;
            var axis=new Vector3(x,y,z);
            float max=float.NegativeInfinity;Vector3 p=default;
            foreach(var v in verts){float d=Vector3.Dot(v,axis);if(d>max){max=d;p=v;}}
            if(!hull.Contains(p))hull.Add(p);
        }
        if(hull.Count<4)return;
        var triangles=new List<int>();
        for(int i=2;i<hull.Count;i++){triangles.Add(0);triangles.Add(i-1);triangles.Add(i);}
        var mesh=new Mesh{name="Hull_"+a.kind,vertices=hull.ToArray(),triangles=triangles.ToArray()};
        Object.DestroyImmediate(box);
        var col=a.gameObject.AddComponent<MeshCollider>();
        col.convex=true;col.sharedMesh=Persist(mesh,mesh.name+".asset");Contact(col,mat);
    }
    static void PickupPhysics(VRC_Pickup pickup,PhysicMaterial grip){
        var b=pickup.GetComponent<Rigidbody>();
        b.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
        b.drag=.14f;b.angularDrag=2.4f;
        b.interpolation=RigidbodyInterpolation.Interpolate;
        b.maxAngularVelocity=24;
        pickup.ThrowVelocityBoostScale=Mathf.Clamp(.24f*b.mass,.001f,.1f);
        foreach(var c in b.GetComponents<Collider>())Contact(c,grip);
        Record(b);Record(pickup);
    }
    public static void ConfigurePhysics(){
        Programs();
        var scene=EditorSceneManager.OpenScene(Scene);
        var geometry=GameObject.Find("Room Geometry").transform;
        group=GameObject.Find(Group).transform;
        var carpet=Surface("Plush",.86f);var grip=Surface("Grip",.54f);
        var furniture=Surface("Furniture",.49f);
        var renderers=geometry.GetComponentsInChildren<MeshRenderer>(true);
        foreach(var r in renderers.Where(r=>r.name=="P_SpoolMount")){
            r.gameObject.SetActive(false);Record(r.gameObject);
        }
        Rug(geometry,carpet);
        GameObject Part(string name)=>renderers.Single(r=>r.name==name).gameObject;
        var floor=Part("CarpetFloor");
        var original=floor.GetComponent<MeshCollider>();original.enabled=false;Record(original);
        var flat=floor.GetComponent<BoxCollider>()?floor.GetComponent<BoxCollider>():floor.AddComponent<BoxCollider>();
        var bounds=floor.GetComponent<Renderer>().bounds;
        var unit=floor.transform.lossyScale;
        flat.center=floor.transform.InverseTransformPoint(new Vector3(1.57f,-.04f,1.82f));
        flat.size=new Vector3(3.14f/Mathf.Abs(unit.x),.08f/Mathf.Abs(unit.y),3.64f/Mathf.Abs(unit.z));
        Contact(flat,carpet);
        if(Mathf.Abs(flat.bounds.max.y)>.0001f||flat.bounds.size.z<3.63f)throw new Exception("Floor orientation "+flat.bounds);
        Debug.Log("Carpet top before "+bounds.max.y+" now "+flat.bounds.max.y);
        var bed=new[]{Part("BedFrame"),Part("Mattress")};
        foreach(var g in bed){g.layer=0;Record(g);Contact(g.GetComponent<Collider>(),furniture);}
        foreach(var k in new[]{"ComputerDesk","SewingDesk","MonitorRiser","DrawerCabinet"}){
            var g=Part(k);g.layer=17;Record(g);Contact(g.GetComponent<Collider>(),furniture);
            var copy=group.Find(k+" surface");
            if(copy){copy.gameObject.SetActive(false);var r=g.GetComponent<MeshRenderer>();r.enabled=true;Record(r);}
        }
        BedSwitch(geometry,bed);
        foreach(var a in group.GetComponentsInChildren<RoomTool>(true)){
            a.throwable=!a.resetOnDrop;
            if(new[]{"Cushion","Dragon","Shell","Melon","RockA","RockB","Mannequin","Fox","Lens","Crimper","Stripper","Tweezers","Odd","Round","Scissors"}.Contains(a.kind))Hull(a,grip);
            var c=a.GetComponent<Collider>();
            if(a.kind=="Pouch"){
                var b=(BoxCollider)c;b.size=new Vector3(.165f,.272f,.124f);b.center=Vector3.up*.136f;
            }
            if(a.kind=="Pins"||a.kind=="Rule"||a.kind=="Bobbin"){
                var b=(BoxCollider)c;var m=a.transform.GetComponentInChildren<MeshFilter>().sharedMesh.bounds;
                b.size=m.size;b.center=m.center;
            }
            if(a.kind=="Case"){var b=(BoxCollider)c;b.size=new Vector3(.248f,.026f,.092f);b.center=Vector3.up*.013f;}
            if(a.kind=="SquareMag"){var b=(BoxCollider)c;b.size=new Vector3(.022f,.009f,.022f);}
            if(a.docked)c.isTrigger=true;
            if(a.throwable)PickupPhysics(a.grip,grip);
            UdonSharpEditorUtility.CopyProxyToUdon(a);
        }
        PickupPhysics(Object.FindObjectOfType<Workstation>().ball,grip);
        PickupPhysics(Object.FindObjectOfType<Prism>().grip,grip);
        foreach(var k in new[]{"Dell","NotebookBox","Corner","Refill0","Refill1","Refill2","Refill3","Ikea"}){
            var p=group.Find(k);p.gameObject.layer=17;
            Contact(p.GetComponent<BoxCollider>()?p.GetComponent<BoxCollider>():Box(p),furniture);
        }
        foreach(var k in new[]{"Brother","Ikea","Dell","Corner","NotebookBox","Refill0","Refill1","Refill2","Refill3","Router","Mat","TrackerBox"}){
            var r=group.Find(k+"/Part0").GetComponent<MeshRenderer>();
            GameObjectUtility.SetStaticEditorFlags(r.gameObject,StaticEditorFlags.ContributeGI);
            r.receiveGI=ReceiveGI.LightProbes;r.scaleInLightmap=0;
        }
        foreach(var c in scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Collider>(true))){
            if(c.gameObject.layer==0 && (c.transform.IsChildOf(group) || c.GetComponentInParent<Workstation>() || c.name=="Acer SA240Y")){
                c.gameObject.layer=17;Record(c.gameObject);
            }
        }
        foreach(var c in scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Collider>()).Where(c=>!c.isTrigger && c.enabled))
            Debug.Log($"CONTACT {c.name} layer {c.gameObject.layer} {c.bounds.center:F4} {c.bounds.size:F4}");
        AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene))throw new Exception("Saving physics failed");
        Debug.Log("PHYSICS CONFIGURED");
    }
 }
}
