# 房间结构与烘焙工作流

六个源文件用米作为单位，共用房间坐标。Blender 原点是尺寸图左下内墙角，X 向右，Y 向图上，Z 向上。各文件的物体放在房间中的实际位置，因此导入 Unity 后可直接在同一个父对象下对齐。

| 源文件 | 内容 |
| --- | --- |
| `房间.blend` | 四面墙、天花板、满铺地毯、门垫、窗框与窗台、窗外夜景、房门、衣柜门、踢脚线、吸顶灯、烟感、开关与插座 |
| `百叶窗.blend` | 白色帘头、水平帘片、底梁和拉绳 |
| `电脑桌.blend` | LAGKAPTEN / ADILS 电脑桌、左缘齐平的木纹增高架和三只白色支脚 |
| `缝纫桌.blend` | 贴住窗台下沿的拼接松木台面和向中间收的四条 OLOV 桌腿 |
| `柜子.blend` | 柜身直接落地的白色 HELMER 六抽柜 |
| `床.blend` | TARVA 松木床架、排骨架、床垫和浅灰细格床单 |

平面按尺寸图的厘米标注搭建，点云墙面间距支持该尺度。天花板高度约 2.48 m。窗洞上下缘、台面高度和灯具中心位置为点云与照片估算，窗台深度、帘片宽度和家具外廓来自实物资料。灯光以 `IMG_8182`、`IMG_8183`、`IMG_8185` 的室内亮灯照片为参考，窗边补光和灯罩色温可在 Unity 场景的 `Baked Lighting` 下单独调节。

缝纫桌朝衣柜一侧偏移，后沿伸入窗台挑边下方，桌面和窗台下沿在 0.75 m 处相接。两组桌腿各距对应的桌端约 30 cm。增高架三只脚使用 `参考图片/07_电脑桌与显示器/桌腿.stl`，导出时与架板共用一个网格和材质。床架的长面使用指接木，端面使用年轮纹。床单作为独立网格与床垫分开编辑。

## 更新资产

1. 编辑对应 `.blend`，保持房间坐标、物体名称和材质名称。每个物体保留一个网格和一个材质槽。导出时使用物体的常规渲染网格。
2. 从工作区根目录运行以下命令，将六个源文件导出至 `langley_vrc/Assets/Langley/Meshes/`。把 `blender` 换为本机可执行文件路径即可。`--create` 会从脚本重建初始资产并覆盖六个源文件，仅用于重建初始版本。

```powershell
blender --background --python-exit-code 5 --python Blender/build_room.py
```

3. Unity 2022.3.22f1 自动重新导入 FBX、复用材质并生成光照 UV。打开 `Assets/Langley/LangleyRoom.unity`，运行 **Langley → Bake Room Lighting**。烘焙前会把单网格 FBX 的场景位置同步到 Blender 源坐标。场景内有 VRChat 出生点、碰撞体、烘焙灯和光照探针。
4. 用 **Langley → Measure Windows Scene Bundle** 生成本地 Windows 场景包，在 Console 读取实际压缩字节数。项目预算为 20,000,000 字节。每次调整模型、灯光或资源时，用同一构建目标复测。
5. 用 **Langley → Capture Baked Room Preview** 从出生点以相同视角截取烘焙画面，便于和实拍或上一轮对照。输出路径为 `.work/room-lighting.jpg`。

## 家具贴图来源

`参考图片/17_材质贴图参考/` 中的四张木纹和打印纹理分别用于床架指接木、增高架板、缝纫台和白色支脚。运行下列命令重新生成家具图集及表面贴图，并更新 `.blend` 中打包的贴图，随后在 Unity 中重烘焙。

```powershell
blender --background --python-exit-code 5 --python Blender/build_room.py -- --refresh-textures
```

床单使用 `参考图片/17_材质贴图参考/Gemini_Generated_Image_gfwm6xgfwm6xgfwm.jpeg`，按实拍旋转 45° 提取无接缝 2×2 格纹单元（512²，实物单格周期约 4 cm）并校色至柔和米白灰格。地毯底色与法线来自 `参考图片/16_房间细节/地毯俯拍.jpg`，去除大范围明暗后平铺。床单叠加细织纹法线（`BedSheetNormal.png`）与无缝棉布褶皱细节法线（`BedSheetCreaseNormal.png`，512²），墙面使用低强度法线贴图。

## 床单布料模拟

`床.blend` 的 `BedSheet Simulation` 场景保留矩形原布、自然预垂形变和光滑高细分床垫、床架、墙面及地面的碰撞体。原布按床垫与实拍估为 1.906 × 2.285 m，靠电脑桌一侧沿床架内缘塞入，床尾沿脚板齐平收口并让右前角自然垂落，无破坏性减面并在可见下摆增加无缝包边厚度。主场景 `Bed` 使用第 90 帧烘焙的单网格，布纹坐标沿用原布上的位置，随垂角和褶皱一起变形。重新模拟并单独导出 `Bed.fbx` 可运行以下命令。完成后在 Unity 中重烘焙灯光。

```powershell
blender --background --python-exit-code 5 --python Blender/build_room.py -- --simulate-bed
```

## 窗外夜景

窗外四张实拍按屋顶、街灯和街口位置拼接为 2048×1024 贴图，Unity 运行时导入为 1024×512。`房间.blend` 的 `Window View` 集合包含弧形背景。Unity 通过无光照材质显示照片，玩家从放下的百叶窗缝及底沿看到夜景。窗外街道的位置、投影角度与距离由照片估算。

窗洞两侧直接露出墙面转角。窗洞周围的墙体使用连续网格，烘焙接触阴影缩短至 14 cm。室内以吸顶灯为主，窗边使用弱冷色溢光，窗玻璃使用室内烘焙反射探针。

需要重做照片投影时，将四张原图按 `1-` 到 `4-` 的文件名前缀放在同一目录，通过 `Blender/stitch_window.py` 生成贴图，再运行 `--refresh-textures` 同步打包进 Blender。

```powershell
blender --background --python-exit-code 5 --python Blender/stitch_window.py -- "四张原图所在目录"
```

## 电脑桌与顶灯试摆

运行下列命令单独导出桌面设备，然后按上文在 Unity 中执行 **Bake Room Lighting** 和 **Measure Windows Scene Bundle**。桌面坐标在 [export_desk.py](export_desk.py) 中，脚本只读取单件源文件，输出 `DeskDevices.fbx` 和配套贴图。显示器的屏幕和机身各用独立网格及一个材质。主机单面板在导出时补背面。鼠标署名见 [DeathAdder V3](房间设备/DeathAdderV3/README.md)。

```powershell
blender --background --python-exit-code 5 --python Blender/export_desk.py
```

- 参考 `IMG_8185、8379、8340–8342、8385、8276、8330–8337`，与 `main.ply` 中桌面及双屏轮廓交叉核对。桌面高 0.730 m，架面高 0.829 m。从座位看左边是 ASUS VG279Q3A，右边是用户确认的 Acer SA240Y。双屏暂时熄屏。外设位置、双屏偏角、手柄外形和线缆走向按照片估计。
- 主机前方为 G7 SE 简模。键鼠和耳机在架前，数位板、轨迹球和 MiniLab 3 在架下，MIDI 键盘前端搭在玻璃垫后缘。桌面外设暂用于摆位与光照检查，尚未接入外设交互。
- 房门边的顶灯开关触发本地切换，默认开灯。关灯以 `IMG_8191–8196` 为参考，手柄灯和反光按用户确认的近白色校正。主机后方的微弱暖色光源位置、亮度为估计。窗外夜景保留，夜间用独立烘焙的漫反射贴图及小物件探针采样值。玩家仍使用开灯时的全局探针。
- **Capture Baked Room Preview** 同时输出 `.work/desk-on.jpg`、`desk-off.jpg` 及同样后缀的 `peripherals`、`controller`、`room` 视角。批处理入口 `Langley.Editor.RoomWorkflow.VerifyDeskPreview` 可在重开场景后检查 Udon 引用并试切开关。

## 渲染预算

含桌面试摆共 45 个网格、149,376 个三角形（含地毯在床腿、桌腿与抽屉柜脚位处的局部毛簇压痕细分，以及 24 边连续柱面 UV 桌腿）。Unity 室内不透明结构使用 `Batching Static`，构件烘焙到方向性（`CombinedDirectional`）压缩光照贴图并启用直接光 AO，使床单、地毯与墙面法线及家具落脚阴影在烘焙光下生效。开关、插座、烟感和三个灯罩卡扣通过光照探针取样。大部分家具共用一张 1024² 贴图。床架木纹使用 1024×512，地毯底色/法线、床单底色与棉布褶皱细节法线各用 512²，床单细织纹法线、墙面和天花板的平铺贴图使用 256²，门垫使用 512×256。光照贴图单张尺寸上限 512²。 [Unity 静态合批](https://docs.unity3d.com/2022.3/Documentation/Manual/static-batching.html) · [Unity 光照烘焙](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Lightmapping.Bake.html)

本轮本地 Windows 场景包为 12,680,247 字节（预算 20,000,000 字节）。室内不透明结构在构建时自动合批。26 个渲染器使用 3 张 512² 方向性光照贴图，关灯另存 3 张夜间颜色贴图。本轮尺寸用于本地构建比较，VRChat 发布包需在上传前单独测量。
