using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BannerlordAgents.WarRoom
{
    internal static partial class SelfTest
    {
        /// <summary>
        /// Dec 7, 2026: the war room's share of the faults in what the agent is told (docs/KNOWN-FAULTS.md 12, 15, 16, 46, 52), on the made-up map with the numbers of each
        /// fault's example where the map allows. The module's share is in the smoke test (Fixes0290C.cs).
        /// </summary>
        private static void Fixes0290CTests(string root)
        {
            string data = Path.Combine(root, "fix0290c-data");
            string oldRootEnv = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT");
            Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", data);
            Room.RootOverride = data;
            try
            {
                UnseenComersTests(data);
                FightingCloseByTests(data);
                SiegeCampAloneTests(data);
                EngagedTargetTests(data);
                SightingsPageTests(root);
            }
            finally
            {
                Environment.SetEnvironmentVariable("BANNERLORD_AGENTS_ROOT", oldRootEnv);
                Room.RootOverride = null;
            }
        }

        private static string Inv(double v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);

        private static string OwnLord(string id, string lord, string name, double x, double y, int men, int str, string extra = "") =>
            "{\"id\":\"" + id + "\",\"lord\":\"" + lord + "\",\"name\":\"" + name + "\",\"x\":" + Inv(x) + ",\"y\":" + Inv(y) + ",\"men\":" + men + ",\"strength\":" + str + ",\"morale\":80,\"tactics\":100,\"pace\":4" + extra + "}";

        private static string Enemy(string id, string lord, string name, double x, double y, int men, int str, double seen, string doing, string extra = "") =>
            "{\"id\":\"" + id + "\",\"lord\":\"" + lord + "\",\"name\":\"" + name + "\",\"relation\":\"enemy\",\"kind\":\"lord\",\"faction_name\":\"Dol Guldur\",\"men\":" + men + ",\"strength\":" + str
            + ",\"x\":" + Inv(x) + ",\"y\":" + Inv(y) + ",\"doing\":\"" + doing + "\",\"seen_hours\":" + Inv(seen) + ",\"march\":{\"base\":3.0}" + extra + "}";

        // ---------- 12: an enemy out of sight is timed from where he was seen, and said so, in a line of his own ----------

        private static void UnseenComersTests(string data)
        {
            // day 82: Nazgûl (94 men) and Urzara (372), last seen 22 hours ago some 25 west of the castle asked about, were "near it, in about 1 hours" at every place asked
            string view = "{\"hours\":1000,\"map\":\"test\",\"own\":[" + OwnLord("p_thal", "lord_thal", "Thalion", 38, 25, 900, 1800) + "],"
                          + "\"seen\":[],\"last_seen\":[" + Enemy("p_nz", "lord_1_48_2", "Nazgûl, the Shadow of the Northmen", 15, 25, 94, 300, 978, "holding position", ",\"near\":\"Aldburg\",\"near_distance\":7.1") + ","
                          + Enemy("p_uz", "lord_D4_1", "Urzara", 14, 24, 372, 700, 978, "going to Edoras", ",\"toward\":\"castle_e\",\"arrives_at\":985,\"near\":\"Aldburg\",\"near_distance\":8") + "],"
                          + "\"frontier\":[{\"id\":\"castle_e\",\"name\":\"Edoras\",\"kind\":\"castle\",\"faction_name\":\"Dol Guldur\",\"garrison\":100,\"militia\":50,\"defence\":260,\"wall_level\":1,\"x\":40,\"y\":25}],\"holdings\":[]}";
            string so = AskTool(MapTool(data, "c290", view), "battle_odds", "{\"ours\":[\"lord_thal\"],\"at\":\"castle_e\"}");
            Match nz = Regex.Match(so ?? "", @"Nazgûl, the Shadow of the Northmen \[lord_1_48_2\] \(94 men, last seen 22 hours ago near Aldburg; could be here within (\d+) hours of setting off from there\)");
            Match uz = Regex.Match(so ?? "", @"Urzara \[lord_D4_1\] \(372 men, seen marching to it, last seen 22 hours ago near Aldburg; could be here within (\d+) hours of setting off from there\)");
            Check(so != null && nz.Success && int.Parse(nz.Groups[1].Value) >= 8 && uz.Success && int.Parse(uz.Groups[1].Value) >= 8 && so.Contains("- Out of sight now, so each is timed from where your realm last saw him")
                  && !Regex.IsMatch(so, @"Nazgûl[^)]*near it, in about 1 hours") && !Regex.IsMatch(so, @"Urzara[^)]*in about 1 hours") && so.Contains("marching in: nobody seen"),
                  "KNOWN-FAULTS 12: enemies last seen 22 hours ago, 25 off, are timed from where they were seen (" + (nz.Success ? nz.Groups[1].Value : "?") + " and " + (uz.Success ? uz.Groups[1].Value : "?")
                  + " hours), said so in a line of their own, never \"near it, in about 1 hours\": " + so?.Replace("\n", " | "));
        }

        // ---------- 46: enemy lords fighting a battle close by join once it is over, or are named apart ----------

        private static void FightingCloseByTests(string data)
        {
            // doctrine run, day 146: the battle under way of Galden's 9 lords (3,764 men) against Kazrag; 10 Dol Guldur parties (1,280 men) about to finish Forim off 1 away,
            // and 14 more (3,194) finishing Idrún 6 away. Within 10 hours 26 lords had joined, and the kingdom lost all 3,764 men.
            string battle = "{\"key\":\"b146\",\"kind\":\"field\",\"place\":null,\"place_name\":null,\"town\":false,\"x\":40,\"y\":25,\"started\":994,\"hours_in\":6,\"ours\":\"attackers\",\"walls_worth\":1,"
                            + "\"us\":{\"healthy\":3764,\"casualties\":300,\"power\":2,\"advantage\":1.1,\"morale\":80,\"led_by\":\"Galden\",\"settlement_led\":false,\"parties\":[\"p_galden\"]},"
                            + "\"them\":{\"healthy\":2000,\"casualties\":400,\"power\":2,\"advantage\":1.1,\"led_by\":\"Kazrag\",\"settlement_led\":false,\"parties\":[\"p_kaz\"]},"
                            + "\"measured\":{\"hours\":6,\"hit_us\":1,\"hit_them\":1}}";
            string Seen(bool withFights) => "{\"hours\":1000,\"map\":\"test\",\"own\":[" + OwnLord("p_galden", "lord_galden", "Galden", 40, 25, 3764, 7500, ",\"doing\":\"fighting\",\"army_men\":3764,\"army_strength\":7500") + "],"
                          + "\"seen\":[" + Enemy("p_kaz", "lord_kaz", "Kazrag", 40.3, 25, 2000, 4000, 1000, "fighting") + ","
                          + Enemy("p_dga", "lord_dga", "Rhâzgar", 41, 25, 1280, 2560, 1000, "fighting", ",\"army_men\":1280") + ","
                          + Enemy("p_dgb", "lord_dgb", "Dûlmash", 46, 25, 3194, 6388, 1000, "fighting", ",\"army_men\":3194") + "],"
                          + "\"holdings\":[],\"battles\":[" + battle + "]"
                          + (withFights ? ",\"fights\":[{\"x\":40,\"y\":25,\"parties\":[\"p_galden\",\"p_kaz\"],\"ends_at\":1018},"
                                          + "{\"x\":41,\"y\":25,\"parties\":[\"p_dga\",\"p_forim\"],\"ends_at\":1000.6,\"winners\":[\"p_dga\"],\"winner_share\":0.99},"
                                          + "{\"x\":46,\"y\":25,\"parties\":[\"p_dgb\",\"p_idrun\"],\"ends_at\":1001.2,\"winners\":[\"p_dgb\"],\"winner_share\":0.98}]" : "") + "}";
            string with = AskTool(MapTool(data, "c290", Seen(true)), "battle_odds", "{\"ours\":[\"lord_galden\"],\"theirs\":[\"lord_kaz\"]}");
            string without = AskTool(MapTool(data, "c290", Seen(false)), "battle_odds", "{\"ours\":[\"lord_galden\"],\"theirs\":[\"lord_kaz\"]}");
            Check(with != null && with.StartsWith("BATTLE ODDS: a battle already under way") && with.Contains("Rhâzgar [lord_dga] (about 1,267 of his 1,280 men left after the battle he is fighting close by, which his side wins in about 1 hours by its clock; then here in about")
                  && with.Contains("Dûlmash [lord_dgb] (about 3,130 of his 3,194 men left") && Regex.IsMatch(with, @"Worst for you: [45]\w: they win") && with.Contains("1A: you win"),
                  "KNOWN-FAULTS 46: enemy lords fighting a battle close by join the forecast once their battle's clock ends it in their favour, with what they keep, and turn the worst way to \"they win\": " + with?.Replace("\n", " | "));
            Check(without != null && without.Contains("- Enemy lords fighting another battle close by, left out of these numbers: 2 lords, 4,474 men, 1.0 to 6.0 away: Rhâzgar [lord_dga] (1,280 men, 1.0 away, his battle's end not known to your realm)"),
                  "KNOWN-FAULTS 46: where their battle's end is not known, those left out are said (\"fighting close by: N lords, M men, D away\"): " + without?.Replace("\n", " | "));
            // the same lords seen fighting near a field fight asked fresh (not under way): the forecast says them too
            string fieldView = Seen(false).Replace(",\"battles\":[" + battle + "]", "").Replace("\"doing\":\"fighting\",\"army_men\":3764", "\"doing\":\"holding position\",\"army_men\":3764")
                                          .Replace("\"Kazrag\",\"relation\":\"enemy\",\"kind\":\"lord\",\"faction_name\":\"Dol Guldur\",\"men\":2000,\"strength\":4000,\"x\":40.3,\"y\":25,\"doing\":\"fighting\"",
                                                   "\"Kazrag\",\"relation\":\"enemy\",\"kind\":\"lord\",\"faction_name\":\"Dol Guldur\",\"men\":2000,\"strength\":4000,\"x\":40.3,\"y\":25,\"doing\":\"holding position\"");
            string field = AskTool(MapTool(data, "c290", fieldView), "battle_odds", "{\"ours\":[\"lord_galden\"],\"theirs\":[\"lord_kaz\"]}");
            Check(field != null && field.Contains("in the open") && field.Contains("- Enemy lords fighting another battle close by, left out of these numbers: 2 lords, 4,474 men"),
                  "KNOWN-FAULTS 46: a field fight asked fresh says the enemy lords fighting close by that it leaves out too: " + field?.Replace("\n", " | "));
        }

        // ---------- 16: one of your besieged holdings named alone takes its siege camp as theirs ----------

        private static void SiegeCampAloneTests(string data)
        {
            // Erebor under siege, days 87 to 139: "Name the enemies in theirs, or a castle or town in at." five times
            string view = "{\"hours\":1000,\"map\":\"test\",\"own\":[" + OwnLord("p_far", "lord_far", "Dáin", 60, 30, 1800, 3600) + "],"
                          + "\"seen\":[" + Enemy("p_lg", "lord_lg", "Lorgath", 21, 29, 900, 12000, 1000, "besieging Erebor", ",\"army_men\":6000,\"army_parties\":12,\"toward\":\"town_a\"") + "],"
                          + "\"holdings\":[{\"id\":\"town_a\",\"name\":\"Erebor\",\"kind\":\"town\",\"status\":\"under siege by Lorgath (Dol Guldur)\",\"garrison\":600,\"militia\":300,\"defence\":1500,\"wall_level\":3,\"x\":20,\"y\":30}]}";
            RouteTool t = MapTool(data, "c290", view);
            string storm = AskTool(t, "battle_odds", "{\"ours\":[\"lord_far\"],\"at\":\"town_a\"}");
            string strike = AskTool(t, "battle_odds", "{\"ours\":[\"lord_far\"],\"at\":\"town_a\",\"how\":\"strike\"}");
            Check(storm != null && storm.StartsWith("BATTLE ODDS: Lorgath [lord_lg] storming your Erebor [town_a]") && storm.Contains("(theirs: the siege camp at Erebor, as your realm sees it: Lorgath [lord_lg].)")
                  && storm.Contains("Besiegers: 6,000 men") && !storm.Contains("Name the enemies in theirs")
                  && strike != null && strike.StartsWith("BATTLE ODDS: Dáin [lord_far] strike the siege camp of Lorgath [lord_lg] at your Erebor [town_a]") && !strike.Contains("how = strike needs"),
                  "KNOWN-FAULTS 16: one of your besieged towns named alone is reckoned against its siege camp, the storm and the strike alike: " + storm?.Split('\n')[0] + " / " + strike?.Split('\n')[0]);
        }

        // ---------- 52: the engagement question says when its target is already in a battle ----------

        private static void EngagedTargetTests(string data)
        {
            // doctrine run, day 41: Vrâkmug, fighting Svedorn's 10 lords: "The fight begins when Dagnir gets there"
            string battle = "{\"key\":\"b41\",\"kind\":\"field\",\"place\":null,\"place_name\":null,\"town\":false,\"x\":40,\"y\":25,\"started\":996,\"hours_in\":4,\"ours\":\"attackers\",\"walls_worth\":1,"
                            + "\"us\":{\"healthy\":2600,\"casualties\":200,\"power\":2,\"advantage\":1.1,\"morale\":80,\"led_by\":\"Svedorn\",\"settlement_led\":false,\"parties\":[\"p_sv\"]},"
                            + "\"them\":{\"healthy\":1500,\"casualties\":300,\"power\":2,\"advantage\":1.1,\"led_by\":\"Vrâkmug\",\"settlement_led\":false,\"parties\":[\"p_vr\"]}}";
            string view = "{\"hours\":1000,\"map\":\"test\",\"own\":[" + OwnLord("p_sv", "lord_sv", "Svedorn", 40, 25, 2600, 5200, ",\"doing\":\"fighting\",\"march\":{\"base\":3.0}") + ","
                          + OwnLord("p_dag", "lord_dag", "Dagnir", 30, 25, 400, 800, ",\"march\":{\"base\":3.0}") + "],"
                          + "\"seen\":[" + Enemy("p_vr", "lord_vr", "Vrâkmug", 40.3, 25, 1500, 3000, 1000, "fighting") + "],\"holdings\":[],\"battles\":[" + battle + "]}";
            RouteTool t = MapTool(data, "c290", view);
            string e = AskTool(t, "engagement", "{\"ours\":[\"lord_dag\"],\"target\":\"lord_vr\"}");
            string free = AskTool(MapTool(data, "c290", view.Replace("\"name\":\"Vrâkmug\",\"relation\":\"enemy\",\"kind\":\"lord\",\"faction_name\":\"Dol Guldur\",\"men\":1500,\"strength\":3000,\"x\":40.3,\"y\":25,\"doing\":\"fighting\"",
                                                                                "\"name\":\"Vrâkmug\",\"relation\":\"enemy\",\"kind\":\"lord\",\"faction_name\":\"Dol Guldur\",\"men\":1500,\"strength\":3000,\"x\":40.3,\"y\":25,\"doing\":\"holding position\"")),
                                  "engagement", "{\"ours\":[\"lord_dag\"],\"target\":\"lord_vr\"}");
            string[] el = (e ?? "").Split('\n');
            Check(e != null && el.Length > 1 && el[1].StartsWith("- Vrâkmug is already in a battle with your lords, led on your side by Svedorn") && el[1].Contains("ask battle_odds with lord_vr in theirs")
                  && free != null && !free.Contains("already in a battle"),
                  "KNOWN-FAULTS 52: an engagement against an enemy already fighting your lords says so first and points to battle_odds; one against a free enemy does not: " + (el.Length > 1 ? el[1] : e));
        }

        // ---------- 15: the sightings page lists 40 and counts the rest ----------

        private static void SightingsPageTests(string root)
        {
            string channel = Path.Combine(root, "fix0290c-shelf");
            try { Directory.Delete(channel, true); } catch (DirectoryNotFoundException) { }
            Directory.CreateDirectory(channel);
            var enemies = new JsonArray();
            for (int i = 0; i < 6; i++) enemies.Add(new JsonObject { ["t"] = "- ENEMY Lord " + i + " [lord_e" + i + "] (Dol Guldur): 400 men, strength 800; 30.0 from your Orc Keep; holding position; seen by Bolg.", ["ids"] = new JsonArray("lord_e" + i) });
            for (int i = 0; i < 45; i++) enemies.Add(new JsonObject { ["t"] = "- ENEMY Caravan " + i + " [p_cv" + i + "] (Dol Guldur): 30 men, strength 25; 3.0 from your Orc Keep; going to Dale; seen by Orc Keep.", ["ids"] = new JsonArray("p_cv" + i) });
            enemies.Add(new JsonObject { ["t"] = "- SEEN EARLIER Lorgath [lord_lg] (Dol Guldur): army of 6,000 men, strength 12,000, last seen 40.0 from Dale, 5 hours ago, besieging Dale.", ["ids"] = new JsonArray("lord_lg") });
            var book = new JsonObject
            {
                ["poke"] = 3, ["hours"] = 1000, ["date"] = "Autumn 2, 1087, 00:00", ["realm"] = "orcs", ["realm_name"] = "Misty Mountain Orcs",
                ["lists"] = new JsonObject { ["lords"] = new JsonArray(), ["enemies"] = enemies, ["holdings"] = new JsonArray(), ["orders"] = new JsonArray(), ["captives"] = new JsonArray(), ["realm"] = new JsonArray(), ["purse"] = new JsonArray(), ["allies"] = new JsonArray(), ["diplomacy"] = new JsonArray(), ["votes"] = new JsonArray() },
                ["pages"] = new JsonObject()
            };
            var shelf = new Shelf(channel);
            ShelfInput In(JsonObject b) => new ShelfInput
            {
                Book = b, View = (JsonObject)JsonNode.Parse("{\"load_id\":\"load1\",\"hours\":1000,\"own\":[],\"holdings\":[]}"), Poke = 3, Campaign = "c", LoadId = "load1", RealmName = "Misty Mountain Orcs",
                Date = "Autumn 2, 1087, 00:00", Hours = 1000, ToolsText = "ORDERS YOU CAN GIVE\n\nTools:\n- **goto** (at: any holding): goes.\n", Receipts = new List<string>()
            };
            shelf.Build(In(book));
            string page = File.ReadAllText(Path.Combine(channel, Shelf.DirName, "intelligence", "sightings.md"));
            int listed = Regex.Matches(page, @"^- ENEMY ", RegexOptions.Multiline).Count + Regex.Matches(page, @"^- (Lord|Caravan) \d+ \[", RegexOptions.Multiline).Count;
            Check(page.Contains("Lord 5 [lord_e5]") && page.Contains("Caravan 33 [p_cv33]") && !page.Contains("Caravan 34 [p_cv34]") && page.Contains("- And 11 more further off, not listed here")
                  && page.Contains("Lorgath [lord_lg]"),
                  "KNOWN-FAULTS 15: the sightings page lists the first 40 parties in view (the 6 lords first) and says \"and 11 more further off\" (" + listed + " lines)");
            // a caravan's strength is measured now: a strong one coming into view is not flagged as news, an enemy lord as strong is
            var next = (JsonObject)book.DeepClone();
            ((JsonArray)next["lists"]["enemies"]).Insert(0, new JsonObject { ["t"] = "- ENEMY Ghâsh [lord_e9] (Dol Guldur): 300 men, strength 450; 20.0 from your Orc Keep; holding position; seen by Bolg.", ["ids"] = new JsonArray("lord_e9"), ["k"] = "lord" });
            ((JsonArray)next["lists"]["enemies"]).Insert(1, new JsonObject { ["t"] = "- ENEMY Great Caravan [p_cv99] (Dol Guldur): 90 men, strength 450; 4.0 from your Orc Keep; going to Dale; seen by Orc Keep.", ["ids"] = new JsonArray("p_cv99"), ["k"] = "caravan" });
            shelf.Build(In(next));
            string changes = File.ReadAllText(Path.Combine(channel, Shelf.DirName, "intelligence", "changes.md"));
            Check(changes.Contains("Ghâsh") && !changes.Contains("Great Caravan"),
                  "KNOWN-FAULTS 15: a caravan of strength 450 coming into view is no change to flag; an enemy lord of the same strength is: " + changes.Replace("\n", " | "));
        }
    }
}
