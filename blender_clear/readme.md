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

普通成品每对象一网格、一材质槽（确需共享也可）；每网格两个 **CORNER / FLOAT_COLOR** 属性：

| 属性 | R | G | B | A |
|---|---|---|---|---|
| `Color` | 线性基础色 R | G | B | 射线 AO，数据 |
| `Surface` | 粗糙度 | 金属度 | **细节贴图遮罩（未来用）** | **自发光遮罩** |

- `Color.RGB` 线性。采样原纹理按每角最近纹素取原值后由 sRGB 转线性；AO **不乘进基础色**。
  AO 正式参数：64 条余弦加权半球射线、半径 .5 m、bias .0008 m，以所在面几何法线为轴，对最终
  网格 BVH 计数 `1-hits/64`，只写 `Color.A`，不接线；狭缝内低值是正常辅助数据。
- `Surface.R/G` 来自原材质实际粗糙度/金属度；**`Surface.A` 固定语义为自发光遮罩**，不再是一般
  “预留”通道。按该表面的自发光遮罩需要填写；当前成品没有自发光用途时保持 0。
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

## 6. 各资产现状与可复用入口

下表是索引/案例，不是规范来源；精确数值读各自 `.work/blender_clear/<asset>/audit_final.json`。
标注「旧遮罩实现」的资产是在用户语义更正前完成，现役图被错误接到 B/Mix；尚未自动迁移，后续
修改或重处理时按现行规则（当前贴图直连、normal/emission 保留、B 只作未来遮罩并按材质默认）。

| 资产/目录 | 已做处理与关键经验 |
|---|---|
| **床** `bed/` | 最新最终文件 SHA `af35378f…f521d84`、1,225,105 B；`BedFrame/BedSheet/Mattress`，3 材质 `BedFrameSurface/BedSheetSurface/MattressSurface`，3 张打包图 `BedPine.png`(1024×512 sRGB,570,379B,无损重编码同像素)、`BedSheet.png`(512²,344,775B 原字节)、`BedSheetNormal.png`(256² Non-Color,1,746B 原字节)。床单当前 albedo 直连 + NormalMap(TANGENT,strength .5) 正常生效；床垫由 JoineryAtlas 改线性顶点色（旧图/材质才删）。按当时用户点名仅织物床单 B=1(全3,784面)，床架/床垫 B0；按新默认规则以后对织物/皮革/打印类主动设1。InstaLOD AutomaticInterior Face 清理见第4节；最终 v/e/p/loops/tris=**3,502/7,440/3,961/14,416/6,494**，独立审计 OK、最终9视角重渲无洞。入口 `instalod/{export_input_mesh,run_occlusion,build_selection,apply_fringe}.py`、`{process_bed,audit_bed,render_studio,compare_renders}.py`。此目录旧 `probe_visibility.py` 房间视点手写探针仅历史，不再用于最终。|
| **房间** `room/` | `process_room.py→audit_final.py`；墙/地/顶/窗外夜景保留专用纹理，其余普通件共用无贴图 `RoomShared`。旧实现可能沿用旧 B 接法，勿当现行材质模板。 |
| **电脑桌** `desk/` | `DeskDetail.png` 256² 从原共享 JoineryAtlas 只用到的木纹/3D打印层纹/封边胶线区裁出，原图其余丢弃；曾焊合重面并保留硬边、应用 Weighted Normal；三只打印脚螺丝眼布尔清孔后剔除接触不可见面45。**旧遮罩实现**：把 Surface.B 当 Mix Factor 使用，待迁移；保留脚本 `process_desk/build_desk_detail/audit_desk/render_studio`。 |
| **百叶窗** `blinds/` | 用户说可能没有不可见面→**一面未删、顶点未焊**，只固化 Weighted Normal；旧 `JoineryAtlas` 删，改单图 `BlindsDetail.png` 256²仅重采样原绳区（原图只是±1级微颗粒，不能虚构绳纹）。**旧遮罩实现**：B=1 曾限定绳系68面并驱动 Mix，待迁移；`BlindsDetail` 是现役 albedo 不应当 Detail 未来用。 |
| **门垫/靠垫（InstaLOD 稿）** `doormat_instalod/`、`cushion_instalod/` | 用户已用 InstaLOD AutoLow 减面后交来，只准整理顶点数据→不改几何/不焊不补洞；原 raw 是破碎薄壳非水密。重建 CORNER FLOAT_COLOR Color/Surface；门垫颜色/粗糙度从原高模传回，靠垫烘原 albedo+cotton，AO 只数据。**旧遮罩实现**：把 B=1 当“当前 UV 有效、实际读图”的标志，门垫还让56个零UV面积三角B0走顶点色；与现行规则冲突，仅历史。靠垫织物按新默认本应B1；门垫织物同理。 |
| **柜子** `cabinet/` | 原29个闭合盒穿插共面曾产生黑条纹；用户要求时用 Boolean UNION 重建外表面、dissolve共面、去地面以下3底面；全部顶点色 `CabinetSurface`、无图，R.67/G0/B0（漆面非上述细纹类默认0）。入口 `process_cabinet/audit_cabinet/render_studio`。 |
| **三联外开窗** `window/` | 特殊开合机构：去除连接处圆倒角并布尔重焊成直角，按开窗全行程0–68°多视点剔除室内不可见背面；顶点色保留材质实际粗糙度（漆.32、玻璃.13/.56、alpha.6常量），玻璃双面。旧实现 B全0非织物/打印类；脚本 `process_window/audit_window/render_studio`。这些是专门返修不是通用减面模板。 |
| **两台显示器** `display_main/`、`display_secondary/` | 按**当时**实际房间摆放视点只删内部微面，保留全部原材质/albedo/screen/normal/UV/Surface/法线不改顶点色；并提醒“正面看”会误删实际从床侧可见的背壳。该口径属“实际摆放特定”，与现在默认隔离全方向不同；入口 `apply_cull/audit_display/render_studio`。 |
| **其他** | `.work/blender_clear/{doormat,blinds,desk,room,...}/render_studio.py` 可参考临时灯光/相机，但每资产分别设 power/exposure；新资产放独立目录独立输出，不运行旧脚本覆盖完成品。 |

## 7. 不要重复的坑（交给下一个 agent）

- **不要把 `Surface.B` 当现役 shader 开关，不要为统一格式删法线/自发光/其它现役贴图**；这两条已造成床一次完整返工。B 只是未来细节预留，皮革/织物/3D打印等细纹面默认1。`Surface.A` 已固定为自发光遮罩，复杂自发光仍用 emission 贴图。
- **不要每件手写可见性探针。** 默认定义是隔离模型全方向，直接用 InstaLOD 原生 Occlusion；若用自写射线采样，必须区分严格/宽松域、多 seed、局部顶点索引等，容易漏掠射薄片，且结果只是一组有限样本，不应当成严格证明。旧床笔记的失败迭代细节保留在备份，不再推荐。
- **InstaLOD 三角结果不能直接当 Blender 多边形结果。** 要一对一坐标匹配、整面归并、布料保护环、实际渲染差值确认，不能只看 OccludedFaceCount。
- **大 token 消耗教训**：不要把长日志、大 JSON、整份 README、重复渲染图都塞回上下文；日志落盘只读结论；一资产一次盘点/处理/审计，出错先定位根因并单元验证，不要盲目多 seed 多轮穷举。每资产独立新会话 + 只读本手册即可。
