using System;
using System.Collections.Generic;
using System.IO;

namespace LaneReader
{
    /// <summary>
    /// Reads a .adofai level straight from disk (public JSON format, zero injection).
    /// Reproduces scrLevelMaker.CalculateFloorEntryTimes closely enough for lane planning:
    /// tile duration = |angle|/180 beats; BPM changes from SetSpeed events in "actions".
    /// The chart's settings.offset is an editor field and is deliberately ignored;
    /// the live song clock (read-only RPM) supplies the actual playhead.
    /// </summary>
    public sealed class AdofaiChart
    {
        public string Path = "";
        public string Title = "";
        public double BaseBpm = 120;
        public double Offset;   // kept for reference only; not applied to beats
        public Beat[] Beats = new Beat[0];

        private long _mtime;
        private long _length;

        public bool ChangedOnDisk()
        {
            try
            {
                var fi = new FileInfo(Path);
                if (!fi.Exists) return true;
                return fi.LastWriteTimeUtc.Ticks != _mtime || fi.Length != _length;
            }
            catch { return true; }
        }

        public bool Load(string path, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) { error = "谱面文件不存在"; return false; }
            string json;
            try { json = File.ReadAllText(path); }
            catch (Exception ex) { error = "读取失败: " + ex.Message; return false; }

            object rootObj;
            try { rootObj = MiniJson.Parse(json); }
            catch { error = "JSON 解析失败"; return false; }
            if (!(rootObj is Dictionary<string, object>)) { error = "JSON 解析失败"; return false; }
            Dictionary<string, object> root = (Dictionary<string, object>)rootObj;
            Path = path;
            try
            {
                var fi = new FileInfo(path);
                _mtime = fi.LastWriteTimeUtc.Ticks;
                _length = fi.Length;
            }
            catch { }

            Dictionary<string, object> settings = Obj(root, "settings");
            BaseBpm = Num(settings, "bpm", Num(settings, "beatsPerMinute", 120));
            if (BaseBpm < 1 || BaseBpm > 1000) BaseBpm = 120;
            Offset = Num(settings, "offset", 0);
            Title = TitleText.Clean(Str(settings, "song", Str(settings, "artist", System.IO.Path.GetFileNameWithoutExtension(path))));

            // Collect SetSpeed events from BOTH "actions" (v15+ flat) and timingGroups[].events.
            var speedEvents = new List<SpeedEvent>();
            List<object> actions = Arr(root, "actions");
            GatherSpeeds(actions, speedEvents);
            List<object> groups = Arr(settings, "timingGroups");
            foreach (object go in groups)
            {
                Dictionary<string, object> g = go as Dictionary<string, object>;
                if (g != null) GatherSpeeds(Arr(g, "events"), speedEvents);
            }

            // Hold events (SetHold) from actions: floor = start tile, duration = beats held.
            var holds = new Dictionary<int, double>();
            foreach (object ao in actions)
            {
                Dictionary<string, object> e = ao as Dictionary<string, object>;
                if (e == null) continue;
                if (Str(e, "eventType", "") == "SetHold")
                    holds[(int)Num(e, "floor", 0)] = Math.Abs(Num(e, "duration", 0));
            }

            // Tile list.
            List<object> tiles = Arr(root, "pathData");
            if (tiles.Count == 0) tiles = Arr(root, "levels");
            if (tiles.Count == 0 && root.ContainsKey("angleData") && root["angleData"] is List<object>)
                tiles = (List<object>)root["angleData"];

            // Fold midspin pairs: an angle of 999 (or '!' tile) is a marker that shares its
            // predecessor's entry time - the pair is ONE press. The marked predecessor spends
            // 0 beats reaching it; the marker itself spends 2 beats (a full 360 turn) reaching
            // the next tile. This mirrors the mod's midspin folding and the game's own
            // scrLevelMaker.CalculateFloorEntryTimes behaviour.
            var fold = new List<TileDesc>();
            for (int i = 0; i < tiles.Count; i++)
            {
                double angle = 180;
                double hold = 0;
                object tile = tiles[i];
                if (tile is Dictionary<string, object>)
                {
                    Dictionary<string, object> d = (Dictionary<string, object>)tile;
                    angle = Num(d, "angle", 180);
                    hold = Num(d, "holdLength", 0);
                    if (Str(d, "eventType", "") == "Twirl" && angle == 0) angle = 180;
                }
                else if (tile is double || tile is int || tile is long || tile is float)
                    angle = Convert.ToDouble(tile);
                else if (tile is string)
                {
                    string s = (string)tile;
                    if (s == "!") angle = 999;
                    else { double a; if (double.TryParse(s, out a)) angle = a; }
                }
                if (holds.ContainsKey(i)) hold = holds[i];
                bool hasHold = hold > 0;

                if (Math.Abs(angle - 999) < 0.01)
                {
                    // The previous tile is flagged midspin: it reaches this marker in 0 beats.
                    if (fold.Count > 0)
                    {
                        TileDesc prev = fold[fold.Count - 1];
                        prev.Beats = 0;
                        fold[fold.Count - 1] = prev;
                    }
                    // The marker is a 2-beat turn but NOT a separate press.
                    fold.Add(new TileDesc { Source = i, Beats = 2.0, Skip = true, Hold = hasHold });
                }
                else
                {
                    // In ADOFAI's angleData, each value is the RELATIVE turn to that tile
                    // (the game accumulates entryangle itself). A 180-degree turn = 1 beat,
                    // so |angle|/180 is the tile's duration. A hold adds holdLength*2 beats.
                    fold.Add(new TileDesc {
                        Source = i,
                        Beats = Math.Abs(angle) / 180.0 + hold * 2.0,
                        Skip = false,
                        Hold = hasHold
                    });
                }
            }

            var beats = new List<Beat>();
            double t = 0; // relative to playhead 0; sync to live clock at render time
            int si = 0;
            bool prevHadHold = false;
            foreach (TileDesc td in fold)
            {
                // Apply speed events whose floor <= this tile's original index.
                double bpm = BaseBpm;
                while (si < speedEvents.Count && speedEvents[si].Floor <= td.Source)
                {
                    bpm = speedEvents[si].Bpm;
                    si++;
                }
                if (bpm < 1 || bpm > 2000) bpm = BaseBpm;
                double spb = 60.0 / bpm;

                if (!td.Skip)
                {
                    // Mirror FrostBeat's wire: 1 = hold head, 2 = hold release, 0 = tap.
                    int kind = td.Hold ? 1 : (prevHadHold ? 2 : 0);
                    beats.Add(new Beat { Time = t, Seq = td.Source, Kind = kind });
                    prevHadHold = td.Hold;
                }
                t += td.Beats * spb;
            }
            Beats = beats.ToArray();
            error = "";
            return Beats.Length > 0;
        }

        private void GatherSpeeds(List<object> events, List<SpeedEvent> outList)
        {
            foreach (object eo in events)
            {
                Dictionary<string, object> e = eo as Dictionary<string, object>;
                if (e == null) continue;
                if (Str(e, "eventType", "") != "SetSpeed") continue;
                int floor = (int)Num(e, "floor", 0);
                string st = Str(e, "speedType", "Bpm");
                double bpm;
                if (st == "Multiplier")
                {
                    double mult = Num(e, "bpmMultiplier", 1);
                    if (mult <= 0) mult = 1;
                    bpm = BaseBpm * mult;
                }
                else bpm = Num(e, "beatsPerMinute", Num(e, "bpm", BaseBpm));
                if (bpm < 1 || bpm > 2000) bpm = BaseBpm;
                outList.Add(new SpeedEvent { Floor = floor, Bpm = bpm });
            }
            outList.Sort(delegate(SpeedEvent a, SpeedEvent b) { return a.Floor.CompareTo(b.Floor); });
        }

        private struct SpeedEvent { public int Floor; public double Bpm; }
        private struct TileDesc
        {
            public int Source;
            public double Beats;
            public bool Skip;
            public bool Hold;
        }

        // ---- tiny JSON helpers ----------------------------------------------------
        private static Dictionary<string, object> Obj(Dictionary<string, object> d, string k)
        {
            object v;
            return d.TryGetValue(k, out v) && v is Dictionary<string, object> ? (Dictionary<string, object>)v : new Dictionary<string, object>();
        }
        private static List<object> Arr(Dictionary<string, object> d, string k)
        {
            object v;
            return d.TryGetValue(k, out v) && v is List<object> ? (List<object>)v : new List<object>();
        }
        private static string Str(Dictionary<string, object> d, string k, string def)
        {
            object v; if (!d.TryGetValue(k, out v)) return def;
            return v is string ? (string)v : def;
        }
        private static double Num(Dictionary<string, object> d, string k, double def)
        {
            object v; if (!d.TryGetValue(k, out v)) return def;
            if (v is double) return (double)v;
            if (v is int) return (int)v;
            if (v is long) return (long)v;
            if (v is float) return (float)v;
            return def;
        }
    }

    /// <summary>
    /// Chart titles in .adofai files and in the game's shared-memory snapshot may carry
    /// rich-text markup (e.g. "Song &lt;/size&gt;" left over from level formatting) and
    /// HTML entities. The overlay draws plain text, so normalize titles before display.
    /// </summary>
    public static class TitleText
    {
        public static string Clean(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw;
            // Two passes: a title may carry escaped markup (&lt;/size&gt;) that only looks
            // like a tag after entities are decoded, and an unescaped tag may wrap an entity.
            for (int pass = 0; pass < 2; pass++)
            {
                s = s.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"")
                     .Replace("&apos;", "'").Replace("&#39;", "'").Replace("&amp;", "&")
                     .Replace("&nbsp;", " ");
                s = System.Text.RegularExpressions.Regex.Replace(s, "<[^<>]{0,64}>", "");
            }
            if (s.IndexOf('\r') >= 0) s = s.Replace("\r", " ");
            if (s.IndexOf('\n') >= 0) s = s.Replace("\n", " ");
            return s.Trim();
        }
    }
}
