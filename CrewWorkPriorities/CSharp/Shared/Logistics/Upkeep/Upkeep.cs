using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 家裡的保養 (2.20.7, home upkeep). Last night the crew stood idle at home for most of two hours while devices sat at
    /// 80-88 % (just above vanilla's repair threshold: 13 repairs came up within 15 minutes of leaving), the station ran out
    /// of ethanol with 27 full bottles aboard the sub, and nobody looked round the rooms. Docked at our own station the
    /// home is now kept as a routine, each part with one owner: the overhaul (Upkeep.Overhaul.cs: docked and quiet, an idle
    /// skilled bot brings a device below &lt;Upkeep overhaul&gt; to 100 through vanilla's own repair, the sub first), the
    /// upkeep round (Upkeep.Round.cs: now and then one engineer, mechanic or assistant walks home's rooms, so what is worn,
    /// broken or leaking there is seen and reported), and the restock (Upkeep.Restock.cs: the station's spares below its
    /// reserve are topped up from the sub's surplus). The machines themselves stay the machine upkeep's (Refuel, which also
    /// tops the station's up before leaving). Every part keeps to the home scope's gate for the station.
    /// </summary>
    internal static partial class Upkeep
    {
        internal static Module Register() => new Module("家裡的保養")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("Upkeep", Settings.Load) }
        };

        private const double StepEvery = 1.0;
        private static ref double nextStep => ref Mine.nextStep;
        private static ref double lastStep => ref Mine.lastStep;

        public static void Reset()
        {
            nextStep = 0;
            lastStep = GameClock.Now;
            ResetOverhaul();
            ResetRound();
            ResetRestock();
            ResetHome();
        }

        /// <summary>From the per-bot hook; steps once a second for the whole crew.</summary>
        public static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextStep, now, StepEvery)) { return; }
            double elapsed = Math.Min(now - lastStep, 2.0 * StepEvery);
            lastStep = now;
            try
            {
                if (!Settings.Enabled || Submarine.MainSub == null)
                {
                    StopOverhaul("保養關閉");
                    CloseRound("保養關閉");
                    // 2.22.7: a restock carry under way is ended by its own abort rule (Upkeep.RoundJobs.cs).
                    return;
                }
                SeeRooms();
                StepOverhaul(now);
                StepRound(now, elapsed);
                StepRestock(now);
            }
            catch (Exception e) { ModLog.Error("Upkeep.Update", e); }
        }

        /// <summary>Why home isn't quiet enough for upkeep (null: it is): a fight, boarders, damage control, a fire.</summary>
        internal static string Busy() => Quiet(WorldState.InCombat, WorldState.Boarded, DamageControl.Active, FireFighting.Active);

        /// <summary>
        /// Docked where nothing wears out (vanilla's Repairable.ShouldDeteriorate is false at a friendly outpost, our own
        /// Home &amp; Harbor station's level included) or joined to our own station (its connection level isn't a friendly
        /// outpost level, yet the stay is the same): the time to bring devices up to full.
        /// </summary>
        internal static bool DockedSafe => WorldState.Docked && (WorldState.AtOutpost || WorldState.AtHome);

        /// <summary>The rooms of home a crew member has been in this stay (nothing is all-knowing: an overhaul looks at what was seen).</summary>
        private static HashSet<Hull> seenRooms => Mine.seenRooms;
        private static ref bool wasDocked => ref Mine.wasDocked;

        /// <summary>Once a second: every room of home a crew member stands in counts as seen for this stay (forgotten on leaving).</summary>
        private static void SeeRooms()
        {
            bool docked = DockedSafe;
            if (docked != wasDocked) { seenRooms.Clear(); }
            wasDocked = docked;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsHuman || !c.OnOurTeam() || c.IsDead || c.Removed || c.CurrentHull is not Hull hull) { continue; }
                if (HomeScope.IsHome(hull.Submarine)) { seenRooms.Add(hull); }
            }
        }

        /// <summary>A crew member has been in this room this stay (or awareness is off: then everything is known).</summary>
        internal static bool Seen(Hull hull) => hull != null && (!Awareness.Enabled || seenRooms.Contains(hull));

        /// <summary>
        /// The bot is on an upkeep job that counts among the station's workers (for HomeScope.CwpStationJob, wired in
        /// App/Wiring.cs): the round walking the station's rooms, or a restock carry into the station.
        /// </summary>
        internal static bool OnStationJob(Character c) => c != null && ((RoundHolds(c) && HomeScope.InStation(c)) || trip?.Bot == c);

        /// <summary>The readiness line's ending when the station's spares won't last: whether the restock is on it.</summary>
        internal static string RestockNote() =>
            Settings.Enabled && Settings.Restock ? "保養會從船上多的搬過去" : "出港前從船上搬一些過去（<Upkeep restock> 關著）";

        /// <summary>A crew-wide line on the console.</summary>
        private static void Log(string text, Color color) => CrewWorkPriorities.Log.Line($"[CWP 保養] {text}", color);

        /// <summary>cwp_status: the overhaul, the round and the restock.</summary>
        public static string Summary()
        {
            if (!Settings.Enabled) { return "家裡的保養：關閉"; }
            return $"{OverhaulSummary()}\n{RoundSummary()}\n{RestockSummary()}";
        }
    }
}
