# Antigravity Windows Computer Use 插件包

开箱即用的原生 Windows 桌面 Computer Use 插件包，专为 **Antigravity (Windows x64)** 打造。

## 包含内容

- **独立 MCP 服务 (`computer-use_cua`)**：内置精简 Node.js 24 运行时与预编译的 Windows UI Automation 引擎（`dsh-cua-windows.exe`），无需安装 Node.js、Python 或 .NET SDK。
- **自动悬浮光框 HUD (`hooks/cua-hud.exe`)**：原生 Windows 轻量程序（基于系统自带 .NET Framework 4.8），在操作桌面时自动显示全屏四边脉冲蓝光边框与顶部状态胶囊，且对截图完全隐形（`WDA_EXCLUDEFROMCAPTURE`）。
- **技能与常驻规范 (`skills/computer-use/SKILL.md` & `rules/AGENTS.md`)**：启用插件后 Antigravity 会自动感知自身具备桌面操控能力，并在需要操作桌面应用时主动调用。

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
