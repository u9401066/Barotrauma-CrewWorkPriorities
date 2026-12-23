// 2.22.4 (K4, SPEC-2.22.4 §3.7, <BoardFixes poststakes>): in Combat ship mode a manned gun (and the helm, HelmWatch.Stakes)
// protects the ship: its offer states a Ship-layer stake (nAboard × Weights.PostShareGun, q = LifeQ, d of the kind) and a
// clock (the lead threat's arrival when one is fresh, else PostClock), so a gunner's lease weighs in the Ship layer when the
// board prices pulling it to other work. Watch and standby posts stay Rest, and so does the second gunner (a Gun offer's
// sub 1, 2.22.4 recheck r2b-1). Off, or not in Combat: the 2.22.3 offer (no
// stated stake, the Station class's Rest points). Inert while ShipMode is not live (<MachineFixes shipmode>, K2).
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The gun posts' stakes in Combat (2.22.4 §3.7).</summary>
    internal static partial class Gunnery
    {
        /// <summary>
        /// The post's clock when no fresh lead threat gives one (APPROX A23: the spec's "the enemy-vessel incident's remaining
        /// Unstaffed horizon or 60 s"; the incident book keeps no time-in-state accessor, so the fixed fallback).
        /// </summary>
        internal const float PostClockSeconds = 60f;

        /// <summary>The post stakes were on at the last publish (the journal line is written when this changes).</summary>
        private static ref bool postStakesWere => ref Mine.postStakesWere;

        /// <summary>When the Gun offers last started carrying the post stakes (NaN: not now; the self check looks at offers published since).</summary>
        internal static double PostStakesSince { get => Mine.PostStakesSince; private set => Mine.PostStakesSince = value; }

        /// <summary>
        /// Post stakes decide now: ship mode live and in Combat (2.22.9: poststakes is retired, always on). 2.25.2: also while it
        /// floods under fire (Flooding outranks Combat, so on 12-18 the posts lost their weight the moment the crisis began).
        /// </summary>
        internal static bool PostStakesOn => ShipMode.Live && (ShipMode.Mode == ShipModeState.Combat || (ShipMode.Mode == ShipModeState.Flooding && Balanced));

        /// <summary>The Gun offer's clock: <paramref name="clock"/> (2.22.3) unless post stakes decide; then it, or <see cref="PostClockSeconds"/> without one.</summary>
        private static float PostClock(float clock) =>
            !PostStakesOn || (!float.IsInfinity(clock) && !float.IsNaN(clock)) ? clock : PostClockSeconds;

        /// <summary>The Gun offer's stated Ship stake while post stakes decide (points from the offer: the Rest fallback is 2.22.3's); null otherwise.</summary>
        private static Stake? PostStake()
        {
            if (!PostStakesOn) { return null; }
            var w = Weights.Default;
            return new Stake(Layer.Ship, Math.Max(1, HazardMap.Aboard()) * w.PostShareGun, w.LifeQ, w.WorkOf(WorkKind.Gun));
        }

        /// <summary>Before the Gun offers are published: one journal line when the post stakes start or stop deciding.</summary>
        private static void NotePostStakes()
        {
            bool on = PostStakesOn;
            if (on == postStakesWere) { return; }
            postStakesWere = on;
            PostStakesSince = on ? GameClock.Now : double.NaN;
            if (!Config.IsAuthority) { return; }
            var w = Weights.Default;
            Journal.Note(Journal.Board, on
                ? $"戰鬥：砲位和舵位改算全船層（每座砲 {w.PostShareGun:0.##}×船上人數、舵 {w.PostShareHelm:0.##}×船上人數，時鐘 {PostClockSeconds:0} 秒或敵人到達）"
                : "戰鬥結束：砲位和舵位回到平常的份量");
        }

        /// <summary>Round start: the stakes start off.</summary>
        private static void ResetStakes()
        {
            postStakesWere = false;
            PostStakesSince = double.NaN;
        }
    }
}
