using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UdonSharpEditor;
using Object=UnityEngine.Object;

namespace Langley.Editor {
 public static partial class AssemblySetup {
    static void SwitchSound(){
        var light=Object.FindObjectOfType<RoomLightSwitch>();
        light.click=light.GetComponent<AudioSource>();
        if(!light.click)light.click=Audio(light.transform,1.6f);
        light.onSound=Clip("LightSwitch_On_01");light.offSound=Clip("LightSwitch_Off_01");
        UdonSharpEditorUtility.CopyProxyToUdon(light);
        Record(light);Record(UdonSharpEditorUtility.GetBackingUdonBehaviour(light));
    }
    public static void VerifyAndPlay(){
        var scene=EditorSceneManager.OpenScene(Scene);
        SwitchSound();
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene))throw new Exception("Saving switch failed");
        CheckLighting();
        Shader.SetGlobalFloat("_UdonLangleyNight",0);
        Play();
    }
    static void Details(){
        SwitchSound();
        var sensor=GameObject.Find("Optical sensor");
        if(sensor)sensor.transform.localRotation=Quaternion.Euler(0,-164,0)*Quaternion.Euler(-90,0,0);
        var meter=tools["Meter"];
        meter.probeRed=meter.transform.Find("Part10");meter.probeBlack=meter.transform.Find("Part20");
        meter.leads=meter.transform.Find("Part0").GetComponent<Renderer>();
        meter.leads.sharedMaterial.SetFloat("_Mode",8);
        EditorUtility.SetDirty(meter.leads.sharedMaterial);
        var wire=meter.leads.GetComponent<MeshFilter>().sharedMesh;
        var weights=new Dictionary<Vector3,Vector2>();
        using(var r=new BinaryReader(File.OpenRead(W+"wires.bin"))){
            while(r.BaseStream.Position<r.BaseStream.Length){
                var p=V(r);float u=Mathf.SmoothStep(0,1,r.ReadSingle());
                weights[p]=r.ReadSingle()==0?new Vector2(u,0):new Vector2(0,u);
            }
        }
        var uv=wire.vertices.Select(p=>weights.TryGetValue(p,out Vector2 w)?w:Vector2.zero).ToArray();
        if(uv.Count(p=>p.sqrMagnitude>0)<1700)throw new Exception("Meter leads missing");
        wire.uv3=uv;wire.bounds=new Bounds(Vector3.zero,Vector3.one*1.2f);EditorUtility.SetDirty(wire);
        UdonSharpEditorUtility.CopyProxyToUdon(meter);
        var pouch=tools["Pouch"];pouch.moving=pouch.transform.Find("Part0");UdonSharpEditorUtility.CopyProxyToUdon(pouch);
        var lens=tools["Lens"];
        var glass=lens.transform.Find("Part1");
        var mat=glass.GetComponent<Renderer>().sharedMaterial;
        mat.SetVector("_Center",glass.GetComponent<MeshFilter>().sharedMesh.bounds.center);
        EditorUtility.SetDirty(mat);
        if(!lens.spot){
            var g=GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(group,false);g.name="Lens focus";
            g.GetComponent<Renderer>().sharedMaterial=Persist(new Material(Shader.Find("Langley/Focus")){name="Focus"},"Focus.mat");
            lens.spot=g.transform;g.SetActive(false);
        }
        UdonSharpEditorUtility.CopyProxyToUdon(lens);
        var fox=tools["Fox"].GetComponentInChildren<Renderer>();
        var ivory=new Material(Shader.Find("Langley/Assembly")){name="Ivory",color=new Color(.93f,.9f,.84f)};
        fox.sharedMaterial=Persist(ivory,"Ivory.mat");
        foreach(var a in tools.Values){
            if(a.kind=="Tray"||a.kind=="Driver")a.GetComponent<Collider>().enabled=!a.docked;
        }
    }
    public static void UpdateDetails(){
        Programs();var scene=EditorSceneManager.OpenScene(Scene);
        group=GameObject.Find(Group).transform;
        tools=group.GetComponentsInChildren<RoomTool>(true).ToDictionary(a=>a.kind);
        Details();
        AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene))throw new Exception("Saving assembly failed");
        Verify();
    }
 }
}
