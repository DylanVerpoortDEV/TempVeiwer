using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace TempViewer
{
    /// <summary>
    /// Draws the tray icon: an optional tiny label over a value that is scaled to fill the icon,
    /// with a thin dark outline so it reads on light and dark taskbars.
    /// The bitmap and graphics are reused; every HICON from GetHicon is destroyed once replaced (no GDI leak).
    /// </summary>
    internal sealed class IconRenderer : IDisposable
    {
        private readonly int _size;
        private readonly bool _showLabel;
        private readonly Bitmap _bitmap;
        private readonly Graphics _g;
        private readonly FontFamily _valueFamily;
        private readonly FontFamily _labelFamily;
        private readonly StringFormat _fmt = (StringFormat)StringFormat.GenericTypographic.Clone();
        private readonly SolidBrush _brush = new SolidBrush(Color.White);
        private readonly Pen _outline;
        private readonly RectangleF _labelRect;
        private readonly RectangleF _valueRect;
        private readonly float _digitHeight;

        private Icon _current, _previous;
        private IntPtr _currentHandle, _previousHandle;
        private string _lastLabel, _lastValue;
        private Color _lastColor;

        public IconRenderer(int size, string fontName, bool showLabel)
        {
            _size = Math.Max(16, size);
            _showLabel = showLabel;

            _bitmap = new Bitmap(_size, _size, PixelFormat.Format32bppArgb);
            _g = Graphics.FromImage(_bitmap);
            _g.SmoothingMode = SmoothingMode.AntiAlias;
            _g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            _valueFamily = Family(fontName, "Bahnschrift SemiBold Condensed", "Segoe UI");
            _labelFamily = Family(fontName, "Bahnschrift SemiBold", "Segoe UI");
            _fmt.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;

            float stroke = Math.Max(1f, _size / 14f);
            _outline = new Pen(Color.FromArgb(220, 0, 0, 0), stroke) { LineJoin = LineJoin.Round };

            float pad = stroke / 2f;
            if (showLabel)
            {
                float labelH = (float)Math.Round(_size * 0.30f);
                _labelRect = new RectangleF(0, 0, _size, labelH);
                _valueRect = RectangleF.FromLTRB(pad, labelH + 1, _size - pad, _size - pad);
            }
            else
            {
                _valueRect = RectangleF.FromLTRB(pad, pad, _size - pad, _size - pad);
            }

            // Use the height of "0" so every value gets the same digit height (no jumping between slots).
            using (GraphicsPath p = Path("0", _valueFamily))
                _digitHeight = p.GetBounds().Height;
        }

        /// <summary>Returns a new icon if the content changed, otherwise null (keep the current one).</summary>
        public Icon Render(string label, string value, Color labelColor, Color valueColor)
        {
            if (_current != null && label == _lastLabel && value == _lastValue && valueColor == _lastColor)
                return null;
            _lastLabel = label; _lastValue = value; _lastColor = valueColor;

            _g.Clear(Color.Transparent);
            if (_showLabel)
                DrawFitted(label, _labelFamily, _labelRect, labelColor, outline: false, fixedHeight: false);
            DrawFitted(value, _valueFamily, _valueRect, valueColor, outline: true, fixedHeight: true);

            IntPtr hIcon = _bitmap.GetHicon();
            Icon icon = Icon.FromHandle(hIcon);

            // The caller assigns the new icon to the NotifyIcon, then calls ReleasePrevious().
            ReleasePrevious();
            _previous = _current; _previousHandle = _currentHandle;
            _current = icon; _currentHandle = hIcon;
            return icon;
        }

        /// <summary>Frees the icon that was shown before the last Render(). Call after assigning the new one.</summary>
        public void ReleasePrevious() => Free(ref _previous, ref _previousHandle);

        /// <summary>For previews: the last rendered frame.</summary>
        internal Bitmap Frame => _bitmap;

        private void DrawFitted(string text, FontFamily family, RectangleF rect, Color color, bool outline, bool fixedHeight)
        {
            using (GraphicsPath path = Path(text, family))
            {
                RectangleF b = path.GetBounds();
                if (b.Width <= 0 || b.Height <= 0) return;

                float h = fixedHeight ? _digitHeight : b.Height;
                float scale = Math.Min(rect.Height / h, rect.Width / b.Width);

                float w = b.Width * scale, hh = b.Height * scale;
                float x = rect.X + (rect.Width - w) / 2f;
                float y = rect.Y + (rect.Height - hh) / 2f;
                // Snap to whole pixels so horizontal strokes stay sharp.
                x = (float)Math.Round(x); y = (float)Math.Round(y);

                using (var m = new Matrix())
                {
                    m.Translate(x, y);
                    m.Scale(scale, scale);
                    m.Translate(-b.X, -b.Y);
                    path.Transform(m);
                }

                if (outline) _g.DrawPath(_outline, path);
                _brush.Color = color;
                _g.FillPath(_brush, path);
            }
        }

        private GraphicsPath Path(string text, FontFamily family)
        {
            var p = new GraphicsPath();
            p.AddString(text, family, (int)FontStyle.Regular, 100f, PointF.Empty, _fmt);
            return p;
        }

        private static FontFamily Family(params string[] names)
        {
            foreach (string n in names)
            {
                if (string.IsNullOrWhiteSpace(n)) continue;
                try { return new FontFamily(n); } catch (ArgumentException) { }
            }
            return FontFamily.GenericSansSerif;
        }

        private static void Free(ref Icon icon, ref IntPtr handle)
        {
            // Icon.FromHandle does not own the HICON, so Dispose alone would leak it.
            icon?.Dispose();
            icon = null;
            if (handle != IntPtr.Zero)
            {
                DestroyIcon(handle);
                handle = IntPtr.Zero;
            }
        }

        public void Dispose()
        {
            Free(ref _previous, ref _previousHandle);
            Free(ref _current, ref _currentHandle);
            _g.Dispose();
            _bitmap.Dispose();
            _valueFamily.Dispose();
            _labelFamily.Dispose();
            _fmt.Dispose();
            _brush.Dispose();
            _outline.Dispose();
        }

        /// <summary>Small-icon size for the system DPI (the taskbar uses this), independent of process DPI awareness.</summary>
        public static int TraySize()
        {
            try { return GetSystemMetricsForDpi(SM_CXSMICON, GetDpiForSystem()); }
            catch (EntryPointNotFoundException) { return System.Windows.Forms.SystemInformation.SmallIconSize.Width; }
        }

        private const int SM_CXSMICON = 49;

        [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
        [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int nIndex, uint dpi);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr hIcon);
    }
}
