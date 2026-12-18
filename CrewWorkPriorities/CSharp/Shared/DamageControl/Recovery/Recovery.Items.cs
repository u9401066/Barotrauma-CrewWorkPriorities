// 2.22.5 K2 (SPEC-2.22.5 §3.2 table, §3.4 R4, §3.5 R5, R8): the item builders per incident kind and the probes of the gate
// items and the report items. Gate items hold the checklist open; report items are listed in its completion line only.
//   Breach (hull h): Doors (logged doors of h and its flooded neighbours), Survey (h and those), Suits | Welders, Tanks, Power
//   Fire (hull h):   Doors (logged doors of h's compartment), Extinguishers (h), Survey (h), Suits | Power
//   EnemyVessel (s): Reload, Armour, Survey (the hulls hit), Suits | Seal, Pumps, Treat, Salvage (s), BattleDoors
// BattleDoors (2.22.6, ROADMAP §5.y; A38 retired): the report counts exactly the doors BattleDoors keeps shut (BattleDoors.KeptShut:
// shut by it and not reopened, or kept shut by its own rule).
// 2.22.7 K1 (SPEC-2.22.7 §3.3 L5): Welders and Tanks read the stock ledger's target (ShipLedger.TryWant) and its need: pending
// while the ledger has a gap with work, waived with the reason once its first remedy is advice or an announcement; with
// <StockFixes ledger> off (or no target written yet), 2.22.6 (StockTargets' docked gaps, waived at sea).
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The checklists' items: their builders and probes.</summary>
    internal static partial class Recovery
    {
        /// <summary>A neighbour with this much water now (%) was flooded with the breach (and a room is not dry before it).</summary>
        private const float FloodedWater = 5f;
        /// <summary>A door shut this long before the incident was detected still counts as shut for it (s).</summary>
        private const double DoorSlack = 60.0;
        /// <summary>At most this many rooms are surveyed after a fight.</summary>
        private const int MaxVesselSurvey = 8;
        /// <summary>Scratch for the doors BattleDoors keeps shut (the BattleDoors report item).</summary>
        private static readonly List<Door> keptDoors = new List<Door>();

        /// <summary>Survey: since when a hull's visit counts (its first probe, the run's start), by hull id.</summary>
        private static readonly Dictionary<int, double> surveyFrom = new Dictionary<int, double>();
        /// <summary>Extinguishers: the fire's Detected time, by the fire's hull id.</summary>
        private static readonly Dictionary<int, double> extSince = new Dictionary<int, double>();
        /// <summary>Suits: the earliest Detected time of the incidents whose suits are still out (NaN: none).</summary>
        private static double suitsSince = double.NaN;
        /// <summary>Suits: the most worn since then (the item's "5" of 5/5).</summary>
        private static int suitsWant;
        /// <summary>Reload: the most needy loaders seen (the item's want).</summary>
        private static int reloadWant;
        /// <summary>Reload (r3a-1): since when no needy loader was servable and the keeper idle (NaN: not so now).</summary>
        private static double reloadIdleSince = double.NaN;
        /// <summary>Reload (r4a-2): the needy loaders when the shortage was last given up (−1: none since; asked again unchanged, waived at once; r5a-2: forgotten by <see cref="WatchReload"/> once the count changes).</summary>
        private static int reloadWaived = -1;
        /// <summary>Reload (r3a-1): the last probe (a gap, the list held, starts the shortage wait again).</summary>
        private static double reloadProbedAt = double.NegativeInfinity;
        /// <summary>Reload (r3a-1): a probe gap longer than this (s) restarts the shortage wait (the probe runs once a second).</summary>
        private const double ReloadProbeGap = 5.0;
        /// <summary>The incident kinds on a room (their hulls are surveyed after a fight).</summary>
        private static readonly IncidentKind[] HazardKinds = { IncidentKind.Breach, IncidentKind.Fire };
        /// <summary>Scratch: rooms.</summary>
        private static readonly List<Hull> rooms = new List<Hull>();
        /// <summary>Scratch: logged shuts.</summary>
        private static readonly List<DoorControl.ShutEntry> logged = new List<DoorControl.ShutEntry>();
        /// <summary>Scratch: door ids already added.</summary>
        private static readonly HashSet<int> added = new HashSet<int>();
        /// <summary>Scratch: live incidents.</summary>
        private static readonly List<(int Key, IncidentState State)> live = new List<(int, IncidentState)>();
        /// <summary>Scratch: the stock gaps.</summary>
        private static readonly List<StockGap> gaps = new List<StockGap>();
        /// <summary>Scratch: idle pumps.</summary>
        private static readonly List<Pump> pumps = new List<Pump>();

        /// <summary>A breach's items (§3.2): its room and the neighbours flooded with it.</summary>
        private static void BuildBreach(int key, double since, List<ChecklistItem> into)
        {
            var hull = HullOf(key);
            if (hull == null) { return; }
            rooms.Clear();
            rooms.Add(hull);
            foreach (var gap in hull.ConnectedGaps)
            {
                if (gap == null || !gap.IsRoomToRoom) { continue; }
                foreach (var e in gap.linkedTo)
                {
                    if (e is Hull n && n != hull && !n.IsWetRoom && HomeScope.IsHome(n.Submarine) && !rooms.Contains(n) &&
                        (gap.ConnectedDoor == null || n.WaterPercentage >= FloodedWater)) { rooms.Add(n); }
                }
            }
            AddDoors(since, into);
            foreach (var room in rooms) { into.Add(Item(RecoveryItemKind.Survey, room.ID, ItemClass.Gate)); }
            AddSuits(since, into);
            into.Add(Item(RecoveryItemKind.Welders, 0, ItemClass.Report));
            into.Add(Item(RecoveryItemKind.Tanks, 0, ItemClass.Report));
            if (Blackout(since)) { into.Add(Item(RecoveryItemKind.Power, 0, ItemClass.Report)); }
        }

        /// <summary>A fire's items (§3.2): the doors shut around its compartment, the extinguishers, its room.</summary>
        private static void BuildFire(int key, double since, List<ChecklistItem> into)
        {
            var hull = HullOf(key);
            if (hull == null) { return; }
            rooms.Clear();
            rooms.AddRange(FireSafety.Compartment(hull));
            AddDoors(since, into);
            extSince[hull.ID] = extSince.TryGetValue(hull.ID, out double was) ? Math.Min(was, since) : since;
            into.Add(Item(RecoveryItemKind.Extinguishers, hull.ID, ItemClass.Gate));
            into.Add(Item(RecoveryItemKind.Survey, hull.ID, ItemClass.Gate));
            AddSuits(since, into);
            if (Blackout(since)) { into.Add(Item(RecoveryItemKind.Power, 0, ItemClass.Report)); }
        }

        /// <summary>An enemy vessel's items (§3.2; PostBattle's list fields, F13): reload, armour, the hulls hit, suits; the reports.</summary>
        private static void BuildVessel(int key, double since, List<ChecklistItem> into)
        {
            into.Add(AmmoStock.Settings.Enabled ? Item(RecoveryItemKind.Reload, 0, ItemClass.Gate) : Item(RecoveryItemKind.Reload, 0, ItemClass.Gate, ItemStatus.Waived, "補彈關閉"));
            into.Add(Item(RecoveryItemKind.Armour, 0, ItemClass.Gate));
            added.Clear();
            foreach (var gap in DamageControl.KnownBreaches)
            {
                foreach (var e in gap.linkedTo)
                {
                    if (e is Hull h && HomeScope.IsHome(h.Submarine) && added.Count < MaxVesselSurvey && added.Add(h.ID)) { into.Add(Item(RecoveryItemKind.Survey, h.ID, ItemClass.Gate)); }
                }
            }
            foreach (var kind in HazardKinds)
            {
                live.Clear();
                IncidentBook.Of(kind, live);
                foreach (var (hullId, _) in live)
                {
                    if (added.Count < MaxVesselSurvey && added.Add(hullId)) { into.Add(Item(RecoveryItemKind.Survey, hullId, ItemClass.Gate)); }
                }
            }
            AddSuits(since, into);
            into.Add(Item(RecoveryItemKind.Seal, 0, ItemClass.Report));
            into.Add(Item(RecoveryItemKind.Pumps, 0, ItemClass.Report));
            into.Add(Item(RecoveryItemKind.Treat, 0, ItemClass.Report));
            into.Add(Item(RecoveryItemKind.Salvage, key, ItemClass.Report));
            into.Add(Item(RecoveryItemKind.BattleDoors, 0, ItemClass.Report));
        }

        /// <summary>The logged doors of <see cref="rooms"/> shut since the incident (or just before it), one item each.</summary>
        private static void AddDoors(double since, List<ChecklistItem> into)
        {
            added.Clear();
            logged.Clear();
            foreach (var room in rooms) { DoorControl.LoggedOn(room.ID, logged); }
            foreach (var entry in logged)
            {
                if (entry.Door?.Item == null || entry.Time < since - DoorSlack || !added.Add(entry.Door.Item.ID)) { continue; }
                into.Add(Item(RecoveryItemKind.Doors, entry.Door.Item.ID, ItemClass.Gate));
            }
        }

        /// <summary>The suits item; its "since" is the earliest of the incidents whose suits are still out.</summary>
        private static void AddSuits(double since, List<ChecklistItem> into)
        {
            suitsSince = double.IsNaN(suitsSince) ? since : Math.Min(suitsSince, since);
            into.Add(Item(RecoveryItemKind.Suits, 0, ItemClass.Gate));
        }

        /// <summary>
        /// Survey (R4): Done when the upkeep round or a seen clue visited the room after the item's first probe (the run had
        /// started); the first probe asks for an early round with the room first (AskSurvey). Waived "沒人巡查" only with the
        /// upkeep round switched off; "開關關閉" with &lt;IncidentFixes survey&gt; off; "巡查到不了的房間" for a room the round
        /// never walks into (Upkeep.Surveyable).
        /// </summary>
        private static ItemProbe ProbeSurvey(int hullId)
        {
            if (!Fixes.IncidentSurvey.On) { return Waive("開關關閉"); }
            if (!Upkeep.Settings.Enabled || !Upkeep.Settings.Round) { return Waive("沒人巡查"); }
            var hull = HullOf(hullId);
            if (hull == null) { return Waive("房間不見了"); }
            // 2.22.5 review (survey-2): a room the round never walks into (a wet room such as a ballast tank, airlock or docking
            // port, or one without a waypoint) could never be Done: waived with its reason instead of giving the list up.
            if (!Upkeep.Surveyable(hull)) { return Waive("巡查到不了的房間"); }
            if (!surveyFrom.TryGetValue(hullId, out double from))
            {
                from = Timing.TotalTime;
                surveyFrom[hullId] = from;
            }
            if (Upkeep.Visited(hull, from) || Investigation.SeenIn(hull, from))
            {
                surveyFrom.Remove(hullId);
                surveyAsk.Remove(hullId);
                // 2.22.5 recheck 2 (r2a-6): a later survey of the room this round is named in the journal again.
                askNamed.Remove(hullId);
                return Done();
            }
            // 2.22.5 recheck 2 (r2a-3): asked on every pending probe, not only the first (a Hold drops the ask while the list
            // waits; back to running, the room is asked for again).
            surveyAsk.Add(hullId);
            return Wait("等巡查");
        }

        /// <summary>
        /// Suits (R5): Done when no bot still wears a suit donned since the incidents (a player's suit is never counted); each
        /// probe (the ship quiet, the run started) sets the stow deadline of the suits worn now. 2.22.5 review (survey-4): asked
        /// every probe, not once, so a suit put on in a later incident gets a deadline too (an earlier one stays: Math.Min).
        /// </summary>
        private static ItemProbe ProbeSuits()
        {
            if (!Fixes.ShipSuitDeadline.On) { return Waive("開關關閉"); }
            double now = Timing.TotalTime;
            DivingGear.StowDeadline(now);
            int worn = DivingGear.WornSince(double.IsNaN(suitsSince) ? now : suitsSince);
            suitsWant = Math.Max(suitsWant, worn);
            if (worn > 0) { return Wait($"還有 {worn} 件沒收", suitsWant - worn, suitsWant); }
            int want = suitsWant;
            suitsSince = double.NaN;
            suitsWant = 0;
            return Done(want, want);
        }

        /// <summary>
        /// Extinguishers (R8): Done when every extinguisher taken out of its bracket since the fire is back (one a player keeps
        /// counts as back: players are not assigned). 2.22.5 review (experience-3): Waived with &lt;Extinguishers&gt; off, as
        /// Reload is with the ammo keeper off (nothing of CWP's refills a bracket then).
        /// </summary>
        private static ItemProbe ProbeExtinguishers(int hullId)
        {
            if (!Extinguishers.Settings.Enabled) { return Waive("滅火器整備關閉"); }
            var hull = HullOf(hullId);
            if (hull == null) { return Waive("房間不見了"); }
            double since = extSince.TryGetValue(hullId, out double s) ? s : Timing.TotalTime;
            var (returned, taken) = Extinguishers.Returns(hull, since);
            if (returned >= taken)
            {
                extSince.Remove(hullId);
                return Done(returned, taken);
            }
            return Wait($"還有 {taken - returned} 支沒放回", returned, taken);
        }

        /// <summary>
        /// Reload: Done when no loader needs ammunition (AmmoStock.NeedyLoaders); Waived with the ammo keeper off. 2.22.5
        /// recheck 2 (r2b-1): Waived "n 座沒有可換的滿箱" when loaders still need ammunition but none of them can be served
        /// (no full spare that fits, no swap under way, no box being made: AmmoStock.ServableLoaders), so a fight that used up
        /// the spares is said in the completion line instead of holding the list until it gives up. 2.22.5 recheck 3 (r3a-1):
        /// the shortage is given up only after <see cref="AmmoStock.ShortageSettle"/> s with nothing servable and the keeper
        /// idle (<see cref="AmmoStock.Working"/>: a make, top-up or merge under way waits), and (r3a-2) as a passing waive.
        /// 2.22.5 recheck 4: the wait is at most half the list's deadline (r4a-3, recoverydeadline may be below it), and a
        /// passing waive asked again with the same shortage (as many needy loaders, none servable, the keeper idle for them)
        /// is waived again at once (r4a-2: the settle is not spent twice on an unchanged shortage).
        /// </summary>
        private static ItemProbe ProbeReload()
        {
            if (!AmmoStock.Settings.Enabled) { return Waive("補彈關閉"); }
            double now = Timing.TotalTime;
            if (now - reloadProbedAt > ReloadProbeGap) { reloadIdleSince = double.NaN; }
            reloadProbedAt = now;
            int needy = AmmoStock.NeedyLoaders();
            reloadWant = Math.Max(reloadWant, needy);
            if (needy > 0)
            {
                int servable = AmmoStock.ServableLoaders();
                if (servable > 0 || AmmoStock.Working)
                {
                    reloadIdleSince = double.NaN;
                    reloadWaived = -1;
                    return Wait($"還有 {(servable > 0 ? servable : needy)} 座要補", reloadWant - needy, reloadWant);
                }
                double settle = Math.Min(AmmoStock.ShortageSettle, Fixes.RecoveryDeadline.Value * 0.5);
                if (double.IsNaN(reloadIdleSince)) { reloadIdleSince = needy == reloadWaived ? now - settle : now; }
                bool givenUp = now - reloadIdleSince >= settle;
                if (!givenUp) { return Wait($"{needy} 座沒有可換的滿箱，等補彈", reloadWant - needy, reloadWant); }
                reloadWant = 0;
                reloadIdleSince = double.NaN;
                reloadWaived = needy;
                return Waive($"{needy} 座沒有可換的滿箱", transient: true);
            }
            reloadWaived = -1;
            reloadIdleSince = double.NaN;
            int want = reloadWant;
            reloadWant = 0;
            return Done(want, want);
        }

        /// <summary>
        /// 2.22.5 recheck 5 (r5a-2): once a second while a shortage waive is remembered, the needy loaders are counted; any
        /// change (a refill in the calm, another loader emptied) forgets it, so a later shortage with the same count gets the
        /// whole settle again (the keeper may be about to make boxes). Only a shortage unchanged since the waive skips it.
        /// </summary>
        private static void WatchReload()
        {
            if (reloadWaived < 0) { return; }
            if (!AmmoStock.Settings.Enabled || AmmoStock.NeedyLoaders() != reloadWaived) { reloadWaived = -1; }
        }

        /// <summary>Armour: Done when no battle armour is still to go back (CombatGear.Pending).</summary>
        private static ItemProbe ProbeArmour()
        {
            int pending = CombatGear.Pending();
            return pending > 0 ? Wait($"還有 {pending} 件沒歸還") : Done();
        }

        /// <summary>A report item (kept <see cref="ReportEvery"/> s by the caller).</summary>
        private static ItemProbe ProbeReport(RecoveryItemKind kind, int subject)
        {
            switch (kind)
            {
                case RecoveryItemKind.Power: return ProbePower();
                case RecoveryItemKind.Welders: return Stock(StockKind.WeldFuel);
                case RecoveryItemKind.Tanks: return Stock(StockKind.O2Tanks);
                case RecoveryItemKind.Seal: return Count(DamageControl.KnownBreaches.Count, "個");
                case RecoveryItemKind.Pumps:
                    DamageControl.IdlePumps(pumps);
                    return Count(pumps.Count, "台");
                case RecoveryItemKind.Treat: return Count(Hurt(), "人");
                case RecoveryItemKind.Salvage:
                    var sub = subject > 0 && subject <= ushort.MaxValue ? Entity.FindEntityByID((ushort)subject) as Submarine : null;
                    return Count(sub == null ? 0 : WreckSalvage.Candidates(sub), "件");
                case RecoveryItemKind.BattleDoors:
                    return BattleDoors.Settings.Enabled ? Count(KeptShut(), "扇") : Waive("戰鬥關門關閉");
                default: return Waive("不是回報項目");
            }
        }

        /// <summary>A count to report: Done at 0, otherwise Pending "n 個".</summary>
        private static ItemProbe Count(int n, string unit) => n > 0 ? Wait($"{n} {unit}", 0, n) : Done(0, 0);

        /// <summary>The sub's stock target of a kind: Done when met, Pending "have/want" when below; Waived without such a target.</summary>
        private static ItemProbe Stock(StockKind kind)
        {
            if (StockLedger.On && LedgerStock(kind) is ItemProbe fromLedger)
            {
                StockLedger.ReadBy("收尾", true);
                return fromLedger;
            }
            if (StockLedger.On) { StockLedger.ReadMissed("收尾", new StockId(kind)); }
            gaps.Clear();
            StockTargets.Gaps(HomeSide.Sub, gaps);
            foreach (var g in gaps)
            {
                if (g.Target.Kind != kind) { continue; }
                return g.Have < g.Want ? Wait($"{g.Have}/{g.Want}", g.Have, g.Want) : Done(g.Have, g.Want);
            }
            return Waive("沒有庫存目標");
        }

        /// <summary>
        /// 2.22.7 (K1): the stock ledger's view of a sub stock (null: it wrote no target for it last second): Done without a need,
        /// Pending "have/target" while its need's first remedy is work, Waived with the advice once nothing aboard can close it.
        /// The target is the top-up in port and the reorder point at sea (the kind's unit: welding fuel in tanks).
        /// </summary>
        private static ItemProbe? LedgerStock(StockKind kind)
        {
            var id = new StockId(kind);
            if (!ShipLedger.TryWant(id, out var want)) { return null; }
            float per = kind == StockKind.WeldFuel ? Math.Max(1f, Weights.Default.WeldFuelPerTank) : 1f;
            float target = (ShipMode.Mode == ShipModeState.Docked ? want.Want : want.ReorderPoint) / per;
            float have = ShipLedger.TryStock(id, out var level) ? level.Amount / per : 0f;
            int h = (int)Math.Floor(have), t = (int)Math.Ceiling(target);
            foreach (var need in ShipLedger.Needs)
            {
                if (!need.Key.Stock.Equals(id)) { continue; }
                var first = need.Remedies.Count > 0 ? need.Remedies[0].Kind : RemedyKind.None;
                if (first is RemedyKind.Advise or RemedyKind.Announce or RemedyKind.None) { return Waive($"船上補不到：{need.Label}（建議購買）"); }
                return Wait($"{have:0.#}/{target:0.#}", h, t);
            }
            return Done(h, t);
        }

        /// <summary>Hurt crew (PostBattle's "治療 c"): alive humans of ours below their full vitality.</summary>
        private static int Hurt()
        {
            int hurt = 0;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsDead && c.IsHuman && Sides.IsCrew(c) && c.CharacterHealth != null && c.Vitality < c.MaxVitality) { hurt++; }
            }
            return hurt;
        }

        /// <summary>The doors BattleDoors keeps shut now (its own set; 2.22.6 retires the A38 scan).</summary>
        private static int KeptShut()
        {
            keptDoors.Clear();
            BattleDoors.KeptShut(keptDoors);
            int n = keptDoors.Count;
            keptDoors.Clear();
            return n;
        }
    }
}
