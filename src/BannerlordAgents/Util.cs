using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace BannerlordAgents
{
    internal static class Text
    {
        public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>Lower case with the accents removed, so "Nazgûl" and "nazgul" match.</summary>
        public static string Plain(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string d = s.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(d.Length);
            foreach (char c in d)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
            return sb.ToString().Normalize(NormalizationForm.FormC).Trim();
        }

        public static string N(int n) => n.ToString("N0", Inv);

        /// <summary>"a", "a and b", "a, b and c".</summary>
        public static string List(IList<string> items)
        {
            if (items == null || items.Count == 0) return "";
            if (items.Count == 1) return items[0];
            var sb = new StringBuilder();
            for (int i = 0; i < items.Count - 1; i++) sb.Append(i > 0 ? ", " : "").Append(items[i]);
            return sb.Append(" and ").Append(items[items.Count - 1]).ToString();
        }

        public static string D(float d) => d.ToString("0.0", Inv);
        public static float R1(float v) => (float)Math.Round(v, 1);

        /// <summary>"Summer 3, 1085, 14:00" from in-game hours, in the game's own calendar.</summary>
        public static string When(double hours) => Calendar.When(hours);
    }

    /// <summary>
    /// The game's calendar, read once when a campaign loads (the time model sets it, and packs can change it), so
    /// the worker can turn in-game hours into the date the player sees on screen without touching the game.
    /// </summary>
    internal static class Calendar
    {
        public static int HoursInDay = 24, DaysInSeason = 21, SeasonsInYear = 4;
        public static readonly string[] SeasonNames = { "Spring", "Summer", "Autumn", "Winter" };

        /// <summary>Game's thread, at session start.</summary>
        public static void Capture()
        {
            try
            {
                HoursInDay = Math.Max(1, (int)Math.Round(TaleWorlds.CampaignSystem.CampaignTime.Days(1f).ToHours));
                DaysInSeason = Math.Max(1, TaleWorlds.CampaignSystem.CampaignTime.DaysInSeason);
                SeasonsInYear = Math.Max(1, TaleWorlds.CampaignSystem.CampaignTime.DaysInYear / DaysInSeason);
            }
            catch (Exception e) { Diag.Swallowed("reading the calendar", e); }
            for (int i = 0; i < SeasonNames.Length; i++)
            {
                try
                {
                    string name = TaleWorlds.Core.GameTexts.FindText("str_season_" + (TaleWorlds.CampaignSystem.CampaignTime.Seasons)i)?.ToString();
                    if (!string.IsNullOrEmpty(name)) SeasonNames[i] = name;
                }
                catch (Exception e) { Diag.Swallowed("reading the season names", e); }
            }
        }

        public static string When(double hours)
        {
            Parts(hours, out int season, out int day, out long year, out int hour);
            string seasonName = season < SeasonNames.Length ? SeasonNames[season] : "Season " + (season + 1);
            return seasonName + " " + (day + 1) + ", " + year + ", " + hour.ToString("00", Text.Inv) + ":00";
        }

        /// <summary>"Summer 3, 14:00": the same without the year, for lists of times close together.</summary>
        public static string WhenShort(double hours)
        {
            Parts(hours, out int season, out int day, out _, out int hour);
            string seasonName = season < SeasonNames.Length ? SeasonNames[season] : "Season " + (season + 1);
            return seasonName + " " + (day + 1) + ", " + hour.ToString("00", Text.Inv) + ":00";
        }

        /// <summary>Season (0-based), day of the season (0-based), year and hour, as the game counts them; the self-check compares these with the game's own.</summary>
        public static void Parts(double hours, out int season, out int day, out long year, out int hour)
        {
            long h = (long)Math.Floor(hours);
            long days = h / HoursInDay;
            hour = (int)(h % HoursInDay);
            int daysInYear = DaysInSeason * SeasonsInYear;
            year = days / daysInYear;
            int dayOfYear = (int)(days % daysInYear);
            season = dayOfYear / DaysInSeason;
            day = dayOfYear % DaysInSeason;
        }
    }

    /// <summary>One JSON object per line, snake_case names, empty fields left out.</summary>
    internal static class Json
    {
        private static readonly JsonSerializerSettings Options = new JsonSerializerSettings
        {
            ContractResolver = new DefaultContractResolver { NamingStrategy = new SnakeCaseNamingStrategy() },
            NullValueHandling = NullValueHandling.Ignore,
            Formatting = Formatting.None
        };

        public static string Line(object o) => JsonConvert.SerializeObject(o, Options);

        /// <summary>The same as an object, and back again: its strings stay as they are, also those that look like a time (Raw).</summary>
        public static Newtonsoft.Json.Linq.JObject Object(object o) => Newtonsoft.Json.Linq.JObject.FromObject(o, JsonSerializer.Create(Options));
        public static T As<T>(Newtonsoft.Json.Linq.JObject o) => o.ToObject<T>(JsonSerializer.Create(Options));

        /// <summary>Reads back what Line wrote (the test run's run.json).</summary>
        public static T Read<T>(string text) => JsonConvert.DeserializeObject<T>(text, Options);

        /// <summary>
        /// One line read back as it was written (0.21.5): a string that looks like a time stays the string. Newtonsoft's default turns an ISO time
        /// ("2026-11-17T21:49:12.07-08:00") into a DateTime in this computer's time zone and gives it back as "11/18/2026 08:49:12", so the offset it
        /// was written with and the fractions of a second were lost. Throws a JsonException for a line that is not a whole object.
        /// </summary>
        public static Newtonsoft.Json.Linq.JObject Raw(string line)
        {
            using (var r = new JsonTextReader(new StringReader(line)) { DateParseHandling = DateParseHandling.None })
                return Newtonsoft.Json.Linq.JObject.Load(r);
        }
    }

    /// <summary>
    /// The worker's open files. Lines are buffered and flushed whenever the worker has nothing else queued. Files
    /// are shared for reading, so they can be opened while the game writes to them. A file that is rewritten whole
    /// (the agent's poke.txt and report.txt, the reports) is written beside the old one and swapped in, so a reader
    /// never sees half a file. Failures are counted and reported, never dropped silently. One lock guards the open files
    /// (0.13.2): in the game only the worker writes, but the smoke test writes and flushes from its own thread while the worker
    /// flushes too, and on Oct 28 two runs in three ended with the worker's flush meeting a file the test had just opened.
    /// </summary>
    internal static class Files
    {
        private static readonly Dictionary<string, StreamWriter> Open = new Dictionary<string, StreamWriter>(StringComparer.OrdinalIgnoreCase);
        private static readonly object Gate = new object();
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        public static int OpenCount { get { lock (Gate) return Open.Count; } }

        /// <summary>One line more at a file's end. False when it could not be written (told in the log; until Dec 28, 2026 only there).</summary>
        public static bool Append(string path, string line)
        {
            lock (Gate)
            {
                try
                {
                    if (!Open.TryGetValue(path, out StreamWriter w))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        w = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete), Utf8);
                        Open[path] = w;
                    }
                    w.WriteLine(line);
                    return true;
                }
                catch (Exception e) { Diag.Error("writing " + Path.GetFileName(path), e); return false; }
            }
        }

        public static bool IsNew(string path)
        {
            try { lock (Gate) return !Open.ContainsKey(path) && (!File.Exists(path) || new FileInfo(path).Length == 0); }
            catch (Exception e) { Diag.Swallowed("checking " + Path.GetFileName(path), e); return false; }
        }

        /// <summary>
        /// Replaces a whole file at once: written as (name).new, then swapped in. A swap refused (a reader, or the virus scanner,
        /// holding the file) is tried once more at once, then the file is written in place: since 0.12.0 without the 15 ms
        /// sleeps, up to four a file, that held the helper while the game ran on (run 20261025-1417-C2). Since Dec 23 a file not there yet is
        /// swapped in too, so a write cut off by the game's end never leaves half of one; and a patient write (a save's orders) waits up to
        /// 0.6 s for the swap before it writes in place. False when it could not be written at all.
        /// </summary>
        public static bool Overwrite(string path, string text, bool patient = false)
        {
            string tmp = path + ".new";
            int tries = patient ? Waits.Length : 1;
            void Again(int i) { Diag.Count("files:swap tried again"); if (patient) Thread.Sleep(Waits[i]); else Thread.Yield(); }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(tmp, text, Utf8);
                for (int i = 0; ; i++)
                {
                    try
                    {
                        if (File.Exists(path)) File.Replace(tmp, path, null, true);
                        else File.Move(tmp, path);
                        return true;
                    }
                    catch (IOException) when (i < tries) { Again(i); }
                    catch (UnauthorizedAccessException) when (i < tries) { Again(i); }
                }
            }
            catch (Exception e)
            {
                Diag.Swallowed("swapping in " + Path.GetFileName(path), e);
                bool written = true;
                try
                {
                    File.WriteAllText(path, text, Utf8);
                    Diag.Count("files:rewritten in place");
                }
                catch (Exception e2) { Diag.Error("writing " + Path.GetFileName(path), e2); written = false; }
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception e3) { Diag.Swallowed("removing " + Path.GetFileName(tmp), e3); }
                return written;
            }
        }

        /// <summary>For a file replaced whole but written piece by piece (Dec 28, the chronicle's mirror): the writer of the one beside it (name).new, for SwapIn once it is closed.</summary>
        public static StreamWriter Beside(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            return new StreamWriter(new FileStream(path + ".new", FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete), Utf8);
        }

        /// <summary>The file written with Beside takes the old one's place, or is copied over it when the swap is refused twice (Overwrite's rule).</summary>
        public static bool SwapIn(string path)
        {
            string tmp = path + ".new";
            for (int i = 0; ; i++)
            {
                try
                {
                    if (File.Exists(path)) File.Replace(tmp, path, null, true);
                    else File.Move(tmp, path);
                    return true;
                }
                catch (Exception) when (i < 1) { Diag.Count("files:swap tried again"); Thread.Yield(); }
                catch (Exception e)
                {
                    Diag.Swallowed("swapping in " + Path.GetFileName(path), e);
                    try
                    {
                        File.Copy(tmp, path, true);
                        Diag.Count("files:rewritten in place");
                        File.Delete(tmp);
                        return true;
                    }
                    catch (Exception e2) { Diag.Error("writing " + Path.GetFileName(path), e2); return false; }
                }
            }
        }

        /// <summary>A patient write's waits between its tries, in milliseconds.</summary>
        private static readonly int[] Waits = { 40, 80, 160, 300 };

        // what each file written by WriteIfChanged last held, so an unchanged one is left alone
        private static readonly Dictionary<string, string> LastText = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Writes a small file in place, only when its text changed since this launch last wrote it (0.12.0, the look-up files);
        /// true when written. A file someone else changed or removed meanwhile is written again.
        /// </summary>
        public static bool WriteIfChanged(string path, string text)
        {
            text = text ?? "";
            lock (Gate)
            {
                if (LastText.TryGetValue(path, out string last) && string.Equals(last, text, StringComparison.Ordinal) && File.Exists(path)) return false;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, text, Utf8);
                    LastText[path] = text;
                    return true;
                }
                catch (Exception e)
                {
                    LastText.Remove(path);
                    Diag.Error("writing " + Path.GetFileName(path), e);
                    return false;
                }
            }
        }

        /// <summary>A file WriteIfChanged wrote was removed: it is written whole next time.</summary>
        public static void Forget(string path) { lock (Gate) LastText.Remove(path); }

        public static void FlushAll()
        {
            lock (Gate)
                foreach (KeyValuePair<string, StreamWriter> kv in new List<KeyValuePair<string, StreamWriter>>(Open))
                {
                    try { kv.Value.Flush(); } catch (Exception e) { Diag.Swallowed("flushing " + Path.GetFileName(kv.Key), e); }
                }
        }

        /// <summary>Closes one file kept open for appending, so it can be rewritten whole.</summary>
        public static void Close(string path)
        {
            lock (Gate)
            {
                if (!Open.TryGetValue(path, out StreamWriter w)) return;
                try { w.Dispose(); } catch (Exception e) { Diag.Swallowed("closing " + Path.GetFileName(path), e); }
                Open.Remove(path);
            }
        }

        public static void CloseAll()
        {
            lock (Gate)
            {
                foreach (KeyValuePair<string, StreamWriter> kv in new List<KeyValuePair<string, StreamWriter>>(Open))
                {
                    try { kv.Value.Dispose(); } catch (Exception e) { Diag.Swallowed("closing " + Path.GetFileName(kv.Key), e); }
                }
                Open.Clear();
            }
        }
    }
}
