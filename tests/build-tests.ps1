# 编译开发期自检工具（LensPreview.exe / VisualTarget.exe）。日常使用不需要运行。
# 用法：& .\tests\build-tests.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$manifest = Join-Path $root 'assets\app.manifest'
$common = @('/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001',
    '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll')

$src = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object { $_.FullName })
$previewSrc = $src + (Join-Path $PSScriptRoot 'LensPreview.cs')
& $csc @common '/main:MouseLens.LensPreviewProgram' "/win32manifest:$manifest" "/out:$(Join-Path $PSScriptRoot 'LensPreview.exe')" @previewSrc
if ($LASTEXITCODE -ne 0) { throw 'LensPreview 编译失败' }

& $csc @common '/main:VisualTarget' "/out:$(Join-Path $PSScriptRoot 'VisualTarget.exe')" (Join-Path $PSScriptRoot 'VisualTarget.cs')
if ($LASTEXITCODE -ne 0) { throw 'VisualTarget 编译失败' }

Write-Output 'Built tests\LensPreview.exe and tests\VisualTarget.exe'