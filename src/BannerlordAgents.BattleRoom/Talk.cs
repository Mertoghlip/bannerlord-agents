using BannerlordAgents.WarRoom;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>
    /// The conversation of one battle, kept in talk.json in the battle's folder: begun at its first wake, carried on by every later one, and used once more for the session after the
    /// battle. A message that got no answer never stays in it: the next call goes on from just after the last answer.
    /// </summary>
    internal sealed class Talk
    {
        public string SessionId, SystemFile, LastUuid, Campaign;
        /// <summary>Started: an answer has come in this conversation. Dirty: a message went out after the last answer and got none.</summary>
        public bool Started, Dirty, Begun, Over;
        public int Answers, LastTold;
        /// <summary>The ground was told while the crossings were still looked for: a later message owes them (battle-picture.crossing-late).</summary>
        public bool CrossingsOwed;
        public double CostSoFar, ApiMsSoFar;
        public long Tokens;
        /// <summary>Calls made for this battle's wakes, and how many of the last ones in a row failed. They outlive a new conversation and a new start of the program.</summary>
        public int Calls, Fails;
        /// <summary>Why no further call is made in this battle; null while calls may be made.</summary>
        public string Stopped;
        /// <summary>That it has stopped was written for the game (stopped.json).</summary>
        public bool StopTold;
        /// <summary>Attempts at a session for this battle that failed; and all that were begun, those broken off by the next battle too.</summary>
        public int SessionTries, SessionBegun;

        [JsonIgnore] public string Path;

        public static Talk Load(string folder)
        {
            string path = System.IO.Path.Combine(folder, "talk.json");
            Talk t = null;
            JObject o = File.Exists(path) ? Js.ReadFile(path, out _) : null;
            if (o != null) { try { t = o.ToObject<Talk>(); } catch (JsonException) { t = null; } }
            t ??= new Talk();
            t.Path = path;
            return t;
        }

        private readonly object _saving = new object();

        public void Save() { lock (_saving) Disk.Keep("The conversation's state", () => Disk.Replace(Path, JsonConvert.SerializeObject(this, Formatting.Indented))); }

        /// <summary>A new conversation: the next message tells everything from the start.</summary>
        public void Renew()
        {
            SessionId = LastUuid = SystemFile = null;
            Started = Dirty = CrossingsOwed = false;
            CostSoFar = ApiMsSoFar = 0;
            Tokens = 0;
            LastTold = 0;
        }
    }
}
