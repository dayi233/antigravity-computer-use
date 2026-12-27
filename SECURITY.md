# 安全边界与隐私说明

## 安全设计原则

1. **纯本地运行、零遥测上报**：本插件仅在本地通过 MCP stdio 与 Windows UI Automation 通信，不连接任何第三方后端服务器，不收集或上传用户使用数据。
2. **软硬双重安全围栏**：
   - **代码层硬围栏（`cua-kit.mjs` `assertSafeTarget`）**：在 `DSH_CUA_CONSENT=allow` 下自动检测并拒绝操作密码管理器（1Password/Bitwarden/KeePass 等）、UAC/Windows 安全中心、支付收银台/网银以及验证码/人机验证窗口。
   - **物理急停机制（HUD v2 + Hook）**：用户在桌面操作期间可随时点击 HUD 右侧红色 **「■ 停止」** 按钮或按下 **`Pause`** / **`Ctrl+Alt+Shift+Esc`** 全局热键；触发后立即写入急停标志，中断正在执行的 `cua-kit.mjs` 流程并由 `cua-hud.exe` 在 `PreToolUse` 阶段拦截后续工具调用。
   - **行为安全规范**：见 `computer-use/skills/computer-use/SKILL.md` 与 `computer-use/rules/AGENTS.md`——禁止读取或传输密码、私钥、`.env` 与认证 Token；执行不可逆外部操作前须确认用户意图。
3. **透明可审计**：
   - 本仓库仅包含纯文本源码与配置清单，不含任何不透明二进制文件；原生组件（`cua-hud.exe`、`cua-hud-overlay.exe`、`cua-utils.exe`）的完整 C# 源码分别位于 `src/cua-hud/`、`src/cua-hud-overlay/` 与 `src/cua-utils/`。
   - 预编译的便携发布包随附 `SHA256SUMS.txt`，建议解压前核对校验值；也可直接使用 `scripts/build-release.ps1` 从源码自行构建。
4. **视觉透明与防误触**：
   - 每次调用桌面操作都会通过 `hooks.json` 自动触发多屏四边光框与顶部状态胶囊，并明确区分「只读观察」与「键鼠操控」状态；所有叠加窗口均启用 `WDA_EXCLUDEFROMCAPTURE`，不遮挡截图，操作结束或中止后自动关闭。

## 注意事项

- 插件默认设置 `DSH_CUA_CONSENT=allow` 以便在 Antigravity 中流畅执行无卡顿自动化；如需每次访问新应用前弹窗确认，可将 `computer-use/mcp_config.json` 中的 `DSH_CUA_CONSENT` 改为 `elicit`（需宿主客户端支持 MCP Elicitation）。
- v2.0.0 默认在 `cordis.patch.yml` 中解锁 `blockSystemInput: false`，允许在 UWP/WPF/WinUI 后台消息失效时显式传入 `{ useSystemInput: true }` 降级到受控 `SendInput`；如你希望彻底禁用系统输入，可在 `%LOCALAPPDATA%\antigravity-computer-use\dsh-home\profiles\cua-mcp\cordis.patch.yml` 中将 `blockSystemInput` 改回 `true`。
- 桌面截图与窗口辅助功能树内容会被返回给当前 Antigravity 会话模型用于推理；在运行 Computer Use 前，请关闭或隐藏屏幕上包含密码、私钥或高度机密信息的窗口。
- 原生二进制文件（`cua-hud.exe`、`cua-hud-overlay.exe`、`cua-utils.exe`）未购买商业代码签名证书，部分杀毒软件可能首次提示；其完整源码完全公开，可随时审核或自行编译。

## 漏洞与隐私问题报告

如发现安全隐患或隐私问题，请勿在公开 Issue 中粘贴凭据、配置文件原文、完整日志或未打码的桌面截图，请通过 GitHub Security Advisories（私密漏洞报告）或最小化脱敏复现步骤联系维护者。
