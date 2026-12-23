using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UdonSharp;
using UdonSharpEditor;
using VRC.SDK3.Components;
using VRC.SDKBase;
namespace Langley.Editor {
public static partial class AssemblySetup {
 const string Root="Assets/Langley/";
 const string Scene=Root+"LangleyRoom.unity";
 const string W="../.work/integration/";
 public static void Programs(){
 foreach(string name in new[]{"RoomTool","FlexLead","Equipment","BedCollision"}){
 string file=Root+name;
 if(!AssetDatabase.LoadAssetAtPath<MonoScript>(file+".cs")||AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(file+".asset"))continue;
 var a=ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
 a.sourceCsScript=AssetDatabase.LoadAssetAtPath<MonoScript>(file+".cs");
 a.ScriptVersion=UdonSharpProgramVersion.CurrentVersion;
 AssetDatabase.CreateAsset(a,file+".asset");
 }
 AssetDatabase.SaveAssets();
 UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync();
 }
 public static void TestImport(){
 EditorSceneManager.OpenScene(Scene);
 ReadMeshes();
 Replace();
 AssetDatabase.SaveAssets();
 Preview();
 Debug.Log("TEST IMPORT OK");
 }
 public static void Inspect(){
 var scene=EditorSceneManager.OpenScene(Scene);
 File.WriteAllLines(W+"scene.txt",scene.GetRootGameObjects().SelectMany(x=>x.GetComponentsInChildren<MeshRenderer>(true)).Select(r=>r.name+" "+r.enabled+" "+r.bounds.center.ToString("F3")+" "+r.bounds.size.ToString("F3")+" "+r.transform.parent?.name+" "+r.sharedMaterial?.name));
 }
}}
