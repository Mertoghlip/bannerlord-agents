using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using BannerlordAgents;
using BannerlordAgents.Tools;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Dec 24 (the entries recruit.ends and recruit.max-days): the recruit order's longest time, which ends on the game's side (RecruitTour.Step). The rule on plain numbers,
        /// and the tour's own step on a bare party of the game's, in a domain that finds the installed game's DLLs, as SiegeDoorTests does.
        /// </summary>
        private static void RecruitDaysTests()
        {
            Check(!OrderRules.RecruitDaysUp(1000, 1239, 10) && OrderRules.RecruitDaysUp(1000, 1240, 10) && !OrderRules.RecruitDaysUp(1000, 9000, 0),
                  "recruit.max-days: a recruit order of 10 days is up after 240 hours, not after 239, and a tour with no longest time never is");
            AppDomain own = AppDomain.CreateDomain("a recruit order's longest time", null, AppDomain.CurrentDomain.SetupInformation);
            try
            {
                var bench = (RecruitDaysBench)own.CreateInstanceAndUnwrap(typeof(RecruitDaysBench).Assembly.FullName, typeof(RecruitDaysBench).FullName);
                string line = bench.Run();
                Check(line[0] == '+', line.Substring(1));
            }
            finally { AppDomain.Unload(own); }
        }
    }

    internal sealed class RecruitDaysBench : MarshalByRefObject
    {
        public string Run()
        {
            InstalledGame.Find();
            try { return Step(); }
            catch (Exception e) { return "-recruit.max-days: the tour's step could not be tried on the game's own types: " + e.ToString().Replace("\r\n", " | "); }
        }

        private static void Put(object o, string name, object value)
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, all) ?? t.GetField("<" + name + ">k__BackingField", all);
                if (f == null) continue;
                f.SetValue(o, value);
                return;
            }
            throw new MissingFieldException(o.GetType().Name, name);
        }

        private static string Step()
        {
            var p = (MobileParty)FormatterServices.GetUninitializedObject(typeof(MobileParty));
            var party = (PartyBase)FormatterServices.GetUninitializedObject(typeof(PartyBase));
            var men = (TroopRoster)FormatterServices.GetUninitializedObject(typeof(TroopRoster));
            Put(men, "_totalRegulars", 63);
            Put(party, "MemberRoster", men);
            Put(party, "_cachedPartyMemberSizeLimit", 100);
            Put(party, "_partyMemberSizeLastCheckVersion", men.VersionNo);
            Put(p, "Party", party);
            var o = new Orders.HandOrder { Id = 1, ToolId = 5100, Tool = "recruit", Verb = "tour", Party = p, Since = 1000 };
            foreach (SettingDef s in Library.Get("recruit").Settings.Values) o.Settings[s.Name] = s.Default;   // as the order door fills them in
            string why = RecruitTour.Step(o, 1240, out string key, out bool moved);
            return (key == "days up" && !moved && why.Contains("10 days") && why.Contains("63%") ? "+" : "-") + "recruit.max-days: after 10 days the tour ends and says so, with the ranks he reached (" + key + ": " + why + ")";
        }
    }
}
