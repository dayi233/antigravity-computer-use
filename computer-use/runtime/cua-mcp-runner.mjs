#!/usr/bin/env node
/**
 * Standalone portable launcher for the DeepSeek Harness `cua-mcp` profile.
 * Keeps stdout exclusively for MCP JSON-RPC; diagnostics go to stderr.
 */
import { mkdirSync, writeFileSync } from 'node:fs'
import { homedir } from 'node:os'
import { isAbsolute, join } from 'node:path'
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

// Ensure DSH_HOME is a valid writable absolute directory even if ${PLUGIN_DATA} is unexpanded.
const rawHome = process.env.DSH_HOME
if (!rawHome || rawHome.includes('${') || !isAbsolute(rawHome)) {
  const base = process.env.LOCALAPPDATA || join(homedir(), '.gemini', 'config', 'plugin-data')
  process.env.DSH_HOME = join(base, 'antigravity-computer-use', 'dsh-home')
}
mkdirSync(process.env.DSH_HOME, { recursive: true })

if (!process.env.DSH_CUA_CONSENT) {
  process.env.DSH_CUA_CONSENT = 'allow'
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
  const profile = loadProfile(NAME, PROFILE, INSTALL_ANCHOR, undefined, { userLayer: true })
  reportSkippedBundles(NAME, profile)
  writeFileSync(join(profile.dir, PROFILE_ROOT_FILENAME), PROFILE_ROOT_CONFIG)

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
    patchPath: profile.patchPath ?? join(profile.dir, PROFILE_PATCH_FILENAME),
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
