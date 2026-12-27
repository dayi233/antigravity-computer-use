# Antigravity Windows Computer Use

中文 | [English](README_EN.md)

开箱即用、零环境依赖的 **Antigravity 原生 Windows 桌面 Computer Use 插件（v2.0.0）**。

基于 [DeepSeek Harness `cua-mcp`](https://github.com/deepseek-ai/deepseek-harness) 的 Windows UI Automation 桌面操控能力，封装为标准的 Antigravity 插件包（独立 MCP 服务 + `cua-kit.mjs` 结构化 UIA 工具库 + 原生 C# `cua-utils.exe` 桌面补强工具 + 带物理急停的多屏悬浮光框 HUD + 技能说明与常驻规范），让任何 Windows 10/11 (x64) 主机无需安装 Node.js、Python 或 .NET SDK，解压即可在 Antigravity 中稳定观察与操作本地桌面应用。

---

## v2.0.0 核心升级

- **解锁现代 Windows 应用（UWP / WPF / WinUI）受控降级**：默认仍走后台 UIA / `PostMessage` 无打扰路由，自动为 Windows 提供方开启 `blockSystemInput: false`（`useSystemInput: true` 走 `SendInput`），并将默认 UIA 遍历上限提高至 `maxElements=4000, maxDepth=35`。
- **内置 `cua-kit.mjs` 持久化运行时工具库（27 个导出函数）**：启动时自动写入 `DSH_CUA_WORKSPACE`，支持无损 JSON-string-aware UIA 树解析、跨 V8 Realm 安全正则过滤、并发桌面枚举、`launchAndBind`（兼容 Store/UWP/`ApplicationFrameHost`）、`actSequence` 单快照连击、`invokeMenuItem` 纯后台菜单命令、带写后回读校验防“假成功”的 `smartSetText`、HiDPI 截图坐标换算以及敏感窗口硬安全围栏。
- **新增零依赖原生 `hooks/cua-utils.exe`（~16 KB，.NET Framework 4.8）**：
  - 无损剪贴板备份与还原（`clipboard-backup` / `clipboard-restore`，避免 `paste()` 冲掉用户剪贴板）；
  - 四边动态标尺像素网格叠加（`grid-image`，直读 DSH 无后缀截图对象文件）；
  - 全屏/区域截屏与 Win32 弹窗枚举（`screen-capture --grid` / `list-windows --include-popups`，补齐右键菜单、托盘、系统文件选择器盲区）。
- **多屏防遮挡 HUD v2 + 物理急停**：
  - 区分 **只读观察态（柔和青绿，提示可正常操作）** 与 **键鼠操控态（电光蓝脉冲）**，覆盖所有多显示器并延长步间缓冲（10s）消除连续操作闪烁；
  - 顶部胶囊右侧新增独立非穿透红色 **「■ 停止」** 按钮，同时支持全局急停热键 **`Pause`** 或 **`Ctrl+Alt+Shift+Esc`**，一键立即中断 `cua-kit.mjs` 并由 Hook 拦截后续操作；
  - 全部叠加窗口均设置 `WDA_EXCLUDEFROMCAPTURE`，对截图完全透明无遮挡。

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

正常情况下，屏幕四边会出现柔和青绿观察光框、顶部弹出实时状态胶囊（含右侧「■ 停止」急停按钮），随后列出你当前打开的桌面窗口。

---

## 插件架构

```text
computer-use/
├── plugin.json                # Antigravity 插件清单 (v2.0.0)
├── mcp_config.json            # MCP stdio 服务配置（暴露为 computer-use_cua）
├── hooks.json                 # PreToolUse / PostToolUse / Stop 生命周期钩子
├── assets/logo.svg            # 插件图标
├── rules/AGENTS.md            # 常驻主动调用原则、观察/操控双态与安全规范
├── skills/computer-use/
│   └── SKILL.md               # v2.0 精确 API 速查表、cua-kit & cua-utils 实战手册
├── hooks/                     # 原生 .NET Framework 4.8 组件（零 Python 依赖）
│   ├── cua-hud.exe            # Hook CLI（模式识别、急停拦截、脱离 Job Object 启动 HUD）
│   ├── cua-hud-overlay.exe    # 多屏四边光框 + 观察/操控双态胶囊 + 可点击急停按钮
│   └── cua-utils.exe          # 无损剪贴板 / 四边坐标网格截图 / 全屏与弹窗探测 CLI
└── runtime/                   # 独立 MCP 运行时（仅打包在 Release ZIP 中）
    ├── node/node.exe          # 便携 Node.js 24 运行时
    ├── cua-mcp-runner.mjs     # 轻量启动器（自动注入 cua-kit.mjs 与 Windows 调优配置）
    ├── cua-kit.mjs            # 结构化 UIA 树解析、高阶动作、安全围栏与急停工具库
    └── node_modules/          # @deepseek-ai/dsh-cua-mcp + dsh-cua-windows 最小依赖
```

MCP 服务暴露三个工具（命名空间 `computer-use_cua`）：
- `cua_run_code`：在持久化的 TypeScript REPL 中执行 UI Automation / 窗口截图 / 键鼠操作（内置 `cua-kit.mjs`）
- `cua_reset`：干净重置当前会话的脚本运行时状态
- `cua_get_api_reference`：获取完整 `cua` TypeScript API 参考手册

---

## 从源码自行构建便携包

仓库中仅保留干净可审计的纯文本源码。如需从源码重新编译原生组件与构建完整便携 ZIP：

**前置环境**：Windows 10/11 x64、Node.js `>=24.22.2`、.NET SDK（支持 `net48` 目标构建，例如 .NET 8/10 SDK）。

```powershell
git clone https://github.com/dayi233/antigravity-computer-use.git
cd antigravity-computer-use
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

构建脚本会自动完成：
1. 编译 `src/cua-hud`、`src/cua-hud-overlay` 与 `src/cua-utils` 生成原生可执行文件；
2. 通过 npm 安装最小 `cua-mcp` 依赖闭包并裁剪调试符号/非 Windows 架构产物；
3. 自动运行 HUD、`cua-utils`、`cua-kit` 与完整 MCP JSON-RPC 端到端自检（验证 `useSystemInput`、`maxElements=4000` 与 `cua-kit.mjs` 注入）；
4. 输出 `dist/antigravity-computer-use-win-x64.zip` 与 `dist/SHA256SUMS.txt`。

---

## 安全与许可

- 安全边界、急停机制、权限说明与隐私反馈请查阅 [SECURITY.md](SECURITY.md)。
- 第三方开源组件与运行时声明请查阅 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
- 本项目源码基于 [MIT License](LICENSE) 开源。
