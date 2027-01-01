using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// A fault of any kind in one message ends no realm's war room (Jan 1, 2027, memory.goes-on): until then only errors of files and of reading an answer were caught. Part of the refused-file
        /// checks, whose stand-in realm it uses. No real call.
        /// </summary>
        private static void FaultsGoOn(string root)
        {
            var kinds = new (string name, Func<Exception> make)[]
            {
                ("ArgumentException", () => new ArgumentException("An item with the same key has already been added. Key: review_in")),
                ("KeyNotFoundException", () => new KeyNotFoundException("no such key")), ("NullReferenceException", () => new NullReferenceException()), ("FormatException", () => new FormatException("no number"))
            };
            foreach (bool continuous in new[] { true, false })
                foreach ((string name, Func<Exception> make) in kinds)
                {
                    string what = "goes on: " + (continuous ? "the realm's war room" : "one that keeps no conversation") + ", " + name + ": ";
                    var b = new RefusedRealm(root, "goes-on-" + (continuous ? "c-" : "o-") + name, continuous);
                    b.C.Council = continuous;   // the older one's council sits on its own, beside the pokes counted here
                    using var stop = new CancellationTokenSource();
                    b.Meanwhile = p => { if (b.Now == 2) throw make(); };
                    Task run = Task.Run(() => continuous ? b.Room.RunContinuous(stop.Token) : b.Room.Run(stop.Token));
                    bool first = Next(b, 1, run), second = Next(b, 2, run), third = Next(b, 3, run);
                    string log = LogOf(b.Logs), last = b.Prompts.LastOrDefault() ?? "";
                    Check(first && second && third && !run.IsCompleted && JsonOf(b.Orders("poke-2.json")) == null && JsonOf(b.Orders("poke-3.json")) != null, what + "the message counts as not answered and the next one is (" + Ended(run) + ")");
                    Check(log.Contains("#2: it could not be answered (" + name), what + "the log says what went wrong and of what kind");
                    if (continuous) Check(last.Contains("(wake #2) never brought an answer to the game"), what + "the agent is told with its next message");
                    StopRoom(stop, run);
                }

            // a fault that comes back at every message isn't paid for again and again (memory.rests)
            {
                var b = new RefusedRealm(root, "goes-on-again");
                using var stop = new CancellationTokenSource();
                bool broken = true;
                b.Meanwhile = p => { if (b.Now > 1 && broken) throw new ArgumentException("again"); };
                Task run = Task.Run(() => b.Room.RunContinuous(stop.Token));
                for (int n = 1; n <= 4; n++) Next(b, n, run);
                int before = b.Prompts.Count;
                b.Poke(5, 1005);
                Thread.Sleep(800);
                int paid = b.Prompts.Count - before;
                broken = false;
                SetField(b.Room, "_askAgainAt", DateTime.MinValue);   // the rest is over
                bool answered = Until(() => JsonOf(b.Orders("poke-5.json")) != null, run);
                Check(paid == 0 && LogOf(b.Logs).Contains("NOT ASKING: 3 answers in a row were paid for") && answered, "goes on: after three such faults in a row the agent rests, and the newest message is answered after it (" + paid + " calls in the rest; " + Ended(run) + ")");
                StopRoom(stop, run);
            }

            // the same part twice in an answer: asked for once more, never guessed (memory.part-twice)
            foreach (bool mended in new[] { true, false })
            {
                string what = "goes on: an answer with the same part twice, " + (mended ? "then a sound one: " : "twice running: ");
                var b = new RefusedRealm(root, "goes-on-twice-" + (mended ? "mended" : "again"));
                const string twice = "{\"poke\": 2, \"review_in\": 12, \"review_in\": 24, \"orders\": [{\"lord\": \"lord_lek\", \"do\": \"hold\"}]}";
                b.Reply = p => b.Now != 2 || mended && p.Contains("could not be read") ? null : twice;
                using var stop = new CancellationTokenSource();
                Task run = Task.Run(() => b.Room.RunContinuous(stop.Token));
                Next(b, 1, run);
                int before = b.Prompts.Count;
                Next(b, 2, run);
                int calls = b.Prompts.Count - before;
                string asked = b.Prompts.LastOrDefault() ?? "";
                Next(b, 3, run);
                Check(calls == 2 && asked.Contains("Your answer to wake #2 could not be read") && asked.Contains("the same name twice"), what + "it is asked for once more and told why (" + calls + " calls)");
                Check((JsonOf(b.Orders("poke-2.json")) is JsonObject) == mended && JsonOf(b.Orders("poke-3.json")) != null && !run.IsCompleted, what + (mended ? "the second answer is taken" : "nothing of it reaches the game") + ", and the next message is answered (" + Ended(run) + ")");
                StopRoom(stop, run);
            }
        }

        private static bool Next(RefusedRealm b, int n, Task run)
        {
            b.Poke(n, 1000 + n);
            return b.Answered(n, run);
        }
    }
}
