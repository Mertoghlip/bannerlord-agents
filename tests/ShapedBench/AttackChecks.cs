using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Battle;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Part = ShapedBench.RetreatChecks.Part;

namespace ShapedBench
{
    /// <summary>
    /// As the attacker the enemy's agent attacks or retreats (ontology area battle-attack), in the made-up battle of OrderChecks: what its real formations with their real orders count as, and
    /// what the module's BattleAgent makes of an idle attacker. Its three formations of eight men stand 200 m from mine.
    /// </summary>
    internal static class AttackChecks
    {
        internal static void All()
        {
            MadeBattle.Ready();
            try { RetreatInTheOpen(); WhatCounts(); Weighed(); Asked(); HandedOver(); }
            finally { MadeBattle.Over(); }
        }

        /// <summary>The battle with its agent as the attacker in the open.</summary>
        private static Part Attacker(string kind = BattleKinds.Field, bool open = true)
        {
            var p = new Part(false);
            var about = new BattleAbout { Kind = kind, Side = "attacker", OpenRetreat = open, TheirMen = 4000, Attack = new BattleAttackNumbers() };
            p.B.Hands.About = about;
            p.B.Hands.Answered = a => p.Call("Weigh", a);
            MadeBattle.Set(p.Agent, "_about", about);
            MadeBattle.Set(p.Agent, "_idle", new BattleIdle(180));
            MadeBattle.Set(p.Agent, "_asking", new BattleAsking(true, 180, 2));
            MadeBattle.Set(p.Agent, "_desk", new BattleDesk(20, 120, 60, 0.25));
            MadeBattle.Set(p.Agent, "_ground", p.B.Ground);
            MadeBattle.Set(p.Agent, "_questionWake", -1);
            typeof(BattleAgent).GetField("_stage", All_).SetValue(p.Agent, System.Enum.Parse(typeof(BattleAgent).GetNestedType("Stage", All_), "Fight"));
            return p;
        }
        private const System.Reflection.BindingFlags All_ = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        private static object Get(Part p, string field) => typeof(BattleAgent).GetField(field, All_).GetValue(p.Agent);

        private static void RetreatInTheOpen()
        {
            Part p = Attacker();
            List<string> told = p.Run(0, 1, 2);
            p.Frame();
            Check.That("the attacker in the open may retreat, with its whole army too", told.All(t => t.EndsWith(": given")) && p.Retreat.Stands && !p.Comes, string.Join(" / ", told) + "; " + p.State);
            p = Attacker(BattleKinds.Sally);
            told = p.Run(0);
            Check.That("but not beside a garrison, and it is told why", !p.Runs(0) && told.Single().EndsWith("not given, " + BattleRetreat.WithAGarrison), string.Join(" / ", told));
            p = Attacker(BattleKinds.Field, false);
            told = p.Run(0);
            Check.That("nor where the switch is off", !p.Runs(0) && told.Single().EndsWith("not given, " + BattleRetreat.InTheOpen), string.Join(" / ", told));
        }

        private static string Told(List<BattleActing> l) => string.Join(", ", l.Select(f => f.Men + (f.Attacks ? " attack" : "") + (f.Marches ? " march" : "") + (f.Retreats ? " retreat" : "")));
        /// <summary>[ahead, beside] of a point of the map in the agent's own measure.</summary>
        private static string At(Part p, float x, float y) { double[] a = p.B.Field.FromMap(new Vec2(x, y)); return "[" + a[0].ToString("0", System.Globalization.CultureInfo.InvariantCulture) + ", " + a[1].ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "]"; }

        private static void WhatCounts()
        {
            Part p = Attacker();
            List<BattleActing> l = p.B.Hands.Acting(p.B.Now(), false);
            Check.That("holding their ground they do nothing of it", l.Count == 3 && l.All(f => f.Men == 8 && !f.Attacks && !f.Marches && !f.Retreats), Told(l));
            p.B.Say(p.Go(0, "\"do\": \"charge\""), p.Go(1, "\"do\": \"go\", \"at\": " + At(p, 0, 170)), p.Go(2, "\"do\": \"go\", \"at\": " + At(p, 40, 260)));
            l = p.B.Hands.Acting(p.B.Now(), false);
            Check.That("a charge attacks, thirty metres nearer march, sixty metres back are nothing", l[0].Attacks && !l[0].Marches && l[1].Marches && !l[1].Attacks && !l[2].Attacks && !l[2].Marches, Told(l));
            p.B.Say(p.Go(0, "\"do\": \"go\", \"at\": " + At(p, -40, 190)), p.Go(1, "\"do\": \"advance\""), p.Go(2, "\"do\": \"fall back\""));
            l = p.B.Hands.Acting(p.B.Now(), false);
            Check.That("ten metres nearer are no march, an advance is an attack, falling back is none", !l[0].Marches && l[1].Attacks && !l[2].Attacks, Told(l));
            // mine walk up to its infantry
            foreach (int s in new[] { 0, 1, 2, 3, 4, 5, 6, 7 }) p.B.Shift(p.B.Mission.PlayerTeam.GetFormation((TaleWorlds.Core.FormationClass)s), 0, 192);
            p.B.Frame(5f);
            p.B.Say(p.Go(0, "\"do\": \"stop\""), p.Go(1, "\"do\": \"fall back\""));
            List<BattleActing> field = p.B.Hands.Acting(p.B.Now(), false), answer = p.B.Hands.Acting(p.B.Now(), true);
            Check.That("in contact it fights, whatever its order; but an answer that leads it away is no attack", field[0].Attacks && field[1].Attacks && answer[0].Attacks && !answer[1].Attacks, Told(field) + " / " + Told(answer) + "; " + string.Join(", ", p.B.Now().Own.Select(f => f.Name + " " + f.Gap)));
        }

        private static void Weighed()
        {
            Part p = Attacker();
            BattleActs Of(string answer) => BattleAttack.Of(p.B.Hands.Would(BattleAnswers.Read(answer), p.B.Now, p.B.Ground));
            string One(params string[] orders) => "{\"orders\": [" + string.Join(", ", orders) + "]}";
            Check.That("an answer is weighed before it is carried out", Of(One(p.Go(0, "\"do\": \"charge\""))) == BattleActs.Attacks && Of(One(p.Go(0, "\"do\": \"stop\""))) == BattleActs.Neither && Of("{}") == BattleActs.Neither
                && Of(One(p.Go(0, "\"do\": \"retreat\""), p.Go(1, "\"do\": \"retreat\""), p.Go(2, "\"do\": \"retreat\""))) == BattleActs.Retreats && Of(One(p.Go(0, "\"do\": \"retreat\""))) == BattleActs.Neither && Of(One("{\"formation\": \"nobody\", \"do\": \"charge\"}")) == BattleActs.Neither
                && !p.Runs(0) && !p.Runs(1), p.State);
        }

        /// <summary>A look of the agent's at the battle's time t: what goes out as a cause with it.</summary>
        private static List<string> Look(Part p, double t) { var l = new List<string>(); p.Call("Question", t, p.B.Now(), l); return l; }
        /// <summary>The wake with the cause has gone out, and this is the answer to it.</summary>
        private static List<string> Answer(Part p, string answer)
        {
            MadeBattle.Set(p.Agent, "_question", null);
            MadeBattle.Set(p.Agent, "_questionWake", 7);
            BattleAnswer a = BattleAnswers.Read(answer);
            a.Wake = 7;
            p.B.Hands.Take(a, p.B.Now, p.B.Ground);
            p.B.Frame(0.1f);
            return p.B.Hands.TakeTold();
        }

        private static void Asked()
        {
            Part p = Attacker();
            var none = Look(p, 100).Concat(Look(p, 200)).Concat(Look(p, 279)).ToList();
            List<string> first = Look(p, 281);
            Check.That("standing for three minutes it is asked", none.Count == 0 && first.Count == 1 && first[0].StartsWith("you are the attacker, and for 181 s there was no attack"), string.Join(" / ", none.Concat(first)));
            List<string> told = Answer(p, "{\"waits\": {\"for\": \"the new men\", \"seconds\": 90}}");
            double due = p.B.Mission.CurrentTime + 90;
            Check.That("it may wait, and is asked when that is over", told.Count == 0 && Look(p, due - 1).Count == 0 && Look(p, due + 1).SingleOrDefault()?.StartsWith("your wait is over (\"the new men\")") == true, string.Join(" / ", told));
            Answer(p, "{\"orders\": [" + p.Go(0, "\"do\": \"charge\"") + ", " + p.Go(1, "\"do\": \"charge\"") + "]}");
            Check.That("an attack closes it, and the clock begins anew", Look(p, due + 2).Count == 0 && Look(p, due + 400).Count == 0 && ((BattleIdle)Get(p, "_idle")).For == 0, ((BattleIdle)Get(p, "_idle")).For + "");
        }

        private static void HandedOver()
        {
            Part p = Attacker();
            Look(p, 100); Look(p, 281);
            List<string> told = Answer(p, "{\"note\": \"I stand\"}");
            double t = p.B.Mission.CurrentTime;
            Check.That("neither of the two: it is told so and asked once more", told.Count == 1 && told[0].StartsWith("you are the attacker, and this was neither") && Look(p, t + 59).Count == 0 && Look(p, t + 61).SingleOrDefault()?.StartsWith("still no attack") == true, string.Join(" / ", told));
            Answer(p, "{\"orders\": [" + p.Go(0, "\"do\": \"stop\"") + "]}");
            Check.That("a second time: the army is to be handed over in the next frame", (bool)Get(p, "_failedToAttack") && (bool)Get(p, "_stoodIdle"), "");
            p.Lead.Back("it neither attacked nor retreated", false);
            bool Leads(string a) => (bool)typeof(BattleAgent).GetMethod("LeadsAgain", All_).Invoke(p.Agent, new object[] { BattleAnswers.Read(a) });
            foreach (int s in new[] { 0, 1, 2, 3, 4, 5, 6, 7 }) p.B.Shift(p.B.Mission.PlayerTeam.GetFormation((TaleWorlds.Core.FormationClass)s), 0, 192);
            p.B.Frame(5f);
            Check.That("a mere note doesn't make it lead again, though its men are in contact", !Leads("{\"note\": \"on we go\"}") && p.B.Hands.Acting(p.B.Now(), false).Any(f => f.Attacks), "");
            foreach (int s in new[] { 0, 1, 2, 3, 4, 5, 6, 7 }) p.B.Shift(p.B.Mission.PlayerTeam.GetFormation((TaleWorlds.Core.FormationClass)s), 0, -192);
            p.B.Frame(5f);
            bool still = Leads("{\"orders\": [" + p.Go(0, "\"do\": \"stop\"") + "]}");
            string why = p.B.Hands.TakeTold().LastOrDefault();
            Check.That("then only an attack or a retreat makes it lead again", !still && why?.EndsWith("this one did neither, and nothing of it was carried out") == true && Look(p, t + 400).Count == 0 && Leads("{\"orders\": [" + p.Go(0, "\"do\": \"charge\"") + "]}") && !(bool)Get(p, "_stoodIdle"), why);
            MadeBattle.Set(p.Agent, "_stoodIdle", true);
            MadeBattle.Set(p.Agent, "_opt", new BattleOptions());
            p.B.Hands.TakeTold();
            bool Heeded(string a) => (bool)typeof(BattleAgent).GetMethod("Heeded", All_).Invoke(p.Agent, new object[] { BattleAnswers.Read(a) });
            string place = "\"place\": [{\"formation\": \"" + p.B.Name(1) + "\", \"at\": [30, 0]}]";
            bool alone = Heeded("{" + place + "}");
            told = p.B.Hands.TakeTold();
            Check.That("a place alone is no attack, and nobody reads that it marches there", !alone && (bool)Get(p, "_stoodIdle") && told.Count == 2 && told[0].EndsWith("nothing of it was carried out") && told[1].EndsWith(": not set down at [30, 0], nothing of that answer was carried out"), string.Join(" / ", told));
            bool both = Heeded("{" + place + ", \"orders\": [" + p.Go(0, "\"do\": \"charge\"") + "]}");
            told = p.B.Hands.TakeTold();
            Check.That("beside an attack it marches there, and that is told", both && !(bool)Get(p, "_stoodIdle") && told.Count == 1 && told[0].EndsWith("; it marches there instead"), string.Join(" / ", told));
        }
    }
}
