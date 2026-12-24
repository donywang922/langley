using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Linq;
namespace Langley.Editor {
public static partial class AssemblySetup {
 const string ShadowCamera="Moving object depth";
 const int MovingLayer=23;
 public static void MovingShadows(){
    var scene=EditorSceneManager.OpenScene(Scene);
    var rt=AssetDatabase.LoadAssetAtPath<RenderTexture>(Dir+"MovingDepth.renderTexture");
    if(!rt){
        rt=new RenderTexture(new RenderTextureDescriptor(2048,2048,RenderTextureFormat.Depth,24){shadowSamplingMode=ShadowSamplingMode.RawDepth}){
            name="MovingDepth",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp,
        };
        AssetDatabase.CreateAsset(rt,Dir+"MovingDepth.renderTexture");
    }
    var go=GameObject.Find(ShadowCamera);
    var cam=go?go.GetComponent<Camera>():new GameObject(ShadowCamera).AddComponent<Camera>();
    cam.orthographic=true;cam.orthographicSize=2.1f;
    cam.transform.rotation=Quaternion.Euler(82,0,0);
    cam.transform.position=new Vector3(1.57f,1,1.82f)-cam.transform.forward*2.5f;
    cam.nearClipPlane=.05f;cam.farClipPlane=5.05f;
    cam.stereoTargetEye=StereoTargetEyeMask.None;
    cam.depth=-90;cam.useOcclusionCulling=false;cam.allowHDR=false;cam.allowMSAA=false;
    cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Color.black;
    cam.cullingMask=(1<<MovingLayer)|(1<<13);
    cam.targetTexture=rt;
    var receiver=Shader.Find("Langley/ShadowReceiver");
    var surfaces=new[]{"JoineryAtlas","BedSheet","BedPine","EntryStar","Carpet","DuvetFabric","Mat_0","Dell_0","NotebookBox_0","TrackerBox_0"};
    var glassDepth=AssetDatabase.LoadAssetAtPath<Material>(Dir+"GlassDepth.mat");
    if(!glassDepth)glassDepth=Persist(new Material(Shader.Find("Langley/GlassDepth")),"GlassDepth.mat");
    int count=0;
    foreach(var r in scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<MeshRenderer>(true))){
        var m=r.sharedMaterial;
        if(!m)continue;
        if(surfaces.Contains(m.name)&&!AssetDatabase.GetAssetPath(m).Contains("/Night/")){
            if(m.shader.name=="Standard"){
                var keywords=m.shaderKeywords;
                m.shader=receiver;m.shaderKeywords=keywords;
            }
            if(m.shader.name=="Langley/Assembly")m.EnableKeyword("_RECEIVE_MOVING");
            if(!m.HasProperty("_MovingDepth"))throw new System.Exception(m.name);
            m.SetTexture("_MovingDepth",rt);EditorUtility.SetDirty(m);
        }
        if(r.gameObject.layer==13)continue;
        if(r.lightmapIndex>=0 || r.GetComponent<Collider>())continue;
        var shader=m.shader.name;
        // GrabPass requires a colour target. Only draw the glass silhouette here.
        if(shader=="Langley/Optic"||shader=="Langley/Prism"){
            r.gameObject.layer=0;Record(r.gameObject);
            r.shadowCastingMode=ShadowCastingMode.Off;Record(r);
            if(!r.transform.Find("Depth silhouette")){
                var proxy=Node("Depth silhouette",r.transform).gameObject;
                proxy.layer=MovingLayer;
                proxy.AddComponent<MeshFilter>().sharedMesh=r.GetComponent<MeshFilter>().sharedMesh;
                var depth=proxy.AddComponent<MeshRenderer>();
                depth.sharedMaterial=glassDepth;
                depth.shadowCastingMode=ShadowCastingMode.Off;
            }
            continue;
        }
        bool caster=shader=="Langley/Assembly"||shader=="Langley/Flex"||shader=="Langley/Quartz"||
            shader=="Langley/DeskSurface"||shader=="Langley/OfficeChair"||shader=="Langley/BunnyThrow"||
            shader=="Langley/YoYo"||r.name.StartsWith("P_Boom")||
            r.name=="WindowLeaf"||r.name=="SwitchRocker"||r.name=="Part1";
        if(!caster)continue;
        r.gameObject.layer=MovingLayer;Record(r.gameObject);
        r.shadowCastingMode=ShadowCastingMode.On;Record(r);count++;
    }
    Debug.Log("Moving casters "+count);
    EditorSceneManager.MarkSceneDirty(scene);
    AssetDatabase.SaveAssets();
    if(!EditorSceneManager.SaveScene(scene))throw new System.Exception("Save failed");
    TestMovingShadows();
 }
 public static void TestMovingShadows(){
    EditorSceneManager.OpenScene(Scene);
    var cam=GameObject.Find(ShadowCamera).GetComponent<Camera>();
    Debug.Log("Moving depth "+cam.targetTexture.format+" "+cam.targetTexture.descriptor.shadowSamplingMode);
    // These handles drive geometry outside their own transform hierarchy.
    var links=new System.Collections.Generic.Dictionary<string,string>{
        {"Phone grip","P_BoomHead"},{"P_Ball Pivot","P_Ball"},{"P_Stylus Pivot","P_Stylus"},
        {"Vinsetto Headrest","VinsettoSeat"},{"DeathAdder Pivot","Mouse"}
    };
    var pickups=Object.FindObjectsOfType<VRC.SDKBase.VRC_Pickup>();
    foreach(var pickup in pickups){
        if(pickup.name=="Blind lift"){
            var blinds=pickup.GetComponent<WindowBlinds>();
            if(!blinds.blades || !blinds.moving || blinds.blades.GetComponent<Collider>())throw new System.Exception("Blind linkage");
            continue;
        }
        var root=links.TryGetValue(pickup.name,out var key)?GameObject.Find(key):pickup.gameObject;
        if(pickup.name=="Casement grip") root=pickup.GetComponent<WindowHandle>().hinge.gameObject;
        if(!root.GetComponentsInChildren<MeshRenderer>(true).Any(x=>(cam.cullingMask & (1<<x.gameObject.layer))!=0))
            throw new System.Exception("No moving caster "+pickup.name);
    }
    Debug.Log("Checked shadow links for "+pickups.Length+" pickup handles");
    cam.Render();
    Shot("../shadows/sewing",new Vector3(.87f,1.26f,2.41f),new Vector3(.24f,.78f,2.32f),52);
    Shot("../shadows/bed",new Vector3(1.36f,1.48f,2.74f),new Vector3(2.22f,.53f,1.37f),61);
    var item=GameObject.Find("TI84").transform;
    var original=item.position;
    var mask=cam.cullingMask;
    var r=item.GetComponentInChildren<MeshRenderer>();
    var eye=new Vector3(1.39f,.94f,2.93f);
    var target=new Vector3(1.28f,0,2.5f);
    item.position+=target+Vector3.up*.19f-r.bounds.center;
    for(int i=0;i<3;i++){
        cam.Render();
        Shot("../shadows/test"+i,eye,target,30);
        Shot("../shadows/desk"+i,new Vector3(.91f,1.47f,1.38f),new Vector3(.75f,.974f,.27f),49);
        item.position+=Vector3.right*.21f;
        if(i==1)cam.cullingMask=0;
    }
    cam.cullingMask=mask;
    item.position=original;
    cam.Render();
 }
}}

