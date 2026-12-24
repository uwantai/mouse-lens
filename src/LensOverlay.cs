using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MouseLens
{
    internal sealed class LensOverlay : IDisposable
    {
        private const int ShadowPadLogical = 24;
        private const double ZoomBadgeDurationMs = 1150.0;
        private const double ZoomBadgeFadeMs = 220.0;

        private const int ZoneNone = 0;
        private const int ZoneCircle = 1;
        private const int ZoneLeft = 2;
        private const int ZoneRight = 4;
        private const int ZoneTop = 8;
        private const int ZoneBottom = 16;

        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly LensWindow _window;
        private readonly StringFormat _textFormat;

        private GraphicsPath _shapePath;
        private RectangleF _shapeRect;
        private Bitmap _surface;
        private IntPtr _dibBitmap = IntPtr.Zero;
        private IntPtr _dibDc = IntPtr.Zero;
        private IntPtr _dibOldBitmap = IntPtr.Zero;
        private IntPtr _dibBits = IntPtr.Zero;
        private Bitmap _shadowLayer;
        private Bitmap _normalBorderLayer;
        private Bitmap _frozenBorderLayer;
        private Bitmap _capture;
        private Font _zoomFont;
        private Font _frozenFont;
        private Font _errorFont;

        // Logical (96-DPI) pixels. Circle uses equal width/height; rounded rectangle can stretch freely.
        private int _lensWidth;
        private int _lensHeight;
        private float _renderScale = 1f;
        private int _physicalLensWidth;
        private int _physicalLensHeight;
        private int _shadowPad;
        private int _windowWidth;
        private int _windowHeight;
        private LensShape _shape;
        private double _zoom;
        private double _minZoom;
        private double _maxZoom;

        private bool _visible;
        private bool _frozen;
        private DateTime _zoomBadgeUntil = DateTime.MinValue;
        private long _lastTopmostMs = -10000;
        private bool _captureFailed;
        private bool _presentErrorLogged;
        private bool _disposed;

        // On-screen appearance editing (settings dialog live preview): pinned lens with draggable edges.
        private bool _editMode;
        private int _previewLeft;
        private int _previewTop;
        private Native.RECT _previewWork;
        private int _dragZone;
        private int _dragStartCursorX;
        private int _dragStartCursorY;
        private int _dragStartLeft;
        private int _dragStartTop;
        private int _dragStartPhysWidth;
        private int _dragStartPhysHeight;
        private int _dragStartLensWidth;
        private int _dragStartLensHeight;
        private int _dragCenterX;
        private int _dragCenterY;
        private double _dragVecX;
        private double _dragVecY;

        public event Action<double> ZoomChanged;
        public event Action<int, int> PreviewSizeChanged;

        public LensOverlay(double minZoom, double maxZoom, double zoom, int lensWidth, int lensHeight, LensShape shape)
        {
            _minZoom = minZoom;
            _maxZoom = maxZoom;
            _zoom = zoom;
            _lensWidth = AppSettings.ClampLensSide(lensWidth);
            _lensHeight = AppSettings.ClampLensSide(lensHeight);
            _shape = shape;
            if (_shape == LensShape.Circle) _lensHeight = _lensWidth;

            _textFormat = (StringFormat)StringFormat.GenericTypographic.Clone();
            _textFormat.FormatFlags |= StringFormatFlags.NoWrap;
            _textFormat.Trimming = StringTrimming.None;

            uint exStyle = (uint)(Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW |
                                  Native.WS_EX_TOPMOST | Native.WS_EX_NOACTIVATE);
            _window = new LensWindow(this, unchecked((uint)Native.WS_POPUP), exStyle, 64, 64);
            if (_window.Handle == IntPtr.Zero)
            {
                throw new InvalidOperationException("无法创建放大镜窗口。");
            }

            RebuildResources(1f);
        }

        public IntPtr Handle { get { return _window.Handle; } }
        public bool Visible { get { return _visible; } }
        public bool Frozen { get { return _frozen; } }
        public bool EditMode { get { return _editMode; } }
        public double Zoom { get { return _zoom; } }
        public int LensWidth { get { return _lensWidth; } }
        public int LensHeight { get { return _lensHeight; } }
        public LensShape Shape { get { return _shape; } }

        public void ShowAtCursor()
        {
            if (_disposed) return;
            _editMode = false;
            SetInteractive(false);
            _visible = true;
            _frozen = false;
            _zoomBadgeUntil = DateTime.UtcNow.AddMilliseconds(1000.0);
            RenderFrame();
            Native.ShowWindow(_window.Handle, Native.SW_SHOWNOACTIVATE);
            Native.SetWindowPos(_window.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            _lastTopmostMs = _clock.ElapsedMilliseconds;
        }

        public void Hide()
        {
            if (_disposed) return;
            _editMode = false;
            _dragZone = ZoneNone;
            Native.ReleaseCapture();
            SetInteractive(false);
            _visible = false;
            _frozen = false;
            _zoomBadgeUntil = DateTime.MinValue;
            Native.ShowWindow(_window.Handle, Native.SW_HIDE);
        }

        /// <summary>Returns the new frozen state.</summary>
        public bool ToggleFreeze()
        {
            if (!_visible || _editMode) return false;
            _frozen = !_frozen;
            if (_frozen)
            {
                // The paint timer stops while frozen, so do not leave a transient zoom badge on screen.
                _zoomBadgeUntil = DateTime.MinValue;
            }
            RenderFrame();
            return _frozen;
        }

        public void Configure(double minZoom, double maxZoom, double zoom, int lensWidth, int lensHeight, LensShape shape)
        {
            if (_disposed) return;
            lensWidth = AppSettings.ClampLensSide(lensWidth);
            lensHeight = AppSettings.ClampLensSide(lensHeight);
            if (shape == LensShape.Circle) lensHeight = lensWidth;

            bool appearanceChanged = lensWidth != _lensWidth || lensHeight != _lensHeight || shape != _shape;
            _minZoom = minZoom;
            _maxZoom = maxZoom;
            if (appearanceChanged)
            {
                _lensWidth = lensWidth;
                _lensHeight = lensHeight;
                _shape = shape;
                RebuildResources(_renderScale);
            }

            double clamped = AppSettings.SnapZoom(zoom);
            if (clamped < _minZoom) clamped = _minZoom;
            if (clamped > _maxZoom) clamped = _maxZoom;
            _zoom = clamped;

            if (_visible)
            {
                if (!_editMode) _frozen = false;
                RenderFrame();
            }
        }

        public void AdjustZoom(int steps)
        {
            if (_disposed || !_visible || _frozen || _editMode || steps == 0) return;

            double target = _zoom + steps * AppSettings.ZoomStep;
            if (target < _minZoom) target = _minZoom;
            if (target > _maxZoom) target = _maxZoom;
            target = AppSettings.SnapZoom(target);
            if (target < _minZoom) target = _minZoom;
            if (target > _maxZoom) target = _maxZoom;

            bool changed = Math.Abs(target - _zoom) > 0.0001;
            if (changed)
            {
                _zoom = target;
            }
            _zoomBadgeUntil = DateTime.UtcNow.AddMilliseconds(ZoomBadgeDurationMs);
            RenderFrame();
            if (changed && ZoomChanged != null)
            {
                ZoomChanged(_zoom);
            }
        }

        public void Tick()
        {
            if (_disposed || !_visible || _frozen || _editMode) return;
            RenderFrame();
        }

        public void ForceRender()
        {
            if (_disposed || !_visible) return;
            RenderFrame();
        }

        // ---------- On-screen appearance preview / drag-resize ----------

        public void BeginAppearancePreview(LensShape shape, int lensWidth, int lensHeight, Rectangle avoidScreenRect)
        {
            if (_disposed) return;
            Native.ReleaseCapture();
            _dragZone = ZoneNone;
            _editMode = true;
            _visible = true;
            _frozen = false;
            _zoomBadgeUntil = DateTime.MinValue;

            _shape = shape == LensShape.RoundedRect ? LensShape.RoundedRect : LensShape.Circle;
            _lensWidth = AppSettings.ClampLensSide(lensWidth);
            _lensHeight = AppSettings.ClampLensSide(lensHeight);
            if (_shape == LensShape.Circle) _lensHeight = _lensWidth;

            Native.POINT center;
            center.X = avoidScreenRect.Left + avoidScreenRect.Width / 2;
            center.Y = avoidScreenRect.Top + avoidScreenRect.Height / 2;
            float scale;
            _previewWork = GetMonitorWork(center, out scale);
            RebuildResources(scale);
            PlacePreviewInFreeArea(avoidScreenRect);

            SetInteractive(true);
            RenderFrame();
            Native.ShowWindow(_window.Handle, Native.SW_SHOWNOACTIVATE);
            Native.SetWindowPos(_window.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            _lastTopmostMs = _clock.ElapsedMilliseconds;
            Logger.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Lens preview shown: {0}x{1}, shape={2}, scale={3:0.##}", _lensWidth, _lensHeight, _shape, _renderScale));
        }

        public void SetEditAppearance(LensShape shape, int lensWidth, int lensHeight)
        {
            if (_disposed || !_editMode) return;
            shape = shape == LensShape.RoundedRect ? LensShape.RoundedRect : LensShape.Circle;
            lensWidth = AppSettings.ClampLensSide(lensWidth);
            lensHeight = AppSettings.ClampLensSide(lensHeight);
            if (shape == LensShape.Circle)
            {
                int diameter = Math.Max(lensWidth, lensHeight);
                lensWidth = AppSettings.ClampLensSide(diameter);
                lensHeight = lensWidth;
            }
            if (shape == _shape && lensWidth == _lensWidth && lensHeight == _lensHeight) return;

            int centerX = _previewLeft + _physicalLensWidth / 2;
            int centerY = _previewTop + _physicalLensHeight / 2;
            _shape = shape;
            _lensWidth = lensWidth;
            _lensHeight = lensHeight;
            RebuildResources(_renderScale);
            _previewLeft = centerX - _physicalLensWidth / 2;
            _previewTop = centerY - _physicalLensHeight / 2;
            ClampPreviewToWork();
            RenderFrame();
            FirePreviewSizeChanged();
        }

        public void EndAppearancePreview()
        {
            if (_disposed || !_editMode) return;
            _dragZone = ZoneNone;
            Native.ReleaseCapture();
            _editMode = false;
            SetInteractive(false);
            _visible = false;
            _frozen = false;
            _zoomBadgeUntil = DateTime.MinValue;
            Native.ShowWindow(_window.Handle, Native.SW_HIDE);
            Logger.Info("Lens preview closed.");
        }

        private void PlacePreviewInFreeArea(Rectangle avoidScreenRect)
        {
            int gap = Math.Max(12, (int)Math.Round(20f * _renderScale));
            int windowWidth = _physicalLensWidth + _shadowPad * 2;
            int leftAreaStart = _previewWork.Left;
            int leftAreaEnd = avoidScreenRect.Left - gap;
            int rightAreaStart = avoidScreenRect.Right + gap;
            int rightAreaEnd = _previewWork.Right;

            int leftAvail = leftAreaEnd - leftAreaStart;
            int rightAvail = rightAreaEnd - rightAreaStart;
            int areaLeft;
            int areaRight;
            bool fitsLeft = leftAvail >= windowWidth;
            bool fitsRight = rightAvail >= windowWidth;
            if (fitsLeft && (!fitsRight || leftAvail >= rightAvail))
            {
                areaLeft = leftAreaStart;
                areaRight = leftAreaEnd;
            }
            else if (fitsRight)
            {
                areaLeft = rightAreaStart;
                areaRight = rightAreaEnd;
            }
            else
            {
                // Very small screen: use the whole work area; the preview stays usable.
                areaLeft = _previewWork.Left;
                areaRight = _previewWork.Right;
            }

            int centerX = (areaLeft + areaRight) / 2;
            int centerY = (_previewWork.Top + _previewWork.Bottom) / 2;
            _previewLeft = centerX - _physicalLensWidth / 2;
            _previewTop = centerY - _physicalLensHeight / 2;
            ClampPreviewToWork();
        }

        private void ClampPreviewToWork()
        {
            int minLeft = _previewWork.Left;
            int maxLeft = _previewWork.Right - _physicalLensWidth;
            if (maxLeft < minLeft) _previewLeft = (_previewWork.Left + _previewWork.Right - _physicalLensWidth) / 2;
            else if (_previewLeft < minLeft) _previewLeft = minLeft;
            else if (_previewLeft > maxLeft) _previewLeft = maxLeft;

            int minTop = _previewWork.Top;
            int maxTop = _previewWork.Bottom - _physicalLensHeight;
            if (maxTop < minTop) _previewTop = (_previewWork.Top + _previewWork.Bottom - _physicalLensHeight) / 2;
            else if (_previewTop < minTop) _previewTop = minTop;
            else if (_previewTop > maxTop) _previewTop = maxTop;
        }

        private void FirePreviewSizeChanged()
        {
            if (PreviewSizeChanged != null)
            {
                PreviewSizeChanged(_lensWidth, _lensHeight);
            }
        }

        private int HitZoneAtScreen(int screenX, int screenY)
        {
            if (!_editMode) return ZoneNone;
            int tol = Math.Max(10, (int)Math.Round(16f * _renderScale));
            int x = screenX - _previewLeft;
            int y = screenY - _previewTop;
            int w = _physicalLensWidth;
            int h = _physicalLensHeight;

            if (_shape == LensShape.Circle)
            {
                double cx = w / 2.0;
                double cy = h / 2.0;
                double dx = x - cx;
                double dy = y - cy;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                double radius = w / 2.0;
                return Math.Abs(dist - radius) <= tol ? ZoneCircle : ZoneNone;
            }

            if (x < -tol || x > w + tol || y < -tol || y > h + tol) return ZoneNone;

            // Rounded-rect corner control points sit inset along the corner arc; outside the
            // straight edge band at large sizes. Give each handle its own hit circle so the
            // visible white dot is always draggable.
            float cornerRadius = Math.Min(w, h) * 0.16f;
            float q = cornerRadius * (1f - 0.70710678f);
            float handleHit = 18f * _renderScale;
            int corner = ZoneNone;
            if (Near(x, y, q, q, handleHit)) corner = ZoneLeft | ZoneTop;
            else if (Near(x, y, w - q, q, handleHit)) corner = ZoneRight | ZoneTop;
            else if (Near(x, y, q, h - q, handleHit)) corner = ZoneLeft | ZoneBottom;
            else if (Near(x, y, w - q, h - q, handleHit)) corner = ZoneRight | ZoneBottom;
            if (corner != ZoneNone) return corner;

            int zone = ZoneNone;
            if (x <= tol) zone |= ZoneLeft;
            if (x >= w - tol) zone |= ZoneRight;
            if (y <= tol) zone |= ZoneTop;
            if (y >= h - tol) zone |= ZoneBottom;
            return zone;
        }

        private static bool Near(float x, float y, float tx, float ty, float radius)
        {
            float dx = x - tx;
            float dy = y - ty;
            return dx * dx + dy * dy <= radius * radius;
        }

        private int NchTest(IntPtr lParam)
        {
            if (!_editMode) return Native.HTTRANSPARENT;
            long value = lParam.ToInt64();
            int sx = (short)(value & 0xFFFF);
            int sy = (short)((value >> 16) & 0xFFFF);
            return HitZoneAtScreen(sx, sy) != ZoneNone ? Native.HTCLIENT : Native.HTTRANSPARENT;
        }

        private bool UpdatePreviewCursor()
        {
            if (!_editMode) return false;
            Native.POINT p;
            if (!Native.GetCursorPos(out p)) return false;
            int zone = HitZoneAtScreen(p.X, p.Y);
            if (zone == ZoneNone) return false;
            Cursor cursor;
            if (zone == ZoneCircle)
            {
                cursor = Cursors.SizeNWSE;
            }
            else
            {
                bool horiz = (zone & (ZoneLeft | ZoneRight)) != 0;
                bool vert = (zone & (ZoneTop | ZoneBottom)) != 0;
                if (horiz && vert)
                {
                    bool nwse = ((zone & ZoneLeft) != 0) == ((zone & ZoneTop) != 0);
                    cursor = nwse ? Cursors.SizeNWSE : Cursors.SizeNESW;
                }
                else if (horiz)
                {
                    cursor = Cursors.SizeWE;
                }
                else
                {
                    cursor = Cursors.SizeNS;
                }
            }
            Native.SetCursor(cursor.Handle);
            return true;
        }

        private bool HandleMouseDown()
        {
            if (!_editMode) return false;
            Native.POINT p;
            if (!Native.GetCursorPos(out p)) return false;
            int zone = HitZoneAtScreen(p.X, p.Y);
            if (zone == ZoneNone) return false;

            _dragZone = zone;
            _dragStartCursorX = p.X;
            _dragStartCursorY = p.Y;
            _dragStartLeft = _previewLeft;
            _dragStartTop = _previewTop;
            _dragStartPhysWidth = _physicalLensWidth;
            _dragStartPhysHeight = _physicalLensHeight;
            _dragStartLensWidth = _lensWidth;
            _dragStartLensHeight = _lensHeight;
            _dragCenterX = _previewLeft + _physicalLensWidth / 2;
            _dragCenterY = _previewTop + _physicalLensHeight / 2;
            _dragVecX = p.X - _dragCenterX;
            _dragVecY = p.Y - _dragCenterY;
            Native.SetCapture(_window.Handle);
            return true;
        }

        private bool HandleMouseMove()
        {
            if (!_editMode || _dragZone == ZoneNone) return false;
            Native.POINT p;
            if (Native.GetCursorPos(out p)) ApplyDrag(p);
            return true;
        }

        private bool HandleMouseUp()
        {
            if (!_editMode || _dragZone == ZoneNone) return false;
            Native.POINT p;
            if (Native.GetCursorPos(out p)) ApplyDrag(p);
            _dragZone = ZoneNone;
            Native.ReleaseCapture();
            Logger.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Lens preview resized: {0}x{1}, shape={2}", _lensWidth, _lensHeight, _shape));
            return true;
        }

        private void ApplyDrag(Native.POINT cursor)
        {
            float scale = _renderScale;
            if (scale < 0.5f) scale = 1f;
            int dx = cursor.X - _dragStartCursorX;
            int dy = cursor.Y - _dragStartCursorY;

            if (_shape == LensShape.Circle)
            {
                double len = Math.Sqrt(_dragVecX * _dragVecX + _dragVecY * _dragVecY);
                if (len < 1.0) len = 1.0;
                double projection = (dx * _dragVecX + dy * _dragVecY) / len;
                int target = (int)Math.Round(_dragStartLensWidth + (2.0 * projection) / scale);
                target = AppSettings.ClampLensSide(target);
                if (target == _lensWidth && target == _lensHeight) return;
                _lensWidth = target;
                _lensHeight = target;
                RebuildResources(scale);
                _previewLeft = _dragCenterX - _physicalLensWidth / 2;
                _previewTop = _dragCenterY - _physicalLensHeight / 2;
                RenderFrame();
                FirePreviewSizeChanged();
                return;
            }

            int right = _dragStartLeft + _dragStartPhysWidth;
            int bottom = _dragStartTop + _dragStartPhysHeight;
            int left = _dragStartLeft;
            int top = _dragStartTop;
            int newRight = right;
            int newBottom = bottom;
            int minPhys = Math.Max(1, (int)Math.Round(AppSettings.MinLensSide * scale));
            int maxPhys = Math.Max(minPhys, (int)Math.Round(AppSettings.MaxLensSide * scale));

            if ((_dragZone & ZoneLeft) != 0)
            {
                left = _dragStartLeft + dx;
                if (left > right - minPhys) left = right - minPhys;
                if (left < right - maxPhys) left = right - maxPhys;
            }
            if ((_dragZone & ZoneRight) != 0)
            {
                newRight = right + dx;
                if (newRight < left + minPhys) newRight = left + minPhys;
                if (newRight > left + maxPhys) newRight = left + maxPhys;
            }
            if ((_dragZone & ZoneTop) != 0)
            {
                top = _dragStartTop + dy;
                if (top > bottom - minPhys) top = bottom - minPhys;
                if (top < bottom - maxPhys) top = bottom - maxPhys;
            }
            if ((_dragZone & ZoneBottom) != 0)
            {
                newBottom = bottom + dy;
                if (newBottom < top + minPhys) newBottom = top + minPhys;
                if (newBottom > top + maxPhys) newBottom = top + maxPhys;
            }

            int targetW = AppSettings.ClampLensSide((int)Math.Round((double)(newRight - left) / scale));
            int targetH = AppSettings.ClampLensSide((int)Math.Round((double)(newBottom - top) / scale));
            if (targetW == _lensWidth && targetH == _lensHeight) return;

            _lensWidth = targetW;
            _lensHeight = targetH;
            RebuildResources(scale);
            if ((_dragZone & ZoneLeft) != 0) _previewLeft = right - _physicalLensWidth;
            else _previewLeft = left;
            if ((_dragZone & ZoneTop) != 0) _previewTop = bottom - _physicalLensHeight;
            else _previewTop = top;
            RenderFrame();
            FirePreviewSizeChanged();
        }

        private void SetInteractive(bool interactive)
        {
            if (_window == null || _window.Handle == IntPtr.Zero) return;
            long ex = Native.GetWindowLongPtr(_window.Handle, Native.GWL_EXSTYLE).ToInt64();
            long transparent = Native.WS_EX_TRANSPARENT;
            long updated = interactive ? (ex & ~transparent) : (ex | transparent);
            if (updated != ex)
            {
                Native.SetWindowLongPtr(_window.Handle, Native.GWL_EXSTYLE, new IntPtr(updated));
                Native.SetWindowPos(_window.Handle, IntPtr.Zero, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER |
                    Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
            }
        }

        private Native.RECT GetMonitorWork(Native.POINT point, out float scale)
        {
            scale = 0f;
            IntPtr monitor = Native.MonitorFromPoint(point, Native.MONITOR_DEFAULTTONEAREST);
            if (monitor != IntPtr.Zero)
            {
                Native.MONITORINFO info = new Native.MONITORINFO();
                info.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFO));
                bool hasInfo = Native.GetMonitorInfo(monitor, ref info);
                uint dpiX = 0;
                uint dpiY = 0;
                try
                {
                    if (Native.GetDpiForMonitor(monitor, 0, out dpiX, out dpiY) == 0 && dpiX > 0)
                    {
                        scale = dpiX / 96f;
                    }
                }
                catch
                {
                    scale = 0f;
                }
                if (scale < 0.5f) scale = 1f;
                if (hasInfo) return info.rcWork;
            }
            if (scale < 0.5f) scale = 1f;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Native.RECT rect;
            rect.Left = wa.Left;
            rect.Top = wa.Top;
            rect.Right = wa.Right;
            rect.Bottom = wa.Bottom;
            return rect;
        }

        // ---------- Rendering ----------

        private void RebuildResources(float scale)
        {
            if (scale < 0.5f) scale = 1f;
            if (scale > 6f) scale = 6f;

            DisposeRenderResources();

            _renderScale = scale;
            _physicalLensWidth = Math.Max(1, (int)Math.Round(_lensWidth * scale));
            _physicalLensHeight = Math.Max(1, (int)Math.Round(_lensHeight * scale));
            _shadowPad = Math.Max(16, (int)Math.Round(ShadowPadLogical * scale));
            _windowWidth = _physicalLensWidth + _shadowPad * 2;
            _windowHeight = _physicalLensHeight + _shadowPad * 2;
            _shapeRect = new RectangleF(_shadowPad, _shadowPad, _physicalLensWidth, _physicalLensHeight);
            _shapePath = UiGeometry.CreateLensPath(_shapeRect, _shape);
            _surface = new Bitmap(_windowWidth, _windowHeight, PixelFormat.Format32bppPArgb);
            CreateDibSurface(_windowWidth, _windowHeight);
            _shadowLayer = BuildShadowLayer();
            _normalBorderLayer = BuildBorderLayer(false);
            _frozenBorderLayer = BuildBorderLayer(true);

            _zoomFont = new Font("Microsoft YaHei UI", 10.5f * scale, FontStyle.Bold, GraphicsUnit.Point);
            _frozenFont = new Font("Microsoft YaHei UI", 8.8f * scale, FontStyle.Bold, GraphicsUnit.Point);
            _errorFont = new Font("Microsoft YaHei UI", 9.5f * scale, FontStyle.Regular, GraphicsUnit.Point);
        }

        private void CreateDibSurface(int width, int height)
        {
            // UpdateLayeredWindow needs a real 32bpp top-down DIB with premultiplied BGRA.
            // Passing a GDI+ Bitmap HDC here shows only a translucent square on Windows 11,
            // so the GDI+ drawn bitmap is copied into this DIB right before presenting.
            Native.BITMAPINFOHEADER bi = new Native.BITMAPINFOHEADER();
            bi.biSize = (uint)Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
            bi.biWidth = width;
            bi.biHeight = -height;
            bi.biPlanes = 1;
            bi.biBitCount = 32;
            bi.biCompression = Native.BI_RGB;

            IntPtr bits;
            _dibBitmap = Native.CreateDIBSection(IntPtr.Zero, ref bi, Native.DIB_RGB_COLORS, out bits, IntPtr.Zero, 0);
            if (_dibBitmap == IntPtr.Zero)
            {
                Logger.Warn("创建镜片呈现表面失败，Win32Error=" + Marshal.GetLastWin32Error());
                return;
            }
            _dibBits = bits;
            _dibDc = Native.CreateCompatibleDC(IntPtr.Zero);
            if (_dibDc == IntPtr.Zero)
            {
                Logger.Warn("创建镜片呈现 DC 失败，Win32Error=" + Marshal.GetLastWin32Error());
                Native.DeleteObject(_dibBitmap);
                _dibBitmap = IntPtr.Zero;
                _dibBits = IntPtr.Zero;
                return;
            }
            _dibOldBitmap = Native.SelectObject(_dibDc, _dibBitmap);
        }

        private Bitmap BuildShadowLayer()
        {
            Bitmap bmp = new Bitmap(_windowWidth, _windowHeight, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                int steps = Math.Max(12, (int)Math.Round(14f * _renderScale));
                float blur = 14f * _renderScale;
                float offsetY = 6f * _renderScale;
                float baseRadius = Math.Min(_physicalLensWidth, _physicalLensHeight) * 0.16f;
                int layerAlpha = Math.Max(4, (int)Math.Round(10f * 14f / steps));

                // Stacked translucent shapes create a soft drop shadow without needing a blur filter.
                for (int i = steps; i >= 0; i--)
                {
                    float grow = 1f * _renderScale + blur * i / steps;
                    RectangleF rr = _shapeRect;
                    rr.Offset(0f, offsetY);
                    rr.Inflate(grow, grow);
                    using (GraphicsPath path = BuildInflatedLensPath(rr, baseRadius + grow * 0.82f))
                    using (SolidBrush brush = new SolidBrush(Color.FromArgb(layerAlpha, 0, 0, 0)))
                    {
                        g.FillPath(brush, path);
                    }
                }
            }
            return bmp;
        }

        private GraphicsPath BuildInflatedLensPath(RectangleF rect, float roundedRadius)
        {
            if (_shape == LensShape.RoundedRect)
            {
                return UiGeometry.CreateRoundedRect(rect, roundedRadius);
            }
            GraphicsPath path = new GraphicsPath();
            path.AddEllipse(rect);
            return path;
        }

        private Bitmap BuildBorderLayer(bool frozen)
        {
            Bitmap bmp = new Bitmap(_windowWidth, _windowHeight, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                Color outerColor = frozen
                    ? Color.FromArgb(245, 37, 99, 235)
                    : Color.FromArgb(225, 15, 23, 42);
                Color innerColor = frozen
                    ? Color.FromArgb(135, 191, 219, 254)
                    : Color.FromArgb(105, 255, 255, 255);

                using (Pen outer = new Pen(outerColor, 2.2f * _renderScale))
                {
                    outer.LineJoin = LineJoin.Round;
                    g.DrawPath(outer, _shapePath);
                }

                float inset = 1.15f * _renderScale;
                RectangleF innerRect = _shapeRect;
                innerRect.Inflate(-inset, -inset);
                using (GraphicsPath innerPath = UiGeometry.CreateLensPath(innerRect, _shape))
                using (Pen inner = new Pen(innerColor, 1.0f * _renderScale))
                {
                    inner.LineJoin = LineJoin.Round;
                    g.DrawPath(inner, innerPath);
                }
            }
            return bmp;
        }

        private void EnsureCapture(int width, int height)
        {
            if (_capture != null && _capture.Width == width && _capture.Height == height)
            {
                return;
            }
            if (_capture != null)
            {
                _capture.Dispose();
                _capture = null;
            }
            _capture = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        }

        private bool CaptureRegion(int sourceX, int sourceY, int width, int height)
        {
            // Keep the on-screen lens out of our own screen grab; otherwise every frame would
            // re-capture the previous magnified frame and turn the lens into a feedback blob.
            bool excluded = Native.SetWindowDisplayAffinity(_window.Handle, Native.WDA_EXCLUDEFROMCAPTURE);
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            try
            {
                using (Graphics g = Graphics.FromImage(_capture))
                {
                    IntPtr destDc = g.GetHdc();
                    bool ok;
                    int error = 0;
                    try
                    {
                        ok = Native.BitBlt(destDc, 0, 0, width, height, screenDc, sourceX, sourceY, Native.SRCCOPY);
                        if (!ok) error = Marshal.GetLastWin32Error();
                    }
                    finally
                    {
                        g.ReleaseHdc(destDc);
                    }

                    if (!ok)
                    {
                        if (!_captureFailed)
                        {
                            Logger.Warn("屏幕捕获失败，Win32Error=" + error);
                        }
                        g.CompositingMode = CompositingMode.SourceCopy;
                        using (SolidBrush fallback = new SolidBrush(Color.FromArgb(255, 30, 36, 48)))
                        {
                            g.FillRectangle(fallback, 0, 0, width, height);
                        }
                    }
                    else if (_captureFailed)
                    {
                        Logger.Info("屏幕捕获已恢复。");
                    }
                    _captureFailed = !ok;
                    return ok;
                }
            }
            finally
            {
                Native.ReleaseDC(IntPtr.Zero, screenDc);
                if (excluded)
                {
                    Native.SetWindowDisplayAffinity(_window.Handle, Native.WDA_NONE);
                }
            }
        }

        private Native.RECT GetMonitorMetrics(Native.POINT cursor, out float scale)
        {
            scale = 0f;
            IntPtr monitor = Native.MonitorFromPoint(cursor, Native.MONITOR_DEFAULTTONEAREST);
            if (monitor != IntPtr.Zero)
            {
                Native.MONITORINFO info = new Native.MONITORINFO();
                info.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFO));
                bool hasInfo = Native.GetMonitorInfo(monitor, ref info);

                uint dpiX = 0;
                uint dpiY = 0;
                try
                {
                    if (Native.GetDpiForMonitor(monitor, 0, out dpiX, out dpiY) == 0 && dpiX > 0)
                    {
                        scale = dpiX / 96f;
                    }
                }
                catch
                {
                    scale = 0f;
                }

                if (scale < 0.5f)
                {
                    using (Graphics sg = Graphics.FromHwnd(IntPtr.Zero))
                    {
                        scale = sg.DpiX / 96f;
                    }
                }
                if (scale < 0.5f) scale = 1f;

                if (hasInfo)
                {
                    // Clamp to the full monitor (not the work area) so the cursor always stays
                    // inside the lens, even when it is over the taskbar.
                    return info.rcMonitor;
                }
            }

            if (scale < 0.5f)
            {
                using (Graphics sg = Graphics.FromHwnd(IntPtr.Zero))
                {
                    scale = sg.DpiX / 96f;
                }
            }
            if (scale < 0.5f) scale = 1f;

            Rectangle wa = Screen.PrimaryScreen.Bounds;
            Native.RECT rect;
            rect.Left = wa.Left;
            rect.Top = wa.Top;
            rect.Right = wa.Right;
            rect.Bottom = wa.Bottom;
            return rect;
        }

        private void RenderFrame()
        {
            if (!_visible || _disposed) return;

            int lensLeft;
            int lensTop;
            int focalX;
            int focalY;

            if (_editMode)
            {
                lensLeft = _previewLeft;
                lensTop = _previewTop;
                focalX = lensLeft + _physicalLensWidth / 2;
                focalY = lensTop + _physicalLensHeight / 2;
            }
            else
            {
                Native.POINT cursor;
                if (!Native.GetCursorPos(out cursor)) return;
                float scale;
                Native.RECT work = GetMonitorMetrics(cursor, out scale);
                if (Math.Abs(scale - _renderScale) > 0.01f)
                {
                    RebuildResources(scale);
                }
                lensLeft = ClampLensAxis(cursor.X, work.Left, work.Right, _physicalLensWidth);
                lensTop = ClampLensAxis(cursor.Y, work.Top, work.Bottom, _physicalLensHeight);
                focalX = cursor.X;
                focalY = cursor.Y;
            }

            // Focal point relative to the lens interior. Normally it is the cursor; near a screen
            // edge the lens slides inward so the cursor sits off-centre; in edit mode it is the centre.
            int dx = focalX - lensLeft;
            int dy = focalY - lensTop;
            if (dx < 0) dx = 0;
            if (dx > _physicalLensWidth - 1) dx = _physicalLensWidth - 1;
            if (dy < 0) dy = 0;
            if (dy > _physicalLensHeight - 1) dy = _physicalLensHeight - 1;

            // Capture exactly the pixels needed to fill the lens around the focal point.
            int leftPx = (int)Math.Ceiling(dx / _zoom);
            int rightPx = (int)Math.Ceiling((_physicalLensWidth - dx) / _zoom);
            int topPx = (int)Math.Ceiling(dy / _zoom);
            int bottomPx = (int)Math.Ceiling((_physicalLensHeight - dy) / _zoom);
            int capW = Math.Max(1, leftPx + rightPx);
            int capH = Math.Max(1, topPx + bottomPx);
            EnsureCapture(capW, capH);

            int sourceLeft = focalX - leftPx;
            int sourceTop = focalY - topPx;
            CaptureRegion(sourceLeft, sourceTop, capW, capH);

            float destLeft = _shadowPad + dx - (float)(leftPx * _zoom);
            float destTop = _shadowPad + dy - (float)(topPx * _zoom);
            float destW = (float)(capW * _zoom);
            float destH = (float)(capH * _zoom);

            DateTime now = DateTime.UtcNow;
            using (Graphics g = Graphics.FromImage(_surface))
            {
                g.Clear(Color.Transparent);
                g.CompositingMode = CompositingMode.SourceOver;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                DrawLayer(g, _shadowLayer);

                // Magnified desktop, clipped to the lens shape.
                g.SetClip(_shapePath, CombineMode.Replace);
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(_capture,
                    new RectangleF(destLeft, destTop, destW, destH),
                    new RectangleF(0f, 0f, capW, capH),
                    GraphicsUnit.Pixel);
                g.CompositingMode = CompositingMode.SourceOver;
                g.ResetClip();

                if (_captureFailed)
                {
                    DrawCaptureError(g);
                }

                DrawLayer(g, _frozen ? _frozenBorderLayer : _normalBorderLayer);
                if (_editMode)
                {
                    DrawPreviewOverlay(g);
                }
                else
                {
                    DrawBadges(g, now);
                }
            }

            Present(lensLeft - _shadowPad, lensTop - _shadowPad);

            long nowMs = _clock.ElapsedMilliseconds;
            if (nowMs - _lastTopmostMs >= 1000)
            {
                _lastTopmostMs = nowMs;
                Native.SetWindowPos(_window.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
        }

        private static int ClampLensAxis(int cursor, int start, int end, int size)
        {
            int available = end - start;
            if (available <= size)
            {
                return start - (size - available) / 2;
            }
            int pos = cursor - size / 2;
            if (pos < start) pos = start;
            if (pos > end - size) pos = end - size;
            return pos;
        }

        private void DrawLayer(Graphics g, Bitmap layer)
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingQuality = CompositingQuality.Default;
            g.DrawImage(layer, new Rectangle(0, 0, _windowWidth, _windowHeight), 0, 0, _windowWidth, _windowHeight, GraphicsUnit.Pixel);
        }

        private void DrawCaptureError(Graphics g)
        {
            string text = "无法读取屏幕";
            using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.DrawString(text, _errorFont, b, _shapeRect, sf);
            }
        }

        private void DrawPreviewOverlay(Graphics g)
        {
            float scale = _renderScale;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.CompositingMode = CompositingMode.SourceOver;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            string sizeText = _shape == LensShape.Circle
                ? "直径 " + _lensWidth.ToString(System.Globalization.CultureInfo.InvariantCulture) + " 像素"
                : _lensWidth.ToString(System.Globalization.CultureInfo.InvariantCulture) + " × " +
                  _lensHeight.ToString(System.Globalization.CultureInfo.InvariantCulture) + " 像素";
            DrawPill(g, sizeText, _zoomFont,
                _shadowPad + _physicalLensWidth / 2f,
                _shadowPad + _physicalLensHeight - 46f * scale,
                28f * scale, 14f * scale,
                Color.FromArgb(232, 15, 23, 42),
                Color.White,
                1f);
            DrawPill(g, "拖动边缘调整大小", _frozenFont,
                _shadowPad + _physicalLensWidth / 2f,
                _shadowPad + 12f * scale,
                25f * scale, 12f * scale,
                Color.FromArgb(215, 15, 23, 42),
                Color.White,
                1f);

            float r = 6f * scale;
            Color fill = Color.White;
            Color ring = Color.FromArgb(37, 99, 235);
            float cx = _shadowPad + _physicalLensWidth / 2f;
            float cy = _shadowPad + _physicalLensHeight / 2f;
            if (_shape == LensShape.Circle)
            {
                float rad = _physicalLensWidth / 2f;
                DrawHandle(g, cx + rad, cy, r, fill, ring, scale);
                DrawHandle(g, cx, cy + rad, r, fill, ring, scale);
                DrawHandle(g, cx - rad, cy, r, fill, ring, scale);
                DrawHandle(g, cx, cy - rad, r, fill, ring, scale);
            }
            else
            {
                float left = _shadowPad;
                float top = _shadowPad;
                float right = _shadowPad + _physicalLensWidth;
                float bottom = _shadowPad + _physicalLensHeight;
                float radius = Math.Min(_physicalLensWidth, _physicalLensHeight) * 0.16f;
                float q = radius * (1f - 0.70710678f);
                DrawHandle(g, cx, top, r, fill, ring, scale);
                DrawHandle(g, right, cy, r, fill, ring, scale);
                DrawHandle(g, cx, bottom, r, fill, ring, scale);
                DrawHandle(g, left, cy, r, fill, ring, scale);
                DrawHandle(g, left + q, top + q, r, fill, ring, scale);
                DrawHandle(g, right - q, top + q, r, fill, ring, scale);
                DrawHandle(g, right - q, bottom - q, r, fill, ring, scale);
                DrawHandle(g, left + q, bottom - q, r, fill, ring, scale);
            }
        }

        private void DrawHandle(Graphics g, float x, float y, float radius, Color fill, Color ring, float scale)
        {
            using (SolidBrush brush = new SolidBrush(fill))
            {
                g.FillEllipse(brush, x - radius, y - radius, radius * 2f, radius * 2f);
            }
            using (Pen pen = new Pen(ring, Math.Max(1.5f, 2f * scale)))
            {
                g.DrawEllipse(pen, x - radius, y - radius, radius * 2f, radius * 2f);
            }
        }

        private void DrawBadges(Graphics g, DateTime now)
        {
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.CompositingMode = CompositingMode.SourceOver;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            float scale = _renderScale;
            double remaining = (_zoomBadgeUntil - now).TotalMilliseconds;
            if (remaining > 0.0)
            {
                float opacity = 1f;
                if (remaining < ZoomBadgeFadeMs)
                {
                    opacity = (float)(remaining / ZoomBadgeFadeMs);
                }
                if (opacity > 0.02f)
                {
                    string zoomText = _zoom.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "×";
                    DrawPill(g, zoomText, _zoomFont,
                        _shadowPad + _physicalLensWidth / 2f,
                        _shadowPad + _physicalLensHeight - 42f * scale,
                        28f * scale, 12f * scale,
                        Color.FromArgb(228, 15, 23, 42),
                        Color.White,
                        opacity);
                }
            }

            if (_frozen)
            {
                DrawPill(g, "已定格", _frozenFont,
                    _shadowPad + _physicalLensWidth / 2f,
                    _shadowPad + 12f * scale,
                    25f * scale, 10f * scale,
                    Color.FromArgb(238, 37, 99, 235),
                    Color.White,
                    1f);
            }
        }

        private void DrawPill(Graphics g, string text, Font font, float centerX, float top,
            float height, float paddingX, Color background, Color foreground, float opacity)
        {
            SizeF measured = g.MeasureString(text, font, 1000, _textFormat);
            float width = Math.Max(height, measured.Width + paddingX * 2f);
            RectangleF rect = new RectangleF(centerX - width / 2f, top, width, height);
            using (GraphicsPath path = UiGeometry.CreateRoundedRect(rect, height / 2f))
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(
                (int)Math.Round(background.A * opacity), background.R, background.G, background.B)))
            using (Pen border = new Pen(Color.FromArgb(
                (int)Math.Round(62 * opacity), 255, 255, 255), Math.Max(1f, _renderScale)))
            using (SolidBrush textBrush = new SolidBrush(Color.FromArgb(
                (int)Math.Round(foreground.A * opacity), foreground.R, foreground.G, foreground.B)))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
                float textX = rect.X + (rect.Width - measured.Width) / 2f;
                float textY = rect.Y + (rect.Height - font.GetHeight(g)) / 2f;
                g.DrawString(text, font, textBrush, textX, textY, _textFormat);
            }
        }

        private void CopySurfaceToDib()
        {
            int rowBytes = _windowWidth * 4;
            Rectangle rect = new Rectangle(0, 0, _windowWidth, _windowHeight);
            BitmapData data = _surface.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                if (data.Stride == rowBytes)
                {
                    Native.CopyMemory(_dibBits, data.Scan0, new UIntPtr((uint)(rowBytes * _windowHeight)));
                }
                else
                {
                    for (int y = 0; y < _windowHeight; y++)
                    {
                        int srcRow = data.Stride > 0 ? y : (_windowHeight - 1 - y);
                        IntPtr dst = new IntPtr(_dibBits.ToInt64() + (long)y * rowBytes);
                        IntPtr src = new IntPtr(data.Scan0.ToInt64() + (long)srcRow * data.Stride);
                        Native.CopyMemory(dst, src, new UIntPtr((uint)rowBytes));
                    }
                }
            }
            finally
            {
                _surface.UnlockBits(data);
            }
        }

        private void Present(int screenX, int screenY)
        {
            if (_dibDc == IntPtr.Zero || _dibBits == IntPtr.Zero)
            {
                return;
            }
            CopySurfaceToDib();

            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            try
            {
                Native.POINT dest = new Native.POINT();
                dest.X = screenX;
                dest.Y = screenY;
                Native.POINT src = new Native.POINT();
                Native.SIZE size = new Native.SIZE();
                size.cx = _windowWidth;
                size.cy = _windowHeight;
                Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
                blend.BlendOp = 0;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = 1;

                bool ok = Native.UpdateLayeredWindow(_window.Handle, screenDc, ref dest, ref size,
                    _dibDc, ref src, 0, ref blend, Native.ULW_ALPHA);
                if (!ok)
                {
                    int error = Marshal.GetLastWin32Error();
                    if (!_presentErrorLogged)
                    {
                        _presentErrorLogged = true;
                        Logger.Warn("更新镜片窗口失败，Win32Error=" + error);
                    }
                }
                else if (_presentErrorLogged)
                {
                    _presentErrorLogged = false;
                }
            }
            finally
            {
                Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private void DisposeRenderResources()
        {
            if (_dibDc != IntPtr.Zero)
            {
                if (_dibOldBitmap != IntPtr.Zero) Native.SelectObject(_dibDc, _dibOldBitmap);
                Native.DeleteDC(_dibDc);
                _dibDc = IntPtr.Zero;
                _dibOldBitmap = IntPtr.Zero;
            }
            if (_dibBitmap != IntPtr.Zero)
            {
                Native.DeleteObject(_dibBitmap);
                _dibBitmap = IntPtr.Zero;
            }
            _dibBits = IntPtr.Zero;
            if (_shapePath != null) { _shapePath.Dispose(); _shapePath = null; }
            if (_surface != null) { _surface.Dispose(); _surface = null; }
            if (_shadowLayer != null) { _shadowLayer.Dispose(); _shadowLayer = null; }
            if (_normalBorderLayer != null) { _normalBorderLayer.Dispose(); _normalBorderLayer = null; }
            if (_frozenBorderLayer != null) { _frozenBorderLayer.Dispose(); _frozenBorderLayer = null; }
            if (_capture != null) { _capture.Dispose(); _capture = null; }
            if (_zoomFont != null) { _zoomFont.Dispose(); _zoomFont = null; }
            if (_frozenFont != null) { _frozenFont.Dispose(); _frozenFont = null; }
            if (_errorFont != null) { _errorFont.Dispose(); _errorFont = null; }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _editMode = false;
            _visible = false;
            Native.ReleaseCapture();
            DisposeRenderResources();
            if (_textFormat != null) _textFormat.Dispose();
            if (_window != null && _window.Handle != IntPtr.Zero)
            {
                _window.DestroyHandle();
            }
        }

        private sealed class LensWindow : RawWindow
        {
            private readonly LensOverlay _owner;

            public LensWindow(LensOverlay owner, uint style, uint exStyle, int width, int height)
                : base(Native.LensWindowTitle, style, exStyle, 0, 0, width, height)
            {
                _owner = owner;
            }

            protected override void WndProc(ref Message m)
            {
                if (_owner != null && m.Msg == Native.WM_NCHITTEST)
                {
                    m.Result = new IntPtr(_owner.NchTest(m.LParam));
                    return;
                }
                if (m.Msg == Native.WM_MOUSEACTIVATE)
                {
                    m.Result = new IntPtr(3); // MA_NOACTIVATE
                    return;
                }
                if (_owner != null && _owner._editMode)
                {
                    if (m.Msg == Native.WM_SETCURSOR)
                    {
                        if (_owner.UpdatePreviewCursor())
                        {
                            m.Result = new IntPtr(1);
                            return;
                        }
                    }
                    else if (m.Msg == Native.WM_LBUTTONDOWN)
                    {
                        if (_owner.HandleMouseDown())
                        {
                            m.Result = IntPtr.Zero;
                            return;
                        }
                    }
                    else if (m.Msg == Native.WM_MOUSEMOVE)
                    {
                        if (_owner.HandleMouseMove())
                        {
                            m.Result = IntPtr.Zero;
                            return;
                        }
                    }
                    else if (m.Msg == Native.WM_LBUTTONUP)
                    {
                        if (_owner.HandleMouseUp())
                        {
                            m.Result = IntPtr.Zero;
                            return;
                        }
                    }
                }
                base.WndProc(ref m);
            }
        }
    }
}