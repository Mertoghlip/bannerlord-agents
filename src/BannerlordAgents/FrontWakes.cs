using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>A piece of news for a task. Kind: battle, siege, place, host, lord, food, order, decision, limit, quiet.</summary>
    internal sealed class FrontNews
    {
        public double Hours;
        public string Kind, Text, Lord, Place;
        public bool Danger;
    }

    /// <summary>A front in one hour of the game, as far as what wakes its task must know it (contract handed-over, 2).</summary>
    internal sealed class FrontView
    {
        internal sealed class Lord
        {
            public string Id, Name;
            /// <summary>The place he besieges (null: none).</summary>
            public string Besieging;
            public bool InBattle, Leads, Prisoner;
            public int Men;
            /// <summary>His strength with those who fight beside him (his camp, his army), and that of the enemies within a day's march of him.</summary>
            public double Strength, Near, FoodDays = double.PositiveInfinity;
        }

        internal sealed class Place
        {
            public string Id, Name;
            public bool Ours, Besieged, BesiegedByUs;
        }

        internal sealed class Host
        {
            public string Place;
            public List<string> Lords = new List<string>();
            public int Men;
            public double Strength;
        }

        public double Hours;
        public List<Lord> Lords = new List<Lord>();
        public List<Place> Places = new List<Place>();
        public List<Host> Hosts = new List<Host>();
    }

    /// <summary>What wakes a task I handed over (unit front-wakes).</summary>
    internal static class FrontWakes
    {
        public static List<FrontNews> Of(FrontView now, FrontView before, IEnumerable<Trigger> triggers, FrontCard card) => throw new NotImplementedException();
    }
}
