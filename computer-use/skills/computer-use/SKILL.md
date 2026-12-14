---
name: computer-use
description: >-
  Native Windows desktop Computer Use via the `computer-use_cua` MCP server (`cua_get_api_reference`, `cua_run_code`, `cua_reset`).
  Use proactively whenever a task requires inspecting or operating native Windows GUI applications (Office, File Explorer, Settings, IDEs, chat/media/desktop apps), viewing or acting on windows already open on the user's screen, interacting with the user's already-logged-in local browser when the isolated browser subagent lacks login state, or performing GUI-only workflows and visual verification that CLI/API tools cannot cleanly accomplish.
---

# Windows Desktop Computer Use (`computer-use_cua`)

This skill gives Antigravity direct, native Windows desktop observation and GUI automation through the bundled `computer-use_cua` MCP server, paired with automatic visual feedback (full-screen 4-edge glow border + top-center status HUD via the plugin's native `hooks/cua-hud.exe`).

## When to Use Proactively

During normal problem solving, reach for `computer-use_cua` without waiting for the user to explicitly mention "Computer Use" whenever:

1. **Native Desktop Apps**: The task involves reading, clicking, typing, or verifying state inside a Windows GUI app (Word/Excel, Explorer, Windows Settings, VS Code, local Electron/Qt/Win32 apps, installers, dialogs).
2. **Live Desktop / "Look at my screen"**: The user refers to something currently open on their desktop or asks to continue an interrupted GUI workflow on their screen.
3. **Authenticated Local Browser**: A web workflow requires the user's already-signed-in local browser session (Chrome/Edge) or local downloads/file-upload dialogs that the sandboxed `browser` subagent cannot access.
4. **GUI Verification**: After building or launching a desktop app, shortcut, or UI change, visual inspection of the live window is needed.

Prefer direct shell commands, file tools, or APIs when they are faster, cleaner, and deterministic; use Computer Use when GUI access is genuinely the right tool.

## Execution Workflow

1. **Notify User First**: Before calling `cua_run_code`, write one brief sentence telling the user which target app/window you are about to inspect or operate and ask them not to move the mouse/keyboard while it runs.
2. **Load API Reference (once per session if needed)**:
   - Call `call_mcp_tool` with `ServerName: "computer-use_cua"`, `ToolName: "cua_get_api_reference"`, `Arguments: {}` to retrieve the exact `cua` TypeScript API signatures and Windows interaction rules.
3. **Operate via `cua_run_code`**:
   - Always pass a clear, concise **Chinese `description`** (5–20 characters) — it renders live inside the top-center floating HUD banner.
   - Discover running apps with `await cua.listApps()` (or installed apps with `await cua.findApps(query)`) and bind targets with `await cua.getApp(appId)` (variables and handles persist across calls in the same session).
   - **Prefer UI Automation (UIA)** (`win.getAccessibilityTree()`, element `invoke()`, `setValue()`, `focus()`) over raw coordinates whenever controls expose UIA nodes. Use `win.getScreenshot()` + `inspect(img)` and coordinate clicks/drags for canvas/custom-rendered UI or visual verification.
   - **Batch related UI steps** cleanly in one `cua_run_code` script instead of making dozens of tiny round-trips, while keeping each script short enough to verify critical transitions.
4. **Release Control**: When finished (or paused waiting for user input), briefly inform the user that desktop control has been released.

## Windows Reliability Notes

- **`FOREGROUND_DENIED`**: Avoid calling `app.activate()` if Windows blocks foreground stealing; use `win.show()` (restores/shows without requiring foreground lock) together with UIA `invoke()` / `setValue()`.
- **Chromium/Electron UIA refresh**: If a background Chrome/Edge tab has a stale accessibility tree, invoking its reload or showing its window wakes rendering without stealing focus.
- **Stale / Stuck Runtime**: Call `call_mcp_tool` with `ServerName: "computer-use_cua"`, `ToolName: "cua_reset"`, `Arguments: {}` to cleanly restart the `cua_run_code` TypeScript runtime.
- **Visual HUD**: The top-center status pill and 4-edge screen glow border automatically activate on `PreToolUse` and close on `PostToolUse`/`Stop` via the plugin's `hooks.json`. They use `WDA_EXCLUDEFROMCAPTURE`, so screenshots remain completely unobstructed.

## Safety Boundaries

- Never bypass CAPTCHAs, 2FA/login prompts, OS UAC/admin prompts, or payment/checkout screens — pause, release desktop control, and ask the user to complete that step manually.
- Never read, display, or transmit credentials, secrets, `.env`, or auth tokens from desktop apps.
- Before irreversible external actions (deleting user data, sending messages/emails, publishing public releases, submitting payments), confirm intent unless the user already explicitly authorized that exact action.
