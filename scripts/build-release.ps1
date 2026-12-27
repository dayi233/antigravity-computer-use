<#
.SYNOPSIS
    Reproducibly builds the zero-dependency Antigravity Windows Computer Use plugin release ZIP (v2.0.0).
.DESCRIPTION
    1. Builds native .NET Framework 4.8 executables (cua-hud.exe + cua-hud-overlay.exe + cua-utils.exe).
    2. Installs the minimal @deepseek-ai/dsh-cua-mcp runtime closure via npm and bundles node.exe.
    3. Prunes debug symbols (.pdb), source maps (.map), and non-win32-x64 prebuilds.
    4. Runs HUD, cua-utils, cua-kit, and end-to-end MCP JSON-RPC smoke tests.
    5. Packages dist/antigravity-computer-use-win-x64.zip and dist/SHA256SUMS.txt.
#>
param(
    [string]$NodeExe = "",
    [string]$Version = "2.0.0"
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Split-Path -Parent $PSScriptRoot
$pluginDir = Join-Path $repoRoot 'computer-use'
$runtimeDir = Join-Path $pluginDir 'runtime'
$hooksOut = Join-Path $pluginDir 'hooks'
$distDir = Join-Path $repoRoot 'dist'

if (-not $NodeExe) {
    $nodeCmd = Get-Command node.exe -ErrorAction SilentlyContinue
    if (-not $nodeCmd) { throw 'node.exe not found in PATH. Pass -NodeExe <path-to-node24.exe>.' }
    $NodeExe = $nodeCmd.Source
}
$npmCmd = Join-Path (Split-Path -Parent $NodeExe) 'npm.cmd'
if (-not (Test-Path $npmCmd)) {
    $npmFound = Get-Command npm.cmd -ErrorAction SilentlyContinue
    if (-not $npmFound) { throw 'npm.cmd not found.' }
    $npmCmd = $npmFound.Source
}

Write-Host "[1/5] Building native HUD & utility executables (net48)..." -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $hooksOut | Out-Null
Remove-Item (Join-Path $hooksOut '*.exe'), (Join-Path $hooksOut '*.config') -Force -ErrorAction SilentlyContinue
foreach ($proj in @('src\cua-hud\CuaHud.csproj', 'src\cua-hud-overlay\CuaHudOverlay.csproj', 'src\cua-utils\CuaUtils.csproj')) {
    dotnet build (Join-Path $repoRoot $proj) -c Release -o $hooksOut --nologo
    if ($LASTEXITCODE -ne 0) { throw "Failed building $proj (exit=$LASTEXITCODE)" }
}

Write-Host "[2/5] Installing minimal cua-mcp runtime closure and bundling node.exe..." -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path (Join-Path $runtimeDir 'node') | Out-Null
Copy-Item -Force $NodeExe (Join-Path $runtimeDir 'node\node.exe')

Push-Location $runtimeDir
try {
    & $npmCmd install --omit=dev --no-audit --no-fund --ignore-scripts
    if ($LASTEXITCODE -ne 0) { throw "npm install failed (exit=$LASTEXITCODE)" }
} finally {
    Pop-Location
}

Write-Host "[3/5] Pruning debug symbols, source maps, and non-win32-x64 prebuilds..." -ForegroundColor Cyan
$nm = Join-Path $runtimeDir 'node_modules'
Get-ChildItem $nm -Recurse -File -Include '*.pdb','*.map','*.tsbuildinfo' | Remove-Item -Force
@(
    "$nm\node-pty\prebuilds\win32-arm64",
    "$nm\node-pty\prebuilds\darwin-arm64",
    "$nm\node-pty\prebuilds\darwin-x64",
    "$nm\node-pty\prebuilds\linux-arm64",
    "$nm\node-pty\prebuilds\linux-x64",
    "$nm\node-pty\deps"
) | ForEach-Object { if (Test-Path $_) { Remove-Item $_ -Recurse -Force } }

Write-Host "[4/5] Running HUD, cua-utils, cua-kit, and end-to-end MCP JSON-RPC smoke tests..." -ForegroundColor Cyan
$hudExe = Join-Path $hooksOut 'cua-hud.exe'
$utilsExe = Join-Path $hooksOut 'cua-utils.exe'

$hudOut = '{"hookEventName":"PreToolUse","toolCall":{"name":"run_command","args":{}}}' | & $hudExe
if ($hudOut -notmatch '"allow"') { throw "HUD smoke test failed: $hudOut" }

$winJson = & $utilsExe list-windows --include-popups | ConvertFrom-Json
if (-not $winJson.ok) { throw "cua-utils list-windows smoke test failed" }
Write-Host ("cua-utils list-windows OK (count=$($winJson.count))") -ForegroundColor DarkGray

$smokeScript = @"
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { createInterface } from 'node:readline';
import { existsSync, rmSync } from 'node:fs';
import { join } from 'node:path';
import { tmpdir } from 'node:os';
import { pathToFileURL } from 'node:url';

const kit = await import(pathToFileURL(process.argv[3]).href);
const sample = '- [1/2] Button focused "OK" patterns=["Invoke"] bounds=[10,20,100,40]';
const nodes = kit.parseTree(sample);
assert.equal(nodes.length, 1);
assert.equal(kit.findNodes(nodes, { name: /^ok$/i, interactive: true }).length, 1);
assert.throws(() => kit.assertSafeTarget({ appName: '1Password', title: 'Vault' }), /SAFETY_GUARD_BLOCKED/);

const testHome = join(tmpdir(), 'agy_cua_build_smoke_home_' + Date.now());
const p = spawn(process.execPath, [process.argv[2]], {
  stdio: ['pipe', 'pipe', 'pipe'],
  env: { ...process.env, DSH_HOME: testHome, DSH_CUA_CONSENT: 'allow' }
});
const rl = createInterface({ input: p.stdout });
const pending = new Map();
rl.on('line', line => {
  if (!line.trim()) return;
  try {
    const m = JSON.parse(line);
    if (m.id !== undefined && pending.has(m.id)) { pending.get(m.id)(m); pending.delete(m.id); }
  } catch {}
});
let id = 1;
const req = (method, params = {}) => new Promise((res, rej) => {
  const cur = id++;
  const t = setTimeout(() => rej(new Error('timeout: ' + method)), 45000);
  pending.set(cur, m => { clearTimeout(t); res(m); });
  p.stdin.write(JSON.stringify({ jsonrpc: '2.0', id: cur, method, params }) + '\n');
});
try {
  await req('initialize', { protocolVersion: '2025-03-26', capabilities: {}, clientInfo: { name: 'build-smoke', version: '2.0' } });
  p.stdin.write(JSON.stringify({ jsonrpc: '2.0', method: 'notifications/initialized' }) + '\n');
  const tools = await req('tools/list');
  const names = (tools.result?.tools ?? []).map(t => t.name);
  console.log('TOOLS=' + names.join(','));
  if (!names.includes('cua_run_code') || !names.includes('cua_get_api_reference')) process.exit(2);
  const ref = await req('tools/call', { name: 'cua_get_api_reference', arguments: {} });
  const refText = ref.result?.content?.[0]?.text ?? '';
  assert.ok(refText.includes('useSystemInput'), 'expected useSystemInput to be enabled');
  assert.ok(refText.includes('maxElements=4000'), 'expected maxElements=4000');
  assert.ok(existsSync(join(testHome, 'cua-mcp', 'workspace', 'cua-kit.mjs')), 'expected cua-kit.mjs seeded into workspace');
  console.log('SMOKE_V2_OK=true');
} finally {
  p.stdin.end();
  await new Promise(r => p.on('exit', r));
  rmSync(testHome, { recursive: true, force: true });
}
"@
$tmpSmoke = Join-Path $env:TEMP 'agy_cua_build_smoke.mjs'
[System.IO.File]::WriteAllText($tmpSmoke, $smokeScript, (New-Object System.Text.UTF8Encoding($false)))
try {
    & (Join-Path $runtimeDir 'node\node.exe') $tmpSmoke (Join-Path $runtimeDir 'cua-mcp-runner.mjs') (Join-Path $runtimeDir 'cua-kit.mjs')
    if ($LASTEXITCODE -ne 0) { throw "MCP smoke test failed (exit=$LASTEXITCODE)" }
} finally {
    Remove-Item $tmpSmoke -Force -ErrorAction SilentlyContinue
}

Write-Host "[5/5] Packaging release ZIP and SHA256SUMS.txt..." -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $distDir | Out-Null
$stage = Join-Path $env:TEMP 'antigravity-computer-use-win-x64'
Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $stage | Out-Null

$null = robocopy $pluginDir (Join-Path $stage 'computer-use') /E /NFL /NDL /NJH /NJS /NC /NS /NP
if ($LASTEXITCODE -ge 8) { throw "robocopy failed (exit=$LASTEXITCODE)" }
New-Item -ItemType Directory -Force -Path (Join-Path $stage 'scripts') | Out-Null
Copy-Item (Join-Path $repoRoot 'scripts\install.ps1'), (Join-Path $repoRoot 'scripts\uninstall.ps1') (Join-Path $stage 'scripts\')
Copy-Item (Join-Path $repoRoot '一键安装到Antigravity.bat'), (Join-Path $repoRoot '卸载插件.bat'), (Join-Path $repoRoot '使用说明.txt'), (Join-Path $repoRoot 'LICENSE'), (Join-Path $repoRoot 'THIRD_PARTY_NOTICES.md'), (Join-Path $repoRoot 'SECURITY.md') $stage

$zipName = "antigravity-computer-use-win-x64.zip"
$zipPath = Join-Path $distDir $zipName
Remove-Item $zipPath -Force -ErrorAction SilentlyContinue
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $true)
Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue

$hash = (Get-FileHash -Path $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$sumPath = Join-Path $distDir 'SHA256SUMS.txt'
[System.IO.File]::WriteAllText($sumPath, "$hash  $zipName`n", (New-Object System.Text.UTF8Encoding($false)))

$mb = [math]::Round((Get-Item $zipPath).Length / 1MB, 2)
Write-Host "Release v$Version built: $zipPath ($mb MB)" -ForegroundColor Green
Write-Host "SHA256: $hash" -ForegroundColor Green
