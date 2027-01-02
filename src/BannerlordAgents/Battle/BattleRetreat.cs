using System;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// Which battles the enemy's agent may retreat from, and what running and losing bring there (ontology area battle-retreat). What it is offered, what is refused and what it is told
    /// all follow from Not(kind, side, siege). Since Jan 2, 2027, no battle allows one (battle-retreat.every-battle): nothing in the game sets open any more. What is
    /// built for a retreat in the open lies still behind it (battle-retreat.lies-still), and only the checks wake it. No game types.
    /// </summary>
    internal static class BattleRetreat
    {
        internal const string InTheOpen = "this battle is fought to the end: there is no \"retreat\" here";
        internal const string InAStorm = "a storm of a castle or town is fought to the end: there is no \"retreat\" here";
        internal const string WithAGarrison = "the men of a besieged place fight on your side, and it falls when your side loses: there is no \"retreat\" here";

        /// <summary>
        /// Null: it may retreat, and that saves its army on the map. Else why it can't, in words for it. kind, side and siege as BattleAbout has them; what isn't known means no retreat.
        /// open: for the checks alone, a retreat in the open is allowed.
        /// </summary>
        internal static string Not(string kind, string side, bool siege, bool open = false)
        {
            bool attacker = BattleText.Same(side, "attacker");
            if (siege) return attacker ? InAStorm : BattleGarrison.NoRetreat;   // battle-siege.to-the-death
            if (!attacker || !open) return InTheOpen;
            if (BattleText.Same(kind, BattleKinds.Sally)) return WithAGarrison;
            return BattleText.Same(kind, BattleKinds.Field) || BattleText.Same(kind, BattleKinds.Village) || BattleText.Same(kind, BattleKinds.Camp) ? null : InTheOpen;
        }

        // the same for one order; why: what Not(kind, side, siege) gave
        /// <summary>Why this order can't be given; null when it can.</summary>
        internal static string Not(BattleOrder o, string why) => why != null && BattleText.Same(o?.Do, "retreat") ? why : null;

        /// <summary>The same for a written order: one of its steps gives it.</summary>
        internal static string Not(BattleWritten w, string why)
        {
            if (why == null) return null;
            var l = BattleWritten.Giving(w, "retreat");
            return l.Count == 0 ? null : "its step \"" + l[0].Key + "\" gives \"retreat\", and " + why;
        }

        /// <summary>Takes a retreat that was to follow out of the chain of next orders, with whatever would come after it. True: there was one.</summary>
        internal static bool Cut(BattleOrder o, string why)
        {
            for (; o?.Then != null; o = o.Then)
                if (Not(o.Then, why) != null) { o.Then = null; return true; }
            return false;
        }

        /// <summary>What running and losing bring on the map, in whole sentences for the agent: facts and the rule, no advice. kind, side and siege as BattleAbout has them.</summary>
        /// <remarks>open: as for Not. attack: something is asked of an attacker, and he is told so first.</remarks>
        internal static string Means(string kind, string side, bool siege, bool open = false, bool attack = true)
        {
            bool may = Not(kind, side, siege, open) == null;
            return (attack && BattleAttack.Attacker(kind, side, siege) ? BattleAttack.You + (may ? " You attack and try to take the field, or you retreat. " : " You attack and try to take the field. ") : "") + Brings(kind, side, siege, may);
        }

        /// <summary>What a lost storm brings the stormers (battle-retreat.storm-lost).</summary>
        internal const string StormLost = "When it is lost, the fallen and those who panicked and ran are gone, the wounded are taken prisoner, and your lords are caught or get away without a party; the siege is over. Only when men of yours never came in does it go on, with them, the wounded and your lords.";

        /// <summary>What a lost battle in the open brings (battle-retreat.army-gone, lords-away). Its realm's agent reads the same words.</summary>
        internal const string OpenLost = "When you lose it, your whole army is gone from the map: the men who fell, those who ran and those who never came in. Of your lords the wounded are caught, of the others about one in four; whoever gets away has no party any more.";

        private static string Brings(string kind, string side, bool siege, bool may)
        {
            bool attacker = BattleText.Same(side, "attacker"), sally = BattleText.Same(kind, BattleKinds.Sally), camp = BattleText.Same(kind, BattleKinds.Camp);
            if (siege)
                return attacker
                    ? "This battle is fought to the end: a storm has no \"retreat\", and the game's own AI gives it up neither. " + StormLost
                    : "This battle is fought to the end: a garrison has no \"retreat\". When you lose it the place falls, and nobody of its garrison is left to your side, also not those who ran.";
            if (may)
                return "Take the field, and it is yours: the beaten army is gone from the map, and its lords are caught or without a party. "
                    + "Here you may retreat. When your whole army has retreated, the battle is lost and the field is the other side's, with what you came for. Left to you on the map are the men who ran on a \"retreat\" and those who never came in, with their lords. "
                    + "Gone are the fallen, those who were knocked down, for they become prisoners, those who panic and run, about half of your food and goods, some gold and much of your men's courage, and the prisoners you had. A lord who was knocked down stays with his party while it has a healthy man left. "
                    + "When you lose without a retreat, your whole army is gone from the map: the men who fell, those who ran and those who never came in."
                    + (camp ? " If the siege there is yours, it is over either way." : "");
            return "This battle is fought to the end: there is no \"retreat\" here. " + OpenLost
                + (sally && attacker ? " Men of a besieged castle or town fight on your side, and it falls with this battle." : !attacker && (sally || camp) ? " Your siege is over then." : camp ? " If the siege there is yours, it is over then." : "");
        }
    }

    /// <summary>The kinds of battle as the agent is told them (BattleAbout.Kind).</summary>
    internal static class BattleKinds
    {
        internal const string Storm = "storm of a castle or town", Ambush = "ambush from inside a besieged place", Sally = "sally from a besieged place", Camp = "battle at a siege camp", Village = "battle at a village", Field = "field battle";
    }

    /// <summary>
    /// The retreat of the agent's whole army, from the order that makes it a full one to its end (battle-retreat.full, led-off): whether it stands, and how many got off the field. Nothing
    /// here throws, and no game types.
    /// </summary>
    internal sealed class BattleFullRetreat
    {
        private double _since, _declared;
        private int _toCome = -1;
        private bool _won, _ended;

        internal bool Stands { get; private set; }
        /// <summary>The battle was declared decided while it stood: from then on nothing calls it off.</summary>
        internal bool Declared { get; private set; }
        /// <summary>Since when it stands (s).</summary>
        internal double Since => _since;
        /// <summary>Men of its formations who left the field, and who fell, since then.</summary>
        internal int Off { get; private set; }
        internal int Fell { get; private set; }
        /// <summary>Men of its side still to come at the last look; -1: not known.</summary>
        internal int ToCome => _toCome;

        /// <summary>At each look. withMen: the agent's formations that have men; onRetreat: how many of these are on a retreat by its order. Gives Stands.</summary>
        internal bool Look(int withMen, int onRetreat, double t, int toCome)
        {
            bool full = !_ended && (Declared || (withMen > 0 ? onRetreat >= withMen : Stands));
            if (full && !Stands) { _since = t; Off = Fell = 0; }
            Stands = full;
            _toCome = toCome;
            return full;
        }

        /// <summary>A man of its formations is no longer on the field.</summary>
        internal void Gone(bool fell)
        {
            if (!Stands) return;
            if (fell) Fell++; else Off++;
        }

        /// <summary>The battle is declared decided. won: for the army that runs, which can only be when mine broke at the same time.</summary>
        internal void Declare(double t, bool won = false)
        {
            if (!Stands || Declared) return;
            Declared = true;
            _declared = t;
            _won = won;
        }

        /// <summary>The army was handed back out of it, by my key or because I changed sides: it is over for good, and nothing more is told of it.</summary>
        internal void End()
        {
            Stands = Declared = false;
            _ended = true;
        }

        /// <summary>For the look back, null when none stands. left: its men still on the field.</summary>
        internal string Told(int left) => !Stands ? null
            : "Your whole army was on a retreat from " + BattleText.N(_since) + " s on. "
              + (Declared ? "The battle was declared " + (_won ? "won" : "lost") + " at " + BattleText.N(_declared) + " s; your men ran on, and nobody came in any more. " : "The battle was left before it was decided. ")
              + Off + " of them got off the field, " + Fell + " fell on the way and " + left + " were still on it at the end."
              + (_toCome > 0 ? " " + _toCome + " never came in." : "");
    }
}
