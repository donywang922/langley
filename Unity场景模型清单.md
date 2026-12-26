# Unity 场景模型清单

当前场景见 [LangleyRoom_Unified.unity](langley_vrc/Assets/LangleyUnified/Scenes/LangleyRoom_Unified.unity)，目录见 [Unity 工程说明](langley_vrc/README.md)。以下数据保留旧场景的统计口径。

核对对象为已归档的 LangleyRoom.unity（存档时间 2026-12-24 06:12:01）。只读解析场景 YAML、Prefab 与模型导入结果，未修改场景。

## 口径与总量

- 以**当前场景实际组成**为准，不按文件夹里有多少资产来算。`Room Assembly` 已替换掉 `DeskDevices.fbx` 里的大部分原摆件；被替换的旧网格、隐藏占位面、碰撞体、灯光、相机、UI 不计入下表。
- 按“可单独处理的一个实物或一组随动模型”为一条。同型号重复件合并说明（4 只 Bambu 耗材箱、9 支 GN7100 马克笔）；线缆和插头逐项列出。**共 103 条：A 4、B 9、C 18、D 7、E 29、F 11、G 25。**
- 资源层：`Assets/Langley/Meshes` 的 **10 个 FBX 全部在用**；项目内 `Prism.prefab` 1 个；普通 MeshFilter 直接引用 113 个 `Assembly/*.asset` 拆分网格和 8 个其它项目内网格资产（另有 7 个 FBX 以 PrefabInstance 展开）。
- `Room Assembly` 子树有 83 个模型组（80 个直接子模型 + 3 个改挂到交互枢轴下的插头）；另有 9 个非建模辅助节点（`Loading`、`Dell accessories`、三个 `* surface` 停用副本、`Lens focus`、`Bed collision`、`PouchPendulumBob`、`MeterPendulumBob`）。

## A. 房间与固定构件（4）

| 编号 | 模型 | Unity 侧对应 | 备注 |
|---|---|---|---|
| A01 | 房间主体 | `Room.fbx`（24 个网格） | 四面墙 `WallBed/WallDesk/WallEntry/WallWindow`、`Ceiling`、`CarpetFloor`、`Baseboards`、`ClosetCasing/ClosetDoors`、`EntryCasing/EntryDoor`、`LampClips/LampMount/CeilingLamp`、`LightSwitch/SwitchRocker`、`WallOutlet`、`SmokeDetector`、`WindowApron/WindowBackdrop/WindowFrame/WindowGlass/WindowSill` 等。旧窗框/玻璃运行时由 A03 替代，旧 `EntryMat` 由 A04 替代。 |
| A02 | 百叶窗 | `Blinds.fbx` → `Blinds` | 1 个网格，含帘头、帘片、底梁、拉绳。 |
| A03 | 三联外开窗 | `WindowSurround.asset`、`WindowFixedPanes.asset`、`WindowLeaf.asset`、`WindowLeafGlass.asset` | `Window interactions/Casement` 下 4 个网格；存档时未激活，`WindowHandle.Start()` 启用并关闭 `Room.fbx` 的旧 `WindowFrame`/`WindowGlass`。 |
| A04 | 彩色几何纹门垫 | `Assembly/EntryStar.asset` → 场景对象 `EntryStar` | 替代 `Room.fbx` 的旧 `EntryMat`。 |

## B. 家具与大件软装（9）

| 编号 | 模型 | Unity 侧对应 | 备注 |
|---|---|---|---|
| B01 | TARVA 双人床组 | `Bed.fbx` → `BedFrame`、`BedSheet`、`Mattress`、`DuvetButton` | 前 3 个为外观；`DuvetButton` 网格保留但 MeshRenderer 已禁用。床单含布料模拟后的褶皱。 |
| B02 | 灰色格纹被子 | `DuvetGrid.asset` → 场景对象 `Grey Duvet` | Unity 动态生成的单个布面网格，不是 Blender 静态资产。 |
| B03 | 电脑桌（LAGKAPTEN / ADILS） | `ComputerDesk.fbx` → `ComputerDesk` | 桌板与桌腿。 |
| B04 | 显示器增高架 | `ComputerDesk.fbx` → `MonitorRiser` | 木纹板 + 三只白色 3D 打印支脚。 |
| B05 | 缝纫桌 | `SewingDesk.fbx` → `SewingDesk` | 松木台面 + 四条 OLOV 桌腿。 |
| B06 | HELMER 六抽柜 | `DrawerCabinet.fbx` → `DrawerCabinet` | 白色落地六抽柜。 |
| B07 | Vinsetto 人体工学办公椅 | `VinsettoSeat.asset`、`VinsettoBase.asset` | 椅身与底座分两个网格；`Vinsetto Office Chair/Swivel`。 |
| B08 | 兔子造型空调毯 | `BunnyThrow.asset` | 搭在办公椅上，与椅身分开。 |
| B09 | 红色条纹靠垫 | `Assembly/Cushion_0.asset` → 场景组 `Cushion` | 床上靠垫。 |

## C. 电脑桌与主机区设备（18）

| 编号 | 模型 | Unity 侧对应 | 备注 |
|---|---|---|---|
| C01 | 主显示器 ASUS TUF VG279Q3A | `DeskDevices.fbx` → `VG279Q3A`、`VG279Q3AScreen` | 屏幕单独网格。显示器上另有 YamaPlayer 视频界面，不算模型。 |
| C02 | 副显示器 Acer SA240Y | `DeskDevices.fbx` → `SA240Y`、`SA240YScreen` | 屏幕单独网格；场景根 `Acer SA240Y` 是其上的 PowerShell UI，不是显示器模型。 |
| C03 | 主机 ASUS ROG Strix G16CH | `DeskDevices.fbx` → `Strix` | 电脑桌上的塔式主机。 |
| C04 | 键盘 Razer Huntsman V3 Pro | `DeskDevices.fbx` → `Huntsman` | 带独立灯光/字符遮罩。 |
| C05 | 鼠标 Razer DeathAdder V3 | `Assembly/Mouse_0.asset` → 场景组 `Mouse` | 新 Assembly 版；`DeskDevices.fbx` 原 `DeathAdder` 已停用。 |
| C06 | 耳机 Logitech G432 | `Assembly/Headset_0.asset` → 场景组 `Headset` | 新 Assembly 版；原 `G432` 已停用。 |
| C07 | 手柄 GameSir G7 SE | `Assembly/Gamepad_0.asset`、`Gamepad_10.asset` → `Gamepad` | 本体 + 指示部件；原 `GameSir` 已停用。 |
| C08 | 数位板 Wacom Intuos S + 触控笔 | `DeskDevices.fbx` → `Intuos`、`P_Stylus` | 触控笔是独立子网格。 |
| C09 | 轨迹球 Kensington SlimBlade Pro | `DeskDevices.fbx` → `SlimBlade`、`P_Ball` | 球体是独立子网格。 |
| C10 | MIDI 键盘 Arturia MiniLab 3 | `DeskDevices.fbx` → `MiniLab`、`P_Key00–P_Key24`、`P_Pads` | 25 个琴键 + Pads 分件，属同一个实物。 |
| C11 | 樱花玻璃鼠标垫 | `Assembly/Mat_0.asset` → 场景组 `Mat` | 原 `Sakura` 已停用。 |
| C12 | 便携屏 | `Assembly/Portable_0.asset`、`Portable_1.asset`（折叠态）与 `Unfold_0.asset`、`Unfold_1.asset`（展开态） | 同一实物的两个状态；存档时 `Unfold` 未激活，Dell 配件交互时切换。 |
| C13 | 手机悬臂支架 | `PhoneStand.fbx` → `P_BoomClamp`、`P_BoomPivot`、`P_BoomLower`、`P_BoomUpper`、`P_BoomHead` | 5 个可动分件，挂在 `Room Geometry/PhoneStandRig`；夹爪复用 `DeskDevices.fbx/P_Boom` 对象但换成了 `P_BoomClamp` 网格。 |
| C14 | Dell KB216 键盘 | `Assembly/CompactKeys_0.asset` → 场景组 `CompactKeys` | 放在 Dell 主机上。 |
| C15 | ASUS JM3 鼠标 | `Assembly/TravelMouse_0.asset` → 场景组 `TravelMouse` | 放在 Dell 主机上。 |
| C16 | Dell Inspiron 3650 主机 | `Assembly/Dell_0.asset` → 场景组 `Dell` | 地上的主机。 |
| C17 | 笔记本 ASUS TUF Gaming F15 | `Assembly/Notebook_0.asset`、`Notebook_10.asset`、`Notebook_11.asset` → 场景组 `Notebook` | 屏幕/机身/屏面分件，可开合。 |
| C18 | 深度摄像头 Orbbec Gemini 335 | `Assembly/Gemini_0.asset` → 场景组 `Gemini` | 机身；插头见 G16–G17。 |

## D. VR 与电子仪器（7）

| 编号 | 模型 | Unity 侧对应 | 备注 |
|---|---|---|---|
| D01 | VR 头显 Meta Quest 3 | `Assembly/Quest_0.asset` → 场景组 `Quest` | — |
| D02 | SlimeVR 追踪器 | `Assembly/Tracker_0.asset`、`Tracker_10.asset` → 场景组 `Tracker` | 含灯珠分件。 |
| D03 | SlimeVR 追踪器盒 | `Assembly/TrackerBox_0.asset` → 场景组 `TrackerBox` | 包装盒。 |
| D04 | 四灯珠红外补光灯 | `Assembly/Infrared_0.asset`、`Infrared_10.asset` → 场景组 `Infrared` | — |
| D05 | 数字万用表 ALIENTEK DM40C | `Assembly/Meter_0/1/10/20.asset` → 场景组 `Meter` | Part0 表笔线、Part1 机身/屏、Part10 红表笔、Part20 黑表笔。 |
| D06 | 图形计算器 TI-84 Plus CE | `Assembly/TI84_0.asset`、`TI84_1.asset`、`TI84_10.asset` → 场景组 `TI84` | 含可抽滑盖。 |
| D07 | 无线路由器 Tenda | `Assembly/Router_0.asset` → 场景组 `Router` | 参考图片索引确认铭牌为 Tenda AXE5700（Nova MX21 Pro）；建模源文件名为 `路由器_Tenda RX27 Pro.blend`。 |

## E. 缝纫区、工具、量具、耗材与包装（29）

| 编号 | 模型 | Unity 侧对应 | 备注 |
|---|---|---|---|
| E01 | Brother HC3010 缝纫机 | `Assembly/Brother_0/1/11/21/31.asset` → 场景组 `Brother` | 机身、LCD、可动件等分 5 个网格。 |
| E02 | Brother Model T 缝纫机踏板 | `Assembly/Pedal_0.asset`、`Pedal_10.asset` → 场景组 `Pedal` | — |
| E03 | 裁缝剪刀 | `Assembly/Scissors_0.asset`、`Scissors_10.asset` → 场景组 `Scissors` | 两片刃可动。 |
| E04 | 陶瓷尖反作用镊子 | `Assembly/Tweezers_0.asset`、`Tweezers_10.asset` → 场景组 `Tweezers` | — |
| E05 | Empire E250 组合角尺（角尺头） | `Assembly/Square_0.asset` → 场景组 `Square` | — |
| E06 | 钢直尺（角尺滑动部） | `Assembly/Square_10.asset` → 场景组 `Rule` | 由组合角尺分出，独立拾取。 |
| E07 | 上海工具游标卡尺铁盒 | `Assembly/Case_0.asset`、`Case_10.asset` → 场景组 `Case` | 可开合，盖合时遮住卡尺。 |
| E08 | 上工原点-150 数显卡尺 | `Assembly/Caliper_0.asset`、`Caliper_10.asset` → 场景组 `Caliper` | 场景中默认未激活，铁盒打开后显示；含滑尺分件。 |
| E09 | 镂空线篮（下） | `Assembly/Basket1_0.asset` → 场景组 `Basket1` | — |
| E10 | 镂空线篮（上） | `Assembly/Basket2_0.asset` → 场景组 `Basket2` | 叠在 Basket1 上。 |
| E11 | 45 孔梭芯收纳盒 | `Assembly/Bobbin_0.asset`、`Bobbin_1.asset` → 场景组 `Bobbin` | 放在线篮顶部。 |
| E12 | 珠针盘 | `Assembly/Pins_0.asset`、`Pins_10.asset` → 场景组 `Pins` | — |
| E13 | 宜家灰色线盒（含线轴） | `Assembly/Ikea_0.asset`、`Ikea_1.asset` → 场景组 `Ikea` | 盒体 + 线轴。 |
| E14 | 旋转色卡展示座 | `Assembly/Swatch_0.asset`、`Swatch_10.asset` → 场景组 `Swatch` | — |
| E15 | 焊接第三只手放大镜 NEIKO 01902 | `Assembly/Lens_0.asset`、`Lens_1.asset` → 场景组 `Lens` | 镜片与镜架分件。 |
| E16 | 46 合 1 螺丝刀外壳 | `Assembly/Sleeve_0.asset` → 场景组 `Sleeve` | 弹出支架的外壳。 |
| E17 | 46 合 1 螺丝刀支架 | `Assembly/Tray_0.asset` → 场景组 `Tray` | — |
| E18 | 46 合 1 螺丝刀本体 | `Assembly/Driver_0.asset` → 场景组 `Driver` | — |
| E19 | 米白棉布束口袋 | `Assembly/Pouch_0.asset` → 场景组 `Pouch` | — |
| E20 | 端子钳 SN-58B | `Assembly/Crimper_0.asset`、`Crimper_10.asset` → 场景组 `Crimper` | — |
| E21 | 黑灰多功能剥线钳 | `Assembly/Stripper_0.asset`、`Stripper_10.asset` → 场景组 `Stripper` | — |
| E22 | 裁缝人台 | `Assembly/Mannequin_0.asset` → 场景组 `Mannequin` | 源 `人台_重建.blend`。 |
| E23 | 广纳 GN.7100-36 马克笔盒 | `DeskDevices.fbx` → `P_MarkerBox` | 留在原台面位置的静态笔盒。 |
| E24 | 广纳 GN.7100 丙烯马克笔（9 色） | `GN7100.fbx` → `Barrel` + `Cap`；场景根 `GN7100 Markers` | 颜色：Coral、Orange、Gold、Green、Cyan、Blue、Violet、Black、White。每支含 Barrel/Cap 两个网格及 QvPen 交互部件；按 1 个模型条目计。 |
| E25 | Brother HC3010 说明书（英文） | `Assembly/English_0.asset` → 场景组 `English` | — |
| E26 | Brother HC3010 说明书（法文） | `Assembly/French_0.asset` → 场景组 `French` | — |
| E27 | Bambu Lab 3D 打印耗材纸箱 ×4 | `Assembly/Refill0_0.asset`、`Refill1_0.asset`、`Refill2_0.asset`、`Refill3_0.asset` → 场景组 `Refill0–3` | 4 只同款纸箱，按 1 个模型条目计。 |
| E28 | Arturia MiniLab 3 Mint 包装盒 | `Assembly/NotebookBox_0.asset` → 场景组 `NotebookBox` | 垫在 ASUS TUF F15 笔记本下方的空纸盒；“NotebookBox”是场景内部名。 |
| E29 | 衣柜旁大纸箱 | `Assembly/Corner_0.asset` → 场景组 `Corner` | 50×40×30 cm 角落纸箱；“Corner”是场景内部名。 |

## F. 小摆件、玩具与磁铁（11）

| 编号 | 模型 | Unity 侧对应 | 备注 |
|---|---|---|---|
| F01 | 龙泡泡 clicker | `Assembly/Dragon_0.asset`、`Dragon_10.asset` → 场景组 `Dragon` | — |
| F02 | 星见雅·吃瓜 摆件 | `Assembly/Melon_0.asset`、`Melon_10.asset` → 场景组 `Melon` | 源 `星见雅.blend`。 |
| F03 | 酒狐 摆件 | 场景组 `Fox/Part0`，网格复用 `DeskDevices.fbx` 的 `P_WineFox` 网格 | 源为本地 `vrc-wine-fox` 的 `酒狐合并.fbx`；原 `P_WineFox` 已停用。 |
| F04 | 紫色晶洞 A | `Assembly/RockA_0.asset` → 场景组 `RockA` | — |
| F05 | 紫色晶洞 B | `Assembly/RockB_0.asset` → 场景组 `RockB` | — |
| F06 | 白色海螺 | `Assembly/Shell_0.asset` → 场景组 `Shell` | — |
| F07 | 合金溜溜球 LeShare X3 | `YoYo.fbx` → `YoYo`；场景根 `LeShare X3/X3` | 另有 `String` 为 LineRenderer 绳，不是网格。 |
| F08 | 圆形磁铁 | `Assembly/Round_0.asset` → 场景组 `Round` | — |
| F09 | 异形磁铁 | `Assembly/Odd_0.asset` → 场景组 `Odd` | — |
| F10 | 方形磁铁 | `Assembly/SquareMag_0.asset` → 场景组 `SquareMag` | — |
| F11 | 合色棱镜 | `Prism.prefab` → `Glass`、`Prism`、`Caustics` | 两个 Built-in Cube 网格 + 着色器；场景根另有 `Prism depth` 光源。 |

## G. 线缆与插头（25）

线缆全部来自 `Assembly/Cable_*_0.asset`（场景组 `Room Assembly/Cable_*`）；插头为 `Assembly/*Plug_0.asset`。

| 编号 | Unity 场景对象 | 用途 |
|---|---|---|
| G01 | `Cable_CompactKeys` | Dell KB216 键盘线 |
| G02 | `Cable_DeathAdder` | Razer DeathAdder V3 鼠标线 |
| G03 | `Cable_G432` | Logitech G432 耳机线 |
| G04 | `Cable_Gemini` | Orbbec Gemini 335 摄像头线 |
| G05 | `Cable_Pedal` | 缝纫机踏板线 |
| G06 | `Cable_TravelMouse` | ASUS JM3 鼠标线 |
| G07 | `Cable_dell主机电源` | Dell 主机电源线 |
| G08 | `Cable_主屏` | 主显示器 VG279Q3A 线 |
| G09 | `Cable_副屏` | 副显示器 SA240Y 线 |
| G10 | `Cable_手柄` | GameSir G7 SE 手柄线 |
| G11 | `Cable_红外灯` | 红外补光灯线 |
| G12 | `Cable_缝纫机电源` | 缝纫机电源线 |
| G13 | `Cable_路由器电源` | 路由器电源线 |
| G14 | `Cable_路由器网线` | 路由器网线 |
| G15 | `Cable_键盘` | Razer Huntsman V3 Pro 键盘线 |
| G16 | `CameraPlug` → `Gemini/CameraPlug` | Gemini 线相机端插头 |
| G17 | `LaptopPlug` → `Room Assembly/LaptopPlug` | Gemini 线笔记本端插头 |
| G18 | `DellPlug` → `Room Assembly/DellPlug` | Dell 主机电源插头 |
| G19 | `PadPlug` → `Gamepad/PadPlug` | 手柄线插头（手柄端） |
| G20 | `PCPlug` → `Room Assembly/PCPlug` | 手柄线第二插头（源名“手柄·手柄端.001”） |
| G21 | `MachinePlug` → `Room Assembly/MachinePlug` | 缝纫机电源·主机端插头 |
| G22 | `WallPlug` → `Room Assembly/WallPlug` | 缝纫机电源·墙端插头 |
| G23 | `PedalPlug` → `Room Assembly/PedalPlug` | 缝纫机踏板插头 |
| G24 | `RouterPlug` → `Room Assembly/RouterPlug` | 路由器电源插头 |
| G25 | `KeyPlug` → `Desk Interaction/Huntsman Pivot/KeyPlug` | Razer Huntsman 键盘插头 |

## 不计入上表的附属物

- **第三方/系统 Prefab**：`YamaPlayer.prefab`（Yamadev YamaStream 视频播放器 UI，挂在 `Desk Interaction/VG279Q3A/YamaPlayer`）；QvPen 的 `qv_eraser.fbx` 指针网格（9 支笔内各 1 个）。这些不是房间建模对象。
- **运行时着色器平面**：`Bed wall mirror` 的 `Mirror button`、`Reflection`、`Ripple`；`Grey Duvet/Duvet ink`；`Grey Duvet/DuvetAbove`、`DuvetBelow` 相机；`Bed collision/Bed ink`；`Desk Interaction` 下各 `Desk contact`、`Optical sensor`、`Carpet contact`；`Loading`、`Lens focus`。都是 Built-in Quad 或辅助相机，不是独立模型资产。
- **被替换但仍留在序列化场景里的旧网格**：`Room.fbx` 的旧窗框/玻璃/旧门垫；`Bed.fbx/DuvetButton`；`DeskDevices.fbx` 中原 `DeathAdder/G432/GameSir/Sakura/P_WineFox` 及大部分 `P_*` 旧摆件；三个停用的 `ComputerDesk/SewingDesk/MonitorRiser surface` 副本。实际外观以上表为准。
- **纯交互/物理节点**：`Phone grip`、`Vinsetto Headrest`、`PouchPendulumBob`、`MeterPendulumBob`、`Dell accessories`、灯光/光照探针/反射探针、录音 `AudioSource` 等。
