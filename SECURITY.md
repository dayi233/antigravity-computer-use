# 安全边界与隐私说明

## 安全设计原则

1. **纯本地运行、零遥测上报**：本插件仅在本地通过 MCP stdio 与 Windows UI Automation 通信，不连接任何第三方后端服务器，不收集或上传用户使用数据。
2. **仅操作明确授权的桌面能力**：
   - 插件遵循安全边界规范（见 `computer-use/skills/computer-use/SKILL.md` 与 `computer-use/rules/AGENTS.md`）：遇到验证码、登录/2FA、系统 UAC 提权弹窗或支付结算页面时，要求 Agent 立即暂停并交还用户手动操作。
   - 禁止读取、打印或传输桌面应用中的密码、密钥、`.env`、认证 Token 等敏感凭据。
   - 执行不可逆外部操作（删除文件、发送消息/邮件、公开发布、支付等）前须确认用户意图。
3. **透明可审计**：
   - 本仓库仅包含纯文本源码与配置清单，不含任何不透明二进制文件；原生 HUD（`cua-hud.exe`、`cua-hud-overlay.exe`）的完整 C# 源码位于 `src/cua-hud/` 与 `src/cua-hud-overlay/`。
   - 预编译的便携发布包随附 `SHA256SUMS.txt`，建议解压前核对校验值；如对预编译产物有疑虑，可直接使用 `scripts/build-release.ps1` 从源码自行构建。
4. **视觉透明与防误触**：
   - 每次调用桌面操作都会通过 `hooks.json` 自动触发全屏四边脉冲光框与顶部实时步骤提示条，提醒用户当前正在执行桌面操作；操作结束或中止后自动关闭。

## 注意事项

- 插件默认设置 `DSH_CUA_CONSENT=allow` 以便在 Antigravity 中流畅执行无卡顿自动化；如需每次访问新应用前弹窗确认，可将 `computer-use/mcp_config.json` 中的 `DSH_CUA_CONSENT` 改为 `elicit`（需宿主客户端支持 MCP Elicitation）。
- 桌面截图与窗口辅助功能树内容会被返回给当前 Antigravity 会话模型用于推理；在运行 Computer Use 前，请关闭或隐藏屏幕上包含密码、私钥或高度机密信息的窗口。
- 原生 HUD 二进制文件（`cua-hud.exe`、`cua-hud-overlay.exe`）未购买商业代码签名证书，部分杀毒软件可能首次提示；其完整源码完全公开，可随时审核或自行编译。

## 漏洞与隐私问题报告

如发现安全隐患或隐私问题，请勿在公开 Issue 中粘贴凭据、配置文件原文、完整日志或未打码的桌面截图，请通过 GitHub Security Advisories（私密漏洞报告）或最小化脱敏复现步骤联系维护者。
