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
        const string CheckPhoneKey="Langley.LoadBundledPhone";
        public static void CheckBundledPhone()
        {
            if(!Application.isBatchMode) throw new Exception("Batch mode only");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            SessionState.SetBool(CheckPhoneKey,true);
            EditorApplication.isPlaying=true;
        }
        [InitializeOnLoadMethod]
        static void ResumePhoneBundleCheck()
        {
            if(!SessionState.GetBool(CheckPhoneKey,false)) return;
            SessionState.EraseBool(CheckPhoneKey);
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
                    var grip = GameObject.Find("Phone grip");
                    if (!grip || !grip.GetComponent<UdonBehaviour>() || !grip.GetComponent<BoxCollider>() ||
                        !grip.GetComponent<VRC.SDKBase.VRC_Pickup>()) throw new Exception("Invalid bundled pickup");
                    foreach (var part in new[]{"P_Boom","P_BoomPivot","P_BoomLower","P_BoomUpper","P_BoomHead"})
                    {
                        var r = GameObject.Find(part).GetComponent<MeshRenderer>();
                        if (!r || !r.sharedMaterial || !r.sharedMaterial.shader.isSupported ||
                            !r.GetComponent<MeshFilter>().sharedMesh) throw new Exception("Missing "+part);
                    }
                    Debug.Log("Verified bundled phone stand, five meshes and Udon pickup");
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

