using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.Battle
{
    internal sealed class BattleReply
    {
        public int N;
        public bool Ok;
        /// <summary>No further answer comes in this battle: a limit of calls or of my Claude plan is reached.</summary>
        public bool Last;
        public string Why;
        public double Seconds;
        public BattleAnswer Answer;
        /// <summary>The answer as it was written, for what only its reader knows.</summary>
        public string Raw;
    }

    /// <summary>
    /// The files between the game and the battle room (ontology/contracts/battle-loading.md). Nothing in here throws: a file that is locked, half written or gone is tried again
    /// at the next look, and an answer is given out once.
    /// </summary>
    internal sealed class BattlePost
    {
        /// <summary>An answer's file that can't be read is tried again for this long before it counts as unreadable (s): it may still be being written.</summary>
        private const double Patience = 3;
        private readonly string _folder;
        private readonly double _fresh;
        private readonly Dictionary<string, DateTime> _bad = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private readonly Func<string, BattleAnswer> _read;

        /// <summary>read: how an answer is read; null: as the enemy's agent writes it.</summary>
        internal BattlePost(string folder, double roomFresh, Func<string, BattleAnswer> read = null) { _folder = folder; _fresh = roomFresh; _read = read ?? BattleAnswers.Read; }

        /// <summary>The battle room gave a sign of life in the last seconds: room.json was written.</summary>
        internal bool RoomAlive(DateTime utcNow)
        {
            try
            {
                string sign = Path.Combine(_folder, "room.json");
                return File.Exists(sign) && (utcNow - File.GetLastWriteTimeUtc(sign)).TotalSeconds <= _fresh;
            }
            catch { return false; }
        }

        internal static string Name(string what, int n) => what + "-" + n.ToString("000", CultureInfo.InvariantCulture) + ".json";

        /// <summary>Whole or not at all: first under another name, then renamed. False: it couldn't be written now.</summary>
        internal bool Write(string battle, string name, string text)
        {
            string part = null;
            try
            {
                string dir = Path.Combine(_folder, battle), path = Path.Combine(dir, name);
                part = path + ".part";
                Directory.CreateDirectory(dir);
                File.WriteAllText(part, text, new UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(part, path);
                return true;
            }
            catch
            {
                try { if (part != null) File.Delete(part); } catch { }
                return false;
            }
        }

        /// <summary>The answer to the wake of that number, once: null while there is none, and after it was given out.</summary>
        internal BattleReply Answer(string battle, int n, DateTime utcNow)
        {
            string path = null;
            try
            {
                path = Path.Combine(_folder, battle, Name("answer", n));
                if (_done.Contains(path) || !File.Exists(path)) return null;
                JObject o = JObject.Parse(File.ReadAllText(path));
                var r = new BattleReply { N = n, Ok = o["ok"]?.Type == JTokenType.Boolean && (bool)o["ok"], Why = o["why"]?.Type == JTokenType.String ? (string)o["why"] : null };
                if (o["seconds"]?.Type == JTokenType.Float || o["seconds"]?.Type == JTokenType.Integer) r.Seconds = (double)o["seconds"];
                if (r.Ok) r.Answer = _read(r.Raw = o["answer"]?.ToString(Newtonsoft.Json.Formatting.None));
                else { r.Why = r.Why ?? "it holds no answer"; r.Last = o["last"]?.Type == JTokenType.Boolean && (bool)o["last"]; }
                _done.Add(path);
                return r;
            }
            catch (Exception e)
            {
                if (path == null) return null;
                if (!_bad.TryGetValue(path, out DateTime since)) _bad[path] = since = utcNow;
                if ((utcNow - since).TotalSeconds < Patience) return null;
                _done.Add(path);
                return new BattleReply { N = n, Why = "it can't be read: " + e.Message };
            }
        }
    }
}
