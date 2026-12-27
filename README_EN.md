# Antigravity Windows Computer Use

[中文](README.md) | English

A zero-dependency, extract-and-use **native Windows desktop Computer Use plugin for Antigravity (v2.0.0)**.

Built on top of [DeepSeek Harness `cua-mcp`](https://github.com/deepseek-ai/deepseek-harness), this repository packages a complete Antigravity plugin (standalone MCP server + `cua-kit.mjs` structured UIA toolkit + native C# `cua-utils.exe` companion CLI + multi-monitor HUD overlay with physical emergency stop + skill & rules) so any Windows 10/11 (x64) machine can reliably inspect and automate native Windows GUI applications without installing Node.js, Python, or the .NET SDK.

---

## What's New in v2.0.0

- **Modern Windows (UWP / WPF / WinUI) fallback unlocked**: Automatically seeds `blockSystemInput: false` (`useSystemInput: true` via `SendInput` when needed while keeping background UIA / `PostMessage` default) and raises default UIA limits to `maxElements=4000, maxDepth=35`.
- **Bundled `cua-kit.mjs` toolkit (27 exports)**: Auto-seeded into `DSH_CUA_WORKSPACE` on startup with lossless JSON-string-aware UIA parsing, cross-realm RegExp filtering, concurrent desktop discovery, `launchAndBind` (Store/UWP/`ApplicationFrameHost` friendly), single-snapshot `actSequence`, background `invokeMenuItem`, readback-verified `smartSetText` (prevents silent `PostMessage` false positives), HiDPI coordinate mapping, and a built-in sensitive-window safety guard.
- **Zero-dependency native `hooks/cua-utils.exe` (.NET Framework 4.8)**: Lossless clipboard backup/restore around `paste()`, 4-edge pixel coordinate grid overlay for HiDPI screenshots, full-screen capture for popups/tray/file dialogs, and Win32 window enumeration.
- **Multi-monitor HUD v2 + physical emergency stop**: Covers every connected display, distinguishes calm teal **Observe** mode from pulsing blue **Control** mode, adds a clickable non-activating **Stop** pill plus global hotkeys (`Pause` or `Ctrl+Alt+Shift+Esc`), extends inter-step buffer to 10s to eliminate flicker, and stays hidden from screenshots via `WDA_EXCLUDEFROMCAPTURE`.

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

This compiles all three native executables (`cua-hud.exe`, `cua-hud-overlay.exe`, `cua-utils.exe`), installs and prunes the minimal `cua-mcp` runtime closure, runs end-to-end HUD + `cua-utils` + `cua-kit` + MCP JSON-RPC verification, and produces `dist/antigravity-computer-use-win-x64.zip` + `dist/SHA256SUMS.txt`.

---

## Security & License

- See [SECURITY.md](SECURITY.md) for safety boundaries, emergency stop details, and privacy notes.
- See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for bundled open-source notices.
- Licensed under the [MIT License](LICENSE).
