---
name: computer-use
description: >-
  Native Windows desktop Computer Use via the `computer-use_cua` MCP server (`cua_run_code`, `cua_reset`, `cua_get_api_reference`),
  accelerated by the bundled `cua-kit.mjs` toolkit, zero-dependency `hooks/cua-utils.exe` companion CLI (lossless clipboard backup/restore,
  4-edge pixel-grid screenshot overlay, full-screen/popup capture), and a multi-monitor HUD with physical emergency stop.
  Use proactively whenever a task requires inspecting or operating native Windows GUI applications (Office, File Explorer,
  Settings, IDEs, chat/media/desktop apps), viewing or acting on windows already open on the user's screen, interacting with
  the user's already-logged-in local browser when the isolated browser subagent lacks login state, or performing GUI-only
  workflows and visual verification that CLI/API tools cannot cleanly accomplish.
---

# Windows Desktop Computer Use (`computer-use_cua` v2.0)

Native Windows desktop observation and automation via the bundled `computer-use_cua` MCP server (`cua_run_code` persistent TypeScript REPL) + `cua-kit.mjs` structured UIA toolkit + zero-dependency `hooks/cua-utils.exe` + multi-monitor visual HUD with physical emergency stop.

## When to Use Proactively

Reach for `computer-use_cua` without waiting for the user to ask whenever:
1. **Native Desktop Apps**: Reading, clicking, typing, or verifying state inside Windows GUI apps (Office, Explorer, Settings, VS Code, Electron/Qt/Win32/WPF/WinUI/UWP apps, installers, dialogs).
2. **Live Desktop / "Look at my screen"**: Inspecting or continuing a workflow already open on the user's desktop.
3. **Authenticated Local Browser**: Web tasks needing the user's already-logged-in local Chrome/Edge session or OS file dialogs that the sandboxed `browser` subagent cannot reach.
4. **Visual / GUI Verification**: Visually inspecting a desktop app, UI change, or window layout.

Prefer CLI / file / API tools when they are faster and deterministic; use Computer Use when GUI access is genuinely the right tool.

---

## Operating Protocol (Observe vs Act)

1. **Read-Only Observation (`[观察]` prefix)**:
   - When a `cua_run_code` step ONLY reads (`listApps`, `getWindows`, `getAccessibilityTree`, `getScreenshot`) without activating windows or sending input, prefix `description` with **`[观察]`** (e.g. `"[观察] 读取记事本窗口结构"`).
   - The HUD switches to a calm teal observation theme telling the user they can keep working normally; you do **not** need to ask the user to pause mouse/keyboard for read-only steps.
2. **Interactive Control (no `[观察]` prefix)**:
   - Before the first interactive `cua_run_code` step, tell the user in **one short sentence** which app/window you will operate and ask them not to move mouse/keyboard while it runs.
   - Pass a clear Chinese `description` (5–20 chars) so the HUD displays the exact live action.
   - When finished (or paused for user confirmation), briefly confirm that desktop control has been released.
   - **Emergency Stop**: The user can click **「■ 停止」** on the HUD or press **`Pause`** / **`Ctrl+Alt+Shift+Esc`** at any time. If `USER_EMERGENCY_STOP` or a hook denial fires, immediately halt desktop actions and check in with the user.

---

## Fast-Start Toolkit (`cua-kit.mjs`)

`cua-mcp-runner.mjs` automatically seeds `cua-kit.mjs` into the `cua_run_code` workspace on startup. Use this idempotent one-liner at the top of any script (works across resets and never collides with REPL copied names):

```ts
const K = (globalThis.__cuaKit ??= await import('./cua-kit.mjs'));
```

### Key `K` Helpers
- `await K.listDesktop(cua, { includeSystemNoise: false })` — Concurrently list running apps + windows (auto-filters system shell noise & tags `isMinimized`).
- `await K.findWindow(cua, { app: /chrome/i, title: /github/i })` or `{ query: /Settings|设置/i }` — Bind `{ app, win, appInfo, winInfo }` (cross-realm RegExp safe, prefers on-screen non-minimized windows, built-in sensitive-window safety guard).
- `await K.launchAndBind(cua, 'Notepad')` — Resolves Store/AUMID via `findApps` (or `.exe` path), launches, and waits for the owning window (even when hosted under `ApplicationFrameHost`).
- `await K.waitForWindow(cua, { app, title, query }, { timeoutMs: 15000 })` — Wait for a newly launched app or dialog window.
- `await K.closeWindow(win)` / `await K.setWindowState(win, 'Normal'|'Maximized'|'Minimized')` — Pure background UIA window control (no focus steal).
- `K.parseTree(treeText)` — Losslessly parse `win.getAccessibilityTree()` text into structured nodes (`id, depth, role, name, value, placeholder, helpText, automationId, enabled, focused, selected, expanded, patterns, bounds, parentId`).
- `K.findNodes(tree, { role, name, exactName, automationId, value, pattern, enabled, focused, interactive, text, predicate })` — Structured filtering (`interactive: true` excludes static `Text` / passive `ScrollItem` noise).
- `K.findOne(tree, filter)` — Return first matching node or throw with top interactive candidates.
- `K.summarizeTree(tree, { interactiveOnly: true, query, maxItems: 80 })` — Compress large UIA trees into a compact high-signal table.
- `K.diffNodes(beforeTree, afterTree)` — Verify exactly what appeared, disappeared, or changed after an action.
- `K.nodeToScreenshotPoint(node, winBounds, img)` / `K.nodeToRelativePoint(node, winBounds)` / `await K.clickAtNode(win, node, winBounds, { screenshot, useSystemInput })` — Accurately map global native `details: true` bounds into HiDPI-scaled `screenshot-pixels` or window-relative thousandths `[0..999]`.
- `await K.waitForNode(win, filter, { timeoutMs: 10000 })` / `await K.waitForGone(win, filter, { timeoutMs: 10000 })` — Event-driven UIA polling instead of blind sleeps.
- `await K.smartAct(win, nodeOrFilter, { allowClickFallback: true, useSystemInput })` — Tries UIA `invoke()` → `performAction` (`Toggle`/`SelectionItem`/`ExpandCollapse`) → `click(id)`. Returns `{ ok, route, result, node }`.
- `await K.actSequence(win, filters, { delayMs: 80 })` — Executes multi-button/toolbar sequences reusing one snapshot and auto-refreshing only on missing node or `STALE_SNAPSHOT`.
- `await K.openMenuAndRead(win, menuFilter)` / `await K.invokeMenuItem(win, menuFilter, itemFilter)` — Pure background UIA menu expansion and command execution (preferred over `PostMessage` shortcuts on WinUI/UWP).
- `await K.smartSetText(win, nodeOrFilter, text, { replace: true, submit: false, verify: true, useSystemInput })` — Prefers UIA `setValue()` (Unicode-safe, zero clipboard impact) → falls back to focus + `paste()`/`typeText()`, with **automatic readback verification** so silent `PostMessage` failures return `ok: false, reason: 'DISPATCHED_BUT_VALUE_UNCHANGED'`.
- `K.assertSafeTarget({ appName, title })` / `K.checkEmergencyStop()` — Hard safety guard & HUD abort check.

---

## Exact `cua` API Quick Reference (Windows)

Use these **exact** method names (do **not** guess `snapshot()`, `screenshot()`, or `focus()` — they do not exist). Only call `cua_get_api_reference` if you hit an unfamiliar API or signature error.

### Discovery & Windows
- `await cua.getCapabilities()` -> `{ platform, permissions, appLevelAccessibility: false, systemInput: boolean, keyboard: ['window'], sessionLocked, methods, coordinateSpace: 'screenshot-pixels' }`
- `await cua.listApps()` -> `{ id, displayName, identity, isRunning }[]`
- `await cua.findApps(query: string | null)` -> installed StartApps + running apps (or pass absolute `.exe` path)
- `await cua.getApp(selector: string)` -> `App` (pass exact `id` from `listApps`/`findApps` or absolute `.exe` path; launches if stopped)
- `await app.getWindows()` -> `{ windowId, appName, title, bounds: { x, y, width, height }, isOnScreen, onCurrentSpace }[]`
- `await app.getWindow(windowId)` -> `Window`
- `await app.show()` / `await win.show()` — Restore/show window in background without stealing foreground (Level 3)
- `await app.activate()` — Bring window to foreground (Level 2; explain focus change when used)
- `await app.launch()` — Launch a new instance only when needed

### Window Accessibility Tree (Windows is window-scoped only)
- `await win.getAccessibilityTree({ includeMenus?, details?, showDiff?, maxElements?, maxDepth? })` -> `string`
  - Defaults tuned to `maxElements=4000, maxDepth=35` (max `10000` / `100`). Pass `details: true` to include `bounds=[x,y,w,h]`.
  - Element IDs are UIA RuntimeIds like `"12/345/6"`; always use IDs from the latest successful `getAccessibilityTree()` read.
- `await win.invoke(elementId)` -> `{ dispatched, foregroundChanged? }` (Level 4 background default action)
- `await win.setValue(elementId, value)` -> `ActionResult` (Level 4 background value write; preferred for text inputs!)
- `await win.listActions(elementId)` -> `string[]` (e.g. `"Invoke.Invoke"`, `"Toggle.Toggle"`, `"ExpandCollapse.Expand"`, `"SelectionItem.Select"`)
- `await win.getActionSchema(action)` -> JSON Schema
- `await win.performAction(elementId, action, argument?)` -> `ActionResult`
- `await win.selectText(elementId, text, { prefix?, suffix?, selectionType?: 'text' | 'cursor_before' | 'cursor_after' })` -> `ActionResult`

### Screenshots & Inspection
- `const img = await win.getScreenshot()` -> `{ attachmentId, path, width, height }`
- `inspect(img)` — Display screenshot inline to the model (pixel coordinates `[x, y]` match this returned image).
- Use `inspect(...values)` for all program output (never `console.log`). Top-level `return` is not allowed.

### Simulated Mouse & Keyboard (Window-scoped)
- `await win.click(elementIdOrXY, { mouseButton?: 'left'|'right'|'middle', clickCount?: 1|2, modifiers?: ('ctrl'|'alt'|'shift'|'win')[], holdMs?, relative?: boolean, useSystemInput?: boolean })`
  - `[x, y]` are screenshot pixels by default; with `relative: true` they are integer thousandths `0..999`.
- `await win.mouseMove(elementIdOrXY, { relative?, useSystemInput? })`
- `await win.toggleMouse(button, 'down'|'up', { useSystemInput? })`
- `await win.drag([x1, y1], [x2, y2], { mouseButton?, modifiers?, relative?, useSystemInput? })`
- `await win.scroll({ x, y, deltaLinesX, deltaLinesY, relative? })` (deltas `-10..10`, positive = up/left)
- `await win.typeText(text)` — ASCII/simple text only (UTF-16 code units; avoid for Chinese/emoji/newlines)
- `await win.paste(text, { format?: 'text' | 'html' })` — Reliable for Chinese/multiline/Unicode via clipboard + Ctrl+V (overwrites clipboard — pair with `cua-utils.exe` backup/restore!)
- `await win.pressKey(key, modifiers?, { useSystemInput? })` — e.g. `pressKey('Return')`, `pressKey('s', ['ctrl'])`, `pressKey('Tab', ['shift'])`
- `await win.sendKeyEvent(key, 'down'|'up', { useSystemInput? })`

---

## Companion Native CLI (`hooks/cua-utils.exe`) — Solving CUA Blind Spots

Bundled zero-dependency native tool inside the plugin (`<plugin_root>\hooks\cua-utils.exe`, typically `%USERPROFILE%\.gemini\config\plugins\computer-use\hooks\cua-utils.exe`). Run via `run_command` whenever needed:

1. **Lossless Clipboard Protection (before/after `win.paste()`)**:
   ```powershell
   & "$env:USERPROFILE\.gemini\config\plugins\computer-use\hooks\cua-utils.exe" clipboard-backup
   # ... run cua_run_code with win.paste(...) ...
   & "$env:USERPROFILE\.gemini\config\plugins\computer-use\hooks\cua-utils.exe" clipboard-restore
   ```
2. **4-Edge Pixel Coordinate Grid Overlay (for Canvas / custom UI on HiDPI screens)**:
   - Capture `const img = await win.getScreenshot(); inspect(img.path, img.width, img.height);`
   - Run `cua-utils.exe grid-image --input "<img.path>" --output "<scratch>\grid.png" --step 100 --major 200`, then `read_file` on `grid.png` to read exact 1:1 `screenshot-pixels` coordinates on the first try.
3. **Full-Screen / Popup / Tray / Cross-Process Dialog Capture & Detection**:
   - `cua-utils.exe screen-capture --output "<scratch>\screen.png" --grid` — Captures right-click context menus, system tray, tooltips, and OS file pickers that single-window `win.getScreenshot()` misses.
   - `cua-utils.exe list-windows --include-popups --filter <keyword>` — Enumerates Win32 top-level & popup windows (`hwnd`, `pid`, `process`, `class`, `title`, `bounds`) when `cua.listApps()` misses a transient dialog.

---

## Windows Escalation Ladder & Reliability Notes

Always prefer the **least disruptive** route that works:
1. **Level 4 (Background UIA)**: `win.getAccessibilityTree()` + `win.invoke()` / `win.setValue()` / `win.performAction()` (or `K.smartAct` / `K.smartSetText` / `K.invokeMenuItem`). Never steals focus or moves the pointer.
2. **Level 3 (Background Restore & PostMessage)**: `win.show()` + `win.click(id)` / `win.pressKey(...)`. Works reliably on Chromium/Electron/Win32 apps.
3. **Level 2 (Foreground Focus)**: `app.activate()` when the target ignores background input or requires foreground focus.
4. **Level 1 (Explicit `useSystemInput: true` — SendInput)**: Unlocked by default in v2 as a **targeted fallback** for **UWP / WPF / WinUI** apps (`EnableMouseInPointer`), modern File Explorer/Settings, or chords where `PostMessage` fails. Only pass `{ useSystemInput: true }` when background UIA/PostMessage is unsupported or fails, and ensure the target window is visible/focused first.

### Common Pitfalls & Fixes
- **No `child_process` inside `cua_run_code`**: The REPL sandbox blocks `spawn` (`EPERM`); always run `cua-utils.exe` via `run_command`.
- **WinUI / UWP shortcuts (`Ctrl+F`, `Ctrl+S`, `Ctrl+V`)**: Background `PostMessage` shortcuts are often silently ignored by WinUI/UWP apps even when `dispatched: true`. Prefer **`K.invokeMenuItem(win, menu, item)`** or UIA `setValue()` in the background first; fall back to `app.activate()` + `{ useSystemInput: true }` when needed.
- **Screenshot offloading**: Large `inspect(img)` attachments may be offloaded to `media_0.png`; `img.path` (extensionless DSH object file) can be passed directly to `cua-utils.exe grid-image`.
- **`STALE_SNAPSHOT` / `WINDOW_CHANGED`**: Re-read `win.getAccessibilityTree()` or `win.getScreenshot()` before retrying (or use `K.actSequence`).
- **`WINDOW_OBSCURED`**: Another window covers the target point; call `win.show()` or `app.activate()` and observe again.
- **`USER_ACTIVE`**: Windows quiet-interval guard saw user input; pause or continue background work before retrying.
- **Stale Chromium/Electron UIA tree**: `win.show()` wakes background rendering without stealing focus.
- **Stuck REPL runtime**: Call `cua_reset` to cleanly restart the `cua_run_code` Node process (app grants are preserved).

---

## Safety Boundaries

- **Hard Guard + Soft Discipline**: `K.assertSafeTarget()` automatically blocks password managers, UAC/Windows Security, payment/checkout pages, and CAPTCHA/human-verification windows. Never bypass these checks.
- Never bypass CAPTCHAs, 2FA/login prompts, OS UAC/admin prompts, or payment/checkout screens — pause, release desktop control, and ask the user to complete that step manually.
- Never read, display, or transmit credentials, secrets, `.env`, or auth tokens from desktop apps.
- Before irreversible external actions (deleting user data, sending messages/emails, publishing public releases, submitting payments), confirm intent unless the user already explicitly authorized that exact action.
