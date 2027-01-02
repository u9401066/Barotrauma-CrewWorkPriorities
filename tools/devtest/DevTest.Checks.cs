using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The self-test and the measurements.</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// Every bot says vanilla's quiet lines (fireturret, killedtarget with a different target each) and one that isn't
        /// on the list (outofammo): the quiet ones should go out once for the crew, the other one from everyone.
        /// The lines that get through show up as chat lines in the server output.
        /// </summary>
        private static void QuietTest()
        {
            var bots = Character.CharacterList.Where(c => Speech.CanSpeak(c)).Take(4).ToList();
            if (bots.Count < 2)
            {
                Log("quiet：要至少 2 個能說話的 bot", Color.Orange);
                return;
            }
            string before = Speech.Summary();
            int i = 0;
            foreach (var bot in bots)
            {
                i++;
                bot.Speak($"（測試 {i}）開火！", null, 0f, "fireturret".ToIdentifier(), 0f);
                bot.Speak($"（測試 {i}）目標已死", null, 0f, $"killedtarget{9000 + i}".ToIdentifier(), 0f);
                bot.Speak($"（測試 {i}）沒彈藥了", null, 0f, "outofammo".ToIdentifier(), 0f);
            }
            Log($"quiet：{bots.Count} 個 bot 各說 fireturret、killedtarget、outofammo 一次；預期 fireturret 只出現 1 句、killedtarget 0 句（改由擊殺歡呼說），" +
                $"outofammo {bots.Count} 句（不在清單）｜之前：{before}");
            After(3, "quiet", () => Log($"quiet 之後：{Speech.Summary()}"));
            DelayedReportCheck(bots[0], bots[1]);
        }

        /// <summary>Exercise the real queue, cancellation and delivery with two speakers and one event.</summary>
        private static void DelayedReportCheck(Character first, Character relief)
        {
            if (!Speech.Policy.Caps || Speech.Policy.EventHold <= 0)
            {
                Log("quiet：事件去重未開啟，略過接報檢查", Color.Orange);
                return;
            }
            string key = $"cwpquiet.{GameClock.Now:R}";
            bool TryReport(Character who, string suffix, float delay) =>
                Speech.Say(who, Talk.Alert, Topic.Medic, "（測試）我來接手通報！", key + suffix, key, Speech.LifeWarning, 30f, delay);
            if (!TryReport(first, ".first", 1f))
            {
                Log("quiet：第一位無法發話，略過接報檢查", Color.Orange);
                return;
            }
            bool waited = !TryReport(relief, ".relief", 1f);
            Speech.Unsay(key + ".first");
            bool delivered = TryReport(relief, ".relief", 0f);
            bool held = !TryReport(first, ".again", 1f);
            Speech.Unsay(key + ".relief");
            Speech.Unsay(key + ".again");
            Log($"quiet：延遲通報先排隊 {waited}、取消後由第二位補報 {delivered}、已播不重複 {held}",
                waited && delivered && held ? Color.LightGreen : Color.Red);
        }

        /// <summary>
        /// The whole server process with CWP on and off in turns (CPU time per second of game time): what all its patches
        /// cost together, not only the timed ones.
        /// </summary>
        private static void CpuTest(int seconds)
        {
            var process = System.Diagnostics.Process.GetCurrentProcess();
            TimeSpan cpu = default;
            double wall = 0;
            var on = new List<double>();
            var off = new List<double>();
            bool enabled = Config.Enabled;
            int rounds = 6;
            void Mark()
            {
                process.Refresh();
                cpu = process.TotalProcessorTime;
                wall = System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
            }
            for (int i = 0; i < rounds; i++)
            {
                int n = i;
                After(1 + n * seconds, "cpu", () =>
                {
                    if (n > 0)
                    {
                        process.Refresh();
                        double took = (process.TotalProcessorTime - cpu).TotalMilliseconds / (System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency - wall);
                        (Config.Enabled ? on : off).Add(took);
                    }
                    Config.Enabled = n % 2 == 0;
                    Mark();
                });
            }
            After(1 + rounds * seconds, "cpu end", () =>
            {
                process.Refresh();
                double took = (process.TotalProcessorTime - cpu).TotalMilliseconds / (System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency - wall);
                (Config.Enabled ? on : off).Add(took);
                Config.Enabled = enabled;
                Log($"cpu 結果（伺服器整個程序，每秒 CPU 毫秒）：開 CWP {on.Average():0.0}（{string.Join("、", on.Select(x => $"{x:0}"))}）｜關 CWP {off.Average():0.0}（{string.Join("、", off.Select(x => $"{x:0}"))}）｜差 {on.Average() - off.Average():0.0} 毫秒");
            });
            Log($"cpu：開、關 CWP 輪流各 {seconds} 秒，共 {rounds} 段");
        }

        // ---------------- checks without a round (real prefabs: vanilla and every enabled mod) ----------------

        private static void SelfTest()
        {
            pass = fail = 0;
            // Zone of what an item is for (2.6 put nearly everything into the armory).
            var expected = new (string Id, Zone Zone)[]
            {
                ("weldingfueltank", Zone.Workshop), ("weldingtool", Zone.Workshop), ("plasmacutter", Zone.Workshop),
                ("wrench", Zone.Workshop), ("screwdriver", Zone.Workshop), ("iron", Zone.Workshop), ("steel", Zone.Workshop),
                ("batterycell", Zone.Engineering), ("fulguriumbatterycell", Zone.Engineering), ("fuelrod", Zone.Engineering),
                ("smg", Zone.Armory), ("smgmagazine", Zone.Armory), ("revolver", Zone.Armory), ("shotgun", Zone.Armory),
                // Neurotrauma's knife also cuts a tourniquet: still a weapon, not medicine (2.17 kept moving it to sick bay).
                ("divingknife", Zone.Armory),
                ("antibleeding1", Zone.Medical), ("antidama1", Zone.Medical), ("antibiotics", Zone.Medical),
                ("divingsuit", Zone.Airlock), ("divingmask", Zone.Airlock), ("oxygentank", Zone.Airlock),
            };
            foreach (var (id, zone) in expected)
            {
                if (!ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out ItemPrefab prefab)) { Log($"略過 {id}（沒有這個物品）", Color.Orange); continue; }
                var got = Storage.ZoneOf(prefab);
                Check($"分區 {prefab.Name.Value}[{id}] → {Storage.Name(zone)}", got == zone, $"得到 {Storage.Name(got)}");
            }
            var counts = ItemPrefab.Prefabs.GroupBy(p => Storage.ZoneOf(p)).ToDictionary(g => g.Key, g => g.Count());
            int total = counts.Values.Sum();
            Log("各區物品數：" + string.Join("、", counts.OrderBy(p => (int)p.Key).Select(p => $"{Storage.Name(p.Key)} {p.Value}")));
            counts.TryGetValue(Zone.Armory, out int armory);
            Check("軍械不超過全部物品四成", armory < total * 0.4, $"{armory}/{total}");

            // Refill tags on the vanilla prefabs.
            bool Tagged(string id, string tag) => ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out ItemPrefab p) && p.Tags.Contains(tag.ToIdentifier());
            Check("氧氣瓶可充氣（refillableoxygensource）", Tagged("oxygentank", "refillableoxygensource"));
            Check("電池可充電（mobilebattery）", Tagged("batterycell", "mobilebattery"));
            Check("氧氣瓶架是充氣處", Tagged("oxygentankshelf", "oxygentankrefiller"));
            Check("充電座是充電處", Tagged("chargingdock", "batterycellrecharger"));

            // Readiness substitutes: what counts as a painkiller / bleeding treatment.
            foreach (var (label, items, treats) in new[] { ("止痛", "antidama1,antidama2", "damage"), ("止血", "antibleeding1", "bleeding") })
            {
                var entry = new CarryEntry { Items = Config.SplitIds(items).ToArray(), Treats = Config.SplitIds(treats).ToArray() };
                var names = entry.Equivalents.OrderByDescending(p => p.Value).Select(p => ItemPrefab.Prefabs.TryGet(p.Key, out ItemPrefab ip) ? ip.Name.Value : p.Key.Value).ToList();
                Check($"整備「{label}」認得列出的藥和替代品", entry.Equivalents.Count >= 2, $"{names.Count} 種：{string.Join("、", names.Take(12))}");
            }

            // Pockets: a syringe and a wrench are packable (they have melee components), a real gun is not.
            Check("扳手不算武器（可收進工具帶）", ItemPrefab.Prefabs.TryGet("wrench".ToIdentifier(), out ItemPrefab wrench) && !(Weapons.Get(wrench).IsWeapon && ItemCatalog.Of(wrench)?.ToolTags.Count == 0),
                $"IsWeapon={Weapons.Get(wrench)?.IsWeapon} tools={ItemCatalog.Of(wrench)?.ToolTags.Count}");
            Check("衝鋒槍是武器（留在手邊）", ItemPrefab.Prefabs.TryGet("smg".ToIdentifier(), out ItemPrefab smg) && Weapons.Get(smg).IsWeapon);

            // Weapon ammo read like vanilla's RelatedItem (tags= too); an attachment slot (flashlight) is never ammo.
            // Glowing rounds (flares, glowing harpoons) are real ammo; an attachment lamp is not: guessed ammo never includes a lamp.
            var lamps = ItemPrefab.Prefabs.Where(p => p.ConfigElement?.Element?.Elements().Any(e => e.Name.LocalName.Equals("LightComponent", StringComparison.OrdinalIgnoreCase)) == true).ToList();
            var lampGuess = Weapons.All().Where(w => w.IsWeapon && w.AmmoSource == "推測" && lamps.Any(w.Rounds.Contains)).Select(w => w.Prefab.Identifier.Value).ToList();
            Check("推測出的彈藥不含會發光的配件", lampGuess.Count == 0, string.Join(",", lampGuess.Take(10)));
            if (ItemPrefab.Prefabs.TryGet("flashlight".ToIdentifier(), out ItemPrefab flashlight))
            {
                var users = Weapons.All().Where(w => w.IsWeapon && w.Rounds.Contains(flashlight)).Select(w => w.Prefab.Identifier.Value).ToList();
                Check("沒有武器把手電筒當彈藥", users.Count == 0, string.Join(",", users.Take(10)));
                Check("手電筒不歸軍械", Storage.ZoneOf(flashlight) != Zone.Armory, $"得到 {Storage.Name(Storage.ZoneOf(flashlight))}");
            }
            if (ItemPrefab.Prefabs.TryGet("scp_ump45".ToIdentifier(), out ItemPrefab ump))
            {
                var info = Weapons.Get(ump);
                Check("模組槍的彈藥讀得到 tags=（Coalition Heavy SMG）", info.AmmoSource == "需求" && info.Ammo.Contains("45ammo".ToIdentifier()) && (flashlight == null || !info.Rounds.Contains(flashlight)),
                    $"{string.Join(",", info.Ammo)}（{info.AmmoSource}）");
            }
            var guessed = Weapons.All().Count(w => w.IsWeapon && w.Ranged && w.AmmoSource == "推測");
            Log($"遠程武器彈藥來源：需求 {Weapons.All().Count(w => w.IsWeapon && w.Ranged && w.AmmoSource == "需求")}、推測 {guessed}、無 {Weapons.All().Count(w => w.IsWeapon && w.Ranged && w.Ammo.Length == 0)}");
            // The emergency repair core: fire safety and the damage-control dispatch (DevTest.EmergencyChecks).
            EmergencyChecks();
            // The fields of fire and the miner's wait (DevTest.CoverChecks).
            CoverChecks();

            // With a round: the loaded sub.
            var sub = Submarine.MainSub;
            if (sub != null)
            {
                var reactors = Item.ItemList.Where(i => i.Submarine == sub && i.GetComponent<Reactor>() != null).ToList();
                int decor = reactors.Count(WorldState.IsDecor);
                Check("潛艇有真的反應爐", reactors.Count - decor >= 1, $"反應爐 {reactors.Count} 個，裝飾 {decor} 個");
                // The fuel line counts the rods in real reactors only (some subs stack decorative ones around the real one).
                int rods = reactors.Where(r => !WorldState.IsDecor(r)).Sum(r => r.OwnInventory?.AllItems.Count(i => i.HasTag("reactorfuel".ToIdentifier())) ?? 0);
                var fuel = ReactorFuel.FuelOutlook();
                Check("整備清單不報裝飾反應爐", fuel.InReactor == rods, $"{ReactorFuel.OutlookText(fuel)}（真反應爐裡 {rods} 根）");
                EmergencyRoundChecks(sub);
                CoverRoundChecks();
                // 2.20.7's turret planner on this sub and crew (DevTest.GunnerySmoke): arcs, arrival, sector, plan, duty.
                GunnerySmoke(sub);
                StationsSmoke(sub); // 2.21.0: the station kinds on the board (DevTest.StationsSmoke).
            }
            // medical.xml and the entries the medical rules depend on (DevTest.MedRules).
            MedicalSelfTest();
            // Treatment beds (DevTest.SurgeryChecks): the rows, the bed aboard, who needs it.
            BedSelfTest();
            // Operating (DevTest.OperateChecks): the planner, the gates, the step machine.
            OperateSelfTest();
            // 2.20.0's medical core (DevTest.NtCareChecks): Neurotrauma's vital signs, off duty, the overrides, mannitol, the scanner.
            NtCareChecks();
            // 2.20.1 (DevTest.Radiation): radiation and fainting as signs, light duty, the report, aboard hazards, doses, the contract.
            RadiationChecks();
            EscortDownChecks();
            RescueChainChecks();
            // 2.20.5's ward rounds (DevTest.RoundsChecks): when, who, in which order, and what is said at the end.
            RoundsChecks();
            // 2.20.5's medicine stock (DevTest.MedStockChecks): the planner on made-up recipes, urgency, what is never salvaged.
            MedStockChecks();
            // 2.20.5's Neurotrauma coverage (DevTest.NtCoverageChecks): thresholds, the new signs, medical.xml's rows and operations.
            NtCoverageChecks();
            // Home's machine upkeep (2.20.5's outpost life support, folded in 2.20.6) and the air rescue (DevTest.RefuelChecks):
            // which machines, urgency, the order, which spare from where, who, where to.
            RefuelChecks();
            // 2.20.6's home scope (DevTest.HomeScopeChecks): when the station counts, places, the order, who may go, crises, origin, turrets.
            HomeScopeChecks();
            // 2.20.6's ownership boundary (DevTest.OwnershipChecks): storing by origin, taking across, the record, salvage, the guard.
            OwnershipChecks();
            // 2.20.6's knowing and air at home (DevTest.KnowingChecks): the air, the hostility rule, where intruders go, who speaks.
            KnowingChecks();
            // 2.20.6's damage control at home and the departure recall (DevTest.HomeDamageChecks): the station gate, who goes first,
            // the station's trouble, what stays behind, the recall's states, who hears which news.
            HomeDamageChecks();
            // 2.20.6's people at home (DevTest.PeopleChecks): where to take someone without air, what a rescue may take across
            // the dock, the sub first for rounds and standby, the station gate for first aid, the dwellers' care.
            PeopleChecks();
            // 2.20.6's movement, combat and gear at home (DevTest.MovementChecks): our station never away for the escort, which
            // room to leave by, the restock gate, whose suits, the way back in from the water, whose fresh cells, fabricators.
            MovementChecks();
            // 2.20.6's review fixes at home (DevTest.HomeReviewChecks): the cap keeps the first, the watch only for those leaving
            // the sub, stale sub repairs, patients on the life tier, air rooms, the level hold, the carry-back, spares, dwellers,
            // the crew's batches, the turrets, the fire team.
            HomeReviewChecks();
            UpkeepSmoke(); // 2.20.7's home upkeep on the real devices, machines, spares and reactors (DevTest.UpkeepSmoke)
            // 2.20.5's watchful waiting and the reserve of last doses (DevTest.WatchChecks): trends, the verdict, the fold.
            WatchChecks();
            // 2.20.5's treatments that do nothing and other mods' medical items (DevTest.EfficacyChecks): the verdict, the count, the rank.
            EfficacyChecks();
            // 2.20.5's other mods' medical items that declare nothing (DevTest.DerivationChecks): the verdict, the harm, the conditions.
            DerivationChecks();
            // 2.20.5's ban list (DevTest.BanChecks): the rows, who a row forbids what, missing items, the salvage rule.
            BanChecks();
            // 2.20.5's repairs of other mods' definitions (DevTest.ContentFixChecks): the move rule, the rewrite, skill aliases, extinguishers.
            ContentFixChecks();
            // 2.20.7's storage smoke checks on the loaded content and the sub/station of this round (DevTest.StorageSmoke).
            StorageSmoke();
            MedicalSmoke(); // 2.20.7: every medical item and character present (DevTest.MedicalSmoke): reusable, patients, urgency, the gate.
            // 2.20.7's escorts and getting home, on the loaded content and this round (DevTest.EscortSmoke).
            EscortSmoke();
            AssaultArmoryChecks();
            AssaultPlanChecks();
            AssaultGearChecks();
            PocketDutyChecks();
            HandOverChecks();
            GearWishChecks();
            PersonalGearChecks();
            AssaultBriefChecks();
            EmptiesSmoke(); // 2.20.7's empties on every loaded prefab and the empties at home now (DevTest.EmptiesSmoke).
            BagAllocationChecks();
            EscortBagChecks();
            CarrySmoke(); // 2.20.7's carry ledger on the bots of this round and what they carry (DevTest.CarrySmoke): claims, the lock, the bags.
            RodsSmoke(); // 2.20.7: every fuel rod and reactor present (DevTest.RodsSmoke): leftovers first, burn down, nothing burnable spent.
            RescueSmoke(); // 2.20.7: resuscitation, surgery for passengers, the mission's people (DevTest.RescueSmoke).
            // 2.21.0: the crew work board, each package's own checks on this round's real crew, sub and content.
            DomainSmoke(); // the pure rules on the live snapshot (DevTest.DomainSmoke)
            BoardSmoke(); // feed, leases, executor bands, journal, switches (DevTest.BoardSmoke)
            RosterSmoke(); // rows, players never assigned, claims as leases, PlayerWatch (DevTest.RosterSmoke)
            SweepSmoke(); // every site asking Roster.Free (DevTest.SweepSmoke)
            CareSmoke(); // the medical kinds and g2 (DevTest.CareSmoke)
            MindsSmoke(); // traits, strength 0, floors, lines (DevTest.MindsSmoke)
            MedicineSmoke(); // 2.21.1: every harmful affliction's treatments really work (DevTest.MedicineSmoke)
            Log($"自我測試：通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
        }
    }
}
