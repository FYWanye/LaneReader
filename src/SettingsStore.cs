using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace LaneReader
{
    /// <summary>Every knob the overlay has, persisted to overlay.ini.</summary>
    public sealed class OverlaySettings
    {
        // ---- numeric ranges shared by the store and the settings window, so the UI can
        // never accept a value that Load() would silently throw away again. ----
        public const double ResetMsMin = 40.0, ResetMsMax = 2000.0;
        public const double RollWindowMin = 40.0, RollWindowMax = 2000.0;
        public const double MergeMsMin = 0.0, MergeMsMax = 500.0;
        public const double ApproachMin = 0.3, ApproachMax = 8.0;
        public const int OpacityMin = 20, OpacityMax = 100;
        public const double ScrollSpeedMin = 1.0, ScrollSpeedMax = 100.0;
        public const double NoteScaleMin = 0.4, NoteScaleMax = 3.0;
        public const int NoteHeightMin = 0, NoteHeightMax = 1000;
        public const int SizeMin = 240, SizeMax = 10000;
        public const int FontSizeMin = 7, FontSizeMax = 40;
        public const int TargetFpsMin = 30, TargetFpsMax = 360;

        public string Source = "auto";          // auto | live | disk
        public int Planner = 1;                 // 0 Fingering, 1 TimeReset, 2 Hand
        public double ResetMs = 165.0;
        public double RollWindow = 180.0;
        public double MergeMs = 50.0;
        public bool OuterRoll = true;

        public double Approach = 2.0;
        public int Opacity = 90;
        public bool ClickThrough;
        public int X = int.MinValue, Y = int.MinValue, W = 480, H = 760;
        public string ChartPath = "";

        // osu! look
        public string SkinPath = "";
        public bool UseSkin = false;              // built-in rounded blue/white skin until the user imports one
        public bool SkinSync = true;            // judge line follows HitPosition; scroll speed always controls travel time
        public double ScrollSpeed = 30.0;
        public bool ShowStage = true;
        public bool ShowKeys = false;
        public bool ShowLabels = true;
        public bool ShowFps = true;
        /// <summary>Frame rate the overlay renders at. Chosen by the user: probing the
        /// monitor reports virtual display adapters (remote desktop, emulators) instead of
        /// the panel, which made the automatic mode schedule frames no display can show.</summary>
        public int TargetFps = 120;
        public bool ShowBarLines = true;
        public string LaneLabels = "DFJK";
        public bool NoteImages = true;          // draw skin note bitmaps, else colour blocks
        public double NoteScale = 1.0;
        public int NoteHeight = 0;              // pixels, 0 = automatic from skin/lane geometry

        public const int DefaultKeyHeight = 46;

        // ---- full visual customization (hex = RRGGBB, empty = automatic) ----
        public string StageBg = "07070B";
        public int StageBgA = 108;
        public int ColTintA = 13;
        public string JudgeLineColor = "FFFFFF";
        public int JudgeLineA = 78;
        public string BarLineColor = "FFFFFF";
        public int BarLineA = 52;
        public int KeyHeight = DefaultKeyHeight; // locked; receptors keep their original size
        public string NoteColor0 = "", NoteColor1 = "", NoteColor2 = "", NoteColor3 = "";

        public int HdrFontSize = 10;
        public int SubFontSize = 9;
        public string HdrColor = "F0F0F5";
        public string StatusColor = "D0D0DC";
        public string PlanColor = "A8A8B8";
        public bool ShowTitle = true;
        public bool ShowStatus = true;
        public bool ShowPlan = true;

        public int KeyLabelSize = 11;
        public string KeyLabelColor = "F5F5FA";
        public bool ShowKeyLabels = false;

        public OverlaySettings Clone()
        {
            return (OverlaySettings)MemberwiseClone();
        }

        /// <summary>Copies every persisted field of <paramref name="other"/> into this instance.</summary>
        public void CopyFrom(OverlaySettings other)
        {
            if (other == null) return;
            Source = other.Source;
            Planner = other.Planner;
            ResetMs = other.ResetMs;
            RollWindow = other.RollWindow;
            MergeMs = other.MergeMs;
            OuterRoll = other.OuterRoll;
            Approach = other.Approach;
            Opacity = other.Opacity;
            ClickThrough = other.ClickThrough;
            X = other.X;
            Y = other.Y;
            W = other.W;
            H = other.H;
            ChartPath = other.ChartPath;
            SkinPath = other.SkinPath;
            UseSkin = other.UseSkin;
            SkinSync = other.SkinSync;
            ScrollSpeed = other.ScrollSpeed;
            ShowStage = other.ShowStage;
            ShowKeys = other.ShowKeys;
            ShowLabels = other.ShowLabels;
            ShowFps = other.ShowFps;
            TargetFps = other.TargetFps;
            ShowBarLines = other.ShowBarLines;
            LaneLabels = other.LaneLabels;
            NoteImages = other.NoteImages;
            NoteScale = other.NoteScale;
            NoteHeight = other.NoteHeight;
            StageBg = other.StageBg;
            StageBgA = other.StageBgA;
            ColTintA = other.ColTintA;
            JudgeLineColor = other.JudgeLineColor;
            JudgeLineA = other.JudgeLineA;
            BarLineColor = other.BarLineColor;
            BarLineA = other.BarLineA;
            KeyHeight = other.KeyHeight;
            NoteColor0 = other.NoteColor0;
            NoteColor1 = other.NoteColor1;
            NoteColor2 = other.NoteColor2;
            NoteColor3 = other.NoteColor3;
            HdrFontSize = other.HdrFontSize;
            SubFontSize = other.SubFontSize;
            HdrColor = other.HdrColor;
            StatusColor = other.StatusColor;
            PlanColor = other.PlanColor;
            ShowTitle = other.ShowTitle;
            ShowStatus = other.ShowStatus;
            ShowPlan = other.ShowPlan;
            KeyLabelSize = other.KeyLabelSize;
            KeyLabelColor = other.KeyLabelColor;
            ShowKeyLabels = other.ShowKeyLabels;
        }

        // ---- culture independent parsing, shared with the settings window ----

        public static bool TryParseInt(string text, int min, int max, out int value)
        {
            value = 0;
            if (text == null) return false;
            int parsed;
            if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) return false;
            if (parsed < min || parsed > max) return false;
            value = parsed;
            return true;
        }

        public static bool TryParseDouble(string text, double min, double max, out double value)
        {
            value = 0.0;
            if (text == null) return false;
            double parsed;
            if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) return false;
            if (parsed < min || parsed > max) return false;
            value = parsed;
            return true;
        }

        public static string FormatDouble(double value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Lane key labels are four single-character captions drawn on the receptors.
        /// Accept exactly four letters/digits; anything else (stale garbled text from an
        /// older build's picker, shorter or longer strings) falls back to the defaults
        /// so the overlay never draws junk characters on the keys.
        /// </summary>
        public static string NormalizeLaneLabels(string raw)
        {
            const string fallback = "DFJK";
            if (string.IsNullOrEmpty(raw)) return fallback;
            string t = raw.Trim();
            if (t.Length < 4) return fallback;
            for (int k = 0; k < 4; k++)
                if (!char.IsLetterOrDigit(t[k])) return fallback;
            return t.Substring(0, 4);
        }

        private static bool IsTrue(string v)
        {
            return v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
        }

        public static OverlaySettings Load(string path)
        {
            var s = new OverlaySettings();
            try
            {
                if (!File.Exists(path)) return s;
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    string[] kv = line.Split(new char[] { '=' }, 2);
                    if (kv.Length != 2) continue;
                    string k = kv[0].Trim(), v = kv[1].Trim();
                    int i; double d;
                    switch (k)
                    {
                        case "source": if (v == "live" || v == "disk") s.Source = v; break;
                        case "planner": if (TryParseInt(v, 0, 2, out i)) s.Planner = i; break;
                        case "resetMs": if (TryParseDouble(v, ResetMsMin, ResetMsMax, out d)) s.ResetMs = d; break;
                        case "rollWindow": if (TryParseDouble(v, RollWindowMin, RollWindowMax, out d)) s.RollWindow = d; break;
                        case "mergeMs": if (TryParseDouble(v, MergeMsMin, MergeMsMax, out d)) s.MergeMs = d; break;
                        case "outerRoll": s.OuterRoll = v != "0" && !string.Equals(v, "false", StringComparison.OrdinalIgnoreCase); break;
                        case "approach": if (TryParseDouble(v, ApproachMin, ApproachMax, out d)) s.Approach = d; break;
                        case "opacity": if (TryParseInt(v, OpacityMin, OpacityMax, out i)) s.Opacity = i; break;
                        case "clickThrough": s.ClickThrough = IsTrue(v); break;
                        case "x": if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out i)) s.X = i; break;
                        case "y": if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out i)) s.Y = i; break;
                        case "w": if (TryParseInt(v, SizeMin, SizeMax, out i)) s.W = i; break;
                        case "h": if (TryParseInt(v, SizeMin, SizeMax, out i)) s.H = i; break;
                        case "chartPath": s.ChartPath = v; break;
                        case "skinPath": s.SkinPath = v; break;
                        case "useSkin": s.UseSkin = IsTrue(v); break;
                        case "skinSync": s.SkinSync = IsTrue(v); break;
                        case "scrollSpeed": if (TryParseDouble(v, ScrollSpeedMin, ScrollSpeedMax, out d)) s.ScrollSpeed = d; break;
                        case "showStage": s.ShowStage = IsTrue(v); break;
                        case "showKeys": s.ShowKeys = false; break;
                        case "showLabels": s.ShowLabels = IsTrue(v); break;
                        case "showFps": s.ShowFps = IsTrue(v); break;
                        case "targetFps": if (TryParseInt(v, TargetFpsMin, TargetFpsMax, out i)) s.TargetFps = i; break;
                        case "showBarLines": s.ShowBarLines = IsTrue(v); break;
                        case "laneLabels": s.LaneLabels = NormalizeLaneLabels(v); break;
                        case "noteImages": s.NoteImages = v != "0" && !string.Equals(v, "false", StringComparison.OrdinalIgnoreCase); break;
                        case "noteScale": if (TryParseDouble(v, NoteScaleMin, NoteScaleMax, out d)) s.NoteScale = d; break;
                        case "noteHeight": if (TryParseInt(v, NoteHeightMin, NoteHeightMax, out i)) s.NoteHeight = i; break;
                        case "stageBg": if (v.Length > 0) s.StageBg = v; break;
                        case "stageBgA": if (TryParseInt(v, 0, 255, out i)) s.StageBgA = i; break;
                        case "colTintA": if (TryParseInt(v, 0, 120, out i)) s.ColTintA = i; break;
                        case "judgeLineColor": if (v.Length > 0) s.JudgeLineColor = v; break;
                        case "judgeLineA": if (TryParseInt(v, 0, 255, out i)) s.JudgeLineA = i; break;
                        case "barLineColor": if (v.Length > 0) s.BarLineColor = v; break;
                        case "barLineA": if (TryParseInt(v, 0, 255, out i)) s.BarLineA = i; break;
                        case "keyHeight": break; // legacy key, intentionally locked to the default
                        case "noteColor0": s.NoteColor0 = v; break;
                        case "noteColor1": s.NoteColor1 = v; break;
                        case "noteColor2": s.NoteColor2 = v; break;
                        case "noteColor3": s.NoteColor3 = v; break;
                        case "hdrFontSize": if (TryParseInt(v, FontSizeMin, FontSizeMax, out i)) s.HdrFontSize = i; break;
                        case "subFontSize": if (TryParseInt(v, FontSizeMin, FontSizeMax, out i)) s.SubFontSize = i; break;
                        case "hdrColor": if (v.Length > 0) s.HdrColor = v; break;
                        case "statusColor": if (v.Length > 0) s.StatusColor = v; break;
                        case "planColor": if (v.Length > 0) s.PlanColor = v; break;
                        case "showTitle": s.ShowTitle = IsTrue(v); break;
                        case "showStatus": s.ShowStatus = IsTrue(v); break;
                        case "showPlan": s.ShowPlan = IsTrue(v); break;
                        case "keyLabelSize": if (TryParseInt(v, FontSizeMin, FontSizeMax, out i)) s.KeyLabelSize = i; break;
                        case "keyLabelColor": if (v.Length > 0) s.KeyLabelColor = v; break;
                        case "showKeyLabels": s.ShowKeyLabels = false; break;
                    }
                }
            }
            catch { }
            return s;
        }

        /// <summary>Parses "RRGGBB" / "AARRGGBB" hex; empty or bad input yields the fallback.</summary>
        public static System.Drawing.Color ParseHexColor(string s, System.Drawing.Color fallback)
        {
            if (string.IsNullOrEmpty(s)) return fallback;
            try
            {
                string h = s.Trim().TrimStart('#');
                if (h.Length == 6)
                    return System.Drawing.Color.FromArgb(
                        Convert.ToInt32(h.Substring(0, 2), 16),
                        Convert.ToInt32(h.Substring(2, 2), 16),
                        Convert.ToInt32(h.Substring(4, 2), 16));
                if (h.Length == 8)
                    return System.Drawing.Color.FromArgb(
                        Convert.ToInt32(h.Substring(0, 2), 16),
                        Convert.ToInt32(h.Substring(2, 2), 16),
                        Convert.ToInt32(h.Substring(4, 2), 16),
                        Convert.ToInt32(h.Substring(6, 2), 16));
            }
            catch { }
            return fallback;
        }

        /// <summary>
        /// Atomically persists the settings: the text goes to a temporary file in the same
        /// directory first and only then replaces the target, so a crash or a full disk can
        /// never leave a half written overlay.ini behind. Failures are NOT swallowed: the
        /// caller gets an IOException (or uses <see cref="TrySave"/> for a bool).
        /// </summary>
        public void Save(string path)
        {
            string temp = path + ".tmp";
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# LaneReader overlay settings");
                sb.AppendLine("source=" + Source);
                sb.AppendLine("planner=" + Planner);
                sb.AppendLine("resetMs=" + FormatDouble(ResetMs));
                sb.AppendLine("rollWindow=" + FormatDouble(RollWindow));
                sb.AppendLine("mergeMs=" + FormatDouble(MergeMs));
                sb.AppendLine("outerRoll=" + (OuterRoll ? "1" : "0"));
                sb.AppendLine("approach=" + FormatDouble(Approach));
                sb.AppendLine("opacity=" + Opacity);
                sb.AppendLine("clickThrough=" + (ClickThrough ? "1" : "0"));
                sb.AppendLine("x=" + X);
                sb.AppendLine("y=" + Y);
                sb.AppendLine("w=" + W);
                sb.AppendLine("h=" + H);
                sb.AppendLine("chartPath=" + ChartPath);
                sb.AppendLine("skinPath=" + SkinPath);
                sb.AppendLine("useSkin=" + (UseSkin ? "1" : "0"));
                sb.AppendLine("skinSync=" + (SkinSync ? "1" : "0"));
                sb.AppendLine("scrollSpeed=" + FormatDouble(ScrollSpeed));
                sb.AppendLine("showStage=" + (ShowStage ? "1" : "0"));
                sb.AppendLine("showKeys=" + (ShowKeys ? "1" : "0"));
                sb.AppendLine("showLabels=" + (ShowLabels ? "1" : "0"));
                sb.AppendLine("showFps=" + (ShowFps ? "1" : "0"));
                sb.AppendLine("targetFps=" + TargetFps);
                sb.AppendLine("showBarLines=" + (ShowBarLines ? "1" : "0"));
                sb.AppendLine("laneLabels=" + LaneLabels);
                sb.AppendLine("noteImages=" + (NoteImages ? "1" : "0"));
                sb.AppendLine("noteScale=" + FormatDouble(NoteScale));
                sb.AppendLine("noteHeight=" + NoteHeight);
                sb.AppendLine("stageBg=" + StageBg);
                sb.AppendLine("stageBgA=" + StageBgA);
                sb.AppendLine("colTintA=" + ColTintA);
                sb.AppendLine("judgeLineColor=" + JudgeLineColor);
                sb.AppendLine("judgeLineA=" + JudgeLineA);
                sb.AppendLine("barLineColor=" + BarLineColor);
                sb.AppendLine("barLineA=" + BarLineA);
                sb.AppendLine("keyHeight=" + DefaultKeyHeight);
                sb.AppendLine("noteColor0=" + NoteColor0);
                sb.AppendLine("noteColor1=" + NoteColor1);
                sb.AppendLine("noteColor2=" + NoteColor2);
                sb.AppendLine("noteColor3=" + NoteColor3);
                sb.AppendLine("hdrFontSize=" + HdrFontSize);
                sb.AppendLine("subFontSize=" + SubFontSize);
                sb.AppendLine("hdrColor=" + HdrColor);
                sb.AppendLine("statusColor=" + StatusColor);
                sb.AppendLine("planColor=" + PlanColor);
                sb.AppendLine("showTitle=" + (ShowTitle ? "1" : "0"));
                sb.AppendLine("showStatus=" + (ShowStatus ? "1" : "0"));
                sb.AppendLine("showPlan=" + (ShowPlan ? "1" : "0"));
                sb.AppendLine("keyLabelSize=" + KeyLabelSize);
                sb.AppendLine("keyLabelColor=" + KeyLabelColor);
                sb.AppendLine("showKeyLabels=" + (ShowKeyLabels ? "1" : "0"));

                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

                File.WriteAllText(temp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    string backup = path + ".bak";
                    File.Replace(temp, path, backup, true);
                    if (File.Exists(backup)) File.Delete(backup);
                }
                else File.Move(temp, path);
            }
            catch (Exception ex)
            {
                throw new IOException("无法保存 LaneReader 设置：" + path, ex);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch { }
            }
        }

        /// <summary>Boolean flavour of <see cref="Save"/> for callers that cannot use exceptions.</summary>
        public bool TrySave(string path, out string error)
        {
            error = "";
            try
            {
                Save(path);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
