using System.Collections.Generic;
using System.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>One party of the army that retreated, as it stands when I leave the field. A dead lord is in none of the numbers.</summary>
    internal sealed class SavedParty
    {
        /// <summary>Its lord's, or the party's own.</summary>
        public string Name;
        /// <summary>Everybody in it who is healthy: who ran on an order, who still does with heart left, who never came in, its lord if he is healthy.</summary>
        public int Fit;
        /// <summary>Ordinary men knocked down in this battle.</summary>
        public int Down;
        /// <summary>Ordinary men who were hurt before it.</summary>
        public int HurtBefore;
        /// <summary>LordDown: he was knocked down in this battle, or hurt before it.</summary>
        public bool HasLord, LordDown;
        /// <summary>He died in it; another hero in the party leads it from now on; his party led the army.</summary>
        public bool LordDead, TakesOver, LedArmy;
    }

    /// <summary>
    /// What is left on the map of an army that retreated from me in the open (ontology/contracts/battle-retreat.md, section 5; battle-retreat.saves, knocked-down, lord-down, lord-dead):
    /// whether such a retreat was made, who stays with his party, who becomes a prisoner, and what is told of it. No game types.
    /// </summary>
    internal static class BattleSaved
    {
        /// <summary>
        /// Null: a retreat was made in the open. Else why not, for the log. why: what BattleRetreat.Not gave; storm: a castle or town was stormed; stood: a full retreat stood when the
        /// battle was declared; declared: it was declared; mine: won for me.
        /// </summary>
        internal static string NotMade(string why, bool storm, bool stood, bool declared, bool mine)
            => storm ? "a storm called off is the game's own" : why != null ? why : !declared ? "I left before it was decided" : !mine ? "the battle wasn't won for me" : !stood ? "no full retreat stood" : null;

        /// <summary>It goes the way of the beaten: nobody healthy is left in it.</summary>
        internal static bool Beaten(SavedParty p) => p.Fit <= 0;

        /// <summary>Its ordinary men who become prisoners: those knocked down; of a beaten party also those who were hurt before.</summary>
        internal static int Prisoners(SavedParty p) => p.Down + (Beaten(p) ? p.HurtBefore : 0);

        /// <summary>Its lord stays with it.</summary>
        internal static bool LordStays(SavedParty p) => p.HasLord && !p.LordDead && !Beaten(p);

        /// <summary>It breaks up, for its lord is dead and nobody there takes over.</summary>
        internal static bool BreaksUp(SavedParty p) => p.LordDead && !p.TakesOver && !Beaten(p);

        /// <summary>How many stay with it on the map, hurt men and its lord included; 0 for a beaten one and for one that breaks up.</summary>
        internal static int Stay(SavedParty p) => Beaten(p) || BreaksUp(p) ? 0 : p.Fit + p.HurtBefore + (p.LordDown && LordStays(p) ? 1 : 0);

        /// <summary>For the look back and the log.</summary>
        internal static string Told(IEnumerable<SavedParty> parties)
        {
            List<SavedParty> all = (parties ?? new SavedParty[0]).Where(p => p != null).ToList(), left = all.Where(p => Stay(p) > 0).ToList();
            var s = new List<string>();
            int men = left.Sum(Stay), caught = all.Sum(Prisoners);
            s.Add(left.Count == 0 ? "Nothing is left of your army on the map."
                : "Your army is left on the map: " + men + (men == 1 ? " man in " : " men in ") + left.Count + (left.Count == 1 ? " party." : " parties."));
            if (caught > 0) s.Add(caught == 1 ? "1 of its men is a prisoner." : caught + " of its men are prisoners.");
            List<string> gone = Names(all.Where(Beaten)), broken = Names(all.Where(BreaksUp));
            if (gone.Count > 0) s.Add("Nothing is left of the " + (gone.Count == 1 ? "party" : "parties") + " of " + Joined(gone) + ".");
            if (broken.Count > 0) s.Add(broken.Count == 1 ? "The party of " + broken[0] + " breaks up, for its lord is dead." : "The parties of " + Joined(broken) + " break up, for their lords are dead.");
            foreach (string name in Names(all.Where(p => p.LordDead && p.TakesOver && !Beaten(p)))) s.Add(name + " is dead, and somebody else leads that party now.");
            if (all.Any(p => p.LedArmy && p.LordDead)) s.Add("The army breaks up, for its leader is dead.");
            else if (all.Any(p => p.LedArmy && Beaten(p))) s.Add("The army breaks up, for nothing is left of its leader's party.");
            return string.Join(" ", s);
        }

        private static List<string> Names(IEnumerable<SavedParty> l) => l.Select(p => string.IsNullOrWhiteSpace(p.Name) ? "?" : p.Name.Trim()).ToList();

        /// <summary>"A", "A and B", "A, B and C".</summary>
        private static string Joined(List<string> l) => l.Count < 2 ? string.Concat(l) : string.Join(", ", l.Take(l.Count - 1)) + " and " + l[l.Count - 1];
    }
}
