using System;
using System.Collections.Generic;
using System.IO;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// Whom the battle tools serve. The tools themselves speak only of "own" and "theirs"; which army that is, what of the other one may be seen, and where the files lie stands
    /// here and nowhere else (contract battle-lieutenant). Two seats: the agent of the army I fight, and my lieutenant on my own side.
    /// </summary>
    internal sealed class BattleSeat
    {
        private readonly Mission _mission;
        /// <summary>The places a team has for formations: eight ordinary ones, the general's own, and his bodyguards'.</summary>
        internal const int Slots = 10;
        private static readonly int[] Ordinary = { 0, 1, 2, 3, 4, 5, 6, 7 }, WithGuards = { 0, 1, 2, 3, 4, 5, 6, 7, 9 };

        /// <summary>The places that are looked at on its own side: of the enemy's army the ordinary ones, of mine my bodyguards' too.</summary>
        internal int[] Places => Mine ? WithGuards : Ordinary;
        internal bool Has(int slot) => slot >= 0 && (slot < 8 || (Mine && slot == 9));

        /// <summary>My own side: its men are mine, and only what my words give away may be ordered.</summary>
        internal readonly bool Mine;
        internal readonly Team Own;
        internal readonly List<Team> Theirs = new List<Team>();
        /// <summary>Others who fight on the same side and can't be ordered. Only on my side: the enemy's agent has none.</summary>
        internal readonly List<Team> Allies = new List<Team>();
        /// <summary>Who it is, for the log.</summary>
        internal string Who => Mine ? "my lieutenant in this battle" : "the battle agent";

        private BattleSeat(Mission mission, bool mine)
        {
            _mission = mission;
            Mine = mine;
            Own = mine ? mission.PlayerTeam : mission.PlayerEnemyTeam;
            if (mine)
            {
                if (mission.PlayerAllyTeam != null) Allies.Add(mission.PlayerAllyTeam);
                if (Own != null) foreach (Team t in mission.Teams) if (t != null && t.IsValid && t.IsEnemyOf(Own)) Theirs.Add(t);
                return;
            }
            if (mission.PlayerTeam != null) Theirs.Add(mission.PlayerTeam);
            if (mission.PlayerAllyTeam != null) Theirs.Add(mission.PlayerAllyTeam);
        }

        internal static BattleSeat Enemy(Mission mission) => new BattleSeat(mission, false);
        internal static BattleSeat My(Mission mission) => new BattleSeat(mission, true);

        /// <summary>The army is still the one it was: another mod can switch my side in a battle.</summary>
        internal bool Stands => Own == (Mine ? _mission.PlayerTeam : _mission.PlayerEnemyTeam);

        /// <summary>The one who leads this army on the field: on my side myself, whoever the game calls the general.</summary>
        internal Agent General => Mine ? _mission.MainAgent : Own.GeneralAgent;

        /// <summary>
        /// A formation of the other side that may be seen. The enemy's agent doesn't see one in which I stand alone, nor my guards, who follow me wherever another mod puts them: both
        /// would tell where I am. I see all of theirs, for the game shows me a marker over each - but not while it hides them from me.
        /// </summary>
        internal bool Sees(Formation f) => Mine ? f.CountOfUnits > 0 && !Hidden : !Guards(f) && Several(f);

        /// <summary>
        /// While I place my men as the attacker, the game hides the defenders from me (DeploymentMissionController). Until the fight begins nothing of them is told or drawn on my side.
        /// </summary>
        internal bool Hidden => Mine && Own != null && Own.Side == BattleSideEnum.Attacker && Placed(_mission);
        /// <summary>Men are still being placed. Where nobody is placed at all the game never says that it is over.</summary>
        internal static bool Placed(Mission mission) => !mission.IsDeploymentFinished && mission.GetMissionBehavior<DeploymentMissionController>() != null;
        private bool Several(Formation f) => f.CountOfUnits > 1 || (f.CountOfUnits == 1 && !f.HasUnitsWithCondition(a => a == _mission.MainAgent));

        /// <summary>My bodyguards, whichever place another mod gives them: they are led by the behaviour that protects somebody. On my own side also by their place, which holds before that behaviour begins.</summary>
        internal bool Guards(Formation f)
        {
            bool protects = f.AI?.ActiveBehavior?.GetType().Name == "BehaviorProtectVIPAgent";
            if (!Mine) return protects;
            if (protects || f.Index == 9 || f == Own.BodyGuardFormation) _guards.Add(f);
            return _guards.Contains(f);
        }

        /// <summary>On my own side a formation that was my guards' once stays that to the end: what shows them as guards ends when I fall. An empty place is nobody's.</summary>
        private readonly HashSet<Formation> _guards = new HashSet<Formation>();
        internal void Empty(Formation f) => _guards.Remove(f);

        /// <summary>I give orders to this formation of my team: as the army's leader to all, in another lord's army only to those that are mine.</summary>
        /// <summary>me: every body I have had in this battle, for a mod lets me go on in another soldier's when I fall.</summary>
        internal bool Commands(Formation f, ICollection<Agent> me) => Mine && (Own.IsPlayerGeneral || (f.PlayerOwner != null && me.Contains(f.PlayerOwner)));

        // ---------------------------------------------------------------- outside the battle's field

        internal BattleSideEnum Side(MapEvent e) => SideOf(e, Mine);
        internal static BattleSideEnum SideOf(MapEvent e, bool mine) => mine ? e.PlayerSide : e.PlayerSide == BattleSideEnum.Attacker ? BattleSideEnum.Defender : BattleSideEnum.Attacker;

        /// <summary>Where the files between the game and this one's battle room lie. Neither ever looks into the other's.</summary>
        internal static string FolderOf(bool mine) => mine ? Paths.Ensure(Path.Combine(BattleOptions.Folder, "lieutenant")) : BattleOptions.Folder;
        /// <summary>The words its battle room is started with.</summary>
        internal static string StartOf(bool mine) => mine ? "run --for lieutenant" : "run";
    }
}
