using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Langley.Editor {
 internal static partial class RoomWorkflow {
    internal static void BakeAssembly(Scene scene){
        var geometry=GameObject.Find("Room Geometry").transform;
        var lighting=GameObject.Find("Baked Lighting").transform;
        var lamp=AssetDatabase.LoadAssetAtPath<Material>(MaterialPath("LampDiffuser"));
        var renderers=geometry.GetComponentsInChildren<MeshRenderer>().Concat(MarkerRenderers(scene))
            .Where(r=>r.enabled).Distinct().ToArray();
        if(renderers.Any(r=>r.name=="P_SpoolMount"||r.name=="EntryMat")||!renderers.Any(r=>r.name=="EntryStar"))
            throw new InvalidOperationException("Wrong assembly version");
        foreach(var k in new[]{"ComputerDesk","MonitorRiser","SewingDesk","CarpetFloor"})
            if(!renderers.Any(r=>r.name==k))throw new InvalidOperationException("Missing receiver "+k);
        Debug.Log("Starting night bake on "+renderers.Length+" active meshes");
        var night=BakeNight(lighting,renderers,lamp);
        Debug.Log("Starting day bake");
        if(Lightmapping.isRunning || !Lightmapping.Bake())throw new Exception("Day bake failed");
        var maps=LightmapSettings.lightmaps;
        if(maps.Length==0||maps.Any(m=>!m.lightmapColor||!m.lightmapDir))throw new Exception("Missing directional maps");
        foreach(var r in renderers.Where(r=>r.receiveGI==ReceiveGI.Lightmaps&&r.scaleInLightmap>0&&GameObjectUtility.AreStaticEditorFlagsSet(r.gameObject,StaticEditorFlags.ContributeGI)))
            if(r.lightmapIndex<0||r.lightmapIndex>=maps.Length)throw new Exception("Missing lightmap "+r.name);
        BindSwitch(geometry,lighting,night);
        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
        if(!EditorSceneManager.SaveScene(scene))throw new Exception("Could not save lighting");
        Debug.Log($"Langley bake: day={maps.Length}, receivers={renderers.Count(r=>r.lightmapIndex>=0&&r.lightmapIndex<maps.Length)}, night bindings={night.Count}");
    }
 }
 public static partial class AssemblySetup {
    public static void FinishLighting(){
        var scene=EditorSceneManager.OpenScene(Scene);
        RoomWorkflow.BakeAssembly(scene);
        CheckLighting();
    }
    public static void CheckLighting(){
        EditorSceneManager.OpenScene(Scene);
        var control=UnityEngine.Object.FindObjectOfType<RoomLightSwitch>();
        if(!Lightmapping.lightingDataAsset||LightmapSettings.lightmaps.Length==0)
            throw new Exception("Baked lightmaps not persisted");
        if(!control.click||!control.surfaces.Any(r=>r.name=="EntryStar")||control.surfaces.Any(r=>!r||!r.gameObject.activeInHierarchy))
            throw new Exception("Stale light switch bindings");
        var desk=UnityEngine.Object.FindObjectOfType<Workstation>();
        if(desk.parts[1].name!="Mouse" || desk.parts[2].name!="Headset")throw new Exception("Lost desk bindings");
        Preview();
        Shot("../physics/entry",new Vector3(2.47f,.89f,2.68f),new Vector3(2.63f,.09f,3.47f),49);
        Shot("../physics/bed",new Vector3(2.63f,1.04f,.48f),new Vector3(2.68f,.88f,.10f),32);
        Shot("../physics/room",new Vector3(2.72f,1.62f,3.32f),new Vector3(.8f,.92f,1.15f),63);
        for(int i=0;i<control.surfaces.Length;i++){
            if(!control.dark[i]||!control.lit[i])throw new Exception("Missing switch material "+i);
            control.surfaces[i].sharedMaterial=control.dark[i];
        }
        Shader.SetGlobalFloat("_UdonLangleyNight",1);
        control.roomProbe.intensity=control.deskProbe.intensity=0;
        Shot("../physics/dark",new Vector3(2.72f,1.62f,3.32f),new Vector3(.8f,.92f,1.15f),63);
        Debug.Log("LIGHTING REOPENED "+LightmapSettings.lightmaps.Length+" maps, "+LightmapSettings.lightProbes.count+" probes");
    }
 }
}
