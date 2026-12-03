using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using LibreHardwareMonitor.Hardware;

namespace TempViewer
{
    /// <summary>Tray-only application: no form, one NotifyIcon, two timers.</summary>
    internal sealed class TrayContext : ApplicationContext
    {
        private enum Slot { Cpu, Gpu, Ssd1, Ssd2, Ram }
        private const int SlotCount = 5;

        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _autostartItem;
        private readonly Timer _pollTimer = new Timer();
        private readonly Timer _cycleTimer = new Timer();
        private IconRenderer _renderer;
        private readonly SensorReader _sensors;
        private readonly bool _pawnIoOk;
        private readonly double _totalRamGb;

        private Config _cfg;
        private int _slot;
        private readonly float?[] _values = new float?[SlotCount];
        private readonly StringBuilder _tip = new StringBuilder(128);

        public TrayContext()
        {
            _totalRamGb = MemoryInfo.TotalGb;
            _pawnIoOk = SensorReader.PawnIoOk;

            _menu = new ContextMenuStrip();
            _autostartItem = new ToolStripMenuItem("Start with Windows", null, OnToggleAutostart);
            _menu.Items.Add(_autostartItem);
            _menu.Items.Add("Reload config", null, (s, e) => LoadConfig());
            _menu.Items.Add("Open config folder", null, (s, e) => OpenFolder());
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("Exit", null, (s, e) => ExitThread());
            _menu.Opening += (s, e) => _autostartItem.Checked = Autostart.IsEnabled();

            _renderer = new IconRenderer(IconRenderer.TraySize(), null, true);
            _tray = new NotifyIcon { ContextMenuStrip = _menu, Text = "TempViewer: starting..." };
            Icon first = _renderer.Render("...", "--", Color.Silver, Color.White);
            _tray.Icon = first;
            _tray.Visible = true;

            _sensors = new SensorReader();

            bool firstRun = !File.Exists(Config.SensorsPath) || !File.Exists(Config.IniPath);
            if (!File.Exists(Config.SensorsPath))
            {
                try { _sensors.WriteSensorsFile(Config.SensorsPath); } catch { }
            }
            LoadConfig();

            var balloon = new StringBuilder();
            if (firstRun)
                balloon.Append("Pick your two SSD sensors: see sensors.txt and edit TempViewer.ini next to the exe.");
            if (!_pawnIoOk && !_cfg.PawnIoWarned)
            {
                if (balloon.Length > 0) balloon.Append("\n");
                balloon.Append("CPU temperature needs the PawnIO driver (v2.0 or newer). Install it from pawnio.eu.");
                Config.SetValue("pawnio_warned", "1");
            }
            if (balloon.Length > 0)
                _tray.ShowBalloonTip(10000, "TempViewer", balloon.ToString(), _pawnIoOk ? ToolTipIcon.Info : ToolTipIcon.Warning);

            _pollTimer.Tick += (s, e) => Poll();
            _cycleTimer.Tick += (s, e) => { _slot = (_slot + 1) % SlotCount; Draw(); };
            ApplyTimers();

            Poll();

            // Trim the start-up working set (LHM enumeration allocates a lot once).
            GC.Collect();
            GC.WaitForPendingFinalizers();
            SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, (IntPtr)(-1), (IntPtr)(-1));
        }

        private void LoadConfig()
        {
            _cfg = Config.Load(_totalRamGb);
            if (!_cfg.FileExisted)
            {
                // Pre-fill the first two storage temperature sensors so it works out of the box.
                List<ISensor> storage = _sensors.StorageTemperatureSensors();
                if (storage.Count > 0) _cfg.Ssd1 = storage[0].Identifier.ToString();
                if (storage.Count > 1) _cfg.Ssd2 = storage[1].Identifier.ToString();
                else if (storage.Count == 1) _cfg.Ssd2 = _cfg.Ssd1;
                try { _cfg.WriteDefault(); } catch { }
            }
            _sensors.Resolve(_cfg);

            // Recreate the renderer with the configured style; free the old one only after the new icon is shown.
            IconRenderer old = _renderer;
            _renderer = new IconRenderer(IconRenderer.TraySize(), _cfg.IconFont, _cfg.ShowLabel);
            ApplyTimers();
            Poll();
            old?.Dispose();
        }

        private void ApplyTimers()
        {
            if (_cfg == null) return;
            _pollTimer.Interval = _cfg.PollMs;
            _cycleTimer.Interval = _cfg.CycleMs;
            _pollTimer.Start();
            _cycleTimer.Start();
        }

        private void Poll()
        {
            if (_cfg == null) return;
            _sensors.Update();
            _values[(int)Slot.Cpu] = _pawnIoOk ? Valid(_sensors.Cpu?.Value) : null;
            _values[(int)Slot.Gpu] = Valid(_sensors.Gpu?.Value);
            _values[(int)Slot.Ssd1] = Valid(_sensors.Ssd1?.Value);
            _values[(int)Slot.Ssd2] = Valid(_sensors.Ssd2?.Value);
            _values[(int)Slot.Ram] = MemoryInfo.UsedGb();
            Draw();
            UpdateTooltip();
        }

        /// <summary>LHM reports 0 or absurd values for sensors it cannot read; treat those as missing.</summary>
        private static float? Valid(float? v) => v.HasValue && v.Value > 0.5f && v.Value < 200f && !float.IsNaN(v.Value) ? v : null;

        private void Draw()
        {
            var slot = (Slot)_slot;
            float? v = _values[_slot];
            string text = v.HasValue ? FormatIconValue(slot, v.Value) : "--";
            Color color = v.HasValue ? ColorFor(ThresholdFor(slot), v.Value) : _cfg.ColorLabel;

            Icon icon = _renderer.Render(Label(slot), text, _cfg.ColorLabel, color);
            if (icon != null)
            {
                _tray.Icon = icon;
                _renderer.ReleasePrevious();
            }
        }

        private void UpdateTooltip()
        {
            _tip.Clear();
            for (int i = 0; i < SlotCount; i++)
            {
                if (i > 0) _tip.Append('\n');
                var slot = (Slot)i;
                _tip.Append(Label(slot)).Append(' ');
                float? v = _values[i];
                if (!v.HasValue)
                    _tip.Append(slot == Slot.Cpu && !_pawnIoOk ? "n/a (PawnIO missing)" : "n/a");
                else if (slot == Slot.Ram)
                    _tip.Append(v.Value.ToString("0.0", CultureInfo.InvariantCulture)).Append(" / ")
                        .Append(_totalRamGb.ToString("0", CultureInfo.InvariantCulture)).Append(" GB");
                else
                    _tip.Append(v.Value.ToString("0", CultureInfo.InvariantCulture)).Append("°C");
            }
            SetTooltip(_tip.ToString());
        }

        /// <summary>
        /// .NET Framework's NotifyIcon.Text rejects more than 63 chars although the shell allows 127.
        /// Set the private field directly when needed; fall back to truncation.
        /// </summary>
        private void SetTooltip(string text)
        {
            if (text.Length > 127) text = text.Substring(0, 127);
            if (text.Length <= 63) { if (_tray.Text != text) _tray.Text = text; return; }
            try
            {
                Type t = typeof(NotifyIcon);
                const BindingFlags f = BindingFlags.NonPublic | BindingFlags.Instance;
                t.GetField("text", f).SetValue(_tray, text);
                if ((bool)t.GetField("added", f).GetValue(_tray))
                    t.GetMethod("UpdateIcon", f).Invoke(_tray, new object[] { true });
            }
            catch
            {
                _tray.Text = text.Substring(0, 63);
            }
        }

        private string Label(Slot s)
        {
            switch (s)
            {
                case Slot.Cpu: return "CPU";
                case Slot.Gpu: return "GPU";
                case Slot.Ssd1: return _cfg.Ssd1Label;
                case Slot.Ssd2: return _cfg.Ssd2Label;
                default: return "RAM";
            }
        }

        private Threshold ThresholdFor(Slot s)
        {
            switch (s)
            {
                case Slot.Cpu: return _cfg.Cpu;
                case Slot.Gpu: return _cfg.Gpu;
                case Slot.Ram: return _cfg.Ram;
                default: return _cfg.Ssd;
            }
        }

        private Color ColorFor(Threshold t, float v) => v >= t.Hot ? _cfg.ColorHot : v >= t.Warn ? _cfg.ColorWarn : _cfg.ColorOk;

        private static string FormatIconValue(Slot s, float v)
        {
            if (s == Slot.Ram)
                return v < 10f ? v.ToString("0.0", CultureInfo.InvariantCulture) : v.ToString("0", CultureInfo.InvariantCulture);
            return v.ToString("0", CultureInfo.InvariantCulture);
        }

        private void OnToggleAutostart(object sender, EventArgs e)
        {
            bool want = !Autostart.IsEnabled();
            bool ok = want ? Autostart.Enable() : Autostart.Disable();
            if (!ok)
                _tray.ShowBalloonTip(5000, "TempViewer", "Could not " + (want ? "create" : "delete") + " the scheduled task.", ToolTipIcon.Error);
            _autostartItem.Checked = Autostart.IsEnabled();
        }

        private static void OpenFolder()
        {
            try { Process.Start("explorer.exe", "\"" + Config.BaseDir.TrimEnd('\\') + "\""); } catch { }
        }

        protected override void ExitThreadCore()
        {
            _pollTimer.Stop();
            _cycleTimer.Stop();
            _tray.Visible = false;
            _tray.Icon = null;
            _tray.Dispose();
            _menu.Dispose();
            _pollTimer.Dispose();
            _cycleTimer.Dispose();
            _renderer.Dispose();
            _sensors.Dispose();
            base.ExitThreadCore();
        }

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr min, IntPtr max);
    }
}
