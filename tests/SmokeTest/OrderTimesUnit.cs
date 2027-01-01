using System.Diagnostics;
using System.Linq;
using System.Threading;
using BannerlordAgents.Tools;
using Newtonsoft.Json.Linq;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>How long the orders of an hour took, by kind and by part (reports.orders-timed): the sums, and that measuring decides nothing.</summary>
        private static void OrderTimesTests()
        {
            long ms = Stopwatch.Frequency / 1000;
            OrderTimes.Begin(0);
            Check(OrderTimes.Take(0) == null, "reports.orders-timed: an hour without orders says nothing");
            OrderTimes.Begin(5 * ms);
            Check(OrderTimes.Lap(OrderTimes.Help, true) && !OrderTimes.Lap(OrderTimes.Help, false), "reports.orders-timed: what a step found is given back as it was");
            OrderTimes.Mark();
            Thread.Sleep(30);
            OrderTimes.Lap(OrderTimes.Shelter);
            OrderTimes.Order("engage", 40 * ms);
            OrderTimes.Order("defend", 50 * ms);
            OrderTimes.Order("engage", 20 * ms);
            JObject o = JObject.FromObject(OrderTimes.Take(12 * ms));
            double Part(string name) => (double?)o["parts"]?[name] ?? -1;
            Check(o["kinds"] is JObject kinds && kinds.Properties().Select(p => p.Name).SequenceEqual(new[] { "engage", "defend" }) && (int)kinds["engage"]["orders"] == 2 && (double)kinds["engage"]["ms"] == 60 && (double)kinds["defend"]["ms"] == 50,
                  "reports.orders-timed: each kind with its orders and their time, the slowest first: " + o["kinds"]);
            Check((double)o["all_ms"] == 110 && (double)o["shared_ms"] == 7 && Part(OrderTimes.Shelter) >= 25 && Part(OrderTimes.Shelter) < 110 && System.Math.Abs(Part(OrderTimes.Rest) - (110 - Part(OrderTimes.Shelter) - Part(OrderTimes.Help))) < 0.1,
                  "reports.orders-timed: the parts and the rest make up the whole: " + o);
            OrderTimes.Begin(0);
            Check(OrderTimes.Take(0) == null, "reports.orders-timed: the next hour begins at nothing");
        }
    }
}
