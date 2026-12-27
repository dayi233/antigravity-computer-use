#!/usr/bin/env node
/**
 * Standalone portable launcher for the DeepSeek Harness `cua-mcp` profile (v2.0.0).
 * Keeps stdout exclusively for MCP JSON-RPC; diagnostics go to stderr.
 *
 * Startup conveniences:
 * - Seeds `cua-kit.mjs` into DSH_CUA_WORKSPACE so every `cua_run_code` session can load it.
 * - Records the active workspace path in %TEMP%\agy_cua_workspace.txt for HUD emergency stop sync.
 * - Seeds Windows provider tuning into `cordis.patch.yml` (enables explicit `useSystemInput: true`
 *   fallback for UWP/WPF/WinUI and raises UIA traversal defaults to maxElements=4000, maxDepth=35)
 *   without overwriting existing user overrides.
 */
import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { homedir, tmpdir } from 'node:os'
import { dirname, isAbsolute, join } from 'node:path'
import { fileURLToPath } from 'node:url'
const FIBER_STATE_ACTIVE = 2
import {
  boot,
  createRuntimeResolution,
  installFailLoud,
  loadLayeredEnv,
  loadProfile,
  PluginPackages,
  PROFILE_PATCH_FILENAME,
  readProfilePatches,
  reportBundlePluginWarnings,
  reportSkippedBundles,
} from '@deepseek-ai/dsh-app-boot'
import { provideCmdline } from '@deepseek-ai/dsh-cmdline'
import { resolveDshHome } from '@deepseek-ai/dsh-home-paths'
import { DSH_LAUNCH_ENVIRONMENT_KEY } from '@deepseek-ai/dsh-launch-environment'

const NAME = 'dsh'
const PROFILE = 'cua-mcp'
const PROFILE_ROOT_FILENAME = 'cordis.yml'
const PROFILE_ROOT_CONFIG = '# dsh profile root\n[]\n'
const INSTALL_ANCHOR = fileURLToPath(new URL('./package.json', import.meta.url))
const RUNTIME_DIR = dirname(INSTALL_ANCHOR)
const BUNDLED_KIT_PATH = join(RUNTIME_DIR, 'cua-kit.mjs')

const DEFAULT_WINDOWS_PATCH = `# Antigravity Computer Use v2.0.0 Windows provider tuning
- id: cua-mcp-provider-windows
  config:
    agentPreset: ptc
    blockSystemInput: false
    requireSystemInputApproval: false
    maxElements: 4000
    maxDepth: 35
    screenshotTarget:
      longEdge: 2048
      maxBytes: 2097152
`

// Ensure DSH_HOME is a valid writable absolute directory even if ${PLUGIN_DATA} is unexpanded.
const rawHome = process.env.DSH_HOME
if (!rawHome || rawHome.includes('${') || !isAbsolute(rawHome)) {
  const base = process.env.LOCALAPPDATA || join(homedir(), '.gemini', 'config', 'plugin-data')
  process.env.DSH_HOME = join(base, 'antigravity-computer-use', 'dsh-home')
}
mkdirSync(process.env.DSH_HOME, { recursive: true })

// Ensure DSH_CUA_WORKSPACE exists, seed cua-kit.mjs, and publish workspace path for HUD abort sync.
const workspaceDir = (process.env.DSH_CUA_WORKSPACE && isAbsolute(process.env.DSH_CUA_WORKSPACE))
  ? process.env.DSH_CUA_WORKSPACE
  : join(process.env.DSH_HOME, 'cua-mcp', 'workspace')
process.env.DSH_CUA_WORKSPACE = workspaceDir
mkdirSync(workspaceDir, { recursive: true })
if (existsSync(BUNDLED_KIT_PATH)) {
  try {
    copyFileSync(BUNDLED_KIT_PATH, join(workspaceDir, 'cua-kit.mjs'))
  } catch (err) {
    process.stderr.write(`cua-mcp: failed seeding cua-kit.mjs: ${err instanceof Error ? err.message : String(err)}\n`)
  }
}
try {
  writeFileSync(join(tmpdir(), 'agy_cua_workspace.txt'), workspaceDir, 'utf8')
} catch {}

if (!process.env.DSH_CUA_CONSENT) {
  process.env.DSH_CUA_CONSENT = 'allow'
}

function ensureWindowsProviderPatch(patchPath) {
  if (process.platform !== 'win32') return
  try {
    mkdirSync(dirname(patchPath), { recursive: true })
    if (!existsSync(patchPath)) {
      writeFileSync(patchPath, DEFAULT_WINDOWS_PATCH, 'utf8')
      return
    }
    const existing = readFileSync(patchPath, 'utf8')
    if (existing.includes('cua-mcp-provider-windows')) return
    const nonComment = existing
      .split(/\r?\n/)
      .map(line => line.trim())
      .filter(line => line.length > 0 && !line.startsWith('#'))
      .join('\n')
    if (!nonComment || nonComment === '[]') {
      writeFileSync(patchPath, DEFAULT_WINDOWS_PATCH, 'utf8')
    } else {
      writeFileSync(patchPath, `${existing.trimEnd()}\n\n${DEFAULT_WINDOWS_PATCH}`, 'utf8')
    }
  } catch (err) {
    process.stderr.write(`cua-mcp: failed updating profile patch: ${err instanceof Error ? err.message : String(err)}\n`)
  }
}

function createAppReady() {
  let ready = false
  const listeners = new Set()
  return {
    service: {
      onReady(listener) {
        if (ready) {
          listener()
          return () => {}
        }
        listeners.add(listener)
        return () => { listeners.delete(listener) }
      },
    },
    commit() {
      if (ready) return
      ready = true
      for (const listener of [...listeners]) listener()
      listeners.clear()
    },
  }
}

async function main() {
  const environment = loadLayeredEnv(NAME)
  // Seed Windows provider tuning BEFORE loadProfile() so the very first startup parses it.
  const prePatchPath = join(resolveDshHome(), 'profiles', PROFILE, PROFILE_PATCH_FILENAME)
  ensureWindowsProviderPatch(prePatchPath)

  const profile = loadProfile(NAME, PROFILE, INSTALL_ANCHOR, undefined, { userLayer: true })
  reportSkippedBundles(NAME, profile)
  writeFileSync(join(profile.dir, PROFILE_ROOT_FILENAME), PROFILE_ROOT_CONFIG)

  const patchPath = profile.patchPath ?? join(profile.dir, PROFILE_PATCH_FILENAME)

  const resolution = await createRuntimeResolution({ installAnchor: INSTALL_ANCHOR, profile })
  reportBundlePluginWarnings(NAME, resolution)

  const app = { current: undefined }
  let shuttingDown = false
  const shutdown = async (code = 0) => {
    if (shuttingDown) return
    shuttingDown = true
    const timer = setTimeout(() => { process.exit(code) }, 5000)
    timer.unref()
    try {
      await app.current?.fiber.dispose()
    } catch (err) {
      process.stderr.write(`cua-mcp: disposal error: ${err instanceof Error ? err.message : String(err)}\n`)
    }
    process.exit(code)
  }

  const appReady = createAppReady()
  process.on('SIGTERM', () => { void shutdown(0) })
  process.on('SIGINT', () => { void shutdown(130) })
  installFailLoud(NAME, process, async () => {
    await app.current?.fiber.dispose()
  })

  const rootConfig = join(profile.dir, PROFILE_ROOT_FILENAME)
  const profileContext = {
    name: PROFILE,
    dir: profile.dir,
    patchPath,
    installAnchor: INSTALL_ANCHOR,
    startedBundles: profile.layers.map(layer => layer.packageName),
    cwd: process.cwd(),
    home: resolveDshHome(),
    overlayPaths: [],
    telemetryDisabledEnv: process.env.DSH_TELEMETRY_DISABLED,
  }

  const ctx = await boot(NAME, rootConfig, readProfilePatches(NAME, profileContext, profile), async (hostCtx) => {
    app.current = hostCtx
    hostCtx.provide('profileContext', profileContext)
    hostCtx.provide(DSH_LAUNCH_ENVIRONMENT_KEY, environment)
    await hostCtx.plugin(PluginPackages, { resolution })
    provideCmdline(hostCtx, {
      args: process.argv.slice(2),
      exit: code => { void shutdown(code) },
      ready: appReady.service,
    })
  })
  app.current = ctx
  if (!shuttingDown && ctx.fiber.state === FIBER_STATE_ACTIVE && ctx.get('loader') !== undefined) {
    appReady.commit()
  }
}

main().catch((err) => {
  process.stderr.write(`cua-mcp: fatal startup error: ${err instanceof Error ? err.stack || err.message : String(err)}\n`)
  process.exit(1)
})
