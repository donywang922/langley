using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using VRC.Udon;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string CheckDuvetKey="Langley.LoadBundledDuvet";
        public static void CheckBundledDuvet()
        {
            if(!Application.isBatchMode) throw new Exception("Batch mode only");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            SessionState.SetBool(CheckDuvetKey,true);
            EditorApplication.isPlaying=true;
        }
        [InitializeOnLoadMethod]
        static void ResumeBundleCheck()
        {
            if(!SessionState.GetBool(CheckDuvetKey,false)) return;
            SessionState.EraseBool(CheckDuvetKey);
            double until=EditorApplication.timeSinceStartup+65;
            AssetBundle bundle=null;
            AsyncOperation loading=null;
            void Inspect()
            {
                try
                {
                    if(EditorApplication.timeSinceStartup>until) throw new TimeoutException();
                    if(!Application.isPlaying) return;
                    if(!bundle)
                    {
                        bundle=AssetBundle.LoadFromFile(OutputPath("bundle/langley-room"));
                        if(!bundle) throw new Exception("Unable to load Windows bundle");
                        loading=SceneManager.LoadSceneAsync(ScenePath,LoadSceneMode.Single);
                        if(loading==null) throw new Exception("Unable to load bundled room");
                        return;
                    }
                    if(!loading.isDone) return;
                    var scene=SceneManager.GetActiveScene();
                    var quilt=scene.GetRootGameObjects().Single(g=>g.name==DuvetRoot);
                    var mesh=quilt.GetComponent<MeshFilter>().sharedMesh;
                    var mat=quilt.GetComponent<MeshRenderer>().sharedMaterial;
                    var udon=quilt.GetComponent<UdonBehaviour>();
                    if(!mesh || !mat || !mat.shader.isSupported || !udon || mesh.vertexCount!=7938 ||
                        mat.shader.name!="Langley/DuvetFabric" || !quilt.GetComponent<BoxCollider>().isTrigger)
                        throw new Exception("Invalid bundled duvet");
                    var rest=mat.GetTexture("_Rest");
                    if(!rest || rest.width!=32 || rest.height!=32)
                        throw new Exception("Missing bundled duvet rest pose");
                    var cameras=quilt.GetComponentsInChildren<Camera>(true);
                    if(cameras.Length!=2 || cameras.Any(c=>c.enabled || !c.orthographic || !c.targetTexture ||
                        c.targetTexture.format!=RenderTextureFormat.Depth || c.targetTexture.width!=96 ||
                        c.targetTexture.height!=128 || c.cullingMask!=LayerMask.GetMask("Player","PlayerLocal","MirrorReflection")) ||
                        cameras[0].targetTexture==cameras[1].targetTexture ||
                        Vector3.Dot(cameras[0].transform.forward,cameras[1].transform.forward)>-.99f)
                        throw new Exception("Invalid upper/lower depth camera pair");
                    Debug.Log($"Verified bundled scene {scene.path}, {mesh.vertexCount} vertices, two depth cameras, {mat.shader.name}, {udon.interactText}");
                    EditorApplication.update-=Inspect;
                    EditorApplication.Exit(0);
                }
                catch(Exception error)
                {
                    Debug.LogException(error);
                    EditorApplication.update-=Inspect;
                    EditorApplication.Exit(1);
                }
            }
            EditorApplication.update+=Inspect;
        }
    }
}
