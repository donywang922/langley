# Langley Unity 工程

打开 [LangleyRoom_Unified.unity](Assets/LangleyUnified/Scenes/LangleyRoom_Unified.unity)。Unity 版本见 [ProjectVersion.txt](ProjectSettings/ProjectVersion.txt)。

| 目录 | 内容 |
| --- | --- |
| [Scenes](Assets/LangleyUnified/Scenes) | 场景、同名的 Unity 烘焙数据目录，以及 Lighting 下的日夜光照设置和夜间贴图 |
| [Items](Assets/LangleyUnified/Items) | 按物品编号 00–46 整理的预制体和专用资源 |
| [Shared](Assets/LangleyUnified/Shared) | 线缆、物理材质、共用脚本、Shader、贴图和多物品共用的模型 |
| [Editor](Assets/LangleyUnified/Editor) | 物品模型导入器、昼夜光照烘焙工具和交互测试 |

## 修改一件物品

先找对应编号。预制体放在物品目录顶层。以 [端子钳](Assets/LangleyUnified/Items/27_Crimper) 为例，Art 里有模型、材质和贴图，Animations 里有控制器和动画，Audio 里有声音，Physics 里有碰撞网格。其他物品按需增加 Scripts 和 Rendering，分别放 UdonSharp 脚本与程序资产、专用 Shader 与渲染纹理。

- 保持同一物品的 FBX 和配套材质在同一目录。[物品导入器](Assets/LangleyUnified/Editor/LangleyUnifiedImporter.cs) 在导入时将临时 UV2 和 UV3 合并成四分量 UV3，依次存储粗糙度、金属度、细节遮罩和自发光遮罩。
- [RoomModels](Assets/LangleyUnified/Shared/RoomModels) 保留百叶窗的网格和仍被昼夜材质引用的 JoineryAtlas 贴图。百叶窗关闭 FBX 材质导入，直接使用预制体上的升降和昼夜材质。手机架的新网格和材质在 [18_PhoneStand](Assets/LangleyUnified/Items/18_PhoneStand/Art)。
- 主屏交互层使用[独立屏幕网格](Assets/LangleyUnified/Items/08_ASUS_Monitor/Art/VG279Q3AScreen.asset)。[万用表](Assets/LangleyUnified/Items/25_Multimeter) 的 LCD 仍挂在 Part1 上，表笔由 Part10、Part20 驱动。m03.fbx 的材质重映射在同名 .meta 中。导入器为两根活动线保留悬垂包围盒。
- [四根软线](Assets/LangleyUnified/Shared/Cables) 共享 CableVerlet 求解材质和 State.renderTexture。按手柄、鼠标、红表笔、黑表笔的顺序排列。每根 24 个节点，前四行存位置，后四行存历史状态。Rest.asset 是四条静置曲线，每条 256 点。更换线网格时同步更新静置曲线、长度和插头坐标。编织线按顶点色 R 取参数，鼠标反向。表笔线用 UV0.x。
- 两端各留约 12–16 mm 沿接口方向出线，下一段在常规求解时限制到 60° 以内。手柄和鼠标的桌板碰撞范围见 [CordGeometry.cginc](Assets/LangleyUnified/Shared/Cables/CordGeometry.cginc)，按桌板世界坐标向外留 2.4 mm。移动桌子后需要同步更新。
- 万用表红黑表笔各有独立的 SpringJoint、位置和朝向约束。Part0 提供表身坐标系，RedLine 与 BlackLine 分别挂在 Part10 与 Part20 下，绘制时直接取笔尾位置，补偿模拟纹理的更新延迟。
- 统一材质勾选 Receive contact shadows 后，向上表面会通过场景深度叠加近距离接触阴影。需要保留场景里的 Prism depth 辅助光。远处仍使用顶灯的原生阴影。
- 细节法线仅在材质启用 _USE_DETAIL 且遮罩有效时显示。使用 MaskMap 时读蓝通道，否则读 UV3.z。
- 移动已导入的文件时使用 Unity 的 Project 窗口，或同步移动对应的 .meta。调整目录后也要检查编辑器脚本中的路径和 Shader 的 include。
- AVProVideo、UdonSharp 和 SerializedUdonPrograms 保持在 Assets 下原有位置。

## 验证

[交互测试](Assets/LangleyUnified/Editor/LangleyUnifiedSmoke.cs) 的批处理入口为 `Langley.Unified.Editor.LangleyUnifiedSmoke.RunPlaySmoke`。测试会进入 Play 模式并自行退出，启动时使用 `-batchmode`，省略 `-quit`。

需要更新昼夜光照时使用 **Langley → Unified → Bake Day and Night Lighting**。该操作会保存场景和烘焙结果。

