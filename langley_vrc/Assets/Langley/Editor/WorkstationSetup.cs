using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UdonSharp;
using UdonSharpEditor;
using VRC.SDK3.Components;
using VRC.SDKBase;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        static readonly string[] Actors = { "Huntsman","DeathAdder","G432",
            "Intuos","SlimBlade","MiniLab","P_Stylus","P_Ball" };

        internal static bool MovableDeskPart(string name) =>
            Actors.Contains(name) || name.StartsWith("P_Key") || name=="P_Pads" || name=="VG279Q3AScreen";

        static Material DeskMaterial(string name,string shader)
        {
            string path=MaterialPath(name);
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m) { m=new Material(Shader.Find(shader)); AssetDatabase.CreateAsset(m,path); }
            EditorUtility.SetDirty(m);
            return m;
        }

        static Transform Node(Transform parent,string name,Vector3 point)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false);
            t.position=point;
            return t;
        }

        static Renderer LayerCopy(Transform parent,MeshRenderer src,Material material)
        {
            var t=Node(parent,material.name,src.transform.position);
            t.rotation=src.transform.rotation;
            t.localScale=src.transform.lossyScale;
            t.gameObject.AddComponent<MeshFilter>().sharedMesh=src.GetComponent<MeshFilter>().sharedMesh;
            var r=t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial=material;
            r.shadowCastingMode=ShadowCastingMode.Off;
            r.receiveShadows=false;
            return r;
        }

        static void ContactShadows(Transform[] rig)
        {
            // The desk and the glass pad have baked lighting. Keep the contact
            // term separate so nothing stays on the table after picking up a prop.
            // Match Blender/desk_shadows.py FOOTPRINTS in metres.
            var widths = new[]{.53f,.18f,.32f,.27f,.23f,.45f,.18f};
            var depths = new[]{.33f,.21f,.34f,.24f,.25f,.33f,.055f};
            var atlas=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/DeskVisibility.png");
            if(!atlas) throw new InvalidOperationException("Export missing desk shadows");
            for(int i=0;i<widths.Length;i++)
            {
                var contact=GameObject.CreatePrimitive(PrimitiveType.Quad);
                UnityEngine.Object.DestroyImmediate(contact.GetComponent<Collider>());
                contact.name="Desk contact";
                contact.transform.SetParent(rig[i],false);
                contact.transform.localRotation=Quaternion.Euler(90,0,0);
                contact.transform.localScale=new Vector3(widths[i],depths[i],1);
                if(i==6) contact.transform.localPosition=Vector3.down*.006f;
                var r=contact.GetComponent<MeshRenderer>();
                r.shadowCastingMode=ShadowCastingMode.Off;
                r.lightProbeUsage=LightProbeUsage.Off;
                r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                var m=DeskMaterial("Contact-"+Actors[i],"Langley/DeskContact");
                m.SetTexture("_MainTex",atlas);
                m.SetFloat("_Shape",i);
                EditorUtility.SetDirty(m);
                AssetDatabase.SaveAssetIfDirty(m);
                r.sharedMaterial=m;
            }
        }

        // Only the dynamic rig changed. Reuse both room bakes and their bindings.
        public static void RefreshDeskRig()
        {
            var scene=OpenOrCreateRoom();
            var geometry=scene.GetRootGameObjects().Single(g=>g.name=="Room Geometry").transform;
            BuildWorkstation(geometry);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Measure(scene);
        }

        static BoxCollider Hit(Workstation desk,Transform parent,int id,string hint,Vector3 center,Vector3 size)
        {
            var g=Node(parent,hint,center).gameObject;
            var box=g.AddComponent<BoxCollider>();
            box.size=size;
            var input=g.AddUdonSharpComponent<DeskInput>();
            input.desk=desk;
            input.action=id;
            var backing=UdonSharpEditorUtility.GetBackingUdonBehaviour(input);
            backing.interactText=hint;
            backing.proximity=1.8f;
            return box;
        }

        static VRCPickup Grip(Workstation desk,int index,int device,string label,Vector3 size)
        {
            var g=desk.rig[index].gameObject;
            if (index==7) g.AddComponent<SphereCollider>().radius=.0275f;
            else
            {
                var box=g.AddComponent<BoxCollider>();
                box.size=size;
                if (index==1) box.center=new Vector3(0,.019f,0);
            }
            var rb=g.AddComponent<Rigidbody>();
            rb.useGravity=false;
            rb.isKinematic=true;
            rb.mass=.09f;
            rb.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
            var pickup=g.AddComponent<VRCPickup>();
            pickup.proximity=1.2f;
            pickup.InteractionText=label;
            pickup.AutoHold=index==7 ? VRC_Pickup.AutoHoldMode.No : VRC_Pickup.AutoHoldMode.Yes;
            pickup.pickupable=index==1;
            if(index==6)
            {
                pickup.UseText="按住在板面绘画";
                pickup.orientation=VRC_Pickup.PickupOrientation.Gun;
                pickup.ExactGun=Node(g.transform,"Nib axis",g.transform.position-Vector3.right*.021f);
                pickup.ExactGun.localRotation=Quaternion.LookRotation(Vector3.left,Vector3.up);
            }
            var grip=g.AddUdonSharpComponent<DeskGrip>();
            grip.device=device;
            grip.desk=desk;
            return pickup;
        }

        static void InstallVideo(Workstation desk)
        {
            const string path="Packages/net.kwxxw.yama-stream/YamaPlayer.prefab";
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var player=(GameObject)PrefabUtility.InstantiatePrefab(prefab,desk.panel);
            var t=player.transform;
            t.localPosition=Vector3.forward*.0015f;
            t.localRotation=Quaternion.Euler(0,180,0);
            t.localScale=Vector3.one*(.336f/1.5f);
            desk.videoPlayer=player.GetComponentInChildren<Yamadev.YamaStream.Controller>();
            var settings=new SerializedObject(desk.videoPlayer);
            settings.FindProperty("_isLocal").boolValue=true;
            settings.ApplyModifiedPropertiesWithoutUndo();
            desk.videoScreen=t.Find("Screen").GetComponent<Renderer>();
            desk.videoScreen.enabled=false;
            desk.videoScreen.shadowCastingMode=ShadowCastingMode.Off;
            desk.videoUI=t.Find("ScreenUI").gameObject;
            desk.videoControls=desk.videoUI.GetComponentsInChildren<Animator>(true).Single(a=>a.name=="Control" && a.runtimeAnimatorController.name=="UI");
            desk.videoUI.transform.localPosition=Vector3.back*.005f;
            var font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            foreach(var label in desk.videoUI.GetComponentsInChildren<UnityEngine.UI.Text>(true))
            {
                label.font=font;
                PrefabUtility.RecordPrefabInstancePropertyModifications(label);
            }
            desk.videoUI.SetActive(false);
            foreach(var obj in new UnityEngine.Object[]{t,desk.videoScreen,desk.videoUI,desk.videoUI.transform,desk.videoPlayer})
                PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
        }

        static void CompileDeskPrograms()
        {
            foreach (var script in new[]{"Workstation","DeskInput","DeskGrip","JoinHistory"})
            {
                var path=Root+"/"+script+".asset";
                if (AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(path)) continue;
                var asset=ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
                asset.sourceCsScript=AssetDatabase.LoadAssetAtPath<MonoScript>(Root+"/"+script+".cs");
                asset.ScriptVersion=UdonSharpProgramVersion.CurrentVersion;
                AssetDatabase.CreateAsset(asset,path);
            }
            AssetDatabase.SaveAssets();
            UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync();
        }

        static void BuildWorkstation(Transform geometry)
        {
            const string name="Desk Interaction";
            var old=GameObject.Find(name);
            if (old) UnityEngine.Object.DestroyImmediate(old);
            CompileDeskPrograms();
            var root=new GameObject(name).transform;
            var desk=root.gameObject.AddUdonSharpComponent<Workstation>();
            MeshRenderer Part(string key) => FindMesh(geometry,key);
            desk.parts=Actors.Select(s=>Part(s).transform).ToArray();
            desk.rig=desk.parts.Select(t=>Node(root,t.name+" Pivot",t.position)).ToArray();
            for(int i=0;i<desk.parts.Length;i++)
            {
                var t=desk.parts[i];
                var b=t.GetComponent<Renderer>().bounds;
                if(i>=6) desk.rig[i].position=b.center;
                Debug.Log($"Desk pivot {t.name} {t.position:F5} scale={t.lossyScale:F4} box={b.center:F5} {b.size:F5} static={t.gameObject.isStatic}");
                if(t.gameObject.isStatic) throw new InvalidOperationException(t.name+" still static");
            }
            ContactShadows(desk.rig);
            var panel=Part("VG279Q3AScreen");
            desk.panel=Node(root,"VG279Q3A",panel.bounds.center);
            desk.panel.rotation=Quaternion.Euler(0,-3,0);
            desk.power=Hit(desk,desk.panel,0,"主屏开关",desk.panel.position,new Vector3(.597f,.336f,.012f));
            desk.power.transform.rotation=desk.panel.rotation;
            InstallVideo(desk);
            desk.pages=new[]{"Desktop","Desktop","Desktop","overview-on","aff2","blenderUI","fl3"}
                .Select(s=>(Texture)AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/Display{s}.png")).ToArray();
            if (desk.pages.Any(p=>!p)) throw new Exception("Missing display texture");
            var lcd=DeskMaterial("LCD","Langley/Workstation");
            lcd.mainTexture=desk.pages[1];
            desk.display=LayerCopy(root,panel,lcd);
            desk.display.transform.position+=desk.panel.forward*.0007f;
            desk.display.enabled=false;
            var pad=DeskMaterial("Pads","Langley/DeskLED");
            desk.pads=LayerCopy(desk.rig[5],Part("P_Pads"),pad).gameObject;
            desk.pads.transform.position+=Vector3.up*.00045f;
            desk.pads.SetActive(false);
            // Keep the rear bevel out of the sight line to the shelf.
            Hit(desk,desk.rig[0],2,"视频播放器",Part("Huntsman").bounds.center+new Vector3(0,-.002f,.012f),
                new Vector3(.448f,.039f,.201f));
            Hit(desk,desk.rig[2],3,"音乐播放器",Part("G432").bounds.center,new Vector3(.199f,.047f,.206f));
            desk.tabletHit=Hit(desk,desk.rig[3],4,"Intuos · 展开或收回",new Vector3(1.209f,.742f,.26f),new Vector3(.20f,.018f,.197f));
            Hit(desk,desk.rig[4],5,"SlimBlade · 展开或收回",new Vector3(.988f,.744f,.256f),new Vector3(.133f,.028f,.195f));
            desk.midiHit=Hit(desk,desk.rig[5],6,"MiniLab · 展开或收回",desk.rig[5].position,new Vector3(.353f,.049f,.26f));
            desk.midiHit.center=new Vector3(0,.026f,.02f);
            desk.mouse=Grip(desk,1,1,"鼠标 · 桌面",new Vector3(.074f,.044f,.13f));
            desk.stylus=Grip(desk,6,4,"Intuos 笔",new Vector3(.149f,.018f,.018f));
            desk.ball=Grip(desk,7,5,"拿出球体",Vector3.one);
            desk.sphere=desk.ball.GetComponent<Rigidbody>();
            FitAcerAndMouse(geometry,desk.rig[1]);
            desk.canvas=Node(root,"Affinity",desk.panel.position).gameObject;
            var blue=DeskMaterial("TabletInk","Unlit/Color");
            blue.color=new Color(.085f,.20f,.55f);
            desk.ink=new LineRenderer[48];
            for(int i=0;i<desk.ink.Length;i++)
            {
                var line=Node(desk.canvas.transform,"Stroke "+i,desk.panel.position).gameObject.AddComponent<LineRenderer>();
                desk.ink[i]=line;
                line.sharedMaterial=blue;
                line.widthMultiplier=.0034f;
                line.numCapVertices=4;
                line.numCornerVertices=3;
                line.useWorldSpace=true;
                line.positionCount=0;
                line.shadowCastingMode=ShadowCastingMode.Off;
            }
            desk.canvas.SetActive(false);
            desk.keys=new Transform[25];
            desk.keyHits=new Collider[25];
            var notes=new[]{"C","C#","D","D#","E","F","F#","G","G#","A","A#","B"};
            for(int i=0;i<25;i++)
            {
                var key=Part($"P_Key{i:00}");
                desk.keys[i]=key.transform;
                if(!key.transform.IsChildOf(desk.parts[5])) throw new Exception("Key separated from MiniLab");
                var b=key.bounds;
                var hit=Hit(desk,desk.rig[5],10+i,notes[i%12]+(3+i/12),b.center,b.size);
                hit.enabled=false;
                desk.keyHits[i]=hit;
            }
            var sample=AssetDatabase.LoadAssetAtPath<AudioClip>(Root+"/MiniLab.wav");
            if(!sample) throw new Exception("Missing MiniLab sample");
            desk.voices=new AudioSource[6];
            for(int i=0;i<6;i++)
            {
                var a=Node(desk.panel,"Voice "+i,desk.panel.position).gameObject.AddComponent<AudioSource>();
                a.playOnAwake=false;
                a.clip=sample;
                a.spatialBlend=1;
                a.minDistance=.85f;
                a.maxDistance=4;
                a.rolloffMode=AudioRolloffMode.Linear;
                a.volume=.42f;
                desk.voices[i]=a;
            }
            foreach(var proxy in root.GetComponentsInChildren<UdonSharpBehaviour>(true))
            {
                UdonSharpEditorUtility.CopyProxyToUdon(proxy);
                EditorUtility.SetDirty(proxy);
                EditorUtility.SetDirty(UdonSharpEditorUtility.GetBackingUdonBehaviour(proxy));
            }
            Debug.Log("Workstation configured");
        }
    }
}
