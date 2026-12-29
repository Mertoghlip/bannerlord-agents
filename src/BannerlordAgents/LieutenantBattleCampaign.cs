using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;

namespace BannerlordAgents
{
    /// <summary>
    /// The way between the campaign's conversation and that of a battle (Dec 25; LieutenantBattle). Before it: how the war stands, what we last said on the map, how I like my battles
    /// fought. After it: a report that goes with my next words, never by itself. All of it stands in the conversation of the save being played (chat.jsonl: "battle" and "fought"), so it
    /// comes back with that save, and an earlier one has none of it.
    /// </summary>
    internal static partial class Lieutenant
    {
        /// <summary>Reports of battles the lieutenant has not read yet: each goes with every message until one that carried it is answered, as the allies' letters do.</summary>
        private static readonly List<WatchNote> Battles = new List<WatchNote>();
        internal const int TalkBefore = 14, MostLiked = 40;
        /// <summary>The messages of this load with words I wrote in a battle, and whether a proposal waited here as they were sent (LieutenantRules.InBattle).</summary>
        private static readonly Dictionary<int, bool> BattleWords = new Dictionary<int, bool>();

        private static List<string> BattlesFor(int n)
        {
            foreach (WatchNote b in Battles) if (b.Chat < 0) b.Chat = n;
            return Battles.Select(b => b.Text).ToList();
        }

        /// <summary>How I like my battles fought, from what I said in those before, oldest first.</summary>
        internal static List<string> Liked()
        {
            List<string> all = Thread.Where(l => (string)l["k"] == "fought").Select(l => ((string)l["t"] ?? "").Trim()).Where(t => t.Length > 0).ToList();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            all = Enumerable.Reverse(all).Where(seen.Add).Take(MostLiked).Reverse().ToList();   // of two the same the newer
            return all;
        }

        /// <summary>What a battle's conversation is told of the campaign as it begins (game's thread). A part that can't be read is left out.</summary>
        internal static string BeforeBattle()
        {
            var sb = new StringBuilder();
            void Part(string what, Action write)
            {
                int was = sb.Length;
                try { write(); }
                catch (Exception e) { sb.Length = was; Diag.Swallowed("telling the lieutenant of " + what + " before a battle", e); }
            }
            Part("the war", () => War(sb));
            Part("our last talk", () => Talk(sb));
            Part("the proposal that waits", () =>
            {
                if (_pending != null) sb.Append("\nON THE MAP A PROPOSAL OF YOURS WAITS FOR MY ANSWER\n").Append(LieutenantBattleTalk.Short(_pending.Say, 400)).Append("\nWhat I say in this battle is no answer to it.\n");
            });
            Part("how I like my battles fought", () =>
            {
                List<string> liked = Liked();
                if (liked.Count == 0) return;
                sb.Append("\nHOW I LIKE MY BATTLES FOUGHT (from what I said in earlier ones, oldest first; where two disagree the newer counts)\n");
                foreach (string l in liked) sb.Append("- ").Append(l).Append('\n');
            });
            return sb.ToString().Trim();
        }

        private static void War(StringBuilder sb)
        {
            Kingdom realm = Agent != null ? Bridge.SeatOf(Agent.Realm) : null;
            if (realm == null || Campaign.Current == null) return;
            sb.Append("HOW THE WAR STANDS\n");
            sb.Append("It is ").Append(Text.When(CampaignTime.Now.ToHours)).Append(". I am ").Append(Names.Hero(Hero.MainHero)).Append(realm.RulingClan == Clan.PlayerClan ? ", ruler of " : ", of ").Append(Names.Faction(realm)).Append(".\n");
            sb.Append("Our realm: ").Append(Strength(realm)).Append('\n');
            List<Kingdom> foes = Kingdom.All.Where(k => k != realm && !k.IsEliminated && realm.IsAtWarWith(k)).OrderByDescending(k => k.CurrentTotalStrength).ToList();
            if (foes.Count == 0) sb.Append("We are at war with no kingdom.\n");
            foreach (Kingdom k in foes) sb.Append("At war with ").Append(Names.Faction(k)).Append(": ").Append(Strength(k)).Append('\n');
        }

        private static string Strength(Kingdom k)
            => "strength " + Text.N((int)k.CurrentTotalStrength) + ", " + k.Fiefs.Count(f => f.IsTown) + " towns, " + k.Fiefs.Count(f => f.IsCastle) + " castles, " + k.AliveLords.Count + " lords.";

        private static void Talk(StringBuilder sb)
        {
            List<string> last = Thread.Where(l => (string)l["k"] != "battle" && !IsOrderNews(l)).Select(l => ForLieutenant(l, false)).Where(l => l != null).ToList();
            if (last.Count == 0) return;
            sb.Append("\nWHAT WE LAST SAID ON THE MAP (oldest first)\n");
            foreach (string l in last.Skip(Math.Max(0, last.Count - TalkBefore))) sb.Append(l.Length > 500 ? l.Substring(0, 500) + " [cut]" : l).Append('\n');
        }

        /// <summary>Everything said in a battle, line by line as it is said, for reading by hand: lieutenant\battles.jsonl of the campaign.</summary>
        internal static void BattleSaid(object line)
        {
            if (_chatFile == null) return;
            JObject o = JObject.Parse(Json.Line(line));
            o["load"] = Bridge.History?.Label;
            o["h"] = Campaign.Current != null ? CampaignTime.Now.ToHours : (double?)null;
            o["w"] = DateTime.Now.ToString("o", Text.Inv);
            string json = o.ToString(Newtonsoft.Json.Formatting.None), file = Path.Combine(Path.GetDirectoryName(_chatFile), "battles.jsonl");
            Background.Post("the lieutenant's talk in a battle", () => Files.Append(file, json));
        }

        /// <summary>A battle is over (game's thread): its report waits for my next words, and what I like is kept for the next battle. report null: nothing was said in it.</summary>
        internal static void AfterBattle(string report, string window, List<string> liked)
        {
            if (report == null || Campaign.Current == null) return;
            foreach (string l in liked) Keep("fought", l);
            Keep("battle", report, say: window);
            Battles.Add(new WatchNote { Text = report });
            LieutenantWindow.Add(window, Aside, false);
            Diag.Count("lieutenant:battle reports");
        }
    }
}
