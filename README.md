# Antigravity Windows Computer Use

中文 | [English](README_EN.md)

开箱即用、零环境依赖的 **Antigravity 原生 Windows 桌面 Computer Use 插件**。

基于 [DeepSeek Harness `cua-mcp`](https://github.com/deepseek-ai/deepseek-harness) 的 Windows UI Automation 桌面操控能力，封装为标准的 Antigravity 插件包（MCP 服务 + 原生防遮挡悬浮光框 HUD + 技能说明 + 常驻主动调用规范），让任何 Windows 10/11 (x64) 主机无需安装 Node.js、Python 或 .NET SDK，解压即可在 Antigravity 中直接观察与操作本地桌面应用。

---

## 核心特性

- **真正解压即用（零依赖）**：Release 便携包内嵌独立精简的 Node.js 24 运行时、预编译签名的 Windows UIA 引擎（`dsh-cua-windows.exe`）与原生 C# HUD 程序，目标电脑无需提前配置任何开发环境。
- **全相对路径与原生插件隔离**：采用 Antigravity 插件规范（`${PLUGIN_ROOT}` / `${PLUGIN_DATA}` + 相对路径命令），不污染全局配置，可在 Antigravity 的 **Customizations / Plugins** 页面一键开关或彻底卸载。
- **自动防遮挡悬浮光框 HUD**：通过 `hooks.json` 在每次桌面操作期间自动点亮全屏四边蓝色脉冲光框与顶部实时步骤胶囊，提示暂勿操作键鼠；使用 Windows `WDA_EXCLUDEFROMCAPTURE` 属性，**对截图与视觉识别完全透明无遮挡**，操作结束自动关闭。
- **全局主动感知与安全边界**：内置 `skills/computer-use/SKILL.md` 与 `rules/AGENTS.md`，使 Antigravity 在需要查看/操控 Office、资源管理器、系统设置、IDE、已登录本地浏览器或本地桌面客户端时主动调用；遇到登录认证、验证码、系统 UAC、支付等敏感场景自动暂停交还用户。

---

## 快速安装（Windows 10 / 11 x64）

### 方式一：下载 Release 便携包（推荐，零依赖）

1. 前往 [Releases](https://github.com/dayi233/antigravity-computer-use/releases) 下载最新版的 **`antigravity-computer-use-win-x64.zip`**。
2. 将压缩包完整解压到本地任意目录。
3. 二选一完成安装：
   - **一键安装（推荐）**：双击 **`一键安装到Antigravity.bat`**，脚本会自动复制到 `%USERPROFILE%\.gemini\config\plugins\computer-use\` 并执行 HUD 与 MCP 连通性自检。
   - **纯手动解压**：直接将解压出来的 `computer-use` 文件夹拖入：
     - 全局生效（所有对话可用）：`%USERPROFILE%\.gemini\config\plugins\computer-use`
     - 单项目生效：`<项目根目录>\.agents\plugins\computer-use`

### 快速验证

打开 Antigravity 新对话，直接发送：

> 看看我当前桌面上打开了哪些应用窗口

正常情况下，屏幕四边会出现蓝色脉冲光框、顶部弹出实时状态胶囊，随后列出你当前打开的桌面窗口。

---

## 插件架构

```text
computer-use/
├── plugin.json                # Antigravity 插件清单
├── mcp_config.json            # MCP stdio 服务配置（暴露为 computer-use_cua）
├── hooks.json                 # PreToolUse / PostToolUse / Stop 生命周期钩子
├── assets/logo.svg            # 插件图标
├── rules/AGENTS.md            # 常驻主动调用原则与操作安全规范
├── skills/computer-use/
│   └── SKILL.md               # Windows Computer Use 执行工作流与可靠性指引
├── hooks/                     # 原生 .NET Framework 4.8 HUD（零 Python 依赖）
│   ├── cua-hud.exe            # Hook CLI（读写状态并脱离 Job Object 拉起悬浮窗）
│   └── cua-hud-overlay.exe    # 四边光框 + 顶部状态胶囊（WDA_EXCLUDEFROMCAPTURE）
└── runtime/                   # 独立 MCP 运行时（仅打包在 Release ZIP 中）
    ├── node/node.exe          # 便携 Node.js 24 运行时
    ├── cua-mcp-runner.mjs     # 轻量独立启动器（仅加载 cua-mcp 最小闭包）
    └── node_modules/          # @deepseek-ai/dsh-cua-mcp + dsh-cua-windows 最小依赖
```

MCP 服务暴露三个工具（命名空间 `computer-use_cua`）：
- `cua_get_api_reference`：获取完整 `cua` TypeScript API 签名与 Windows 交互规范
- `cua_run_code`：在持久化的 TypeScript REPL 中执行 UI Automation / 窗口截图 / 键鼠操作
- `cua_reset`：干净重置当前会话的脚本运行时状态

---

## 从源码自行构建便携包

仓库中仅保留干净可审计的纯文本源码。如需从源码重新编译 HUD 与构建完整便携 ZIP：

**前置环境**：Windows 10/11 x64、Node.js `>=24.22.2`、.NET SDK（支持 `net48` 目标构建，例如 .NET 8/10 SDK）。

```powershell
git clone https://github.com/dayi233/antigravity-computer-use.git
cd antigravity-computer-use
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

构建脚本会自动完成：
1. 编译 `src/cua-hud` 与 `src/cua-hud-overlay` 生成原生 HUD 可执行文件；
2. 通过 npm 安装最小 `cua-mcp` 依赖闭包并裁剪调试符号/非 Windows 架构产物；
3. 自动运行 HUD 钩子测试与完整 MCP JSON-RPC 端到端自检；
4. 输出 `dist/antigravity-computer-use-win-x64.zip` 与 `dist/SHA256SUMS.txt`。

---

## 安全与许可

- 安全边界、权限说明与隐私反馈请查阅 [SECURITY.md](SECURITY.md)。
- 第三方开源组件与运行时声明请查阅 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
- 本项目源码基于 [MIT License](LICENSE) 开源。
