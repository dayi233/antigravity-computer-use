/**
 * Antigravity Windows Computer Use Toolkit (`cua-kit.mjs`)
 *
 * Lives in DSH_CUA_WORKSPACE so every `cua_run_code` session can load it once:
 *   const kit = await import('./cua-kit.mjs');
 *
 * Features:
 * - Lossless JSON-string-aware Windows UIA accessibility tree parser (`parseTree`)
 * - Structured node queries, compact summaries, and before/after state diffing
 * - Smart app/window lookup and polling waiters (`findWindow`, `waitForNode`, `waitForGone`, `waitForWindow`)
 * - Adaptive UIA-first actions with optional `useSystemInput` fallback (`smartAct`, `smartSetText`)
 * - Built-in safety guard (blocks sensitive password/payment/UAC windows unless explicitly overridden)
 * - Emergency stop flag detection synced with the Antigravity HUD overlay
 */
import { existsSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';

const ABORT_FLAG_PATH = resolve('./.cua_abort.flag');

/** Default sensitive window/app guard patterns (case-insensitive). */
export const DEFAULT_SENSITIVE_PATTERNS = [
  // Password managers & vaults
  /\b(1password|bitwarden|keepass|keepassxc|lastpass|dashlane|enpass|roboform|nordpass)\b/i,
  /密码管理|钥匙串|vaultwarden/i,
  // OS elevation & security centers
  /用户账户控制|user account control|windows 安全中心|windows security|credential manager|凭据管理器/i,
  // Payment / checkout / banking
  /收银台|确认支付|立即支付|付款密码|支付密码|网银|支付宝.*支付|微信支付|checkout|payment confirmation/i,
  // Human verification / CAPTCHA
  /验证码|滑块验证|安全验证|人机验证|captcha|verify you are human|cloudflare turnstile/i,
];

/**
 * Check whether the user pressed the HUD emergency stop button/hotkey.
 * Throws `USER_EMERGENCY_STOP` when the abort flag is active.
 */
export function checkEmergencyStop() {
  try {
    if (existsSync(ABORT_FLAG_PATH)) {
      const detail = readFileSync(ABORT_FLAG_PATH, 'utf8').trim();
      const err = new Error(`USER_EMERGENCY_STOP: ${detail || '用户已通过 HUD 急停收回桌面控制'}`);
      err.code = 'USER_EMERGENCY_STOP';
      throw err;
    }
  } catch (err) {
    if (err && err.code === 'USER_EMERGENCY_STOP') throw err;
  }
}

/**
 * Safety guard for sensitive windows/apps when running under DSH_CUA_CONSENT=allow.
 * Pass `{ allowSensitive: true }` ONLY when the user explicitly authorized acting on that window.
 */
export function assertSafeTarget({ appName = '', title = '', text = '', allowSensitive = false, extraPatterns = [] } = {}) {
  checkEmergencyStop();
  if (allowSensitive) return;
  const combined = `${appName}\n${title}\n${text}`;
  for (const re of [...DEFAULT_SENSITIVE_PATTERNS, ...extraPatterns]) {
    if (re.test(combined)) {
      const err = new Error(
        `SAFETY_GUARD_BLOCKED: Refused automated action on sensitive target (app=${JSON.stringify(appName)}, title=${JSON.stringify(title)}, matched=${re}). Ask the user to handle this step or explicitly confirm.`
      );
      err.code = 'SAFETY_GUARD_BLOCKED';
      throw err;
    }
  }
}

/** Sleep helper that also polls for user emergency stop. */
export async function sleep(ms) {
  const step = 100;
  let remaining = Math.max(0, ms);
  while (remaining > 0) {
    checkEmergencyStop();
    const chunk = Math.min(step, remaining);
    await new Promise(r => setTimeout(r, chunk));
    remaining -= chunk;
  }
  checkEmergencyStop();
}

// ---------------------------------------------------------------------------
// JSON-string-aware parser for Windows UIA `AccessibilityText.Format` output
// ---------------------------------------------------------------------------

function readJsonString(src, start) {
  if (src[start] !== '"') return null;
  let i = start + 1;
  while (i < src.length) {
    const ch = src[i];
    if (ch === '\\') {
      i += 2;
      continue;
    }
    if (ch === '"') {
      const slice = src.slice(start, i + 1);
      try {
        return { value: JSON.parse(slice), next: i + 1 };
      } catch {
        return { value: slice.slice(1, -1), next: i + 1 };
      }
    }
    i += 1;
  }
  return null;
}

function skipSpaces(src, i) {
  while (i < src.length && src[i] === ' ') i += 1;
  return i;
}

function readUntilBracket(src, start) {
  if (src[start] !== '[') return null;
  let i = start + 1;
  let inStr = false;
  while (i < src.length) {
    const ch = src[i];
    if (inStr) {
      if (ch === '\\') { i += 2; continue; }
      if (ch === '"') inStr = false;
    } else {
      if (ch === '"') inStr = true;
      else if (ch === ']') return { raw: src.slice(start, i + 1), next: i + 1 };
    }
    i += 1;
  }
  return null;
}

function readToken(src, start) {
  let i = start;
  while (i < src.length && src[i] !== ' ') i += 1;
  return { token: src.slice(start, i), next: i };
}

/**
 * Parse a single formatted UIA line into a structured node object.
 * Returns null for non-element lines (notices, blank lines, diff headers).
 */
export function parseTreeLine(line) {
  const m = /^( *)- \[([^\]]+)\] (\S+)(.*)$/.exec(line);
  if (!m) return null;

  const depth = Math.floor(m[1].length / 2);
  const id = m[2];
  const role = m[3];
  const rest = m[4] || '';

  const node = {
    id,
    depth,
    role,
    name: '',
    value: undefined,
    hasValue: false,
    placeholder: undefined,
    helpText: undefined,
    automationId: undefined,
    enabled: true,
    focused: false,
    selected: undefined,
    expanded: undefined,
    valueWritable: undefined,
    selectionWritable: undefined,
    selection: undefined,
    selectedText: undefined,
    patterns: [],
    bounds: undefined,
    parentId: null,
    raw: line.trim(),
  };

  let i = 0;
  while (i < rest.length) {
    i = skipSpaces(rest, i);
    if (i >= rest.length) break;

    // Leading quoted name
    if (rest[i] === '"') {
      const parsed = readJsonString(rest, i);
      if (!parsed) break;
      node.name = parsed.value;
      i = parsed.next;
      continue;
    }

    // Value assignment: `= "val"` or `= unavailable`
    if (rest.startsWith('= ', i)) {
      node.hasValue = true;
      i = skipSpaces(rest, i + 2);
      if (rest[i] === '"') {
        const parsed = readJsonString(rest, i);
        if (!parsed) break;
        node.value = parsed.value;
        i = parsed.next;
      } else {
        const tok = readToken(rest, i);
        node.value = tok.token === 'unavailable' ? undefined : tok.token;
        i = tok.next;
      }
      continue;
    }

    // Bare flags
    if (rest.startsWith('disabled', i) && (i + 8 === rest.length || rest[i + 8] === ' ')) {
      node.enabled = false;
      i += 8;
      continue;
    }
    if (rest.startsWith('focused', i) && (i + 7 === rest.length || rest[i + 7] === ' ')) {
      node.focused = true;
      i += 7;
      continue;
    }

    // Key=value fields
    const eqIdx = rest.indexOf('=', i);
    const spIdx = rest.indexOf(' ', i);
    if (eqIdx !== -1 && (spIdx === -1 || eqIdx < spIdx)) {
      const key = rest.slice(i, eqIdx);
      const valStart = eqIdx + 1;
      if (rest[valStart] === '"') {
        const parsed = readJsonString(rest, valStart);
        if (!parsed) break;
        if (key === 'placeholder') node.placeholder = parsed.value;
        else if (key === 'helpText') node.helpText = parsed.value;
        else if (key === 'automationId') node.automationId = parsed.value;
        else if (key === 'selectedText') node.selectedText = parsed.value;
        i = parsed.next;
        continue;
      }
      if (rest[valStart] === '[') {
        const br = readUntilBracket(rest, valStart);
        if (!br) break;
        try {
          const arr = JSON.parse(br.raw);
          if (key === 'patterns' && Array.isArray(arr)) node.patterns = arr;
          else if (key === 'bounds' && Array.isArray(arr) && arr.length === 4) {
            node.bounds = { x: arr[0], y: arr[1], width: arr[2], height: arr[3] };
          } else if (key === 'selection' && Array.isArray(arr) && arr.length === 2) {
            node.selection = { start: arr[0], length: arr[1] };
          }
        } catch {
          // ignore malformed bracket literal
        }
        i = br.next;
        continue;
      }
      const tok = readToken(rest, valStart);
      if (key === 'selected') node.selected = tok.token === 'true';
      else if (key === 'expanded') node.expanded = tok.token === 'true';
      else if (key === 'valueWritable') node.valueWritable = tok.token;
      else if (key === 'selectionWritable') node.selectionWritable = tok.token === 'true';
      i = tok.next;
      continue;
    }

    // Unknown token: skip safely
    const tok = readToken(rest, i);
    i = tok.next;
  }

  return node;
}

/**
 * Parse a full `getAccessibilityTree()` string into structured UIA nodes with `parentId` links.
 */
export function parseTree(treeText) {
  if (Array.isArray(treeText)) return treeText;
  if (typeof treeText !== 'string' || !treeText) return [];
  const lines = treeText.split(/\r?\n/);
  const nodes = [];
  const stack = [];
  for (const line of lines) {
    const node = parseTreeLine(line);
    if (!node) continue;
    while (stack.length > 0 && stack[stack.length - 1].depth >= node.depth) {
      stack.pop();
    }
    if (stack.length > 0) {
      node.parentId = stack[stack.length - 1].id;
    }
    stack.push(node);
    nodes.push(node);
  }
  return nodes;
}

function isRegExp(value) {
  return Object.prototype.toString.call(value) === '[object RegExp]';
}

function matchesMatcher(actual, matcher) {
  if (matcher === undefined || matcher === null) return true;
  const text = actual == null ? '' : String(actual);
  if (isRegExp(matcher)) return matcher.test(text);
  if (Array.isArray(matcher)) return matcher.some(m => matchesMatcher(text, m));
  if (typeof matcher === 'function') return Boolean(matcher(text));
  return text.toLowerCase().includes(String(matcher).toLowerCase());
}

const ACTIONABLE_PATTERNS = new Set([
  'invoke', 'toggle', 'value', 'selectionitem', 'expandcollapse', 'rangevalue', 'selection', 'legacyiaccessible',
]);

const INTERACTIVE_ROLES = new Set([
  'Button', 'Edit', 'Document', 'CheckBox', 'RadioButton', 'ComboBox',
  'Hyperlink', 'MenuItem', 'TabItem', 'ListItem', 'TreeItem', 'Slider',
  'Spinner', 'SplitButton', 'DataItem', 'Link', 'ToggleButton',
]);

function isInteractiveNode(node) {
  if (INTERACTIVE_ROLES.has(node.role)) return true;
  if (node.role === 'Text') return false; // static text labels carry Text/ScrollItem patterns
  return node.patterns.some(p => ACTIONABLE_PATTERNS.has(p.toLowerCase()));
}

/**
 * Query parsed UIA nodes (or raw tree string) with rich structured filters.
 *
 * Filter fields:
 * - role: string | RegExp | string[]
 * - name / exactName: string | RegExp
 * - automationId: string | RegExp
 * - value / placeholder / helpText: string | RegExp
 * - pattern: string | string[] (matches any listed UIA pattern, case-insensitive)
 * - enabled / focused / selected / expanded: boolean
 * - interactive: boolean (true -> actionable control or interactive role, excludes static Text labels)
 * - text: string | RegExp (searches across name, value, placeholder, helpText, automationId)
 * - predicate: (node) => boolean
 */
export function findNodes(treeOrNodes, filter = {}) {
  const nodes = parseTree(treeOrNodes);
  return nodes.filter(n => {
    if (filter.id !== undefined && n.id !== filter.id) return false;
    if (filter.role !== undefined && !matchesMatcher(n.role, filter.role)) return false;
    if (filter.exactName !== undefined && n.name !== filter.exactName) return false;
    if (filter.name !== undefined && !matchesMatcher(n.name, filter.name)) return false;
    if (filter.automationId !== undefined && !matchesMatcher(n.automationId, filter.automationId)) return false;
    if (filter.value !== undefined && !matchesMatcher(n.value, filter.value)) return false;
    if (filter.placeholder !== undefined && !matchesMatcher(n.placeholder, filter.placeholder)) return false;
    if (filter.helpText !== undefined && !matchesMatcher(n.helpText, filter.helpText)) return false;
    if (filter.enabled !== undefined && n.enabled !== filter.enabled) return false;
    if (filter.focused !== undefined && n.focused !== filter.focused) return false;
    if (filter.selected !== undefined && n.selected !== filter.selected) return false;
    if (filter.expanded !== undefined && n.expanded !== filter.expanded) return false;
    if (filter.pattern !== undefined) {
      const wanted = Array.isArray(filter.pattern) ? filter.pattern : [filter.pattern];
      const lowerPats = n.patterns.map(p => p.toLowerCase());
      if (!wanted.some(w => lowerPats.some(p => p.includes(String(w).toLowerCase())))) return false;
    }
    if (filter.interactive === true && !isInteractiveNode(n)) return false;
    if (filter.text !== undefined) {
      const hay = [n.name, n.value, n.placeholder, n.helpText, n.automationId].filter(Boolean).join(' ');
      if (!matchesMatcher(hay, filter.text)) return false;
    }
    if (typeof filter.predicate === 'function' && !filter.predicate(n)) return false;
    return true;
  });
}

/** Find a single matching node or throw a helpful diagnostic error listing top candidates. */
export function findOne(treeOrNodes, filter = {}, index = 0) {
  const matches = findNodes(treeOrNodes, filter);
  if (matches.length > index) return matches[index];
  const interactive = findNodes(treeOrNodes, { interactive: true }).slice(0, 20)
    .map(n => `[${n.id}] ${n.role} ${JSON.stringify(n.name)} patterns=${JSON.stringify(n.patterns)}`);
  throw new Error(
    `No UIA node matched filter ${JSON.stringify(filter, (_, v) => isRegExp(v) ? v.toString() : v)} (found ${matches.length}). Top interactive nodes:\n${interactive.join('\n')}`
  );
}

/** Produce a compact, high-signal summary string of a UIA tree. */
export function summarizeTree(treeOrNodes, { interactiveOnly = true, query = undefined, maxItems = 80 } = {}) {
  const filter = {};
  if (interactiveOnly) filter.interactive = true;
  if (query) filter.text = query;
  const nodes = findNodes(treeOrNodes, filter);
  const lines = nodes.slice(0, maxItems).map(n => {
    const parts = [`[${n.id}]`, n.role];
    if (!n.enabled) parts.push('disabled');
    if (n.focused) parts.push('focused');
    if (n.selected !== undefined) parts.push(`selected=${n.selected}`);
    if (n.expanded !== undefined) parts.push(`expanded=${n.expanded}`);
    if (n.name) parts.push(JSON.stringify(n.name));
    if (n.value !== undefined) parts.push(`= ${JSON.stringify(String(n.value).slice(0, 80))}`);
    if (n.automationId) parts.push(`aid=${JSON.stringify(n.automationId)}`);
    if (n.patterns.length) parts.push(`pats=[${n.patterns.join(',')}]`);
    if (n.bounds) parts.push(`@${Math.round(n.bounds.x)},${Math.round(n.bounds.y)} ${Math.round(n.bounds.width)}x${Math.round(n.bounds.height)}`);
    return parts.join(' ');
  });
  if (nodes.length > maxItems) {
    lines.push(`... (${nodes.length - maxItems} more matching nodes omitted)`);
  }
  return lines.join('\n');
}

/** Compute center [x, y] from a node's global bounds (when read with `details: true`). */
export function boundsCenter(node) {
  if (!node?.bounds) return null;
  return [
    Math.round(node.bounds.x + node.bounds.width / 2),
    Math.round(node.bounds.y + node.bounds.height / 2),
  ];
}

/**
 * Convert a UIA node's global native bounds into window-relative thousandths [0..999, 0..999]
 * suitable for `win.click(pt, { relative: true })` without requiring a screenshot.
 */
export function nodeToRelativePoint(node, winBounds) {
  const center = boundsCenter(node);
  if (!center || !winBounds || winBounds.width <= 0 || winBounds.height <= 0) return null;
  const rx = Math.round(((center[0] - winBounds.x) / winBounds.width) * 1000);
  const ry = Math.round(((center[1] - winBounds.y) / winBounds.height) * 1000);
  return [Math.max(0, Math.min(999, rx)), Math.max(0, Math.min(999, ry))];
}

/**
 * Convert a UIA node's global native bounds into screenshot-pixel coordinates [x, y]
 * matching `img` returned by `win.getScreenshot()` (handles HiDPI / longEdge downscaling).
 */
export function nodeToScreenshotPoint(node, winBounds, img) {
  const center = boundsCenter(node);
  if (!center || !winBounds || !img || winBounds.width <= 0 || winBounds.height <= 0) return null;
  const sx = Math.round(((center[0] - winBounds.x) / winBounds.width) * img.width);
  const sy = Math.round(((center[1] - winBounds.y) / winBounds.height) * img.height);
  return [Math.max(0, Math.min(img.width - 1, sx)), Math.max(0, Math.min(img.height - 1, sy))];
}

/**
 * Click a UIA node by computed coordinates (screenshot pixels if `screenshot` is supplied,
 * otherwise window-relative thousandths). Useful when direct element-id click is unsupported.
 */
export async function clickAtNode(win, node, winBounds, { screenshot = undefined, mouseButton = 'left', clickCount = 1, modifiers = undefined, useSystemInput = undefined } = {}) {
  checkEmergencyStop();
  const opts = {
    mouseButton,
    clickCount,
    ...(modifiers ? { modifiers } : {}),
    ...(useSystemInput === undefined ? {} : { useSystemInput }),
  };
  if (screenshot) {
    const pt = nodeToScreenshotPoint(node, winBounds, screenshot);
    if (!pt) throw new Error('clickAtNode: missing node.bounds or winBounds');
    return win.click(pt, opts);
  }
  const pt = nodeToRelativePoint(node, winBounds);
  if (!pt) throw new Error('clickAtNode: missing node.bounds or winBounds');
  return win.click(pt, { ...opts, relative: true });
}

/** Diff two parsed trees to see what appeared, disappeared, or changed value/state. */
export function diffNodes(beforeTree, afterTree) {
  const before = parseTree(beforeTree);
  const after = parseTree(afterTree);
  const bMap = new Map(before.map(n => [n.id, n]));
  const aMap = new Map(after.map(n => [n.id, n]));
  const added = [];
  const removed = [];
  const changed = [];
  for (const [id, n] of aMap) {
    const prev = bMap.get(id);
    if (!prev) {
      added.push({ id, role: n.role, name: n.name, value: n.value });
    } else if (
      prev.name !== n.name || prev.value !== n.value ||
      prev.enabled !== n.enabled || prev.selected !== n.selected ||
      prev.expanded !== n.expanded || prev.focused !== n.focused
    ) {
      changed.push({
        id, role: n.role, name: n.name,
        before: { name: prev.name, value: prev.value, enabled: prev.enabled, selected: prev.selected, expanded: prev.expanded },
        after: { name: n.name, value: n.value, enabled: n.enabled, selected: n.selected, expanded: n.expanded },
      });
    }
  }
  for (const [id, n] of bMap) {
    if (!aMap.has(id)) removed.push({ id, role: n.role, name: n.name });
  }
  return { added, removed, changed };
}

// ---------------------------------------------------------------------------
// High-level App / Window Discovery & Waiting Helpers
// ---------------------------------------------------------------------------

const SYSTEM_NOISE_APPS = new Set(['textinputhost', 'shellexperiencehost', 'startmenuexperiencehost', 'searchhost']);

function isWindowMinimized(bounds) {
  return Boolean(bounds && (bounds.x <= -30000 || bounds.y <= -30000));
}

/** List all running apps and their windows concurrently in one compact overview. */
export async function listDesktop(cua, { includeWindows = true, includeSystemNoise = false } = {}) {
  checkEmergencyStop();
  const rawApps = await cua.listApps();
  const apps = includeSystemNoise
    ? rawApps
    : rawApps.filter(a => !SYSTEM_NOISE_APPS.has(String(a.displayName || '').toLowerCase()));
  if (!includeWindows) return apps;

  const settled = await Promise.all(apps.map(async (appInfo) => {
    try {
      const app = await cua.getApp(appInfo.id);
      const windows = await app.getWindows();
      return {
        id: appInfo.id,
        displayName: appInfo.displayName,
        windows: windows.map(w => ({
          windowId: w.windowId,
          title: w.title,
          bounds: w.bounds,
          isOnScreen: w.isOnScreen,
          isMinimized: isWindowMinimized(w.bounds),
        })),
      };
    } catch (err) {
      return { id: appInfo.id, displayName: appInfo.displayName, error: String(err?.message || err) };
    }
  }));
  return settled;
}

/**
 * Find and bind an application and window by app name, AUMID/id, window title, or unified `query`.
 * Automatically prefers on-screen, non-minimized windows when multiple candidates match.
 * Example:
 *   const { app, win, appInfo, winInfo } = await kit.findWindow(cua, { app: /chrome/i, title: /github/i });
 *   const { app, win } = await kit.findWindow(cua, { query: /设置|Settings/i });
 */
export async function findWindow(cua, { app: appMatcher, title: titleMatcher, query = undefined, appId = undefined, allowSensitive = false, preferOnScreen = true } = {}) {
  checkEmergencyStop();
  const apps = await cua.listApps();
  const matchedApps = appId
    ? apps.filter(a => a.id === appId)
    : appMatcher
      ? apps.filter(a => matchesMatcher(a.displayName, appMatcher) || matchesMatcher(a.id, appMatcher))
      : apps.filter(a => !SYSTEM_NOISE_APPS.has(String(a.displayName || '').toLowerCase()));

  const seenWindows = [];
  const errors = [];
  const candidates = [];

  await Promise.all(matchedApps.map(async (appInfo) => {
    let app;
    try {
      app = await cua.getApp(appInfo.id);
    } catch (err) {
      errors.push({ app: appInfo.displayName, step: 'getApp', error: String(err?.message || err) });
      return;
    }
    let windows = [];
    try {
      windows = await app.getWindows();
    } catch (err) {
      errors.push({ app: appInfo.displayName, step: 'getWindows', error: String(err?.message || err) });
      return;
    }
    for (const winInfo of windows) {
      const minimized = isWindowMinimized(winInfo.bounds);
      seenWindows.push({ app: appInfo.displayName, title: winInfo.title, windowId: winInfo.windowId, isOnScreen: winInfo.isOnScreen, isMinimized: minimized });
      const titleOk = !titleMatcher || matchesMatcher(winInfo.title, titleMatcher);
      const queryOk = !query
        || matchesMatcher(appInfo.displayName, query)
        || matchesMatcher(appInfo.id, query)
        || matchesMatcher(winInfo.title, query);
      if (titleOk && queryOk) {
        const score = (preferOnScreen && winInfo.isOnScreen ? 4 : 0) + (!minimized ? 2 : 0) + (winInfo.bounds.width > 200 ? 1 : 0);
        candidates.push({ app, appInfo, winInfo, score });
      }
    }
  }));

  if (candidates.length > 0) {
    candidates.sort((a, b) => b.score - a.score);
    const best = candidates[0];
    assertSafeTarget({ appName: best.appInfo.displayName, title: best.winInfo.title, allowSensitive });
    const win = await best.app.getWindow(best.winInfo.windowId);
    return { app: best.app, win, appInfo: best.appInfo, winInfo: best.winInfo };
  }
  const allApps = apps.map(a => ({ displayName: a.displayName, id: a.id }));
  throw new Error(
    `Window not found (app=${String(appMatcher || '*')}, title=${String(titleMatcher || '*')}, query=${String(query || '*')}).`
    + `\nRunning apps: ${JSON.stringify(allApps)}`
    + `\nMatched windows: ${JSON.stringify(seenWindows.slice(0, 25))}`
    + (errors.length ? `\nErrors: ${JSON.stringify(errors)}` : '')
  );
}

/**
 * Discover and launch an app by name query (via StartApps `findApps`) or absolute `.exe` path,
 * then wait for its owning window to appear (handles Store/UWP/ApplicationFrameHost alias handoffs).
 */
export async function launchAndBind(cua, queryOrPath, { title = undefined, timeoutMs = 15000, allowSensitive = false } = {}) {
  checkEmergencyStop();
  let selector = queryOrPath;
  const queryMatchers = [];
  if (!/^[a-zA-Z]:[\\/]/.test(queryOrPath)) {
    queryMatchers.push(queryOrPath);
    const matches = await cua.findApps(queryOrPath);
    if (matches.length > 0) {
      const preferred = matches.find(m => m.isRunning) || matches[0];
      selector = preferred.id;
      if (preferred.displayName && preferred.displayName !== queryOrPath) {
        queryMatchers.push(preferred.displayName);
      }
      queryMatchers.push(preferred.id);
    }
  } else {
    const base = queryOrPath.split(/[\\/]/).pop()?.replace(/\.exe$/i, '') || queryOrPath;
    queryMatchers.push(base);
  }
  await cua.getApp(selector);
  return waitForWindow(cua, { query: queryMatchers, title, allowSensitive }, { timeoutMs });
}

/** Close a window cleanly in the background via UIA `Window.Close` (no Alt+F4 focus steal). */
export async function closeWindow(win) {
  checkEmergencyStop();
  const tree = await win.getAccessibilityTree({ maxDepth: 2, maxElements: 20 });
  const root = findNodes(tree, { role: 'Window' })[0] || parseTree(tree)[0];
  if (!root) throw new Error('closeWindow: window root node not found');
  return win.performAction(root.id, 'Window.Close');
}

/** Change window visual state ('Normal' | 'Maximized' | 'Minimized') in the background via UIA. */
export async function setWindowState(win, state) {
  checkEmergencyStop();
  const tree = await win.getAccessibilityTree({ maxDepth: 2, maxElements: 20 });
  const root = findNodes(tree, { role: 'Window' })[0] || parseTree(tree)[0];
  if (!root) throw new Error('setWindowState: window root node not found');
  return win.performAction(root.id, 'Window.SetWindowVisualState', state);
}

/** Wait until a matching window appears (useful after launching an app or opening a dialog). */
export async function waitForWindow(cua, query, { timeoutMs = 15000, intervalMs = 400 } = {}) {
  const deadline = Date.now() + timeoutMs;
  let lastErr;
  while (Date.now() <= deadline) {
    checkEmergencyStop();
    try {
      return await findWindow(cua, query);
    } catch (err) {
      if (err?.code === 'SAFETY_GUARD_BLOCKED' || err?.code === 'USER_EMERGENCY_STOP') throw err;
      lastErr = err;
    }
    await sleep(intervalMs);
  }
  throw lastErr || new Error(`Timed out waiting for window after ${timeoutMs}ms`);
}

/** Poll `win.getAccessibilityTree()` until a node matching `filter` appears. */
export async function waitForNode(win, filter, { timeoutMs = 10000, intervalMs = 350, treeOptions = {} } = {}) {
  const deadline = Date.now() + timeoutMs;
  let lastTree = '';
  while (Date.now() <= deadline) {
    checkEmergencyStop();
    lastTree = await win.getAccessibilityTree(treeOptions);
    const nodes = parseTree(lastTree);
    const matches = findNodes(nodes, filter);
    if (matches.length > 0) {
      return { node: matches[0], matches, nodes, tree: lastTree };
    }
    await sleep(intervalMs);
  }
  throw new Error(
    `Timed out after ${timeoutMs}ms waiting for node ${JSON.stringify(filter, (_, v) => isRegExp(v) ? v.toString() : v)}.\nCurrent interactive summary:\n${summarizeTree(lastTree, { maxItems: 25 })}`
  );
}

/** Poll `win.getAccessibilityTree()` until no node matches `filter`. */
export async function waitForGone(win, filter, { timeoutMs = 10000, intervalMs = 350, treeOptions = {} } = {}) {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() <= deadline) {
    checkEmergencyStop();
    const tree = await win.getAccessibilityTree(treeOptions);
    const matches = findNodes(tree, filter);
    if (matches.length === 0) return { gone: true, tree };
    await sleep(intervalMs);
  }
  throw new Error(`Timed out after ${timeoutMs}ms waiting for node to disappear`);
}

// ---------------------------------------------------------------------------
// Adaptive UIA-first Action Helpers
// ---------------------------------------------------------------------------

/**
 * Perform the least disruptive action on a UIA node (or filter):
 * 1. Try UIA `invoke()` if Invoke / Toggle / SelectionItem / ExpandCollapse pattern is present
 * 2. Try explicit `performAction` for Toggle / SelectionItem / ExpandCollapse when `invoke` reports dispatched=false
 * 3. Fall back to `win.click(node.id, { useSystemInput })` if `allowClickFallback` is true
 */
export async function smartAct(win, nodeOrFilter, {
  treeOptions = {},
  allowClickFallback = true,
  useSystemInput = undefined,
  actionPreference = ['Invoke.Invoke', 'Toggle.Toggle', 'SelectionItem.Select', 'ExpandCollapse.Expand'],
  allowSensitive = false,
} = {}) {
  checkEmergencyStop();
  let node = nodeOrFilter;
  if (!node || typeof node.id !== 'string') {
    const tree = await win.getAccessibilityTree(treeOptions);
    node = findOne(tree, nodeOrFilter);
  }
  assertSafeTarget({ text: `${node.name} ${node.helpText || ''}`, allowSensitive });

  // Step 1: default invoke()
  try {
    const res = await win.invoke(node.id);
    if (res?.dispatched) return { ok: true, route: 'invoke', result: res, node };
  } catch {
    // fall through to explicit patterns / click
  }

  // Step 2: check advertised actions
  try {
    const actions = await win.listActions(node.id);
    for (const candidate of actionPreference) {
      if (actions.includes(candidate)) {
        const res = await win.performAction(node.id, candidate);
        if (res?.dispatched) return { ok: true, route: `performAction:${candidate}`, result: res, node };
      }
    }
  } catch {
    // fall through to click
  }

  // Step 3: click fallback (background PostMessage first, or explicit useSystemInput)
  if (!allowClickFallback) {
    return { ok: false, route: 'none', node };
  }
  const clickOpts = useSystemInput === undefined ? {} : { useSystemInput };
  const res = await win.click(node.id, clickOpts);
  return { ok: Boolean(res?.dispatched), route: useSystemInput ? 'click:systemInput' : 'click:background', result: res, node };
}

/**
 * Execute a sequence of filter-based `smartAct` steps while reusing a single UIA snapshot
 * and automatically refreshing the tree ONLY if a target isn't found or a snapshot goes stale.
 * Dramatically speeds up multi-button / toolbar / form sequences.
 */
export async function actSequence(win, filters, { treeOptions = {}, delayMs = 80, allowClickFallback = true, useSystemInput = undefined, allowSensitive = false } = {}) {
  checkEmergencyStop();
  let nodes = parseTree(await win.getAccessibilityTree(treeOptions));
  const results = [];
  for (const filter of filters) {
    checkEmergencyStop();
    let target = findNodes(nodes, filter)[0];
    let refreshed = false;
    if (!target) {
      nodes = parseTree(await win.getAccessibilityTree(treeOptions));
      target = findOne(nodes, filter);
      refreshed = true;
    }
    let outcome;
    try {
      outcome = await smartAct(win, target, { allowClickFallback, useSystemInput, allowSensitive });
    } catch (err) {
      if (refreshed || err?.code === 'SAFETY_GUARD_BLOCKED' || err?.code === 'USER_EMERGENCY_STOP') throw err;
      // Retry once after refreshing snapshot (handles STALE_SNAPSHOT / ELEMENT_NOT_FOUND)
      nodes = parseTree(await win.getAccessibilityTree(treeOptions));
      target = findOne(nodes, filter);
      outcome = await smartAct(win, target, { allowClickFallback, useSystemInput, allowSensitive });
      refreshed = true;
    }
    results.push({ ok: outcome.ok, route: outcome.route, name: outcome.node.name, id: outcome.node.id, refreshed });
    if (delayMs > 0) await sleep(delayMs);
  }
  return results;
}

/**
 * Expand a menu item (via ExpandCollapse.Expand or smartAct) and immediately read
 * the expanded menu tree (`includeMenus: true`), returning the parsed nodes.
 */
export async function openMenuAndRead(win, menuFilter, { delayMs = 200, treeOptions = {} } = {}) {
  checkEmergencyStop();
  const tree = await win.getAccessibilityTree(treeOptions);
  const menu = findOne(tree, menuFilter);
  const act = await smartAct(win, menu, {
    actionPreference: ['ExpandCollapse.Expand', 'Invoke.Invoke', 'Toggle.Toggle'],
  });
  await sleep(delayMs);
  const menuTree = await win.getAccessibilityTree({ ...treeOptions, includeMenus: true });
  return { act, menu, tree: menuTree, nodes: parseTree(menuTree) };
}

/**
 * Reliable background menu command helper for WinUI/UWP/Win32 apps where PostMessage
 * shortcuts (like Ctrl+F / Ctrl+S) are ignored: expands `menuFilter` and invokes `itemFilter`.
 */
export async function invokeMenuItem(win, menuFilter, itemFilter, { delayMs = 220, treeOptions = {}, allowSensitive = false } = {}) {
  const opened = await openMenuAndRead(win, menuFilter, { delayMs, treeOptions });
  const item = findOne(opened.nodes, { role: ['MenuItem', 'Button'], ...itemFilter });
  const act = await smartAct(win, item, { allowSensitive });
  return { ok: act.ok, route: act.route, menu: opened.menu, item: act.node, result: act.result };
}

function normalizeNewlines(s) {
  return String(s ?? '').replace(/\r\n/g, '\n').replace(/\r/g, '\n');
}

async function readbackNodeValue(win, origNode, treeOptions = {}) {
  const tree = await win.getAccessibilityTree(treeOptions);
  const nodes = parseTree(tree);
  const byId = nodes.find(n => n.id === origNode.id);
  if (byId && byId.hasValue) return byId.value;
  if (origNode.automationId) {
    const byAid = nodes.find(n => n.automationId === origNode.automationId && n.hasValue);
    if (byAid) return byAid.value;
  }
  const byRoleName = nodes.find(n => n.role === origNode.role && n.name === origNode.name && n.hasValue);
  return byRoleName ? byRoleName.value : undefined;
}

/**
 * Write text to a control using the cleanest route, with post-write UIA readback verification:
 * 1. Prefer UIA `setValue()` (background, lossless, Unicode-safe, does NOT touch clipboard!)
 * 2. Fallback: click/focus the element, select all (Ctrl+A), then `paste()` (Unicode/multiline) or `typeText()` (ASCII)
 *
 * When `verify` is true (default) and the target exposes a readable Value, verifies the write
 * actually landed instead of blindly trusting `PostMessage` `dispatched: true`.
 */
export async function smartSetText(win, nodeOrFilter, text, {
  treeOptions = {},
  replace = true,
  submit = false,
  verify = true,
  preferPaste = undefined,
  useSystemInput = undefined,
  allowSensitive = false,
} = {}) {
  checkEmergencyStop();
  let node = nodeOrFilter;
  if (!node || typeof node.id !== 'string') {
    const tree = await win.getAccessibilityTree(treeOptions);
    node = findOne(tree, nodeOrFilter);
  }
  assertSafeTarget({ text: `${node.name} ${node.helpText || ''}`, allowSensitive });

  const hasNonAsciiOrMultiline = /[^\x20-\x7E]/.test(text);
  const shouldPaste = preferPaste ?? hasNonAsciiOrMultiline;
  const expectedNorm = normalizeNewlines(text);

  const checkVerified = async () => {
    if (!verify || !node.hasValue || submit) return { verified: null, actualValue: undefined };
    await sleep(160);
    const actual = await readbackNodeValue(win, node, treeOptions);
    if (actual === undefined) return { verified: null, actualValue: undefined };
    const actualNorm = normalizeNewlines(actual);
    const matched = replace ? actualNorm === expectedNorm : actualNorm.includes(expectedNorm);
    return { verified: matched, actualValue: actual };
  };

  // Step 1: UIA setValue (if replacing and Value pattern likely supported)
  const canSetValue = replace && (
    node.patterns.some(p => p.toLowerCase() === 'value') ||
    node.valueWritable === 'true' ||
    node.valueWritable === 'writable' ||
    node.role === 'Edit'
  );
  if (canSetValue && !preferPaste) {
    try {
      const res = await win.setValue(node.id, text);
      if (res?.dispatched) {
        const v = await checkVerified();
        if (v.verified !== false) {
          if (submit) {
            await win.pressKey('Return', [], useSystemInput === undefined ? undefined : { useSystemInput });
          }
          return { ok: true, verified: v.verified, route: 'setValue', touchedClipboard: false, actualValue: v.actualValue, result: res, node };
        }
      }
    } catch {
      // fall through to focus + paste/type
    }
  }

  // Step 2: Focus element via click
  const clickOpts = useSystemInput === undefined ? {} : { useSystemInput };
  await win.click(node.id, clickOpts);
  await sleep(120);

  if (replace) {
    await win.pressKey('a', ['ctrl'], useSystemInput === undefined ? undefined : { useSystemInput });
    await sleep(60);
  }

  let res;
  let route;
  if (shouldPaste) {
    res = await win.paste(text);
    route = 'paste';
  } else {
    res = await win.typeText(text);
    route = 'typeText';
  }

  const v = await checkVerified();
  const dispatched = Boolean(res?.dispatched);
  const ok = dispatched && v.verified !== false;

  if (ok && submit) {
    await sleep(80);
    await win.pressKey('Return', [], useSystemInput === undefined ? undefined : { useSystemInput });
  }
  return {
    ok,
    verified: v.verified,
    route,
    touchedClipboard: route === 'paste',
    actualValue: v.actualValue,
    ...(dispatched && v.verified === false ? { reason: 'DISPATCHED_BUT_VALUE_UNCHANGED' } : {}),
    result: res,
    node,
  };
}
