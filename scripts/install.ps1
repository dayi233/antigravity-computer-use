$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

Write-Host '============================================================' -ForegroundColor Cyan
Write-Host '  Antigravity Windows Computer Use 插件 · 一键安装与自检' -ForegroundColor Cyan
Write-Host '============================================================' -ForegroundColor Cyan
Write-Host ''

$pkgRoot = Split-Path -Parent $PSScriptRoot
$srcDir = Join-Path $pkgRoot 'computer-use'
$pluginsRoot = Join-Path $env:USERPROFILE '.gemini\config\plugins'
$dstDir = Join-Path $pluginsRoot 'computer-use'

if (-not (Test-Path (Join-Path $srcDir 'plugin.json'))) {
    Write-Host '[错误] 未找到 computer-use 插件目录，请先完整解压压缩包后再运行。' -ForegroundColor Red
    exit 1
}

Write-Host "[1/3] 正在安装插件到: $dstDir" -ForegroundColor Yellow
New-Item -ItemType Directory -Force -Path $pluginsRoot | Out-Null

# 若存在旧版本先清理，避免残留旧文件
if (Test-Path $dstDir) {
    Write-Host '      检测到已安装版本，正在平滑覆盖更新...' -ForegroundColor DarkYellow
    Remove-Item -Path $dstDir -Recurse -Force
}

# 使用 robocopy 高速完整复制（避免 PowerShell Copy-Item 长路径与进度条卡顿）
$null = robocopy $srcDir $dstDir /E /NFL /NDL /NJH /NJS /NC /NS /NP
if ($LASTEXITCODE -ge 8) {
    Write-Host "[错误] 复制文件失败 (robocopy exit=$LASTEXITCODE)。请检查杀毒软件或文件占用。" -ForegroundColor Red
    exit 1
}

Write-Host '[2/3] 正在自检内置 HUD 悬浮光框组件...' -ForegroundColor Yellow
$hudExe = Join-Path $dstDir 'hooks\cua-hud.exe'
$hudOut = '{"hookEventName":"PreToolUse","toolCall":{"name":"run_command","args":{}}}' | & $hudExe
if ($hudOut -notmatch '"allow"') {
    Write-Host "[警告] HUD 钩子返回异常: $hudOut（不影响 MCP 主功能）" -ForegroundColor DarkYellow
} else {
    Write-Host '      HUD 组件自检通过。' -ForegroundColor Green
}

Write-Host '[3/3] 正在自检内置 Node 运行时与 Computer Use MCP 服务...' -ForegroundColor Yellow
$nodeExe = Join-Path $dstDir 'runtime\node\node.exe'
$runner = Join-Path $dstDir 'runtime\cua-mcp-runner.mjs'
$checkScript = @"
import { spawn } from 'node:child_process';
import { createInterface } from 'node:readline';
const p = spawn(process.execPath, [process.argv[2]], {
  stdio: ['pipe', 'pipe', 'pipe'],
  env: { ...process.env, DSH_CUA_CONSENT: 'allow' }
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
  const t = setTimeout(() => rej(new Error('timeout: ' + method)), 25000);
  pending.set(cur, m => { clearTimeout(t); res(m); });
  p.stdin.write(JSON.stringify({ jsonrpc: '2.0', id: cur, method, params }) + '\n');
});
await req('initialize', { protocolVersion: '2025-03-26', capabilities: {}, clientInfo: { name: 'installer-check', version: '1.0' } });
p.stdin.write(JSON.stringify({ jsonrpc: '2.0', method: 'notifications/initialized' }) + '\n');
const tools = await req('tools/list');
const names = (tools.result?.tools ?? []).map(t => t.name);
console.log('MCP_TOOLS=' + names.join(','));
p.stdin.end();
await new Promise(r => p.on('exit', r));
if (!names.includes('cua_run_code')) process.exit(2);
"@
$tmpCheck = Join-Path $env:TEMP 'agy_cua_install_check.mjs'
[System.IO.File]::WriteAllText($tmpCheck, $checkScript, (New-Object System.Text.UTF8Encoding($false)))
try {
    $checkOut = & $nodeExe $tmpCheck $runner 2>&1
    $checkRc = $LASTEXITCODE
} finally {
    Remove-Item $tmpCheck -Force -ErrorAction SilentlyContinue
}

if ($checkRc -ne 0) {
    Write-Host "[错误] MCP 服务自检未通过 (exit=$checkRc)：" -ForegroundColor Red
    Write-Host ($checkOut | Out-String) -ForegroundColor Red
    exit 1
}

Write-Host "      MCP 服务自检通过 ($($checkOut | Select-String 'MCP_TOOLS='))" -ForegroundColor Green
Write-Host ''
Write-Host '============================================================' -ForegroundColor Green
Write-Host '  安装与自检全部通过！' -ForegroundColor Green
Write-Host '  现在打开 Antigravity 新对话，直接说：' -ForegroundColor Green
Write-Host '  “看看我当前桌面上打开了哪些应用窗口” 即可体验！' -ForegroundColor Green
Write-Host '============================================================' -ForegroundColor Green
