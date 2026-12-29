using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>What the card, the book and the rules of a task must know of the game; filled by the game (FrontTalk) or by a check (contract handed-over, 1).</summary>
    internal sealed class FrontWorld
    {
        /// <summary>My own hero's id, and the ids of the lords of my clan.</summary>
        public string Player;
        public ISet<string> ClanLords = new HashSet<string>();
        public Func<string, bool> IsLord = _ => true, LeadsNow = _ => true, IsPlace = _ => true, Ours = _ => true;
        public Func<string, double[]> PlaceAt = _ => null, LordAt = _ => null, PartyAt = _ => null;
        public Func<string, string> Name = id => id;
        /// <summary>An enemy host stands within a day's march of that place; how many of the task's lords guard it now; and which place that lord guards.</summary>
        public Func<string, bool> HostNear = _ => false;
        public Func<string, int> Guarding = _ => 0;
        public Func<string, string> GuardOf = _ => null;
    }

    /// <summary>The card of a front or another piece of work I hand to my lieutenant (unit front-card, the lieutenant.task* entries).</summary>
    internal sealed class FrontCard
    {
        public string Name, Goal, EndsWhen;
        public List<string> Hold = new List<string>(), Take = new List<string>(), Places = new List<string>(), Lords = new List<string>();
        public bool ClanLords;
        public double PullBack, ReportDays, Since;
        public int Stay, Given;

        public static FrontCard Read(JObject o, FrontWorld w, out List<string> faults) => throw new NotImplementedException();
        public JObject ToJson() => throw new NotImplementedException();
        public List<string> Words(FrontWorld w) => throw new NotImplementedException();
        public bool Same(FrontCard other) => throw new NotImplementedException();
    }
}
