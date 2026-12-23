using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 戰備水密門 (battle-stations doors). Fighting something outside the hull (monsters, an enemy sub), vanilla leaves
    /// every door as it was, so the first breach floods half the sub before anyone gets to a door. Here, a few seconds
    /// into a fight with nothing aboard, the open doors between rooms of our sub are shut from the bridge, like a door
    /// control panel would (hatches too, unless hatches="false"); a door someone is standing in is retried a moment later,
    /// airlocks, docking hatches and doors to the sea are left alone. The crew passes through as usual (bots close doors
    /// behind them). A door someone opened again during the fight is left open. After the all-clear the doors shut for
    /// battle are opened again — unless water would pour through or there is fire on the other side; those stay for
    /// damage control. Announced once each way. 2.22.8 (K2, SPEC-2.22.8 §3.3): every write goes through DoorGate.Set (writer
    /// Battle); with &lt;BoardFixes doorboard&gt; each door's close (Ship) or reopening (Rest) is first stated as a door intent and
    /// written only while it is the door's winner (a door a higher intent wants otherwise waits, or is kept shut after the fight).
    /// </summary>
    internal static partial class BattleDoors
    {
        internal static Module Register() => new Module("戰備水密門")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("BattleDoors", Settings.Load) }
        };

        /// <summary>&lt;BattleDoors&gt;: shut the doors between rooms in a fight outside, open them after.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool Hatches = true;
            public static bool Reopen = true;
            public static float Delay = 3f;
            public static float ReopenDelay = 20f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Hatches = r.Bool("hatches", true);
                Reopen = r.Bool("reopen", true);
                Delay = r.Float("delay", 3f, 0f, 60f);
                ReopenDelay = r.Float("reopendelay", 20f, 0f, 300f);
            }
        }

        private const double UpdateInterval = 1.0;
        private const float DoorwayRange = 120f;

        /// <summary>Doors we shut for this fight, and whether they are still meant to be shut.</summary>
        private static Dictionary<Door, bool> shut => Mine.shut;
        /// <summary>Doors still to shut (someone was in the way).</summary>
        private static HashSet<Door> pending => Mine.pending;
        /// <summary>
        /// 2.22.6 C0 (ROADMAP §5.y, A38): doors left shut after the all-clear (water or fire on a side, or reopen="false"),
        /// remembered until seen open or removed, for <see cref="KeptShut"/>. Bookkeeping only: nothing here acts on them.
        /// </summary>
        private static HashSet<Door> kept => Mine.kept;
        /// <summary>Scratch for the doors <see cref="kept"/> forgets.</summary>
        private static readonly List<Door> keptGone = new List<Door>();
        private static ref bool active => ref Mine.active;
        private static ref double fightSince => ref Mine.fightSince;
        private static ref double quietSince => ref Mine.quietSince;
        private static ref double nextUpdate => ref Mine.nextUpdate;
        private static ref int closedTotal => ref Mine.closedTotal;
        private static ref int reopenedTotal => ref Mine.reopenedTotal;

        public static void Reset()
        {
            shut.Clear();
            pending.Clear();
            kept.Clear();
            active = false;
            fightSince = quietSince = double.NaN;
            nextUpdate = 0;
            closedTotal = reopenedTotal = 0;
        }

        public static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextUpdate, now, UpdateInterval)) { return; }
            var mainSub = Submarine.MainSub;
            if (mainSub == null) { return; }
            ForgetOpened();
            // A fight from outside: combat with nothing aboard, under way.
            bool outsideFight = WorldState.InCombat && !WorldState.Boarded && !WorldState.Docked && !WorldState.AtOutpost;
            if (!active)
            {
                if (!Settings.Enabled || !outsideFight)
                {
                    fightSince = double.NaN;
                    return;
                }
                if (double.IsNaN(fightSince)) { fightSince = now; }
                // R20 hold: the doors close only after the fight has lasted Settings.Delay
                if (now - fightSince < Settings.Delay) { return; }
                Activate(mainSub);
                return;
            }
            // Someone opened a door we shut: they had a reason.
            foreach (var door in shut.Keys.ToList())
            {
                if (door.Item.Removed) { shut.Remove(door); }
                else if (shut[door] && door.IsOpen) { shut[door] = false; }
                // Opened to pass and closed again behind (vanilla bots do): still ours to reopen after the fight.
                else if (!shut[door] && door.IsClosed) { shut[door] = true; }
            }
            if (WorldState.InCombat)
            {
                quietSince = double.NaN;
                WantShut(now);
                foreach (var door in pending.ToList())
                {
                    if (door.Item.Removed || !door.IsOpen) { pending.Remove(door); continue; }
                    if (Blocked(door)) { continue; }
                    pending.Remove(door);
                    if (!Close(door)) { pending.Add(door); }
                }
                return;
            }
            if (double.IsNaN(quietSince)) { quietSince = now; }
            // R20 hold: the doors reopen only after the ship has been quiet for Settings.ReopenDelay
            if (now - quietSince < Settings.ReopenDelay) { return; }
            Deactivate();
        }

        private static void Activate(Submarine mainSub)
        {
            active = true;
            shut.Clear();
            pending.Clear();
            int closed = 0;
            foreach (var door in Door.DoorList)
            {
                if (!Candidate(door, mainSub)) { continue; }
                if (Blocked(door))
                {
                    pending.Add(door);
                    continue;
                }
                if (Close(door)) { closed++; }
                else { pending.Add(door); }
            }
            if (closed + pending.Count == 0)
            {
                Log.Line("[CWP 水密門] 進入戰鬥（敵人在船外）：船內的門都已經關著", Color.LightBlue);
                return;
            }
            Log.Line($"[CWP 水密門] 進入戰鬥（敵人在船外）→ 關上 {closed} 扇艙間的門{(pending.Count > 0 ? $"，{pending.Count} 扇有人站在門口，等一下再關" : "")}", Color.Orange);
            Speech.Say(Speech.Anyone(c => Speech.IsJob(c, "captain") || Speech.IsJob(c, "securityofficer")), Talk.Alert, Topic.Doors,
                "戰鬥警報！水密門關閉，過門記得隨手關。", "cwpbattledoors", 120f, crew: true);
        }

        private static void Deactivate()
        {
            active = false;
            fightSince = quietSince = double.NaN;
            pending.Clear();
            if (!Settings.Reopen)
            {
                // 2.22.6 C0 (A38): with reopen="false" every door still shut for the fight stays shut by this rule.
                foreach (var pair in shut)
                {
                    if (pair.Value && !pair.Key.Item.Removed && pair.Key.IsClosed) { kept.Add(pair.Key); }
                }
                shut.Clear();
                return;
            }
            int opened = 0;
            var keptNames = new List<string>();
            foreach (var pair in shut)
            {
                var door = pair.Key;
                if (!pair.Value || door.Item.Removed || !door.IsClosed || door.IsBroken || door.IsJammed || door.IsStuck) { continue; }
                var hulls = door.LinkedGap?.linkedTo.OfType<Hull>().ToList();
                if (hulls == null || hulls.Count != 2) { continue; }
                if (DoorControl.HoldsWater(door) || hulls.Any(h => h.FireSources.Count > 0 || h.WaterPercentage > 30f))
                {
                    keptNames.Add($"{Name(hulls[0])}|{Name(hulls[1])}");
                    kept.Add(door);
                    continue;
                }
                // 2.22.8 (K2): the reopening is this rule's Rest intent; a door another rule wants shut stays shut (kept).
                if (DoorIntents.BoardDecides)
                {
                    DoorIntents.Want(door, new DoorIntent(DoorWant.Open, Layer.Rest, 0f, DoorWhy.Battle, 0, GameClock.Now));
                    if (!DoorGate.Allows(door, true, DoorWriter.Battle))
                    {
                        keptNames.Add($"{Name(hulls[0])}|{Name(hulls[1])}");
                        kept.Add(door);
                        continue;
                    }
                }
                DoorGate.Set(door, true, DoorWriter.Battle, "戰後重開");
                opened++;
            }
            reopenedTotal += opened;
            shut.Clear();
            Log.Line($"[CWP 水密門] 戰鬥結束 → 打開 {opened} 扇{(keptNames.Count > 0 ? $"；{keptNames.Count} 扇有進水/火保持關閉（{string.Join("、", keptNames.Take(4))}）" : "")}", Color.LightGreen);
            if (opened > 0)
            {
                Speech.Say(Speech.Anyone(c => Speech.IsJob(c, "captain") || Speech.IsJob(c, "securityofficer")), Talk.Report, Topic.Doors,
                    keptNames.Count > 0 ? $"解除戰備，水密門打開了，{keptNames.Count} 扇有進水先關著。" : "解除戰備，水密門打開了。", "cwpbattledoorsoff", 120f, crew: true);
            }
        }

        /// <summary>An open, working door between two dry rooms of the same sub of ours (no airlock, no docking hatch).</summary>
        private static bool Candidate(Door door, Submarine mainSub)
        {
            if (door?.Item == null || door.Item.Removed || !WorldState.IsCrewSub(door.Item.Submarine)) { return false; }
            if (!door.IsOpen || door.IsBroken || door.IsJammed || door.IsStuck || door.BotsShouldKeepOpen) { return false; }
            if (door.IsHorizontal && !Settings.Hatches) { return false; }
            var gap = door.LinkedGap;
            if (gap == null || !gap.IsRoomToRoom) { return false; }
            var hulls = gap.linkedTo.OfType<Hull>().ToList();
            if (hulls.Count != 2 || hulls[0].Submarine != hulls[1].Submarine || hulls.Any(h => h.IsWetRoom)) { return false; }
            if (door.Item.linkedTo.Any(l => l is Item i && i.GetComponent<DockingPort>() != null)) { return false; }
            // Shut, a door the crew can't open (no access, no button near it) would cut them off for the whole fight.
            return CrewCanOpen(door);
        }

        private const float ButtonRange = 300f;

        /// <summary>Every managed bot aboard can open it: its own buttons, or a button within reach, with access.</summary>
        private static bool CrewCanOpen(Door door)
        {
            var crew = Character.CharacterList.Where(c => c.IsBot && Config.IsManagedBot(c) && WorldState.IsAvailable(c)).ToList();
            if (door.HasIntegratedButtons) { return crew.All(c => door.HasAccess(c)); }
            var buttons = door.Item.GetConnectedComponents<Controller>(recursive: true, connectionFilter: c => c.Name is "toggle" or "set_state");
            foreach (var linked in door.Item.linkedTo)
            {
                if (linked is Item item && item.GetComponent<Controller>() is Controller controller && !buttons.Contains(controller)) { buttons.Add(controller); }
            }
            var near = buttons.Where(b => b?.Item != null && !b.Item.Removed && Vector2.DistanceSquared(b.Item.WorldPosition, door.Item.WorldPosition) < ButtonRange * ButtonRange).ToList();
            return near.Count > 0 && crew.All(c => near.Any(b => b.HasAccess(c)));
        }

        /// <summary>Someone standing in the doorway (never shut a door on anyone).</summary>
        private static bool Blocked(Door door) => Character.CharacterList.Any(c =>
            !c.IsDead && !c.Removed && Vector2.DistanceSquared(c.WorldPosition, door.Item.WorldPosition) < DoorwayRange * DoorwayRange);

        /// <summary>
        /// Shuts <paramref name="door"/> for the fight; false: not now (2.22.8, the board deciding doors: its battle intent is not the
        /// door's winner, e.g. someone stuck behind it: retried with the pending doors).
        /// </summary>
        private static bool Close(Door door)
        {
            if (DoorIntents.BoardDecides)
            {
                DoorIntents.Want(door, new DoorIntent(DoorWant.Close, Layer.Ship, Weights.Default.DeviceLives, DoorWhy.Battle, 0, GameClock.Now));
                if (!DoorGate.Allows(door, false, DoorWriter.Battle)) { return false; }
            }
            DoorGate.Set(door, false, DoorWriter.Battle, "戰鬥關門");
            shut[door] = true;
            closedTotal++;
            return true;
        }

        /// <summary>2.22.8 (K2): with the board deciding doors, each door still shut for the fight keeps its battle intent (no walker sent).</summary>
        private static void WantShut(double now)
        {
            if (!DoorIntents.BoardDecides) { return; }
            foreach (var pair in shut)
            {
                if (pair.Value && pair.Key?.Item != null && !pair.Key.Item.Removed && pair.Key.IsClosed)
                {
                    DoorIntents.Want(pair.Key, new DoorIntent(DoorWant.Close, Layer.Ship, Weights.Default.DeviceLives, DoorWhy.Battle, 0, now));
                }
            }
        }

        private static string Name(Hull hull) => hull.DisplayName?.Value ?? hull.ToString();

        /// <summary>
        /// 2.22.6 C0 (ROADMAP §5.y; Recovery reads it, A38 retired): adds the doors this rule keeps shut now to
        /// <paramref name="into"/>: in a fight, those it shut and nobody opened since; after the all-clear, those it left shut
        /// (water or fire on a side, or reopen="false") and not seen open since. Read-only; no allocation.
        /// </summary>
        internal static void KeptShut(List<Door> into)
        {
            if (into == null) { return; }
            foreach (var pair in shut)
            {
                if (pair.Value && pair.Key?.Item != null && !pair.Key.Item.Removed && pair.Key.IsClosed) { into.Add(pair.Key); }
            }
            foreach (var door in kept)
            {
                if (door?.Item != null && !door.Item.Removed && door.IsClosed && !shut.ContainsKey(door)) { into.Add(door); }
            }
        }

        /// <summary>2.22.6 C0 (A38): forgets the kept doors seen open or removed (once a second, from <see cref="Update"/>).</summary>
        private static void ForgetOpened()
        {
            if (kept.Count == 0) { return; }
            keptGone.Clear();
            foreach (var door in kept)
            {
                if (door?.Item == null || door.Item.Removed || door.IsOpen) { keptGone.Add(door); }
            }
            foreach (var door in keptGone) { kept.Remove(door); }
            keptGone.Clear();
        }

        public static string Summary()
        {
            if (!Settings.Enabled) { return "水密門：關閉"; }
            return active
                ? $"水密門：戰備中（關了 {shut.Count(p => p.Value)} 扇，等著關 {pending.Count} 扇）"
                : $"水密門：平時｜本回合戰備關門 {closedTotal} 次、戰後打開 {reopenedTotal} 次";
        }
    }
}
