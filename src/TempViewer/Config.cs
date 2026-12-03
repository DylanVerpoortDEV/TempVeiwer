using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace TempViewer
{
    /// <summary>Thresholds for one reading: below Warn = OK colour, Warn..Hot = warn colour, >= Hot = hot colour.</summary>
    internal readonly struct Threshold
    {
        public readonly float Warn;
        public readonly float Hot;
        public Threshold(float warn, float hot) { Warn = warn; Hot = hot; }
    }

    /// <summary>Plain key=value settings file (TempViewer.ini) next to the exe.</summary>
    internal sealed class Config
    {
        public static readonly string BaseDir = AppDomain.CurrentDomain.BaseDirectory;
        public static readonly string IniPath = Path.Combine(BaseDir, "TempViewer.ini");
        public static readonly string SensorsPath = Path.Combine(BaseDir, "sensors.txt");

        public string CpuSensor = "";   // optional override (identifier), empty = auto
        public string GpuSensor = "";   // optional override (identifier), empty = auto
        public string Ssd1 = "";
        public string Ssd2 = "";
        public string Ssd1Label = "SSD";
        public string Ssd2Label = "HOT";

        public Threshold Cpu = new Threshold(70, 85);
        public Threshold Gpu = new Threshold(70, 83);
        public Threshold Ssd = new Threshold(55, 70);
        public Threshold Ram;           // GB, defaults to 75% / 90% of installed RAM

        public Color ColorOk = Color.White;
        public Color ColorWarn = Color.FromArgb(255, 200, 0);
        public Color ColorHot = Color.FromArgb(255, 59, 48);
        public Color ColorLabel = Color.FromArgb(190, 190, 190);

        public bool ShowLabel = true;
        public string IconFont = "";    // empty = Bahnschrift SemiBold Condensed

        public int PollMs = 2000;
        public int CycleMs = 3000;
        public bool PawnIoWarned;

        public bool FileExisted { get; private set; }

        public static Config Load(double totalRamGb)
        {
            var c = new Config { Ram = new Threshold((float)Math.Round(totalRamGb * 0.75, 1), (float)Math.Round(totalRamGb * 0.90, 1)) };
            if (!File.Exists(IniPath))
                return c;

            c.FileExisted = true;
            foreach (KeyValuePair<string, string> kv in Read())
            {
                string v = kv.Value;
                switch (kv.Key.ToLowerInvariant())
                {
                    case "cpu": c.CpuSensor = v; break;
                    case "gpu": c.GpuSensor = v; break;
                    case "ssd1": c.Ssd1 = v; break;
                    case "ssd2": c.Ssd2 = v; break;
                    case "ssd1label": if (v.Length > 0) c.Ssd1Label = v; break;
                    case "ssd2label": if (v.Length > 0) c.Ssd2Label = v; break;
                    case "cpuwarn": c.Cpu = new Threshold(F(v, c.Cpu.Warn), c.Cpu.Hot); break;
                    case "cpuhot": c.Cpu = new Threshold(c.Cpu.Warn, F(v, c.Cpu.Hot)); break;
                    case "gpuwarn": c.Gpu = new Threshold(F(v, c.Gpu.Warn), c.Gpu.Hot); break;
                    case "gpuhot": c.Gpu = new Threshold(c.Gpu.Warn, F(v, c.Gpu.Hot)); break;
                    case "ssdwarn": c.Ssd = new Threshold(F(v, c.Ssd.Warn), c.Ssd.Hot); break;
                    case "ssdhot": c.Ssd = new Threshold(c.Ssd.Warn, F(v, c.Ssd.Hot)); break;
                    case "ramwarn": c.Ram = new Threshold(F(v, c.Ram.Warn), c.Ram.Hot); break;
                    case "ramhot": c.Ram = new Threshold(c.Ram.Warn, F(v, c.Ram.Hot)); break;
                    case "colorok": c.ColorOk = Col(v, c.ColorOk); break;
                    case "colorwarn": c.ColorWarn = Col(v, c.ColorWarn); break;
                    case "colorhot": c.ColorHot = Col(v, c.ColorHot); break;
                    case "colorlabel": c.ColorLabel = Col(v, c.ColorLabel); break;
                    case "showlabel": c.ShowLabel = !(v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase)); break;
                    case "iconfont": c.IconFont = v; break;
                    case "pollms": c.PollMs = Math.Max(500, (int)F(v, c.PollMs)); break;
                    case "cyclems": c.CycleMs = Math.Max(500, (int)F(v, c.CycleMs)); break;
                    case "pawnio_warned": c.PawnIoWarned = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                }
            }
            return c;
        }

        /// <summary>Writes a fully commented default file (first run).</summary>
        public void WriteDefault()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# TempViewer settings. Edit, then use tray menu > Reload config (or restart).");
            sb.AppendLine("# Lines starting with # are comments.");
            sb.AppendLine();
            sb.AppendLine("# Storage sensors to show. Pick two identifiers from sensors.txt");
            sb.AppendLine("# (delete sensors.txt and restart to regenerate it).");
            sb.AppendLine("ssd1=" + Ssd1);
            sb.AppendLine("ssd1Label=" + Ssd1Label);
            sb.AppendLine("ssd2=" + Ssd2);
            sb.AppendLine("ssd2Label=" + Ssd2Label);
            sb.AppendLine();
            sb.AppendLine("# Optional: force a CPU/GPU sensor identifier (empty = automatic).");
            sb.AppendLine("cpu=" + CpuSensor);
            sb.AppendLine("gpu=" + GpuSensor);
            sb.AppendLine();
            sb.AppendLine("# Colour thresholds. value >= Warn -> colorWarn, value >= Hot -> colorHot. Temps in C, RAM in GB.");
            sb.AppendLine("cpuWarn=" + S(Cpu.Warn)); sb.AppendLine("cpuHot=" + S(Cpu.Hot));
            sb.AppendLine("gpuWarn=" + S(Gpu.Warn)); sb.AppendLine("gpuHot=" + S(Gpu.Hot));
            sb.AppendLine("ssdWarn=" + S(Ssd.Warn)); sb.AppendLine("ssdHot=" + S(Ssd.Hot));
            sb.AppendLine("ramWarn=" + S(Ram.Warn)); sb.AppendLine("ramHot=" + S(Ram.Hot));
            sb.AppendLine();
            sb.AppendLine("# Colours as #RRGGBB.");
            sb.AppendLine("colorOk=" + Hex(ColorOk));
            sb.AppendLine("colorWarn=" + Hex(ColorWarn));
            sb.AppendLine("colorHot=" + Hex(ColorHot));
            sb.AppendLine("colorLabel=" + Hex(ColorLabel));
            sb.AppendLine();
            sb.AppendLine("# Icon style. showLabel=false drops the tiny label so the number fills the icon (label stays in the tooltip).");
            sb.AppendLine("# iconFont empty = Bahnschrift SemiBold Condensed.");
            sb.AppendLine("showLabel=" + (ShowLabel ? "true" : "false"));
            sb.AppendLine("iconFont=" + IconFont);
            sb.AppendLine();
            sb.AppendLine("# Timing in milliseconds.");
            sb.AppendLine("pollMs=" + PollMs);
            sb.AppendLine("cycleMs=" + CycleMs);
            File.WriteAllText(IniPath, sb.ToString(), new UTF8Encoding(false));
            FileExisted = true;
        }

        /// <summary>Sets one key in the ini, keeping all other lines and comments intact.</summary>
        public static void SetValue(string key, string value)
        {
            try
            {
                var lines = File.Exists(IniPath) ? new List<string>(File.ReadAllLines(IniPath)) : new List<string>();
                bool found = false;
                for (int i = 0; i < lines.Count; i++)
                {
                    string t = lines[i].TrimStart();
                    int eq = t.IndexOf('=');
                    if (eq > 0 && !t.StartsWith("#") && t.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                    {
                        lines[i] = key + "=" + value;
                        found = true;
                    }
                }
                if (!found) lines.Add(key + "=" + value);
                File.WriteAllLines(IniPath, lines, new UTF8Encoding(false));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static IEnumerable<KeyValuePair<string, string>> Read()
        {
            foreach (string raw in File.ReadAllLines(IniPath))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                yield return new KeyValuePair<string, string>(line.Substring(0, eq).Trim(), line.Substring(eq + 1).Trim());
            }
        }

        private static float F(string s, float fallback) =>
            float.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : fallback;

        private static string S(float f) => f.ToString("0.#", CultureInfo.InvariantCulture);

        private static Color Col(string s, Color fallback)
        {
            s = s.TrimStart('#');
            return s.Length == 6 && int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb)
                ? Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF)
                : fallback;
        }

        private static string Hex(Color c) => "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
    }
}
