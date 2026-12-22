# 房间物品实录音频素材清单

存放房间内各交互物品的原始录音素材（共 17 个文件：16 个 `.mp4` 与 1 个 `.mkv`，均含 AAC 音轨），以及提取、裁切后的单声道 WAV 音效（见下方 `已裁切/` 清单，可按需试听后导入 `langley_vrc/`）。

## 一、原始录音素材（`.mp4` / `.mkv`）

| 文件名 | 时长 | 对应物品 | 交互用途（见 [交互计划.md](../交互计划.md)） |
| --- | ---: | --- | --- |
| `剪刀.mp4` | 32.0 s | 裁缝剪刀 | 扳机开合剪裁声 |
| `悠悠球.mp4` | 56.9 s | 合金溜溜球（Yo-Yo） | 甩手释放、空转与收球音效 |
| `数位板.mp4` | 31.2 s | Wacom Intuos S 数位板 | 手写笔触碰板面与绘画声 |
| `旋转色卡.mp4` | 52.2 s | 旋转色卡展示座 | 转动「咯嗒」声 |
| `机械硬盘.mp4` | 91.1 s | 地上主机（Dell Inspiron 3650） | 靠近主机可听到的机械硬盘循环运行声 |
| `游标卡尺盒子.mp4` | 38.2 s | 上海工具红铁盒 | 铁盒开合金属卡扣声 |
| `灯开关.mp4` | 27.5 s | 房间顶灯翘板开关 | 开灯 / 关灯「啪哒」声 |
| `百叶窗.mp4` | 39.6 s | 窗边百叶窗 | 抬起 / 放下帘片叠撞声 |
| `端子钳.mp4` | 37.2 s | SN-58B 棘轮端子钳 | 棘轮逐齿锁止声与压到底解锁回弹声 |
| `缝纫机工作.mp4` | 22.1 s | Brother HC3010 缝纫机 | 踩下脚踏板运转循环声 |
| `缝纫机开关.mp4` | 74.0 s | Brother HC3010 缝纫机 | 右侧电源开关与开机校准声音 |
| `螺丝刀.mp4` | 76.4 s | 46 合 1 精密螺丝刀铝盒 | 按压弹出内胆与塞回卡入声 |
| `计算器.mp4` | 24.5 s | TI-84 Plus CE 图形计算器 | 保护滑盖抽出 / 推回声 |
| `键盘.mp4` | 20.6 s | 机械键盘 / 轴体按键参考 | 按键敲击声 |
| `鼠标.mp4` | 15.6 s | 游戏鼠标（Razer DeathAdder V3） | 鼠标微动点击声 |
| `青轴.mkv` | 17.8 s | 摆件① 龙泡泡 clicker | 按压与触碰青轴「咔嗒」声 |
| `雨声.mp4` | 45 min 28 s | 窗外环境雨声 | 随开窗大小实时滤波与音量控制，关窗静音 |

---

## 二、已裁切音效（`已裁切/` · 80 个 WAV）

由可重复脚本 [extract_audio.py](../.work/audio-extract/extract_audio.py) 从原始 `.mp4` / `.mkv` 中提取（总时长 `89.13 s`，未压缩 PCM 共 `8.16 MB`）：
- **格式**：`48000 Hz`、单声道（常规录音采用 `0.5*L + 0.5*R` 均分下混避免双单声道 `+3 dB` 叠加削波；`雨声.mp4` 源为反相立体声，仅取左声道 `c0` 避免中频相位抵消）、16-bit PCM WAV（`pcm_s16le`）。
- **处理**：去直流偏移 + 温和低切（机械硬盘 `40 Hz`，青轴 `120 Hz`，其余 `60 Hz`）；未做破坏瞬态的频谱降噪；单次音效峰值归一化至 `-1.0 dBFS`，无缝循环峰值归一化至 `-3.0 dBFS`。
- **循环制作**：采用等功率交叉淡化；缝纫机两段循环按 2 ms 包络自相关锁定精确针距周期（高速 `104 ms` × 14 周期，低速 `90 ms` × 19 周期）并交叉淡化 1 个完整周期。

### Unity 导入建议（适配 20 MB VRChat 世界包预算）

- `Force To Mono`：**关闭**（源文件已为单声道）。
- `Compression Format`：**Vorbis**，`Quality` 建议 `50%–70%`（预计全部导入后仅约 `0.6–1.0 MB`）。
- `Load Type`：短单次音效选 **`Decompress On Load`**；循环音频（`*_Loop.wav`）选 **`Compressed In Memory`**。
- 仅导入实际挂接到交互上的变体，可进一步节省包体。

### 剪刀（4 个）
| 文件名 | 时长 | 类型 | 峰值 | 说明 |
| --- | ---: | :---: | ---: | --- |
| `Scissors_Snip_01.wav` | 0.26 s | 单次音效 | -1.0 dBFS | 干脆剪裁声 1 |
| `Scissors_Snip_02.wav` | 0.23 s | 单次音效 | -1.0 dBFS | 干脆剪裁声 2 |
| `Scissors_Snip_03.wav` | 0.33 s | 单次音效 | -1.0 dBFS | 干脆剪裁声 3 |
| `Scissors_Snip_04.wav` | 0.23 s | 单次音效 | -1.0 dBFS | 干脆剪裁声 4 |

### 悠悠球（3 个）
| 文件名 | 时长 | 类型 | 峰值 | 说明 |
| --- | ---: | :---: | ---: | --- |
| `YoYo_Throw.wav` | 1.49 s | 单次音效 | -1.0 dBFS | 甩手出球与放绳 |
| `YoYo_Spin_Loop.wav` | 2.20 s | 无缝循环 | -3.0 dBFS | 后段稳定轴承空转循环（`46.20–49.00 s`） |
| `YoYo_Stop.wav` | 1.30 s | 单次音效 | -1.0 dBFS | 轴承减速停转收尾 |

### 数位板（5 个）
| 文件名 | 时长 | 类型 | 峰值 | 说明 |
| --- | ---: | :---: | ---: | --- |
| `Tablet_Tap_01.wav` | 0.12 s | 单次音效 | -1.0 dBFS | 笔尖轻点板面 1 |
| `Tablet_Tap_02.wav` | 0.10 s | 单次音效 | -1.0 dBFS | 笔尖轻点板面 2 |
| `Tablet_Tap_03.wav` | 0.10 s | 单次音效 | -1.0 dBFS | 笔尖轻点板面 3 |
| `Tablet_Draw_Stroke_01.wav` | 1.75 s | 单次音效 | -1.0 dBFS | 单次轻滑书写摩擦 |
| `Tablet_Draw_Loop.wav` | 3.50 s | 无缝循环 | -3.0 dBFS | 连续绘画摩擦循环 |

### 旋转色卡（5 个）
| 文件名 | 时长 | 类型 | 峰值 | 说明 |
| --- | ---: | :---: | ---: | --- |
| `ColorSwatch_Spin_01.wav` | 1.14 s | 单次音效 | -1.0 dBFS | 中速转动 1 |
| `ColorSwatch_Spin_02.wav` | 1.22 s | 单次音效 | -1.0 dBFS | 中速转动 2 |
| `ColorSwatch_Spin_03.wav` | 2.31 s | 单次音效 | -1.0 dBFS | 较长转动 3 |
| `ColorSwatch_Click_01.wav` | 0.18 s | 单次音效 | -1.0 dBFS | 单格卡嗒声 1 |
| `ColorSwatch_Click_02.wav` | 0.22 s | 单次音效 | -1.0 dBFS | 单格卡嗒声 2 |

### 机械硬盘（2 个）
| 文件名 | 时长 | 类型 | 峰值 | 说明 |
| --- | ---: | :---: | ---: | --- |
| `HDD_Loop.wav` | 12.00 s | 无缝循环 | -3.0 dBFS | 底噪嗡鸣 + 寻道轻响循环 |
| `HDD_Idle_Loop.wav` | 6.00 s | 无缝循环 | -3.0 dBFS | 平稳主轴待机嗡鸣循环 |

### 游标卡尺盒子（5 个）
| 文件名 | 时长 | 类型 | 峰值 | 说明 |
| --- | ---: | :---: | ---: | --- |
| `CaliperBox_Open_01.wav` | 0.94 s | 单次音效 | -1.0 dBFS | 开盖金属弹扣 1（无削波） |
| `CaliperBox_Open_02.wav` | 0.39 s | 单次音效 | -1.0 dBFS | 快速清脆开盖 2 |
| `CaliperBox_Open_Soft.wav` | 0.87 s | 单次音效 | -1.0 dBFS | 轻柔开盖 |
| `CaliperBox_Close_01.wav` | 1.05 s | 单次音效 | -1.0 dBFS | 清脆合盖金属锁扣 1 |
| `CaliperBox_Close_02.wav` | 0.66 s | 单次音效 | -1.0 dBFS | 清脆合盖金属锁扣 2 |

### 灯开关（4 个）
| 文件名 | 时长 | 类型 | 峰值 | 说明 |
| --- | ---: | :---: | ---: | --- |
| `LightSwitch_On_01.wav` | 0.26 s | 单次音效 | -1.0 dBFS | 开灯 1 |
| `LightSwitch_On_02.wav` | 0.25 s | 单次音效 | -1.0 dBFS | 开灯 2 |
| `LightSwitch_Off_01.wav` | 0.26 s | 单次音效 | -1.0 dBFS | 关灯 1 |
| `LightSwitch_Off_02.wav` | 0.23 s | 单次音效 | -1.0 dBFS | 关灯 2 |

### 百叶窗（6 个）
| 文件名 | 时长 | 类型 | 峰值 | 说明 |
| --- | ---: | :---: | ---: | --- |
| `Blinds_Raise_01.wav` | 1.29 s | 单次音效 | -1.0 dBFS | 抬起帘片叠撞 1 |
| `Blinds_Raise_02.wav` | 1.25 s | 单次音效 | -1.0 dBFS | 抬起帘片叠撞 2 |
| `Blinds_Raise_03.wav` | 1.31 s | 单次音效 | -1.0 dBFS | 抬起帘片叠撞 3 |
| `Blinds_Lower_01.wav` | 1.79 s | 单次音效 | -1.0 dBFS | 放下帘片叠撞 1 |
| `Blinds_Lower_02.wav` | 1.30 s | 单次音效 | -1.0 dBFS | 放下帘片叠撞 2 |
| `Blinds_Lower_03.wav` | 1.02 s | 单次音效 | -1.0 dBFS | 放下帘片叠撞 3 |

### 端子钳（7 个）
| 文件名 | 时长 | 类型 | 峰值 | 说明 |
| --- | ---: | :---: | ---: | --- |
| `Crimper_Cycle_01.wav` | 2.10 s | 单次音效 | -1.0 dBFS | 完整棘轮压紧与解锁回弹 1 |
| `Crimper_Cycle_02.wav` | 1.11 s | 单次音效 | -1.0 dBFS | 快速完整压接循环 2 |
| `Crimper_Ratchet_01.wav` | 0.14 s | 单次音效 | -1.0 dBFS | 单齿棘轮锁止 1 |
| `Crimper_Ratchet_02.wav` | 0.14 s | 单次音效 | -1.0 dBFS | 单齿棘轮锁止 2 |
| `Crimper_Ratchet_03.wav` | 0.14 s | 单次音效 | -1.0 dBFS | 单齿棘轮锁止 3（清脆） |
| `Crimper_Release_01.wav` | 0.36 s | 单次音效 | -1.0 dBFS | 压到底解锁回弹 1 |
| `Crimper_Release_02.wav` | 0.24 s | 单次音效 | -1.0 dBFS | 压到底解锁回弹 2 |

### 缝纫机工作（3 个）
| 文件名 | 时长 | 类型 | 峰值 | 说明 |
| --- | ---: | :---: | ---: | --- |
| `SewingMachine_Run_Fast_Loop.wav` | 1.47 s | 无缝循环（针距对齐） | -3.0 dBFS | 高速运转针距对齐循环 |
| `SewingMachine_Run_Slow_Loop.wav` | 1.70 s | 无缝循环（针距对齐） | -3.0 dBFS | 低速运转针距对齐循环 |
| `SewingMachine_Stop.wav` | 0.75 s | 单次音效 | -1.0 dBFS | 松开踏板减速停机 |

### 缝纫机开关（5 个）
| 文件名 | 时长 | 类型 | 峰值 | 说明 |
| --- | ---: | :---: | ---: | --- |
| `SewingMachine_PowerOn_Full.wav` | 2.00 s | 单次音效 | -1.0 dBFS | 电源开关打开 + 校准全过程 |
| `SewingMachine_SwitchOn.wav` | 0.26 s | 单次音效 | -1.0 dBFS | 电源开关打开声 |
| `SewingMachine_Calibrate.wav` | 0.72 s | 单次音效 | -1.0 dBFS | 开机步进电机校准声 |
| `SewingMachine_SwitchOff.wav` | 0.28 s | 单次音效 | -1.0 dBFS | 电源开关关闭声 |
| `SewingMachine_Beep.wav` | 0.59 s | 单次音效 | -1.0 dBFS | 电子提示音 |

### 螺丝刀（10 个）
| 文件名 | 时长 | 类型 | 峰值 | 说明 |
| --- | ---: | :---: | ---: | --- |
| `Screwdriver_TrayPopOut_01.wav` | 0.34 s | 单次音效 | -1.0 dBFS | 外盒按压弹出内胆 1 |
| `Screwdriver_TrayPopOut_02.wav` | 0.42 s | 单次音效 | -1.0 dBFS | 外盒按压弹出内胆 2 |
| `Screwdriver_TrayPushIn_01.wav` | 0.42 s | 单次音效 | -1.0 dBFS | 内胆按回卡入外盒 1 |
| `Screwdriver_TrayPushIn_02.wav` | 0.42 s | 单次音效 | -1.0 dBFS | 内胆按回卡入外盒 2 |
| `Screwdriver_TraySlideOut.wav` | 0.94 s | 单次音效 | -1.0 dBFS | 内胆抽拉取出 |
| `Screwdriver_TraySlideIn.wav` | 0.93 s | 单次音效 | -1.0 dBFS | 内胆滑入归位 |
| `Screwdriver_HandlePopOut_01.wav` | 0.27 s | 单次音效 | -1.0 dBFS | 支架弹出螺丝刀手柄 1 |
| `Screwdriver_HandlePopOut_02.wav` | 0.27 s | 单次音效 | -1.0 dBFS | 支架弹出螺丝刀手柄 2 |
| `Screwdriver_HandlePushIn_01.wav` | 0.32 s | 单次音效 | -1.0 dBFS | 螺丝刀手柄插回卡入 1 |
| `Screwdriver_HandlePushIn_02.wav` | 0.27 s | 单次音效 | -1.0 dBFS | 螺丝刀手柄插回卡入 2 |

### 计算器（6 个）
| 文件名 | 时长 | 类型 | 峰值 | 说明 |
| --- | ---: | :---: | ---: | --- |
| `Calculator_SlideOff_01.wav` | 0.24 s | 单次音效 | -1.0 dBFS | 保护滑盖抽出 1 |
| `Calculator_SlideOff_02.wav` | 0.20 s | 单次音效 | -1.0 dBFS | 保护滑盖抽出 2 |
| `Calculator_SlideOff_03.wav` | 0.24 s | 单次音效 | -1.0 dBFS | 保护滑盖抽出 3 |
| `Calculator_SnapOn_01.wav` | 0.23 s | 单次音效 | -1.0 dBFS | 保护滑盖推回卡合 1 |
| `Calculator_SnapOn_02.wav` | 0.21 s | 单次音效 | -1.0 dBFS | 保护滑盖推回卡合 2 |
| `Calculator_SnapOn_03.wav` | 0.24 s | 单次音效 | -1.0 dBFS | 保护滑盖推回卡合 3 |

### 键盘（5 个）
| 文件名 | 时长 | 类型 | 峰值 | 说明 |
| --- | ---: | :---: | ---: | --- |
| `Keyboard_Tap_01.wav` | 0.17 s | 单次音效 | -1.0 dBFS | 单次按键敲击 1 |
| `Keyboard_Tap_02.wav` | 0.17 s | 单次音效 | -1.0 dBFS | 单次按键敲击 2 |
| `Keyboard_Tap_03.wav` | 0.23 s | 单次音效 | -1.0 dBFS | 单次按键敲击 3 |
| `Keyboard_Press.wav` | 0.12 s | 单次音效 | -1.0 dBFS | 按键按下 |
| `Keyboard_Release.wav` | 0.14 s | 单次音效 | -1.0 dBFS | 按键回弹释放 |

### 鼠标（4 个）
| 文件名 | 时长 | 类型 | 峰值 | 说明 |
| --- | ---: | :---: | ---: | --- |
| `Mouse_Click_01.wav` | 0.36 s | 单次音效 | -1.0 dBFS | 微动点击 1 |
| `Mouse_Click_02.wav` | 0.36 s | 单次音效 | -1.0 dBFS | 微动点击 2 |
| `Mouse_Click_03.wav` | 0.38 s | 单次音效 | -1.0 dBFS | 微动点击 3 |
| `Mouse_Click_04.wav` | 0.34 s | 单次音效 | -1.0 dBFS | 微动点击 4 |

### 青轴（5 个）
| 文件名 | 时长 | 类型 | 峰值 | 说明 |
| --- | ---: | :---: | ---: | --- |
| `BlueSwitch_Click_01.wav` | 0.23 s | 单次音效 | -1.0 dBFS | 青轴单次按压 1 |
| `BlueSwitch_Click_02.wav` | 0.28 s | 单次音效 | -1.0 dBFS | 青轴单次按压 2 |
| `BlueSwitch_Click_03.wav` | 0.28 s | 单次音效 | -1.0 dBFS | 青轴单次按压 3 |
| `BlueSwitch_Click_04.wav` | 0.27 s | 单次音效 | -1.0 dBFS | 青轴单次按压 4 |
| `BlueSwitch_Click_05.wav` | 0.24 s | 单次音效 | -1.0 dBFS | 青轴清脆短按 5 |

### 雨声（1 个）
| 文件名 | 时长 | 类型 | 峰值 | 说明 |
| --- | ---: | :---: | ---: | --- |
| `Rain_Loop.wav` | 20.00 s | 无缝循环 | -3.0 dBFS | 窗外持续夜雨循环（取左声道防反相，150–172 s） |
