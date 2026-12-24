# Langley VRChat 房间性能优化任务书

## 可直接发给 DeepSeek 的指令

请在 D:/langley 当前工作区按本文执行。先读 AGENTS.md、交互计划.md、技术计划.md，以当前场景、脚本和用户已确认效果为准。目标是在保留画质、交互、桌面和 PC VR 兼容性的前提下降低帧耗时。范围包括 Udon、物理、相机、Shader、材质、静态处理和验证。保留美术源文件。先做 00，再按实测瓶颈逐项实施。每轮只改变一个因素，提交独立补丁和前后证据。没有运行环境时完成只读审计、测试工具和可独立审查的候选补丁，把缺测项写清，禁止猜测收益或直接应用未验证的场景迁移。不要重新构建世界、发布或重烘焙。

## 交接边界

- Unity 2022.3.22f1，Built-in Forward，VRChat SDK3 + UdonSharp。下文相对路径以 langley_vrc/Assets/Langley 为根。主场景 LangleyRoom.unity。保留 Single Pass Instanced、镜子斜投影、昼夜切换、玩家及镜中可见性。
- 先保存 git status、git diff、暂存区差异及本轮涉及文件含 .meta 的副本到项目根 .work/perf/各任务号/before。起草时 HEAD 短号 d546a60，工作区有并发编辑。已见 Equipment、MarkerPresentation、OfficeChair、PhoneStand、Prism、RoomLightSwitch、RoomTool、WallMirror、WindowBlinds、WindowHandle、Workstation 的 .cs 和 Shaders/WallMirror.shader 存在未提交修改。以接手时的磁盘内容为基线，不能仅从 HEAD 建副本。编辑前复查并发变化，只回退自己改的块。不要 reset、clean、覆盖用户改动或自动提交。
- 先在隔离副本测试写操作。允许 Unity 批处理做编译、只读检查和 ClientSim。原项目被占用时不要关掉用户的编辑器。禁止执行全量 AssemblySetup 生成流程、.work/assembly/build.py、SDK 构建、BundleCheck、光照烘焙或改 Blender 总装。不要升级 SDK、改全局画质、改第三方包或直接手改 Udon 生成资产。修配置时同步维护对应 Editor 逻辑，给现有场景提供最小增量迁移、预览和重复执行零差异测试。
- 本轮不减面、不改贴图尺寸、不合并全屋网格、不删交互、不降默认画质。需要重新烘焙、世界构建或美术调整的方案单列后续，不执行。20 MB 是技术计划的独立目标，历史 Windows 包约 69.8 MiB，早于后续修改。本轮不承诺包体指标。

## 00　先量出瓶颈

**已知快照**　项目根 .work/udon/scene-static.tsv 和 AuditRoomStatic.cs 是上次审计留档，可能未随 Git 分发。共 310 个 MeshRenderer，222 个当时启用，其中 34 个 BatchingStatic、42 个 ContributeGI、24 个有效日间光照图、157 个命中动态深度相机层。各项有重叠。按首个材质统计，Assembly 89、Standard 40、DeskSurface 32、ShadowReceiver 21、Flex 15。以上均非实际 draw call。Shaders 下共 28 个 .shader，包含离屏计算和夜间材质。此前 ClientSim 一次静置记录中 45 个活动工具、线缆和设备实例没有排队逐帧任务，仅覆盖这三类。勿用固定的 Udon/C# 倍数推算帧耗时。

**先交付一个只读 Editor 审计工具**，放在 Editor/Perf 下，输出 .work/perf/00。即使旧文件缺失也应能独立运行。无自动保存、无场景 dirty、无运行时依赖。

1. 遍历场景含禁用节点，区分 Renderer 类型、层级路径和稳定 ID、启用状态、每个 submesh 与全部 sharedMaterials、Shader、关键字、队列、pass、顶点属性、三角数、阴影、静态位、光照图与探针、层、包围盒、父级刚体、Animator、Pickup、Udon 引用。用实际 lightmaps 数组长度验证索引，排除 65534/65535。避免读取 renderer.material 造成实例化。
2. 导出每台相机及 RT 的分辨率、格式、MSAA、层掩码、刷新方式和调用者，另表列出 Blit、CRT、GrabPass、深度请求以及运行时材质替换。记录潜在匹配与实际执行的区别。用 Frame Debugger 核实重复 Pass、材质切换、未合批原因及各相机实际绘制。统计运行时材质数量，连续切换昼夜 20 次看是否增长。
3. 按脚本统计活动实例、Update 系列、延迟回调、物理事件、同步事件和唤醒来源。临时计数器只在诊断版启用，按窗口汇总，禁逐帧打印。记录刚体清醒数、碰撞对、FixedUpdate 次数和 GC 分配。诊断与计时分开跑。

**测法**　记录版本、硬件、分辨率、渲染比例、刷新率、VSync、镜子档位、人数和相机位姿。先用同机单人固定视角、相同负载对比。预热 30 秒，每组采样 30 秒，A/B 交替各 3 次，动作按相同时间线重复。关 Deep Profile，抓帧调试期间的数据不用来计时。报告每轮主线程、渲染线程、GPU 的帧耗时 p50/p95，区分等待与工作时间，不相加。补充 Udon、Physics、GC B/帧、Batches、SetPass、三角数、各相机耗时、显存或 RT 估算字节及采样来源。无法获取填 N/A。Unity 编辑器数据用于相对比较，ClientSim 功能通过不代表头显或多人通过。

|编号|固定测试场景|主要观察|
|---|---|---|
|A|门口看全屋，白天、夜晚各静置，镜子关|空闲 Udon、物理、动态深度图、材质|
|B|电脑桌近景，先静置再移动鼠标、轨迹球、笔和增高架上下的物品|投影、接触阴影、线缆、桌面着色|
|C|床边看地毯，铺被、抓起、松手至休眠，再次靠近|POM、双深度相机、求解和唤醒|
|D|同一床边视角开关镜子，再开关笔记本预览|镜面额外绘制、相机层和递归|
|E|放大镜与棱镜分别入画、同时交叠、移出视野|颜色拷贝、深度、透明排序|
|F|缝纫桌同时抛掷多件物体、三磁铁吸附、设备开停后静置|峰值、休眠、同步和 GC|

先在临时 Play 会话单独暂停一个子系统做归因，退出即恢复。深度相机冻结保留最后一帧可估算制图成本，接收端另做恒定返回 1 的测试变体测采样成本。两者分开测。镜子、地毯、被子同理。诊断关效果仅用于定位，不能作为交付优化。以耗时差和出现频率排序。如果主线程受限先做 01，渲染线程受限先做 02、03，GPU 受限先做 02、04、05。没有可靠计时则先做 01 的正确性检查与 02 的分类清单。

## 01　Udon 和物理

- 已有 RoomTool._Tick/_Watch、FlexLead._Follow、Equipment._Advance、Workstation._AdvanceDesk 及 RoomLightSwitch 通知。保留按需调度。查重复排队、停用后遗留事件、远端唤醒、越界复位、装备状态、掉落后的首次物理帧。重复抓放 50 次后队列不得累积。禁止再加每帧遍历全屋的管理器。
- 先查 MarkerPresentation.Update 的每支笔轮询。握持、归位、菜单跨盒边界分开处理。可利用已有事件，移动时保持响应，稳定后低频兜底。必须覆盖远端拿笔、晚加入、丢回盒中和盒外掉落。不要修改 QvPen 包。再逐项查 Prism、PhoneStand、WindowHandle、WindowBlinds、WallMirror、OfficeChair、YoYo、Duvet 的逐帧路径，已有早退先测成本。持握、VR 手位和快速运动保持原更新时序。禁止把所有回调统一降到低频。
- 找循环内查找组件、新建数组、字符串、无变化的 SetActive、材质写入和 Animator 参数设置。只缓存生命周期明确的引用。简单固定行程动画可单独试 Animator，比较常驻代价，保留 Udon 的状态和网络逻辑。无需批量转形态键。
- 检查睡眠被持续写 Transform 或速度打断、无意义 Stay 回调和高成本碰撞模式。只对已验证的物件调整。不能全局改物理步长或碰撞矩阵。验证投掷继承速度、地毯摩擦和高度、小物件防穿透、家具允许玩家穿过但托住物品、床碰撞开关、床外墙地边界。

## 02　活动物体阴影与接触阴影

- 入口 Editor/MovingShadows.cs、Shaders/MovingShadow.cginc、Assembly/MovingDepth.renderTexture。当前正交相机 2048²、层 23 和 13，接收端 3×3 采样。先列出每个候选的运动来源、投影去向和替代阴影来源。按路径加稳定 ID 输出保留、可移除、待核实及理由。
- 优先核对 Cable_G432、Cable_Pedal、两根显示器线、主机电源、缝纫机电源、路由器电源及网线。排除 FlexLead、运行时挂接、父级运动、顶点形变、间接手柄控制和隐藏后会启用的部件。无刚体或未烘焙都不能单独证明物体固定。已有等效烘焙阴影或确实不可见才移出，避免碰撞层和镜子掩码副作用。不能保真就保留到后续烘焙。
- 若制图仍贵，单独试静止时复用深度图。覆盖首次入场、拿放、物理滑动与睡眠、远端移动、传送复位、线缆回弹、百叶窗、椅子、被子、显示隐藏和昼夜切换。结束后必须有最后一次刷新。先核实 Udon 可用 API 和实测调度成本，漏任一来源就回退，不能靠每帧扫描全部 Transform。不得新增常驻相机。
- 若接收端更贵，先查不可能接收到动态投影的材质和重复采样。低采样核或低分辨率只做对照版，保持默认。改变尺寸要保持世界空间软边宽度，核对反向 Z、4.2 m 投影和三块遮挡平面。保留 GlassDepth 代理，禁止深度相机执行 GrabPass。
- DeskContact 的 7 个配置对象逐个验证，尤其挂在主机上的 G432。查悬空、收起、移出桌面、上下层和叠黑。ChairContact、被子及纸箱 AO 分开验收。不能靠删除全部接触阴影解决问题。

## 03　材质、Shader 与静态批处理

|处理组|涉及的 Shader|本轮动作|
|---|---|---|
|通用表面|Assembly、ShadowReceiver、DeskSurface、NightRoom、Standard|先查相同材质重复实例、关键字和实际 Pass。优先复用完全等价的材质，再考虑提取公共 cginc。保留各自的光照模型|
|形变及设备|Flex、OfficeChair、BunnyThrow、WindowBlinds、YoYo、DeathAdder、Workstation、DeskLED|保留局部坐标、顶点色、轴心、屏幕和设备状态，按使用路径查重复计算|
|地面及触点|CarpetPOM、DeskContact、ChairContact|按屏幕覆盖和可见性优化|
|光学与镜面|Optic、Prism、PrismLight、Focus、GlassDepth、Quartz、WallMirror|分别验证颜色拷贝、深度、透明及镜中效果|
|离屏模拟及其他|DuvetSolver、DuvetFabric、ThrowMotion、PalmRipple、LidInk、MirrorInk|先追踪脚本、RT 和材质引用，不能因场景没有直接引用就删掉|

1. 生成重复材质候选清单。比较 Shader、纹理和缩放偏移、所有属性、关键字、RenderQueue、Instancing、GI、启用 Pass、运行时写入者及昼夜替换关系。外观相同但独立变化的保留。首批只替换无独立状态且完全等价的一组，保存旧引用映射，不删除源资产。检查切灯、屏幕、纸箱 _PAPER_AO、_RECEIVE_MOVING 和 _NightST。
2. 共用源码只计维护收益。不要把 28 个强并成一个大 Shader，也不以减少文件数验收。只对 Frame Debugger 确认有成本的 Pass 做试验。保留 ShadowCaster、Meta、深度、雾、双眼、镜面和运行时关键字。不要盲加 noforwardadd 或全局裁剪变体。静态分析的理论变体数与实际编译数分别记录。
3. 分开判定 BatchingStatic、ContributeGI、遮挡与导航标记。Editor/AssemblyPhysics.cs 内 scaleInLightmap=0 的 12 个对象先保留探针策略。固定、同材质、同光照条件且不依赖局部坐标的物体才试静态批处理。若需比较，在隔离副本用编辑器实验记录内存、裁剪与批次数，注明构建后效果未测。不得改动烘焙数据或对整屋一键 Static。只有同一小区域同材质且总是共同可见才考虑局部合网格，保留各自碰撞和引用，本轮只出候选。

## 04　高覆盖像素与额外相机

- CarpetPOM 先核对远处是否仍执行步进和微阴影，比较近看、掠射以及床边远看。优先让已完全淡出的路径跳过无效计算，保留纸箱落地阴影和纹理过渡。DeskSurface 先量屏幕关闭时的溢光与夜间采样，再尝试跳过贡献严格为零的分支。检查 GPU 实测，避免增加分支反而变慢。
- Optic 和 Prism 使用两个具名 GrabPass。逐台相机抓帧核对实际拷贝及队列。仅当两者需要同一时刻的背景且交叠结果一致才试共享，否则保留。确认 Prism depth 的深度依赖，不能因灯强度很小就删。检查镜内左右眼、透明边缘和光斑投到玩家及活动物体。
- 核对镜子关闭和笔记本关闭时对应相机无绘制。检查 GeminiRGB 640×360 的重复画面、预览反馈、镜面递归和无用层。仅剔除确定不可见且无功能依赖的层。不要把主相机看不到等同于镜子或副相机看不到。

## 05　被子与椅毯

- Duvet.cs 已有休眠、约 15 Hz 姿态检查、活动时两台 96×128 深度相机最高约 25 Hz、60 Hz 固定步和最多三步追帧。分别统计每秒 Render、Step、各 pass 的 Blit、阴影更新次数与耗时。先消除静止时无效唤醒及重复写入。保持稳定步长和当前求解器，禁止直接减少迭代或切换实验求解器。
- OfficeChair 与 ThrowMotion 的 CRT 单独测。只在确认静止且无残余形变时尝试暂停，复动时检查双缓冲历史。回归玩家靠近、离开、第二人靠近、双手抓被、快速松手、铺开、碰撞、椅子旋转与急停。被子按钮只高亮手绘图案，不能再出现整块蓝色高亮。

## 验收、交付与回退

- 先读 Editor 下每个 Smoke 入口确认副作用、场景路径和退出方式。可用 Langley.Editor.AssemblySetup.Play、TestBall、TestMovingShadows。三个入口均属 AssemblySetup 类。Play 模式测试等脚本自行退出，不要提前 -quit。TestMovingShadows 会临时移动 TI84、修改相机掩码并写截图，只在隔离副本跑，核对输出路径。不要用会重配场景的 RetestPhysics 或 MovingShadows 代替测试。按改动补测 TestDesk、TestWindow、TestMarkers、TestChair、TestPhone、TestPrism、TestMirror、TestYoYo、TestDuvet、TestAcer，先确认旧测试适配现有总装。保留退出码、日志和断言，区分已有的 ClientSim IsNetworkingSupported 异常和新增错误。
- 必测画面为增高架上投影不漏到桌面、架下物品仍可见、纸箱不破面且落地、地毯无浮空、昼夜无闪白、镜中无单眼异常。保留同机位前后截图和差异说明。对现存单层深度图在上下投影重叠处的局限如实记录。交互另测轨迹球随底座、螺丝刀两级弹出任意顺序装回、三磁铁、线缆、窗台雨声、副屏加入历史、床碰撞和镜子按钮。
- 建议评审线为目标场景对应瓶颈耗时中位数改善至少 5% 或 0.3 ms，且超过基线重复测量波动。其他场景 p95 恶化超过 3% 且超出噪声就复测，确认回退则撤销该项。任何新增持续 GC、交互错误、同步错误或明显画面退化均不合入。维护性重构单列，不能报作帧率收益。未测 VR、多人、最终构建表现明确标为待验，不以模拟器代替。
- 每项交 .work/perf/任务号/ 下的 baseline.csv、after.csv、变更清单、独立补丁、截图、日志和 rollback.md。包含新增文件与 .meta，补丁相对于该轮开始时的文件，不能把原有未提交修改混入。回退先检查目标文件是否又被改动，再仅反向应用本项差异。汇总表列保留、撤销、待验证、原因和下一项，不要只给建议或贴代码片段。

~~~csv
任务,版本,场景,轮次,设备,分辨率,主线程p50_ms,主线程p95_ms,渲染线程p50_ms,渲染线程p95_ms,GPU_p50_ms,GPU_p95_ms,Udon_ms,Physics_ms,GC_B每帧,Batches,SetPass,三角数,动态深度_ms,镜面_ms,被子_ms,证据路径,结论
~~~

**首轮交付范围**　先交 00 的可重复工具与基线、01 的空闲热点清单、02 的投影对象分类，以及一项有证据且可独立回退的优化。若计时不可用，首轮改交测试补丁和待测清单。后续每轮按实测收益推进，最后叠加保留项重跑 A–F，避免把单项收益直接相加。
