param(
    [switch]$NoClean
)

$ErrorActionPreference = 'Stop'
$ProjectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location -LiteralPath $ProjectRoot

$Csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $Csc)) {
    throw "未找到 .NET Framework 4.x 编译器：$Csc"
}

$AssetsDir = Join-Path $ProjectRoot 'assets'
$SrcDir = Join-Path $ProjectRoot 'src'
$Manifest = Join-Path $AssetsDir 'app.manifest'
$IconPath = Join-Path $AssetsDir 'app.ico'
$OutExe = Join-Path $ProjectRoot '鼠标放大镜.exe'

Add-Type -AssemblyName System.Drawing

function New-RoundedRectPath {
    param([System.Drawing.RectangleF]$Rect, [single]$Radius)
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $max = [Math]::Min($Rect.Width, $Rect.Height) / 2.0
    if ($Radius -gt $max) { $Radius = [single]$max }
    $d = [single]($Radius * 2.0)
    $path.AddArc($Rect.X, $Rect.Y, $d, $d, 180, 90)
    $path.AddArc($Rect.Right - $d, $Rect.Y, $d, $d, 270, 90)
    $path.AddArc($Rect.Right - $d, $Rect.Bottom - $d, $d, $d, 0, 90)
    $path.AddArc($Rect.X, $Rect.Bottom - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-IconPngBytes {
    param([int]$Size)
    $bmp = [System.Drawing.Bitmap]::new($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.Clear([System.Drawing.Color]::Transparent)
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality

        $inset = [single]($Size * 0.055)
        $bg = [System.Drawing.RectangleF]::new($inset, $inset, ($Size - $inset * 2), ($Size - $inset * 2))
        $radius = [single]($Size * 0.24)
        $tilePath = New-RoundedRectPath -Rect $bg -Radius $radius
        $p1 = [System.Drawing.PointF]::new($bg.Left, $bg.Top)
        $p2 = [System.Drawing.PointF]::new($bg.Right, $bg.Bottom)
        $c1 = [System.Drawing.Color]::FromArgb(255, 59, 130, 246)
        $c2 = [System.Drawing.Color]::FromArgb(255, 29, 78, 216)
        $brush = [System.Drawing.Drawing2D.LinearGradientBrush]::new($p1, $p2, $c1, $c2)
        $g.FillPath($brush, $tilePath)
        $brush.Dispose()
        $tilePath.Dispose()

        $glossRect = [System.Drawing.RectangleF]::new(
            ($inset + $Size * 0.04), ($inset + $Size * 0.035),
            ($Size - $inset * 2 - $Size * 0.08), ($Size * 0.42))
        $glossPath = New-RoundedRectPath -Rect $glossRect -Radius ([single]($radius * 0.8))
        $glossBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(26, 255, 255, 255))
        $g.FillPath($glossBrush, $glossPath)
        $glossBrush.Dispose()
        $glossPath.Dispose()

        $cx = [single]($Size * 0.43)
        $cy = [single]($Size * 0.42)
        $r = [single]($Size * 0.205)

        $handlePen = [System.Drawing.Pen]::new([System.Drawing.Color]::White, [single]($Size * 0.115))
        $handlePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $handlePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $g.DrawLine($handlePen, [single]($cx + $r * 0.73), [single]($cy + $r * 0.73), [single]($Size * 0.79), [single]($Size * 0.79))
        $handlePen.Dispose()

        $glassBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(72, 255, 255, 255))
        $g.FillEllipse($glassBrush, [single]($cx - $r), [single]($cy - $r), [single]($r * 2), [single]($r * 2))
        $glassBrush.Dispose()

        $ringPen = [System.Drawing.Pen]::new([System.Drawing.Color]::White, [single]($Size * 0.09))
        $g.DrawEllipse($ringPen, [single]($cx - $r), [single]($cy - $r), [single]($r * 2), [single]($r * 2))
        $ringPen.Dispose()

        $glintPen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(190, 255, 255, 255), [single]($Size * 0.045))
        $glintPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $glintPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $g.DrawArc($glintPen, [single]($cx - $r * 0.52), [single]($cy - $r * 0.52), [single]($r * 1.04), [single]($r * 1.04), 200, 62)
        $glintPen.Dispose()
    }
    finally {
        $g.Dispose()
    }

    $ms = [System.IO.MemoryStream]::new()
    try {
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        return $ms.ToArray()
    }
    finally {
        $ms.Dispose()
        $bmp.Dispose()
    }
}

function New-AppIconFile {
    param([string]$Path)
    $sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
    $images = @()
    foreach ($s in $sizes) {
        $images += ,@($s, (New-IconPngBytes -Size $s))
    }

    $stream = [System.IO.MemoryStream]::new()
    $writer = [System.IO.BinaryWriter]::new($stream)
    try {
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]$images.Count)
        $offset = 6 + 16 * $images.Count
        foreach ($entry in $images) {
            $s = [int]$entry[0]
            $bytes = [byte[]]$entry[1]
            $dim = if ($s -ge 256) { [byte]0 } else { [byte]$s }
            $writer.Write($dim)
            $writer.Write($dim)
            $writer.Write([byte]0)
            $writer.Write([byte]0)
            $writer.Write([uint16]1)
            $writer.Write([uint16]32)
            $writer.Write([uint32]$bytes.Length)
            $writer.Write([uint32]$offset)
            $offset += $bytes.Length
        }
        foreach ($entry in $images) {
            $writer.Write([byte[]]$entry[1])
        }
        $writer.Flush()
        [System.IO.File]::WriteAllBytes($Path, $stream.ToArray())
    }
    finally {
        $writer.Dispose()
        $stream.Dispose()
    }
}

New-Item -ItemType Directory -Force -Path $AssetsDir | Out-Null
New-AppIconFile -Path $IconPath

$sources = @(Get-ChildItem -LiteralPath $SrcDir -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
if ($sources.Count -eq 0) {
    throw "src 目录下没有 C# 源文件。"
}

$FrameworkDir = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$UiaClient = Join-Path $FrameworkDir 'WPF\UIAutomationClient.dll'
$UiaTypes = Join-Path $FrameworkDir 'WPF\UIAutomationTypes.dll'
$WindowsBase = Join-Path $FrameworkDir 'WPF\WindowsBase.dll'
if (-not (Test-Path -LiteralPath $UiaClient) -or -not (Test-Path -LiteralPath $UiaTypes) -or -not (Test-Path -LiteralPath $WindowsBase)) {
    throw "未找到 UI Automation 程序集：$UiaClient / $UiaTypes / $WindowsBase"
}

$cscArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    '/codepage:65001',
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    "/r:$UiaClient",
    "/r:$UiaTypes",
    "/r:$WindowsBase",
    "/win32manifest:$Manifest",
    "/win32icon:$IconPath",
    "/out:$OutExe"
) + $sources

Write-Host "Compiling with $Csc"
& $Csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "编译失败，退出码 $LASTEXITCODE"
}
if (-not (Test-Path -LiteralPath $OutExe)) {
    throw "编译命令结束但未生成 $OutExe"
}

$file = Get-Item -LiteralPath $OutExe
$hash = (Get-FileHash -LiteralPath $OutExe -Algorithm SHA256).Hash
Write-Host ("Built: {0}" -f $file.FullName)
Write-Host ("Size:  {0} bytes" -f $file.Length)
Write-Host ("SHA256: {0}" -f $hash)
Write-Host ("Time:  {0:yyyy-MM-dd HH:mm:ss}" -f $file.LastWriteTime)