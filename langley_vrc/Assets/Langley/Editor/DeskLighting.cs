using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string DeskShader = "Langley/DeskSurface";
        const string NightField = MaterialFolder + "/Night/DeskIrradiance.asset";

        static bool DeskSurface(string name) => MovableDeskPart(name) && name!="VG279Q3AScreen";

        static void DeskProbes(Transform lighting)
        {
            var group=lighting.Find("Desk Light Probes");
            if(!group) group=Node(lighting,"Desk Light Probes",Vector3.zero);
            var probes=group.GetComponent<LightProbeGroup>();
            if(!probes) probes=group.gameObject.AddComponent<LightProbeGroup>();
            // Sample separately under the riser, at its edge, and on the exposed mat.
            // Keep rows above the glass and out of the riser legs and the tower.
            var points=new System.Collections.Generic.List<Vector3>();
            foreach(float x in new[]{.307f,.454f,.589f,.727f,.87f,.993f,1.12f,1.245f,1.402f})
            {
                foreach(float z in new[]{.115f,.235f,.302f,.36f,.498f,.618f})
                foreach(float y in new[]{.742f,.792f})
                {
                    if (x>1.35f && z<.32f) continue;
                    if (x<.4f && z>.32f && z<.55f) continue;
                    points.Add(new Vector3(x,y,z));
                }
                points.Add(new Vector3(x,.89f,.38f));
                points.Add(new Vector3(x,.945f,.61f));
                points.Add(new Vector3(x,1.24f,.58f));
                points.Add(new Vector3(x,.69f,.685f));
            }
            probes.probePositions=points.ToArray();
            EditorUtility.SetDirty(probes);
            Debug.Log($"Desk: {points.Count} local light probes");
            var specular=lighting.Find("Desk Reflection");
            if(!specular) specular=Node(lighting,"Desk Reflection",new Vector3(.86f,1.03f,.58f));
            var cube=specular.GetComponent<ReflectionProbe>();
            if(!cube) cube=specular.gameObject.AddComponent<ReflectionProbe>();
            cube.mode=ReflectionProbeMode.Baked;
            cube.resolution=128;
            cube.importance=4;
            cube.intensity=.68f;
            cube.boxProjection=true;
            cube.hdr=false;
            cube.center=new Vector3(-.07f,.05f,-.02f);
            cube.size=new Vector3(1.56f,.94f,1.11f);
            cube.nearClipPlane=.025f;
            cube.farClipPlane=12;
            EditorUtility.SetDirty(cube);
        }

        // VRChat keeps the daylight LightProbes asset bound. Store the six
        // irradiance lobes of the alternate bake in a small trilinear volume.
        // World-to-texel mapping is shared with DeskSurface.shader.
        static void CaptureDeskIrradiance()
        {
            const int nx=18,ny=8,nz=12;
            var field=AssetDatabase.LoadAssetAtPath<Texture3D>(NightField);
            if(!field)
            {
                field=new Texture3D(nx,ny*6,nz,TextureFormat.RGBAHalf,false);
                field.wrapMode=TextureWrapMode.Clamp;
                field.filterMode=FilterMode.Bilinear;
                AssetDatabase.CreateAsset(field,NightField);
            }
            var pixels=new Color[nx*ny*6*nz];
            var dirs=new[]{Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.forward,Vector3.back};
            var samples=new Color[6];
            float[] heights={.742f,.792f,.88f,1.04f,1.32f,1.65f,1.98f,2.31f};
            for(int z=0;z<nz;z++)
            for(int y=0;y<ny;y++)
            for(int x=0;x<nx;x++)
            {
                var p=new Vector3(.27f+.072f*x,heights[y],z<9?.10f+.067f*z:.636f+(z-8)*.31f);
                LightProbes.GetInterpolatedProbe(p,null,out var sh);
                sh.Evaluate(dirs,samples);
                for(int l=0;l<6;l++) pixels[x+nx*(y+ny*(l+6*z))]=samples[l];
            }
            field.SetPixels(pixels);
            field.Apply(false,false);
            EditorUtility.SetDirty(field);
            ProbeReadings("Night");
        }

        static void ProbeReadings(string phase)
        {
            foreach(var p in new[]{new Vector3(.58f,.754f,.18f),new Vector3(.61f,.754f,.5f),
                                     new Vector3(1.06f,.754f,.49f),new Vector3(.74f,1.1f,.61f)})
            {
                LightProbes.GetInterpolatedProbe(p,null,out var sh);
                var c=new Color[3];
                sh.Evaluate(new[]{Vector3.up,Vector3.forward,Vector3.down},c);
                Debug.Log($"Desk {phase} {p:F3} up={c[0].grayscale:F5} front={c[1].grayscale:F5} down={c[2].grayscale:F5}");
            }
        }

        static void SetDeskSurface(Material mat,string name,bool night)
        {
            var shader=Shader.Find(DeskShader);
            if(!shader || !shader.isSupported) throw new System.Exception("Missing desk shader");
            if(mat.shader!=shader) mat.shader=shader;
            mat.SetFloat("_Night",night?1:0);
            mat.SetFloat("_Keyboard",name=="Huntsman"?1:0);
            // The insert under the sewn pad has an open back.
            mat.SetFloat("_Cull",name=="Huntsman"?0:2);
            mat.SetFloat("_Gloss",name=="P_Ball" || name=="SlimBlade"? .73f :
                name=="DeathAdder"?.46f : name=="G432"?.37f:.34f);
            if(night) mat.SetTexture("_Field",AssetDatabase.LoadAssetAtPath<Texture3D>(NightField));
            EditorUtility.SetDirty(mat);
        }

        static void PrepareMovingSurfaces(Transform geometry)
        {
            foreach(var r in geometry.GetComponentsInChildren<MeshRenderer>().Where(r=>DeskSurface(r.name)))
            {
                r.lightProbeUsage=LightProbeUsage.BlendProbes;
                r.reflectionProbeUsage=ReflectionProbeUsage.BlendProbes;
                r.receiveGI=ReceiveGI.LightProbes;
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                SetDeskSurface(r.sharedMaterial,r.name,false);
            }
        }
    }
}
