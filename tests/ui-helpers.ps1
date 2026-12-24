Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

if (-not ('TestNative' -as [type])) {
    Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class TestNative {
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X; public int Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
    [DllImport("user32.dll")] public static extern void mouse_event(uint dwFlags, uint dx, uint dy, int dwData, UIntPtr dwExtraInfo);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int idx);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool ScreenToClient(IntPtr hWnd, ref POINT p);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hWnd, ref POINT p);
}
"@
}
[TestNative]::SetProcessDpiAwarenessContext([IntPtr]::new(-4)) | Out-Null

$script:MessageTitle = 'MouseLens.MessageWindow.7f3c9a'
$script:LensTitle = 'MouseLens.LensWindow.7f3c9a'

function Get-CursorPosition {
    $p = New-Object TestNative+POINT
    [TestNative]::GetCursorPos([ref]$p) | Out-Null
    return [pscustomobject]@{ X = $p.X; Y = $p.Y }
}

function Move-CursorTo {
    param([int]$X, [int]$Y)
    [TestNative]::SetCursorPos($X, $Y) | Out-Null
    Start-Sleep -Milliseconds 60
    return Get-CursorPosition
}

function Send-KeyDown {
    param([int]$Vk)
    [TestNative]::keybd_event([byte]$Vk, 0, 0, [UIntPtr]::Zero)
}
function Send-KeyUp {
    param([int]$Vk)
    [TestNative]::keybd_event([byte]$Vk, 0, 2, [UIntPtr]::Zero)
}

function Send-Hotkey {
    param([int[]]$Vks)
    foreach ($vk in $Vks) { Send-KeyDown $vk; Start-Sleep -Milliseconds 35 }
    for ($i = $Vks.Count - 1; $i -ge 0; $i--) { Send-KeyUp $Vks[$i]; Start-Sleep -Milliseconds 25 }
}

function Send-ZoomKey {
    param([int]$Vk, [int]$Times = 1)
    for ($i = 0; $i -lt $Times; $i++) {
        Send-KeyDown $Vk
        Start-Sleep -Milliseconds 45
        Send-KeyUp $Vk
        Start-Sleep -Milliseconds 110
    }
}

function Send-Wheel {
    param([int]$Delta, [int]$Times = 1)
    for ($i = 0; $i -lt $Times; $i++) {
        [TestNative]::mouse_event(0x0800, 0, 0, $Delta, [UIntPtr]::Zero)
        Start-Sleep -Milliseconds 90
    }
}

function Send-RightWheel {
    param([int]$Delta, [int]$Times = 1)
    [TestNative]::mouse_event(0x0008, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 80
    Send-Wheel $Delta $Times
    [TestNative]::mouse_event(0x0010, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 80
}

function Send-LeftClick {
    [TestNative]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 30
    [TestNative]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 80
}

function Get-LensState {
    $h = [TestNative]::FindWindow([NullString]::Value, $script:LensTitle)
    $visible = $false
    $rect = $null
    $ex = 0L
    if ($h -ne [IntPtr]::Zero) {
        $visible = [TestNative]::IsWindowVisible($h)
        $r = New-Object TestNative+RECT
        [TestNative]::GetWindowRect($h, [ref]$r) | Out-Null
        $rect = [pscustomobject]@{ Left = $r.Left; Top = $r.Top; Right = $r.Right; Bottom = $r.Bottom; Width = ($r.Right - $r.Left); Height = ($r.Bottom - $r.Top) }
        $ex = [TestNative]::GetWindowLongPtr($h, -20).ToInt64()
    }
    return [pscustomobject]@{ Handle = $h; Visible = $visible; Rect = $rect; ExStyle = $ex; ExStyleHex = ('0x{0:X}' -f $ex) }
}

function Save-Screen {
    param([string]$Path)
    $bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = [System.Drawing.Bitmap]::new($bounds.Width, $bounds.Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.CopyFromScreen($bounds.Left, $bounds.Top, 0, 0, $bounds.Size)
    }
    finally {
        $g.Dispose()
    }
    try {
        $bmp.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $bmp.Dispose()
    }
}

function Save-ScreenCrop {
    param([string]$Path, [int]$X, [int]$Y, [int]$Width, [int]$Height)
    $bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $full = [System.Drawing.Bitmap]::new($bounds.Width, $bounds.Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($full)
    try { $g.CopyFromScreen($bounds.Left, $bounds.Top, 0, 0, $bounds.Size) } finally { $g.Dispose() }
    $x0 = [Math]::Max(0, $X); $y0 = [Math]::Max(0, $Y)
    $x1 = [Math]::Min($bounds.Width, $X + $Width); $y1 = [Math]::Min($bounds.Height, $Y + $Height)
    $w = [Math]::Max(1, $x1 - $x0); $h = [Math]::Max(1, $y1 - $y0)
    $rect = [System.Drawing.Rectangle]::new($x0, $y0, $w, $h)
    $crop = $full.Clone($rect, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try { $crop.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png) } finally { $crop.Dispose(); $full.Dispose() }
}

function Get-MouseLensLogPath {
    return (Join-Path $env:LOCALAPPDATA 'MouseLens\mouse-lens.log')
}
function Get-MouseLensSettingsPath {
    return (Join-Path $env:LOCALAPPDATA 'MouseLens\settings.ini')
}