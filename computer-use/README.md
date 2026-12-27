# Antigravity Windows Computer Use 插件包 (v2.0.0)

开箱即用的原生 Windows 桌面 Computer Use 插件包，专为 **Antigravity (Windows x64)** 打造。

## 包含内容

- **独立 MCP 服务 (`computer-use_cua`)**：内置精简 Node.js 24 运行时、预编译 Windows UI Automation 引擎（`dsh-cua-windows.exe`）与 `cua-kit.mjs` 结构化工具库；默认开启 `maxElements=4000, maxDepth=35` 并解锁 UWP/WPF/WinUI 的受控 `useSystemInput` 降级。
- **多屏防遮挡 HUD v2 (`hooks/cua-hud.exe` + `cua-hud-overlay.exe`)**：基于系统自带 .NET Framework 4.8，区分「只读观察（青绿）」与「交互操控（蓝光脉冲）」，支持多显示器、可点击 **「■ 停止」** 急停按钮与 **`Pause` / `Ctrl+Alt+Shift+Esc`** 全局急停热键，对截图完全隐形（`WDA_EXCLUDEFROMCAPTURE`）。
- **零依赖桌面补强工具 (`hooks/cua-utils.exe`)**：提供无损剪贴板备份/还原、四边坐标标尺网格叠加、全屏弹窗截屏与 Win32 窗口枚举。
- **技能与常驻规范 (`skills/computer-use/SKILL.md` & `rules/AGENTS.md`)**：内嵌精确 API 速查表与实战配方，减少冷启动开销，启用插件后自动生效。

## 安装方式（二选一）

### 方式 A：双击一键安装（推荐）
解压压缩包后，直接双击根目录的 **`一键安装到Antigravity.bat`**，脚本会自动将 `computer-use` 插件复制到 `%USERPROFILE%\.gemini\config\plugins\computer-use\` 并完成连通性自检。

### 方式 B：手动解压即用
直接将 `computer-use` 文件夹放入以下任意目录即可被 Antigravity 自动发现：
- 全局生效（所有对话可用）：`%USERPROFILE%\.gemini\config\plugins\computer-use\`
- 仅单个项目生效：`<你的项目根目录>\.agents\plugins\computer-use\`

> 启用/停用管理：在 Antigravity 的 **Customizations / Plugins** 页面可直接一键开关 **Windows Computer Use**，关闭后 MCP 服务、HUD 钩子与规则会同步停用。

## 环境要求

- Windows 10 / Windows 11 (x64)
- Antigravity 客户端
- **零额外依赖**：无需预装 Node.js、Python 或 .NET SDK
