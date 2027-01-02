using BannerlordAgents.Battle;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    // The talk's part of my lieutenant's role (contract battle-lieutenant, 9): what it is told once, and how each message is put together. What the room does for either side is in Role.cs.
    internal sealed partial class LieutenantRole
    {
        /// <summary>An answer that comes a minute of battle after my words is only shown, so none is waited for much longer.</summary>
        internal override Settings Fresh() => new Settings { LongestSeconds = 90 };

        /// <summary>
        /// Its own text, into which the parts that hold for both sides (what each order does, written orders, spots, places) are taken from the enemy's agent's as they stand there:
        /// {{part: heading}}. So a fact put right for one is put right for the other.
        /// </summary>
        internal override string Instructions(string language, bool newMen = false)
        {
            string both = Room.Instructions("English", newMen: newMen).Replace("\r\n", "\n");
            string text = Regex.Replace(Room.OneWay(Resource("LieutenantInstructions.md").Replace("\r\n", "\n"), newMen), @"\{\{part: ([^}]+)\}\}", m => Part(both, m.Groups[1].Value.Trim())).Replace("{{siege orders}}", Room.OurOrders(BattleSiegeOrders.Names));
            return text.Trim() + "\n" + (string.Equals(language, "English", StringComparison.OrdinalIgnoreCase) ? "" : "\nWrite \"say\", also the one in \"tell\", and \"note\" in " + language + ". Everything else in an answer stays as it is described here.\n");
        }

        private static string Resource(string name)
        {
            using Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("BannerlordAgents.BattleRoom." + name);
            using var r = new StreamReader(s, Encoding.UTF8);
            return r.ReadToEnd().Replace("\r\n", "\n");
        }

        /// <summary>One part of a text with "# " headings, its heading included.</summary>
        internal static string Part(string text, string heading)
        {
            int at = ("\n" + text).IndexOf("\n# " + heading + "\n", StringComparison.Ordinal);
            if (at < 0) throw new InvalidDataException("the instructions have no part \"" + heading + "\"");
            int end = text.IndexOf("\n# ", at + 2, StringComparison.Ordinal);
            return (end < 0 ? text.Substring(at) : text.Substring(at, end - at)).Trim();
        }

        /// <summary>The field can be looked at once the fight has begun; before it, the message shows all there is, and spots can be asked for.</summary>
        internal override string NotNow(string kind, Battle b)
            => kind == "opening" ? "The field is still loading; there is nothing to see yet." : b.IsOver ? "The battle is over." : Fight(b) ? null : BattleTools.BeforeTheFight;
        private static bool Fight(Battle b) { lock (b.Wakes) return b.Wakes.Values.Any(w => Js.Yes(w["fight"])); }

        internal override string Compose(Battle b, int n, JObject wake, Page.Extra x)
        {
            var sb = new StringBuilder();
            bool opening = Js.Str(wake["kind"]) == "opening", orders = Js.Str(wake["level"]) != "talk";
            double t = Js.Num(wake["t"]);
            if (x.First && !string.IsNullOrWhiteSpace(x.Memory)) sb.Append(x.Memory.Trim()).Append("\n\n");
            sb.Append("MESSAGE ").Append(n).Append(opening ? ": a battle begins" : !Js.Yes(wake["fight"]) ? ": before the fight, I am placing my men" : double.IsNaN(t) ? "" : ", " + Js.N(t) + " s into the battle").Append('\n');

            // a conversation that begins with this message, in the middle of a battle too, is told everything
            if (x.First || opening)
            {
                if (Of(b, "opening", "war") is string war) sb.Append('\n').Append(war).Append('\n');
                var who = new StringBuilder();
                Page.About(who, b, null);
                sb.Append(who.ToString().Replace("You lead the army of ", "We are the army of ").Replace("Your lords and their men", "Our lords and their men").Replace("Your men in all", "Our men in all"));
            }
            if (opening)
            {
                sb.Append("\nThe field is still loading, and I haven't written anything yet. Answer with {\"wake\": ").Append(n).Append(", \"say\": \"\"}\n");
                return sb.ToString();
            }
            if (x.First)
            {
                Lines(sb, "WHAT WE HAVE SAID IN THIS BATTLE SO FAR", Said(b, n));
                Lines(sb, "WRITTEN ORDERS YOU MADE IN THIS BATTLE; THEY CAN BE USED", x.Written);
            }

            List<string> earlier = Js.Lines(wake["earlier"]);
            Lines(sb, "WHAT I SAID JUST BEFORE (nothing of it is done yet; answer it together with my words now)", earlier);
            sb.Append("\nMY WORDS NOW\n").Append(Js.Str(wake["said"])?.Trim() ?? "").Append('\n');
            if (Js.Pair(wake["look_from"]) is double[] from && Js.Pair(wake["look_to"]) is double[] to) sb.Append("(I look from ").Append(Js.At(from)).Append(" towards ").Append(Js.At(to, 2)).Append(".)\n");
            List<string> given = Js.Lines(wake["given"]);
            if (orders) sb.Append("\nYours now: ").Append(given.Count > 0 ? string.Join(", ", given) : "none of my formations").Append(".\n");
            else sb.Append("\nIn this battle you give no orders. You answer, and show places with \"mark\"; what you would order you say.\n");
            Lines(sb, "WHAT BECAME OF YOUR ORDERS SINCE YOUR LAST MESSAGE", Js.Lines(wake["last"]));
            // a conversation that begins in the middle of a battle has read no earlier field to compare with
            if (!x.First) Lines(sb, "WHAT HAS CHANGED ON THE FIELD SINCE THE LAST MESSAGE YOU ANSWERED", Js.Lines(wake["changes"]));
            Lines(sb, "MARKED ON THE FIELD NOW, by you or by my keys", Js.Lines(wake["marks"]));

            // the ground in words once: with the first message of the field that got an answer
            x.Owes = x.Owed;
            if (wake["moment"] is JObject moment)
            {
                bool all = x.First || !GroundTold(b, n);
                Page.Field(sb, b, Whose(moment), x.Map, all, !Js.Yes(wake["fight"]), Page.PlacesTold(b, LastTold(b, n)), crossings: x.Tells(b, all));
                if (Js.Rows(moment["own"]).Where(r => Js.Yes(r["guards"])).Select(r => Js.Str(r["name"])).FirstOrDefault() is string guards) sb.Append("\nMy bodyguards: ").Append(guards).Append(".\n");
                if (moment["allies"] is JArray allies && allies.Count > 0)
                {
                    sb.Append("\nOTHERS ON OUR SIDE (they take no orders here, and the picture leaves them out)\n");
                    Page.Rows(sb, b, new JObject { ["own"] = moment["own"], ["theirs"] = allies }, x.Map, _ => true, false);
                }
            }
            if (x.Picture) sb.Append("\nThe picture shows the same field from above; the numbers along its edges are the metres used here.\n");
            sb.Append("\nAnswer my words with one JSON object and nothing outside it, \"wake\": ").Append(n).Append(".\n");
            return sb.ToString();
        }

        /// <summary>The same field, with every order saying whose it is: a formation does what I told it by hand, or what the lieutenant did.</summary>
        private static JObject Whose(JObject moment)
        {
            var m = (JObject)moment.DeepClone();
            foreach (JObject r in Js.Rows(m["own"]))
                if (Js.Str(r["by"]) is string by) r["order"] = (Js.Str(r["order"]) is string o && o.Trim().Length > 0 ? o.Trim() : "holds its ground") + (by == "you" ? " (your order)" : by == "another" ? " (another lord leads it, it takes no orders here)" : " (mine)");
            return m;
        }

        private static void Lines(StringBuilder sb, string head, List<string> lines)
        {
            if (lines.Count == 0) return;
            sb.Append('\n').Append(head).Append('\n');
            foreach (string l in lines) sb.Append("- ").Append(l).Append('\n');
        }

        /// <summary>A text of the first wake of this kind.</summary>
        private static string Of(Battle b, string kind, string field)
        {
            lock (b.Wakes) return b.Wakes.Values.Where(w => Js.Str(w["kind"]) == kind).Select(w => Js.Str(w[field])?.Trim()).FirstOrDefault(s => !string.IsNullOrEmpty(s));
        }

        /// <summary>The wake got an answer, so its message stands in the conversation.</summary>
        private static JObject Answer(Battle b, int k) => Js.ReadFile(b.AnswerPath(k), out _) is JObject a && Js.Yes(a["ok"]) ? a["answer"] as JObject : null;

        /// <summary>The last message before this one that got an answer: what it said of the field stands in the conversation.</summary>
        private static int LastTold(Battle b, int before) => b.Between(0, before).Where(w => Answer(b, w.Key) != null).Select(w => w.Key).DefaultIfEmpty(-1).Max();

        private static bool GroundTold(Battle b, int before) => b.Between(0, before).Any(w => w.Value["ground"] is JObject && Answer(b, w.Key) != null);

        /// <summary>My words and its answers so far, for a conversation that begins in the middle of a battle.</summary>
        private static List<string> Said(Battle b, int before)
        {
            var lines = new List<string>();
            foreach (KeyValuePair<int, JObject> w in b.Between(0, before).Where(w => Js.Str(w.Value["said"]) != null))
            {
                JObject a = Answer(b, w.Key);
                lines.Add(Js.N(Js.Num(w.Value["t"])) + " s, I: " + Js.Str(w.Value["said"]).Trim() + (a == null ? " (no answer)" : " / you: " + (Js.Str(a["say"])?.Trim() ?? "")));
            }
            return lines.TakeLast(20).ToList();
        }
    }
}
