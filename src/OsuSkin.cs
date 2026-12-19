using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace LaneReader
{
    /// <summary>
    /// Loads an osu!mania skin folder the way osu! itself would: skin.ini layout
    /// ([Mania] columns / HitPosition, [Colours] combo colours) plus the mania
    /// bitmap set (mania-noteN / mania-noteNH / mania-noteNL / mania-keyN(D) /
    /// mania-stage-*), preferring @2x variants. Missing elements fall back to
    /// generic names and then to any fallback folders provided, so a partial
    /// skin still renders as much as possible.
    /// </summary>
    public sealed class OsuSkin : IDisposable
    {
        public string Name = "";
        public string Dir = "";
        public bool Valid { get { return Dir.Length > 0; } }

        // [Mania] layout, in osu! playfield units (playfield is 512 wide / 480 tall).
        public double HitPosition = 402.0;
        public double ColumnStart = double.NaN;
        public double ColumnSpacing = double.NaN;
        public double ColumnWidth = double.NaN;
        public double ColumnLineWidth = double.NaN;
        public double BarlineHeight = double.NaN;

        public readonly Color[] ComboColors = {
            Color.FromArgb(255, 192, 0),    // osu! default combo colours
            Color.FromArgb(0, 202, 0),
            Color.FromArgb(18, 124, 255),
            Color.FromArgb(242, 24, 57)
        };

        public readonly Bitmap[] Notes = new Bitmap[4];
        public readonly Bitmap[] NotesH = new Bitmap[4];   // hold head
        public readonly Bitmap[] NotesL = new Bitmap[4];   // hold body (tiled)
        public readonly Bitmap[] Keys = new Bitmap[4];
        public readonly Bitmap[] KeysD = new Bitmap[4];
        public Bitmap StageLeft, StageRight, StageBottom, StageLight, StageHint;

        public void Dispose()
        {
            for (int i = 0; i < 4; i++)
            {
                DisposeOf(Notes[i]); Notes[i] = null;
                DisposeOf(NotesH[i]); NotesH[i] = null;
                DisposeOf(NotesL[i]); NotesL[i] = null;
                DisposeOf(Keys[i]); Keys[i] = null;
                DisposeOf(KeysD[i]); KeysD[i] = null;
            }
            DisposeOf(StageLeft); StageLeft = null;
            DisposeOf(StageRight); StageRight = null;
            DisposeOf(StageBottom); StageBottom = null;
            DisposeOf(StageLight); StageLight = null;
            DisposeOf(StageHint); StageHint = null;
        }

        private static void DisposeOf(Bitmap b)
        {
            if (b != null)
            {
                try { b.Dispose(); }
                catch { }
            }
        }

        /// <summary>Skin folders the overlay should consider, best first.</summary>
        public static List<string> Discover(string preferred)
        {
            var list = new List<string>();
            if (File.Exists(preferred) &&
                (string.Equals(Path.GetExtension(preferred), ".osk", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(Path.GetExtension(preferred), ".zip", StringComparison.OrdinalIgnoreCase)))
            {
                string error;
                AddDir(list, OsuSkinImporter.ImportArchive(preferred, out error));
            }
            else
            {
                AddDir(list, preferred);
            }
            // An explicit skin must stay coherent: do not blend missing elements from an
            // unrelated osu! skin. Only use the built-in discovery set when nothing valid
            // was explicitly selected.
            if (list.Count == 0)
            {
                foreach (string drive in new[] { "E:\\", "D:\\", "C:\\" })
                {
                    AddDir(list, Path.Combine(drive, "CCW_Test", "osu_skin"));
                    AddDir(list, Path.Combine(drive, "CCW_Test", "osu_skin_scaled"));
                }
                AddDir(list, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "osu", "Skins"));
            }
            return list;
        }

        private static void AddDir(List<string> list, string p)
        {
            if (string.IsNullOrEmpty(p)) return;
            try
            {
                string full = Path.GetFullPath(p);
                if (File.Exists(full) && string.Equals(Path.GetExtension(full), ".png", StringComparison.OrdinalIgnoreCase))
                    full = Path.GetDirectoryName(full);
                if (Directory.Exists(full) && !list.Contains(full)) list.Add(full);
            }
            catch { }
        }

        /// <summary>
        /// Loads <paramref name="dir"/>; every bitmap that cannot be found there is
        /// searched in <paramref name="fallbacks"/> in order.
        /// </summary>
        public static OsuSkin Load(string dir, IList<string> fallbacks, out string error)
        {
            error = "";
            var skin = new OsuSkin();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                error = "皮肤文件夹不存在";
                return skin;
            }
            skin.Dir = dir;
            skin.Name = new DirectoryInfo(dir).Name;

            string iniPath = Path.Combine(dir, "skin.ini");
            if (File.Exists(iniPath)) ParseIni(iniPath, skin);

            for (int i = 0; i < 4; i++)
            {
                int n = i + 1;
                skin.Notes[i] = Find(dir, fallbacks,
                    "mania-note" + n, "note" + n, "mania-noteS", "mania-note1");
                skin.NotesH[i] = Find(dir, fallbacks,
                    "mania-note" + n + "H", "mania-noteS" + "H", "mania-note" + n);
                skin.NotesL[i] = FindHoldBody(dir, fallbacks,
                    "mania-note" + n + "L", "mania-noteS" + "L");
                skin.Keys[i] = Find(dir, fallbacks,
                    "mania-key" + n, "mania-keyS", "key" + n, "key", "mania-key1");
                skin.KeysD[i] = Find(dir, fallbacks,
                    "mania-key" + n + "D", "mania-keySD", "key" + n + "D", "keyD", "mania-key1D");
            }

            skin.StageLeft = Find(dir, fallbacks, "mania-stage-left");
            skin.StageRight = Find(dir, fallbacks, "mania-stage-right");
            skin.StageBottom = Find(dir, fallbacks, "mania-stage-bottom");
            skin.StageLight = Find(dir, fallbacks, "mania-stage-light");
            skin.StageHint = Find(dir, fallbacks, "mania-stage-hint");
            return skin;
        }

        private static Bitmap Find(string dir, IList<string> fallbacks, params string[] names)
        {
            string path = FindPath(dir, fallbacks, names);
            if (path == null) return null;
            try { return new Bitmap(path); }
            catch { return null; }
        }

        private static Bitmap FindHoldBody(string dir, IList<string> fallbacks, params string[] names)
        {
            string path = FindPath(dir, fallbacks, names);
            if (path == null) return null;
            Bitmap source = null;
            try
            {
                source = new Bitmap(path);
                if (source.Height <= 256)
                {
                    Bitmap result = source;
                    source = null;
                    return result;
                }

                int sourceY = (source.Height - Math.Min(64, source.Height)) / 2;
                int sourceH = Math.Min(64, source.Height);
                int width = Math.Min(512, source.Width);
                int height = Math.Max(8, (int)(width * sourceH / (float)source.Width));
                height = Math.Min(128, height);
                Bitmap tile = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(tile))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                    g.DrawImage(source, new Rectangle(0, 0, width, height),
                        new Rectangle(0, sourceY, source.Width, sourceH), GraphicsUnit.Pixel);
                }
                source.Dispose();
                source = null;
                return tile;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (source != null) source.Dispose();
            }
        }

        private static string FindPath(string dir, IList<string> fallbacks, string[] names)
        {
            var dirs = new List<string>();
            if (!string.IsNullOrEmpty(dir)) dirs.Add(dir);
            if (fallbacks != null) foreach (string f in fallbacks) if (!string.IsNullOrEmpty(f) && !dirs.Contains(f)) dirs.Add(f);
            // Specific names win over generic ones, even when the specific file lives in a
            // fallback folder and the generic one lives in the primary folder.
            foreach (string n in names)
            {
                if (string.IsNullOrEmpty(n)) continue;
                foreach (string d in dirs)
                {
                    foreach (string suffix in new[] { "@2x.png", ".png" })
                    {
                        string p = Path.Combine(d, n + suffix);
                        if (File.Exists(p))
                            return p;
                    }
                }
            }
            return null;
        }

        private static void ParseIni(string path, OsuSkin skin)
        {
            string section = "";
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
                if (line[0] == '[' && line[line.Length - 1] == ']')
                {
                    section = line.Substring(1, line.Length - 2).Trim();
                    continue;
                }
                int eq = line.IndexOf(':');
                if (eq < 0) eq = line.IndexOf('=');
                if (eq < 0) continue;
                string key = line.Substring(0, eq).Trim();
                string val = line.Substring(eq + 1).Trim();

                if (section.Equals("Mania", StringComparison.OrdinalIgnoreCase))
                {
                    double d;
                    if (double.TryParse(val, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out d))
                    {
                        switch (key.ToLowerInvariant())
                        {
                            case "hitposition": if (d >= 10 && d <= 5000) skin.HitPosition = d; break;
                            case "columnstart": skin.ColumnStart = d; break;
                            case "columnspacing": skin.ColumnSpacing = d; break;
                            case "columnwidth": skin.ColumnWidth = d; break;
                            case "columnlinewidth": skin.ColumnLineWidth = d; break;
                            case "barlineheight": skin.BarlineHeight = d; break;
                        }
                    }
                }
                else if (section.Equals("Colours", StringComparison.OrdinalIgnoreCase))
                {
                    int idx = -1;
                    string k = key.ToLowerInvariant();
                    if (k.StartsWith("combo") && int.TryParse(k.Substring(5), out idx) && idx >= 1 && idx <= 4)
                    {
                        Color c = ParseColor(val);
                        if (c != Color.Empty) skin.ComboColors[idx - 1] = c;
                    }
                }
            }
        }

        private static Color ParseColor(string s)
        {
            string[] parts = s.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) return Color.Empty;
            int r, g, b;
            if (int.TryParse(parts[0].Trim(), out r) && int.TryParse(parts[1].Trim(), out g) &&
                int.TryParse(parts[2].Trim(), out b))
            {
                r = Math.Max(0, Math.Min(255, r));
                g = Math.Max(0, Math.Min(255, g));
                b = Math.Max(0, Math.Min(255, b));
                return Color.FromArgb(r, g, b);
            }
            return Color.Empty;
        }
    }
}
