using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// Whose game the lieutenant's conversation is of (Dec 25; the realms' war rooms: Room.Campaign). Its folder serves whatever game I have loaded, and the conversation follows only with my
    /// first words there. Until then the one before is still up, while report.txt is already the new game's: a handover written then, because a battle of mine began or I closed the game,
    /// would have put one campaign's date, orders and lords into the other's memory. After an earlier save of the same campaign it would be paid for and set aside with my next words.
    /// </summary>
    internal partial class LieutenantRoom
    {
        /// <summary>
        /// Why the conversation up can't be handed over now: the game has another campaign loaded, or a save from before the conversation's last hour (EnsureTalk takes it back there with my
        /// next words), or it can't be told what is loaded. Null when nothing stands in the way.
        /// </summary>
        internal string NotItsGame()
        {
            string mine = Path.GetFileName(_talkDir ?? "");
            if (mine.Length == 0 || mine == "unknown") return null;
            try
            {
                string words = Path.Combine(_c.ChannelDir, "chat.json");
                DateTime written = File.Exists(words) ? File.GetLastWriteTimeUtc(words) : DateTime.MinValue;
                // the game my newest words were said in, or the one I loaded since
                (string campaign, JsonObject game) = LoadedSince(written);
                if (game == null && Disk.Read(words) is string text && JsonNode.Parse(text) is JsonObject chat) (campaign, game) = (Str(chat["campaign"]), chat);
                if (string.IsNullOrEmpty(campaign)) return null;
                if (!string.Equals(Safe(campaign), mine, StringComparison.OrdinalIgnoreCase)) return "the game has campaign " + campaign + " loaded, and this conversation is of campaign " + mine;
                double from = Hours(game["loaded_at"]);
                return Str(game["load_id"]) != _talk?.LoadId && from < _talk?.LastHours - 0.5 ? "a save of " + Program.When(from) + " was loaded, from before this conversation's last words" : null;
            }
            catch (Exception e) when (Disk.Refused(e) || e is JsonException) { return "it can't be told which game is loaded (" + e.Message.TrimEnd('.') + ")"; }
        }

        /// <summary>
        /// Why words of mine (or its watches' news) that still wait for an answer are passed by: I have loaded a game since they were sent, another campaign's or a save of the same one. The game
        /// takes no answer to them any more (the module: Lieutenant.SentHere), and the conversation would keep a report of the other game. A save that holds them says so to me when I load it
        /// (the module: TellUnanswered). Null when they stand, or when it can't be told: then they are answered.
        /// </summary>
        private protected string LeftBehind(JsonObject chat)
        {
            try
            {
                (string campaign, JsonObject game) = LoadedSince(ChatWritten());
                if (game == null || Str(chat["load_id"]) == null || Str(game["load_id"]) == Str(chat["load_id"])) return null;
                double from = Hours(game["loaded_at"]);
                bool same = string.Equals(campaign, Safe(Str(chat["campaign"]) ?? ""), StringComparison.OrdinalIgnoreCase);
                return "the game has loaded " + (!same ? "campaign " + campaign : double.IsNaN(from) ? "another save" : "a save of " + Program.When(from)) + " since it was sent";
            }
            catch (Exception e) when (Disk.Refused(e) || e is JsonException) { return null; }
        }

        /// <summary>
        /// The newest load the game wrote down since then in which the lieutenant plays: its campaign, and its line in data\(campaign)\loads.jsonl, which names the folders of that load's agents.
        /// A load without the lieutenant leaves its folder as it was, so it is passed over. Nothing when there was none; throws when a list can't be read, or its last line isn't whole yet.
        /// Each line has its own time (wall): the file's is only that of its last one, which may be a test run's.
        /// </summary>
        private protected (string campaign, JsonObject load) LoadedSince(DateTime then)
        {
            string data = Path.Combine(Room.RootOverride ?? RouteTool.DefaultRoot(), "data");
            if (!Directory.Exists(data)) return default;
            var lists = Directory.GetDirectories(data).Select(d => new FileInfo(Path.Combine(d, "loads.jsonl"))).Where(f => f.Exists && f.LastWriteTimeUtc > then);
            foreach (FileInfo list in lists.OrderByDescending(f => f.LastWriteTimeUtc))
            {
                string[] lines = (Disk.Read(list.FullName) ?? "").Split('\n').Where(l => l.Trim().Length > 0).ToArray();
                for (int i = lines.Length - 1; i >= 0; i--)
                {
                    JsonObject load;
                    try { load = JsonNode.Parse(lines[i]) as JsonObject; }
                    catch (JsonException) when (i < lines.Length - 1) { continue; }
                    if (DateTime.TryParse(Str(load?["wall"]), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal | DateTimeStyles.AdjustToUniversal, out DateTime at) && at <= then) break;
                    if (load?["agents"] is JsonArray agents && agents.Any(a => a is JsonObject o && IsMine(Str(o["workspace"])))) return (list.Directory.Name, load);
                }
            }
            return default;
        }

        private protected bool IsMine(string folder)
        {
            static string Plain(string p) => Path.GetFullPath(p.Trim()).TrimEnd('\\', '/');
            try { return !string.IsNullOrWhiteSpace(folder) && string.Equals(Plain(folder), Plain(_c.AgentDir), StringComparison.OrdinalIgnoreCase); }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException) { return false; }
        }
    }
}
