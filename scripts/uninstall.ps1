$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$dstDir = Join-Path $env:USERPROFILE '.gemini\config\plugins\computer-use'
Write-Host '============================================================' -ForegroundColor Cyan
Write-Host '  卸载 Antigravity Windows Computer Use 插件' -ForegroundColor Cyan
Write-Host '============================================================' -ForegroundColor Cyan

if (Test-Path $dstDir) {
    Remove-Item -Path $dstDir -Recurse -Force
    Write-Host "[完成] 已移除插件目录: $dstDir" -ForegroundColor Green
    Write-Host '       如 Antigravity 正在运行，请在 MCP Servers 页面刷新或重启客户端。' -ForegroundColor DarkGray
} else {
    Write-Host "[提示] 未检测到已安装的插件目录: $dstDir" -ForegroundColor Yellow
}
