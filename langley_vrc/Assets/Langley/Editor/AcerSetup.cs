using System;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string AcerRoot = "Acer SA240Y";

        [MenuItem("Langley/Set up Acer and DeathAdder lights")]
        public static void BuildAcer()
        {
            var scene = OpenOrCreateRoom();
            CompileDeskPrograms();
            FitAcerAndMouse(GameObject.Find("Room Geometry").transform,
                GameObject.Find("Desk Interaction").transform.Find("DeathAdder Pivot"));
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Cannot save Acer");
        }

        static void FitAcerAndMouse(Transform geometry, Transform mouse)
        {
            var old = GameObject.Find(AcerRoot);
            if (old) Object.DestroyImmediate(old);
            var panel = FindMesh(geometry,"SA240YScreen").bounds;
            // The 174 degree yaw is built into the FBX vertices by export_desk.
            var screen = new GameObject(AcerRoot);
            screen.transform.SetPositionAndRotation(panel.center,Quaternion.Euler(0,-174,0));
            float width = panel.size.x / Mathf.Cos(6*Mathf.Deg2Rad);
            screen.AddComponent<BoxCollider>().size = new Vector3(width,panel.size.y,.012f);
            var log = screen.AddUdonSharpComponent<JoinHistory>();
            BuildTerminal(log,width,panel.size.y);
            UdonSharpEditorUtility.CopyProxyToUdon(log);
            var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(log);
            backing.interactText = "查看加入历史";
            backing.proximity = 1.8f;
            EditorUtility.SetDirty(log);
            EditorUtility.SetDirty(backing);

            var sensor = mouse.Find("Optical sensor");
            if (sensor) Object.DestroyImmediate(sensor.gameObject);
            const string shader = "Langley/DeathAdder";
            var glow = PaintedQuad(mouse,"Optical sensor","Sensor",shader);
            glow.sharedMaterial.shader = Shader.Find(shader);
            EditorUtility.SetDirty(glow.sharedMaterial);
            // XY in the shader follows the underside as viewed with the cable up.
            glow.transform.localRotation = Quaternion.Euler(0,-164,0) * Quaternion.Euler(-90,0,0);
            glow.transform.localPosition = Vector3.up*.00025f;
            glow.transform.localScale = new Vector3(.058f,.054f,1);
            Debug.Log($"Acer {panel:F5} width {width:F5} and mouse {mouse.position:F5}");
        }

        static void BuildTerminal(JoinHistory log, float width, float height)
        {
            var terminal = new GameObject("Windows PowerShell",typeof(RectTransform),typeof(Canvas));
            terminal.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var canvas = (RectTransform)terminal.transform;
            canvas.SetParent(log.transform,false);
            canvas.sizeDelta = new Vector2(1920,1080);
            canvas.localScale = new Vector3(width/1920,height/1080,width/1920);
            canvas.localPosition = Vector3.back*.001f;
            var mono = AssetDatabase.LoadAssetAtPath<Font>(
                "Packages/com.vrchat.worlds/Runtime/Udon/Fonts/Inconsolata-Regular.ttf");
            if (!mono) throw new Exception("Missing console font");
            var system = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var ink = new Color32(218,218,218,255);
            var black = new Color32(13,13,13,255);

            RectTransform Cell(string label,float x,float y,float w,float h)
            {
                var rect = (RectTransform)new GameObject(label,typeof(RectTransform)).transform;
                rect.SetParent(canvas,false);
                rect.pivot = rect.anchorMin = rect.anchorMax = new Vector2(0,1);
                rect.anchoredPosition = new Vector2(x,-y);
                rect.sizeDelta = new Vector2(w,h);
                return rect;
            }
            void Fill(string label,float x,float y,float w,float h,Color32 color)
            {
                var image = Cell(label,x,y,w,h).gameObject.AddComponent<Image>();
                image.color = color;
                image.raycastTarget = false;
            }
            Text Label(string label,string value,float x,float y,float w,int size=46,Font font=null)
            {
                var t = Cell(label,x,y,w,64).gameObject.AddComponent<Text>();
                t.font = font ? font : mono;
                t.fontSize = size;
                t.alignment = TextAnchor.MiddleLeft;
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
                t.verticalOverflow = VerticalWrapMode.Truncate;
                t.supportRichText = false;
                t.raycastTarget = false;
                t.color = ink;
                t.text = value;
                return t;
            }

            Fill("Console",0,0,1920,1080,black);
            Fill("Title bar",0,0,1920,64,new Color32(46,46,46,255));
            Fill("Tab",12,6,435,58,black);
            Fill("PowerShell",28,19,44,32,new Color32(38,95,169,255));
            Label("Icon",">_",32,1,70,32);
            Label("Title","Windows PowerShell",88,2,300,29,system);
            Label("Tab actions","×     +   ˅",400,0,270,36,system);
            Label("Window controls","−      □      ×",1670,0,250,32,system);

            Label("Prompt",@"PS C:\>",26,92,200);
            Label("Command","Get-JoinHistory",210,92,400).color = new Color32(250,240,160,255);
            Label("Arguments","-Tail " + JoinHistory.Capacity + " -Wait",578,92,520);
            Label("Columns","SeenAt      Id      Status      DisplayName",26,200,1800);
            Label("Separator","------      --      ------      -----------",26,247,1800);
            log.details = new Text[JoinHistory.Capacity];
            for (int i=0; i<JoinHistory.Capacity; i++)
                log.details[i] = Label("Visit " + i,"",26,300+i*61,718);
            // Group rows by font to batch the console and multilingual names separately.
            log.names = new Text[JoinHistory.Capacity];
            for (int i=0; i<JoinHistory.Capacity; i++)
            {
                var player = Label("Player " + i,"",762,300+i*61,1136,41,system);
                player.resizeTextForBestFit = true;
                player.resizeTextMinSize = 32;
                player.resizeTextMaxSize = 41;
                log.names[i] = player;
            }
            log.terminal = terminal;
            terminal.SetActive(false);
        }
    }
}
