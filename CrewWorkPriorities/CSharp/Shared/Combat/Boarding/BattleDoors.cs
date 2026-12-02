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
    /// damage control. Announced once each way.
    /// </summary>
    internal static class BattleDoors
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
        private static readonly Dictionary<Door, bool> shut = new Dictionary<Door, bool>();
        /// <summary>Doors still to shut (someone was in the way).</summary>
        private static readonly HashSet<Door> pending = new HashSet<Door>();
        private static bool active;
        private static double fightSince = double.NaN, quietSince = double.NaN, nextUpdate;
        private static int closedTotal, reopenedTotal;

        public static void Reset()
        {
            shut.Clear();
            pending.Clear();
            active = false;
            fightSince = quietSince = double.NaN;
            nextUpdate = 0;
            closedTotal = reopenedTotal = 0;
        }

        public static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
            var mainSub = Submarine.MainSub;
            if (mainSub == null) { return; }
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
                foreach (var door in pending.ToList())
                {
                    if (door.Item.Removed || !door.IsOpen) { pending.Remove(door); continue; }
                    if (Blocked(door)) { continue; }
                    pending.Remove(door);
                    Close(door);
                }
                return;
            }
            if (double.IsNaN(quietSince)) { quietSince = now; }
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
                Close(door);
                closed++;
            }
            if (closed + pending.Count == 0)
            {
                DebugConsole.NewMessage("[CWP 水密門] 進入戰鬥（敵人在船外）：船內的門都已經關著", Color.LightBlue);
                return;
            }
            DebugConsole.NewMessage($"[CWP 水密門] 進入戰鬥（敵人在船外）→ 關上 {closed} 扇艙間的門{(pending.Count > 0 ? $"，{pending.Count} 扇有人站在門口，等一下再關" : "")}", Color.Orange);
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
                shut.Clear();
                return;
            }
            int opened = 0;
            var kept = new List<string>();
            foreach (var pair in shut)
            {
                var door = pair.Key;
                if (!pair.Value || door.Item.Removed || !door.IsClosed || door.IsBroken || door.IsJammed || door.IsStuck) { continue; }
                var hulls = door.LinkedGap?.linkedTo.OfType<Hull>().ToList();
                if (hulls == null || hulls.Count != 2) { continue; }
                if (DoorControl.HoldsWater(door) || hulls.Any(h => h.FireSources.Count > 0 || h.WaterPercentage > 30f))
                {
                    kept.Add($"{Name(hulls[0])}|{Name(hulls[1])}");
                    continue;
                }
                door.TrySetState(true, isNetworkMessage: false, sendNetworkMessage: true);
                opened++;
            }
            reopenedTotal += opened;
            shut.Clear();
            DebugConsole.NewMessage($"[CWP 水密門] 戰鬥結束 → 打開 {opened} 扇{(kept.Count > 0 ? $"；{kept.Count} 扇有進水/火保持關閉（{string.Join("、", kept.Take(4))}）" : "")}", Color.LightGreen);
            if (opened > 0)
            {
                Speech.Say(Speech.Anyone(c => Speech.IsJob(c, "captain") || Speech.IsJob(c, "securityofficer")), Talk.Report, Topic.Doors,
                    kept.Count > 0 ? $"解除戰備，水密門打開了，{kept.Count} 扇有進水先關著。" : "解除戰備，水密門打開了。", "cwpbattledoorsoff", 120f, crew: true);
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

        private static void Close(Door door)
        {
            door.TrySetState(false, isNetworkMessage: false, sendNetworkMessage: true);
            shut[door] = true;
            closedTotal++;
        }

        private static string Name(Hull hull) => hull.DisplayName?.Value ?? hull.ToString();

        public static string Summary()
        {
            if (!Settings.Enabled) { return "水密門：關閉"; }
            return active
                ? $"水密門：戰備中（關了 {shut.Count(p => p.Value)} 扇，等著關 {pending.Count} 扇）"
                : $"水密門：平時｜本回合戰備關門 {closedTotal} 次、戰後打開 {reopenedTotal} 次";
        }
    }
}
