using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Linq;
namespace Langley.Editor {
public static partial class AssemblySetup {
    // The cardboard shares atlas UVs and uses probes. Store local occlusion
    // in a separate UV channel so overlapping folds can shade one another.
    public static void FixCorner(){
        EditorSceneManager.OpenScene(Scene);
        var part=GameObject.Find("Room Assembly/Corner/Part0");
        var mesh=part.GetComponent<MeshFilter>().sharedMesh;
        if(mesh.uv2.Length==0){
            UnwrapParam.SetDefaults(out var opts);
            opts.packMargin=.004f;
            if(!Unwrapping.GenerateSecondaryUVSet(mesh,opts)) throw new System.Exception("Paper unwrap failed");
            EditorUtility.SetDirty(mesh);
        }
        Debug.Log("Paper UV ready "+mesh.vertexCount);
        var query=part.AddComponent<MeshCollider>();
        var original=Physics.queriesHitBackfaces;
        Texture2D ao;
        try {
            query.sharedMesh=mesh;
            Physics.queriesHitBackfaces=true;
            Physics.SyncTransforms();
            ao=PaperOcclusion(mesh,query);
        } finally {
            Physics.queriesHitBackfaces=original;
            Object.DestroyImmediate(query);
        }
        var m=part.GetComponent<MeshRenderer>().sharedMaterial;
        Persist(ao,"CornerOcclusion.asset");
        AssetDatabase.SaveAssets();
        m.SetTexture("_PaperAO",AssetDatabase.LoadAssetAtPath<Texture2D>(Dir+"CornerOcclusion.asset"));
        m.EnableKeyword("_PAPER_AO");
        m.SetFloat("_Glossiness",.12f);
        m.EnableKeyword("_RECEIVE_MOVING");
        m.SetTexture("_MovingDepth",GameObject.Find(ShadowCamera).GetComponent<Camera>().targetTexture);
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssets();
    }
    static Texture2D PaperOcclusion(Mesh mesh,MeshCollider query){
        const int n=512;
        var pixels=new byte[n*n];
        var vertices=mesh.vertices.Select(query.transform.TransformPoint).ToArray();
        var uv=mesh.uv2.Select(u=>u*n-Vector2.one*.5f).ToArray();
        var ix=mesh.triangles;
        var rays=new Vector3[48];
        for(int k=0;k<rays.Length;k++){
            float y=(k+.5f)/rays.Length, r=Mathf.Sqrt(1-y*y);
            rays[k]=new Vector3(r*Mathf.Cos(k*2.4f),y,r*Mathf.Sin(k*2.4f));
        }
        for(int i=0;i<ix.Length;i+=3){
            int a=ix[i],b=ix[i+1],c=ix[i+2];
            var u=uv[a];var v=uv[b]-u;var w=uv[c]-u;
            float det=v.x*w.y-v.y*w.x;
            if(Mathf.Abs(det)<.00001f)continue;
            var lo=Vector2.Max(Vector2.zero,Vector2.Min(u,Vector2.Min(uv[b],uv[c])));
            var hi=Vector2.Min(Vector2.one*(n-1),Vector2.Max(u,Vector2.Max(uv[b],uv[c])));
            var normal=Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]).normalized;
            for(int y=Mathf.CeilToInt(lo.y);y<=hi.y;y++)
            for(int x=Mathf.CeilToInt(lo.x);x<=hi.x;x++){
                float s=((x-u.x)*w.y-(y-u.y)*w.x)/det;
                float t=(v.x*(y-u.y)-v.y*(x-u.x))/det;
                if(s<0||t<0||s+t>1)continue;
                var p=vertices[a]*(1-s-t)+vertices[b]*s+vertices[c]*t+normal*.0006f;
                float shade=0,total=0;
                foreach(var dir in rays){
                    float weight=Vector3.Dot(dir,normal);
                    if(weight<=0)continue;
                    total+=weight;
                    if(query.Raycast(new Ray(p,dir),out var hit,.46f))
                        shade+=weight*(1-.8f*Mathf.SmoothStep(0,1,hit.distance/.46f));
                }
                pixels[y*n+x]=(byte)Mathf.RoundToInt(255*(1-.74f*shade/Mathf.Max(.1f,total)));
            }
        }
        Debug.Log("Paper coverage "+pixels.Count(p=>p!=0)+" shaded "+pixels.Count(p=>p>0&&p<225));
        for(int pass=0;pass<5;pass++){
            var prev=(byte[])pixels.Clone();
            for(int i=0;i<pixels.Length;i++)if(prev[i]==0){
                int sum=0,count=0;
                void Add(int j){if(j>=0&&j<prev.Length&&prev[j]!=0){sum+=prev[j];count++;}}
                Add(i+1);Add(i-1);Add(i+n);Add(i-n);
                if(count>0)pixels[i]=(byte)(sum/count);
            }
        }
        var tex=new Texture2D(n,n,TextureFormat.R8,true,true){name="CornerOcclusion",wrapMode=TextureWrapMode.Clamp};
        tex.SetPixelData(pixels,0);
        tex.Apply();
        return tex;
    }
}}

