using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TempViewer
{
    /// <summary>
    /// Draws "label over value" tray icons. All GDI+ objects are created once and reused;
    /// every HICON produced by GetHicon is destroyed once it is no longer shown (no GDI leak).
    /// </summary>
    internal sealed class IconRenderer : IDisposable
    {
        private readonly int _size;
        private readonly Bitmap _bitmap;
        private readonly Graphics _g;
        private readonly Font _labelFont;
        private readonly Font _valueFont;
        private readonly Font _valueFontNarrow;
        private readonly StringFormat _fmt;
        private readonly SolidBrush _labelBrush = new SolidBrush(Color.Silver);
        private readonly SolidBrush _valueBrush = new SolidBrush(Color.White);
        private readonly RectangleF _labelRect;
        private readonly RectangleF _valueRect;

        private Icon _current;
        private IntPtr _currentHandle = IntPtr.Zero;
        private Icon _previous;
        private IntPtr _previousHandle = IntPtr.Zero;

        private string _lastLabel, _lastValue;
        private Color _lastColor;

        public IconRenderer()
        {
            Size s = SystemInformation.SmallIconSize;
            _size = Math.Max(16, Math.Min(s.Width, s.Height));

            _bitmap = new Bitmap(_size, _size, PixelFormat.Format32bppArgb);
            _g = Graphics.FromImage(_bitmap);
            _g.SmoothingMode = SmoothingMode.None;
            _g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            // Alpha-blended text on a transparent bitmap: grid-fit AA is clean at >= 20 px,
            // 1-bit is crisper at 16 px. ClearType must never be used here (it needs an opaque background).
            _g.TextRenderingHint = _size >= 20 ? TextRenderingHint.AntiAliasGridFit : TextRenderingHint.SingleBitPerPixelGridFit;

            float labelPx = Math.Max(5f, _size * 0.36f);
            float valuePx = Math.Max(8f, _size * 0.62f);
            _labelFont = new Font("Segoe UI", labelPx, FontStyle.Bold, GraphicsUnit.Pixel);
            _valueFont = new Font("Segoe UI", valuePx, FontStyle.Bold, GraphicsUnit.Pixel);
            _valueFontNarrow = new Font("Arial Narrow", valuePx * 0.95f, FontStyle.Bold, GraphicsUnit.Pixel);

            _fmt = (StringFormat)StringFormat.GenericTypographic.Clone();
            _fmt.Alignment = StringAlignment.Center;
            _fmt.LineAlignment = StringAlignment.Center;
            _fmt.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;

            float labelH = _size * 0.38f;
            _labelRect = new RectangleF(0, -_size * 0.02f, _size, labelH);
            _valueRect = new RectangleF(0, labelH - _size * 0.04f, _size, _size - labelH + _size * 0.04f);
        }

        /// <summary>Returns a new icon if the content changed, otherwise null (keep the current one).</summary>
        public Icon Render(string label, string value, Color labelColor, Color valueColor)
        {
            if (_current != null && label == _lastLabel && value == _lastValue && valueColor == _lastColor)
                return null;

            _lastLabel = label; _lastValue = value; _lastColor = valueColor;

            _g.Clear(Color.Transparent);
            _labelBrush.Color = labelColor;
            _valueBrush.Color = valueColor;
            _g.DrawString(label, _labelFont, _labelBrush, _labelRect, _fmt);

            Font vf = _valueFont;
            if (_g.MeasureString(value, _valueFont, PointF.Empty, _fmt).Width > _size + 1)
                vf = _valueFontNarrow; // e.g. "100" or "12.4" at 16 px
            _g.DrawString(value, vf, _valueBrush, _valueRect, _fmt);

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
            _labelFont.Dispose();
            _valueFont.Dispose();
            _valueFontNarrow.Dispose();
            _fmt.Dispose();
            _labelBrush.Dispose();
            _valueBrush.Dispose();
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr hIcon);
    }
}
