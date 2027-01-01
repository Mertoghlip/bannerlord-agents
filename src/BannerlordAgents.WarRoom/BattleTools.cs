using System.Globalization;
using System.Text.Json.Nodes;
using BannerlordAgents.Common;
using BannerlordAgents.Routes;

namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// Two more questions the agent may ask inside its calls (0.7.4, Oct 20: battle time estimates both for siege battles
    /// and for field battles, and fixing the gap that a besieger sees so little of a relief coming):
    /// - battle_odds: how a battle would go and how long it would last, by the game's own battle rules (Common.GameBattle), between
    ///   lords of the realm and enemies it has seen, in the open or storming a castle or town (with the camp's preparation time
    ///   first), from the realm's own view file only: its own lords' men, strength, morale and Tactics; the enemy's men and
    ///   strength as seen; an enemy place's defenders where the realm's eyes reach; the enemy's morale run at full and lower, its leader as skilled as the realm's own (0.20.10).
    /// - roads_in: the roads into a holding from the castles and towns of the realms at war with the realm (who holds which place
    ///   the map shows anyone), found as the game finds ways: where they come together, a spot on each some hours out where a
    ///   watch gives warning, and which places feed it.
    /// Both say nothing the realm could not know.
    /// War room 0.22.0 (Nov 26, the tooling audit of run 20261125-2341-C2): a battle under way counts the enemies marching in and the named ones not yet in it, and the
    /// realm's named lords by road, with the order delay for those whose orders do not take them there yet, leaving out those who cannot come (item 4); the muster times
    /// lords by road (item 5); a forecast before a battle shows the enemy's measured edge once the realm has fought it enough (item 9); a storm question with nothing under
    /// way at the place answers that storm (item 18); the totals count only those who arrive before the end (item 23); a siege under way is reckoned from its own clock
    /// (item 28); a lord riding in an army, a prisoner or a lord with no party is said so (item 30).
    /// </summary>
    internal sealed partial class RouteTool
    {
        public const string OddsName = "battle_odds", RoadsName = "roads_in";

        public static JsonObject OddsDefinition() => new JsonObject
        {
            ["name"] = OddsName,
            ["description"] = "How a battle would go and how long it would last, by the game's own battle rules: your lords or armies against enemies your report shows, in the open, "
                              + "or storming a castle or town (with how long the siege camp's preparations would take first, or, for a siege under way, its own clock as the place's page shows it). "
                              + "It gives each side's blows a round, the losses an hour, "
                              + "who wins, how (all down, morale broken, or a retreat, which only a battle in the open has), in how long, and with how many left; the enemy's morale you cannot see, "
                              + "so it is run at full and lower, and its leader is taken to be as skilled as your lords. Once your realm has fought 5 battles or more against an enemy realm, "
                              + "it also gives your losses at how hard that realm's blows have landed in them. "
                              + "It runs every way the battle could go and names the best and the worst for you: nobody else joining; the lords seen marching in joining, each as he arrives or theirs all at once when the last of them is there; "
                              + "and everyone your realm sees or saw in the last three days who could reach it by road before it ends, marching there or not (a realm's lords go to defend a besieged holding of theirs), the same two ways. "
                              + "Lords who would arrive after it ends are named apart and left out of its numbers. "
                              + "Only lords inside a castle or town defend behind its walls: a relief from outside that joins a storm turns it into a battle outside the walls, where the walls no longer count "
                              + "for anyone, the garrison included; the place still leads that side, so it has no leader's edge and the lords' own captain bonuses do not count. "
                              + "With how = strike and at one of your castles or towns under siege while the camp is not storming, it reckons your named lords, gathered, striking the siege camp together, "
                              + "led by the first of them to arrive, the garrison coming out beside them by the game's rule; the muster question says who can be there by when. "
                              + "When a battle is under way at the place, or (no place given) lords you name are already in one, it runs that battle on from now at the rates measured in it: first as it stands, "
                              + "then with the joiners: enemies seen marching to it (at an enemy castle or town, every enemy who could reach it, as for a storm) and the enemies you name, by road from where your realm saw them; your lords you name, by road, those whose orders do not "
                              + "take them there yet only after your order would land. Lords who cannot come (in another fight, shut in a besieged place, prisoners) are named and left out.",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["ours"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = "Ids in [brackets] of your lords or armies who would fight together." },
                    ["theirs"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = "Ids of enemy lords or armies your report shows (leave empty for a storm of a castle or town with no lord outside)." },
                    ["at"] = new JsonObject { ["type"] = "string", ["description"] = "Optional: a castle or town. An enemy one: your lords storm it. One of yours: their lords storm it; those of your lords inside it defend with its garrison behind the walls, those outside come as a relief, and the first to join turns the storm into a battle outside the walls." },
                    ["how"] = new JsonObject { ["type"] = "string", ["description"] = "Optional, with at one of your castles or towns that enemies (theirs) besiege: strike = your lords in ours, gathered, attack the siege camp together, all at once, by the rules of a battle in the open; the garrison and your lords inside come out to join once they and yours are more than 1.5 times the camp. Without it, their storm of the place is reckoned." }
                },
                ["required"] = new JsonArray("ours")
            }
        };

        public const string MusterName = "muster";

        /// <summary>War room 0.20.7 (Nov 25): who of the realm's lords can be at a place by when, and the strength gathered there by each hour (run 20261125-0020-C2: the agent never weighed gathering everything against Lorgath's camp with the right numbers).</summary>
        public static JsonObject MusterDefinition() => new JsonObject
        {
            ["name"] = MusterName,
            ["description"] = "Who of your lords and armies could be at a place by when: each one's hours to it by the way the game would march, at its own pace, sorted, "
                              + "and the strength you could have gathered there within 12, 24, 48 and 72 hours. Ask it before deciding whether you can beat an enemy army where it stands, "
                              + "then ask battle_odds with the lords who arrive in time (how = strike for a siege camp at one of your places).",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["at"] = new JsonObject { ["type"] = "string", ["description"] = "The id in [brackets] of a castle, town or village (any realm's), or of a lord or army your report shows." },
                    ["lords"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = "Optional: only these lords or armies of yours (default: all in the field)." },
                    ["hours"] = new JsonObject { ["type"] = "number", ["description"] = "Optional: list those who arrive within this many hours (default 72, from 6 to 240)." }
                },
                ["required"] = new JsonArray("at")
            }
        };

        public string Muster(JsonObject args)
        {
            JsonObject view = ReadView();
            if (view == null) return "Your realm's view is not ready yet; ask again in a moment.";
            string at = Str(args["at"])?.Trim().Trim('[', ']');
            if (string.IsNullOrEmpty(at)) return "Name the place or lord in at.";
            double within = args["hours"] is JsonValue hv && hv.TryGetValue(out double hd) ? Math.Max(6, Math.Min(240, hd)) : 72;
            var own = (view["own"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().ToList();
            IEnumerable<JsonObject> Arr(string k) => (view[k] as JsonArray ?? new JsonArray()).OfType<JsonObject>();
            JsonObject spot = Arr("holdings").Concat(Arr("frontier")).Concat(Arr("enemy_holdings")).Concat(own).Concat(Arr("seen")).Concat(Arr("last_seen"))
                .FirstOrDefault(o => Eq(Str(o["id"]), at) || Eq(Str(o["lord"]), at));
            float px, py;
            string spotName;
            if (spot != null && spot["x"] is JsonValue) { px = F(spot["x"]); py = F(spot["y"]); spotName = Str(spot["name"]) ?? at; GateOf(_root, (string)view["map"], at, ref px, ref py); }
            else
            {
                // any castle, town or village on the map, as the way question knows them
                WalkMap wm = MapFor(_root, (string)view["map"]);
                Place pl = wm?.Places.FirstOrDefault(p => Eq(p.Id, at));
                if (pl == null) return "Your realm knows no place or lord by the id " + at + ".";
                px = pl.Gx != 0 || pl.Gy != 0 ? pl.Gx : pl.X; py = pl.Gx != 0 || pl.Gy != 0 ? pl.Gy : pl.Y; spotName = pl.Name;
            }
            var only = (args["lords"] as JsonArray)?.Select(Str).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim().Trim('[', ']')).ToList();
            var notes = new List<string>();
            if (only != null)
                foreach (string q in only.Where(q => !own.Any(o => Eq(q, Str(o["lord"])) || Eq(q, Str(o["id"])))))
                    notes.Add("(" + (NotInField(q, own, out _) ?? q + ": no lord or army of yours by that id") + ".)");
            // war room 0.22.0 (item 5): by road, timed by the march clock; only lords whose straight line could fall inside the bands are routed (a road is never shorter)
            double cap = Math.Max(within, 72);
            bool anyStraight = false;
            var rows = new List<(string Name, string Id, double Men, double Str, double Hours, string Doing)>();
            var noWay = new List<string>();
            foreach (JsonObject o in own)
            {
                string id = Str(o["lord"]) ?? Str(o["id"]);
                if (only != null && only.Count > 0 && !only.Any(q => Eq(q, id) || Eq(q, Str(o["id"])))) continue;
                double men = I(o["army_men"]) > 0 ? I(o["army_men"]) : I(o["men"]);
                double str = F(o["army_strength"]) > 0 ? F(o["army_strength"]) : F(o["strength"]);
                double h = OwnRoadHours(_root, view, o, px, py, cap, out bool byRoad);
                if (!byRoad) anyStraight = true;
                if (double.IsNaN(h)) { noWay.Add(Str(o["name"]) + " [" + id + "]"); continue; }
                rows.Add((Str(o["name"]), id, men, str, h, Str(o["doing"])));
            }
            rows = rows.OrderBy(r => r.Hours).ToList();
            var lines = new List<string> { "MUSTER AT " + spotName + " [" + at + "]: who could be there by when (each " + (anyStraight ? "in a straight line at its own pace, since the map is not ready; by road it is longer" : "by the way the game would march, at its own pace") + ")" };
            lines.AddRange(notes);
            foreach (var r in rows.Where(r => r.Hours <= within))
                lines.Add("- " + r.Name + " [" + r.Id + "]: " + Words.N(r.Men) + " men, strength " + Words.N(r.Str) + ", about " + Words.N(Math.Max(0, Math.Round(r.Hours))) + " hours" + (string.IsNullOrEmpty(r.Doing) ? "" : " (" + r.Doing + ")"));
            if (!rows.Any(r => r.Hours <= within)) lines.Add("- Nobody of yours could be there within " + Words.N(within) + " hours.");
            foreach (double h in new[] { 12.0, 24, 48, 72 })
            {
                var by = rows.Where(r => r.Hours <= h).ToList();
                lines.Add("- Gathered within " + Words.N(h) + " hours: " + by.Count + " lords and armies, " + Words.N(by.Sum(r => r.Men)) + " men, strength " + Words.N(by.Sum(r => r.Str)) + ".");
            }
            if (noWay.Count > 0) lines.Add("- No way over land to it: " + string.Join(", ", noWay) + ".");
            lines.Add("- All your lords and armies in the field: " + (rows.Count + noWay.Count) + ", strength " + Words.N(rows.Sum(r => r.Str)) + ". Lords marching alone can be caught on the way: gather where the enemy is not, or march them as one army.");
            Log(new { at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), campaign = _campaign, realm = _realm, poke = _poke, call = _call, tool = MusterName, place = at, lines });
            return string.Join("\n", lines);
        }

        public static JsonObject RoadsDefinition() => new JsonObject
        {
            ["name"] = RoadsName,
            ["description"] = "The roads into a holding from the castles and towns of the realms at war with you, found as the game finds ways: where they come together on the "
                              + "way in, a spot [pX_Y] on each road some hours out where a watch (the watch order) would see a relief coming, how many hours of warning that spot "
                              + "gives at a lone lord's pace and at an army's, and which of their places each road serves.",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["to"] = new JsonObject { ["type"] = "string", ["description"] = "The id in [brackets] of a holding." },
                    ["hours_out"] = new JsonObject { ["type"] = "number", ["description"] = "Optional: how many hours of a lone lord's march before the walls the watch spots should stand (default 12, from 3 to 48)." }
                },
                ["required"] = new JsonArray("to")
            }
        };

        // ---------- battle odds ----------

        private sealed class Force
        {
            public string Id, Name;
            public double Men, Strength;
            public float Morale = -1, Tactics;
            /// <summary>Where it stands and its pace (0.20.4: a lord of ours outside a place under storm comes as a relief).</summary>
            public double X, Y, Pace;
            /// <summary>Its leader's captain bonus in its strength (war room 0.20.10): under a holding's lead the troops fight without it.</summary>
            public float Captain;
            public string PartyId;
            /// <summary>Its strength without its own leader's captain bonus, as when it fights under a holding.</summary>
            public double UnderPlace => Captain > 0 ? Strength / (1 + Captain) : Strength;
            /// <summary>Its men by troop power (war room 0.23.3, Common.TroopSpread; the view's "spread", the army's for an army).</summary>
            public float[] Spread;
            /// <summary>Its parties' traits for the commanders' perks (war room 0.23.4, Common.ForceTraits; the view's "traits", as the realm sees them).</summary>
            public List<float[]> Traits;
            /// <summary>Its line in the view file (war room 0.22.0: its order's march, the place it is in, its road hours).</summary>
            public JsonObject View;
        }

        /// <summary>
        /// The advantage of an enemy leader the realm cannot see (war room 0.20.10, Nov 25): 1 + 0.001 x the median Tactics of the realm's own lords.
        /// Was 1, none, as if every enemy army were led by nobody: in run 20261125-1457-C2's two lost battles Dol Guldur's army fought at 1.33.
        /// </summary>
        private static float UnseenEdge(JsonObject view)
        {
            List<float> t = (view["own"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().Select(o => F(o["tactics"])).Where(x => x > 0).OrderBy(x => x).ToList();
            return t.Count == 0 ? 1f : 1f + 0.001f * (float)t[t.Count / 2];
        }

        public string Odds(JsonObject args)
        {
            JsonObject view = ReadView();
            if (view == null) return "Your realm's view is not ready yet; ask again in a moment.";
            double now = Num(view["hours"]);
            RecordEdge(EdgeFile, view);
            List<string> oursQ = (args["ours"] as JsonArray)?.Select(Str).Where(s => !string.IsNullOrWhiteSpace(s)).ToList() ?? new List<string>();
            List<string> theirsQ = (args["theirs"] as JsonArray)?.Select(Str).Where(s => !string.IsNullOrWhiteSpace(s)).ToList() ?? new List<string>();
            string atQ = Str(args["at"])?.Trim().Trim('[', ']');
            string howQ = Str(args["how"])?.Trim().ToLowerInvariant();
            bool strike = howQ == "strike" || howQ == "strike_camp";
            // war room 0.20.7 (Nov 25): every force named on either side, so the lords seen marching to the place never count it a second time (run 20261125-0020-C2:
            // Lorgath's army, named as the besieger, was added again as a joiner, "22,640 of the besiegers' 11,478 still standing")
            var counted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var own = (view["own"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().ToList();
            var enemies = (view["seen"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().Concat((view["last_seen"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()).ToList();
            var lines = new List<string>();
            var ours = new List<Force>();
            bool human = false;
            Force OwnForce(JsonObject o)
            {
                double men = I(o["army_men"]) > 0 ? I(o["army_men"]) : I(o["men"]);
                double str = F(o["army_strength"]) > 0 ? F(o["army_strength"]) : F(o["strength"]);
                return new Force { Id = Str(o["lord"]) ?? Str(o["id"]), Name = Str(o["name"]), Men = men, Strength = str, Morale = o["morale"] is JsonValue ? F(o["morale"]) : -1, Tactics = F(o["tactics"]),
                                   X = F(o["x"]), Y = F(o["y"]), Pace = F(o["pace"]), Captain = F(o["captain"]), PartyId = Str(o["id"]), View = o, Spread = Sp(o["spread"]), Traits = Tr(o["traits"]) };
            }
            foreach (string q in oursQ)
            {
                string id = q.Trim().Trim('[', ']');
                JsonObject o = own.FirstOrDefault(x => Eq(Str(x["id"]), id) || Eq(Str(x["lord"]), id));
                if (o == null)
                {
                    // war room 0.22.0 (item 30): a lord riding in an army is counted with it; a prisoner or a lord with no party is said so
                    string why = NotInField(id, own, out JsonObject armyOf);
                    if (armyOf != null && !ours.Any(f => Eq(f.PartyId, Str(armyOf["id"])))) { o = armyOf; lines.Add("(" + why + ".)"); }
                    else { lines.Add("(" + (why ?? q + ": no lord or army of yours by that id") + ".)"); continue; }
                    if (Str(o["id"]) != null && counted.Contains(Str(o["id"]))) continue;
                }
                ours.Add(OwnForce(o));
                if (Str(o["id"]) != null) counted.Add(Str(o["id"]));
                if (Str(o["lord"]) != null) counted.Add(Str(o["lord"]));
                if (InPerson(o)) human = true;
            }
            var theirs = new List<Force>();
            foreach (string q in theirsQ)
            {
                string id = q.Trim().Trim('[', ']');
                JsonObject o = enemies.FirstOrDefault(x => Eq(Str(x["id"]), id) || Eq(Str(x["lord"]), id));
                if (o == null) { lines.Add("(" + q + ": your realm has seen no enemy by that id.)"); continue; }
                double men = I(o["army_men"]) > 0 ? I(o["army_men"]) : I(o["men"]);
                theirs.Add(new Force { Id = Str(o["lord"]) ?? Str(o["id"]), Name = Str(o["name"]), Men = men, Strength = F(o["strength"]), X = F(o["x"]), Y = F(o["y"]), PartyId = Str(o["id"]), View = o, Spread = Sp(o["spread"]), Traits = Tr(o["traits"]) });
                if (Str(o["id"]) != null) counted.Add(Str(o["id"]));
                if (Str(o["lord"]) != null) counted.Add(Str(o["lord"]));
                if (InPerson(o)) human = true;
            }
            if (ours.Count == 0) return string.Join("\n", lines.Prepend("Name at least one of your lords or armies in ours."));
            // a storm: an enemy place your lords would storm, or one of yours their lords would storm
            JsonObject enemyPlace = atQ == null ? null : (view["frontier"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().FirstOrDefault(h => Eq(Str(h["id"]), atQ));
            JsonObject ownPlace = atQ == null ? null : (view["holdings"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().FirstOrDefault(h => Eq(Str(h["id"]), atQ));
            if (atQ != null && enemyPlace == null && ownPlace == null) lines.Add("(" + atQ + ": not a castle or town of yours, nor an enemy one near your lands; reckoned as a battle in the open.)");
            // Dec 7 (KNOWN-FAULTS 16, Erebor under siege five times: "Name the enemies in theirs, or a castle or town in at." to an agent that had named one): one of your
            // besieged castles or towns named alone takes its siege camp as theirs, the enemy lords and armies your realm sees besieging it
            if (theirs.Count == 0 && theirsQ.Count == 0 && ownPlace != null)
            {
                foreach (JsonObject o in (view["seen"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                {
                    if (Str(o["relation"]) != "enemy" || !Eq(Str(o["toward"]), atQ) || !(Str(o["doing"]) ?? "").StartsWith("besieging", StringComparison.OrdinalIgnoreCase)) continue;
                    if ((Str(o["id"]) != null && counted.Contains(Str(o["id"]))) || (Str(o["lord"]) != null && counted.Contains(Str(o["lord"])))) continue;
                    double men = I(o["army_men"]) > 0 ? I(o["army_men"]) : I(o["men"]);
                    if (men <= 0) continue;
                    theirs.Add(new Force { Id = Str(o["lord"]) ?? Str(o["id"]), Name = Str(o["name"]), Men = men, Strength = F(o["strength"]), X = F(o["x"]), Y = F(o["y"]), PartyId = Str(o["id"]), View = o, Spread = Sp(o["spread"]), Traits = Tr(o["traits"]) });
                    if (Str(o["id"]) != null) counted.Add(Str(o["id"]));
                    if (Str(o["lord"]) != null) counted.Add(Str(o["lord"]));
                    if (InPerson(o)) human = true;
                }
                if (theirs.Count > 0)
                    lines.Add("(theirs: the siege camp at " + Str(ownPlace["name"]) + ", as your realm sees it: " + string.Join(", ", theirs.Select(f => f.Name + " [" + f.Id + "]")) + ".)");
            }
            float unseenEdge = UnseenEdge(view);
            // war room 0.20.10: the enemy's side gets its unseen leader's edge (UnseenEdge), and its morale is run at full and lower (GameBattle.ByUnseenMorale)
            BattleSide Side(List<Force> fs, bool known, Force lead = null)
            {
                double men = fs.Sum(f => f.Men), str = fs.Sum(f => f.Strength);
                double morale = known ? fs.Sum(f => (f.Morale >= 0 ? f.Morale : 50) * f.Men) / Math.Max(1, men) : 100;
                lead = lead ?? fs.OrderByDescending(f => f.Men).FirstOrDefault();
                return new BattleSide { Men = men, Power = men > 0 ? (float)(str / men) : 1f, Advantage = known ? 1f + (lead != null ? 0.001f * lead.Tactics : 0f) : unseenEdge, Morale = (float)morale,
                                        Spread = TroopSpread.Combine(fs.Select(f => (f.Spread, f.Men, f.Strength))), Forces = ForceTraits.Join(fs.Select(f => (f.Traits, f.Men))) };
            }
            // war room 0.20.10 (Nov 25): a battle the realm's lords are already in, or one under way at the place asked about, is run on from now, as measured
            // (run 20261125-1457-C2: two days into the battle at Lasgalor the question re-reckoned a fresh one from the named lords and kept saying they would win)
            // war room 0.22.0 (item 18): a question about a castle or town with nothing under way there is about that storm, not a named lord's fight elsewhere
            bool placeAsked = enemyPlace != null || ownPlace != null;
            JsonObject under = UnderWay(view, ours, theirs, atQ, placeAsked);
            if (under != null) return UnderWayOdds(view, under, ours, theirs, now, unseenEdge, lines, human, oursQ, theirsQ, atQ);
            if (placeAsked) foreach (string other in OtherFights(view, ours)) lines.Add("(" + other + ")");
            string Names(List<Force> fs) => fs.Count == 0 ? "none" : string.Join(", ", fs.Select(f => f.Name + " [" + f.Id + "]"));
            BattleSide mine = Side(ours, true);
            if (strike && (ownPlace == null || theirs.Count == 0))
                lines.Add("(how = strike needs at = one of your castles or towns and the besiegers in theirs; reckoned as asked otherwise.)");
            string theirRealm = RealmOfForces(enemies, theirs.Select(f => f.PartyId ?? f.Id));
            if (strike && ownPlace != null && theirs.Count > 0)
            {
                // war room 0.20.7: your named lords, gathered, attack the siege camp together: a battle outside the walls by the field rule (the game's SiegeOutside),
                // the garrison and your lords inside coming out beside them once they and yours are more than 1.5 times the camp (the game's sally beside a relief)
                double cx = F(ownPlace["x"]), cy = F(ownPlace["y"]);
                float gx = (float)cx, gy = (float)cy;
                GateOf(_root, (string)view["map"], atQ, ref gx, ref gy);
                double px = gx, py = gy;
                // war room 0.22.3: a lord inside stands at its gate
                var inside = ours.Where(f => Math.Sqrt((f.X - px) * (f.X - px) + (f.Y - py) * (f.Y - py)) <= 1.5 || Math.Sqrt((f.X - cx) * (f.X - cx) + (f.Y - cy) * (f.Y - cy)) <= 1.5).ToList();
                var strikers = ours.Except(inside).ToList();
                if (strikers.Count == 0) return string.Join("\n", lines.Append("Name at least one lord of yours outside " + Str(ownPlace["name"]) + " to strike its siege camp."));
                double gMen = Math.Max(0, I(ownPlace["garrison"])) + Math.Max(0, I(ownPlace["militia"])) + inside.Sum(f => f.Men);
                double gStr = Math.Max(0, F(ownPlace["defence"])) + inside.Sum(f => f.UnderPlace);
                double campStr = theirs.Sum(f => f.Strength), strikeStr = strikers.Sum(f => f.Strength);
                bool sally = strikeStr + gStr > 1.5 * campStr;
                var side = new List<Force>(strikers);
                if (sally && gMen > 0)
                    side.Add(new Force { Id = atQ, Name = "the garrison" + (inside.Count > 0 ? " and " + Names(inside) : ""), Men = gMen, Strength = gStr, Morale = 50,
                                         Spread = TroopSpread.Combine(inside.Select(f => (f.Spread, f.Men, f.UnderPlace)).Prepend((Sp(ownPlace["defence_spread"]), gMen - inside.Sum(f => f.Men), Math.Max(0, F(ownPlace["defence"]))))),
                                         Traits = ForceTraits.Join(inside.Select(f => (f.Traits, f.Men)).Prepend((Tr(ownPlace["defence_traits"]), gMen - inside.Sum(f => f.Men)))) });
                // war room 0.20.10: the strike is led by the first of yours to reach the camp (the game's side leader is the party that begins the battle), not the biggest
                Force first = strikers.OrderBy(f => Math.Sqrt((f.X - px) * (f.X - px) + (f.Y - py) * (f.Y - py)) / (f.Pace > 0 ? f.Pace : 2.8)).First();
                BattleSide us = Side(side, true, first);
                BattleSide camp = Side(theirs, false);
                // war room 0.23.1 (Nov 30): every way it could go. Your realm's and allies' lords marching there join you as each arrives; the enemy's marching
                // there, and every enemy lord who could reach the camp before the fight ends, join the camp, each as he arrives or all at once
                var sOurs = new List<Comes>(); var sMarch = new List<Comes>();
                foreach ((Comes c, bool enemy) in Marchers(view, atQ, now, counted)) { c.J.Attackers = !enemy; (enemy ? sMarch : sOurs).Add(c); Count(counted, c); }
                // war room 0.23.2: everyone who could come within the run ahead's 5 days; each run decides who is in time, as its length follows them
                var sCould = new List<Comes>(sMarch);
                var sFighting = new List<string>();
                foreach (Comer c in DefendingComers(view, atQ, (float)px, (float)py, now, counted, GameBattle.BattleHorizon, sFighting)) sCould.Add(FromComer(c, false));
                var sMine = new HashSet<string>(strikers.Concat(inside).SelectMany(f => new[] { f.Id, f.PartyId }).Where(x => x != null), StringComparer.OrdinalIgnoreCase);
                foreach (Comes c in sOurs) Count(sMine, c);
                List<Comes> sOwn = OwnCould(view, (float)px, (float)py, atQ, sMine, GameBattle.BattleHorizon, true, false);
                GameBattle.StrikesPerRound(false, false, 1f, us.Men, camp.Men, out double ssA, out double ssD);
                BattleOutcome sFirst = GameBattle.ByUnseenMorale("siege_outside", false, 1f, us, camp, false)[1];
                lines.Insert(0, "BATTLE ODDS: " + Names(strikers) + " strike the siege camp of " + Names(theirs) + " at your " + Str(ownPlace["name"]) + " [" + atQ + "], all together, in the open");
                lines.Add("- Yours, gathered and striking at once: " + Words.N(strikers.Sum(f => f.Men)) + " men, strength " + Words.N(strikeStr) + "; the camp: " + Words.N(camp.Men) + " men, strength " + Words.N(campStr) + ".");
                lines.Add(sally ? "- The garrison" + (inside.Count > 0 ? " and your lords inside" : "") + " (" + Words.N(gMen) + " men, strength " + Words.N(gStr) + ") come out to join you: you and they are more than 1.5 times the camp (the game's rule)."
                                : "- The garrison" + (inside.Count > 0 ? " and your lords inside" : "") + " (" + Words.N(gMen) + " men, strength " + Words.N(gStr) + ") stay inside: you and they are not more than 1.5 times the camp (the game's rule).");
                // war room 0.22.0 (item 28): the siege's own clock, as the place's page shows it
                string sclock = SiegeClockOf(atQ);
                if (sclock != null) lines.Add("- The siege's own clock, as your place's page shows it: " + sclock + ". A strike must land before the camp storms; once it storms, each lord who comes joins the defenders as he arrives.");
                lines.Add("- In the open: two rounds an hour, each side's blows growing with its own men: yours " + ssA + " a round, the camp's " + ssD + ". At first you lose about "
                          + Words.N(sFirst.AttackerLossPerHour) + " men an hour, the camp about " + Words.N(sFirst.DefenderLossPerHour) + ".");
                lines.Add("- Led by " + first.Name + ", the first of yours to reach the camp (a side's leader is the party that begins its battle; his Tactics give your side its edge). The camp's leader is taken to be as skilled as your lords.");
                lines.AddRange(sFighting);   // KNOWN-FAULTS 46
                lines.AddRange(AllWays("siege_outside", false, 1f, us, camp, false, true, false, sOurs, sOwn, sMarch, sCould, "you", "the besiegers", "your", "the besiegers'", out Way sWorst, out Way sBest));
                lines.Add("- In a battle outside the walls neither side can retreat: it ends when one side is down or breaks.");
                string sEdge = EdgeLine(theirRealm, now, hit => LossShare("siege_outside", false, 1f, us, Hit(camp, hit), false, sWorst.Js, true, sWorst.ATot, sWorst.AWay, sWorst.DWay));
                if (sEdge != null) lines.Add(sEdge);
                if (sBest.O.Winner == "attackers") lines.Add(TakingsLine(view, sBest.DTot - sBest.O.DefendersLeft) + Inway(sBest));
                lines.Add("- This reckons your lords already gathered and striking together while the camp is not storming. Once the camp storms the place, a strike together cannot happen: "
                          + "each lord who comes joins the defenders under the castle as he arrives, with no leader's edge and none of his own captain's bonus (ask again then: it reckons that). "
                          + "Lords marching one by one arrive and fight one by one: gather them first (the muster question says who can be where by when).");
                if (human) lines.Add(HumanNote);
                Log(new { at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), campaign = _campaign, realm = _realm, poke = _poke, call = _call, tool = OddsName, how = "strike", ours = oursQ, theirs = theirsQ, place = atQ, lines });
                return string.Join("\n", lines);
            }
            if (enemyPlace != null || (ownPlace != null && theirs.Count > 0))
            {
                bool weStorm = enemyPlace != null;
                JsonObject place = weStorm ? enemyPlace : ownPlace;
                int garrison = I(place["garrison"]), militia = I(place["militia"]);
                if (weStorm && garrison < 0) return string.Join("\n", lines.Append("Your realm cannot see " + Str(place["name"]) + "'s garrison now: send a lord near it first."));
                // the defenders: its garrison and militia, with (an enemy place) the lords seen inside folded into their strength, or (yours)
                // your lords inside it already and the lords you name, who would shelter there
                double defMen = Math.Max(0, garrison) + Math.Max(0, militia);
                double defStr = F(place["defence"]);
                // war room 0.20.4: only your lords inside the place defend behind its walls; one outside comes as a relief, and the first to join the storm turns it
                // into a battle outside the walls (the game's MapEvent.AddInvolvedParty), where the walls count for nobody (Nov 24: Gaín's relief of Goblin Town)
                var inside = new List<Force>();
                var outside = new List<(Force F, double At, bool ByRoad)>();
                if (!weStorm)
                {
                    double cx = F(place["x"]), cy = F(place["y"]);
                    float gx = (float)cx, gy = (float)cy;
                    GateOf(_root, (string)view["map"], atQ, ref gx, ref gy);
                    double px = gx, py = gy;
                    foreach (Force f in ours)
                    {
                        double d = Math.Sqrt((f.X - px) * (f.X - px) + (f.Y - py) * (f.Y - py));
                        // war room 0.22.3: a lord inside stands at its gate; a relief marches to the gate
                        if (d <= 1.5 || Math.Sqrt((f.X - cx) * (f.X - cx) + (f.Y - cy) * (f.Y - cy)) <= 1.5) { inside.Add(f); continue; }
                        // war room 0.22.0 (item 5): a relief's hours by road at its pace
                        double h;
                        bool byRoad = false;
                        if (f.View != null) h = OwnRoadHours(_root, view, f.View, (float)px, (float)py, double.NaN, out byRoad);
                        else h = d / (f.Pace > 0 ? f.Pace : 2.8);
                        if (double.IsNaN(h)) { lines.Add("(" + f.Name + " has no way over land to " + Str(place["name"]) + ": left out.)"); continue; }
                        outside.Add((f, h, byRoad));
                    }
                    defMen += inside.Sum(f => f.Men);
                    defStr += inside.Sum(f => f.UnderPlace);
                }
                BattleSide besiegers = weStorm ? mine : Side(theirs, false);
                var walls = new BattleSide { Men = defMen, Power = defMen > 0 ? (float)(defStr / defMen) : 1f, Advantage = 1f, Morale = weStorm ? 50 : mine.Morale, Walls = true, LedByPlace = true,
                                             Spread = TroopSpread.Combine(inside.Select(f => (f.Spread, f.Men, f.UnderPlace)).Prepend((Sp(place["defence_spread"]), Math.Max(0, garrison) + Math.Max(0, militia), F(place["defence"])))),
                                             Forces = ForceTraits.Join(inside.Select(f => (f.Traits, f.Men)).Prepend((Tr(place["defence_traits"]), Math.Max(0, garrison) + Math.Max(0, militia)))) };
                int level = Math.Max(1, I(place["wall_level"]));
                float worth = (float)((4.0 + level) / (1 + 0.25 + 0.16));   // the walls' worth once the first engine, a ram, is built
                besiegers.Advantage -= 0.1f;                               // the game's siege attackers' -0.1
                bool town = Str(place["kind"]) == "town";
                // war room 0.23.1 (Nov 30): every way it could go. Your side: your realm's and allies' lords marching there, and (their storm of yours) your lords outside
                // coming as a relief, each as he arrives. Theirs: the enemy lords marching there, and every enemy lord in view or seen in the last three days who could
                // reach it before the storm would end (a realm's lords go to defend a besieged holding of theirs, seen marching there or not; at your place, the
                // besiegers' realm's lords come to their siege), each as he arrives or all at once
                (float X, float Y) gate = PlaceGate(view, atQ, place);
                var wOurs = new List<Comes>(); var wMarch = new List<Comes>();
                foreach ((Comes c, bool enemy) in Marchers(view, atQ, now, counted))
                {
                    c.J.Attackers = weStorm ? !enemy : enemy;
                    (enemy ? wMarch : wOurs).Add(c);
                    Count(counted, c);
                }
                // war room 0.20.10: lords who come to relieve it fight under the place: their own captain's bonus does not count, and they bring their own morale
                foreach ((Force f, double at, bool _) in outside)
                    wOurs.Add(new Comes { J = new BattleJoiner { Attackers = false, Men = f.Men, At = at, Power = f.Men > 0 ? (float)(f.UnderPlace / f.Men) : 0, Morale = f.Morale, Spread = f.Spread, Forces = f.Traits },
                                          Name = f.Name + " [" + f.Id + "] (in about " + Words.N(Math.Max(1, Math.Round(at))) + " hours)", Id = f.PartyId, Lord = f.Id });
                // war room 0.23.0: those who could come before the storm would end if they did not, up to 30 days (Caras Laerolin's ran 194 hours)
                BattleOutcome alone0 = GameBattle.Run("siege", town, worth, Copy(besiegers), Copy(walls), wOurs.Select(c => c.J));
                double comersCap = double.IsNaN(alone0.Hours) ? GameBattle.StormHorizon : Math.Max(24 * 5, alone0.Hours);
                var wCould = new List<Comes>();
                var wFighting = new List<string>();
                foreach (Comer c in DefendingComers(view, atQ, gate.X, gate.Y, now, counted, comersCap, wFighting))
                {
                    Comes cc = FromComer(c, !weStorm);
                    (c.Marching ? wMarch : wCould).Add(cc);
                }
                wCould.InsertRange(0, wMarch);
                BattleOutcome bare0 = GameBattle.ByUnseenMorale("siege", town, worth, besiegers, walls, !weStorm)[1];
                double prep = 24.0 * 48 / Math.Sqrt(Math.Max(1, besiegers.Men)), ram = 24.0 * 12 / Math.Sqrt(Math.Max(1, besiegers.Men));
                GameBattle.StrikesPerRound(true, town, worth, besiegers.Men, walls.Men, out double sA, out double sD);
                lines.Insert(0, "BATTLE ODDS: " + (weStorm ? Names(ours) + " storming " : Names(theirs) + " storming your ") + Str(place["name"]) + " [" + atQ + "]");
                lines.Add("- Besiegers: " + Words.N(besiegers.Men) + " men, strength " + Words.N(besiegers.Men * besiegers.Power) + "; defenders: " + Words.N(walls.Men) + " (garrison " + Math.Max(0, garrison)
                          + ", militia " + Math.Max(0, militia) + (weStorm || inside.Count == 0 ? "" : ", and your lords inside: " + Names(inside)) + "), strength " + Words.N(walls.Men * walls.Power) + ", behind walls of level " + level + ".");
                if (outside.Count > 0)
                    lines.Add("- Outside the walls: " + Names(outside.Select(x => x.F).ToList()) + ". They come as a relief, the first in about " + Words.N(Math.Max(1, Math.Round(outside.Min(x => x.At))))
                              + " hours (" + (outside.All(x => x.ByRoad) ? "by the way the game would march, at each one's pace" : "in a straight line at its pace; by road it is longer") + "). Only lords already inside defend behind the walls.");
                // war room 0.22.0 (item 28): a siege under way by its own clock (the place's page), not as if the camp had just arrived
                string clock = SiegeClockOf(atQ);
                if (clock != null)
                    lines.Add("- The siege's own clock, as " + (weStorm ? "the place's" : "your place's") + " page shows it: " + clock + ". The runs ahead below begin when the storm does.");
                else
                    lines.Add("- First the camp must finish its preparations, about " + Words.N(prep) + " hours for " + Words.N(besiegers.Men) + " men (48 man-days at the square root of its men a day; "
                              + "an engineer's skill shortens it), then build an engine, a ram about " + Words.N(ram) + " hours more: no storm can come before about " + Words.N(prep + ram) + " hours.");
                lines.Add("- A storm is one round an hour. The besiegers' blows grow only with the defenders' number: " + sA + " a round now; the defenders strike " + sD + " a round with the walls' worth "
                          + worth.ToString("0.0", CultureInfo.InvariantCulture) + " (once a ram is built; each further engine lowers it). At first the besiegers lose about " + Words.N(bare0.AttackerLossPerHour)
                          + " men an hour, the defenders about " + Words.N(bare0.DefenderLossPerHour) + ". The first lord to join the defenders from outside turns the storm into a battle outside the walls, "
                          + "where the walls no longer count for anyone, the garrison included, and both sides strike two rounds an hour by the field rule; while none comes, the walls stand.");
                if (!weStorm && (inside.Count > 0 || outside.Count > 0))
                    lines.Add("- The place leads its defenders, before and after a relief joins: your lords inside and those who come fight under it, with no leader's edge (their side's advantage is 1) and none of their own captain's bonus. The besiegers' leader is taken to be as skilled as your lords.");
                var wMine = new HashSet<string>(ours.SelectMany(f => new[] { f.Id, f.PartyId }).Where(x => x != null), StringComparer.OrdinalIgnoreCase);
                foreach (Comes c in wOurs) Count(wMine, c);
                List<Comes> wOwn = OwnCould(view, gate.X, gate.Y, atQ, wMine, comersCap, weStorm, !weStorm);
                lines.AddRange(wFighting);   // KNOWN-FAULTS 46
                lines.AddRange(AllWays("siege", town, worth, besiegers, walls, !weStorm, weStorm, false, wOurs, wOwn, wMarch, wCould, "the besiegers", "the defenders", "the besiegers'", "the defenders'", out Way wWorst, out Way wBest));
                // war room 0.22.0 (item 9): the enemy realm's measured edge, once the realm has fought it enough (on the worst way)
                string edgeRealm = weStorm ? Str(place["faction_name"]) ?? theirRealm : theirRealm;
                string edge = weStorm ? EdgeLine(edgeRealm, now, hit => LossShare("siege", town, worth, besiegers, Hit(walls, hit), false, wWorst.Js, true, wWorst.ATot, wWorst.AWay, wWorst.DWay))
                                      : EdgeLine(edgeRealm, now, hit => LossShare("siege", town, worth, Hit(besiegers, hit), walls, true, wWorst.Js, false, wWorst.DTot, wWorst.AWay, wWorst.DWay));
                if (edge != null) lines.Add(edge);
                BattleOutcome o = wBest.O;
                if (!weStorm && theirs.Count > 0 && ours.Count > 0)
                    lines.Add("- This reckons their storm, with your lords outside arriving one by one. To reckon your lords gathered and striking the camp together, ask again with how = strike.");
                // what a win would bring in (0.9.4): storming, the defenders who fall; defending, the besiegers who fall (in the best way, when it is a win)
                if (weStorm && o.Winner == "attackers") lines.Add(TakingsLine(view, wBest.DTot - o.DefendersLeft) + Inway(wBest));
                else if (!weStorm && o.Winner == "defenders") lines.Add(TakingsLine(view, wBest.ATot - o.AttackersLeft) + Inway(wBest));
            }
            else
            {
                if (theirs.Count == 0) return string.Join("\n", lines.Append("Name the enemies in theirs, or a castle or town in at."));
                BattleSide enemy = Side(theirs, false);
                // war room 0.23.1 (Nov 30, run 20261129-2032-C2, day 8: Aragorn's 34 lords against Lorgath's army "you win in about 3.6 days" counted nobody else, while 44
                // other Dol Guldur lords could reach the field within those days): every way it could go, the fight where their biggest force stands; theirs marching in
                // are those seen marching to one of the named enemies or to where he is heading, and every enemy lord who could reach it before it ends
                Force lead = theirs.OrderByDescending(f => f.Men).First();
                string leadTo = Str(lead.View?["toward"]);
                var fMarch = new List<Comes>();
                var named = new HashSet<string>(theirs.SelectMany(f => new[] { f.Id, f.PartyId }).Where(x => x != null), StringComparer.OrdinalIgnoreCase);
                foreach (JsonObject sRow in (view["seen"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                {
                    if (Str(sRow["relation"]) != "enemy" || (Str(sRow["kind"]) ?? "lord") != "lord") continue;
                    string toward = Str(sRow["toward"]), sid = Str(sRow["id"]), slord = Str(sRow["lord"]);
                    if ((sid != null && counted.Contains(sid)) || (slord != null && counted.Contains(slord))) continue;
                    if (toward == null || !(named.Contains(toward) || Eq(toward, leadTo))) continue;
                    double at = EnemyRoadHours(view, sRow, (float)lead.X, (float)lead.Y, double.NaN, out _);
                    double men = I(sRow["army_men"]) > 0 ? I(sRow["army_men"]) : I(sRow["men"]);
                    if (double.IsNaN(at) || at > 24 * 5 || men <= 0) continue;
                    var c = new Comes { J = new BattleJoiner { Attackers = false, Men = men, At = at, Power = F(sRow["strength"]) / (float)men, Spread = Sp(sRow["spread"]), Forces = Tr(sRow["traits"]) }, Id = sid, Lord = slord,
                                        Name = Str(sRow["name"]) + " [" + (slord ?? sid) + "] (" + Words.N(men) + " men, seen marching to it, in about " + Words.N(Math.Max(1, Math.Round(at))) + " hours)" };
                    fMarch.Add(c);
                    Count(counted, c);
                }
                var fCould = new List<Comes>(fMarch);
                var fFighting = new List<string>();
                foreach (Comer c in DefendingComers(view, null, (float)lead.X, (float)lead.Y, now, counted, GameBattle.BattleHorizon, fFighting)) fCould.Add(FromComer(c, false));
                var fMine = new HashSet<string>(ours.SelectMany(f => new[] { f.Id, f.PartyId }).Where(x => x != null), StringComparer.OrdinalIgnoreCase);
                List<Comes> fOwn = OwnCould(view, (float)lead.X, (float)lead.Y, null, fMine, GameBattle.BattleHorizon, true, false);
                BattleOutcome bare0 = GameBattle.ByUnseenMorale("field", false, 1f, mine, enemy, false)[1];
                GameBattle.StrikesPerRound(false, false, 1f, mine.Men, enemy.Men, out double sA, out double sD);
                lines.Insert(0, "BATTLE ODDS: " + Names(ours) + " against " + Names(theirs) + ", in the open");
                lines.Add("- Yours: " + Words.N(mine.Men) + " men, strength " + Words.N(mine.Men * mine.Power) + ", morale " + Words.N(mine.Morale) + ", reckoned gathered and fighting together; theirs: " + Words.N(enemy.Men) + " men, strength "
                          + Words.N(enemy.Men * enemy.Power) + ", morale not known to you; the fight where " + lead.Name + " stands.");
                lines.Add("- In the open: two rounds an hour, each side's blows growing with its own men: yours " + sA + " a round, theirs " + sD + ". At first you lose about "
                          + Words.N(bare0.AttackerLossPerHour) + " men an hour, they about " + Words.N(bare0.DefenderLossPerHour) + ". A side whose morale falls to 20 after losing four rounds running may retreat.");
                lines.AddRange(fFighting);   // KNOWN-FAULTS 46
                lines.AddRange(AllWays("field", false, 1f, mine, enemy, false, true, false, new List<Comes>(), fOwn, fMarch, fCould, "you", "they", "your", "their", out Way fWorst, out Way fBest));
                string edge = EdgeLine(theirRealm, now, hit => LossShare("field", false, 1f, mine, Hit(enemy, hit), false, fWorst.Js, true, fWorst.ATot, fWorst.AWay, fWorst.DWay));
                if (edge != null) lines.Add(edge);
                if (fBest.O.Winner == "attackers") lines.Add(TakingsLine(view, fBest.DTot - fBest.O.DefendersLeft) + Inway(fBest));
                lines.Add("- To reckon going after one enemy lord with your lords arriving one by one where he will be, ask the engagement question.");
            }
            // 0.17.3: a battle of the human player's is fought on the spot; 0.19.3: he is worth about a quarter more than his strength (the bar, his record moves it)
            if (human) lines.Add(HumanNote);
            Log(new { at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), campaign = _campaign, realm = _realm, poke = _poke, call = _call, tool = OddsName, ours = oursQ, theirs = theirsQ, place = atQ, lines });
            return string.Join("\n", lines);
        }

        /// <summary>A side's copy with its blows landing at a multiple of the rules' (item 9).</summary>
        private static BattleSide Hit(BattleSide s, double hit) { BattleSide c = Copy(s); c.Hit = hit; return c; }

        /// <summary>
        /// One way a battle could go (war room 0.23.1; a cell of the grid since 0.23.2): who joins and how on each side, its runs, the men each side brings to it, and
        /// those due after its end. Name: the cell, their row (1 to 5) and your column (A to E), "4D".
        /// </summary>
        private sealed class Way
        {
            public string Name, SameAs;
            public List<BattleJoiner> Js;
            public List<string> Names;
            public BattleOutcome[] Runs;
            public BattleOutcome O => Runs[1];
            public double ATot, DTot;
            public List<string> Late;
            public MassWay AWay, DWay;
        }

        /// <summary>A lord or army who could join a battle: as a joiner, his words, and his ids (to count each once).</summary>
        private sealed class Comes
        {
            public BattleJoiner J;
            public string Name, Id, Lord;
            /// <summary>Out of sight now (KNOWN-FAULTS 12): named in a line of its own, apart from those in view.</summary>
            public bool Unseen;
        }

        private static string NamesCapped(List<Comes> cs, int most = 12)
        {
            var ordered = cs.OrderBy(c => c.J.At).ToList();
            string s = string.Join(", ", ordered.Take(most).Select(c => c.Name));
            if (ordered.Count > most) s += ", and " + (ordered.Count - most) + " more (" + Words.N(ordered.Skip(most).Sum(c => c.J.Men)) + " men)";
            return s;
        }

        /// <summary>A cell's end in a few words: who wins, in how long, and what each side keeps.</summary>
        private static string Brief(BattleOutcome o, bool weAttack, double aTot, double dTot)
        {
            string hz = GameBattle.HorizonWords(o.Horizon);
            double ours = weAttack ? o.AttackersLeft : o.DefendersLeft, theirs = weAttack ? o.DefendersLeft : o.AttackersLeft;
            double oursTot = weAttack ? aTot : dTot, theirsTot = weAttack ? dTot : aTot;
            if (o.Winner == null) return "not over within " + hz + " (" + Words.N(ours) + " of your " + Words.N(oursTot) + " and " + Words.N(theirs) + " of their " + Words.N(theirsTot) + " standing)";
            bool weWin = (o.Winner == "attackers") == weAttack;
            string how = o.How == "rout" ? (weWin ? ", they break" : ", you break") : o.How == "retreat" ? (weWin ? ", they retreat" : ", you retreat") : "";
            string hrs = o.Hours < 1.5 ? "an hour" : o.Hours < 72 ? Math.Round(o.Hours) + " hours" : Math.Round(o.Hours / 24, 1).ToString("0.#", CultureInfo.InvariantCulture) + " days";
            return (weWin ? "you win" : "they win") + " in about " + hrs + how + ": " + Words.N(ours) + " of your " + Words.N(oursTot) + " left, " + Words.N(theirs) + " of their " + Words.N(theirsTot);
        }

        /// <summary>
        /// Every way a battle could go (war room 0.23.1, Nov 30: the agent gets them all; since 0.23.2 your side too, as a grid). Their side, rows: 1 nobody else joins;
        /// 2 those marching in, each the moment he arrives; 3 the same, all at once when the last of them is there; 4 everyone who could reach it before it ends,
        /// marching there or not, each as he arrives; 5 the same all at once. Your side, columns: A nobody else (oursInWay1: your lords named, as they arrive); B your
        /// lords named and those marching there, each as he arrives; C the same all at once; D with every other lord of yours who could reach it before it ends (if
        /// ordered now), each as he arrives; E the same all at once. Each cell is run on as its forces come, by their marches or their gathering, so its length moves
        /// with them. A cell that comes to the same as an earlier one names it; the best and the worst for you are named. measured: a battle under way at its
        /// measured rates (one run, no unseen-morale range).
        /// </summary>
        private static List<string> AllWays(string kind, bool town, float walls, BattleSide att, BattleSide def, bool attackersUnseen, bool weAttack, bool measured,
                                            List<Comes> ours, List<Comes> oursCould, List<Comes> marching, List<Comes> could, string aWho, string dWho, string aOf, string dOf,
                                            out Way worst, out Way best, bool oursInWay1 = false)
        {
            var others = could.Where(c => !marching.Contains(c)).ToList();
            var oursOthers = oursCould.Where(c => !ours.Contains(c)).ToList();
            string[] rowLabel = { "nobody else joins", "those marching in join, each as he arrives", "the same, all at once when the last of them is there",
                                  "everyone who could reach it before it ends joins, marching there or not, each as he arrives", "the same, all at once when the last of them is there" };
            string[] colLabel = { oursInWay1 ? "your lords named, as they arrive" : "nobody else", "your lords named and those marching there, each as he arrives", "the same, all at once when the last of them is there",
                                  "with every other lord of yours who could reach it before it ends (if ordered now), each as he arrives", "the same, all at once when the last of them is there" };
            List<Comes> Theirs(int r) => r == 0 ? new List<Comes>() : r <= 2 ? marching : marching.Concat(others).ToList();
            List<Comes> Yours(int c) => c == 0 ? (oursInWay1 ? ours : new List<Comes>()) : c <= 2 ? ours : ours.Concat(oursOthers).ToList();
            var cells = new List<Way>();
            var seen = new Dictionary<string, Way>();
            for (int r = 0; r < 5; r++)
                for (int c = 0; c < 5; c++)
                {
                    List<Comes> y = Yours(c), t = Theirs(r);
                    MassWay yw = c == 2 || c == 4 ? MassWay.Together : MassWay.Each, tw = r == 2 || r == 4 ? MassWay.Together : MassWay.Each;
                    var w = new Way { Name = (r + 1).ToString(CultureInfo.InvariantCulture) + (char)('A' + c), AWay = weAttack ? yw : tw, DWay = weAttack ? tw : yw };
                    w.Js = y.Select(x => x.J).Concat(t.Select(x => x.J)).ToList();
                    w.Names = y.Select(x => x.Name).Concat(t.Select(x => x.Name)).ToList();
                    if (measured)
                    {
                        BattleOutcome o = GameBattle.RunWays(kind, town, walls, Copy(att), Copy(def), w.Js, double.NaN, w.AWay, w.DWay);
                        w.Runs = new[] { o, o, o };
                    }
                    else w.Runs = GameBattle.ByUnseenMoraleWays(kind, town, walls, att, def, attackersUnseen, w.Js, double.NaN, w.AWay, w.DWay);
                    (w.ATot, w.DTot, w.Late) = Totals(att.Men, def.Men, w.Js, w.Names, w.O);
                    // the same forces at the same hours make the same battle: say which cell it repeats
                    double cEnd = double.IsNaN(w.O.Hours) ? w.O.Horizon : w.O.Hours;
                    string key = string.Join(";", w.Js.Where(j => w.O.JoinedAt(j) <= cEnd + 1e-6).Select(j => j.GetHashCode() + "@" + Math.Round(w.O.JoinedAt(j), 2).ToString(CultureInfo.InvariantCulture)).OrderBy(x => x, StringComparer.Ordinal));
                    if (seen.TryGetValue(key, out Way first)) w.SameAs = first.Name;
                    else seen[key] = w;
                    cells.Add(w);
                }
            // Dec 7 (KNOWN-FAULTS 12): those out of sight are named in a line of their own, each with when and where he was last seen, timed from there
            List<Comes> marchingSeen = marching.Where(c => !c.Unseen).ToList(), othersSeen = others.Where(c => !c.Unseen).ToList();
            List<Comes> unseen = marching.Concat(others).Where(c => c.Unseen).ToList();
            var lines = new List<string>
            {
                "- Who could join (by road, at each one's pace): on your side, named or marching there: " + (ours.Count == 0 ? "nobody" : NamesCapped(ours))
                + "; other lords of yours who could reach it before it ends: " + (oursOthers.Count == 0 ? "nobody" : NamesCapped(oursOthers))
                + "; on theirs, marching in: " + (marchingSeen.Count == 0 ? "nobody seen" : NamesCapped(marchingSeen)) + "; others in reach, not seen marching there: " + (othersSeen.Count == 0 ? "nobody" : NamesCapped(othersSeen))
                + (unseen.Count > 0 ? "; and out of sight now, below." : "."),
                "- Run ahead, every way it could go (" + (measured ? "at the rates measured in it" : "their leader as skilled as yours, their morale at full or lower") + "; each run goes on as its lords come, so its length follows their marches or their gathering; nobody can leave a battle once in it). "
                + "Their side: 1 " + rowLabel[0] + "; 2 " + rowLabel[1] + "; 3 " + rowLabel[2] + "; 4 " + rowLabel[3] + "; 5 " + rowLabel[4] + ". "
                + "Your side: A " + colLabel[0] + "; B " + colLabel[1] + "; C " + colLabel[2] + "; D " + colLabel[3] + "; E " + colLabel[4] + "."
            };
            if (unseen.Count > 0)
                lines.Insert(1, "- Out of sight now, so each is timed from where your realm last saw him, as if he set off from there now (he may be nearer or further by now), and counted among "
                                + "those marching in or the others in reach as he was seen: " + NamesCapped(unseen) + ".");
            // cells that repeat an earlier one are named together, by the cell they repeat (row by row)
            var said = new HashSet<Way>();
            foreach (Way w in cells)
            {
                if (said.Contains(w)) continue;
                if (w.SameAs != null)
                {
                    int row = cells.IndexOf(w) / 5;
                    var group = cells.Skip(row * 5).Take(5).Where(x => x.SameAs == w.SameAs && !said.Contains(x)).ToList();
                    foreach (Way x in group) said.Add(x);
                    lines.Add("  " + string.Join(", ", group.Select(x => x.Name)) + ": as " + w.SameAs + ".");
                    continue;
                }
                double atT = weAttack ? w.O.MassAtDefenders : w.O.MassAtAttackers, atY = weAttack ? w.O.MassAtAttackers : w.O.MassAtDefenders;
                string gather = (double.IsNaN(atY) ? "" : "yours together about " + Words.N(Math.Max(1, Math.Round(atY))) + " hours in") + (!double.IsNaN(atY) && !double.IsNaN(atT) ? ", " : "")
                                + (double.IsNaN(atT) ? "" : "theirs together about " + Words.N(Math.Max(1, Math.Round(atT))) + " hours in");
                lines.Add("  " + w.Name + ": " + Brief(w.O, weAttack, w.ATot, w.DTot) + (gather.Length > 0 ? " (" + gather + ")" : "") + ".");
            }
            var distinct = cells.Where(w => w.SameAs == null).ToList();
            best = distinct[0];
            worst = distinct[0];
            foreach (Way w in distinct.Skip(1))
            {
                if (GameBattle.Worse(w.O, worst.O, weAttack)) worst = w;
                if (GameBattle.Worse(best.O, w.O, weAttack)) best = w;
            }
            bool alike = !GameBattle.Worse(best.O, worst.O, weAttack) && !GameBattle.Worse(worst.O, best.O, weAttack);
            if (distinct.Count == 1) lines.Add("- Every way is the same battle: nobody else gets there before it ends. " + Outcome(best.O, best.Runs, aWho, dWho, aOf, dOf, best.ATot, best.DTot) + ".");
            else if (alike) lines.Add("- Every way comes to the same end for you: " + Outcome(best.O, best.Runs, aWho, dWho, aOf, dOf, best.ATot, best.DTot) + ".");
            else
            {
                lines.Add("- Best for you: " + best.Name + ": " + Outcome(best.O, best.Runs, aWho, dWho, aOf, dOf, best.ATot, best.DTot) + ".");
                lines.Add("- Worst for you: " + worst.Name + ": " + Outcome(worst.O, worst.Runs, aWho, dWho, aOf, dOf, worst.ATot, worst.DTot) + ".");
            }
            // those who would come too late even joining as each arrives, in the fullest cell (and in the worst, if it differs)
            Way fullest = cells[3 * 5 + 3];
            if (fullest.Late.Count > 0) lines.Add("- Arriving after it ends, so not in these numbers: " + string.Join("; ", fullest.Late.Take(12)) + (fullest.Late.Count > 12 ? "; and " + (fullest.Late.Count - 12) + " more" : "") + ".");
            var worstOnly = worst.Late.Except(fullest.Late).ToList();
            if (worstOnly.Count > 0) lines.Add("- In " + worst.Name + " also arriving after it ends: " + string.Join("; ", worstOnly.Take(12)) + (worstOnly.Count > 12 ? "; and " + (worstOnly.Count - 12) + " more" : "") + ".");
            if (Impossible(worst.O, worst.ATot, worst.DTot)) lines.Add("- (These numbers do not add up: a side loses more men than it had in the fight, or keeps more than came. Do not rely on this forecast.)");
            return lines;
        }

        /// <summary>
        /// The other lords of yours who could reach a point before a battle there ends (war room 0.23.2): every lord of yours in the field, not counted already (named,
        /// in it, marching there), not fighting elsewhere and not shut in a besieged holding, by road at his pace, after your order would land; within cap hours.
        /// underPlace: they would fight under a holding (no captain's bonus).
        /// </summary>
        private List<Comes> OwnCould(JsonObject view, float x, float y, string placeId, ISet<string> counted, double cap, bool attackers, bool underPlace)
        {
            var list = new List<Comes>();
            double lag = LagHours?.Invoke() ?? double.NaN;
            var besieged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonObject h in (view["holdings"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                if (Str(h["id"]) != null && (Str(h["status"]) ?? "").IndexOf("besieged", StringComparison.OrdinalIgnoreCase) >= 0) besieged.Add(Str(h["id"]));
            foreach (JsonObject o in (view["own"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
            {
                string id = Str(o["id"]), lord = Str(o["lord"]);
                if ((id != null && counted.Contains(id)) || (lord != null && counted.Contains(lord))) continue;
                if ((Str(o["doing"]) ?? "").StartsWith("fighting", StringComparison.OrdinalIgnoreCase)) continue;
                string inPlace = Str(o["in_settlement"]);
                if (inPlace != null && besieged.Contains(inPlace) && !Eq(inPlace, placeId)) continue;
                double pace = Math.Max(0.5, F(o["pace"]));
                double crow = Math.Sqrt((F(o["x"]) - x) * (F(o["x"]) - x) + (F(o["y"]) - y) * (F(o["y"]) - y));
                if (crow / Math.Max(pace, 4.0) > cap) continue;
                double h = OwnRoadHours(_root, view, o, x, y, double.NaN, out _);
                if (double.IsNaN(h)) continue;
                double at = h + (double.IsNaN(lag) ? 0 : lag);
                if (at > cap) continue;
                double men = I(o["army_men"]) > 0 ? I(o["army_men"]) : I(o["men"]);
                double str = F(o["army_strength"]) > 0 ? F(o["army_strength"]) : F(o["strength"]);
                if (underPlace && F(o["captain"]) > 0) str /= 1 + F(o["captain"]);
                if (men <= 0) continue;
                list.Add(new Comes
                {
                    J = new BattleJoiner { Attackers = attackers, Men = men, At = at, Power = (float)(str / men), Morale = o["morale"] is JsonValue ? (float)F(o["morale"]) : -1f, Spread = Sp(o["spread"]), Forces = Tr(o["traits"]) },
                    Name = (Str(o["name"]) ?? lord ?? id) + " [" + (lord ?? id) + "] (" + Words.N(men) + " men, if ordered now, in about " + Words.N(Math.Max(1, Math.Round(at))) + " hours)",
                    Id = id, Lord = lord
                });
            }
            return list;
        }

        /// <summary>Lords the realm saw marching to the place (heading for it, with the hour they get there), each with his ids; enemy: whether he is the realm's enemy.</summary>
        private static List<(Comes C, bool Enemy)> Marchers(JsonObject view, string place, double now, ISet<string> counted)
        {
            var list = new List<(Comes, bool)>();
            if (place == null) return list;
            foreach (JsonObject o in (view["seen"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
            {
                if (!Eq(Str(o["toward"]), place)) continue;
                if ((Str(o["id"]) != null && counted.Contains(Str(o["id"]))) || (Str(o["lord"]) != null && counted.Contains(Str(o["lord"])))) continue;
                double at = o["arrives_at"] is JsonValue av && av.TryGetValue(out double ad) ? ad - now : double.NaN;
                if (double.IsNaN(at) || at > 24 * 30) continue;
                double men = I(o["army_men"]) > 0 ? I(o["army_men"]) : I(o["men"]);
                if (men <= 0) continue;
                bool enemy = Str(o["relation"]) == "enemy";
                list.Add((new Comes
                {
                    J = new BattleJoiner { Men = men, At = Math.Max(0, at), Power = men > 0 ? F(o["strength"]) / (float)men : 0, Spread = Sp(o["spread"]), Forces = Tr(o["traits"]) },
                    Name = Str(o["name"]) + " [" + (Str(o["lord"]) ?? Str(o["id"])) + "] (" + Words.N(men) + " men, in about " + Words.N(Math.Max(1, Math.Round(at))) + " hours)",
                    Id = Str(o["id"]), Lord = Str(o["lord"])
                }, enemy));
            }
            return list;
        }

        private static Comes FromComer(Comer c, bool attackers) => new Comes
        {
            J = new BattleJoiner { Attackers = attackers, Men = c.Men, At = c.At, Power = c.Men > 0 ? (float)(c.Strength / c.Men) : 0, Spread = c.Spread, Forces = c.Traits },
            // Dec 7: one out of sight (KNOWN-FAULTS 12) says when and where he was seen, timed from there; one fighting close by (46) when his battle ends, then his march
            Name = c.Name + " [" + (c.Lord ?? c.Id) + "] ("
                   + (c.Unseen ? Words.N(c.Men) + " men, " + (c.Marching ? "seen marching to it, " : "") + c.Seen + "; could be here within " + Words.N(Math.Max(1, Math.Round(c.At))) + " hours of setting off from there"
                      : !double.IsNaN(c.FreeIn) ? "about " + Words.N(c.Men) + " of his " + Words.N(c.AllMen) + " men left after the battle he is fighting close by, which his side wins in about "
                                                  + Words.N(Math.Max(1, Math.Round(c.FreeIn))) + " hours by its clock; then here in about " + Words.N(Math.Max(1, Math.Round(c.At))) + " hours"
                      : Words.N(c.Men) + " men, " + (c.Marching ? "seen marching to it" : "near it") + ", in about " + Words.N(Math.Max(1, Math.Round(c.At))) + " hours") + ")",
            Id = c.Id, Lord = c.Lord, Unseen = c.Unseen
        };

        private static void Count(ISet<string> counted, Comes c) { if (c.Id != null) counted.Add(c.Id); if (c.Lord != null) counted.Add(c.Lord); }

        /// <summary>" (in way N)" after the takings line, when more than one way was run (the takings are those of the best way that is a win).</summary>
        private static string Inway(Way w) => w.Name == "1A" ? "" : " (in " + w.Name + ")";

        /// <summary>The share of the realm's men lost in a battle run at the other side's full morale (the headline), the realm's side being the attackers or not.</summary>
        private static double LossShare(string kind, bool town, float walls, BattleSide att, BattleSide def, bool attackersUnseen, List<BattleJoiner> js, bool weAttack, double ourTotal,
                                        MassWay aWay = MassWay.Each, MassWay dWay = MassWay.Each)
        {
            BattleOutcome o = GameBattle.ByUnseenMoraleWays(kind, town, walls, att, def, attackersUnseen, js, double.NaN, aWay, dWay)[1];
            double left = weAttack ? o.AttackersLeft : o.DefendersLeft;
            double end = double.IsNaN(o.Hours) ? o.Horizon : o.Hours;
            double tot = (weAttack ? att.Men : def.Men) + (js ?? new List<BattleJoiner>()).Where(j => j.Attackers == weAttack && o.JoinedAt(j) <= end).Sum(j => j.Men);
            return tot > 0 ? Math.Max(0, Math.Min(1, (tot - left) / tot)) : double.NaN;
        }

        /// <summary>
        /// The men each side brings to a battle that ends when it ends (war room 0.22.0, item 23): its own and its joiners who arrive before the end; those due after it, named apart
        /// ("They win ... all 4,137 of your men are down" had counted lords due after the end as fallen).
        /// </summary>
        private static (double aTot, double dTot, List<string> late) Totals(double aMen, double dMen, List<BattleJoiner> js, List<string> names, BattleOutcome o)
        {
            double end = double.IsNaN(o.Hours) ? o.Horizon : o.Hours;
            double aTot = aMen, dTot = dMen;
            var late = new List<string>();
            for (int i = 0; i < (js?.Count ?? 0); i++)
            {
                BattleJoiner j = js[i];
                if (o.JoinedAt(j) <= end + 1e-6) { if (j.Attackers) aTot += j.Men; else dTot += j.Men; }
                else late.Add((names != null && i < names.Count ? names[i] : Words.N(j.Men) + " men") + ", due in about " + Words.N(Math.Round(j.At)) + " hours after it begins, arrives after it ends");
            }
            return (aTot, dTot, late);
        }

        /// <summary>A forecast whose numbers cannot be: a side with more left than came, or that lost more than it had in the fight (item 23).</summary>
        private static bool Impossible(BattleOutcome o, double aTot, double dTot) =>
            o.AttackersLeft > aTot + 0.5 || o.DefendersLeft > dTot + 0.5 || aTot - o.AttackersLeft > aTot + 0.5 || dTot - o.DefendersLeft > dTot + 0.5;

        /// <summary>The fights the named lords of the realm are in elsewhere (item 18): one line each, to ask about by naming it.</summary>
        private static List<string> OtherFights(JsonObject view, List<Force> ours)
        {
            var said = new List<string>();
            foreach (JsonObject b in (view["battles"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
            {
                var parties = ((b["us"] as JsonObject)?["parties"] as JsonArray ?? new JsonArray()).Select(Str).Where(p => p != null).ToList();
                foreach (Force f in ours.Where(f => (f.PartyId != null && parties.Any(p => Eq(p, f.PartyId))) || parties.Any(p => Eq(p, f.Id))))
                    said.Add(f.Name + " is also fighting " + (Str(b["place_name"]) != null ? "at " + Str(b["place_name"]) : "in a battle against " + (Str((b["them"] as JsonObject)?["led_by"]) ?? "an enemy"))
                             + "; ask about it by naming " + (Str(b["place"]) != null ? "it in at" : "the enemy in theirs") + ".");
            }
            return said.Distinct().ToList();
        }

        /// <summary>
        /// The realm's battle under way (view "battles", module 0.24.7) that the question is about; null when none: the one at the place asked about; else, with enemies
        /// named, one they fight in (war room 0.21.1: a named lord of yours in a skirmish elsewhere no longer takes the question over; in run 20261125-2341-C2 six of the
        /// agent's twelve questions about Lorgath's army, each naming 30 to 45 lords, came back as forecasts of small fights with raiders); else one a named lord is in.
        /// War room 0.22.0 (item 18): a question about a castle or town with nothing under way there takes no other battle (a storm question about Lasgalor came back as the
        /// Torech Emel fight twice).
        /// </summary>
        private static JsonObject UnderWay(JsonObject view, List<Force> ours, List<Force> theirs, string atQ, bool placeAsked)
        {
            var battles = (view["battles"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().ToList();
            List<string> Parties(JsonObject b, string side) => ((b[side] as JsonObject)?["parties"] as JsonArray ?? new JsonArray()).Select(Str).Where(p => p != null).ToList();
            bool In(List<string> parties, Force f) => (f.PartyId != null && parties.Any(p => Eq(p, f.PartyId))) || parties.Any(p => Eq(p, f.Id));
            if (atQ != null)
            {
                JsonObject there = battles.FirstOrDefault(b => Eq(Str(b["place"]), atQ));
                if (there != null) return there;
                if (placeAsked) return null;
            }
            if (theirs != null && theirs.Count > 0)
                return battles.FirstOrDefault(b => theirs.Any(f => In(Parties(b, "them"), f) || Eq(Str((b["them"] as JsonObject)?["led_by"]), f.Name)));
            return battles.FirstOrDefault(b => ours.Any(f => In(Parties(b, "us"), f)));
        }

        /// <summary>
        /// A battle under way run on from now (war room 0.20.10): each side's men standing and mean power in the battle, your side's advantage and morale as they are,
        /// the other side's leader taken as skilled as your lords and its morale at full; each side's blows scaled by what they knocked down over the last hours against
        /// the rules' expectation (the module's measure, Forecast.Measured).
        /// War room 0.22.0 (item 4: at Imnagath, day 100, naming 36 lords turned "they win in about 39 hours" into "you win in about 69 hours", and the relief broke off on the
        /// engage order's own strength check, which counted the enemy joiners the forecast left out): first the battle as it stands; then with the joiners: every enemy the realm
        /// sees marching to it, and each enemy named who is not in it yet, by road from where the realm saw him; each lord of the realm named, by road, and, when his order does
        /// not take him there yet, only after the usual order delay ("if ordered now"); a lord who cannot come (in another fight, shut in a besieged place) named and left out; and
        /// when a lord of the realm would find the enemy with its joiners more than 1.5 times his side as he arrives, so that an order's default caution would turn him back.
        /// </summary>
        private string UnderWayOdds(JsonObject view, JsonObject b, List<Force> ours, List<Force> theirsNamed, double now, float unseenEdge, List<string> lines, bool human, List<string> oursQ, List<string> theirsQ, string atQ)
        {
            JsonObject us = b["us"] as JsonObject ?? new JsonObject(), them = b["them"] as JsonObject ?? new JsonObject(), m = b["measured"] as JsonObject;
            bool weAttack = Str(b["ours"]) == "attackers";
            string kind = Str(b["kind"]) ?? "field";
            bool storm = kind == "siege", ledByPlace = us["settlement_led"] is JsonValue && (bool)us["settlement_led"];
            string place = Str(b["place_name"]);
            if (place == null && atQ != null && kind != "field")
                place = (view["holdings"] as JsonArray ?? new JsonArray()).Concat(view["frontier"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().Where(h => Eq(Str(h["id"]), atQ)).Select(h => Str(h["name"])).FirstOrDefault();
            var parties = (us["parties"] as JsonArray ?? new JsonArray()).Select(Str).Where(p => p != null).ToList();
            var themParties = (them["parties"] as JsonArray ?? new JsonArray()).Select(Str).Where(p => p != null).ToList();
            var inIt = ours.Where(f => (f.PartyId != null && parties.Any(p => Eq(p, f.PartyId))) || parties.Any(p => Eq(p, f.Id))).ToList();
            var coming = ours.Except(inIt).ToList();
            float bx = F(b["x"]), by = F(b["y"]);
            // war room 0.22.3: those coming to a battle at a holding march to its gate
            if (kind != "field") GateOf(_root, (string)view["map"], Str(b["place"]) ?? atQ, ref bx, ref by);
            var mine = new BattleSide { Men = I(us["healthy"]), Power = Math.Max(0.01f, (float)F(us["power"])), Advantage = Math.Max(0.1f, (float)F(us["advantage"])), Morale = (float)F(us["morale"]), Walls = !weAttack && ledByPlace && storm, LedByPlace = ledByPlace,
                                        Spread = Sp(us["spread"]), Forces = Tr(us["traits"]) };
            var theirs = new BattleSide { Men = I(them["healthy"]), Power = Math.Max(0.01f, (float)F(them["power"])), Advantage = unseenEdge - (storm && !weAttack ? 0.1f : 0f), Morale = 100, LedByPlace = them["settlement_led"] is JsonValue && (bool)them["settlement_led"],
                                          Spread = Sp(them["spread"]), Forces = Tr(them["traits"]) };
            if (theirs.LedByPlace) { theirs.Advantage = 1f; theirs.Walls = storm && weAttack; }
            // measured with the advantage the battle shows their side (the measure's own base), so its rates carry over; never shown to the agent
            else if (m != null && F(them["advantage"]) > 0) theirs.Advantage = (float)F(them["advantage"]);
            double hitUs = m != null ? F(m["hit_us"]) : 1, hitThem = m != null ? F(m["hit_them"]) : 1;
            if (hitUs > 0) mine.Hit = hitUs;
            if (hitThem > 0) theirs.Hit = hitThem;
            // war room 0.23.0 (Nov 30, Caras Laerolin: a storm's 113-167% carried into the battle outside the walls the relief would bring): a storm's measure holds only while it is one
            if (storm && m != null) { mine.HitOutside = 1; theirs.HitOutside = 1; }
            Massing mass = weAttack ? Massing.Defenders : Massing.Attackers;
            double lag = LagHours?.Invoke() ?? double.NaN;
            var battles = (view["battles"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().ToList();
            var holdings = (view["holdings"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().ToList();
            var js = new List<BattleJoiner>();
            var jn = new List<string>();
            var jStr = new List<double>();
            var leftOut = new List<string>();
            bool allByRoad = true;
            // your named lords not in it: by road, after the order delay unless their order takes them there already; those who cannot come, left out
            foreach (Force f in coming)
            {
                JsonObject other = battles.FirstOrDefault(ob => !ReferenceEquals(ob, b) && (((ob["us"] as JsonObject)?["parties"] as JsonArray ?? new JsonArray()).Select(Str).Any(p => Eq(p, f.PartyId) || Eq(p, f.Id))));
                if (other != null) { leftOut.Add(f.Name + " is fighting " + (Str(other["place_name"]) != null ? "at " + Str(other["place_name"]) : "another battle")); continue; }
                string inPlace = Str(f.View?["in_settlement"]);
                JsonObject shut = inPlace == null ? null : holdings.FirstOrDefault(h => Eq(Str(h["id"]), inPlace) && (Str(h["status"]) ?? "").IndexOf("besieged", StringComparison.OrdinalIgnoreCase) >= 0);
                if (shut != null && !Eq(inPlace, Str(b["place"]))) { leftOut.Add(f.Name + " is shut in besieged " + Str(shut["name"])); continue; }
                double h;
                bool byRoad = false;
                if (f.View != null) h = OwnRoadHours(_root, view, f.View, bx, by, double.NaN, out byRoad);
                else h = Math.Sqrt((f.X - bx) * (f.X - bx) + (f.Y - by) * (f.Y - by)) / (f.Pace > 0 ? f.Pace : 2.8);
                if (double.IsNaN(h)) { leftOut.Add(f.Name + " has no way over land to it"); continue; }
                allByRoad &= byRoad;
                // his order takes him there: the point his march aims at is the battle's, or his doings name the place
                bool onWay = f.View != null && ((F(f.View["tx"]) != 0 || F(f.View["ty"]) != 0) && Math.Sqrt((F(f.View["tx"]) - bx) * (F(f.View["tx"]) - bx) + (F(f.View["ty"]) - by) * (F(f.View["ty"]) - by)) <= 3
                                                || place != null && (Str(f.View["doing"]) ?? "").IndexOf(place, StringComparison.OrdinalIgnoreCase) >= 0);
                double at = h + (onWay || double.IsNaN(lag) ? 0 : lag);
                double str = ledByPlace ? f.UnderPlace : f.Strength;
                js.Add(new BattleJoiner { Attackers = weAttack, Men = f.Men, At = at, Power = f.Men > 0 ? (float)(str / f.Men) : 0, Morale = f.Morale, Spread = f.Spread, Forces = f.Traits });
                jn.Add(f.Name + " [" + f.Id + "]" + (onWay ? " (on his way)" : double.IsNaN(lag) ? " (if he marches now)" : " (if ordered now: about " + Words.N(Math.Round(lag)) + " hours for your order to land, then the march)"));
                jStr.Add(str);
            }
            // war room 0.23.1 (Nov 30): every way it could go. Yours: the lords you named who are coming, each as he arrives. Theirs: those seen marching to it, and every
            // enemy lord in view or seen in the last three days who could reach it before it ends, marching there or not, and the ones named who are not in it
            var uOurs = new List<Comes>();
            for (int i = 0; i < js.Count; i++) uOurs.Add(new Comes { J = js[i], Name = jn[i] });
            var counted = new HashSet<string>(themParties, StringComparer.OrdinalIgnoreCase);
            BattleSide att = weAttack ? mine : theirs, def = weAttack ? theirs : mine;
            bool town = b["town"] is JsonValue && b["town"].ToString() == "true";
            float worth = Math.Max(1f, (float)F(b["walls_worth"]));
            BattleOutcome bare = m != null ? GameBattle.Run(kind, town, worth, Copy(att), Copy(def)) : GameBattle.ByUnseenMorale(kind, town, worth, att, def, !weAttack)[1];
            // war room 0.23.2: who could come within the run ahead's window (a storm to its end as it stands, at least 5 days); each run decides who is in time
            double cap = storm ? (double.IsNaN(bare.Hours) ? bare.Horizon : Math.Max(GameBattle.BattleHorizon, bare.Hours)) : GameBattle.BattleHorizon;
            var uMarch = new List<Comes>(); var uOthers = new List<Comes>();
            foreach (JsonObject sRow in (view["seen"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
            {
                if (Str(sRow["relation"]) != "enemy" || counted.Contains(Str(sRow["id"]) ?? "") || counted.Contains(Str(sRow["lord"]) ?? "")) continue;
                string toward = Str(sRow["toward"]);
                if (toward == null || !(Eq(toward, Str(b["place"])) || themParties.Any(p => Eq(p, toward)) || parties.Any(p => Eq(p, toward)))) continue;
                double at = sRow["arrives_at"] is JsonValue av && av.TryGetValue(out double ad) ? Math.Max(0, ad - now) : EnemyRoadHours(view, sRow, bx, by, double.NaN, out _);
                double men = I(sRow["army_men"]) > 0 ? I(sRow["army_men"]) : I(sRow["men"]);
                if (double.IsNaN(at) || at > GameBattle.StormHorizon || men <= 0) continue;
                var c = new Comes { J = new BattleJoiner { Attackers = !weAttack, Men = men, At = at, Power = F(sRow["strength"]) / (float)men, Spread = Sp(sRow["spread"]), Forces = Tr(sRow["traits"]) }, Id = Str(sRow["id"]), Lord = Str(sRow["lord"]),
                                    Name = Str(sRow["name"]) + " [" + (Str(sRow["lord"]) ?? Str(sRow["id"])) + "] (" + Words.N(men) + " men, seen marching to it, in about " + Words.N(Math.Max(1, Math.Round(at))) + " hours)" };
                uMarch.Add(c);
                Count(counted, c);
            }
            // war room 0.22.2 (Nov 27, Dale): a realm's lords go to defend a besieged holding of theirs, seen marching there or not; since 0.23.1 every battle counts who could come
            var fightNotes = new List<string>();
            foreach (Comer c in DefendingComers(view, theirs.LedByPlace ? Str(b["place"]) : null, bx, by, now, counted, cap, fightNotes))
            {
                Comes cc = FromComer(c, !weAttack);
                (c.Marching ? uMarch : uOthers).Add(cc);
                Count(counted, cc);
            }
            foreach (Force f in theirsNamed)
            {
                if (counted.Contains(f.PartyId ?? "") || counted.Contains(f.Id ?? "") || themParties.Any(p => Eq(p, f.PartyId) || Eq(p, f.Id))) continue;
                double at = f.View != null ? EnemyRoadHours(view, f.View, bx, by, double.NaN, out _) : double.NaN;
                if (double.IsNaN(at)) { leftOut.Add(f.Name + " (theirs) has no way your realm knows to it"); continue; }
                // KNOWN-FAULTS 12: one named who is out of sight says when and where he was seen, and is timed from there as if he set off now
                bool gone = f.View != null && OutOfSight(view, f.View);
                var c = new Comes { J = new BattleJoiner { Attackers = !weAttack, Men = f.Men, At = at, Power = f.Men > 0 ? (float)(f.Strength / f.Men) : 0, Spread = f.Spread, Forces = f.Traits }, Id = f.PartyId, Lord = f.Id, Unseen = gone,
                                    Name = f.Name + " [" + f.Id + "] (named, " + (gone ? LastSeenWords(view, f.View) + "; could be here within " + Words.N(Math.Max(1, Math.Round(at))) + " hours of setting off from there"
                                                                                         : "from where your realm sees it, in about " + Words.N(Math.Max(1, Math.Round(at))) + " hours") + ")" };
                uOthers.Add(c);
                Count(counted, c);
            }
            var uCould = uMarch.Concat(uOthers).ToList();
            string kindWords = kind == "siege" ? "a storm of the walls" : kind == "siege_outside" ? "a battle outside the walls" : kind == "sally" ? "a sally" : kind == "raid" ? "a raid" : "a battle in the open";
            string pid = Str(b["place"]) ?? (place != null ? atQ : null);
            lines.Insert(0, "BATTLE ODDS: a battle already under way" + (place != null ? " at " + place + (pid != null ? " [" + pid + "]" : "") : "") + ", " + kindWords + ", "
                            + Words.N(Math.Max(0, F(b["hours_in"]))) + " hours in" + (inIt.Count > 0 ? "; in it: " + string.Join(", ", inIt.Select(f => f.Name + " [" + f.Id + "]")) : ""));
            lines.Add("- Your side is led by " + (Str(us["led_by"]) ?? "?") + (ledByPlace ? " (a holding: no leader's edge, and your lords in it fight without their own captain's bonus; a side led by a holding never breaks)" : "")
                      + "; theirs by " + (Str(them["led_by"]) ?? "?") + ".");
            lines.Add("- Standing now: yours " + Words.N(mine.Men) + " men (strength in this battle about " + Words.N(mine.Men * mine.Power) + ", morale " + Words.N(mine.Morale) + "), " + Words.N(I(us["casualties"])) + " fallen so far; theirs "
                      + Words.N(theirs.Men) + " men (strength about " + Words.N(theirs.Men * theirs.Power) + "), " + Words.N(I(them["casualties"])) + " fallen so far.");
            if (m != null)
                lines.Add("- Measured over its last " + Words.N(F(m["hours"])) + " hours, your side's blows landed " + Pct(hitUs) + " and theirs " + Pct(hitThem) + " of what the game's rules expect with their leader as skilled as yours and their morale at full; the runs ahead keep those rates"
                          + (storm ? " while it stays a storm, and the rules' once a relief turns it into a battle outside the walls" : "") + ".");
            else
                lines.Add("- Too early to measure: run by the game's rules with their leader as skilled as yours and their morale at full or lower.");
            if (uOurs.Count > 0)
                lines.Add("- Your lords named, " + (allByRoad ? "by the way the game would march, at each one's pace" : "in a straight line at each one's pace; by road it is longer") + ": "
                          + string.Join("; ", uOurs.OrderBy(c => c.J.At).Select(c => c.Name + " in about " + Words.N(Math.Max(1, Math.Round(c.J.At))) + " hours")) + "."
                          + (storm && !weAttack ? " The first to join turns the storm into a battle outside the walls; the place still leads your side." : ""));
            if (leftOut.Count > 0) lines.Add("- Left out, since they cannot come: " + string.Join("; ", leftOut) + ".");
            lines.AddRange(fightNotes);   // KNOWN-FAULTS 46: enemy lords fighting close by and left out
            // a lord of yours who would find the enemy with all who could join more than 1.5 times his side as he arrives: an order's default caution would turn him back
            double usNow = mine.Men * mine.Power, themNow = theirs.Men * theirs.Power;
            double StrOf(Comes c) => c.J.Men * Math.Max(0.01, c.J.Power > 0 ? c.J.Power : (c.J.Attackers == weAttack ? mine.Power : theirs.Power));
            var turned = new List<string>();
            foreach (Comes c in uOurs)
            {
                double t = c.J.At;
                double ourStr = usNow + uOurs.Where(k => k.J.At <= t + 1e-6).Sum(StrOf);
                double theirStr = themNow + uCould.Where(k => k.J.At <= t + 1e-6).Sum(StrOf);
                if (ourStr > 0 && theirStr > 1.5 * ourStr) turned.Add(c.Name + " at about " + Words.N(Math.Round(t)) + " hours: the enemy there about " + Pct(theirStr / ourStr) + " of your side with him");
            }
            if (turned.Count > 0)
                lines.Add("- The enemy with all who could join would still be more than 1.5 times your side as these lords arrive, so an order with the default caution (1.5) would turn them back on the way: " + string.Join("; ", turned) + ".");
            lines.Add("- First hour: you lose about " + Words.N(weAttack ? bare.AttackerLossPerHour : bare.DefenderLossPerHour) + " men, they about " + Words.N(weAttack ? bare.DefenderLossPerHour : bare.AttackerLossPerHour) + ".");
            var uMine = new HashSet<string>(parties, StringComparer.OrdinalIgnoreCase);
            foreach (Force f in ours) { if (f.Id != null) uMine.Add(f.Id); if (f.PartyId != null) uMine.Add(f.PartyId); }
            List<Comes> uOwn = OwnCould(view, bx, by, Str(b["place"]), uMine, cap, weAttack, ledByPlace);
            lines.AddRange(AllWays(kind, town, worth, att, def, !weAttack, weAttack, m != null, uOurs, uOwn, uMarch, uCould,
                                   weAttack ? "you" : "they", weAttack ? "they" : "you", weAttack ? "your" : "their", weAttack ? "their" : "your", out Way _, out Way _));
            lines.Add("- Lords already in a battle cannot leave it; lords not yet in it can still keep out.");
            if (human) lines.Add(HumanNote);
            Log(new { at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), campaign = _campaign, realm = _realm, poke = _poke, call = _call, tool = OddsName, how = "under way", ours = oursQ, theirs = theirsQ, place = atQ, battle = Str(b["key"]), lines });
            return string.Join("\n", lines);
        }

        private static string Pct(double k) => Words.N(Math.Round(k * 100)) + "%";

        private static BattleSide Copy(BattleSide s) => GameBattle.Copy(s);

        /// <summary>
        /// What a win would bring in (0.9.4): the enemy's fallen, times what each fallen man left the realm in its own won battles on
        /// record (the bridge's takings, in the view file), or why there is no reckoning yet.
        /// </summary>
        private static string TakingsLine(JsonObject view, double fallen)
        {
            JsonObject t = view["takings"] as JsonObject;
            int battles = I(t?["battles"]), enough = Math.Max(1, I(view["takings_enough"]));
            if (t == null || battles < Math.Max(3, enough) || F(t["fallen"]) <= 0)
                return "- What a win would bring in: your realm has won " + battles + (battles == 1 ? " battle" : " battles") + " on record, too few to reckon it (it takes " + Math.Max(3, enough) + ").";
            fallen = Math.Max(0, fallen);
            double loot = fallen * Num(t["loot_per_fallen"]), prisoners = fallen * Num(t["prisoners_per_fallen"]), ransom = prisoners * Num(t["ransom_per_prisoner"]);
            return "- What a win would bring in, by your realm's " + battles + " won battles on record: about " + Words.N(fallen) + " of theirs fall, leaving about " + Words.N(loot) + " in loot and "
                   + Words.N(prisoners) + " prisoners worth about " + Words.N(ransom) + " in ransom, into the winning lords' purses once sold (loot in a town, prisoners in a castle or town).";
        }

        /// <summary>
        /// The run's end in words: who wins, in how long, and what each side has left of what it brought (0.11.6: the losing
        /// side's remnant too, so a win that leaves the enemy a third of his army reads as such; and that a side which retreats
        /// gets away with its lords).
        /// </summary>
        private static string Outcome(BattleOutcome o, BattleOutcome[] runs, string a, string d, string aOf, string dOf, double aMen, double dMen)
        {
            if (o.Winner == null) return "after " + GameBattle.HorizonWords(o.Horizon) + " it has not ended (about " + Words.N(o.AttackersLeft) + " of " + aOf + " " + Words.N(aMen) + " and " + Words.N(o.DefendersLeft) + " of " + dOf + " " + Words.N(dMen) + " still standing)";
            bool aWins = o.Winner == "attackers";
            string loser = aWins ? d : a, loserOf = aWins ? dOf : aOf;
            double loserLeft = aWins ? o.DefendersLeft : o.AttackersLeft, loserMen = aWins ? dMen : aMen;
            string how = o.How == "rout" ? loser + " break with about " + Words.N(loserLeft) + " of " + loserOf + " " + Words.N(loserMen) + " left"
                       : o.How == "retreat" ? loser + " retreat with about " + Words.N(loserLeft) + " of " + loserOf + " " + Words.N(loserMen) + " (a side that retreats gets away with its lords, and nothing is captured)"
                       : "all " + Words.N(loserMen) + " of " + loserOf + " men are down";
            return (aWins ? a : d) + " win in " + GameBattle.HoursRange(runs) + ", with about " + Words.N(aWins ? o.AttackersLeft : o.DefendersLeft) + " of " + (aWins ? aOf : dOf) + " "
                   + Words.N(aWins ? aMen : dMen) + " still standing; " + how;
        }

        /// <summary>Lords the realm saw marching to the place (heading for it, with the hour they get there), joining their own side (with skipEnemies, only the realm's and its allies').</summary>
        private static List<BattleJoiner> Joiners(JsonObject view, string place, double now, bool weStorm, ISet<string> counted, out List<string> names, bool skipEnemies = false)
        {
            var list = new List<BattleJoiner>();
            names = new List<string>();
            if (place == null) return list;
            foreach (JsonObject o in (view["seen"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
            {
                if (!Eq(Str(o["toward"]), place)) continue;
                if (skipEnemies && Str(o["relation"]) == "enemy") continue;
                // war room 0.20.7: a force named on either side is not a joiner too (an army in view stands for its members, so its leader's ids suffice)
                if ((Str(o["id"]) != null && counted.Contains(Str(o["id"]))) || (Str(o["lord"]) != null && counted.Contains(Str(o["lord"])))) continue;
                double at = o["arrives_at"] is JsonValue av && av.TryGetValue(out double ad) ? ad - now : double.NaN;
                if (double.IsNaN(at) || at > 24 * 5) continue;
                bool enemy = Str(o["relation"]) == "enemy";
                double men = I(o["army_men"]) > 0 ? I(o["army_men"]) : I(o["men"]);
                // an enemy marching to an enemy place joins its defenders (we storm); to our place, its besiegers
                list.Add(new BattleJoiner { Attackers = weStorm ? !enemy : enemy, Men = men, At = Math.Max(0, at), Power = men > 0 ? F(o["strength"]) / (float)men : 0, Spread = Sp(o["spread"]), Forces = Tr(o["traits"]) });
                names.Add(Str(o["name"]) + " [" + (Str(o["lord"]) ?? Str(o["id"])) + "] (" + Words.N(men) + " men, in about " + Words.N(Math.Max(1, Math.Round(at))) + " hours)");
            }
            return list;
        }

        /// <summary>One enemy lord or army who could come to a battle at a besieged holding of his realm's (DefendingComers).</summary>
        private sealed class Comer
        {
            public string Id, Lord, Name;
            public double Men, Strength, At;
            public bool Marching;
            public float[] Spread;
            public List<float[]> Traits;
            /// <summary>Out of sight now (KNOWN-FAULTS 12): timed from where the realm last saw him, as if he set off from there now; Seen says when and where, in words.</summary>
            public bool Unseen;
            public string Seen;
            /// <summary>In a battle close by now (KNOWN-FAULTS 46): its clock ends it this many hours from now, his side winning, and he comes on with AllMen's share left.</summary>
            public double FreeIn = double.NaN, AllMen;
        }

        /// <summary>
        /// War room 0.22.2 (Nov 27, run 20261126-1838-C2, days 167 to 175 at Dale): a realm's lords go to defend a besieged holding of theirs and join any battle at it
        /// (the game's own defend-settlement choice), seen marching there or not; the storm guard counts them so (every enemy lord and army in view, or seen in the last
        /// three days, that could reach the camp before the storm ends). The forecast took only those seen marching to it: "the besiegers win in about 26 hours" with
        /// 11 small lords coming, and once the battle was under way "with the reinforcements, a clear win", while 44 enemy lords (about 23,000) stood within 15 of Dale
        /// and 49 of them fought; all 24 lords of the camp and the 17 sent after them were lost. So a storm of an enemy holding, and a battle under way at one, take every
        /// enemy lord and army in view or seen in the last three days that could reach it by road within five days, each joining as he arrives: not one inside it (its
        /// defenders already), shut in another holding the realm knows is besieged, fighting elsewhere, already counted, or a band that is no lord's.
        /// </summary>
        private List<Comer> DefendingComers(JsonObject view, string placeId, float px, float py, double now, ISet<string> counted, double maxHours = 24 * 5, List<string> notes = null)
        {
            var list = new List<Comer>();
            // war room 0.23.1: also for a fight in the open (no place): every enemy lord and army who could reach the point before it ends
            var besieged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonObject h in (view["holdings"] as JsonArray ?? new JsonArray()).Concat(view["frontier"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                if (Str(h["id"]) != null && (Str(h["status"]) ?? "").IndexOf("besieged", StringComparison.OrdinalIgnoreCase) >= 0) besieged.Add(Str(h["id"]));
            var seen = new HashSet<string>(counted ?? new HashSet<string>(), StringComparer.OrdinalIgnoreCase);
            var fightingOut = new List<(string Name, double Men, double Dist, string Why)>();
            foreach (JsonObject s in (view["seen"] as JsonArray ?? new JsonArray()).Concat(view["last_seen"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
            {
                if (Str(s["relation"]) != "enemy" || (Str(s["kind"]) ?? "lord") != "lord") continue;
                string id = Str(s["id"]), lord = Str(s["lord"]);
                if ((id != null && seen.Contains(id)) || (lord != null && seen.Contains(lord))) continue;
                double seenAt = Num(s["seen_hours"]);
                if (!double.IsNaN(seenAt) && now - seenAt > 72) continue;
                bool unseen = OutOfSight(view, s);
                string doing = Str(s["doing"]) ?? "";
                double men = I(s["army_men"]) > 0 ? I(s["army_men"]) : I(s["men"]);
                if (men <= 0) continue;
                // Dec 7 (KNOWN-FAULTS 46): an enemy lord in view fighting a battle close by comes once his own battle is over, if his side wins it by its clock, with what he
                // has left; one whose battle the clock does not end in his favour is named apart (they were all dropped, unsaid: 26 lords so left out of a forecast joined it)
                if (!unseen && doing.StartsWith("fighting", StringComparison.OrdinalIgnoreCase))
                {
                    double march = EnemyRoadHours(view, s, px, py, maxHours, out _);
                    if (double.IsNaN(march) || march > maxHours) continue;
                    string name = (Str(s["name"]) ?? lord ?? id) + " [" + (lord ?? id) + "]";
                    double dist = Math.Sqrt((F(s["x"]) - px) * (F(s["x"]) - px) + (F(s["y"]) - py) * (F(s["y"]) - py));
                    JsonObject fight = (view["fights"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().FirstOrDefault(f => (f["parties"] as JsonArray ?? new JsonArray()).Any(p => Eq(Str(p), id)));
                    double endsAt = Num(fight?["ends_at"]);
                    bool wins = fight != null && (fight["winners"] as JsonArray ?? new JsonArray()).Any(p => Eq(Str(p), id));
                    if (fight == null || double.IsNaN(endsAt) || !wins)
                    {
                        // named only when close by: within a day's march (a lord losing a battle days away is no news of this one)
                        if (march <= FightingCloseBy)
                            fightingOut.Add((name, men, dist, fight == null ? "his battle's end not known to your realm" : double.IsNaN(endsAt) ? "his battle not ending within 5 days by its clock" : "his side losing his battle by its clock"));
                        if (id != null) seen.Add(id);
                        if (lord != null) seen.Add(lord);
                        continue;
                    }
                    double freeIn = Math.Max(0, endsAt - now), share = Num(fight["winner_share"]);
                    double left = Math.Max(1, Math.Round(men * (double.IsNaN(share) ? 1 : Math.Max(0, Math.Min(1, share)))));
                    if (freeIn + march > maxHours) continue;
                    list.Add(new Comer { Id = id, Lord = lord, Name = Str(s["name"]) ?? lord ?? id, Men = left, AllMen = men, Strength = F(s["strength"]) * left / men, At = freeIn + march, FreeIn = freeIn,
                                         Spread = Sp(s["spread"]), Traits = Tr(s["traits"]) });
                    if (id != null) seen.Add(id);
                    if (lord != null) seen.Add(lord);
                    continue;
                }
                if (doing.StartsWith("inside ", StringComparison.OrdinalIgnoreCase))
                {
                    string inPlace = Str(s["entrance"]);
                    if (Eq(inPlace, placeId) || (inPlace != null && besieged.Contains(inPlace))) continue;
                }
                bool marching = placeId != null && Eq(Str(s["toward"]), placeId);
                // KNOWN-FAULTS 12: one out of sight is timed from where he was seen, setting off now, never by an arrival reckoned at the sighting
                double at = marching && !unseen && s["arrives_at"] is JsonValue av && av.TryGetValue(out double ad) ? ad - now : EnemyRoadHours(view, s, px, py, double.NaN, out _);
                if (double.IsNaN(at) || at > maxHours) continue;
                list.Add(new Comer { Id = id, Lord = lord, Name = Str(s["name"]) ?? lord ?? id, Men = men, Strength = F(s["strength"]), At = Math.Max(0, at), Marching = marching, Spread = Sp(s["spread"]), Traits = Tr(s["traits"]),
                                     Unseen = unseen, Seen = unseen ? LastSeenWords(view, s) : null });
                if (id != null) seen.Add(id);
                if (lord != null) seen.Add(lord);
            }
            // KNOWN-FAULTS 46: at the least, those left out are said, in every forecast that leaves them out
            if (notes != null && fightingOut.Count > 0)
                notes.Add("- Enemy lords fighting another battle close by, left out of these numbers: " + fightingOut.Count + (fightingOut.Count == 1 ? " lord, " : " lords, ") + Words.N(fightingOut.Sum(f => f.Men)) + " men, "
                          + Dist(fightingOut.Min(f => f.Dist)) + (fightingOut.Count > 1 ? " to " + Dist(fightingOut.Max(f => f.Dist)) : "") + " away: "
                          + string.Join("; ", fightingOut.OrderBy(f => f.Dist).Take(12).Select(f => f.Name + " (" + Words.N(f.Men) + " men, " + Dist(f.Dist) + " away, " + f.Why + ")"))
                          + (fightingOut.Count > 12 ? "; and " + (fightingOut.Count - 12) + " more" : "") + ".");
            return list.OrderBy(c => c.At).ToList();
        }

        private static string Dist(double d) => d.ToString(d < 10 ? "0.0" : "0", CultureInfo.InvariantCulture);

        /// <summary>The march, in hours, within which an enemy lord fighting another battle is "close by" and named when a forecast leaves him out (KNOWN-FAULTS 46).</summary>
        private const double FightingCloseBy = 24;

        private static bool Eq(string a, string b) => a != null && b != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>A party of the view that is the human player's, or an army he leads (0.17.3: the bridge marks it in_person).</summary>
        internal static bool InPerson(JsonObject o) => o?["in_person"] is JsonValue v && v.TryGetValue(out bool b) && b;

        /// <summary>The note a battle forecast adds when the human player fights in it (0.17.3).</summary>
        internal const string HumanNote = "- The human player fights this one in person (his party, or an army he leads, is on a side): it is fought on the spot, so only the lords and bands within 3 of it when it begins, and the armies of its leaders, take part (3.75 while he is in a siege; a storm he leads or defends: the siege camp and those inside), and nobody else arrives. These rules do not count him: he is worth about a quarter more than his side's strength (at even strength he wins; with yours a quarter above his it could go either way; above that you will probably win), and his record (lookups/the_human_player.txt) moves that bar. No enemy army retreats from him in such a battle, whatever these rules say: one that loses to him in the open is gone from the map.";

        /// <summary>An answer, or what went wrong in words (never an exception into the call).</summary>
        private static string Safe(Func<string> answer)
        {
            try { return answer(); }
            catch (Exception e) when (e is InvalidOperationException || e is ArgumentException || e is NullReferenceException || e is IndexOutOfRangeException || e is FormatException || e is System.Text.Json.JsonException || e is IOException)
            { return "The answer could not be worked out (" + e.Message + ")."; }
        }

        // ---------- roads in ----------

        public string RoadsIn(JsonObject args)
        {
            JsonObject view = ReadView();
            if (view == null) return "Your realm's view is not ready yet; ask again in a moment.";
            WalkMap m = MapFor(_root, (string)view["map"]);
            if (m == null) return "The map is not ready yet, so the roads cannot be worked out.";
            string toQ = Str(args["to"])?.Trim().Trim('[', ']');
            Place target = m.Places.FirstOrDefault(p => Eq(p.Id, toQ)) ?? m.Places.FirstOrDefault(p => Words.Plain(p.Name) == Words.Plain(toQ ?? ""));
            if (target == null) return "No holding called " + (toQ ?? "(nothing)") + ".";
            double asked = Num(args["hours_out"]);
            double hoursOut = Math.Max(3, Math.Min(48, !double.IsNaN(asked) && asked > 0 ? asked : 12));
            Pace lone = Pace.FromSpeed(3.5f), army = Pace.FromSpeed(1.6f);
            float outUnits = (float)(hoursOut * GamePace.DayAverage(lone));
            float tx = target.Gx != 0 || target.Gy != 0 ? target.Gx : target.X, ty = target.Gx != 0 || target.Gy != 0 ? target.Gy : target.Y;
            // their castles and towns, nearest first
            var sources = new List<(Place p, string realm)>();
            if (view["enemy_holdings"] is JsonObject eh)
                foreach (KeyValuePair<string, JsonNode> kv in eh)
                    foreach (JsonNode n in kv.Value as JsonArray ?? new JsonArray())
                    {
                        Place p = m.Places.FirstOrDefault(x => Eq(x.Id, Str(n)));
                        if (p != null && !Eq(p.Id, target.Id)) sources.Add((p, kv.Key));
                    }
            if (sources.Count == 0) return "No castle or town of a realm at war with you is known.";
            var near = sources.OrderBy(s => WalkMap.Dist(s.p.X, s.p.Y, tx, ty)).Where(s => WalkMap.Dist(s.p.X, s.p.Y, tx, ty) <= 350).Take(30).ToList();
            var ways = new List<(Place p, string realm, float[] spot, float length)>();
            foreach ((Place p, string realm) in near)
            {
                RouteResult r;
                lock (Gate) r = _finder.Find(p.Gx != 0 || p.Gy != 0 ? p.Gx : p.X, p.Gx != 0 || p.Gy != 0 ? p.Gy : p.Y, tx, ty);
                if (r == null || !r.Ok || r.Length < outUnits * 0.6f) continue;
                ways.Add((p, realm, PointBack(r.Points, outUnits), r.Length));
            }
            if (ways.Count == 0) return "No road from their castles and towns reaches " + target.Name + " from far enough out.";
            // roads that pass the same spot are one road in
            var groups = new List<List<(Place p, string realm, float[] spot, float length)>>();
            foreach (var w in ways.OrderBy(w => w.length))
            {
                var g = groups.FirstOrDefault(x => WalkMap.Dist(x[0].spot[0], x[0].spot[1], w.spot[0], w.spot[1]) <= 10);
                if (g != null) g.Add(w); else groups.Add(new List<(Place, string, float[], float)> { w });
            }
            var lines = new List<string> { "THE ROADS INTO " + target.Name + " [" + target.Id + "] from the castles and towns of the realms at war with you (the " + ways.Count + " nearest that have a way there)" };
            foreach (var g in groups.OrderByDescending(x => x.Count).ThenBy(x => x[0].length).Take(6))
            {
                float sx = g[0].spot[0], sy = g[0].spot[1];
                string from = WalkMap.Compass(tx, ty, sx, sy);
                var places = g.OrderBy(x => x.length).Select(x => x.p.Name + " (" + x.realm + ", " + Words.N(x.length) + " by the way)").ToList();
                lines.Add("- From the " + from + ", by " + m.Describe(sx, sy) + " [" + Explain.SpotId(sx, sy) + "]: the way in from " + g.Count + (g.Count == 1 ? " place" : " places") + ": "
                          + string.Join("; ", places.Take(5)) + (places.Count > 5 ? "; and " + (places.Count - 5) + " more" : "") + ". A watch there sees a lone lord about "
                          + Words.N(hoursOut) + " hours before it reaches the walls, an army of 2,000 about " + Words.N(outUnits / GamePace.DayAverage(army)) + ".");
            }
            if (groups.Count > 6) lines.Add("- And " + (groups.Count - 6) + " more roads, each from fewer places.");
            lines.Add("(Hours at a lone lord's speed of 3.5 and an army's of 1.6, on open ground, night counted. A lord sees about 10 to 15 around it, an army farther.)");
            Log(new { at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), campaign = _campaign, realm = _realm, poke = _poke, call = _call, tool = RoadsName, to = target.Id, hours_out = hoursOut, lines });
            return string.Join("\n", lines);
        }

        /// <summary>The point a given length back along a way from its end.</summary>
        private static float[] PointBack(List<float[]> pts, float back)
        {
            float left = back;
            for (int i = pts.Count - 1; i > 0; i--)
            {
                float[] a = pts[i], b = pts[i - 1];
                float len = WalkMap.Dist(a[0], a[1], b[0], b[1]);
                if (len >= left) return new[] { a[0] + (b[0] - a[0]) * left / len, a[1] + (b[1] - a[1]) * left / len };
                left -= len;
            }
            return pts[0];
        }
    }
}
