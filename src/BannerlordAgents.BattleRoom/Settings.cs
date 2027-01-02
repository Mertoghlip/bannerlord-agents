using System.Globalization;
using System.Text;
using BannerlordAgents.WarRoom;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>The battle room's settings, battleroom.txt in the battle folder: one "key = value" a line, written with its defaults the first time.</summary>
    internal sealed class Settings
    {
        public string Model = "claude-opus-5-5", Effort = "high", ClaudePath = "", Language = "English";
        public int ThinkingCap = 3000, PlanThinkingCap = 8000, StallSeconds = 45, LongestSeconds = 120, PlanSeconds = 170, SessionSeconds = 300;
        /// <summary>So that nothing runs away: the most calls in one battle, its session apart; failed calls in a row after which no further one is made in it; looks for one answer.</summary>
        public int CallsMost = 100, FailsMost = 4, LooksMost = 3;
        /// <summary>The question for spots (battle-spots): how often it may be asked for one answer; how many places are looked at in the game, and how many told; at how many places a target is looked at.</summary>
        public int SpotsMost = 6, SpotsTried = 24, SpotsShown = 5, SpotPoints = 8;
        /// <summary>A conversation longer than this is not carried on: the next wake begins a new one that is told everything. The model's own window holds 200,000.</summary>
        public int TokensMost = 150000;
        /// <summary>The share of my Claude plan's limits, of five hours or of a week, at which no further call is made (percent).</summary>
        public int UsageMost = 90;
        public HashSet<string> LargePictureAt =new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "field", "fight" };
        public int Large = 1008, Small = 672;
        /// <summary>battle-picture.crossing-narrow, crossing-rocks, crossing-detour (metres), crossings-most.</summary>
        public int CrossingNarrow = 40, CrossingRocks = 30, CrossingDetour = 150, CrossingsMost = 5, CrossingSeconds = 10;
        /// <summary>In a siege a second picture shows the castle from closer by, where all its things stand within a few metres.</summary>
        public bool SiegeNear = true;

        public const string FileName = "battleroom.txt";

        /// <summary>fresh: the defaults, where a role has some of its own.</summary>
        public static Settings Load(string folder, Action<string> say = null, Settings fresh = null)
        {
            Settings c = fresh ?? new Settings();
            string path = Path.Combine(folder, FileName);
            string text = Js.ReadText(path);
            if (text == null)
            {
                Disk.Keep("The settings file", () => { Directory.CreateDirectory(folder); Disk.Replace(path, c.Text()); });
                return c;
            }
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (line.Length == 0 || line[0] == '#' || eq < 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant(), v = line.Substring(eq + 1).Trim();
                if (!c.Set(key, v)) say?.Invoke("battleroom.txt: \"" + line + "\" isn't understood; the default stands.");
            }
            return c;
        }

        private bool Set(string key, string v)
        {
            bool Whole(int least, int most, ref int into) { if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) || n < least || n > most) return false; into = n; return true; }
            switch (key)
            {
                case "model": if (v.Length == 0) return false; Model = v; return true;
                case "effort": if (!new[] { "low", "medium", "high", "xhigh", "max" }.Contains(v.ToLowerInvariant())) return false; Effort = v.ToLowerInvariant(); return true;
                case "thinking_cap": return Whole(0, 64000, ref ThinkingCap);
                case "plan_thinking_cap": return Whole(0, 64000, ref PlanThinkingCap);
                case "stall_seconds": return Whole(5, 600, ref StallSeconds);
                case "longest_seconds": return Whole(10, 3600, ref LongestSeconds);
                case "plan_seconds": return Whole(10, 3600, ref PlanSeconds);
                case "session_seconds": return Whole(30, 3600, ref SessionSeconds);
                case "calls_most": return Whole(1, 1000, ref CallsMost);
                case "fails_most": return Whole(1, 50, ref FailsMost);
                case "looks_most": return Whole(0, 50, ref LooksMost);
                case "spots_most": return Whole(0, 50, ref SpotsMost);
                case "spots_tried": return Whole(4, 60, ref SpotsTried);
                case "spots_shown": return Whole(1, 10, ref SpotsShown);
                case "spot_points": return Whole(3, 16, ref SpotPoints);
                case "crossing_narrow": return Whole(5, 200, ref CrossingNarrow);
                case "crossing_rocks": return Whole(0, 200, ref CrossingRocks);
                case "crossing_detour": return Whole(0, 2000, ref CrossingDetour);
                case "crossings_most": return Whole(1, 20, ref CrossingsMost);
                case "crossing_seconds": return Whole(1, 60, ref CrossingSeconds);
                case "tokens_most": return Whole(30000, 900000, ref TokensMost);
                case "usage_most": return Whole(10, 100, ref UsageMost);
                case "claude_path": ClaudePath = v; return true;
                case "language": if (v.Length == 0) return false; Language = v; return true;
                case "large_picture": if (!Whole(504, 1512, ref Large)) return false; Large = Large / 28 * 28; return true;
                case "small_picture": if (!Whole(336, 1008, ref Small)) return false; Small = Small / 28 * 28; return true;
                case "large_picture_at": LargePictureAt = new HashSet<string>(v.Split(',', ' ', '|').Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase); return true;
                case "siege_near_picture": if (v is not ("on" or "off")) return false; SiegeNear = v == "on"; return true;
                default: return false;
            }
        }

        public string Text()
        {
            var sb = new StringBuilder();
            string I(int n) => n.ToString(CultureInfo.InvariantCulture);
            sb.AppendLine("# The battle room's settings (docs/BATTLE-AGENT.md). One \"key = value\" a line; read when the program starts.");
            sb.AppendLine("model = " + Model);
            sb.AppendLine("# low, medium, high, xhigh or max");
            sb.AppendLine("effort = " + Effort);
            sb.AppendLine("# the most it may think for a wake in a fight, and for the plan before it (tokens, 0: no cap)");
            sb.AppendLine("thinking_cap = " + I(ThinkingCap));
            sb.AppendLine("plan_thinking_cap = " + I(PlanThinkingCap));
            sb.AppendLine("# a call from which nothing comes for so long is stopped; the longest an answer may take, and the plan before the fight (the loading waits three minutes); the longest the session after a battle may take (seconds)");
            sb.AppendLine("stall_seconds = " + I(StallSeconds));
            sb.AppendLine("longest_seconds = " + I(LongestSeconds));
            sb.AppendLine("plan_seconds = " + I(PlanSeconds));
            sb.AppendLine("session_seconds = " + I(SessionSeconds));
            sb.AppendLine("# so that nothing runs away: the most calls to the model in one battle (its session apart), failed calls in a row after which no further one is made in it, looks for one answer");
            sb.AppendLine("calls_most = " + I(CallsMost));
            sb.AppendLine("fails_most = " + I(FailsMost));
            sb.AppendLine("looks_most = " + I(LooksMost));
            sb.AppendLine("# the question for spots: how often it may be asked for one answer; how many places are looked at in the game, and how many of them told; at how many places a target is looked at");
            sb.AppendLine("spots_most = " + I(SpotsMost));
            sb.AppendLine("spots_tried = " + I(SpotsTried));
            sb.AppendLine("spots_shown = " + I(SpotsShown));
            sb.AppendLine("spot_points = " + I(SpotPoints));
            sb.AppendLine("# crossings, narrow ways over ground nobody can cross: how narrow one must be (m), how far across a rock must be to count (m), how much farther men must have to go without it (m), how many are told, and how long a message waits for the search for them (seconds)");
            sb.AppendLine("crossing_narrow = " + I(CrossingNarrow));
            sb.AppendLine("crossing_rocks = " + I(CrossingRocks));
            sb.AppendLine("crossing_detour = " + I(CrossingDetour));
            sb.AppendLine("crossings_most = " + I(CrossingsMost));
            sb.AppendLine("crossing_seconds = " + I(CrossingSeconds));
            sb.AppendLine("# a conversation longer than this (tokens) isn't carried on: the next wake begins a new one that is told everything; the model's window holds 200,000");
            sb.AppendLine("tokens_most = " + I(TokensMost));
            sb.AppendLine("# how much of my Claude plan may be used, of its five hours or its week, before the agent makes no further call (percent); and never a call that is charged as extra usage");
            sb.AppendLine("usage_most = " + I(UsageMost));
            sb.AppendLine("# empty: the newest Claude Code in VS Code's extension folder, else claude on the path");
            sb.AppendLine("claude_path = " + ClaudePath);
            sb.AppendLine("# the language of its notes");
            sb.AppendLine("language = " + Language);
            sb.AppendLine("# the pictures' sides in points, and the wakes that get the large one (field, fight, event)");
            sb.AppendLine("large_picture = " + I(Large));
            sb.AppendLine("small_picture = " + I(Small));
            sb.AppendLine("large_picture_at = " + string.Join(", ", LargePictureAt));
            sb.AppendLine("# on: in a siege a second small picture shows the castle from closer by");
            sb.AppendLine("siege_near_picture = " + (SiegeNear ? "on" : "off"));
            return sb.ToString();
        }
    }
}
