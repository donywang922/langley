# 房间结构与烘焙工作流

六个源文件用米作为单位，共用房间坐标。Blender 原点是尺寸图左下内墙角，X 向右，Y 向图上，Z 向上。各文件的物体放在房间中的实际位置，因此导入 Unity 后可直接在同一个父对象下对齐。

| 源文件 | 内容 |
| --- | --- |
| `房间.blend` | 四面墙、天花板、满铺地毯、门垫、窗框与窗台、窗外夜景、房门、衣柜门、踢脚线、吸顶灯、烟感、开关与插座 |
| `百叶窗.blend` | 白色帘头、水平帘片、底梁和拉绳 |
| `电脑桌.blend` | LAGKAPTEN / ADILS 电脑桌、左缘齐平的木纹增高架和三只白色支脚 |
| `缝纫桌.blend` | 贴住窗台下沿的拼接松木台面和向中间收的四条 OLOV 桌腿 |
| `柜子.blend` | 柜身直接落地的白色 HELMER 六抽柜 |
| `床.blend` | TARVA 松木床架、床头整理被子按键、排骨架、床垫和浅灰细格床单 |

平面按尺寸图的厘米标注搭建，点云墙面间距支持该尺度。天花板高度约 2.48 m。窗洞上下缘、台面高度和灯具中心位置为点云与照片估算，窗台深度、帘片宽度和家具外廓来自实物资料。灯光以 `IMG_8182`、`IMG_8183`、`IMG_8185` 的室内亮灯照片为参考，窗边补光和灯罩色温可在 Unity 场景的 `Baked Lighting` 下单独调节。

缝纫桌朝衣柜一侧偏移，后沿伸入窗台挑边下方，桌面和窗台下沿在 0.75 m 处相接。两组桌腿各距对应的桌端约 30 cm。增高架三只脚使用 `参考图片/07_电脑桌与显示器/桌腿.stl`，导出时与架板共用一个网格和材质。床架的长面使用指接木，端面使用年轮纹。床单作为独立网格与床垫分开编辑。

### 磁铁（3D 打印件）

[`磁铁.blend`](房间设备/磁铁.blend) 由用户提供的根目录同名文件整理而来。异形、圆形、方形各一个网格，共用暖白打印材质。摆放参考 [磁铁位置近景](../录音录像/磁铁位置近景.jpg)。原文件坐标按毫米换算成米，三件厚约 8.9–9.0 mm。暂按平放 FDM 打印、层高 0.20 mm、顶面线距 0.42 mm 制作程序凹凸，倒角上限 0.28 mm。以上尺寸及打印参数待实测。脚本和备份在 `.work/magnet/`。

### 办公椅与空调毯

[`办公椅与空调毯.blend`](房间设备/办公椅与空调毯.blend) 沿用原 Vinsetto，椅、毯各一个网格和一个材质，组合原点以气压杆下方地面为准。毯身按 IMG_8631–8637 估为 160 × 100 cm，[`空调毯_矩形毯身.blend`](房间设备/空调毯_矩形毯身.blend) 用同一张网格展平，去掉帽子、耳朵和尾巴以核对四边。生成与验证脚本在 `.work/chair_throw/`，Unity 交互见[技术计划](../技术计划.md#六办公椅与空调毯)。

## 更新资产

1. 编辑对应 `.blend`，保持房间坐标、物体名称和材质名称。每个物体保留一个网格和一个材质槽。导出时使用物体的常规渲染网格。
2. 从工作区根目录运行以下命令，将六个源文件导出至 `langley_vrc/Assets/Langley/Meshes/`。把 `blender` 换为本机可执行文件路径即可。`--create` 会从脚本重建初始资产并覆盖六个源文件，仅用于重建初始版本。

```powershell
blender --background --python-exit-code 5 --python Blender/build_room.py
```

3. Unity 2022.3.22f1 自动重新导入 FBX、复用材质并生成光照 UV。打开 `Assets/Langley/LangleyRoom.unity`，运行 **Langley → Bake Room Lighting**。烘焙前会把单网格 FBX 的场景位置同步到 Blender 源坐标。场景内有 VRChat 出生点、碰撞体、烘焙灯和光照探针。
4. 用 **Langley → Measure Windows Scene Bundle** 生成本地 Windows 场景包，在 Console 读取实际压缩字节数。项目预算为 20,000,000 字节。每次调整模型、灯光或资源时，用同一构建目标复测。
5. 用 **Langley → Capture Baked Room Preview** 从出生点以相同视角截取烘焙画面，便于和实拍或上一轮对照。输出路径为 `.work/room-lighting.jpg`。

房门和衣柜门的门洞沿用平面图。门芯斜边、门挡、合页和方形底座把手按 IMG_8346、8349、8352、8354 估算，把手中心距地约 87.5 cm。两道门套内部都有延伸到地毯下的遮光背板。单独更新这四个网格可在导出命令后加 `-- --update-doors`，会保留原物体和枢轴并导出 Room.fbx。日间 DoorFinish 复用 JoineryAtlas，另用 4×4 遮罩区分漆面与五金。烘焙后检查 `.work/entry-wall-on.jpg`、`entry-wall-off.jpg`、`closet-grips-on.jpg` 和 `threshold-on.jpg`。

## 硬表面与交互面板

硬表面用 35° 分隔锐边，再按面积加权法线。圆管侧面保留平滑，床单与地毯保留原有软表面法线。两张桌腿共用 JoineryAtlas 的白漆格。缝纫机、万用表等设备的法线在 `export_desk.py` 导出时处理。

墙面开关与双联插座按 IMG_8350、8351 估算为 74 × 119 mm，翘板为 26 × 59 mm，待实测。Unity 烘焙时用开关网格的包围盒更新交互范围，翘板另留转动空间。床头上横板的旧 `DuvetButton` 网格保留作定位参考，Unity 中已禁用其渲染。被子改用 96 × 64 mm 的手绘图标，交互范围跟随图标。两种状态见 `.work/mirror/button.jpg`。

## 家具贴图来源

`参考图片/17_材质贴图参考/` 中的四张木纹和打印纹理分别用于床架指接木、增高架板、缝纫台和白色支脚。运行下列命令重新生成家具图集及表面贴图，并更新 `.blend` 中打包的贴图，随后在 Unity 中重烘焙。

```powershell
blender --background --python-exit-code 5 --python Blender/build_room.py -- --refresh-textures
```

床单使用 `参考图片/17_材质贴图参考/Gemini_Generated_Image_gfwm6xgfwm6xgfwm.jpeg`，按实拍旋转 45° 提取无接缝 2×2 格纹单元（512²，实物单格周期约 4 cm）并校色至柔和米白灰格。地毯底色与法线来自 `参考图片/16_房间细节/地毯俯拍.jpg`，去除大范围明暗后平铺。床单叠加细织纹法线（`BedSheetNormal.png`）与无缝棉布褶皱细节法线（`BedSheetCreaseNormal.png`，512²），墙面使用低强度法线贴图。

## 床上被子

床垫上的细格床单留在 `床.blend` 中。可抓取的灰被子由 Unity 的 [DuvetSetup](../langley_vrc/Assets/Langley/Editor/DuvetSetup.cs) 单独生成，使用一个动态网格和一个双面布料材质。平铺约 1.67 × 1.92 m，蓬松处厚约 6.8 cm，按床垫比例和折层效果估算，待实测。IMG_8185 和 IMG_8378 中的堆放位置不同，收拢时采用 IMG_8186 中靠电脑桌的一侧。灰格正面、蓝灰条纹里衬和翻边按照片近似还原。操作和验证方法见[技术计划](../技术计划.md#三床上灰色被子)。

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

下列命令会同时导出桌面和房间设备。首次导出前请先按下节生成打印件和相机网格。桌面坐标在 [export_desk.py](export_desk.py) 中，脚本只读取单件源文件，输出 `DeskDevices.fbx` 和配套贴图。显示器的屏幕和机身各用独立网格及一个材质。主机单面板在导出时补背面。鼠标署名见 [DeathAdder V3](房间设备/DeathAdderV3/README.md)。

```powershell
blender --background --python-exit-code 5 --python Blender/export_desk.py
```

- 参考 `IMG_8185、8379、8340–8342、8385、8276、8330–8337`，与 `main.ply` 中桌面及双屏轮廓交叉核对。桌面高 0.730 m，架面高 0.829 m。从座位看左边是 ASUS VG279Q3A，右边是用户确认的 Acer SA240Y。双屏默认关闭，点击副屏可独立查看加入历史。外设位置、双屏偏角和线缆走向按照片估计。
- 主机前方为 G7 SE 和随附线缆。耳机挂在机箱顶前角，数位板、轨迹球和 MiniLab 3 在架下，MIDI 键盘前端搭在玻璃垫后缘。[desk_parts.py](desk_parts.py) 按连通片拆分 25 键、打击垫、笔和球。各部件沿用原网格 UV 和材质，活动部件关闭静态合批。Unity 在烘焙完成时由 [WorkstationSetup](../langley_vrc/Assets/Langley/Editor/WorkstationSetup.cs) 重新绑定拾取、灯光、主屏与按键事件。操作与测试见[技术计划](../技术计划.md#二电脑桌工作区)。
- 房门边的顶灯开关触发本地切换，默认开灯。关灯以 `IMG_8191–8196` 为参考，手柄灯和反光按用户确认的近白色校正。主机后方的微弱暖色光源位置、亮度为估计。窗外夜景保留，夜间用独立烘焙的漫反射贴图及小物件探针采样值。玩家仍使用开灯时的全局探针。电脑桌另设 134 个光照探针和 128 像素盒投影反射探针。可移动外设夜间按当前位置和法线读取独立烘焙的六向辐照度体积。
- [desk_shadows.py](desk_shadows.py) 从 7 个设备底部向上发射半球采样射线和朝向顶灯的射线，将两组遮挡结果写入 DeskVisibility.png 的红、绿通道。按实际外形生成的接触阴影跟随设备支点，抬起后淡出。主屏光照、灯具和窗面高光均为近似。设备移动时不会重算全屋光照。
- 键盘背光参考 IMG_8275 和 8276。HuntsmanLED.png 红通道记录字符覆盖率，绿通道保留常亮白色指示灯。音量旋钮光圈由独立 UV 区域标识。
- **Capture Baked Room Preview** 同时输出 `.work/desk-on.jpg`、`desk-off.jpg` 及同样后缀的 `peripherals`、`controller`、`room` 视角。批处理入口 `Langley.Editor.RoomWorkflow.VerifyDeskPreview` 可在重开场景后检查 Udon 引用并试切开关。

## 补齐现有物件的试摆

[export_props.py](export_props.py) 中的摆位用毫米，写入 FBX 前转为米。保留原有的 DeskDevices 根节点，新增物件以 P_ 开头。只读单件源文件，导出时处理头显绑带、笔记本上盖、桌夹间距、手柄指示灯和减面。替换了旧版手柄简模。九支马克笔已接入 QvPen，宜家灰盒连同盒内线轴固定在桌上。电脑桌主屏和六件外设已接入交互，其余缝纫物件仍为静态试摆。

重建需要本机的参考照片、模型目录和与本仓库平级的 [vrc-wine-fox](https://github.com/donywang922/vrc-wine-fox) 仓库。使用 Blender 5.3 和 Unity 2022.3.22f1，先在项目根目录运行下面两行，再运行 Unity 批处理入口 Langley.Editor.RoomWorkflow.FurnishRoom。该入口生成材质、重导 FBX、烘焙两种灯光、截图并测量 Windows 包。重开项目后用 Langley.Editor.RoomWorkflow.VerifyDeskPreview 复核开关引用。开关灯截图存于 .work，新增 overview、sewing、worktop、floor、tower、shelf 六个视角。

~~~powershell
uv run --python 3.12 --with trimesh,fast-simplification,cadquery Blender/prepare_prints.py
blender --background --factory-startup --python-exit-code 5 --python Blender/export_desk.py
~~~

| 区域 | 摆位依据与取舍 |
| --- | --- |
| 椅子与窗边 | IMG_8187、8379 和 main.ply。转椅中心约 (0.98, 0.99) m，Unity 初始中心取 (0.98, 1.025) m，给桌沿留出间隙。缝纫机约 (0.16, 2.33) m。路由器使用现有 RX27 Pro 外形，来源记录的型号与模型名不同。 |
| 缝纫台 | IMG_8187、8226、8255、8259、8260。夹具固定在短边。两只线篮叠放，顶放梭芯盒。灰盒、线篮采用含线轴的版本，省去透明梭芯外壳。万用表与说明书叠放，马克笔盒放九支。角尺、针盘、剪刀、镊子及小工具具体落点为估计。 |
| 桌下 | IMG_8187、8219、8220、8268、8270。Dell 上采用便携屏合盖形态、KB216 和 JM3。F15 放在 81 mm 高的 Arturia MiniLab 3 Mint 原装盒上。人台采用重建版，纸箱层数和角度按照片估算。红外灯放电脑桌下六抽柜左侧。两把钳子移到缝纫桌。 |
| 电脑桌 | IMG_8334、8337、8340、8341、8385。保持双屏待机和架下三件收纳。卡尺放在缝纫桌红盒上。Gemini 335 使用带三脚架的完整模型，放在 F15 旁边的地毯上。按交互计划移除 Touch Plus 左右手柄和头显架。Quest 3 直接放在键盘左侧的桌面上，朝向座位，底部与 0.730 m 桌面齐平。色卡颜色和酒狐位置均为估计。 |
| 摆件照片 | IMG_8296–8297 是带电机的星见雅吃瓜立牌，IMG_8315–8316 为白色立体小人。根据外形修正索引中对调的两组编号。立牌从 Melonshu 的 [1031850](https://makerworld.com/zh/models/1031850) 分件装配并用 IMG_8296 投影着色，省略传动机构。模型源包注明禁止转发和二次上传，发布世界前须核实授权。其他打印件来源见[模型清单](../模型/模型清单.md)。 |

酒狐由本机 vrc-wine-fox/Assets/酒狐合并.fbx 缩放、调整手臂并改为白色，衍生模型沿用 [CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/)。原作者为完美冻结、星屑海螺、哥斯拉（映素团队）、白帆小喵、蓝玫瑰、墨染逝羽、Maks怜悯、浅陌菌、祸御神、羊毛、再来几斤小莫莫、Tex_offcial，改编者为 YWsuoyi。

## 广纳 GN7100 马克笔

[export_marker.py](export_marker.py) 按 Cap 顶点组拆分笔帽和笔身，并核对 Cap Posted 形态键。[GN.7100-36 商品规格](https://smart-me.com.ua/nabory-markerov/p2634247841-akrilovye-markery-guangna.html) 标注笔长 13.7 cm，按盖帽长度处理。源模型长 140 mm，Unity 拾取根节点等比缩放至 137/140。笔尖在局部 +Z，距握点约 54.6 mm。笔杆直径约 12 mm，笔帽及盒子尺寸沿用照片估算。

移除旧的 40 mm 内垫。用 Blender 后台执行 [settle_markers.py](settle_markers.py) 可复算九支笔在 122.8 × 52.8 mm 内腔中的静止姿态。脚本放大十倍计算凸包碰撞，并用实际网格检查相交和底部间隙。控制台输出与 MarkerSetup.cs 中的 Rest 数组对应，按笔帽从左到右排列。物理模拟只确定初始及重生姿态，拿取和放下沿用 QvPen 的行为。

GN7100 Markers 使用九个 QvPen 3.3.15 PenManager。按住使用键绘画，双击切换橡皮。MarkerPresentation 将拿起的笔帽移至笔尾，放下时盖回笔尖。笔留在松手位置，翻盖内侧显示该颜色的两个图标。上排回转箭头归位，保留已画笔迹。下排橡皮沿用 QvPen 的轻点撤回、按住约 0.31 秒擦除自己的笔迹、持续 2 秒清除该笔全部笔迹。收进盒子后隐藏按钮。

LidInk.png 的彩色手绘笔触由 export_marker.py 生成。图标面板沿内翻盖的 56 mm 斜面排列，使用乘色着色器保留纸面亮暗，不带白底。盒子和宜家灰盒均不可拾取。

Unity 批处理入口 Langley.Editor.RoomWorkflow.TestMarkers 使用 -batchmode，省略 -quit。测试进入 ClientSim，向九支笔依次发送拾取和使用事件，核对颜色、笔尖落点、笔帽、翻盖按钮和归位姿态。截图在 .work 下，包括 markers-box.jpg、markers-player.jpg、markers-write.jpg、markers-menu.jpg 和强制显示全部图标的 markers-lid.jpg。

## LeShare X3 合金溜溜球

[export_yoyo.py](export_yoyo.py) 只读 [溜溜球源文件](房间设备/溜溜球_LeShare%20X3.blend)，以轴承中心为原点，按源模型取直径 56.8 mm、宽 42.7 mm。导出时统一两侧杯体的朝外法线并减面至 13,084 个三角形。单网格单材质，顶点色红绿通道保留粗糙度与金属度，蓝通道区分绕线。Unity 中使用 512² DXT1 贴图，放出的绳段由 LineRenderer 绘制。

在项目根目录运行下列命令。现有房间只更新球体时，Unity 批处理入口 `Langley.Editor.RoomWorkflow.BuildYoYo` 会更新场景、生成 `.work/x3.jpg`、`.work/x3-side.jpg`、`.work/x3-floor.jpg` 并测量 Windows 包。完整烘焙也会绑定该物件。交互测试见[技术计划](../技术计划.md#四合金溜溜球)。

```powershell
blender --background --factory-startup --python-exit-code 5 --python Blender/export_yoyo.py
```

## 悬臂手机架

从项目根目录运行 `blender --background --factory-startup --python-exit-code 5 --python Blender/export_phone.py`。脚本只读 [手机架源模型](房间设备/手机架_悬臂支架.blend)，按原始顶点顺序拆出桌夹、转座、两节臂和夹爪。修改拓扑后需复核拆分边界和铰链坐标。五个部件各一个网格，共用 P_Boom 材质。保留原缝纫桌摆位及 19 mm 桌夹开度。

运行 Unity 入口 `Langley.Editor.RoomWorkflow.BakeAndMeasure`，用新桌夹覆盖 DeskDevices 中的整架网格，绑定可动部件并重烘焙。加入手机架后的 Windows 场景包为 19,683,592 字节。Unity 日志报告 Build Finished, Result: Failure.，实际生成的包通过了单独加载检查。交互及测试见[技术计划](../技术计划.md#五悬臂手机架)。

## 渲染预算

烘焙检查覆盖 141 个房间和物件网格、378,373 个三角形，另有独立的动态溜溜球网格（13,084 个三角形）。静态场景细节包括地毯在床腿、桌腿与抽屉柜脚位处的局部毛簇压痕细分，以及 24 边连续柱面 UV 桌腿。Unity 室内不透明结构使用 `Batching Static`，构件烘焙到方向性（`CombinedDirectional`）压缩光照贴图并启用直接光 AO，使床单、地毯与墙面法线及家具落脚阴影在烘焙光下生效。开关、插座、烟感、三个灯罩卡扣和设备通过光照探针取样。DeskDevices 中只有鼠标垫需要光照贴图 UV。大部分家具共用一张 1024² 贴图。床架木纹使用 1024×512，地毯底色/法线、床单底色与棉布褶皱细节法线各用 512²，床单细织纹法线、墙面和天花板的平铺贴图使用 256²，门垫使用 512×256。光照贴图单张尺寸上限 512²。 [Unity 静态合批](https://docs.unity3d.com/2022.3/Documentation/Manual/static-batching.html) · [Unity 光照烘焙](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Lightmapping.Bake.html)

更新硬表面法线、开关插座与床头按键后，Windows 端 JoineryAtlas 和 BedPine 使用 DXT1 高质量压缩，保留原导入分辨率。加入 LeShare X3 并重烘焙后，本地 Windows 场景包为 19,805,652 字节（预算 20,000,000 字节）。室内不透明结构在构建时自动合批。26 个渲染器使用 3 张 512² 方向性光照贴图，关灯另存 3 张夜间颜色贴图。本轮尺寸用于本地构建比较，VRChat 发布包需在上传前单独测量。

## Blender 总装试摆

[房间总装.blend](房间设备/房间总装.blend) 是摆位工作文件。按相对路径链接房间和设备，请保留源文件的目录结构。统计原模型时排除此文件。视口隐藏了天花板等遮挡物，可用 Alt+H 恢复。总装包含办公椅和空调毯，当前导出脚本只取椅子。F15 下方使用 Arturia 包装盒，缝纫桌下只放四个重建版 Bambu 耗材盒。

摆位入口在 `export_props.py` 的 `room_props` 和 `desk_props`。当前以手调后的 `房间设备/房间总装.blend` 为准。旧脚本 `.work/assembly/build.py` 会覆盖总装并丢失手接线缆和新版摆件，请勿直接运行。便携屏、F15 和螺丝刀支架用本地网格副本，支架副本的内挡块已给手柄孔让位。打印件用项目 STL，其他链接网格随源文件更新。Dell 收纳参考 IMG_8270、IMG_8649–8652 和展开录像，便携屏的 Closed_Folded 为 1，调为 0 前先移开键鼠。两条键鼠线为独立曲线，后板接点估计，未接入导出脚本。便携屏合盖时检测到 15 个近零面积面，保留原网格待复核。线缆已由用户手动接好。

G432 按[耳机位置](../录音录像/耳机位置.jpg)挂在 ROG 机箱玻璃侧的顶前角。耳机线从左耳垂下，后段走向暂估。宜家灰盒按[磁铁位置](../录音录像/磁铁位置.jpg)移到缝纫桌末端，保留盒内七块裸磁铁，外侧三块打印件各自独立，暂按异形、圆形、方形向外排列。外侧磁铁和耳机线目前仅在 Blender 总装中。

### 设备摆位补充

以坐在电脑桌前的方向为准。TI-84 和龙泡泡放在增高架靠床的左端，海螺和星见雅放在 ROG 顶部。鼠标垫长边按用户确认的 26 cm，短边按 9:8 估为 23.1 cm，厚度沿用 3.2 mm。参考 IMG_8276 调整鼠标与键盘的间隔。MiniLab 的脚直接落在桌面。

Gemini 三脚架与笔记本底箱相邻，线接 F15 左侧。接头尺寸和线型是估计值。其余散件集中到缝纫台，晶洞两半沿用原有大小比例，最大水平跨度约 66 和 71 mm，参照约 75 mm 的珠针盘。色卡座放在灰盒上方的黑色收纳包上。九支笔沿用 MarkerSetup.cs 的静止姿态，颜色暂共用源材质。

总装新增摆位在 `.work/assembly/equipment.py`。鼠标垫与晶洞源文件的尺寸修正脚本为同目录的 `resize_pad.py`、`geode_scale.py`。本轮未同步 Unity。溜溜球在 Blender 暂放缝纫桌，现有 Unity 重生点仍在 Dell 前地毯。旧交互的桌面让位距离及鼠标垫落点还需按新尺寸复核。

### 旋转色卡座

[旋转色卡座.blend](房间设备/旋转色卡座.blend) 使用 MakerWorld 188119 的上下盘与原始圆角色片，直径约 140 mm。80 片沿槽位每 4.5° 放一片，按下盘凸轮决定高度。色序和橙色标识根据 IMG_8293–8295 复原，颜色为目测近似。单网格、单材质，贴图内嵌。Bottom、Top 和 Swatch 00–79 顶点组保留部件划分。当前是静态装配，尚未接入旋转交互。原件共 105,256 个三角形，游戏内版本仍需单独验收。生成脚本见 `.work/swatch/atlas.py` 和 `.work/swatch/build.py`，后者生成 `.work/swatch/candidate.blend` 供检查。

### GameSir G7 SE 手柄

[手柄源文件](房间设备/手柄_GameSir%20G7%20SE.blend) 的本体来自 [新版 GLB](../GameSir_G7_SE%20%281%29.glb)，共 108,036 个三角面，已打包底色、法线和粗糙度贴图。GLB 不含线缆，沿用旧版线缆并调整 USB-C 接头和出线弧度。线缆独立为 GameSirCord，共 4,244 个三角面。本体和线缆各用一个材质。原文件备份在 .work/g7_glb/before/，转换脚本为 .work/g7_glb/build.py。此次替换已同步到 Blender 总装，Unity 尚未更新。

### 总装更新 · 机箱与增高架摆件

本轮在已有 13 条曲线的总装内局部更新。机箱顶面斜度按网格估计为 7.5°。星见雅与海螺沿坡面摆放，龙泡泡放在增高架左侧。三件均链接下列单件源文件，每件一个网格和一个材质。

- [星见雅](房间设备/星见雅.blend) 沿用手制模型的贴图和内部机构，按毫米转换为米，焊接重合顶点，打包贴图。内部装配件仍有相交，未改动齿轮啮合和机构位置。
- [龙泡泡](房间设备/龙泡泡.blend) 由两份点击器原始 STL 分别减面，按圆形接合面对齐。沿用 0.72 倍打印比例。
- [白色海螺](房间设备/白色海螺.blend) 从 LargeConche.stl 清理碎片、修补和减面。沿用 0.58 倍打印比例。

处理脚本与备份见 `.work/figfix/`。旧的 `prepare_prints.py` 和 `export_props.py` 仍用旧版打印件，后续导出前需要更新。DeepSeek 审计早于本次修改。
