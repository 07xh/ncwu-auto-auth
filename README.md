<div align="center">

# NCWU 校园网自动认证

**面向 Windows 的校园有线网与指定校园 Wi-Fi 轻量级检测、自动保活与移动热点辅助工具**

<p>
  <a href="https://github.com/07xh/ncwu-auto-auth/actions/workflows/ci.yml">
    <img src="https://github.com/07xh/ncwu-auto-auth/actions/workflows/ci.yml/badge.svg" alt="Windows regressions" />
  </a>
  <img src="https://img.shields.io/badge/Platform-Windows-0078D6?logo=windows&logoColor=white" alt="Windows" />
  <img src="https://img.shields.io/badge/.NET%20Framework-4.x%20(C%23)-512BD4?logo=dotnet&logoColor=white" alt=".NET Framework 4.x" />
</p>

<p>
  <a href="#项目简介">项目简介</a> ·
  <a href="#核心功能">核心功能</a> ·
  <a href="#技术架构与目录结构">技术架构</a> ·
  <a href="#快速开始">快速开始</a> ·
  <a href="#无线网络与移动热点">无线与热点</a> ·
  <a href="#安全边界与已知限制">安全边界与限制</a>
</p>

</div>

---

## 项目简介

**NCWU 校园网自动认证** 是一个由个人维护的非官方 Windows 桌面工具，用于检测并自动认证校园**有线网**以及使用同类门户的指定校园 Wi-Fi（默认仅匹配 SSID `Ncwu`）。

工具基于 Windows 系统自带的 .NET Framework 4.x 编译运行，无需额外第三方运行时；仅用于本人有权使用的校园网账号，**不会修改 Windows 路由、DNS、代理或 TUN 网络配置**。

---

## 核心功能

客户端采用可缩放的三页式图形界面，默认不开启自动保活、定时连接或开机自启：

- **网络概览**：选择物理网卡、实时查看门户认证与外网连通状态、一键打开浏览器认证页、手动立即认证以及查看脱敏运行日志。
- **自动化**：按需管理自动保活、检查间隔（未配置时默认 5 分钟）、定时连接、开机自启与 Windows 移动热点联动（支持最小化到系统托盘）。
- **认证设置**：配置门户地址、AC 控制器 IP、账号、运营商后缀与密码；提供独立的「允许 HTTP 明文提交密码」风险确认开关。
- **严格表单白名单**：自动认证前校验当前学校门户、物理网卡、运营商和实际登录表单结构；遇到验证码、未知字段、重复控件、额外授权或 `textarea` 时自动停止并提示转由浏览器人工完成。
- **单实例与资源保护**：内建单实例守护、脱敏异常日志、1 MiB 门户响应上限、网络探测总超时取消以及基于 Windows Job Object / `taskkill /T` 的子进程树清理机制。

---

## 断网恢复与启动

- 启用保活后，启动时立即检查，网络尚未就绪时在最初 45 秒内安排短间隔复查。网络变化或唤醒时等待 2 秒再重新枚举网卡。未启用保活时不因网络变化自动登录。
- 提交前的临时网络错误按 5、15、45 秒退避，之后至少间隔 5 分钟，启用保活时由独立计时器复查。已经发起提交但结果不确定时暂停重复提交。遇到额外验证请使用浏览器。
- 定时连接在程序运行期间最多回看 5 分钟，只补最近一个时刻。网络未就绪或提交前暂时失败时保留补执行机会。已联网、已发起提交或需要人工处理时结束本次调度，不保证认证成功。定时请求发出前先保存待确认标记，写入失败则不提交。异常退出后保留该标记，等待在线确认或用户手动认证。
- 新建的启动快捷方式带 `--tray`。旧版用户可关闭再打开“随 Windows 启动”刷新快捷方式。手动启动仍显示主窗口。关闭保活后，隐藏到托盘时不因普通网络变化发起状态探测，定时连接独立运行。
- 运行日志超过 512 KiB 时保留上一份。热点联动关闭时不启动热点脚本。

## 托盘、设置与运行诊断

- 检查间隔使用秒，范围 30–86400。密码输入框不回填，留空保留原值。删除密码需单独确认。
- 托盘的“自动选择网卡”可选已保存有线优先或无线优先。主窗口手动选择优先于自动策略，网卡消失时等待重新选择。无线优先只按网卡类型排序，仍须符合校园 SSID 条件。
- 托盘右键可以检测连接、暂停自动连接 30 分钟、提前恢复、查看资源用量或打开本次运行的状态通知。暂停不影响手动操作。悬停查看网络状态和倒计时。
- 热点请求在检查过程中合并，同一网卡成功开启后避免反复开启。需要再次开启时重新勾选热点联动。网络变化后重新核验。
- 运行构建脚本并带上 `-Test` 后，可执行 `.\\.build\\IdleRegression.exe 86400` 进行约一天的隔离托盘采样。程序使用空配置，输出工作集、私有内存、线程、句柄及累计 CPU 时间。该测试不模拟实际登录和热点负载。

## 技术架构与目录结构

```mermaid
flowchart TD
    UI["MainForm.cs\n(三页界面 / 托盘 / 保活定时器)"] --> CFG["Config.cs\n(256 KiB 限长 / 结构校验 / DPAPI / 原子保存)"]
    UI --> PC["PortalClient.cs\n(网卡检测 / 5s 重定向探测 / 表单白名单 / 10s 连通性探测)"]
    UI --> HS["hotspot.ps1\n(Windows 移动热点只读状态与受控开启)"]
    PC -->|"仅 HTTP 200 门户标记 + 匹配白名单"| Portal["校园网认证门户"]
    PC -->|"验证码 / 未知表单"| Browser["系统默认浏览器人工认证"]
```

```text
ncwu-auto-auth/
├── .github/workflows/
│   └── ci.yml                  # Windows 环境下编译与模拟回归 CI
├── scripts/
│   └── build.ps1               # .NET Framework 4.x 编译与测试入口脚本
├── src/
│   ├── Program.cs              # 程序入口、单实例控制与脱敏异常日志
│   ├── Config.cs               # 配置文件限长校验、DPAPI 凭据加密与原子写入
│   ├── PortalClient.cs         # 物理网卡识别、门户重定向探测、表单白名单与外网检测
│   ├── MainForm.cs             # WinForms 界面、配置与网卡列表
│   ├── Services.cs             # 网卡刷新、运行诊断、调度记录和配置事务
│   ├── Recovery.cs             # 网络事件、唤醒恢复、退避策略和定时补执行
│   ├── Connection.cs           # 保活与定时连接
│   └── WindowsIntegration.cs   # 快捷方式与热点联动
├── tests/                      # 12 组离线模拟回归测试（不连接真实校园网）
│   ├── AdapterRegression.cs
│   ├── AutoRegression.cs
│   ├── EdgeRegression.cs
│   ├── FollowupRegression.cs
│   ├── NetworkStateRegression.cs
│   ├── PipeRegression.cs
│   ├── PortalRegression.cs
│   ├── IdleRegression.cs
│   ├── RecoveryRegression.cs
│   ├── StabilityRegression.cs
│   ├── TimerRegression.cs
│   └── WirelessRegression.cs
├── hotspot.ps1                 # Windows 自带移动热点查询与开启脚本
└── config.example.json         # 空白配置模板
```

---

## 快速开始

### 1. 编译与运行回归测试

在 Windows PowerShell 中执行（使用系统内置 .NET Framework 4.x 编译器）：

```powershell
# 仅编译客户端
powershell -NoProfile -File .\scripts\build.ps1

# 编译并运行全部离线模拟回归测试（不连接校园网）
powershell -NoProfile -File .\scripts\build.ps1 -Test
```

### 2. 初始化配置

1. 将仓库根目录的 [config.example.json](config.example.json) 复制为程序同目录下的 `config.json`。
2. 启动客户端，选择连接校园网的**物理网卡**，填写本人账号、密码、运营商和门户参数并点击「保存」。
   - 控制器地址（`acIp`）请取自本人设备正常打开学校认证页 URL 中的 `wlanacip` 字段，切勿复用他人配置。
3. 先点击「测试连接」确认当前状态。
4. 确认无误后可点击「立即认证」手动认证，或按需勾选「自动保活」（可最小化至托盘；关闭窗口会退出程序并取消进行中的网络与子进程操作）。遇到验证码、条款确认或其他未知验证时，请点击「打开认证页」在浏览器中完成。

---

## 无线网络与移动热点

### 校园 Wi-Fi 认证

- 请先在 Windows 系统中自行连接并确认校园 Wi-Fi，再在本工具中选择对应 WLAN 网卡。
- 默认仅对 SSID **精确匹配 `Ncwu`** 的无线网络执行自动认证，且仍要求实际门户跳转、网卡 IP、MAC 与控制器地址全部匹配；工具不会自动连网、切网或向其他 SSID 提交账号。
- 若无线控制器地址与有线不同，可在本机 `config.json` 中设置 `wireless.acIp`。

### Windows 移动热点联动

- 勾选「自动开启热点」后，工具仅在指定物理网卡认证状态为 `online`（HTTP 200 认证标记 + 该网卡公网探测通过）时尝试开启共享；`internet_only`、`limited`、`offline`、`unknown` 状态均拒绝开启，执行前会再次核验状态。
- 调用 Windows 自带移动热点能力：已开启时不重启，未收到系统确认时不报成功，不修改热点名称或密码，也不关闭已有热点。
- 当指定校园网卡到门户和公网均不通时，即便热点已开启，工具仅报告状态，不会盲目重复认证。
- 命令行辅助脚本用法：
  ```powershell
  # 只读检查热点状态
  .\hotspot.ps1 -Action status -InterfaceIndex <网卡编号>

  # 仅在明确需要且允许共享时尝试开启
  .\hotspot.ps1 -Action on -InterfaceIndex <网卡编号>
  ```

---

## 安全边界与已知限制

### 凭据与传输安全

- **本地加密**：密码通过 Windows DPAPI 保存在本机；程序不再读取旧版配置中的明文 `password` 字段，并在重新保存配置时自动清除该字段。
- **HTTP 明文传输风险**：当前适配器沿用旧版 HTTP GET 查询参数格式，尚未验证门户是否支持 POST 或 HTTPS。**DPAPI 仅保护本地存储，不保护网络传输**，密码仍可能被同网段观察者或门户日志获取。界面默认关闭「允许 HTTP 明文提交密码」，须用户明确勾选并保存后才会自动提交；在不可信网络中请保持关闭并使用浏览器认证。
- **配置容错保护**：`config.json` 限制最大 256 KiB，严格校验配置节、字段类型、范围与定时数组；超限、编码错误或结构非法时会禁用自动认证与保存，**绝不用默认配置覆盖原文件**。真实配置、日志、备份与构建产物不入库。

### 运行时边界与已验证范围

- **状态与超时约束**：状态判定仅接受 HTTP 200 门户标记；门户响应体上限 1 MiB；网络探测总超时 10 秒，重定向探测总期限 5 秒；子进程 stdout/stderr 各自限长 64 Ki 字符；认证被拒绝或结果不明时暂停重复提交。门户明确接受后，按 1.2、2、4、6、8 秒间隔复查（另计探测耗时），首次在线后隔 1.5 秒再确认，连续两轮通过才报告成功。公网探测通过原有两个 HTTPS 服务查询 example.com，至少一个返回 HTTP 200。若最后连续两轮仍被重定向，保活模式下等待 30 秒，在同一网卡再次确认重定向后最多补认证一次。
- **实测范围说明**：旧版本曾在 Windows 校园有线环境完成实测；近期关于认证门槛、取消机制和热点保护的改动已通过 Windows CI 编译与 12 组模拟回归测试，但**尚未重新连接真实校园网做端到端验收**。无线端到端认证、其他校区、其他运营商及其他门户版本均未验证；更换网卡后必须重新测试，切勿将模板中的 `auto` 当作有线授权。
- **注销功能未纳入**：本地测试未证明注销流程可靠，亦不代表学校不提供注销，请以学校官方网页登录界面为准。
