# Galaxis VR Teleoperation

Galaxis VR Teleoperation 是面向 PICO 头显的机器人遥操作 Unity 客户端。应用在 VR 中采集头部、控制器、手部和运动追踪器数据，通过 Wi-Fi 或 USB ADB 反向端口转发连接 PC Service，并提供远程视觉、数据录制、诊断和安全停止能力。

当前版本使用统一的 Galaxis 浅色控制中心界面。项目中不再使用独立的旧式 Wi-Fi、录制、相机参数、PC 相机或扩展设备弹窗。

## 当前界面

界面是 720×405 的 16:9 世界空间面板，并使用 3 倍动态像素密度提升头显内文字清晰度。

### 顶部状态栏

- Galaxis VR Teleoperation 产品标识
- `WORK / CONNECTING / OFFLINE / EMERGENCY` 连接状态
- 当前连接方式：`WI-FI` 或 `USB · ADB`
- Reconnect、中文/EN、收起和退出操作

### 遥操作页面

- Wi-Fi IPv4 地址连接
- USB ADB 连接
- Head、Controllers、Hand Tracking、Send Data、Switch with A 开关
- `None / Body / Motion` 三种追踪模式
- Body 模式专用高精度开关
- 追踪器数量、状态和紧凑输入频率显示

### 视觉与录制页面

- 视频源切换和远程视觉监听
- PC 相机列表、分辨率、FPS 与码率选择
- 相机内参与外参保存
- 视频与追踪数据分别录制
- 录制参数、实时录制时长和错误提示

### 诊断页面

- 网络、控制、相机、录制和追踪状态
- 系统终端日志
- PICO 扩展追踪器数量、电量和充电状态
- 扩展追踪器透传模型开关
- PC Service 重连和应用退出

底部安全栏始终提供双控制器松手暂停提示和二次确认的 Emergency Stop。面板收起后保留可拖动、可点击的紧凑把手。

## 运行环境

- Unity `2022.3.16f1`
- Android Build Support
- Android SDK 29
- Android NDK `21.4.7075529`
- PICO Unity Integration SDK（仓库内本地 Package）
- 已安装 `adb`，并可在终端直接运行
- Galaxis PC Service 或兼容 TCP 服务监听 `63901` 端口

Unity 主场景：`Assets/Main.unity`

## 连接 PC Service

### Wi-Fi

1. 让头显和电脑处于可互通的局域网。
2. 在电脑上启动 PC Service，确认 TCP 63901 正在监听。
3. 打开头显中的 Galaxis 应用。
4. 点击 `Wi-Fi`，输入电脑 IPv4 地址并连接。
5. 状态变为绿色 `WORK` 后再开启 `Send Data`。

### USB ADB

USB 模式不使用 PICO 企业版 USB 网络共享。应用连接头显本机的 `127.0.0.1:63901`，ADB 将这个端口反向转发到电脑的 `63901`。

先完成以下准备：

1. 在 PICO 中开启 USB 调试。
2. 使用支持数据传输的 USB 线连接电脑。
3. 在头显中允许这台电脑的调试授权。
4. 启动 PC Service，并确认电脑正在监听 TCP 63901。

然后在任意目录执行下面这一行命令。它不依赖本仓库中的任何脚本或文件：

```bash
adb start-server && adb -s PA921AMGL1300038G wait-for-device && adb -s PA921AMGL1300038G get-state && (adb -s PA921AMGL1300038G reverse --remove tcp:63901 >/dev/null 2>&1 || true) && adb -s PA921AMGL1300038G reverse tcp:63901 tcp:63901 && adb -s PA921AMGL1300038G reverse --list
```

如果电脑只连接了一台已授权的 ADB 设备，可以使用：

```bash
adb start-server && adb wait-for-device && adb get-state && (adb reverse --remove tcp:63901 >/dev/null 2>&1 || true) && adb reverse tcp:63901 tcp:63901 && adb reverse --list
```

应用首次启动默认尝试 USB ADB，并会记住最后一次选择的连接方式。即使应用先启动，它也会持续重试 `127.0.0.1:63901`；执行上述命令并启动 PC Service 后即可自动恢复。如果之前切换到了 Wi-Fi，可点击一次 `USB · ADB` 将默认方式切回 USB。

成功时最后一条命令的输出必须包含：

```text
tcp:63901 tcp:63901
```

> ADB reverse 规则不会跨头显重启、ADB 重启或 USB 重新授权永久保存，因此这些情况发生后必须重新执行上面的一行命令。要做到完全自动且不再手动输入命令，只能配置系统级开机服务或其他启动自动化，这必然会依赖配置文件；项目本身无法让 Android 永久保存 ADB reverse 规则。

## USB 连接排查

检查设备必须显示为 `device`，不能是 `unauthorized` 或 `offline`：

```bash
adb devices -l
```

检查电脑服务端口：

```bash
ss -lnt | grep ':63901'
```

检查反向转发：

```bash
adb -s PA921AMGL1300038G reverse --list
```

如果连接了多台 Android 设备，必须始终使用 `-s PA921AMGL1300038G` 指定目标头显。ADB reverse 只处理 TCP 控制与位姿通道，不会自动转发 UDP 发现或动态视频端口。

## Body 与高精度模式

- `None`：关闭运动追踪器输出。
- `Body`：使用两枚已连接并校准的 PICO Motion Tracker 输出全身关节数据。
- `Motion`：输出独立运动追踪器数据。
- `Body Accuracy` 只在 Body 模式可用；开启后使用 PICO SDK 的 `BTM_FULL_BODY_HIGH`。

如果 Body 模式无法启用，先检查两枚追踪器是否连接、完成校准，以及当前 PICO Runtime 是否支持全身追踪。SDK 检查失败时应用会自动回到 None，防止界面显示已经启用但底层没有工作。

## 项目结构

```text
Galaxis-VR-Teleop/
├── Assets/
│   ├── Editor/Build/              # 一键构建与 UI 自动校验
│   ├── InteractionTools/          # PICO/XR 交互与手柄射线
│   ├── Plugins/Android/           # Android 原生接口
│   ├── Resources/                 # 主运行 Prefab、PICO 设置、远程相机
│   ├── Scripts/
│   │   ├── Camera/                # 相机采集与远程画面
│   │   ├── Conf/                  # 视频源配置
│   │   ├── ExtraDev/              # 扩展追踪器数据透传
│   │   ├── Network/               # TCP 协议、ADB/Wi-Fi 传输状态
│   │   └── UI/                    # Galaxis 界面和业务控制
│   ├── StreamingAssets/           # video_source.yml
│   └── Main.unity                 # 应用主场景
├── Packages/                      # Unity Package 配置
├── PICO Unity Integration SDK/    # 本地 PICO SDK Package
├── ProjectSettings/               # Unity 项目设置
├── LICENSE.txt
└── NOTICES.md
```

关键代码：

- `Assets/Scripts/UI/GalaxisTeleopUI.cs`：完整 VR UI、模态框、收起、安全停止和动态状态。
- `Assets/Scripts/UI/UIOperate.cs`：追踪、发送、连接方式和高精度控制。
- `Assets/Scripts/UI/UICameraCtrl.cs`：远程视觉、相机参数和录制。
- `Assets/Scripts/Network/TcpHandler.cs`：TCP 63901、自动重连和 Wi-Fi/USB 传输状态。
- `Assets/Editor/Build/GalaxisUIValidator.cs`：界面边界、文字、控件、收起行为和场景绑定校验。

## 构建

1. 使用 Unity `2022.3.16f1` 打开仓库根目录。
2. 打开 `Assets/Main.unity`。
3. 切换到 Android 平台。
4. 检查 PICO XR、包名、签名、Android SDK/NDK 设置。
5. 使用 Unity Build Settings 构建，或执行菜单 `Build > One-Click Package`。

构建产物不会提交到仓库。

## 数据与权限

- 位姿和控制通道：TCP 63901。
- 本地录制文件：写入头显应用可访问的存储目录。
- PICO VST 相机和部分企业接口需要对应设备能力与企业权限。
- 视频源配置：`Assets/StreamingAssets/video_source.yml`。

## 许可证

项目许可证见 `LICENSE.txt`，第三方组件与 PICO SDK 声明见 `NOTICES.md`。
