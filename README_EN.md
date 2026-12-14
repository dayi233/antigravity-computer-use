# Antigravity Windows Computer Use

[中文](README.md) | English

A zero-dependency, extract-and-use **native Windows desktop Computer Use plugin for Antigravity**.

Built on top of [DeepSeek Harness `cua-mcp`](https://github.com/deepseek-ai/deepseek-harness), this repository packages a complete Antigravity plugin (standalone MCP server + native click-through HUD overlay + skill + always-on proactive rules) so any Windows 10/11 (x64) machine can inspect and automate native Windows GUI applications without installing Node.js, Python, or the .NET SDK.

---

## Highlights

- **Zero-dependency portable release**: The prebuilt Release ZIP bundles a portable Node.js 24 runtime, the signed Windows UI Automation helper (`dsh-cua-windows.exe`), and a tiny native .NET Framework 4.8 HUD (`~24 KB`).
- **Fully relocatable Antigravity plugin**: Uses relative command paths and `${PLUGIN_ROOT}` / `${PLUGIN_DATA}` expansion. Toggle or remove the entire bundle cleanly from Antigravity's **Customizations / Plugins** UI.
- **Unobtrusive live visual HUD**: Automatically displays a pulsing 4-edge screen glow border and a top-center status pill during desktop actions via `hooks.json`, hidden from screenshots via `WDA_EXCLUDEFROMCAPTURE`.
- **Proactive skill & safety guardrails**: Bundled `SKILL.md` and `rules/AGENTS.md` teach Antigravity when to use desktop automation proactively while pausing for logins, CAPTCHAs, UAC prompts, and payments.

---

## Quick Start (Windows 10 / 11 x64)

1. Download **`antigravity-computer-use-win-x64.zip`** from [Releases](https://github.com/dayi233/antigravity-computer-use/releases) and extract it.
2. Choose either method:
   - **One-click install**: Double-click `一键安装到Antigravity.bat` (copies the plugin to `%USERPROFILE%\.gemini\config\plugins\computer-use\` and runs automated HUD + MCP smoke checks).
   - **Manual drop-in**: Copy the `computer-use` directory directly into `%USERPROFILE%\.gemini\config\plugins\computer-use` (global) or `<project>\.agents\plugins\computer-use` (workspace-scoped).
3. Start a new Antigravity conversation and ask it to list your currently open desktop windows.

---

## Build from Source

Requires Windows 10/11 x64, Node.js `>=24.22.2`, and the .NET SDK.

```powershell
git clone https://github.com/dayi233/antigravity-computer-use.git
cd antigravity-computer-use
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

This compiles both native HUD executables, installs and prunes the minimal `cua-mcp` runtime closure, runs end-to-end MCP JSON-RPC verification, and produces `dist/antigravity-computer-use-win-x64.zip` + `dist/SHA256SUMS.txt`.

---

## Security & License

- See [SECURITY.md](SECURITY.md) for safety boundaries and privacy notes.
- See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for bundled open-source notices.
- Licensed under the [MIT License](LICENSE).
