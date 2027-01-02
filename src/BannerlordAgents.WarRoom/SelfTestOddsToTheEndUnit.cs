using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// What a realm's agent is told of a battle with me before it is fought: no army of its realm retreats from me, and one that loses in the open is gone from the map (reports.odds-to-the-end). Written
        /// from the entry alone. A party that carries "in_person" is mine, or rides in an army I lead. Only a battle with a party that was asked about says it: where I am stays my own affair.
        /// </summary>
        private static class OddsToTheEndUnit
        {
            private const string Id = "reports.odds-to-the-end: ", Mine = ",\"in_person\":true", Begins = "- The human player fights this one in person";

            /// <summary>The line on me, when it says both things: nobody retreats from me, and who loses in the open is gone.</summary>
            private static bool Says(string answer) => Lines(answer).Count == 1 && Regex.IsMatch(Lines(answer)[0], @"\b[Nn]o\b[^.:;]*\bretreats? from (him|the human player)\b") && Regex.IsMatch(Lines(answer)[0], @"\bopen\b[^.]*\bgone from the map\b");
            private static List<string> Lines(string answer) => (answer ?? "").Split('\n').Where(l => l.StartsWith(Begins)).ToList();
            /// <summary>Not a word of me or of it.</summary>
            private static bool Silent(string answer) => answer != null && !answer.Contains("human player") && !answer.Contains("gone from the map") && !Regex.IsMatch(answer, @"retreats? from (him|me)\b");
            private static int Times(string answer, string what) => Regex.Matches(answer ?? "", Regex.Escape(what)).Count;
            private static string Short(string answer) => answer == null ? "nothing" : Lines(answer).Count > 0 ? string.Join(" | ", Lines(answer)) : answer.Substring(0, Math.Min(400, answer.Length)).Replace("\n", " | ");

            public static void Run(string root)
            {
                string oldRoot = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT"), oldOverride = Room.RootOverride;
                string data = Path.Combine(root, "odds-to-the-end");
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", data);
                Room.RootOverride = data;
                var unit = new Unit { Data = data };
                try
                {
                    foreach (Action t in new Action[] { unit.InTheOpen, unit.WhereIAmStaysMine, unit.Storms, unit.UnderWay, unit.Pursuit, unit.OnMySide, unit.OtherQuestions })
                        try { t(); }
                        catch (Exception e) { Check(false, Id + t.Method.Name + " ran to its end (" + e.GetType().Name + ": " + e.Message + ")"); }
                }
                finally { Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", oldRoot); Room.RootOverride = oldOverride; }
            }

            private sealed class Unit
            {
                public string Data;
                private const string Bolg = "lord_bolg", Me = "lord_me", Other = "lord_lg", Mate = "lord_mate";

                private static string Edoras(string extra = "") => "{\"id\":\"castle_e\",\"name\":\"Edoras\",\"kind\":\"castle\",\"faction_name\":\"Dol Guldur\",\"garrison\":100,\"militia\":50,\"defence\":260,\"wall_level\":1,\"x\":40,\"y\":25" + extra + "}";
                private static string Keep(string extra = "") => "{\"id\":\"castle_k\",\"name\":\"Orc Keep\",\"kind\":\"castle\",\"garrison\":200,\"militia\":100,\"defence\":500,\"wall_level\":2,\"x\":20,\"y\":29" + extra + "}";

                /// <summary>A map as a realm sees it: its own, whom it sees or saw last, the enemy's places near it, its own, battles.</summary>
                private static string View(string own = null, string seen = "", string last = "", string frontier = "", string holdings = "", string battles = "") =>
                    "{\"hours\":1000,\"map\":\"test\",\"own\":[" + (own ?? Ours()) + "],\"seen\":[" + seen + "],\"last_seen\":[" + last + "],\"frontier\":[" + frontier + "],\"holdings\":[" + holdings + "],\"battles\":[" + battles + "]}";
                private static string Ours(string extra = "") => OwnLord("p_bolg", Bolg, "Bolg", 30, 27, 900, 1800, ",\"march\":{\"base\":3.0}" + extra);
                private static string Foe(string lord, string name, string extra = "", double x = 31, double y = 27, string doing = "holding position", double seen = 1000, int men = 1200) => Enemy("p_" + lord.Substring(5), lord, name, x, y, men, men * 2, seen, doing, extra);

                private string Ask(string view, string args, string tool = "battle_odds") => AskTool(MapTool(Data, "odds", view), tool, args);
                private static string Odds(string theirs, string at = null, string how = null, string ours = Bolg) =>
                    "{\"ours\":[\"" + ours + "\"]" + (theirs == null ? "" : ",\"theirs\":[" + string.Join(",", theirs.Split(',').Select(t => "\"" + t + "\"")) + "]") + (at == null ? "" : ",\"at\":\"" + at + "\"") + (how == null ? "" : ",\"how\":\"" + how + "\"") + "}";

                /// <summary>Asked of a battle in which a party of mine is named: it is said, once.</summary>
                private void Told(string what, string view, string args, string tool = "battle_odds", string begins = "BATTLE ODDS:")
                {
                    string a = Ask(view, args, tool);
                    Check(a != null && a.StartsWith(begins) && Says(a) && Times(a, "gone from the map") == 1, Id + what + ": no army of theirs retreats from me, and one that loses in the open is gone from the map, said once (" + Short(a) + ")");
                    // the same map without the mark: then it is a battle like any other
                    string b = Ask(view.Replace(Mine, ""), args, tool), c = Ask(view.Replace(Mine, ",\"in_person\":false"), args, tool);
                    Check(b != null && b.StartsWith(begins) && Silent(b) && Silent(c), Id + what + ": against another lord in my place not a word of it (" + Short(b) + ")");
                }

                /// <summary>I am on the map, but nobody asked about me: the answer is the one it would be if another stood there, letter for letter.</summary>
                private void Hidden(string what, string view, string args, string tool = "battle_odds", string begins = "BATTLE ODDS:")
                {
                    string a = Ask(view, args, tool), b = Ask(view.Replace(Mine, ""), args, tool);
                    Check(view.Contains(Mine) && a != null && a.StartsWith(begins) && Silent(a) && a == b, "reports.to-the-end, " + Id + what + ": nothing says that I am there, and the answer is the same as if another lord were (" + (a == b ? "the same; " : "not the same; ") + Short(a) + ")");
                }

                public void InTheOpen()
                {
                    string view = View(seen: Foe(Me, "Erkenbrand", Mine) + "," + Foe(Other, "Lorgath", x: 33));
                    Told("in the open, I am named by my lord's id", view, Odds(Me));
                    Told("in the open, I am named by my party's id", view, Odds("p_me"));
                    Told("in the open, another lord and I", view, Odds(Other + "," + Me));
                    Told("in the open, I was seen last some hours ago", View(last: Foe(Me, "Erkenbrand", Mine, seen: 992)), Odds(Me));
                    Told("in the open, I lead an army", View(seen: Foe(Me, "Erkenbrand", Mine + ",\"army_men\":4000,\"army_parties\":5")), Odds(Me));
                    Told("in the open, a lord who rides in my army is named", View(seen: Foe(Mate, "Elfhelm", Mine, 31.1)), Odds(Mate));
                    Told("in the open, two of my army are named", View(seen: Foe(Me, "Erkenbrand", Mine) + "," + Foe(Mate, "Elfhelm", Mine, 31.1)), Odds(Me + "," + Mate));
                    // it is the same whoever is the stronger
                    foreach (int men in new[] { 50, 900, 9000 }) Told("in the open, I have " + men + " men", View(seen: Foe(Me, "Erkenbrand", Mine, men: men)), Odds(Me));
                }

                public void WhereIAmStaysMine()
                {
                    string both = Foe(Other, "Lorgath") + "," + Foe(Me, "Erkenbrand", Mine, 80, 29);
                    Hidden("in the open against another lord, and I am far away in sight", View(seen: both), Odds(Other));
                    Hidden("a storm of a castle I sit in, asked with the castle alone", View(seen: Foe(Me, "Erkenbrand", Mine + ",\"entrance\":\"castle_e\"", 40, 25, "inside Edoras"), frontier: Edoras()), Odds(null, "castle_e"));
                    Hidden("the same, and I was seen there last some hours ago", View(last: Foe(Me, "Erkenbrand", Mine + ",\"entrance\":\"castle_e\"", 40, 25, "inside Edoras", 980), frontier: Edoras()), Odds(null, "castle_e"));
                    Hidden("a storm of its castle by another lord, and I sit in one of mine", View(seen: Foe(Other, "Lorgath", ",\"toward\":\"castle_k\"", 20.4, 29, "besieging Orc Keep") + "," + Foe(Me, "Erkenbrand", Mine + ",\"entrance\":\"castle_e\"", 40, 25, "inside Edoras"),
                        frontier: Edoras(), holdings: Keep(",\"status\":\"under siege by Lorgath (Dol Guldur)\"")), Odds(null, "castle_k"));
                }

                public void Storms()
                {
                    string camp(string extra) => Foe(Me, "Erkenbrand", extra + ",\"toward\":\"castle_k\"", 20.4, 29, "besieging Orc Keep", men: 2500);
                    string besieged = Keep(",\"status\":\"under siege by Erkenbrand (Dol Guldur)\"");
                    Told("its army storms a castle I am named in", View(seen: Foe(Me, "Erkenbrand", Mine + ",\"entrance\":\"castle_e\"", 40, 25, "inside Edoras"), frontier: Edoras()), Odds(Me, "castle_e"));
                    Told("I storm its castle and am named", View(seen: camp(Mine), holdings: besieged), Odds(Me, "castle_k"));
                    Told("I besiege its castle, asked with the castle alone", View(seen: camp(Mine), holdings: besieged), Odds(null, "castle_k"));
                    Told("its lord strikes my siege camp, and I am named", View(seen: camp(Mine), holdings: besieged), Odds(Me, "castle_k", "strike"));
                    Told("its lord strikes my siege camp, asked with the castle alone", View(seen: camp(Mine), holdings: besieged), Odds(null, "castle_k", "strike"));
                }

                private static string Battle(string place, string name, string ours, string us, string them) =>
                    "{\"key\":\"b1\",\"kind\":\"" + (place == null ? "field" : "siege_outside") + "\",\"place\":" + (place == null ? "null" : "\"" + place + "\"") + ",\"place_name\":" + (name == null ? "null" : "\"" + name + "\"") + ",\"town\":false,\"x\":30,\"y\":27,\"started\":995,\"hours_in\":5,\"ours\":\"" + ours + "\",\"walls_worth\":1,"
                    + "\"us\":{\"healthy\":900,\"casualties\":100,\"power\":2,\"advantage\":1,\"morale\":80,\"led_by\":\"Bolg\",\"settlement_led\":false,\"parties\":[\"p_bolg\"]},"
                    + "\"them\":{\"healthy\":1200,\"casualties\":100,\"power\":2,\"advantage\":1,\"led_by\":\"" + them + "\",\"settlement_led\":false,\"parties\":[\"" + us + "\"]}}";

                public void UnderWay()
                {
                    string view = View(Ours(",\"doing\":\"fighting\""), Foe(Me, "Erkenbrand", Mine, 30.2, 27, "fighting"), battles: Battle(null, null, "attackers", "p_me", "Erkenbrand"));
                    Told("a battle that is under way, and I am named", view, Odds(Me), begins: "BATTLE ODDS: a battle already under way");
                    Hidden("another lord's battle is under way, and I am near", View(Ours(",\"doing\":\"fighting\""), Foe(Other, "Lorgath", "", 30.2, 27, "fighting") + "," + Foe(Me, "Erkenbrand", Mine, 90, 29), battles: Battle(null, null, "attackers", "p_lg", "Lorgath")), Odds(Other));
                }

                public void Pursuit()
                {
                    string view = View(seen: Foe(Me, "Erkenbrand", Mine, 36, 27) + "," + Foe(Other, "Lorgath", "", 24, 27));
                    Told("its lord goes after me", view, "{\"ours\":[\"lord_bolg\"],\"target\":\"lord_me\"}", "engagement", "ENGAGEMENT:");
                    Told("its lord goes after me, named by my party", view, "{\"ours\":[\"lord_bolg\"],\"target\":\"p_me\"}", "engagement", "ENGAGEMENT:");
                    Hidden("its lord goes after another lord, and I am far from there", View(seen: Foe(Other, "Lorgath", "", 24, 27) + "," + Foe(Me, "Erkenbrand", Mine, 90, 29)), "{\"ours\":[\"lord_bolg\"],\"target\":\"lord_lg\"}", "engagement", "ENGAGEMENT:");
                }

                /// <summary>My own lieutenant asks, and my party is among ours: it is as true for it.</summary>
                public void OnMySide()
                {
                    string own = Ours() + "," + OwnLord("p_me", Me, "Erkenbrand", 30.2, 27, 800, 1600, ",\"march\":{\"base\":3.0}" + Mine);
                    Told("my own party is among ours", View(own, Foe(Other, "Lorgath")), Odds(Other, ours: Me));
                    Hidden("my own party is on our side, and a lord of mine is asked about alone", View(own.Replace("30.2", "90"), Foe(Other, "Lorgath")), Odds(Other));
                }

                public void OtherQuestions()
                {
                    string view = View(seen: Foe(Me, "Erkenbrand", Mine, 36, 27), frontier: Edoras(), holdings: Keep());
                    foreach ((string tool, string args) in new[] { ("can_catch", "{\"hunter\":\"lord_bolg\",\"quarry\":\"lord_me\"}"), ("roads_in", "{\"to\":\"castle_k\"}"), ("muster", "{\"at\":\"castle_k\"}") })
                    {
                        string a = Ask(view, args, tool);
                        Check(a == null || !a.Contains("gone from the map") && !Regex.IsMatch(a, @"retreats? from him"), Id + tool + " reckons no battle and says nothing of it (" + Short(a) + ")");
                    }
                }
            }
        }
    }
}
