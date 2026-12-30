using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.Tools
{
    /// <summary>One number a tool lets the agent set: its default and the range it is kept to.</summary>
    internal sealed class SettingDef
    {
        public string Name, About;
        public double Default, Min, Max;
    }

    /// <summary>A rule of a state: when the condition holds, go to another state, maybe calling the agent back.</summary>
    internal sealed class TransitionDef
    {
        public string IfText, Go, Poke;
        /// <summary>What sort of news its poke is, and in one word why (Dec 30, safer orders: "news", "reason"); null for every poke from before, whose sort is read from its words.</summary>
        public string News, Reason;
        public Expr If;
        /// <summary>Its place in its state's list, from 1 (the checker's messages name it: "state recruit, rule 2").</summary>
        public int Number;
        /// <summary>What it remembers: the name, and its value; SetAt holds the key of a table's entry ("visited[stop]"), null for a plain name.</summary>
        public readonly List<KeyValuePair<string, Expr>> Set = new List<KeyValuePair<string, Expr>>();
        public readonly List<Expr> SetAt = new List<Expr>();
        public readonly List<string> SetText = new List<string>();
    }

    /// <summary>The move a state makes when it is entered: a verb and what it acts on.</summary>
    internal sealed class ActionDef
    {
        public string Verb, ArgText;
        public Expr Arg;
        public override string ToString() => Verb + (ArgText != null ? " " + ArgText : "");
    }

    internal sealed class StateDef
    {
        public string Name, About, End;
        /// <summary>For a state that ends the order: the holding of ours where he goes on guard afterwards, when he does (Runner.GoOnGuard; null: the nearest that will do).</summary>
        public Expr GuardAt;
        /// <summary>For a state that ends the order: the army he leads breaks up as it does, and each of its lords goes home too ("breaks_up", Dec 30, orders.goes-home; ours only).</summary>
        public bool BreaksUp;
        public ActionDef Do;
        public readonly List<TransitionDef> When = new List<TransitionDef>();
    }

    /// <summary>
    /// A tool of the behavior language (docs/TOOLS.md): a small state machine a lord follows between the agent's
    /// answers. Each state makes one move when it is entered and has ordered rules to leave it; a rule may call the
    /// agent back (a poke) with a sentence. The agent sets the tool's numbers within their ranges. Tools are JSON, so
    /// the same checker reads ours and, since 0.13 (docs/PLAN-0.13.md Part A), the agents' own. Game-free.
    /// </summary>
    internal sealed class ToolDef
    {
        public string Name, Kind = "tool", About, CallsBack, At, Target, Start;
        /// <summary>The kind of holding each of an order's places must be (0.13): a tool that takes a list of places has one.</summary>
        public string Places;
        /// <summary>
        /// What an order that gives no places gets instead (0.16, the standard defend): "at_and_villages", the order's holding and then its
        /// villages, each next the nearest from the last. "none": places may be left out, and the order's rules see an empty list (Dec 25, harass's post). Null: places must be given.
        /// </summary>
        public string PlacesDefault;
        public bool Lords, Safety = true;
        /// <summary>
        /// "shelter": "own" (Dec 25): the order's own rules say when its lord shelters and where (harass.shelters), so the rule for shelter under any order doesn't act beside them; caution, when it is
        /// lower than the order's shelter_at, is its bar. Ours only.
        /// </summary>
        public bool OwnShelter;
        /// <summary>
        /// Who wrote it (0.13): "ours" for the library that ships with the mod, else the realm whose agent wrote it; its version (1 for
        /// ours; an agent's tool counts up each time it is changed) and the poke or council it was written at.
        /// </summary>
        public string Author = "ours";
        public int Version = 1, WrittenAt = -1;
        /// <summary>
        /// An agent's tool used once, for its answer's orders, and not kept (0.13); its fingerprint as written. Only OwnLibrary sets
        /// them, which the war room's copy of this file does not have, so they start set to their defaults.
        /// </summary>
        public bool OneOff = false;
        public string Hash = null;
        /// <summary>"ours", "v2" for the second version of an agent's own tool, or "one-off".</summary>
        public string VersionText => Author == "ours" ? "ours" : OneOff ? "one-off" : "v" + Version;
        /// <summary>The order words that are not tools (Orders.Plain, the lieutenant's party_ai): no tool of an agent's may take them.</summary>
        /// <summary>What a giver keeps at least when a gift order names no "keep" (0.18.3).</summary>
        public const int GiftKeep = 10000;
        /// <summary>The speed sent grain travels at (grain.speed), and the days of food its giver keeps when an order names none (grain.keep-days); the war room has no GrainGifts.</summary>
        public const double GrainSpeed = 3, GrainKeepDays = 3, GrainKeepMost = 30;

        public static readonly HashSet<string> Reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "free", "release", "adjust", "add", "disband", "boost", "wages", "gift", "grain", "party_ai", "then", "garrison_plan", "garrison_template", "garrison_defaults", "garrison_party", "projects" };
        /// <summary>What each thing the tool takes is, in the writer's words ("takes"), shown in the library beside its kind.</summary>
        public readonly Dictionary<string, string> TakesAbout = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The tool as written (an agent's own, kept whole in the library and the toolbook).</summary>
        public string Json;
        public readonly Dictionary<string, SettingDef> Settings = new Dictionary<string, SettingDef>(StringComparer.OrdinalIgnoreCase);
        public readonly List<KeyValuePair<string, Expr>> Init = new List<KeyValuePair<string, Expr>>();
        public readonly Dictionary<string, StateDef> States = new Dictionary<string, StateDef>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Problems = new List<string>();

        /// <summary>
        /// The limits on an agent's own tool (0.13, docs/PLAN-0.13.md A5); ours are not held to them. Raised in 0.16 from 12 states, 40 rules, 600 characters and 8 settings:
        /// the lieutenant's guard loop reached 12 and 40 at its seventh version and had to merge two of its endings to fit, and its run-A loop wrote out 14 lords by hand.
        /// </summary>
        public const int MaxStates = 20, MaxRules = 80, MaxExpression = 1200, MaxSettings = 12;

        /// <summary>The moves a state can make, and what each acts on: a holding, a party, a spot, a number of hours, or nothing.</summary>
        public static readonly Dictionary<string, string> Verbs = new Dictionary<string, string>
        {
            ["goto"] = "holding", ["enter"] = "holding", ["near"] = "holding", ["patrol"] = "holding", ["defend"] = "holding",
            ["besiege"] = "holding", ["raid"] = "holding", ["recruit"] = "holding", ["tour"] = "holding",
            // 0.13: into a town or castle to sell his loot there (the sell order's sale), and to wait where he stands
            ["sell"] = "holding",
            // 0.13.19: the supply order's errand, buying food at a market on the way when he carries too little, then into the holding
            ["supply"] = "holding",
            ["engage"] = "party", ["follow"] = "party", ["toward"] = "party", ["join"] = "party", ["shadow"] = "party",
            ["post"] = "spot",
            ["wait"] = "number",
            ["leave"] = "none", ["hold"] = "none", ["recruit_here"] = "none"
        };

        /// <summary>The moves in words, as the instructions and the library list them (0.13).</summary>
        public static readonly Dictionary<string, string> VerbWords = new Dictionary<string, string>
        {
            ["goto"] = "goes to a holding: into your or an ally's, close to anyone else's", ["enter"] = "goes into a holding of yours or an ally's and stays there",
            ["near"] = "goes close to a holding and stands outside it", ["patrol"] = "patrols around a holding (within the tool's radius setting, when it has one, and no nearer its gate than its standoff setting, when it has one)",
            ["defend"] = "goes to defend a holding, the game's way", ["besiege"] = "besieges an enemy castle or town", ["raid"] = "raids an enemy village",
            ["recruit"] = "goes to one town, castle or village and takes its volunteers there, by the recruit order's rules (his gold, his standing, his wage cap, his clan's troop lines past 80% of his ranks); it stays there taking new ones as they come until another move; write it \"recruit at X\" or \"recruit X\"",
            ["recruit_here"] = "takes the volunteers where he stands, the same way", ["tour"] = "the recruit order's tour: from a place onward, place by place",
            ["sell"] = "goes into a town or castle of yours or an ally's and sells his loot there (a town buys loot, a castle does not; prisoners are handed over by the game's rule); write it \"sell at X\"",
            ["supply"] = "the supply order's errand: brings food into a castle or town of yours or an ally's, buying it at the nearest market first when he carries too little; write it \"supply at X\"",
            ["engage"] = "attacks a lord, army or band", ["follow"] = "follows a party", ["toward"] = "marches to where a party is, or was last seen",
            ["join"] = "marches to join a lord's army", ["shadow"] = "trails a party at a distance (the tool's keep setting; with an away setting of 1, on the party's side away from the nearest enemy lord or army in view)", ["post"] = "stands at a spot [pX_Y] or a holding's gate, watching",
            ["wait"] = "stays where he is (inside a holding if he is in one) for that many hours; arrived turns true once they have passed; write it \"wait 6\"",
            ["leave"] = "leaves the holding he is in", ["hold"] = "stands where he is"
        };

        /// <summary>What "at", "target" and "places" may be, as the order is checked against the game.</summary>
        public static readonly string[] AtKinds = { "own_fort", "own_holding", "own_town_or_village", "friendly_town_or_village", "friendly_fort", "friendly_holding", "enemy_fort", "enemy_village", "enemy_holding", "any_holding", "spot_or_holding" };
        public static readonly string[] TargetKinds = { "enemy_lord", "own_lord" };

        /// <summary>Built-in names every tool can read ("lords" and "places" only a tool that takes them).</summary>
        public static readonly HashSet<string> BuiltIns = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "me", "strength", "men", "ranks", "wounded", "food_days", "pace", "hours_in_state", "hours_running", "in_army", "leads_army",
            "army_lords", "army_coming", "army_complete", "army_joining", "in_settlement", "besieging", "in_battle", "at", "target", "caution", "danger_radius", "now",
            // 0.13: his money and his loot, the last stop's recruits and sale, whether the move has arrived, the hour of the day and the day
            "gold", "loot_value", "prisoners", "ransom", "wage_cap_reached", "ranks_full", "recruited_last", "sold_last", "arrived", "clan_gold", "hour_of_day", "day",
            // 0.16: whether the game lets him pay for a recruit now (his wage cap, his gold, his clan's purse)
            "can_recruit",
            // 0.27.7: the holding he has stayed inside, and the hours there with no siege of it and no battle of his
            "idle_at", "idle_hours",
            // Dec 24 (ten orders of the ontology): whether he is raiding a village now, whether his food is low, and the order's next order in words (none when it has none)
            "raiding", "food_low", "next_order"
        };

        /// <summary>The functions, with how many values each takes.</summary>
        public static readonly Dictionary<string, int> Functions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["distance"] = 2, ["hours_to"] = 1, ["inside"] = 1, ["within"] = 2,
            ["besieged"] = 1, ["siege_strength"] = 1, ["inside_strength"] = 1, ["relief_strength"] = 1, ["besieger"] = 1, ["raided"] = 1, ["looted"] = 1,
            ["ours"] = 1, ["hostile"] = 1, ["friendly"] = 1,
            ["enemies_near"] = 2, ["enemy_strength_near"] = 2, ["strongest_enemy_near"] = 2, ["weakest_enemy_near"] = 2, ["nearest_enemy"] = 2, ["army_near"] = 2,
            ["company"] = 1, ["easiest_enemy_near"] = 2, ["side_strength"] = 1, ["camp_strength"] = 1,
            ["threat_near"] = 2, ["enemy_threat_near"] = 2, ["other_fort"] = 1, ["refuge"] = 2, ["would_hold"] = 2,
            ["strength_of"] = 1, ["men_of"] = 1, ["in_view"] = 1, ["seen_ago"] = 1, ["gone"] = 1,
            ["nearest_fort"] = 0, ["nearest_supply"] = 0, ["next_village"] = 2, ["fort"] = 1,
            ["lords_arrived"] = 0, ["lords_count"] = 0, ["min"] = 2, ["max"] = 2, ["pick"] = 3, ["round"] = 1,
            ["doing_of"] = 1, ["toward_of"] = 1, ["where_of"] = 1,
            ["relief_coming"] = 2, ["relief_count"] = 2, ["relief_of"] = 2, ["relief_within"] = 3, ["prep_hours"] = 1, ["storm_text"] = 1,
            ["sale_text"] = 1,
            // 0.13: lists, time, bandits, towns
            ["count"] = 1, ["first"] = 1, ["last"] = 1, ["item"] = 2, ["contains"] = 2, ["next"] = 2, ["nearest_of"] = 1, ["next_due"] = 3,
            ["hours_since"] = 1, ["weakest_bandit_near"] = 2, ["bandits_near"] = 2, ["nearest_town"] = 0, ["nearest_town_of_realm"] = 0,
            // 0.13.11: the party the realm's ruler attacks in person
            ["ruler_target"] = 0,
            // 0.13.20: a castle's or town's food (the supply order)
            ["food_at"] = 1, ["food_days_at"] = 1,
            // 0.17.4: the days its stores hold when full (a castle of 800 food eating 270 a day under siege holds 3, whatever an order asks for)
            ["food_full_days_at"] = 1,
            // 0.16: the volunteers a stop of his order has for him, or for another lord of the realm on an order naming it
            ["offers"] = 1, ["offers_of"] = 2,
            // 0.16, the lieutenant's orders' ways made general rules: one weighing of a fight for every order, just enough men, and shortcuts for a group
            ["fight_hours"] = 1, ["fight_odds"] = 1, ["needed"] = 2, ["lords_near"] = 2, ["group_strength"] = 2, ["group_offers"] = 1, ["marching_on"] = 2,
            // 0.19: the battle facts, the game's quick reaction mirrored, a group on one order at one place (harass), raids and a siege of yours
            ["in_person"] = 1, ["in_battle_of"] = 1, ["battle_hours_left"] = 1, ["battle_foe_of"] = 1, ["pace_of"] = 1, ["joins_army"] = 1, ["disorganized_of"] = 1, ["retreated"] = 1,
            ["would_attack"] = 2, ["would_flee"] = 2,
            ["mates"] = 0, ["nearest_mate"] = 2, ["mates_strength"] = 2, ["could_reach"] = 2, ["raid_hours"] = 1, ["fall_back"] = 1,
            ["our_siege"] = 1, ["storm_need"] = 1, ["storm_odds"] = 1, ["storming"] = 1,
            // 0.20.0, the walls and the engines
            ["walls_left"] = 1, ["walls_down_in"] = 1, ["enemy_engines"] = 1,
            // 0.19.1, the storm guard: a storm run ahead, alone and with the relief that could reach the camp before it ends
            ["storm_hours"] = 1, ["storm_relief"] = 1, ["storm_clear"] = 2, ["storm_whole"] = 1, ["storm_reach"] = 1, ["storm_realm"] = 1, ["storm_far"] = 1,
            // 0.31.3: a battle at a siege whatever the game calls it, and the other realms that would fight beside the defenders
            ["camp_battle"] = 1, ["storm_others"] = 1,
            // 0.25.0: an enemy that keeps marching on a holding (item 7), a food trip's worth to a holding (item 20), a group counted by road (item 8)
            ["marched_on"] = 2, ["feed_gain"] = 1, ["group_within"] = 2,
            // Dec 7 (docs/KNOWN-FAULTS.md 1, 2, 4, 10, 47): the threat by the march clock, a chase's own danger, reach and catch, coming out of shelter together, a food trip's hours
            ["threat_within"] = 2, ["threat_besides"] = 2, ["would_hold_within"] = 2, ["fight_side"] = 1, ["catch_hours"] = 1,
            ["easiest_enemy_within"] = 1, ["weakest_bandit_within"] = 1, ["weakest_hideout_within"] = 1, ["strength_out"] = 0, ["came_out_of"] = 1, ["feed_hours"] = 1,
            // Dec 24 (the simple orders of the ontology): every enemy near a place and not only the strongest, which of them are to be told of, and a list of them in words
            ["enemy_armies"] = 2, ["enemy_lords"] = 2, ["all_due"] = 3, ["out_of_sight"] = 2, ["sight_text"] = 2,
            // Dec 24 (ten orders of the ontology): the forces near a place themselves, without those who could join them
            ["forces_near"] = 2, ["strongest_force_near"] = 2,
            // Dec 24: an enemy marching on a place, leaving out one who only counts there from his own siege of it; the hours in which something else kept him from the order
            ["marched_anew"] = 2, ["hours_aside"] = 0,
            // Dec 25: whether a place would hold against one enemy alone, for a lord who leaves it or gives it up
            ["would_hold_against"] = 2,
            // Dec 25 (harass from the ontology): the enemy he would strike near a place, or of those coming to it; the village he would raid; the shelter he reaches first that would hold; his group as a whole
            ["to_strike"] = 6, ["to_strike_coming"] = 6, ["village_to_raid"] = 4, ["shelter_for"] = 1, ["shelter_from"] = 1, ["mates_total"] = 0, ["nearest_mate_out"] = 2, ["behind_walls"] = 1,
            // Dec 25 (defend from the ontology): the band or hideout he would strike, those found too strong, where a guard shelters, and where he would go on guard instead
            ["band_to_strike"] = 6, ["hideout_to_strike"] = 6, ["too_strong"] = 0, ["guard_shelter"] = 3, ["guard_elsewhere"] = 1, ["stops_on"] = 2, ["stores_days_at"] = 1, ["decides_siege"] = 1, ["siege_unled"] = 1,
            // Dec 25 (besiege from the ontology): the realm's own castle or town to withdraw into, the engines at a siege the human player defends, and the hours since the agent last changed the order
            ["nearest_own_fort"] = 0, ["engines_fight"] = 1, ["hours_unchanged"] = 0,
            // Dec 30 (safer orders): the enemies who could be there within so many hours, wherever they are now, and our side beside them
            ["reach_strength"] = 2, ["reach_men"] = 2, ["reach_count"] = 2, ["reach_side"] = 2, ["reach_text"] = 2,
            // and the order's lords who can't come any more, all that a relief of a siege can still bring, and the relief's state in one line
            ["lords_can_come"] = 0, ["lost_text"] = 0, ["can_bring"] = 1, ["can_bring_odds"] = 1, ["relief_line"] = 1,
            // the days of food left beyond the way home, and whether the human player leads a siege camp
            ["food_past_home"] = 0, ["my_camp"] = 1
        };

        /// <summary>The functions in words, with what they take, for the instructions' and the library's account of the language (0.13).</summary>
        public static readonly Dictionary<string, string> FunctionWords = new Dictionary<string, string>
        {
            ["count"] = "count(list): how many items", ["first"] = "first(list): its first item, none when empty", ["last"] = "last(list): its last item",
            ["item"] = "item(list, n): the item at position n, counting from 0 (list[n] is the same)", ["contains"] = "contains(list, x): whether x is in it",
            ["next"] = "next(list, x): the item after x, going round to the first after the last (the first when x is none or not in it)",
            ["nearest_of"] = "nearest_of(list): the item nearest the lord", ["next_due"] = "next_due(places, table, hours): the place of the list nearest the lord whose entry in the table is none or at least that many hours old (none when every one is done)",
            ["forces_near"] = "forces_near(x, r): the strength of the forces within r of x, without those farther off who could join them: the enemy lords and armies in view there, with those seen there in the last 6 hours, or the strongest band of bandits there with the bands that could join its fight, whichever is more; none when x is not known",
            ["strongest_force_near"] = "strongest_force_near(x, r): of the forces forces_near(x, r) counts, the strongest: an enemy lord or army, in view or seen there in the last 6 hours, or a band; none when there is none",
            ["reach_strength"] = "reach_strength(x, hours): the strength of the enemy lords and armies within reach of x, a castle, town, village or party: every one in view who could be there within that many hours by his own march, wherever he is now and whatever he does, also inside his own castles and towns, and those on their way there from farther off; one out of view counts for a day where he was last seen. Not counted: those inside x itself, and those who besiege, are shut in or fight elsewhere",
            ["reach_men"] = "reach_men(x, hours): their men", ["reach_count"] = "reach_count(x, hours): how many lords they are",
            ["reach_side"] = "reach_side(x, hours): your side held against them: your lords at x, and those whose order takes them there who could be there within the same hours",
            ["lords_can_come"] = "lords_can_come(): how many of the order's lords are at its place or can still come there. A lord can't come any more when he is dead or taken, leads no party, is shut in by a siege somewhere else, or has an order (or marches in an army) that takes him elsewhere",
            ["lost_text"] = "lost_text(): those of the order's lords who can't come any more, in words, each with why; none when all can",
            ["can_bring"] = "can_bring(h): the strength of all that your realm can still bring to break the siege of its castle or town h, however late: the lords whose order is to break it or to gather for that, wherever they stand, those who ride with them, and the garrison and lords inside when they would come out beside them; an army counts once",
            ["can_bring_odds"] = "can_bring_odds(h): the enemy's side in a battle at that siege camp, as a share of can_bring(h): above 1 all of them together would still be the weaker. The enemies are those who would be in the battle if it began now; none when h is not besieged",
            ["relief_line"] = "relief_line(h): how the relief of h stands, in one line: who waits to break that siege, both sides, what is missing, how long the food inside lasts, and who of yours and of the enemy could still come, and by when. Only for one of the lords whose relieve orders wait there, who speaks for them all; none for every other lord",
            ["reach_text"] = "reach_text(x, hours): how many and how strong they are and the nearest of them in words, with their hours and where they stand, and apart from them the defenders of a place you besiege",
            ["food_past_home"] = "food_past_home(): the days of his food left after his march to nearest_own_fort(), below 0 when it doesn't last the way: what he carries himself, and the grain on its way to him that arrives before that is gone; none when there is no such place",
            ["my_camp"] = "my_camp(x): whether the human player leads the siege camp at x (for a party: at the place it besieges)",
            ["marched_anew"] = "marched_anew(h, r): marched_on(h, r), leaving out an enemy who counts there only from his own siege of h, under way or over; he counts again once he has headed for it anew for 2 hours",
            ["would_hold_against"] = "would_hold_against(h, p): whether the defenders of your or an ally's castle or town h, with this lord inside, would hold it against the enemy p with those who march in his army (once p besieges h: against the whole camp), by the game's own test for whether besiegers should assault; nobody else near counts (would_hold_within counts them). True for a place whose defenders your realm can't see",
            ["hours_aside"] = "hours_aside(): the hours since the order was given in which help, a shelter or a food trip kept him from it",
            ["gone"] = "gone(p): whether p is no longer on the map (beaten, captured, dead or broken up; not merely out of sight), or, for an enemy, whether his realm is no longer at war with yours",
            ["enemy_armies"] = "enemy_armies(x, r): a list of every enemy army in view within r of x (a holding at its gate), nearest first, each by its leader's party; empty when there is none, none when x is not known",
            ["enemy_lords"] = "enemy_lords(x, r): the same for the enemy lords who march in no army (one still riding to join an army counts)",
            ["all_due"] = "all_due(list, table, hours): every item of the list whose entry in the table is none or at least that many hours old; with none for the hours, only those whose entry is none. A rule's set can mark them all at once: \"told[list]\": \"now\" sets an entry for each item of a list",
            ["out_of_sight"] = "out_of_sight(x, hours): of a list, or of a table's keys that have an entry, those nobody of your realm has seen for at least that many hours, and those whose party is no longer on the map (beaten or taken)",
            ["sight_text"] = "sight_text(x, place): the parties of a list, or of a table's keys that have an entry, in words: each one in view as what it is to you (an enemy army, an enemy lord, a band of bandits), with its men, strength, distance from the place, what it is doing and where it is; each one out of view with what it was doing and where when last seen; each one no longer on the map as beaten or taken; none when it names no party",
            ["hours_since"] = "hours_since(x): hours from the hour x (a remembered now) to now, none when x is none",
            ["weakest_bandit_near"] = "weakest_bandit_near(place, r): the weakest band of bandits in view within r of a place", ["bandits_near"] = "bandits_near(place, r): how many bands of bandits are in view within r",
            ["nearest_town"] = "nearest_town(): the nearest town of yours or an ally's not under siege", ["nearest_town_of_realm"] = "nearest_town_of_realm(): the nearest town of your own, not under siege",
            ["ruler_target"] = "ruler_target(): the enemy party your realm's ruler is attacking in person now, none when he is not",
            ["food_at"] = "food_at(h): the food in a castle or town of yours now (none for a village or another realm's)",
            ["food_days_at"] = "food_days_at(h): how many days a castle or town of yours would last a siege on its food now, at what it eats under siege, counting the food your lords inside carry, which a siege draws on once its own runs out (none for a village or another realm's)",
            ["food_full_days_at"] = "food_full_days_at(h): how many days it would last a siege with its stores full, the most food can make it last: a holding at that is fed no more (none for a village or another realm's)",
            ["offers"] = "offers(h): how many volunteers waiting at h he could take now, by the game's own rule for how far down each notable's line he may recruit (his standing with the notable, his realm, his skills); 0 where he may not recruit (an enemy's holding, a siege, a raid); counted each hour for the at and places of his order, none for any other holding. It leaves out his purse: can_recruit says whether he can pay. Above 80% of his ranks he takes only his clan's own troop lines, so he may take fewer",
            ["offers_of"] = "offers_of(lord, h): the same for another of your lords, at a holding his own order names (none otherwise)",
            ["fight_hours"] = "fight_hours(p): how many hours a battle between your side and p would last, by the game's own pace of battle for the two strengths (at least 1)",
            ["fight_odds"] = "fight_odds(p): the enemy strength that could be in a fight with p by its middle and by its end (the march to it and the battle's own hours: p with every enemy who could join it within join_hours, and, for the besiegers of an ally's holding or a party at the place it heads for, every enemy lord and army due there by then), the larger of the two, over your side's strength there (fight_side); for the besiegers of a castle or town of yours, the same enemies whichever of your lords asks: the whole camp, every enemy lord and army in view within " + ToolDef.Num(Library.EnemyHours.Default) + " hours' march of it, and those heading for the place or within " + ToolDef.Num(Library.CloseBy.Default) + " of it who would be there by the battle's middle and by its end, a battle that begins when the last of the lords who go together is there (not by join_hours); for a holding you besiege, the relief that could reach your camp by the end of the battle it would bring, over your side in the siege (the lords camped, those of the siege within 6, and its lords still on their way who can reach the camp by then); 0 when nothing could be there",
            ["needed"] = "needed(p, times): whether this lord is needed against p: true while the lords of yours already striking p, and those guarding the same holding who are nearer to p (or as near and stronger), are together under times the strength p fights with",
            ["lords_near"] = "lords_near(x, r): how many of the order's lords are within r of x",
            ["group_offers"] = "group_offers(h): offers(h) for the lord and each of the order's lords, added up (none when no count is known for any of them)",
            ["marching_on"] = "marching_on(h, r): the strongest enemy lord or army within r of h that is heading for h (none when none is)",
            ["marched_on"] = "marched_on(h, r): of the enemy lords and armies within r of h that have been seen heading for h for 2 hours running, the strongest; each goes on counting until it has stopped heading there for 6 hours (none when none is)",
            ["feed_gain"] = "feed_gain(h): how many days of a castle's or town's eating under siege a food trip of his would add to it: the food he can spare past 3 days of his own, and what the best market can sell up to what the holding still needs to last the order's days (the food each market has for sale for each extra hour on the road; a market that could add less than a day is passed over); none for a village or another realm's",
            ["group_within"] = "group_within(x, hours): the strength of the lord and the order's lords (and the realm's other lords on the same order at the same place) who can be at x within that many hours by the march clock; an army counts once, by its leader, and a lord falling back, sheltering, inside walls or fighting elsewhere counts for nothing",
            ["group_strength"] = "group_strength(x, r): the strength of the lord and the order's lords within r of x; an army counts once, by its leader, and a lord falling back, sheltering, inside walls or fighting elsewhere counts for nothing",
            // Dec 7
            ["threat_within"] = "threat_within(x, hours): the enemy strength that could reach x (a holding at its gate) within that many hours, each at its own pace by the march clock: the worse of two fights, never their sum: the enemy lords and armies in view that could (and those seen in the last 6 hours, from where they were seen), with every enemy lord and army in view that could join them within join_hours; or the bands of bandits that could, the strongest with those that could join its fight within two hours",
            ["threat_besides"] = "threat_besides(p, hours): threat_within(me, hours) leaving out p and the enemies who could join a fight with p (those fight_odds(p) already weighs): the danger to him besides the fight he chose",
            ["would_hold_within"] = "would_hold_within(h, hours): whether the defenders of your castle or town h, with this lord inside, would hold it against threat_within(h, hours), by the game's own test for whether besiegers should assault. An ally's castle or town whose defenders your realm can't see counts as holding for a lord who is in it or whose order is for it, and as not holding for any other",
            ["relief_strength"] = "relief_strength(h): your side's strength in a fight with the besiegers of your castle or town h: the very number fight_side(besieger(h)) gives. Only at a camp the human player leads do the two differ: his battles are fought on the spot, so fight_side counts who would be there with him, and relief_strength he alone with the garrison and lords inside when they would come out",
            ["fight_side"] = "fight_side(p): your side's strength in a fight with p, as fight_odds(p) counts it. At the besiegers of a castle or town of yours: he; your lords whose own orders send them at that camp too, by the odds each asks for (sent at it, waiting to relieve the place, on an order of your own that attacks its besieger, or guarding it), with those ordered to follow or join them, who would be there within " + ToolDef.Num(Library.HoursBehind.Default) + " hours of him; your allies' lords already fighting there; and the garrison and lords inside, once they and your own lords are over 1.5 times all enemies at the camp; not one who shelters, buys food or fights elsewhere (or would from this hour on), nor one whose order would keep him where he is, nor one who would come so late that more enemies are there by then and the others would not go with him, though they go without him. In the hour an order is given only those already on their way count, since the others look again at the next hour. At any other enemy party: he, those who ride with him, the lords of yours who go at that very enemy now (by an order, or led there by the game) and are there before that fight should be over, and those the rule for help would send there in time, each lord counted in one place only; in a fight going on already, your side in it, those riding to it and he. At a siege camp of an ally's holding: he, the lords who could be there within join_hours and hold an order for the same place or enemy, and those marching with him",
            ["catch_hours"] = "catch_hours(p): about how many hours he needs to catch p, a lord, army or band in view, by the straight line at both paces, p held to where it marches and stopping there; none when it cannot be caught (it gets behind walls first, or is out of view)",
            ["easiest_enemy_within"] = "easiest_enemy_within(hours): of the enemy lords and armies in view he can reach and catch within that many hours of his march (by the march clock, and catch_hours), the one whose fight, with those who could join it within join_hours, is the weakest; none when none",
            ["weakest_bandit_within"] = "weakest_bandit_within(hours): the weakest band of bandits in view he can reach and catch within that many hours of his march; none when none",
            ["weakest_hideout_within"] = "weakest_hideout_within(hours): the weakest bandit hideout your lords have seen with bands inside (in the last 3 days, and not seen empty since) that he can reach within that many hours of his march; none when none. A hideout is a target that never moves: engage at it marches him to its gate and attacks every band inside it there",
            ["side_strength"] = "side_strength(x): your side's strength. side_strength(me): by himself, as caution counts it (your side by him), against what could reach him now. For an enemy party, fight_side(x). For a holding: he and the lords who could be there within join_hours and are bound for it, and at a siege of yours every lord camped there",
            ["strength_out"] = "strength_out(): his side's strength once out of the castle or town he is in: he, those who ride with him, your lords who would ride to help him there in time against what could then reach him, the guards and harassers sheltering with him, who come out with him, and those who came out of it within the last hour; outside, side_strength(me) counts these same lords while they can reach him within join_hours and none of them has sheltered again",
            ["came_out_of"] = "came_out_of(h): a guard or harasser of yours who came out of the castle or town h within the last hour (none when none did)",
            ["feed_hours"] = "feed_hours(h): about how many hours a food trip of his to your castle or town h would take: by way of the market feed_gain counts, else straight there by the march clock",
            // 0.19
            ["in_person"] = "in_person(p): whether p is the human player's own party, or one in an army he leads: his battles are fought on the spot, by who is there",
            ["in_battle_of"] = "in_battle_of(p): whether p (a lord or army of yours, an ally's or an enemy's) is in a fight now; none for an enemy out of view",
            ["battle_hours_left"] = "battle_hours_left(p): about how many more hours the fight p is in should last, by the game's battle rules (once it has run two rounds, at the rates it has gone at so far), run again with the enemy lords and armies in view who could join it coming in as each would arrive, the shorter of the two (at most 120); for a raid whose defenders are down, the hours until the village is looted; 0 for a fight of the human player's, which is fought on the spot, so nobody arrives later; none when p is in no fight or out of view",
            ["battle_foe_of"] = "battle_foe_of(p): the other side's leader in the fight p is in (its strongest lord when a village leads that side, at a raid); attack it to join the fight against it; for a storm's defenders or a sally from them, the holding itself, which no attack in the field reaches; none when p is in no fight or out of view",
            ["pace_of"] = "pace_of(p): map units an hour over a day, night counted, of any lord or army in view (an army's, for a lord marching in one), by the game's marching rules; for an enemy out of view, its pace when last seen; none when never seen",
            ["joins_army"] = "joins_army(p): for a lord called into an army and still marching to join it, that army's leader (none otherwise, or when you do not see that army); a lord marching to join an army passes by every enemy weaker than that army, attacking none and fleeing none",
            ["disorganized_of"] = "disorganized_of(p): hours left of p's slowdown after a battle (the game slows every party that fought, except the side that retreated, by 0.4 of its speed sum, about a third of its pace, for 6 hours); 0 when it is not slowed; none for an enemy out of view",
            ["retreated"] = "retreated(p): whether p's last battle ended with its side retreating (a side that retreats loses no lords and is not slowed afterwards, and there is no retreat at a raid, a siege camp, a storm or a sally); none when no battle of p's is known since the campaign was loaded, or for an enemy out of view",
            ["would_attack"] = "would_attack(e, l): whether e would attack l now by the game's own quick reaction, as you can see them (an approximation: e looks only 9 around itself, weighs itself and its realm's lords near l, in full within 3 of l and fading to none at 6, against l and l's realm's lords near l at nine tenths, allies counting for neither; it attacks at that ratio of 1 or more, at once within 2.5, but never runs after a party on the move as fast or faster; an army skips a lone party it outweighs more than two to one unless its lords are still coming, a lord marching to join an army skips anything weaker than that army, and a lord held by your orders makes no such choice); use it to see whether a bait will be taken",
            ["would_flee"] = "would_flee(e, l): whether e would flee from l now by the same quick reaction (an approximation: when its ratio is under 1 and it does not attack, it flees from close by at any ratio under 1, from 7.5 away under about 0.94, from 9 under about 0.4); use it to see whether a hunter will be run from",
            ["mates"] = "mates(): the lord's group: the other lords of yours holding the same order at the same place (or on the same lord), and the lords the order names",
            ["nearest_mate"] = "nearest_mate(x, r): the nearest to the lord of his mates within r of x (none when none is)",
            ["mates_strength"] = "mates_strength(x, r): the strength of the lord and his mates within r of x; an army counts once, by its leader, and a lord falling back, sheltering, inside walls or fighting elsewhere counts for nothing",
            ["could_reach"] = "could_reach(x, hours): the strength of the enemy lords and armies in view, and those seen in the last three days, that could march to x within that many hours, by the march clock (in view at their own pace for each stretch of ground and hour; seen earlier from where they were seen, at their pace then and a tenth faster, after a day no slower than speed 2.8 unless the order's unseen_floor is 0)",
            ["raid_hours"] = "raid_hours(v): about how many hours this lord would take to loot village v by the game's raid rule (each hour the raiders take the square root of their number + 5, over 900, of its health, from full health, or from what is left of it while it is being raided; an hour more for its militia first); a raid holds the raiders until it is done; none for anything but a village not looted",
            ["band_to_strike"] = "band_to_strike(hours, x, r, left, odds, enough): as to_strike, of the bands of bandits, the weakest first",
            ["hideout_to_strike"] = "hideout_to_strike(hours, x, r, left, odds, enough): as to_strike, of the bandit hideouts your lords have seen with bands inside (in the last 3 days, and not seen empty since), the weakest first",
            ["too_strong"] = "too_strong(): the enemies that to_strike, band_to_strike and hideout_to_strike have looked at for this order this hour and found too strong for the odds given, as a list; left[too_strong()] = now + 2 leaves them alone for 2 hours",
            ["nearest_own_fort"] = "nearest_own_fort(): your own realm's nearest castle or town that isn't besieged (none when there is none)",
            ["engines_fight"] = "engines_fight(h): whether the throwing engines of your or an ally's camp at h have rolled out and the human player, who defends it in person, still has engines that work (none when your realm can't see into the siege)",
            ["hours_unchanged"] = "hours_unchanged(): the hours since this order was given or you last changed one of its storm settings (their names begin with storm), by an adjust or by giving the order again with other options",
            ["stores_days_at"] = "stores_days_at(h): how many days its stores alone would last a siege, without the food the lords inside carry (none for a village or another realm's)",
            ["decides_siege"] = "decides_siege(h): whether this lord's siege order decides on the engines and the storm of your realm's siege camp at h: he leads it",
            ["siege_unled"] = "siege_unled(h): whether your realm's siege camp at h is led by a lord who has no siege order, so that no order of yours decides on its engines and its storm (a siege order does so only when given to the camp's leader), and this lord is the strongest in it who has one (false in a camp the human player leads)",
            ["stops_on"] = "stops_on(places, n): how many stops on from position n of the list (counted from 0, going round) the next one stands that is yours or an ally's and not besieged; 1 when none is",
            ["guard_shelter"] = "guard_shelter(h, hours, except): where a guard of h shelters from those who could reach him within that many hours (threat_within(me, hours)): h itself, if it has walls, isn't besieged and would hold against them with him inside; else the nearest castle or town of yours or an ally's, not besieged, that he reaches before them and that would hold; else the nearest he reaches before them; never except (none: no such place); none when he can reach none",
            ["guard_elsewhere"] = "guard_elsewhere(h): the holding of yours where this lord would go on guard if he gave up h: the one he reaches soonest that isn't besieged and would hold with him inside against an enemy marching on it (none when there is none)",
            ["to_strike"] = "to_strike(hours, x, r, left, odds, enough): the enemy lord or army within r of x (a place, or any of a list of places) to strike now: one this lord can reach and catch within that many hours of his own march, whose fight_odds are at most odds and for whom he is needed(p, enough); of several, the weakest together with those who could join its fight within join_hours, and only the four weakest are looked at; not one inside walls, nor one whom the table left leaves alone (left[p] later than now); none when there is none",
            ["to_strike_coming"] = "to_strike_coming(hours, h, r, left, odds, enough): as to_strike, of the enemy lords and armies within r of the holding h, or within twice r and heading for it",
            ["village_to_raid"] = "village_to_raid(h, r, left, share): the enemy village nearest to this lord of those within r of h that still have something to take, that the table left doesn't leave alone (left[v] later than now), and where the enemy lords and armies who could reach it before he would have looted it (could_reach) are at most share of your side there (side_strength); none when there is none",
            ["shelter_for"] = "shelter_for(hours): the castle or town of yours or an ally's, not besieged, that this lord reaches first, within a day and before those who could reach him within that many hours (threat_within(me, hours)), and that would hold against them with him inside (none when none would)",
            ["shelter_from"] = "shelter_from(p): as shelter_for, against the enemy p alone, and never the place he is in",
            ["behind_walls"] = "behind_walls(p): whether the party p (its army's leader) is inside a castle or town",
            ["mates_total"] = "mates_total(): the strength of the lord and all his mates (mates()), wherever they are; an army counts once",
            ["nearest_mate_out"] = "nearest_mate_out(x, r): as nearest_mate, but only of those out in the open: neither inside walls nor on their way to a shelter",
            ["fall_back"] = "fall_back(r): where this lord could fall back to from the forces within r of him (and those who could join them within join_hours): the first castle or town of yours or an ally's within a day's march, by a way over land, that he reaches before them whose defenders, with him, would hold it, else the nearest such place he reaches first that takes him farther from them; none when there is none",
            ["our_siege"] = "our_siege(h): whether h is besieged by a camp of yours or an ally's",
            ["camp_strength"] = "camp_strength(h): the strength of the lords camped in your (or an ally's) siege of h now; those still on their way are not counted, since a sally from the walls or a relief's attack comes against the camp as it stands (the lord's own strength when you have no siege there)",
            ["storm_need"] = "storm_need(h): the besiegers' strength the game's assault test asks for now at h (its defenders times the walls' worth, which weigh less after the fourth day of the siege and more while no ram or tower is built); only for a siege of yours or an ally's",
            ["storm_odds"] = "storm_odds(h): your or your ally's camp's strength at h over storm_need(h): above 1 the game's commander may storm once the preparations are done (the likelier each hour the higher it is); 99 when no defender is left; none for no siege of yours",
            ["storming"] = "storming(h): whether a storm of h is being fought now (a siege you can know of)",
            ["camp_battle"] = "camp_battle(h): whether any battle is being fought at the siege of h now (a siege you can know of): its storm, a relief's attack on the camp or a storm a relief joined (the game turns that into a battle outside the walls, where the walls count for nobody), or the defenders' sally; nobody leaves any of them once in it",
            ["walls_left"] = "walls_left(h): how much of h's walls still stands, 0 to 1, its two stretches together (the walls count a quarter in a storm only once both are down); only for a siege of yours or an ally's, or at your own or an ally's holding",
            ["walls_down_in"] = "walls_down_in(h): hours until both of h's wall stretches are down, run ahead with the engines the camp builds and the defenders' engines shooting back (0: down now); none when not within 10 days; only for a siege of yours or an ally's, or at your own or an ally's holding",
            ["enemy_engines"] = "enemy_engines(h): the other side's throwing engines in place and working at h's siege: the defenders' at a siege of yours or an ally's, the besiegers' at your own or an ally's holding",
            ["storm_hours"] = "storm_hours(h): about how many hours a storm of h begun now would last by the game's battle rules if nobody came (a storm is paced by the defenders' number; 720 when it would not end within 30 days); only for a siege of yours or an ally's",
            ["storm_whole"] = "storm_whole(h): whether a storm of h begun now, if nobody came, would last long enough for every lord of h's realm to reach it, even from its farthest castle or town (storm_reach); only for a siege of yours or an ally's",
            ["storm_reach"] = "storm_reach(h): about how many hours from h's realm's farthest castle or town to h (by the straight line, a road a third longer, at speed 2.8); only for a siege of yours or an ally's",
            ["storm_realm"] = "storm_realm(h): the name of the realm that holds h; only for a siege of yours or an ally's",
            ["storm_far"] = "storm_far(h): the name of h's realm's farthest castle or town from h; only for a siege of yours or an ally's",
            ["storm_others"] = "storm_others(h): the other realms whose lords would fight beside h's defenders (at war with you and at peace with h's realm) and every lord of which could reach your camp before a storm of h begun now would end, if nobody came, from its farthest castle or town (by the straight line, a road a third longer, at speed 2.8): each with that place and its hours; none when there is no such realm; only for a siege of yours or an ally's",
            ["storm_relief"] = "storm_relief(h): the strength of the enemy lords and armies that could reach your camp at h before a storm begun now would end, each by the march clock (in view at its own pace for each stretch of ground and hour; seen earlier from where it was seen, at its pace then and a tenth faster, after a day no slower than speed 2.8 unless the order's unseen_floor is 0; not after three days); only for a siege of yours or an ally's",
            ["storm_clear"] = "storm_clear(h, keep): whether a storm of h begun now is clear: no relief could reach your camp before it ends, or, with every lord and army of that relief joining the defenders as each arrives, the besiegers would still win keeping at least keep (a share, 0 to 1) of their men; false when that relief would turn the storm; only for a siege of yours or an ally's"
        };

        private static readonly Regex NamePattern = new Regex("^[a-z][a-z0-9_]{1,31}$", RegexOptions.Compiled);

        public bool Valid => Problems.Count == 0;

        /// <summary>One of the agents' own (0.13), not ours.</summary>
        public bool Own => Author != "ours";

        /// <summary>
        /// A recruiting order (0.16): ours, the recruit order's tour, or any whose first move recruits (recruit, tour or recruit_here), as an agent's
        /// recruiting loop does. One that guards or rides a loop and recruits on the way is not: it has other work. Such an order is refused up front
        /// when the lord cannot pay for a single recruit (Orders, Offers.Bar).
        /// </summary>
        public bool IsRecruiting
        {
            get
            {
                if (Start == null || !States.TryGetValue(Start, out StateDef st) || st.Do == null) return false;
                // our rest heals the wounded too, which needs no gold (0.17.4: Nov 8, an orc lord's rest was refused at his gold floor)
                if (Author == "ours" && Name == "rest") return false;
                return st.Do.Verb == "tour" || st.Do.Verb == "recruit" || st.Do.Verb == "recruit_here";
            }
        }

        // ---------- reading ----------

        public static ToolDef FromJson(string json, string source) => FromJson(json, source, "ours");

        /// <summary>A tool from its JSON (author: "ours", or the realm whose agent wrote it: its tools are held to the limits).</summary>
        public static ToolDef FromJson(string json, string source, string author)
        {
            var d = new ToolDef { Author = author ?? "ours", Json = json };
            JObject o;
            try { o = JObject.Parse(json); }
            catch (Exception e) { d.Name = source; d.Problems.Add("not valid JSON: " + e.Message); return d; }
            d.Name = ((string)o["tool"] ?? (string)o["name"] ?? source ?? "").Trim().ToLowerInvariant();
            d.Kind = ((string)o["kind"] ?? "tool").Trim().ToLowerInvariant();
            d.About = (string)o["about"];
            d.CallsBack = (string)o["calls_back"];
            d.At = (string)o["at"];
            d.Target = (string)o["target"];
            d.Lords = (bool?)o["lords"] ?? false;
            d.Places = (string)o["places"];
            d.PlacesDefault = (string)o["places_default"];
            d.Safety = (bool?)o["safety"] ?? true;
            d.OwnShelter = (string)o["shelter"] == "own";
            d.Start = (string)o["start"];
            // what the tool takes, each with its kind and the writer's own words: "places": "friendly_holding: the towns to recruit at" (0.13)
            if (o["takes"] is JObject takes)
                foreach (JProperty p in takes.Properties())
                {
                    string kind = null, about = null;
                    if (p.Value is JObject spec) { kind = (string)spec["kind"]; about = (string)spec["about"]; }
                    else if (p.Value.Type == JTokenType.String)
                    {
                        string text = ((string)p.Value).Trim();
                        int colon = text.IndexOf(':');
                        string head = (colon > 0 ? text.Substring(0, colon) : text).Trim();
                        if (AtKinds.Contains(head) || TargetKinds.Contains(head) || head == "own_lords") { kind = head; about = colon > 0 ? text.Substring(colon + 1).Trim() : null; }
                        else about = text;
                    }
                    else if (p.Value.Type == JTokenType.Boolean && p.Name == "lords" && (bool)p.Value) kind = "own_lords";
                    string what = p.Name.Trim().ToLowerInvariant();
                    if (about != null) d.TakesAbout[what] = about;
                    switch (what)
                    {
                        case "at": if (kind != null) d.At = kind; else d.Problems.Add(TakesProblem("at", AtKinds)); break;
                        case "target": if (kind != null) d.Target = kind; else d.Problems.Add(TakesProblem("target", TargetKinds)); break;
                        case "places": if (kind != null) d.Places = kind; else d.Problems.Add(TakesProblem("places", AtKinds)); break;
                        case "lords": d.Lords = true; break;
                        default: d.Problems.Add("takes " + p.Name + ": a tool takes at (a holding), target (a lord), places (a list of holdings) or lords (a list of your lords)"); break;
                    }
                }
            if (o["settings"] is JObject set)
                foreach (JProperty p in set.Properties())
                {
                    if (!(p.Value is JArray a) || a.Count < 3 || !Numeric(a[0]) || !Numeric(a[1]) || !Numeric(a[2])) { d.Problems.Add("setting " + p.Name + ": write it as [default, min, max, \"what it is\"]"); continue; }
                    d.Settings[p.Name] = new SettingDef
                    {
                        Name = p.Name, Default = (double)a[0], Min = (double)a[1], Max = (double)a[2], About = a.Count > 3 ? (string)a[3] : null
                    };
                }
            if (o["init"] is JObject init)
                foreach (JProperty p in init.Properties())
                    d.Init.Add(new KeyValuePair<string, Expr>(p.Name, d.Parse(Text(p.Value), "init " + p.Name)));
            if (o["states"] is JObject states)
                foreach (JProperty p in states.Properties())
                {
                    if (!(p.Value is JObject so)) { d.Problems.Add("state " + p.Name + " is not an object"); continue; }
                    var st = new StateDef { Name = p.Name, About = (string)so["about"], End = (string)so["end"], BreaksUp = (bool?)so["breaks_up"] ?? false };
                    if (st.BreaksUp && (d.Own || st.End == null)) d.Problems.Add("state " + p.Name + ", breaks_up: only a state of our own orders that ends one can say it");
                    string doText = (string)so["do"];
                    if (doText != null) st.Do = d.ParseAction(doText, "state " + p.Name);
                    if (so["guard_at"] != null) st.GuardAt = d.Parse(Text(so["guard_at"]), "state " + p.Name + ", guard_at");
                    if (so["when"] is JArray rules)
                    {
                        int n = 0;
                        foreach (JToken t in rules)
                        {
                            n++;
                            if (!(t is JObject r)) { d.Problems.Add("state " + p.Name + ", rule " + n + ": write it as {\"if\": ..., \"go\": ...}"); continue; }
                            var tr = new TransitionDef { IfText = Text(r["if"]), Go = (string)r["go"], Poke = (string)r["poke"], News = (string)r["news"], Reason = (string)r["reason"], Number = n };
                            string where = "state " + p.Name + ", rule " + n;
                            tr.If = d.Parse(tr.IfText, where + " (\"" + tr.IfText + "\")");
                            if (r["set"] is JObject sets)
                                foreach (JProperty sp in sets.Properties())
                                {
                                    // "visited[stop]": a table's entry, keyed by what is between the brackets (0.13)
                                    string name = sp.Name.Trim();
                                    Expr at = null;
                                    int b = name.IndexOf('[');
                                    if (b > 0 && name.EndsWith("]", StringComparison.Ordinal))
                                    {
                                        at = d.Parse(name.Substring(b + 1, name.Length - b - 2), where + ", set " + name);
                                        name = name.Substring(0, b).Trim();
                                    }
                                    tr.Set.Add(new KeyValuePair<string, Expr>(name, d.Parse(Text(sp.Value), where + ", set " + sp.Name)));
                                    tr.SetAt.Add(at);
                                    tr.SetText.Add(sp.Name + " = " + Text(sp.Value));
                                }
                            st.When.Add(tr);
                        }
                    }
                    d.States[p.Name] = st;
                }
            d.Check(o);
            // the safety rule's numbers, on every tool that carries it: ours and, since 0.13, the agents' own
            if (d.Safety)
            {
                if (!d.Settings.ContainsKey("caution")) d.Settings["caution"] = Library.Caution;
                if (!d.Settings.ContainsKey("danger_radius")) d.Settings["danger_radius"] = Library.DangerRadius;
                if (!d.Settings.ContainsKey("danger_hours")) d.Settings["danger_hours"] = Library.DangerHours;
                if (!d.Settings.ContainsKey("join_hours")) d.Settings["join_hours"] = Library.JoinHours;
            }
            // taking men from the clan's own garrisons while recruiting (0.13.19), on every tool
            if (!d.Settings.ContainsKey("garrison_floor")) d.Settings["garrison_floor"] = Library.GarrisonFloor;
            // how enemies seen more than a day ago are counted (0.21.0, the march clock), on every tool
            if (!d.Settings.ContainsKey("unseen_floor")) d.Settings["unseen_floor"] = Library.UnseenFloor;
            // when a lord who rides to help turns back (Dec 25, orders.help-back), on every tool
            if (!d.Settings.ContainsKey("help_back_at")) d.Settings["help_back_at"] = Library.HelpBack;
            return d;
        }

        private static bool Numeric(JToken t) => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float);

        /// <summary>An expression as written: a string, or a number or true/false written bare.</summary>
        private static string Text(JToken t) => t == null || t.Type == JTokenType.Null ? null : t.Type == JTokenType.String ? (string)t : t.ToString(Newtonsoft.Json.Formatting.None).ToLowerInvariant();

        private static string TakesProblem(string what, string[] kinds) =>
            "takes " + what + ": say what kind it is first, one of " + string.Join(", ", kinds) + " (for example \"" + kinds[0] + ": what it is for\")";

        private Expr Parse(string text, string where)
        {
            if (string.IsNullOrWhiteSpace(text)) { Problems.Add(where + ": empty"); return null; }
            if (Own && text.Length > MaxExpression) Problems.Add(where + ": " + text.Length + " characters, more than the " + MaxExpression + " an expression may have");
            try { return Expr.Parse(text); }
            catch (FormatException e) { Problems.Add(where + ": " + e.Message); return null; }
        }

        private ActionDef ParseAction(string text, string where)
        {
            text = text.Trim();
            int sp = text.IndexOf(' ');
            var a = new ActionDef { Verb = (sp < 0 ? text : text.Substring(0, sp)).ToLowerInvariant() };
            if (sp > 0)
            {
                string arg = text.Substring(sp + 1).Trim();
                // "recruit at stop", "sell at nearest_town()" (0.13): "at" is a word of the move when more follows it ("enter at" is the order's place)
                if (arg.StartsWith("at ", StringComparison.Ordinal) && arg.Length > 3)
                {
                    string rest = arg.Substring(3).Trim();
                    try { Expr.Parse(rest); arg = rest; }
                    catch (FormatException) { }
                }
                a.ArgText = arg;
                a.Arg = Parse(a.ArgText, where + ", do \"" + text + "\"");
            }
            return a;
        }

        // ---------- the checker ----------

        /// <summary>Everything a tool must get right before it may run: the same checks read the agents' own tools, with their limits.</summary>
        private void Check(JObject o)
        {
            if (string.IsNullOrEmpty(Name)) Problems.Add("the tool has no name");
            else if (Own && !NamePattern.IsMatch(Name)) Problems.Add("its name, '" + Name + "', must be 2 to 32 small letters, digits and underscores, starting with a letter");
            else if (Own && (Library.Get(Name) != null || Reserved.Contains(Name))) Problems.Add("'" + Name + "' is the name of one of our orders, which stay as they are; give yours a name of its own");
            if (Kind != "tool" && Kind != "move" && Kind != "army") Problems.Add("kind must be tool, move or army");
            if (Own && Kind == "army") Problems.Add("an army's tools are ours only (gather); write a tool or a move, and order an army's leader");
            if (o?["shelter"] != null && (Own || !OwnShelter || !Settings.ContainsKey("shelter_at"))) Problems.Add("shelter: only our own orders with a shelter_at of theirs can say \"own\"");
            if (Own && o?["safety"] != null && !Safety) Problems.Add("a tool of your own always carries the safety and food rules (caution 0 on an order switches the safety rule off for it)");
            if (At != null && !AtKinds.Contains(At)) Problems.Add("at must be one of " + string.Join(", ", AtKinds));
            if (Target != null && !TargetKinds.Contains(Target)) Problems.Add("target must be one of " + string.Join(", ", TargetKinds));
            if (Places != null && (!AtKinds.Contains(Places) || Places == "spot_or_holding")) Problems.Add("places must be one of " + string.Join(", ", AtKinds.Where(k => k != "spot_or_holding")));
            if (PlacesDefault != null && PlacesDefault != "at_and_villages" && PlacesDefault != "none") Problems.Add("places_default must be at_and_villages (the order's holding, then its villages) or none (they may be left out)");
            else if (PlacesDefault != null && (Places == null || At == null)) Problems.Add("places_default needs a tool that takes both at and places");
            foreach (SettingDef s in Settings.Values)
            {
                if (s.Min > s.Max) Problems.Add("setting " + s.Name + ": min is above max");
                if (s.Default < s.Min || s.Default > s.Max) Problems.Add("setting " + s.Name + ": the default is outside its range");
                if (BuiltIns.Contains(s.Name) && s.Name != "caution" && s.Name != "danger_radius") Problems.Add("setting " + s.Name + " hides a built-in name");
                if (Functions.ContainsKey(s.Name)) Problems.Add("setting " + s.Name + " has the name of a function");
            }
            if (Own)
            {
                int own = Settings.Keys.Count(k => !Library.Shared(k));
                if (own > MaxSettings) Problems.Add(own + " settings, more than the " + MaxSettings + " a tool of your own may have");
                if (States.Count > MaxStates) Problems.Add(States.Count + " states, more than the " + MaxStates + " a tool of your own may have");
                int rules = States.Values.Sum(st => st.When.Count);
                if (rules > MaxRules) Problems.Add(rules + " rules in all, more than the " + MaxRules + " a tool of your own may have");
            }
            if (Start == null || !States.ContainsKey(Start)) Problems.Add("start must name one of the states");
            var memory = new HashSet<string>(Init.Select(kv => kv.Key), StringComparer.OrdinalIgnoreCase);
            foreach (StateDef st in States.Values)
                foreach (TransitionDef t in st.When)
                    foreach (var kv in t.Set) memory.Add(kv.Key);
            foreach (string m in memory)
            {
                if (BuiltIns.Contains(m) && m != "target") Problems.Add("'" + m + "' is a built-in name; remember it under another name");
                else if (Settings.ContainsKey(m)) Problems.Add("'" + m + "' is a setting; remember it under another name");
            }

            void Names(Expr e, string where)
            {
                e?.Walk(n =>
                {
                    if (!BuiltIns.Contains(n) && !Settings.ContainsKey(n) && !memory.Contains(n) && !(n == "lords" && Lords) && !(n == "places" && Places != null))
                        Problems.Add(where + ": '" + n + "' is not a setting, a remembered value or a built-in name" + (n == "places" ? " (this tool takes no places)" : n == "lords" ? " (this tool takes no lords)" : ""));
                    if (n == "at" && At == null) Problems.Add(where + ": this tool takes no 'at'");
                    if (n == "target" && Target == null && !memory.Contains("target")) Problems.Add(where + ": this tool takes no 'target'");
                }, (f, n) =>
                {
                    if (!Functions.TryGetValue(f, out int want)) Problems.Add(where + ": there is no function " + f);
                    else if (want != n) Problems.Add(where + ": " + f + " takes " + want + " value" + (want == 1 ? "" : "s") + ", given " + n);
                });
            }

            foreach (var kv in Init) Names(kv.Value, "init " + kv.Key);
            foreach (StateDef st in States.Values)
            {
                string where = "state " + st.Name;
                if (st.End != null && st.End != "free" && st.End != "hold" && st.End != "fail" && st.End != "stop") Problems.Add(where + ": end must be free, hold, fail or stop");
                // a state with no move only decides (0.13): the lord keeps the move he has; with no rules either, he would stand there for ever
                if (st.Do == null && st.End == null && st.When.Count == 0) Problems.Add(where + ": it has no move (do), no end and no rules, so a lord in it would never leave it");
                if (st.Do != null)
                {
                    if (!Verbs.TryGetValue(st.Do.Verb, out string arg)) Problems.Add(where + ": '" + st.Do.Verb + "' is not a move (moves: " + string.Join(", ", Verbs.Keys) + ")");
                    else if (arg == "none" && st.Do.ArgText != null) Problems.Add(where + ": " + st.Do.Verb + " takes nothing to act on");
                    else if (arg != "none" && st.Do.ArgText == null) Problems.Add(where + ": " + st.Do.Verb + " needs " + (arg == "number" ? "a number of hours" : "a " + arg));
                    Names(st.Do.Arg, where + ", do");
                }
                if (st.GuardAt != null)
                {
                    if (st.End == null) Problems.Add(where + ": guard_at belongs to a state that ends the order (end)");
                    Names(st.GuardAt, where + ", guard_at");
                }
                foreach (TransitionDef t in st.When)
                {
                    string rule = where + ", rule " + t.Number + " (\"" + t.IfText + "\")";
                    Names(t.If, rule);
                    for (int i = 0; i < t.Set.Count; i++)
                    {
                        Names(t.Set[i].Value, rule + ", set " + t.Set[i].Key);
                        Names(t.SetAt[i], rule + ", set " + t.Set[i].Key + "[...]");
                    }
                    if (t.Go == null || !States.ContainsKey(t.Go)) Problems.Add(rule + ": go must name one of the states");
                }
            }
            // every state reachable from the start (0.13): a state no rule leads to is a mistake
            if (Start != null && States.ContainsKey(Start))
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Start };
                var todo = new Queue<string>(new[] { Start });
                while (todo.Count > 0)
                    foreach (TransitionDef t in States[todo.Dequeue()].When)
                        if (t.Go != null && States.ContainsKey(t.Go) && seen.Add(t.Go)) todo.Enqueue(t.Go);
                foreach (StateDef st in States.Values)
                    if (!seen.Contains(st.Name)) Problems.Add("state " + st.Name + " can never be reached from the start (" + Start + "): no rule goes to it");
            }
        }

        // ---------- for the agent ----------

        public double SettingOrDefault(Dictionary<string, double> given, string name)
            => given != null && given.TryGetValue(name, out double v) ? v : Settings.TryGetValue(name, out SettingDef s) ? s.Default : double.NaN;

        /// <summary>The tool as the agent's library lists it.</summary>
        public string Describe()
        {
            var sb = new StringBuilder();
            string Words(string what, string plain) => TakesAbout.TryGetValue(what, out string about) && !string.IsNullOrWhiteSpace(about) ? plain + ", " + about : plain;
            string takes = string.Join(", ", new[]
            {
                At != null ? "at: " + Words("at", Plain(At)) : null,
                Target != null ? "target: " + Words("target", Plain(Target)) : null,
                Places != null ? "places: " + Words("places", "a list, each " + Plain(Places)) + (PlacesDefault == "at_and_villages" ? " (may be left out: then the holding at, and its villages, nearest first)" : PlacesDefault == "none" ? " (may be left out)" : "") : null,
                Lords ? "lords: " + Words("lords", "a list of your lords") : null
            }.Where(x => x != null));
            sb.Append("- **" + Name + "**" + (Own ? " (yours, " + VersionText + ")" : "") + (takes.Length > 0 ? " (" + takes + ")" : "") + ": " + About);
            if (!string.IsNullOrEmpty(CallsBack)) sb.Append(" Calls you back when " + CallsBack + ".");
            var shown = Settings.Values.Where(s => !Library.Shared(s.Name)).ToList();
            if (shown.Count > 0)
                sb.Append(" Settings: " + string.Join("; ", shown.Select(s => s.Name + " " + Num(s.Default) + " (" + Num(s.Min) + " to " + Num(s.Max) + ")" + (s.About != null ? ": " + s.About : ""))) + ".");
            return sb.ToString();
        }

        public static string Plain(string kind)
        {
            switch (kind)
            {
                case "own_fort": return "one of your castles or towns";
                case "own_holding": return "one of your holdings";
                case "own_town_or_village": return "one of your towns or villages";
                case "friendly_town_or_village": return "your or an ally's town or village";
                case "friendly_fort": return "your or an ally's castle or town";
                case "friendly_holding": return "your or an ally's holding";
                case "enemy_fort": return "an enemy castle or town";
                case "enemy_village": return "an enemy village";
                case "enemy_holding": return "an enemy holding";
                case "any_holding": return "any holding";
                case "spot_or_holding": return "a spot [pX_Y] named in an \"ask the way\" answer (a crossing or a point on a way), or any holding";
                case "enemy_lord": return "an enemy lord or army";
                case "own_lord": return "one of your lords";
                default: return kind;
            }
        }

        public static string Num(double d) => Math.Abs(d - Math.Round(d)) < 1e-9 ? Math.Round(d).ToString("0", CultureInfo.InvariantCulture) : d.ToString("0.##", CultureInfo.InvariantCulture);
    }

    /// <summary>The tools that ship with the mod (Tools/Library/*.json, built into the DLL), checked when first used.</summary>
    internal static class Library
    {
        private static Dictionary<string, ToolDef> _all;
        private static readonly object Gate = new object();

        /// <summary>The safety rule every tool and move carries unless it opts out.</summary>
        public static readonly SettingDef Caution = new SettingDef { Name = "caution", Default = 1.5, Min = 0, Max = 10, About = "when the danger to him is this many times your side by him, he takes shelter. The danger is the worse of two fights, never their sum: the enemy lords and armies who could reach him before he is behind walls, with those who could join them within join_hours; or the strongest such band of bandits, with the bands that could join its fight. Your side by him is he, those who ride with him, the guards and harassers in the same shelter, your lords beside him whom the same enemy threatens or who go at that enemy, and every other lord of yours who would ride to help him in time, as long as you would then be the stronger; otherwise he counts alone. The enemy his order goes at or waits to strike, with everybody who would fight on that one's side, is left to the order's own bar for turning back; an order without such a bar goes on. He goes into the nearest castle or town of yours or an ally's within a day's march, by a way over land, that he can reach before the enemy and that would hold with him inside (the game's own test for whether besiegers should assault); if none would hold, into the nearest he can reach before the enemy; with none, he keeps out of reach in the open. A raid, a battle or a siege camp holds him where he is. 0: he never shelters" };
        public static readonly SettingDef DangerRadius = new SettingDef { Name = "danger_radius", Default = 8, Min = 2, Max = 30, About = "the distance within which any hostile party counts as close for caution, whatever its pace, in map units (danger_hours counts what could reach him in time from farther)" };
        /// <summary>The danger counted by the hours to shelter (0.16, the lieutenant's guard loop made a general rule): Runner.DangerReach.</summary>
        public static readonly SettingDef DangerHours = new SettingDef { Name = "danger_hours", Default = 3, Min = 0, Max = 24, About = "for caution, what could reach him before he could get behind walls: any hostile party in view that could reach him, at its own pace by the march clock, within the hours he needs to the nearest castle or town of yours or an ally's, plus 2, at most this many hours, counts as close, as does anything within danger_radius; 0 counts danger_radius alone. The guard order's own shelter rule (its shelter_at) counts what could reach him the same way, each party at its own pace by the march clock, not the distance he would ride himself in those hours" };
        /// <summary>The hours window of a fight (0.12.3, chosen: "Hours window only"): who could join it, by the agent's own reckoning of how long it lasts.</summary>
        /// <summary>The relief rule (0.13.15, Runner.Relief): the longest a fight is waited on; one the battle clock sees lasting longer (or not ending in five days) counts as this.</summary>
        public const double MaxReliefHours = 24;

        /// <summary>
        /// The time to spare a relief rider must arrive with (0.13.16): a fifth of the fight's hours left, at least an hour. The battle clock is
        /// a forecast: on Winter 2, Nov 1, sixteen lords 16 to 24 hours from Osven's fight rode on a clock of 24 hours or more; it lasted 13.
        /// </summary>
        public static double ReliefSpare(double hoursLeft) => Math.Max(1, 0.2 * hoursLeft);

        /// <summary>
        /// The general safety rule's come-out (Dec 7, KNOWN-FAULTS 41, as the guard order's own: defend.json's shelter comes out after 6 hours under 0.6 of its bar): a
        /// sheltering lord comes out once the danger near him is under this share of his caution bar and he went aside at least this many hours ago (Runner.Safety).
        /// </summary>
        public const double ComeOutShare = 0.6, ComeOutHours = 6;

        /// <summary>
        /// The relief rule's winning margin (0.13.17): the lords in a fight win alone at this many times the enemy with every enemy who could
        /// join it, and lords sent from orders other than defend, patrol, hold and recruiting bring our side up to it, nearest first (rest and garrison never ride, Dec 7). On
        /// Winter 4-5 (Nov 1) Dol Guldur's Dramthak, about 7,000 strong and gathering for Sirannon, rode 17 hours to relieve Vugra (2,731)
        /// against Kisha (about 450).
        /// </summary>
        public const double ReliefWinBar = 1.5;

        /// <summary>
        /// The relief rule's cap on lords free to ride (0.25.0, item 24, as the guard order's own "enough" rule): they go nearest first only until our side there is this
        /// many times the enemy with its joiners. Run 20261125-2341-C2: 782 free rides to fights won anyway, 55 fights drawing 8 or more lords against fewer than 1,000.
        /// </summary>
        public const double ReliefEnough = 2;

        /// <summary>The food rule (0.25.0, item 1): a trip with no step closer to its market for this many hours gives up (it was a fixed 24, even while he was still closing in). Runner reads it.</summary>
        public const double FoodGiveUpHours = 6;

        /// <summary>
        /// Men from the clan's own garrisons while recruiting (0.13.19, Nov 1: orders can also get lords to go to their clan's
        /// settlements and take troops from those garrisons as they recruit up until the strength of the garrison falls to a floor set by the
        /// agent), on every move and tool: at a castle or town of his own clan, a recruiting lord (the recruit order's tour, a recruit stop)
        /// takes healthy men from its garrison, best first, while the garrison's strength stays at or above this; the tour counts such places
        /// as stops. 0, the default, takes none.
        /// </summary>
        public static readonly SettingDef GarrisonFloor = new SettingDef { Name = "garrison_floor", Default = 0, Min = 0, Max = 100000, About = "at a castle or town of his own clan (YOUR HOLDINGS names the clan that owns each one; his look-up file names his), while he recruits there (the recruit order's tour, or a recruit stop), he also takes healthy men from its garrison, the best first, by the recruit order's rules (all kinds until 80% of his ranks, then his clan's own troop lines, his wage cap), as long as the garrison's strength (YOUR HOLDINGS shows it) stays at or above this; the recruit order's tour also stops at such places. 0 takes none" };

        /// <summary>
        /// How an order counts enemy lords and armies out of sight for more than a day (0.21.0, the march clock, docs/PLAN-ways.md): 1, at no slower than speed 2.8;
        /// 0, at their pace when last seen +10%, for when the agent judges they are still as slow as they were seen.
        /// </summary>
        public static readonly SettingDef UnseenFloor = new SettingDef { Name = "unseen_floor", Default = 1, Min = 0, Max = 1, About = "how the order counts enemy lords and armies last seen more than a day ago (in its caution, relief bars, storm guard and could_reach): 1, the default, at their pace when last seen +10% or speed 2.8, whichever is faster; 0, at their pace when last seen +10%, for when you judge they are still as slow as they were seen (an army dragging a siege camp, one you know is waiting for its lords). Seen within a day they always count at their pace then +10%; seen more than three days ago, not at all" };

        /// <summary>How long a lord whose guard order the game refused holds before he tries again (orders.guard-again).</summary>
        public const double GuardAgainHours = 6;

        /// <summary>When a lord who rides to help turns back (Dec 25, the entry orders.help-back; Runner.TurnsBack), on every order as caution is.</summary>
        public static readonly SettingDef HelpBack = new SettingDef { Name = "help_back_at", Default = 1, Min = 0, Max = 10, About = "while he rides to help one of your lords or an ally's in a fight, he turns back, and his order goes on, once the enemies in that fight with those who could join it in time are more than this many times your side there; 0: never, only the end of the fight or being too late for it stops him. Whatever it is, he sets out only when your side is the stronger, and not at odds at which he would turn back at once. For an army its leader's order counts" };

        /// <summary>
        /// How a siege of a castle or town of ours is weighed (Runner, ontology unit relief-together), the same for every lord there, so none of the three is an option of any order: how many
        /// hours apart two lords may reach the camp and still count each other (together.hours-behind), within how many hours' march of it an enemy counts whatever he does
        /// (relieve.enemy-hours), and how near the place one counts as being there for its siege (relieve.close-by).
        /// </summary>
        public static readonly SettingDef HoursBehind = new SettingDef { Name = "hours_behind", Default = 6, Min = 0, Max = 12, About = "how many hours apart two lords may reach the camp and still count each other" };
        public static readonly SettingDef EnemyHours = new SettingDef { Name = "enemy_hours", Default = 8, Min = 0, Max = 24, About = "how many hours' march from the siege camp an enemy may be and still count as joining its battle, whatever he is doing" };
        public static readonly SettingDef CloseBy = new SettingDef { Name = "close_by", Default = 5, Min = 0, Max = 15, About = "how near the besieged place an enemy must stand, in map units, to count as being there for its siege" };

        /// <summary>The settings every move and tool carries, described once in the library rather than with each (0.13.19).</summary>
        public static bool Shared(string name) => name == "caution" || name == "danger_radius" || name == "danger_hours" || name == "join_hours" || name == "garrison_floor" || name == "unseen_floor" || name == "help_back_at";

        public static readonly SettingDef JoinHours = new SettingDef { Name = "join_hours", Default = 8, Min = 0, Max = 96, About = "how many hours ahead the order's fights count the enemy lords and armies in view that could join them: every one that could march to the fight within this many hours, by the march clock (its own pace for each stretch of ground and hour), counts with it, for caution (marching to the lord) and for a strike, a hunt or the threat near a holding (marching to the target or the holding); 0 counts only those already close. The fight at a siege of a castle or town of yours (fight_odds, fight_side, relief_strength) does not use it, except at a camp the human player leads: there every order counts the same enemies; his caution and threat_besides still do. The engagement question says how long a fight would last and who could reach it in time" };

        public static Dictionary<string, ToolDef> All
        {
            get
            {
                lock (Gate)
                {
                    if (_all != null) return _all;
                    var all = new Dictionary<string, ToolDef>(StringComparer.OrdinalIgnoreCase);
                    Assembly asm = typeof(Library).Assembly;
                    foreach (string res in asm.GetManifestResourceNames().Where(r => r.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && r.Contains(".Tools.Library.")).OrderBy(r => r))
                    {
                        string json;
                        using (Stream s = asm.GetManifestResourceStream(res))
                        using (var sr = new StreamReader(s, Encoding.UTF8)) json = sr.ReadToEnd();
                        ToolDef d = ToolDef.FromJson(json, Path.GetFileNameWithoutExtension(res));
                        all[d.Name] = d;
                    }
                    return _all = all;
                }
            }
        }

        public static ToolDef Get(string name) => name != null && All.TryGetValue(name.Trim(), out ToolDef d) ? d : null;

        /// <summary>
        /// For the smoke test only: one of our tools swapped for another definition of the same name (null puts the shipped one back). Since
        /// 0.16 the checks written for the defend of 0.6 to 0.15 run on that definition, kept beside them, since what they test is the order
        /// engine's own rules (and it is what orders carried on from a save of before 0.16 run); the standard defend has its own.
        /// </summary>
        internal static void SwapForTest(string name, ToolDef def)
        {
            lock (Gate)
            {
                Dictionary<string, ToolDef> all = All;
                if (def != null) { all[name] = def; return; }
                _all = null;
            }
        }

        /// <summary>Every problem the checker found in the library (should be none).</summary>
        public static List<string> Problems() => All.Values.SelectMany(d => d.Problems.Select(p => d.Name + ": " + p)).ToList();

        /// <summary>The agent's library of orders, grouped as it reads them (written to tools.txt in the channel).</summary>
        public static string Text()
        {
            var sb = new StringBuilder();
            sb.AppendLine("ORDERS YOU CAN GIVE");
            sb.AppendLine();
            sb.AppendLine("Moves (one step; when it is done, the lord's next order starts, or he stands there or goes on guard, as below):");
            foreach (ToolDef d in All.Values.Where(x => x.Kind == "move").OrderBy(x => x.Name)) sb.AppendLine(d.Describe());
            sb.AppendLine("- **free**: the lord goes back to the game's own AI.");
            sb.AppendLine();
            sb.AppendLine("Tools (they keep a lord acting between your answers, and call you back when they need you):");
            foreach (ToolDef d in All.Values.Where(x => x.Kind == "tool").OrderBy(x => x.Name)) sb.AppendLine(d.Describe());
            sb.AppendLine();
            sb.AppendLine("Armies (order the army's leader; the leader's moves and tools move the whole army):");
            foreach (ToolDef d in All.Values.Where(x => x.Kind == "army").OrderBy(x => x.Name)) sb.AppendLine(d.Describe());
            sb.AppendLine("- **add** (lords): calls more lords into the leader's army, at the game's influence price. Lords too far away to be called yet are sent marching to join it (a join order each).");
            sb.AppendLine("- **release** (lords): lets lords go from the leader's army; they go back to the game's own AI. Without lords, release is the same as free.");
            sb.AppendLine("- **disband**: breaks up the leader's army. Its lords go on guard (see \"An order that is over\" below) unless you give them orders of their own; its leader keeps the order he holds.");
            sb.AppendLine("- **boost** (cohesion): buys cohesion for the leader's army with his clan's influence, as a player can on the army screen, at the price the game charges its own lords' armies "
                          + "(set by the lords in it; lords of the leader's own clan cost nothing). cohesion: how many points to buy (at most up to 100, the default). "
                          + "When his clan has too little influence it is refused, with how many points it can afford.");
            sb.AppendLine("- The game's own rules still hold: an army left idle (holding, or waiting at a friendly place) for about two days breaks up, and so does one whose cohesion falls below 30. "
                          + "Each of your armies' lines shows its cohesion, what it loses a day and the days before it breaks up.");
            sb.AppendLine();
            sb.AppendLine("Money:");
            sb.AppendLine("- **wages** (cap, or target \"none\" or \"game\"; lords): the most this lord's party may pay in wages a day, which decides whether he may recruit: a lord at his cap cannot, whatever his gold. "
                          + "cap: a number of denars a day; target \"none\": no cap; target \"game\": the game's own cap again, which it sets each day from the gold of his clan's leader. "
                          + "With lords, the same for those lords too. It does not pay anyone: each lord still pays his men from his own purse. Your cap stands until you change it or the campaign is loaded again.");
            sb.AppendLine("- **gift** (target, amount; keep): gives gold from this lord's own purse to another lord of your realm (target); any lord with gold can give, whether or not he leads a party (a clan's leader sitting in a holding can give too). "
                          + "A clan's gold is its leader's purse, which tops the clan's lords up and sets their wage caps each day: gold given to a poor clan's leader lets its lords recruit again, and gold given to a lord himself pays for his recruits now. "
                          + "amount: how many denars; keep: what the giver keeps at least (" + ToolDef.GiftKeep.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " when you give none), giving only what is above it. Given before the other orders of the same answer. "
                          + "A gift is no order for the giver: he keeps the order he holds. A then on a gift is the giver's next order, started as soon as the gift is made.");
            sb.AppendLine("- **grain** (target, amount; keep_days): sends grain from this lord's own inventory to another lord of your realm who leads a party (target). It leaves the giver at once and is with the other lord after the time a party of speed "
                          + ToolDef.Num(ToolDef.GrainSpeed) + " would need, day and night, along the way between the two as they stand when it is sent; the hour is fixed then, wherever they go, and no party carries it on the map. "
                          + "amount: how much grain; keep_days: the days of food the giver keeps for his own men (" + ToolDef.Num(ToolDef.GrainKeepDays) + " when you give none), all his food counted. Nothing is sent when he has less than that, when either of the two is inside a besieged castle or town, "
                          + "or when no way over land leads there; the answer says how much he has and could send. If the lord can't be given it when it is there (besieged by then, taken prisoner, without a party, no longer of your realm), it turns round and is back with the giver after the same time again. "
                          + "Each lord's page says how much grain he carries and what is on its way to him. It is no order for the giver, and a then on it works as on a gift.");
            sb.AppendLine("- **sell** (above, a tool): sends a lord to cash in his loot and prisoners.");
            sb.AppendLine();
            sb.AppendLine("Changing orders:");
            sb.AppendLine("- Give a lord a new order to replace the old one. Lords you do not mention keep their orders.");
            sb.AppendLine("- **adjust** (settings): changes only the numbers of a lord's current tool, keeping its state.");
            sb.AppendLine("- An answer with no orders is a valid answer: everything stands.");
            sb.AppendLine("- **then**: an order can carry a next order, started as soon as the first one finishes, e.g. gather, then relieve. It starts when the first one was carried out, also when a lord lost sight of the enemy it named for good; it does not when that order failed or was broken off (an army that broke up before it formed, a raid given up, a place lost).");
            sb.AppendLine("- **An order that is over** never hands its lord back to the game. His next order starts, or an order that ends with him standing leaves him there; otherwise he goes on guard: a defend order, with its usual numbers, at the nearest holding of yours that is not under siege, not one he has just given up, and would hold with him inside if an enemy marches on it (a village never does). You are told once, why his order ended and where he guards; with no such holding he holds where he is. The guard order is his own doing, marked so in your list of orders, and any order of yours replaces it. "
                          + "The same goes for a lord out of an army that a join, a gather or an add of yours brought him into, once it breaks up or its leader is lost (one message for all its lords), for a next order the game refuses, an order that could not be carried over a load, and a tool of yours stopped for being too slow.");
            sb.AppendLine();
            sb.AppendLine("An order that doesn't begin: when a lord has not set out some hours after his order (he is neither at what it names nor any nearer to it), when nobody a gathering or a siege waits for is there or on his way, or when a storm you allowed isn't being fought, you are told once, with what holds it as far as it is known. "
                          + "And you are told at once when a lord whom a gathering, a siege or an order of your own still waits for can't come any more, with why and until when the others wait. These orders all go on as they are.");
            sb.AppendLine();
            sb.AppendLine("Every move and tool also takes caution (default " + ToolDef.Num(Caution.Default) + "), danger_radius (default " + ToolDef.Num(DangerRadius.Default)
                          + ") and danger_hours (default " + ToolDef.Num(DangerHours.Default) + "): " + Caution.About + "; how close counts: " + DangerHours.About + ". Lords holding your orders do not flee by themselves: with caution 0 they stand, whatever comes.");
            sb.AppendLine("A lord who took shelter or keeps away by his caution comes out no sooner than " + ToolDef.Num(ComeOutHours) + " hours after he went, once the danger, looked at half as far ahead again, is under "
                          + ToolDef.Num(ComeOutShare * 10) + " tenths of his caution bar for your side outside, and no enemy marches on the place he is in. While that place is besieged he stays, until the odds let him go at the camp (at most his strike_below, "
                          + "0.75 for an order without one); then he attacks it. Afterwards his order goes on.");
            sb.AppendLine("A lord inside a castle or town that would not hold, even with him, against an enemy marching on it leaves before the siege begins, whatever his order: that order is over, and he goes on guard elsewhere. "
                          + "Not under defend or garrison, which have their own rules for it, nor when his order says he stays (stay_inside 1). One who only shelters there keeps his order and looks for a better shelter, or stays when none would hold. An enemy marches on a place once he has headed for it for 2 hours running, and until 6 hours after he stopped.");
            sb.AppendLine("Food: a lord holding your orders who runs low, once his food would last less than the trip and a day and a half, rides to the market he reaches soonest by road that has food for sale "
                          + "(a town not under siege, or a village not raided, of a realm not at war with yours; never one he has no way to), buys there at its gate as the game's lords buy food, keeping half his gold, "
                          + "and then takes up his order again. The game also buys food for a lord by itself when he enters or stands at a village or town, so a trip counts by his food before and after, whoever bought it. "
                          + "A trip that gets no closer for " + ToolDef.Num(FoodGiveUpHours) + " hours, or that ends at a market without his food having risen, is given up, and that market is left out for three days.");
            sb.AppendLine("A lord in a siege camp of yours does not leave it for food: you are told once when his food runs low, and again only after he has had more. One in shelter does not ride out for food either, and garrison with stay_inside 1 is never left, neither for food, nor for shelter, nor to help.");
            sb.AppendLine("And join_hours (default " + ToolDef.Num(JoinHours.Default) + "): " + JoinHours.About + ".");
            sb.AppendLine("And garrison_floor (default " + ToolDef.Num(GarrisonFloor.Default) + "): " + GarrisonFloor.About + ".");
            sb.AppendLine("Help in a fight comes before shelter, and shelter before food. Any lord of yours, whatever his order, a sheltering one too, rides with all haste to help a lord of yours or an ally's fighting in the field, at a siege camp or over a raid, "
                          + "when he can get there with time to spare (a fifth of the fight's hours left, at least an hour) before it ends by the game's battle rules (at most " + ToolDef.Num(MaxReliefHours) + " hours ahead), and your side there, with every lord who could be sent, "
                          + "is stronger than the enemies in the fight and every enemy lord and army in view who could join it by then (in a fight against bandits only their own kind's bands join). For a lord who comes out of a shelter the enemies he hides from count as well: when that tips it, he alone stays. "
                          + "Only a battle, a raid or a siege around him holds a lord back, and garrison with stay_inside 1.");
            sb.AppendLine("Who goes: lords with nothing pressing first (on defend, patrol, hold, recruit or reserve, on a tool of your own with \"recruit\" in its name, or left standing by an order that is over), nearest first, until your side there is "
                          + ToolDef.Num(ReliefEnough) + " times the enemy with those who could join (a bigger win costs fewer men). Lords on any other order, rest and garrison too, go only while your side there is under " + ToolDef.Num(ReliefWinBar) + " times the enemy, nearest first. "
                          + "Each lord is sent to one fight at a time, the one he would reach first of those where he is needed. No new rider goes when the fight, run ahead with each rider and each enemy who could join coming in at the hour he could get there, would be lost, or would be over before he gets there. "
                          + "A lord who has set out to attack an enemy together with another of yours is not called away; one who strikes alone, or still waits to strike, may be.");
            sb.AppendLine("An army rides whole, when its leader is sent; one still gathering its lords stays, but a lord still on his way to it may be sent, and rides on to it afterwards. Lords in a siege camp of yours are asked last: as many ride as it takes to bring your side to "
                          + ToolDef.Num(ReliefWinBar) + " times the enemy, and come back after the fight; its leader and his army stay. When that takes half of the camp's strength or more, all of it rides, the siege is given up, and each of its lords goes on guard after the fight. A camp whose leader can't be sent is never given up: less than half of its strength rides then, and only when that is enough for your side to win.");
            sb.AppendLine("He strikes the enemy side's leader. His order goes on once the fight is over, once he can no longer get there before it ends, or when he turns back. help_back_at (default " + ToolDef.Num(HelpBack.Default) + ", " + ToolDef.Num(HelpBack.Min) + " to " + ToolDef.Num(HelpBack.Max) + ", on every order): " + HelpBack.About + ".");
            return sb.ToString();
        }
    }
}
