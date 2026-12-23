using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BannerlordAgents;
using BannerlordAgents.Tools;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Siege;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Dec 23: the order door's own part in keeping a siege camp (Orders.GiveTool, StartTool), which the rest of the test cannot reach, since it works on the game's types. It runs in an
        /// application domain of its own that finds the game's DLLs in the install (read only, no game started), on a bare lord's party in a bare siege camp, and asks the game's
        /// own rule (BesiegerCamp.CheckBesiegerPartiesAndMakeThemLeave) whether he may stay.
        /// </summary>
        private static void SiegeDoorTests(string root)
        {
            AppDomain own = AppDomain.CreateDomain("the order door at a siege", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (SiegeDoorBench)own.CreateInstanceAndUnwrap(typeof(SiegeDoorBench).Assembly.FullName, typeof(SiegeDoorBench).FullName);
                foreach (string line in bench.Run()) Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    /// <summary>The installed game's DLLs, for a domain of its own: found as the build finds them (GamePath.props beside the solution, BANNERLORD_DIR, then Steam's usual folder).</summary>
    internal static class InstalledGame
    {
        private static List<string> Folders()
        {
            string game = Environment.GetEnvironmentVariable("BANNERLORD_DIR");
            for (DirectoryInfo d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); d != null; d = d.Parent)
            {
                string props = Path.Combine(d.FullName, "GamePath.props");
                if (!File.Exists(props)) continue;
                game = System.Xml.Linq.XDocument.Load(props).Descendants("BannerlordDir").Select(x => x.Value).FirstOrDefault() ?? game;
                break;
            }
            if (string.IsNullOrWhiteSpace(game)) game = @"C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord";
            var folders = new List<string> { Path.Combine(game, "bin", "Win64_Shipping_Client") };
            foreach (string m in new[] { "Native", "SandBoxCore", "SandBox", "TAOM.Dependencies" }) folders.Add(Path.Combine(game, "Modules", m, "bin", "Win64_Shipping_Client"));
            return folders;
        }

        /// <summary>From here on this domain finds the game's assemblies (call it before any method that names one of its types).</summary>
        public static void Find()
        {
            List<string> folders = Folders();
            AppDomain.CurrentDomain.AssemblyResolve += (o, e) =>
            {
                string file = folders.Select(f => Path.Combine(f, new AssemblyName(e.Name).Name + ".dll")).FirstOrDefault(File.Exists);
                return file != null ? Assembly.LoadFrom(file) : null;
            };
        }
    }

    /// <summary>The order door on the game's own types, in a domain that has the game's DLLs. Each line it returns is a check: "+" or "-", then its words.</summary>
    internal sealed class SiegeDoorBench : MarshalByRefObject
    {
        public string[] Run()
        {
            InstalledGame.Find();
            return Checks();
        }

        private static T Bare<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));

        private static void Put(object o, string name, object value, Type from = null)
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (Type t = from ?? o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, all) ?? t.GetField("<" + name + ">k__BackingField", all);
                if (f != null) { f.SetValue(f.IsStatic ? null : o, value); return; }
            }
            throw new MissingFieldException((from ?? o.GetType()).Name, name);
        }

        private static string[] Checks()
        {
            var lines = new List<string>();
            void Check(bool ok, string what) => lines.Add((ok ? "+" : "-") + what);
            try { Door(Check); }
            catch (Exception e) { Check(false, "siege order: the order door on the game's own types could not be tried: " + e.ToString().Replace("\r\n", " | ")); }
            return lines.ToArray();
        }

        private static void Door(Action<bool, string> check)
        {
            // a campaign with a clock and nothing else, two castles, and lords' parties that only know where they are
            var campaign = Bare<Campaign>();
            Type clock = typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem.MapTimeTracker");
            object time = FormatterServices.GetUninitializedObject(clock);
            Put(null, "TimeTicksPerHour", 1000L, typeof(CampaignTime));
            CampaignTime now = CampaignTime.Hours(112000);
            Put(time, "_numTicks", typeof(CampaignTime).GetField("_numTicks", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(now));
            Put(campaign, "MapTimeTracker", time);
            var objects = Bare<CampaignObjectManager>();
            Put(objects, "_mobileParties", new MBList<MobileParty>());
            Put(objects, "_lordParties", new MBList<MobileParty>());
            Put(campaign, "CampaignObjectManager", objects);
            Put(null, "Current", campaign, typeof(Campaign));
            MBObjectManager.Init();
            MBObjectManager.Instance.RegisterType<Settlement>("Settlement", "Settlements", 4u);
            Settlement Castle(string id)
            {
                var s = Bare<Settlement>();
                s.StringId = id;
                MBObjectManager.Instance.RegisterObject(s);
                return s;
            }
            Settlement gwigar = Castle("castle_gwigar"), dale = Castle("castle_dale");
            var camps = new Dictionary<MobileParty, BesiegerCamp>();
            MobileParty Camped(string id, Settlement at)
            {
                var p = Bare<MobileParty>();
                p.StringId = id;
                var ai = Bare<MobilePartyAi>();
                Put(ai, "_mobileParty", p);
                Put(p, "Ai", ai);
                Put(p, "_attachedParties", new MBList<MobileParty>());
                var party = Bare<PartyBase>();
                Put(party, "MobileParty", p);
                Put(party, "MemberRoster", Bare<TroopRoster>());
                Put(p, "Party", party);
                var siege = Bare<SiegeEvent>();
                Put(siege, "BesiegedSettlement", at);
                var camp = Bare<BesiegerCamp>();
                Put(camp, "SiegeEvent", siege);
                Put(camp, "_besiegerParties", new MBList<MobileParty> { p });
                Put(p, "_besiegerCamp", camp);
                p.SetMoveBesiegeSettlement(at, MobileParty.NavigationType.Default);
                camps[p] = camp;
                return p;
            }
            // the game's siege tick: a besieger whose standing move is not to besiege is taken out of his camp (taking him out for good needs a whole game: that it began is enough)
            bool Stays(MobileParty p)
            {
                try { camps[p].CheckBesiegerPartiesAndMakeThemLeave(); } catch (Exception) { return false; }
                return p.BesiegerCamp == camps[p] && p.BesiegedSettlement != null;
            }
            Hero Lord(string id) { var h = Bare<Hero>(); h.StringId = id; return h; }
            string Give(MobileParty p, string tool, string at, out ToolOrder o, out AgentChannel.AgentOrder a, string storm = null)
            {
                Hero lord = Lord("lord_" + p.StringId);
                o = new ToolOrder { Tool = tool, Lord = lord.StringId, LordName = lord.StringId, Party = p.StringId, At = at };
                if (storm != null) o.Settings["storm"] = double.Parse(storm);
                a = new AgentChannel.AgentOrder { Lord = lord.StringId, Do = tool, At = at };
                string status = "refused";
                string said = Orders.GiveTool(lord, p, Library.Get(tool), o, a, null, "agent", tool + " " + at, lord.StringId + " " + tool + " " + at, new List<string>(), ref status);
                return status + ": " + said;
            }
            MobileParty idle = Camped("p_idle", gwigar);
            bool before = Stays(idle);
            idle.SetMoveModeHold();
            check(before && !Stays(idle), "siege door: the bench is the game's: a besieger told to besiege stays in his camp, one told to hold is taken out of it");

            MobileParty dain = Camped("p_dain", gwigar);
            string first = Give(dain, "besiege", "castle_gwigar", out ToolOrder o1, out AgentChannel.AgentOrder a1);
            check(first.StartsWith("applied", StringComparison.Ordinal) && Stays(dain) && dain.Ai.DoNotMakeNewDecisions && o1.InCamp && Math.Abs(o1.CampAsOf - 112000) < 0.1,
                  "siege door: our siege order for the place he is camped at leaves him in his camp at the game's next siege tick (" + first + ", " + dain.DefaultBehavior + ", asked at hour " + o1.CampAsOf + ")");

            MobileParty nar = Camped("p_nar", gwigar);
            string other = Give(nar, "besiege", "castle_dale", out ToolOrder o2, out _);
            bool leftForOther = !Stays(nar);
            MobileParty val = Camped("p_val", gwigar);
            string kind = Give(val, "hold", null, out ToolOrder o3, out _);
            check(leftForOther && !o2.InCamp && !Stays(val) && !o3.InCamp && other.StartsWith("applied", StringComparison.Ordinal) && kind.StartsWith("applied", StringComparison.Ordinal),
                  "siege door: an order to besiege another place, or of another kind, takes him out of his camp as before (" + other + " | " + kind + ")");

            // the same siege again, word for word, and then with another number: neither takes him out, neither is "already held" (his run may have lifted that siege), both go to that run
            string same = Give(dain, "besiege", "castle_gwigar", out ToolOrder o4, out AgentChannel.AgentOrder a4);
            string changed = Give(dain, "besiege", "castle_gwigar", out ToolOrder o5, out AgentChannel.AgentOrder a5, "1");
            check(a1.ToolRun > 0 && a4.ToolRun == a1.ToolRun && a5.ToolRun == a1.ToolRun && Stays(dain) && o4.InCamp && o5.InCamp && Math.Abs(o4.CampAsOf - 112000) < 0.1
                  && same.Contains("He already holds this very siege order: it goes on with its numbers as they stand") && !same.Contains("takes these numbers") && same.Contains("if its bar had lifted that siege")
                  && changed.Contains("it takes these numbers, partners and next order, and starts again if its bar had lifted that siege"),
                  "siege door: the same siege ordered again, word for word or changed, goes to the run he has, which starts it again if its bar had lifted it, he stays in his camp, and the answer says which numbers count (" + same + " | " + changed + ")");
            // another order, word for word, is still kept as it is
            MobileParty fin = Camped("p_fin", gwigar);
            Give(fin, "hold", null, out _, out AgentChannel.AgentOrder h1);
            string held = Give(fin, "hold", null, out _, out AgentChannel.AgentOrder h2);
            check(h2.ToolRun == h1.ToolRun && held.Contains("already holds this very order"), "siege door: any other order given again word for word is kept as it is (" + held + ")");
        }
    }
}
