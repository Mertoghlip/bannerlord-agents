using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using BannerlordAgents.Battle;
using BannerlordAgents.WarRoom;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>
    /// A battle that is over, to be read by me (rule battle-lieutenant.afterwards): message by message what the agent was told, what it asked and was answered, what it ordered and why,
    /// and what became of it. One page, review.html, in the battle's own folder, made from the files that lie there. Never while the battle goes on: the enemy's questions tell its plan.
    /// </summary>
    internal static class Review
    {
        internal const string FileName = "review.html";

        /// <summary>The page's path; null with the reason when there is none.</summary>
        /// <remarks>all: also what the enemy's agent and its realm's agent say to each other, which otherwise never reaches me (battle-word.not-for-me).</remarks>
        internal static string Write(string folder, out string fault, bool all = false)
        {
            fault = null;
            var b = new Battle(folder);
            if (!b.IsOver && Directory.Exists(folder) && Directory.EnumerateFiles(folder).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max() > DateTime.UtcNow.AddMinutes(-10))
            { fault = "that battle isn't over yet; what the enemy's agent asks and plans is only shown afterwards"; return null; }
            b.ReadTo(int.MaxValue, out _);
            if (b.Wakes.Count == 0) { fault = "nothing was asked in that battle"; return null; }
            string page = Compose(b, all), path = Path.Combine(folder, FileName);
            Disk.Replace(path, page);
            return path;
        }

        internal const string NotShown = "What its realm's agent and it say to each other isn't shown here (-All shows it).";
        /// <summary>The parts of a message in which its realm's agent speaks, each up to the next head of the message's own.</summary>
        private static readonly Regex Heard = new Regex(@"^(THE WORD OF YOUR REALM'S AGENT|THE PLAN OF YOUR REALM'S AGENT|WHAT YOUR REALM'S AGENT HAD)[^\n]*\n[\s\S]*?(?=^(?:THE WORD OF YOUR REALM'S AGENT|THE PLAN OF YOUR REALM'S AGENT|WHAT YOUR REALM'S AGENT HAD|WHY|Why: |YOUR |THEIR |ORDERS IN FORCE|THE GROUND|THE FIELD|THE BATTLE|WHAT HAS CHANGED|WHAT BECAME|Asked: |Answer )|\z)", RegexOptions.Multiline);
        private static readonly Regex Speaks = new Regex(@"realm|against_word|at all costs|\b(?:the|its|a) word\b", RegexOptions.IgnoreCase);

        /// <summary>A text without what the two agents say to each other: its parts in a message, and each line in which it is spoken of. Nothing marks the place.</summary>
        internal static string Hide(string text, bool all)
            => all || text == null ? text : string.Join("\n", Heard.Replace(text.Replace("\r\n", "\n"), "").Split('\n').Where(l => !Speaks.IsMatch(l)));

        internal static string Compose(Battle b, bool all = true)
        {
            // my lieutenant's battles have nothing of the kind
            all |= b.Wakes.Values.Any(w => w["said"] != null || w["war"] != null);
            JObject over = Js.ReadFile(b.OverPath, out _);
            bool mine = b.Wakes.Values.Any(w => w["said"] != null || w["war"] != null);
            var sb = new StringBuilder();
            sb.Append("<!doctype html>\n<html lang=\"en\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><title>Battle ").Append(E(b.Name)).Append("</title>\n<style>").Append(Style).Append("</style>\n<main>\n");
            sb.Append("<h1>").Append(mine ? "My lieutenant in a battle" : "The enemy's agent in a battle").Append("</h1>\n<p class=\"about\">");
            sb.Append(E(string.Join(", ", new[] { Js.Str(b.About["kind"]), Js.Str(b.About["place"]), Js.Str(b.About["date"]), Js.Str(b.About["realm"]) }.Where(s => !string.IsNullOrWhiteSpace(s)))));
            sb.Append(". ").Append(E(b.Ended(over) is string r ? "It ended after " + Js.N(Js.Num(over["t"])) + " s: " + End(r, mine) + "." : "Its end wasn't noted.")).Append("</p>\n");
            if (!all) sb.Append("<p class=\"small\">").Append(E(NotShown)).Append("</p>\n");
            List<KeyValuePair<int, JObject>> wakes = b.Wakes.ToList();
            for (int i = 0; i < wakes.Count; i++) One(sb, b, wakes[i].Key, wakes[i].Value, i + 1 < wakes.Count ? wakes[i + 1].Value : null, all);
            return sb.Append("</main></html>\n").ToString();
        }

        /// <summary>
        /// The end in my words. The file says it to whom it serves: my lieutenant's "you" is my army, the enemy's agent's is the army I fought. Older battles hold the game's own word for
        /// defenders who drew back to the keep.
        /// </summary>
        internal static string End(string r, bool mine)
        {
            string me = mine ? "I" : "the agent", other = mine ? "the enemy" : "I";
            if (r == "you won") return me + " won";
            if (r == "they won") return other + " won";
            if (r == "you retreated") return me + " retreated";
            if (r == "they retreated") return other + " retreated";
            if (r.StartsWith("the walls are ", StringComparison.Ordinal)) return "the walls were taken, and enough of their defenders got away to the keep for a fight there";
            return r;
        }

        private static void One(StringBuilder sb, Battle b, int n, JObject wake, JObject next, bool all)
        {
            string kind = Js.Str(wake["kind"]), name = n.ToString("000"), talk = Path.Combine(b.Folder, "talk");
            double t = Js.Num(wake["t"]);
            JObject file = Js.ReadFile(b.AnswerPath(n), out _), said = file?["answer"] as JObject;
            sb.Append("<section>\n<h2><span class=\"t\">").Append(kind == "opening" ? "loading" : double.IsNaN(t) ? "" : Js.N(t) + " s").Append("</span> ").Append(E(Js.Str(wake["said"]) is string words ? "I: " + words : string.Join("; ", Js.Lines(wake["why"]).Where(l => all || !Speaks.IsMatch(l))))).Append("</h2>\n");

            // the answer first: what it did, and why
            if (file == null) sb.Append("<p class=\"no\">No answer.</p>\n");
            else if (!Js.Yes(file["ok"])) sb.Append("<p class=\"no\">No answer: ").Append(E(Js.Str(file["why"]) ?? "?")).Append("</p>\n");
            else
            {
                if (Js.Str(said?["say"]) is string say && say.Trim().Length > 0) sb.Append("<p class=\"say\">").Append(E(say)).Append("</p>\n");
                BattleAnswer a = BattleAnswers.Read(said?.ToString(Formatting.None), true);
                var lines = a.Men.Select(m => m.Said).Concat(a.Place.Select(p => p.Said)).Concat(a.Engines.Select(e => e.Said)).Concat(a.Orders.Select(o => o.Said + (o.Then == null ? "" : ", then " + o.Then.Words) + (o.Why == null ? "" : " - " + o.Why)))
                    .Concat(a.Write.Select(w => "wrote the order \"" + w.Key + "\"")).Concat(a.Tell.Select(x => "will tell me \"" + x.Say + "\" when " + x.Text)).ToList();
                if (lines.Count > 0) { sb.Append("<ul class=\"orders\">"); foreach (string l in lines) sb.Append("<li>").Append(E(l)).Append("</li>"); sb.Append("</ul>\n"); }
                else if (Js.Str(said?["say"]) == null) sb.Append("<p class=\"small\">It ordered nothing.</p>\n");
                foreach (string f in a.Faults) sb.Append("<p class=\"no\">Not understood: ").Append(E(f)).Append("</p>\n");
                if (Hide(a.Note, all) is { Length: > 0 } its) sb.Append("<p class=\"note\">Its note: ").Append(E(its)).Append("</p>\n");
                sb.Append("<p class=\"small\">Answered in ").Append(Js.N(Js.Num(file["seconds"]), 1)).Append(" s.</p>\n");
            }
            List<string> last = Js.Lines(next?["last"]).Where(l => all || !Speaks.IsMatch(l)).ToList();
            if (last.Count > 0) { sb.Append("<p class=\"small\">What became of it:</p><ul class=\"last\">"); foreach (string l in last) sb.Append("<li>").Append(E(l)).Append("</li>"); sb.Append("</ul>\n"); }

            if (Js.ReadText(Path.Combine(talk, name + "-questions.txt")) is string asked) Fold(sb, "What it asked, and what it was told (" + asked.Split('\n').Count(l => l.StartsWith("ASKED ", StringComparison.Ordinal)) + ")", asked, true);
            foreach (string png in Directory.Exists(talk) ? Directory.GetFiles(talk, name + "*-picture*.png").OrderBy(p => p, StringComparer.Ordinal) : Enumerable.Empty<string>())
                sb.Append("<details><summary>The picture it got</summary><img loading=\"lazy\" alt=\"The field from above at ").Append(Js.N(t)).Append(" s\" src=\"talk/").Append(E(Path.GetFileName(png))).Append("\"></details>\n");
            foreach (string part in new[] { name, name + "b" })
            {
                if (Js.ReadText(Path.Combine(talk, part + "-message.txt")) is string message) Fold(sb, part == name ? "Everything it was told" : "Asked once more, because its answer couldn't be read", Hide(message, all), false);
                if (Js.ReadText(Path.Combine(talk, part + "-thinking.txt")) is string thought) Fold(sb, "What it thought", Hide(thought, all), false);
                if (Js.ReadText(Path.Combine(talk, part + "-reply.txt")) is string reply) Fold(sb, "Its answer as it wrote it", Hide(reply, all), false);
            }
            sb.Append("</section>\n");
        }

        private static void Fold(StringBuilder sb, string head, string text, bool open)
            => sb.Append("<details").Append(open ? " open" : "").Append("><summary>").Append(E(head)).Append("</summary><pre>").Append(E(text.Trim())).Append("</pre></details>\n");

        private static string E(string s) => WebUtility.HtmlEncode(s ?? "");

        private const string Style = @"
:root{--ground:#f6f3ec;--ink:#2b2621;--dim:#6f665a;--line:#d9d1c3;--accent:#8a3b2a}
@media (prefers-color-scheme:dark){:root{--ground:#1d1a17;--ink:#e9e2d6;--dim:#a2978a;--line:#3a342d;--accent:#d98a6e}}
body{margin:0;background:var(--ground);color:var(--ink);font:16px/1.55 Georgia,'Times New Roman',serif}
main{max-width:52rem;margin:0 auto;padding:2.5rem 1.25rem 5rem}
h1{font-size:1.9rem;line-height:1.2;margin:0 0 .4rem;text-wrap:balance}
.about{color:var(--dim);margin:0 0 2rem}
section{border-top:1px solid var(--line);padding:1.4rem 0}
h2{font-size:1.1rem;line-height:1.4;margin:0 0 .6rem;font-weight:600}
.t{color:var(--accent);font-variant-numeric:tabular-nums;margin-right:.5rem}
p{margin:.4rem 0}.say{font-size:1.1rem}.no{color:var(--accent)}.small,.last{color:var(--dim);font-size:.92rem}.note{font-style:italic}
ul{margin:.4rem 0;padding-left:1.2rem}
summary{cursor:pointer;color:var(--dim);padding:.25rem 0}summary:focus-visible{outline:2px solid var(--accent)}
pre{white-space:pre-wrap;overflow-wrap:anywhere;font:13px/1.5 Consolas,monospace;border-left:2px solid var(--line);margin:.4rem 0 .8rem;padding:.1rem 0 .1rem .9rem}
img{max-width:100%;height:auto;display:block;margin:.4rem 0 .8rem}
";
    }
}
