using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using LibreHardwareMonitor.Hardware;
using PawnIoDriver = LibreHardwareMonitor.PawnIo.PawnIo;

namespace TempViewer
{
    /// <summary>
    /// Wraps LibreHardwareMonitor with only CPU, GPU and storage enabled. Sensors are resolved once;
    /// each poll updates only the hardware nodes that own the chosen sensors.
    /// </summary>
    internal sealed class SensorReader : IDisposable
    {
        private readonly Computer _computer;
        private readonly List<IHardware> _toUpdate = new List<IHardware>(4);

        public ISensor Cpu { get; private set; }
        public ISensor Gpu { get; private set; }
        public ISensor Ssd1 { get; private set; }
        public ISensor Ssd2 { get; private set; }

        /// <summary>True when PawnIO >= 2.0 is installed (required for CPU temperature).</summary>
        public static bool PawnIoOk
        {
            get
            {
                try { return PawnIoDriver.IsInstalled && PawnIoDriver.Version >= new Version(2, 0); }
                catch { return false; }
            }
        }

        public static string PawnIoVersion
        {
            get
            {
                try { return PawnIoDriver.IsInstalled ? PawnIoDriver.Version.ToString() : null; }
                catch { return null; }
            }
        }

        public SensorReader()
        {
            _computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsStorageEnabled = true,
                IsMotherboardEnabled = false,
                IsMemoryEnabled = false,
                IsNetworkEnabled = false,
                IsControllerEnabled = false,
                IsPsuEnabled = false,
                IsBatteryEnabled = false,
            };
            _computer.Open();

            // One full update so every sensor exists and has a first value.
            foreach (IHardware hw in _computer.Hardware)
                UpdateDeep(hw);
        }

        public void Resolve(Config cfg)
        {
            Cpu = Find(cfg.CpuSensor) ?? AutoCpu();
            Gpu = Find(cfg.GpuSensor) ?? AutoGpu();
            Ssd1 = Find(cfg.Ssd1);
            Ssd2 = Find(cfg.Ssd2);

            _toUpdate.Clear();
            AddOwner(Cpu); AddOwner(Gpu); AddOwner(Ssd1); AddOwner(Ssd2);
        }

        /// <summary>Refreshes only the hardware that owns the four selected sensors.</summary>
        public void Update()
        {
            for (int i = 0; i < _toUpdate.Count; i++)
            {
                try { _toUpdate[i].Update(); }
                catch { /* a device can disappear (e.g. USB drive); keep going */ }
            }
        }

        /// <summary>All storage temperature sensors, in enumeration order.</summary>
        public List<ISensor> StorageTemperatureSensors()
        {
            var list = new List<ISensor>();
            foreach (IHardware hw in _computer.Hardware)
                if (hw.HardwareType == HardwareType.Storage)
                    Collect(hw, list);
            return list;
        }

        public void WriteSensorsFile(string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Storage temperature sensors found by TempViewer on " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            sb.AppendLine("# Copy an identifier into ssd1= / ssd2= in TempViewer.ini.");
            sb.AppendLine("# NVMe drives usually report: 'Temperature' = composite (NAND / memory chips),");
            sb.AppendLine("# 'Temperature #2' (or higher) = controller / hotspot. Check your drive's spec sheet.");
            sb.AppendLine("# Delete this file and restart TempViewer to regenerate it.");
            sb.AppendLine();
            sb.AppendLine("drive | sensor | identifier | current");
            List<ISensor> sensors = StorageTemperatureSensors();
            if (sensors.Count == 0)
                sb.AppendLine("(no storage temperature sensors found - is the app running as administrator?)");
            foreach (ISensor s in sensors)
                sb.AppendLine(s.Hardware.Name + " | " + s.Name + " | " + s.Identifier + " | " + Fmt(s.Value) + " C");

            sb.AppendLine();
            sb.AppendLine("# For reference: CPU and GPU temperature sensors (optional cpu= / gpu= overrides)");
            foreach (IHardware hw in _computer.Hardware)
            {
                if (hw.HardwareType == HardwareType.Storage) continue;
                var other = new List<ISensor>();
                Collect(hw, other);
                foreach (ISensor s in other)
                    sb.AppendLine(hw.Name + " | " + s.Name + " | " + s.Identifier + " | " + Fmt(s.Value) + " C");
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        public void Dispose()
        {
            try { _computer.Close(); } catch { }
        }

        // ---- helpers ----

        private static string Fmt(float? v) => v.HasValue ? v.Value.ToString("0.#", CultureInfo.InvariantCulture) : "n/a";

        private static void UpdateDeep(IHardware hw)
        {
            try { hw.Update(); } catch { }
            foreach (IHardware sub in hw.SubHardware)
                UpdateDeep(sub);
        }

        private static void Collect(IHardware hw, List<ISensor> into)
        {
            foreach (ISensor s in hw.Sensors)
                if (s.SensorType == SensorType.Temperature)
                    into.Add(s);
            foreach (IHardware sub in hw.SubHardware)
                Collect(sub, into);
        }

        private void AddOwner(ISensor s)
        {
            if (s == null) return;
            IHardware owner = s.Hardware;
            if (!_toUpdate.Contains(owner))
                _toUpdate.Add(owner);
        }

        private ISensor Find(string identifier)
        {
            if (string.IsNullOrWhiteSpace(identifier)) return null;
            foreach (IHardware hw in _computer.Hardware)
            {
                ISensor s = FindIn(hw, identifier);
                if (s != null) return s;
            }
            return null;
        }

        private static ISensor FindIn(IHardware hw, string identifier)
        {
            foreach (ISensor s in hw.Sensors)
                if (s.SensorType == SensorType.Temperature && string.Equals(s.Identifier.ToString(), identifier, StringComparison.OrdinalIgnoreCase))
                    return s;
            foreach (IHardware sub in hw.SubHardware)
            {
                ISensor s = FindIn(sub, identifier);
                if (s != null) return s;
            }
            return null;
        }

        private ISensor AutoCpu()
        {
            foreach (IHardware hw in _computer.Hardware)
            {
                if (hw.HardwareType != HardwareType.Cpu) continue;
                var temps = new List<ISensor>();
                Collect(hw, temps);
                // AMD: Tctl/Tdie, Intel: CPU Package, fallback: Core Max / Core Average / first.
                return ByName(temps, "Core (Tctl/Tdie)") ?? ByName(temps, "CPU Package") ?? ByName(temps, "Core (Tctl)")
                    ?? ByName(temps, "Core Max") ?? ByName(temps, "Core Average") ?? (temps.Count > 0 ? temps[0] : null);
            }
            return null;
        }

        private ISensor AutoGpu()
        {
            // Prefer discrete GPUs over integrated.
            HardwareType[] order = { HardwareType.GpuNvidia, HardwareType.GpuAmd, HardwareType.GpuIntel };
            foreach (HardwareType type in order)
            {
                foreach (IHardware hw in _computer.Hardware)
                {
                    if (hw.HardwareType != type) continue;
                    var temps = new List<ISensor>();
                    Collect(hw, temps);
                    ISensor s = ByName(temps, "GPU Core") ?? (temps.Count > 0 ? temps[0] : null);
                    if (s != null) return s;
                }
            }
            return null;
        }

        private static ISensor ByName(List<ISensor> list, string name)
        {
            foreach (ISensor s in list)
                if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
                    return s;
            return null;
        }
    }
}
