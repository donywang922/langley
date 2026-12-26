这里是处理完的blend文件

处理包括

* 删除不可见面
* 按约定拆分拆分物件
* 清理多余数据
* 统一数据格式

所有普通物品都采用同一套数据结构。

|数据|R / X|G / Y|B / Z|A / W|
|-|-|-|-|-|
|Color|基础色 R|基础色 G|基础色 B|AO|
|Surface|粗糙度|金属度|细节贴图遮罩|自发光遮罩|

给agents

在处理任务中，每次会处理一个blend文件。
文件具体规范遵循blender\_clear文件夹中的readme.md。
保留原始文件，新文件放到blender_clear文件夹。
在每次处理前，先汇报原始文件当前的面数和贴图大小，随后根据用户反馈处理。

---

# 处理手册（2026-12-24 重整）

> 上面 25 行原始约定保留。这里是现行规则；与旧实测记录冲突时，以这里和用户最新指示为准。
> 重整前的完整旧文档备份在 `.work/blender_clear/readme_legacy_before_reorg_20261224.md`，
> 只作追溯，不再当操作规范。

## 1. 路径与工具

| 用途 | 位置 |
|---|---|
| 原始文件（只读，不改） | `D:\langley\Blender\<名称>.blend`（部分设备在 `Blender\房间设备\`） |
| 成品 | `D:\langley\blender_clear\<名称>.blend` |
| 本次任务工作目录 | `D:\langley\.work\blender_clear\<asset>\`：脚本、日志、报告、备份、`previews/` |
| Blender | `D:\SteamLibrary\steamapps\common\Blender\blender.exe`（5.3.1） |
| 工作区 Python（有 Pillow/numpy） | `C:\Users\donyw\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\python\python.exe` |
| InstaLOD Studio | `C:\Program Files\InstaLOD Studio\InstaLOD Studio.exe`（实际 SDK 2026 v7.9） |

Blender 后台调用用 `--background --factory-startup --disable-autoexec FILE --python-exit-code 3 --python script.py`，
用 `*>` 把长日志写文件，只回传退出码与结论。PowerShell stderr 的 `NativeCommandError` 可能只是
Blender 的 `DeprecationWarning`，先看退出码和日志中的 `Traceback/AssertionError`。
**Blender 自带 Python 没有 Pillow**：需像素采样时先用工作区 Python 解码为 `.npy`，Blender 内只 numpy 读取。
Pillow 行0是顶部，Blender UV.v 向上，采样前要翻转。长 Python 写文件再运行，别塞进 `python -c`。

## 2. 每次的标准流程

1. **先只读盘点并汇报**：原文件 SHA/字节、对象/网格/材质、修改器、每对象顶点/边/多边形/三角数、
   打包贴图像素尺寸/色域/字节；别只报多边形不报三角，也别凭材质名猜贴图用途。
2. **保留原件字节**：不改原路径；工作目录留 `source_copy.blend`。若用户把预处理稿直接放在
   `blender_clear/`，先原样备份到工作目录并从备份重建，不能把用户手交稿或原件保存掉。
3. **看穿再改**：导出逐面/UV/连通体、看打包图与实拍；材质区分“当前渲染用”的 albedo、normal、
   emission 等与“未来预留”的 `Surface.B`。用户反馈优先，不默默扩大范围。
4. **可重复脚本处理 → 新进程只读审计 → 同设置渲染对照**。任何错误中间稿立即用备份恢复，只在
   `.work` 标 `REJECTED/…`，不能留在交付路径。
5. **交付**：成品链接与当前磁盘 SHA/字节、原件未改校验、前后数量/材质/遮罩事实、预览与局限。

## 3. 统一数据格式与材质规则（现行）

普通成品每对象一网格；通常一材质槽，确需共享或按表面分流时可用多槽（例如电脑桌的顶点色/细节纹理
分流、显示器的纯色壳体/印刷纹理/屏幕分流）。**每个网格**都有两个 **CORNER / FLOAT_COLOR** 属性：

| 属性 | R | G | B | A |
|---|---|---|---|---|
| `Color` | 线性基础色 R | G | B | 射线 AO，数据 |
| `Surface` | 粗糙度 | 金属度 | **细节贴图遮罩（未来用）** | **自发光遮罩** |

- `Color.RGB` 线性。采样原纹理按每角最近纹素取原值后由 sRGB 转线性；AO **不乘进基础色**。
  AO 正式参数：64 条余弦加权半球射线、半径 .5 m、bias .0008 m，以所在面几何法线为轴，对最终
  网格 BVH 计数 `1-hits/64`，只写 `Color.A`，不接线；狭缝内低值是正常辅助数据。含多个独立
  网格的资产按**每个最终网格自身 BVH 隔离**计算（与逐网格删面同一口径），不用别的网格遮挡；
  这样某个部件未来独立运动后 AO 数据也不会引用已移开的邻居。
- `Surface.R/G` 来自原材质实际粗糙度/金属度；**`Surface.A` 固定语义为自发光遮罩**，不再是一般
  “预留”通道。按该表面的自发光遮罩需要填写；当前成品没有自发光用途时保持 0。
- **`Surface.A` 只是 0/1 遮罩，不是发光强度。** 发光强度/颜色仍由材质本身保存：房间吸顶灯
  用独立 `CeilingLampSurface`，原暖色发光色、固定强度 `1.3` 是常量，`Surface.A=1` 仅表示
  “该表面当前自发光”；`RoomShared` 的普通白漆/门/踢脚等不发光 (`A=0`、无发光连线)。
  不能用 `Surface.A → Emission Strength` 这种旧房间写法；那会把遮罩误当强度且不统一。
- **复杂自发光仍然使用自发光贴图（emission texture）。** `Surface.A` 只是自发光遮罩，不是
  花纹/亮度纹理的替代，不要把复杂发光图案烘进顶点字段；有复杂自发光时应保留/制作专用
  emission 贴图并按原用途接到 Principled 的发光输入，参与当前渲染，不能因有 A 通道而删除或停用。
- **`Surface.B` 的语义（用户明确更正）**：它是给**未来细节贴图**预留的遮罩数据，只表达
  “以后希望在哪里加细节”，**与当前渲染无关**。不能在材质里把 B 接 Factor/Mix 或任何着色开关。
  B 只为 0/1 数据；同一多边形所有 loop 必须一致；不要求当前 UV 在 [0,1]、UV 有面积或当前
  真有一张细节图被采样——B=1 不是“现在有一张 detail 图在使用”的声明。
- **默认遮罩规则（2026-12-24 新增）**：**皮革、织物、3D 打印等有细密纹理的表面，默认
  `Surface.B=1`**。按材质/表面区域主动设置，不必等逐项点名；即使当前表面已用普通 albedo 或
  当前看起来平滑，也预留该细节遮罩。其他材料默认 0，用户点名某局部设 1 时照做。
- **纯色全部走顶点色；图集只留真正需要的花纹，并拆小（2026-12-24 剩余模型返修）**：
  纯色/常量基础色的表面必须用 `Color.RGB → Attribute(Color) → Base Color`，不要再为纯色留
  albedo 贴图。只有印刷文字/Logo、花纹、织物图案、法线、自发光等真实细节才留现役贴图。
  atlas 删去未用区、裁小或降采样（本轮显示器壳体的 2048² 图集只留连续 UV 的印刷/渐变面并
  重采样为 512²，纯色面全部改顶点色；百叶窗原 ±1 级绳部微颗粒也并入顶点色并删图）。
  **不要为去掉 `Surface.B` 的着色作用而把仍需要的细节图删掉**；同一网格可拆材质槽，让
  顶点色面和现役纹理面分别直连各自 Principled，而不是用遮罩在 shader 里 Mix。专用整幅复杂
  花纹图（门垫曼陀罗、靠垫红白条纹、墙面/地毯/夜景）不是可省的纯色图，保留其完整图案。
- **当前渲染保留原有着色贴图，法线/自发光合法。** 当前格式没有禁止 normal、emission、bump/sheen
  等现役贴图；不能以“统一成 Color/Surface”或“旧图不在新格式”为理由删。原 albedo 通常
  `Image.Color → Principled.Base Color` 直连；法线保持原色彩空间/空间/强度，例如
  `Non-Color Image → Normal Map(TANGENT, 原 strength) → Principled.Normal`；emission 等照原。
  这些贴图按原用途真实参与渲染，不是多余数据。只有用户明确要求改顶点色/重建材质时才替换。
- 顶点色材质：`Attribute(Color).Color → Principled.Base Color` 可直连；`Surface.R→Roughness`、
  `G→Metallic` 可取原值常量；**`Surface.B` 永不参与当前节点运算**。贴图/顶点色皆可时以用户指示为准。
- **已废止的旧接法**：旧笔记的 `Attr Color→MixRGB.Color1、Image→Color2、Separate(Surface).B→Factor、Mix→Base`
  是把未来遮罩误当现役混色的错误实现，不要复制。未来真正要加细节贴图的节点接法等用户另行指定。
- 清数据只清确实无用户的旧图集/旧材质/孤立块/未用辅助；**不得以精简为名删仍参与渲染的图**。
  `Color` 设为 active/render color；成品通常无 orphan/modifier/library，删除后刻意开口的 boundary 如实报。

## 4. 不可见面的现行定义与清理（用户最终口径）

**定义：只把该模型自身当作遮挡体；从模型周围所有角度都不能看到的面，才是不可见面。不考虑实际场景中
的摆放，不考虑房间墙、柜、地板遮挡；背面、贴墙侧、底面及地面以下方向都属于可观察方向。**
这是当前默认的“清理不可见面”，不是“房间里看不见”。房间/摆放特定裁切需用户另行明确，不能默认套用。

- **同一 `.blend` 里有多个网格体时，它们代表未来会独立动画的部件：遮挡清理必须每个网格单独做。**
  每次只把当前这一个网格当遮挡体做 InstaLOD，其他网格不参与遮挡、不改动；绝不把“只在另一个
  部件静止时被挡住”的面删掉。电脑桌的 `ComputerDesk` / `MonitorRiser` 保留为两个独立网格
  （不再合并），窗扇/固定窗/玻璃/外框、房间各部件同样各自处理。单网格资产自然就是该网格自身。
- **2026-12-24 剩余九件实测（原生 InstaLOD，逐网格独立）**：InstaLOD 原始遮挡三角数→按“整面
  全遮挡才删”实际删面：房间 40tri→仅 `ClosetDoors` 2poly（其余被标遮挡的三角落在 33 个
  部分遮挡的多边形里，整面保留）；ASUS 显示器 414tri→158poly；Acer 显示器 140tri→78poly；电脑桌
  `ComputerDesk` 88tri→4poly、`MonitorRiser` 13tri→0poly；百叶窗 32tri→10poly（525tri）；
  柜子、窗、门垫、靠垫 0。**不能把原始遮挡三角数当删除多边形数。** 旧显示器按房间视点、
  旧电脑桌合并且按相机剪裁、旧窗按 0–68°视点等实现均已被本口径取代，不沿用其删面。
- **首选直接调用 InstaLOD Studio 的原生 Occlusion Culling**，不要每件自己写射线采样探针。
  - Studio 启动会加载 `Documents\InstaLOD Studio\Python\*.py`，注册
    `instaLOD.RegisterOnInitializeCallback(on_initialize)`，`on_initialize(api)` 的 `api` 是
    `instaLOD.IInstaLOD`。调试尽量复用已开进程/GUI/Python 控制台，**不要每改一次参数就重启 Studio**；
    用完删除自己放到用户脚本目录的脚本和 `__pycache__`，只把脚本留在 `.work`。
  - `mesh=api.AllocMesh()`；用 `VertexPositions.append(instaLOD.InstaVec3F(x,y,z))`、`WedgeIndices.append(i)`
    填三角网格（本床 3,638v/6,970tri）；`FaceMaterialIndices`/`FaceSmoothingGroups` 每三角一项；
    `CalculateNormals(45.0, True)`、`SanitizeMesh()` 后 `IsValid` 才为 True（否则 `Execute` 抛
    unknown exception，不是授权问题）。
  - `op=api.AllocOcclusionCullOperation()`、`s=instaLOD.OcclusionCullSettings()`；
    **`Mode=AutomaticInterior`、`DataUsage=RemoveGeometry`、`CullingStrategy=Face`、
    `AdjacencyDepth=0`、`Deterministic=True`、`Resolution=1024`、`AutomaticPrecision=Normal`**；
    `res=op.Execute(src,out,s)` 返回 `Success/IsAuthoriized/OccludedFaceCount/Percentage`。
    **默认 `SubMeshByFaceAdjacency` 会把整组连通体当子网格，本床返回 occluded0；要逐面必须设 `Face`。**
  - 把输出 `VertexPositions/WedgeIndices` 与输入的三角按顶点坐标精确键一一匹配（床：输出 5,792tri
    全匹配、0 未匹配）；不要直接相信计数后盲删。InstaLOD 是三角级，而 Blender 原网格含 quad/n-gon：
    **只有全部 loop triangles 都被判遮挡的原多边形才删；只要一条三角存活就整面保留**（不重拓扑）。
  - **布料边界保护**：薄布/裙边/褶皱的掠射小条可能被固定分辨率漏保护；在 InstaLOD 已判全遮挡的
    布面里，与任一保留布面共享顶点的多边形也保留，只删被待删面完全包围的内部面。这是保守保护，
    不引入另一套可见性。闭合硬表面件可直接用 InstaLOD 结果；实测开洞/异常再降保守度。
  - 最终床：InstaLOD 原始遮挡 1,178tri（床架104/床垫44/床单1030）→整面归并638poly→床单一环
    保护364→**实际删274poly（床架46、床垫13、床单215；三角6,970→6,494）**。只报删了多少 tri 时
    要区分 InstaLOD 原始三角输出与最终 Blender 网格实际删面，不能混。
- **其他几何操作只在用户要求/已确认时做**：焊接/平面合并要同设置渲染确认硬边不变；布尔只用于
  专门问题（见 cabinet/window 案例），不是通用模板；薄片、帘片、可开合件不可把暂时遮挡当永久不可见；
  删面后 boundary 是预期的，不要报成破面，但 inconsistent/loose/wire/zero-area 应为0。

## 5. 渲染 QA 与独立审计

- 预览只在内存中搭临时工作室，不保存 `.blend`；白色哑光易溢出，先低功率负曝光试一张定参数。
  最终 `final_*.jpg` **必须从最后定稿 SHA 重跑**；任何再保存/材质改动都会使旧 preview 过期。
- 对照至少整体、侧面、低角、关键细节；最好三套同设置：`orig_match`（原稿原材质）、
  `control`（当前材质但不删几何）和 `final`（成品），差值才可分解成材质 vs 几何效应。
  Pillow/numpy 统计 meanAbs、RMSE、max、>8级像素；放大差值图/裁切检查是否真实洞口、错位，还是
  降噪噪声。只消噪级差异/无洞口才交付。参考数值：床最终 orig_match vs final MAE .00257–.06764/255、
  RMSE .05765–.30657、max≤9；control vs final（纯删面效应）MAE .00063–.00943、RMSE .02727–.11267、
  max≤7、>8级像素0。数值不是放之四海皆准阈值，必须亲看差异图。
- **独立审计**用新后台 Blender 只读打开最终成品，写 `audit_final.json`：磁盘 SHA/字节、原稿未改、
  datablock/orphan/library、每对象 stats/位置/bbox/修改器/UV/属性、bmesh 拓扑；
  逐材质查实际连线（R→rough/G→metal、**B 无任何连线**、当前 albedo/normal/emission 实际生效）、
  图尺寸/色域/packed bytes/内容 SHA/相对路径/users；`Color` 有限、AO 范围、`Surface` 每面全环一致、
  独立重采样 RGB 误差、期望 masked polys；记录实际保留/删除依据及预览哈希。
- 相对打包路径坑：`save_as` 到成品后设 `img.filepath="//<图>.png"` 再保存稳定；报告前重新查
  当前磁盘哈希。文件若被外部重保存，旧审计只代表旧 SHA。**未验证的不说通过。**
- **2026-12-24 剩余九件 pass2 验收入口**：总审计 `.work/blender_clear/batch/audit_pass2_final.json`
  （新后台 Blender 只读重开成品；九件 `AUDIT_PASS2_OK`，每网格重算 AO、链接审计、零 orphan、
  九份旧稿备份哈希通过、71 个原始稿未改、床未改）。各资产目录的 `audit_final.json` 已换成
  pass2 审计，旧版改名 `audit_pass1_superseded.json`；新预览为各目录
  `previews/pass2_final_*.jpg`（从最终 SHA 对应候选渲染），**更早的 `previews/final_*.jpg`
  是 pass1 历史，不能再当当前成品外观**。pass2 的同设置前后对照：门垫四视角 MAE≤.001/255、
  max≤4；百叶窗四视角 MAE≤.03、max≤7；电脑桌四视角 MAE≤.07、max≤33（像素差>8级≤.02%，
  是极稀疏降噪/边缘差）；显示器 overview/back 平均绝对差≤.92/255、>8级像素≤0.51%，主要给
  512² 印刷图的小字边缘，整体、背面、开合窗细节均亲看过无洞。重建材质时原 Principled 的
  非默认项（尤其显示器的 `Specular IOR Level` 壳体 .22/.18、屏幕 .30/.20）必须原值带过，
  否则会明显泛白；已修并重渲确认。剩余九件原生减面复核：门垫/靠垫沿用用户原 AutoLow
  490/5098tri；其余单网格最多为房间地毯 17,966tri，本轮没有新增触发 AutoLow 的高面件。

## 6. 各资产现状与可复用入口

下表是索引/案例，以 2026-12-24 pass2 后磁盘实物为准；精确数值读各自 `.work/blender_clear/<asset>/audit_final.json`（已是 pass2），
全局汇总在 `.work/blender_clear/batch/audit_pass2_final.json`。**床本轮未动**；其余九件 pass1 的旧 B/A 接法、旧口径删面/合并均已返修。
旧的 `process_desk.py`、`process_room.py`、`process_window.py`、`apply_cull.py` 等只留历史，不要再直接运行覆盖成品；
pass2 可重复入口都在 `.work/blender_clear/batch/`：`prepare_cull_jobs.py → instalod/worker_template.py → build_cull_selection.py → build_*.py → audit_pass2.py`。

| 资产/目录 | 已做处理与关键经验 |
|---|---|
| **床** `bed/` | 最新最终文件 SHA `af35378f…f521d84`、1,225,105 B；`BedFrame/BedSheet/Mattress`，3 材质 `BedFrameSurface/BedSheetSurface/MattressSurface`，3 张打包图 `BedPine.png`(1024×512 sRGB,570,379B,无损重编码同像素)、`BedSheet.png`(512²,344,775B 原字节)、`BedSheetNormal.png`(256² Non-Color,1,746B 原字节)。床单当前 albedo 直连 + NormalMap(TANGENT,strength .5) 正常生效；床垫由 JoineryAtlas 改线性顶点色（旧图/材质才删）。按当时用户点名仅织物床单 B=1(全3,784面)，床架/床垫 B0；按新默认规则以后对织物/皮革/打印类主动设1。InstaLOD AutomaticInterior Face 清理见第4节；最终 v/e/p/loops/tris=**3,502/7,440/3,961/14,416/6,494**，独立审计 OK、最终9视角重渲无洞。入口 `instalod/{export_input_mesh,run_occlusion,build_selection,apply_fringe}.py`、`{process_bed,audit_bed,render_studio,compare_renders}.py`。此目录旧 `probe_visibility.py` 房间视点手写探针仅历史，不再用于最终。|
| **房间** `room/` | pass2 最终 SHA `8e50b7c4…39273`、5,401,689 B；**18 个独立网格**，总 v/e/p/t **12,259/22,829/10,666/23,028**。每个网格都有 `Color`+`Surface`；原 `RoomShared`/`CeilingLamp` 的 `Surface.A→Emission Strength` 错接已拆：普通 13 件共用 `RoomShared`（无发光连线，A=0），吸顶灯单独 `CeilingLampSurface`（原暖发光色常量、强度1.3，A=1全161面）。墙/地/顶/窗外夜景保留专用现役纹理（非纯色 atlas），Carpet/Wall/Ceiling/WindowNight 四件补 `Color`+`Surface` 数据；Carpet 原法线强度.66、Wall原法线强度.35；Carpet 面料 B=1 全8,369面；WindowNight 复杂自发光仍直接 Image→Emission Color，A=1全860面；其余 B/A=0。逐网格原生 InstaLOD：仅 ClosetDoors 删2poly（499→497，tri1166→1162），其余17网格整面删0；逐网格隔离 AO。入口 `batch/{build_room,audit_pass2}.py`、`room/render_preview.py`。|
| **电脑桌** `desk/` | pass2 最终 SHA `9ba5e1da…414f3`、164,838 B；**恢复为两个独立网格** `ComputerDesk`(416v/322p/724tri，删4个接触/不可见面) 与 `MonitorRiser`(334v/506p/652tri，部分遮挡3面整面保留，删0)；合计 v/e/p/t **750/1,564/828/1,376**。不焊成一格、不按相机裁剪。两个网格共用两材质：`DeskSurface` 顶点色纯色件 + `DeskDetail` 现役256²图（木纹架、打印层纹、桌沿破损，原1024图集已裁小）；**B 不再 Mix**。`Surface.B=1` 仅升降架三条3D打印脚 **456面**（木头搁板50面及桌面B=0），A=0。原焊接/清螺丝孔/WeightedNormal 修复保留，逐网格隔离 AO。入口 `batch/{build_desk,audit_pass2}.py`、`desk/render_studio.py`。|
| **百叶窗** `blinds/` | pass2 最终 SHA `8ddcada4…74f088`、98,585 B；360v/544e/**256p/1,037loops/525tri**。逐网格原生 InstaLOD 实删 **10poly/32tri**（556→525；闭合网格因此有意开51条边界，渲染对照 MAE≤.03、max≤7、无可见洞）。原近似纯色微颗粒现全走顶点色；`BlindsDetail.png`、旧材质/图节点全删，零图，`BlindsSurface` 直连 `Attribute(Color)`。`Surface.B=1` 仅绳/绳系 **58面**（原68中有10面随遮挡删除），198面B=0，A全0；隔离 AO。入口 `batch/{build_simple,audit_pass2}.py`、`blinds/render_studio.py`。|
| **门垫** `doormat_instalod/` | pass2 最终 SHA `325b9838…2f37d1`、6,109,980 B；沿用用户原 InstaLOD AutoLow **409v/865e/490poly=490tri**，未再动几何，原生遮挡复核0。`DoormatPattern`（现役曼陀罗图案，直连 Image）/`DoormatPlain`（57个UV退化多边形的Color顶点色回退）两槽，因无UV面积的三角无法采样图案；**不再用B选择shader分支**。全490面 `Surface.B=1`（地毯织物默认，含57个无UV面，B不是有效性标志），A=0，R .88–.93/G0来自原稿。整幅专用花纹图改名 `DoormatPattern.png` 2048²、原打包5,990,056B字节保留；非纯色可删图集。AO按单网格重算。入口 `batch/{build_simple,audit_pass2,render_doormat_quick}.py`。|
| **靠垫** `cushion_instalod/` | pass2 最终 SHA `ddcfa7a6…7ab083`、2,765,539 B；沿用用户 AutoLow **2,645v/7,741e/5,098poly=5,098tri**，原生遮挡复核0。单一 `CushionSurface` 直连现役洗棉红白条纹图 `CushionPattern.png`(2560×2048,2,491,657B原字节)；R .87/G0，B=1全5,098面（棉织物），A=0。**B→Mix链已删除**，纯数据。单网格AO重算。入口 `batch/{build_simple,audit_pass2}.py`。|
| **柜子** `cabinet/` | pass2 最终 SHA `d4780268…0e4671e`、96,840 B；240v/401e/158p/790loops/474tri，保持原 Boolean 外表面重建/去共面/去底面成果；原生 InstaLOD 单网格遮挡0。已完全符合现行：无图，单 `CabinetSurface`，`Color.RGB→Base`，`Surface.R/G→Rough/Metal` 无B/A连线，漆面B=0/A=0，AO/边界12为有意结果；本轮只重存并新审计。|
| **三联外开窗** `window/` | pass2 最终 SHA `d8246d63…aad1c`、129,440 B；四网格独立：WindowFixedPanes 16v/12p/24tri、WindowLeaf 560/493/1,098、WindowLeafGlass 8/6/12、WindowSurround 265/193/468；总计849v/704p/1,602tri。特殊直角窗框/五金保留；逐网格原生 InstaLOD仅部分遮挡、**整面删0**，开合/玻璃未再动几何。两顶点色材质 WindowEnamel(R.32/G0)/WindowGlass(R.13/G.56、Alpha .6原常量)，无图，B/A全0，无B/A节点连线；AO 按**每网格隔离**重算。入口 `window/render_studio.py`（`--open 68 --views openfront,openedge`）；审计 `batch/audit_pass2.py`。|
| **ASUS 显示器** `display_main/` | pass2 最终 SHA `ae312d60…cfd2f7d`、217,748 B；单网格 `Monitor_ASUS_VG279Q3A` **1,547v/2,527e/1,078p/4,436loops/2,280tri**。逐网格原生 InstaLOD 414tri遮挡→整面删158poly(1236→1078)，部分48poly保留。**纯色/低细节改顶点色**：壳体936面退化UV采样单色色块→顶点色直连；屏幕1面默认近黑均匀渐变→均值线性色顶点；**2048²旧壳体图+1024×576旧屏图缩为一张512² `VG279Q3A_Print.png`（85,482B）**，仅141面带ASUS/TUF印刷字/压纹/连续渐变继续直连 Image。三槽 `VG279Q3A_Surface`(顶点壳体)、`VG279Q3A_Print`(纹理)、`VG279Q3A_Screen`(顶点屏)。`Surface.R/G` 保留源逐角粗糙度/金属度(屏R.26/G0)，B=0/A=0；原壳体Specular IOR Level .22、屏 .30保留。旧房间视点裁切/外链图已废弃，逐网格AO重算。|
| **Acer 显示器** `display_secondary/` | pass2 最终 SHA `de4a76ec…31b70`、185,703 B；单网格 `Monitor_Acer_SA240Y` **1,370v/2,472e/1,119p/4,498loops/2,260tri**。逐网格原生 InstaLOD 140tri→删78poly(1197→1119)，部分33poly保留；源稿2个极小反向三角(170/171,各8.5e-6m²)翻转，其余面不动，inconsistent=0。顶点色壳体641面+屏幕1面、印刷/渐变纹理477面；**2048²壳体图+1024×576旧屏图缩为一张512² `SA240Y_Print.png`（53,024B）**。三槽 `SA240Y_Surface`/`SA240Y_Print`/`SA240Y_Screen`；B=0/A=0；壳体Specular .18、屏 .20、屏R.30保留；逐网格AO。旧`final_*`/`audit_pass1`仅历史。|
## 7. 不要重复的坑（交给下一个 agent）

- **不要把 `Surface.B` 当现役 shader 开关，不要为统一格式删法线/自发光/其它现役贴图**；这两条已造成床一次完整返工。B 只是未来细节预留，皮革/织物/3D打印等细纹面默认1。`Surface.A` 已固定为自发光遮罩，复杂自发光仍用 emission 贴图。
- **不要每件手写可见性探针。** 默认定义是隔离模型全方向，直接用 InstaLOD 原生 Occlusion；若用自写射线采样，必须区分严格/宽松域、多 seed、局部顶点索引等，容易漏掠射薄片，且结果只是一组有限样本，不应当成严格证明。旧床笔记的失败迭代细节保留在备份，不再推荐。
- **InstaLOD 三角结果不能直接当 Blender 多边形结果。** 要一对一坐标匹配、整面归并、布料保护环、实际渲染差值确认，不能只看 OccludedFaceCount。
- **多网格资产禁止合并后按整件遮挡/减面。** 每个网格代表将来会单独动的部件，必须分别作为独立遮挡域；
  旧电脑桌把两个网格焊成一个、旧显示器按房间摆放删面，均已作废。也不要为了“统一”把桌子的实体独立部件
  合掉；保留原对象名、原点/变换/父子关系与独立数据。
- **`Surface.A` 不是发光强度，`Surface.B` 不是细节贴图的现役 Mix Factor。** 拆遮罩时要同时重接材质：
  发光色/强度用材质常量或真正 emission texture → Principled；纯色顶点面与印刷/花纹面用独立材质槽直连，
  不要把别的新属性改名后继续当 shader 开关。整幅织物/地毯图案不能粗暴降成少数顶点色（会毁花纹）。
- **重建 Principled 必须保留原非默认值。** 显示器壳体/屏幕原来的 `Specular IOR Level` 分别 .22/.30（ASUS）、
  .18/.20（Acer），默认 .5 会让整机明显泛白；屏幕和壳体 spec 不同时拆成各自顶点色材质。着色重建后要
  与改动前同机器同设置重渲数值对照；旧 preview 若来自不同 power/采样设置不能直接判材质退化。
- **大 token 消耗教训**：不要把长日志、大 JSON、整份 README、重复渲染图都塞回上下文；日志落盘只读结论；一资产一次盘点/处理/审计，出错先定位根因并单元验证，不要盲目多 seed 多轮穷举。每资产独立新会话 + 只读本手册即可。
