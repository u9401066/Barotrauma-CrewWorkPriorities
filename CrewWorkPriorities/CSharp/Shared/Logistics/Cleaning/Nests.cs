// 2.23.0 K3 (SPEC-2.23.0 §3): the nests in the vents. The module, what it knows and what it says; the two board jobs are
// Nests.Board.cs, the tool and the dangers Nests.Tools.cs, the work AIObjectiveBurnNest.cs and AIObjectiveGuardNest.cs.
// Facts (Ref R231, R233): a nest grows to its full size in 60 s and then lets a pest out every 45 s; a repair tool's flame on
// the vent takes FireDamage x 0.01 per second off it (a welder 0.1, a flamer 0.25), the nest grows 1/60 per second back; below
// 0 it is gone. A welder starts no fires (FireProbability 0), a flamer does (0.1 per second): the welder goes first.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 清蟲巢 (2.23.0, &lt;HomeFixes nests&gt;): an infested vent of the sub or our station that the crew has seen is burned out by
    /// one bot with a flame tool (by its component: fire damage, no damage to walls) while an armed crewmate covers it with an
    /// extinguisher. Never during an alert, except for the nest's own pests: they come back until the nest is gone. Without
    /// content that declares nests (<see cref="VentFacts"/>) nothing runs.
    /// </summary>
    internal static partial class Nests
    {
        /// <summary>The module: its step and its round reset (the switch is &lt;HomeFixes nests&gt;).</summary>
        internal static Module Register()
        {
            Audit.Report("蟲巢", RoundLine);
            return new Module("清蟲巢")
            {
                Tick = (m, c) => Update(),
                Reset = Reset,
            };
        }

        /// <summary>The console tag ("[CWP 蟲巢]").</summary>
        internal const string Tag = "蟲巢";
        /// <summary>The household list's place of the nests (after the dirt).</summary>
        private const int HouseOrder = 60;
        /// <summary>The vents are read this often (s), and looked up in the item list this often.</summary>
        private const double ReadEvery = 2.0, LayoutEvery = 60.0;

        /// <summary>One nest, from the first sight until it is gone.</summary>
        internal sealed class Nest
        {
            /// <summary>The vent.</summary>
            public Item Vent;
            /// <summary>Its room.</summary>
            public Hull Hull;
            /// <summary>Its state at the last look.</summary>
            public VentState State;
            /// <summary>The crew has seen the room.</summary>
            public bool Known;
            /// <summary>Since when it has been known (NaN: not yet).</summary>
            public double KnownAt = double.NaN;
            /// <summary>The two jobs (made once: Nests.Board.cs).</summary>
            public BoardJob BurnJob, GuardJob;
            /// <summary>Who burns it and who covers (null: nobody).</summary>
            public Character Burner, Guard;
            /// <summary>The burner's objective.</summary>
            public AIObjectiveBurnNest Burn;
            /// <summary>The covering bot's objective.</summary>
            public AIObjectiveGuardNest Cover;
            /// <summary>Who last burned at it, and the seconds of flame so far (kept when a job ends, for the closing line).</summary>
            public Character By;
            /// <summary>Seconds of flame of the tries that ended.</summary>
            public float Flame;
            /// <summary>Seconds of flame so far, the try under way included.</summary>
            public float FlameNow => Flame + (Burn?.Flame ?? 0f);
            /// <summary>Gone and said; kept until its burner has put the tool back.</summary>
            public bool Gone;
            /// <summary>Why nobody burns it now ("" when somebody may).</summary>
            public string Stuck = "";
            /// <summary>Not tried again before (a try failed), how many tries failed, and why the last one did.</summary>
            public double SkipUntil;
            /// <summary>Failed tries.</summary>
            public int Tries;
            /// <summary>Why the last try failed.</summary>
            public string LastFailure = "";
            /// <summary>What was last written about it.</summary>
            public string Said = "";
        }

        /// <summary>The vents that can hold a nest, at home.</summary>
        private static List<Item> vents => Mine.vents;
        /// <summary>The nests there are now.</summary>
        private static List<Nest> nests => Mine.nests;
        private static ref double nextStep => ref Mine.nextStep;
        private static ref double nextLayout => ref Mine.nextLayout;
        /// <summary>Nests burned out this round, tries that failed, seconds of flame.</summary>
        private static ref int burned => ref Mine.burned;
        private static ref int failed => ref Mine.failed;
        private static ref float flameSeconds => ref Mine.flameSeconds;

        /// <summary>The nests are the crew's work: the switch, and content that has nests.</summary>
        private static bool On => Fixes.HomeNests.On && VentFacts.Rule != null && Config.Enabled && Config.IsAuthority;

        /// <summary>The bot works in the station on a nest now (the station gate's count).</summary>
        internal static bool OnStationJob(Character bot)
        {
            foreach (var nest in nests)
            {
                if ((nest.Burner == bot || nest.Guard == bot) && HomeScope.PlaceOf(nest.Hull.Submarine) == HomePlace.Station) { return true; }
            }
            return false;
        }

        /// <summary>Round start: no vents, no nests; the household row is registered (the same place replaces).</summary>
        private static void Reset()
        {
            nextStep = nextLayout = 0;
            vents.Clear();
            nests.Clear();
            burned = failed = 0;
            flameSeconds = 0f;
            ResetTools();
            ResetFight();
            Household.Register("蟲巢", HouseOrder, HouseRowNow);
        }

        /// <summary>Every <see cref="ReadEvery"/> s: the vents read, the nests kept up to date, the tools looked up while there is one.</summary>
        private static void Update()
        {
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextStep, now, ReadEvery)) { return; }
            try
            {
                if (!On)
                {
                    if (vents.Count > 0 || nests.Count > 0) { vents.Clear(); nests.Clear(); nextLayout = 0; }
                    return;
                }
                if (Cadence.Due(ref nextLayout, now, LayoutEvery)) { FindVents(); }
                Read(now);
                if (nests.Count == 0) { return; }
                StepTools(now);
                foreach (var nest in nests) { Judge(nest, now); }
            }
            catch (Exception e) { ModLog.Error("Nests.Update", e); }
        }

        /// <summary>The vents of the sub and of our joined station (one walk of the item list a minute).</summary>
        private static void FindVents()
        {
            vents.Clear();
            var world = ItemScan.World;
            for (int i = 0; i < world.Count; i++)
            {
                var item = world[i];
                if (!item.Removed && item.CurrentHull != null && HomeScope.IsHome(item.Submarine) && VentFacts.Read(item) != null) { vents.Add(item); }
            }
        }

        /// <summary>The nests: new ones, what the crew has seen by now, and the ones that are gone.</summary>
        private static void Read(double now)
        {
            foreach (var vent in vents)
            {
                if (vent.Removed || vent.CurrentHull == null || !HomeScope.IsHome(vent.Submarine) || VentFacts.Read(vent) is not VentState state) { continue; }
                var nest = Of(vent);
                if (nest == null)
                {
                    if (!state.Infested) { continue; }
                    nests.Add(nest = new Nest { Vent = vent, Hull = vent.CurrentHull });
                }
                nest.State = state;
                // A new one in the same vent while the last burner still puts its tool away.
                if (state.Infested) { nest.Gone = false; }
                if (nest.Known || !Awareness.Seen(nest.Hull)) { continue; }
                nest.Known = true;
                nest.KnownAt = now;
                Journal.Note(Tag, $"{Storage.HullName(nest.Hull)} 的通風口有蟲巢（長到 {Math.Min(1f, state.Progress):P0}，長滿後每 45 秒左右爬出一隻）", always: true);
            }
            for (int i = nests.Count - 1; i >= 0; i--)
            {
                var nest = nests[i];
                bool here = !nest.Vent.Removed && HomeScope.IsHome(nest.Vent.Submarine);
                if (here && nest.State.Infested) { continue; }
                if (here && nest.Known && !nest.Gone)
                {
                    nest.Gone = true;
                    GoneNow(nest);
                }
                if (!here || (nest.Burner == null && nest.Guard == null)) { nests.RemoveAt(i); }
            }
        }

        /// <summary>The nest in this vent (null: none).</summary>
        private static Nest Of(Item vent)
        {
            foreach (var nest in nests) { if (nest.Vent == vent) { return nest; } }
            return null;
        }

        /// <summary>A nest is gone: burned by us or by somebody else, said once.</summary>
        private static void GoneNow(Nest nest)
        {
            string room = Storage.HullName(nest.Hull);
            var who = nest.By;
            Journal.Note(Tag, $"{room} 的蟲巢清掉了{(who != null ? $"（{who.Name} 燒的，火焰 {nest.FlameNow:0} 秒）" : "")}", always: true);
            if (who == null || who.Removed) { return; }
            burned++;
            flameSeconds += nest.FlameNow;
            Speech.Say(who, Talk.Report, Topic.Damage, Lines.Get("nest.done", "[room]的蟲巢燒掉了。", ("room", room)), $"cwpnestdone{nest.Vent.ID}", 30f, crew: true);
        }

        /// <summary>
        /// Whether the nest may be worked at now, kept in <see cref="Nest.Stuck"/>; a change is written once, and what only a
        /// player can solve (no tool, something explosive by the vent) is said on the radio at most every 5 minutes.
        /// </summary>
        private static void Judge(Nest nest, double now)
        {
            if (!nest.Known || nest.Gone) { return; }
            nest.Stuck = StopWhy(nest) ?? ToolLack(nest) ?? (nest.Tries >= TellAfter && now < nest.SkipUntil ? $"試了 {nest.Tries} 次沒成（{nest.LastFailure}）" : "");
            if (nest.Stuck == nest.Said) { return; }
            nest.Said = nest.Stuck;
            if (nest.Stuck.Length == 0) { return; }
            string room = Storage.HullName(nest.Hull);
            Journal.Note(Tag, $"{room} 的蟲巢先不清：{nest.Stuck}", always: true);
            if (!NeedsPlayer(nest)) { return; }
            var speaker = Speech.Anyone(c => HomeScope.SpeaksFor(c, nest.Hull.Submarine));
            if (speaker != null)
            {
                Speech.Say(speaker, Talk.Help, Topic.Damage, Lines.Get("nest.stuck", "[room]的通風口有蟲巢，我們清不了：[why]。", ("room", room), ("why", nest.Stuck)),
                    $"cwpneststuck{nest.Vent.ID}", 300f, crew: true);
            }
        }

        /// <summary>After this many failed tries the players are told why.</summary>
        private const int TellAfter = 3;

        /// <summary>Only a player can change what stops it: no tool, explosives by the vent, or tries that keep failing.</summary>
        private static bool NeedsPlayer(Nest nest) => nest.Stuck.Length > 0 && StopWhy(nest) == null;

        /// <summary>
        /// Why nobody works at the nest now (null: somebody may): the crew called aboard, a fire or a flood in the room, an
        /// alert, a crisis. A fight with the nest's own pests is no such reason (<see cref="PestsOnly"/>): they come back until it is
        /// burned. A flooding ship is one whatever the pests do.
        /// </summary>
        internal static string StopWhy(Nest nest)
        {
            if (!On) { return "清蟲巢關著"; }
            if (nest.Vent.Removed || nest.Hull == null || nest.Hull.Removed) { return "通風口不在了"; }
            if (HomeScope.Recall && HomeScope.PlaceOf(nest.Hull.Submarine) == HomePlace.Station) { return "要開船了"; }
            if (nest.Hull.FireSources.Count > 0) { return "房間失火"; }
            if (nest.Hull.WaterPercentage >= Cleaning.FloodWater) { return "房間淹水"; }
            // Pests alone never raise the station's alarm: when it is on, somebody else is there.
            if (StationAlarm.On) { return "哨站警戒中"; }
            return HomeScope.SubNeedsHands() && !(PestsOnly() && (ShipMode.Mode == ShipModeState.Combat || !ShipMode.Live)) ? "船上需要人手" : null;
        }

        /// <summary>The household list's row: how many nests, where, and who is on it or what stops it.</summary>
        private static HouseRow? HouseRowNow()
        {
            Nest worst = null;
            int known = 0;
            foreach (var nest in nests)
            {
                if (!nest.Known || nest.Gone) { continue; }
                known++;
                if (worst == null || nest.State.Progress > worst.State.Progress) { worst = nest; }
            }
            if (worst == null || !On) { return null; }
            string text = $"蟲巢 {known} 個，{Storage.HullName(worst.Hull)} 的通風口長到 {Math.Min(1f, worst.State.Progress):P0}";
            const float weight = HouseWeight.Nests;
            if (worst.Burner != null) { return new HouseRow($"{text}：{worst.Burner.Name} 去燒了{(worst.Guard != null ? $"，{worst.Guard.Name} 掩護" : "")}", HouseBy.Crew, weight); }
            if (NeedsPlayer(worst)) { return new HouseRow($"{text}：{worst.Stuck}", HouseBy.Player, weight); }
            return new HouseRow($"{text}：{(worst.Stuck.Length > 0 ? worst.Stuck : "等有空、帶武器的人")}", HouseBy.Queued, weight);
        }

        /// <summary>The round's closing line ("" when there was no nest to work at).</summary>
        private static string RoundLine() => burned + failed == 0 ? "" : $"蟲巢：燒掉 {burned} 個（火焰 {flameSeconds:0} 秒），沒燒成 {failed} 次";
    }
}
