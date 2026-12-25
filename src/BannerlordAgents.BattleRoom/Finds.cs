using System.Text.RegularExpressions;
using BannerlordAgents.Common;
using BannerlordAgents.WarRoom;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>
    /// The questions for spots that I ask by a key (contract battle-lieutenant, section 6): find-&lt;id&gt;.json in the battle's folder. Answered with the same search the agents have, one
    /// after the other and beside whatever conversation goes on, without a call to Claude.
    /// </summary>
    internal sealed class Finds
    {
        private static readonly Regex Named = new Regex(@"^find-([A-Za-z0-9]{1,20})\.json$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        /// <summary>The name a place I looked at has in its question.</summary>
        internal const string Point = "the point";
        private readonly Action<string> _say;
        private readonly HashSet<string> _done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>For tests: stands in for the map's own files.</summary>
        internal Func<Battle, FieldMap> Map = b => b.Map();
        private Task _task;
        private string _folder;

        public Finds(Action<string> say) { _say = say; }

        /// <summary>One is being answered.</summary>
        internal bool Busy => _task is { IsCompleted: false };

        /// <summary>Takes up the newest question that has no answer yet; older ones are left, for I have asked anew. True when there was something new.</summary>
        internal bool Look(Battle b, Settings c, CancellationToken stop)
        {
            if (Busy) return false;
            if (_folder != b.Folder) { _folder = b.Folder; _done.Clear(); }
            List<FileInfo> open;
            try
            {
                open = new DirectoryInfo(b.Folder).EnumerateFiles("find-*.json").Where(f => Named.IsMatch(f.Name) && !_done.Contains(f.Name)).OrderBy(f => f.LastWriteTimeUtc).ToList();
            }
            catch (Exception e) when (Disk.Refused(e)) { return false; }
            if (open.Count == 0) return false;
            foreach (FileInfo f in open) _done.Add(f.Name);
            FileInfo last = open[^1];
            string id = Named.Match(last.Name).Groups[1].Value, answer = Path.Combine(b.Folder, "find-" + id + ".out.json");
            // asked before this program ran, or answered already: nobody waits for it any more
            if (File.Exists(answer) || (DateTime.UtcNow - last.LastWriteTimeUtc).TotalSeconds > 30) return false;
            _task = Task.Run(() => Answer(b, c, id, last.FullName, answer, stop));
            return true;
        }

        private void Answer(Battle b, Settings c, string id, string path, string answer, CancellationToken stop)
        {
            string text, fault = null;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                JObject q = Js.ReadFile(path, out fault);
                if (q == null) text = "The question could not be read: " + fault;
                else
                {
                    lock (b.Wakes) b.Learn(q);
                    if (q["point"] is JArray at && at.Count == 3 && at.Select(Js.Num).All(double.IsFinite)) lock (b.Spots) b.Spots[Point] = at.Select(Js.Num).ToArray();
                    bool one = q["check"] is JObject;
                    text = new BattleTools(b, c, () => Map(b), null, _say, stop) { Find = id }.Spots(one, (q["check"] ?? q["find"]) as JObject);
                }
            }
            catch (Exception e) { text = "It could not be looked at (" + e.Message + ")."; _say("find-" + id + " failed: " + e); }
            // what an agent is told then speaks of its questions being counted; mine aren't
            if (text.StartsWith("The game has not answered", StringComparison.Ordinal)) text = "The game didn't answer in time, so nothing could be looked at. Try once more.";
            Disk.Keep("The answer to my question for spots", () => Disk.Replace(answer, new JObject { ["id"] = id, ["text"] = text }.ToString(Formatting.None)));
            _say("find-" + id + " answered in " + Js.N(sw.Elapsed.TotalSeconds, 1) + " s");
        }
    }
}
