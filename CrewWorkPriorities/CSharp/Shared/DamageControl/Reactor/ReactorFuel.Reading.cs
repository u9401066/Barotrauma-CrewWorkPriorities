using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A reactor's burn read from vanilla's own formula (2.21.0, IMPL 5.1-5.2): every live rod loses fission / 100 ×
    /// GetFuelConsumption() condition points a second, none docked at a friendly outpost. With the board's fuel kind on, the rod
    /// tests use it in condition points (D1: thorium and quality rods were judged by a uranium rod's percent) and read it exactly
    /// each second (D2: the 20 s sample lagged a new weakest rod or a load change); otherwise 2.20.7's measured percent rate.
    /// </summary>
    internal static partial class ReactorFuel
    {
        /// <summary>The exact burn and the owner's paths are on: the board decides the fuel kind (off or shadow: 2.20.7 exactly).</summary>
        internal static bool Fixes => Settings.Enabled && WorkBoard.IsOn(WorkKind.Fuel);

        /// <summary>One reactor's clock of this second.</summary>
        private sealed class RodClock
        {
            /// <summary>The rods in it, in the reading's order.</summary>
            public readonly List<Item> Rods = new List<Item>();
            /// <summary>The rod whose burning out leaves too little for the load (null: none burns).</summary>
            public Item Critical;
            /// <summary>Its seconds: at the burn to expect, and at the fastest burn there can be.</summary>
            public float Expected = float.PositiveInfinity, Safe = float.PositiveInfinity;
            /// <summary>Why a swap can't wait for the last seconds of a rod (null: it can).</summary>
            public string Danger;
        }

        /// <summary>The critical rod, its seconds and the danger, once a second (the offer's clock, the early swap, the wait at the reactor).</summary>
        private static void Assess(Watch watch)
        {
            var c = watch.Clock;
            c.Critical = CriticalNow(watch, c.Rods, out c.Expected, out c.Safe);
            c.Danger = DangerOf(watch.Item.CurrentHull);
        }

        /// <summary>
        /// Why nobody waits at the reactor for the last seconds of a rod now (null: it is safe): combat, boarders, a boss, a
        /// crisis, fire or deadly water in its room.
        /// </summary>
        private static string DangerOf(Hull hull)
        {
            if (WorldState.InCombat) { return "戰鬥中"; }
            if (WorldState.Boarded) { return "有敵人登船"; }
            if (Gunnery.BossActive) { return "大型怪物接近"; }
            if (DamageControl.Level >= 2) { return string.IsNullOrEmpty(DamageControl.CrisisReason) ? "危急搶修中" : $"危急搶修中（{DamageControl.CrisisReason}）"; }
            if (hull == null) { return null; }
            if (hull.FireSources.Count > 0) { return "反應爐房間起火"; }
            return hull.LethalPressure > 0f || hull.WaterPercentage > 80f ? "反應爐房間淹水" : null;
        }

        /// <summary>Condition points a second per live rod at fission 100: vanilla's GetFuelConsumption() (talents included), else the plain rate.</summary>
        internal static float Consumption(Reactor reactor)
        {
            if (reactor == null) { return 0f; }
            try { return Adjusted(reactor); }
            catch (MissingMethodException) { return reactor.FuelConsumptionRate; }
        }

        /// <summary>The talent-adjusted rate, in its own method so a build without it fails here (caught) and not in the caller.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float Adjusted(Reactor reactor) => reactor.GetFuelConsumption();

        /// <summary>Vanilla's exemption (ReactorBase.Update): no rod burns while our sub is docked to a friendly NPC outpost in an outpost level.</summary>
        internal static bool Exempt(Item reactorItem)
        {
            if (!Level.IsLoadedOutpost) { return false; }
            var sub = reactorItem?.Submarine;
            return sub != null && sub.TeamID == CharacterTeamType.Team1 && sub.GetConnectedSubs().Any(s => s.Info.IsOutpost && s.TeamID == CharacterTeamType.FriendlyNPC);
        }

        /// <summary>The rods burn now: powered fission above 0 and not exempt.</summary>
        private static bool Burning(Watch watch) => watch.Reactor.FissionRate > 0f && !Exempt(watch.Item);

        /// <summary>
        /// Automatic control for the clock: AutoTemp, or off only because a bot is at the controls (vanilla's operator clears
        /// it and ReactorBase.Update sets it back when LastAIUser walks away); never with a signal into it or a player at the
        /// controls (either may push the fission to the top at once).
        /// </summary>
        private static bool AutoOf(Watch watch)
        {
            var reactor = watch.Reactor;
            if (reactor.CurrentlyControlledBySignals || PlayerHere(watch.Item)) { return false; }
            if (reactor.AutoTemp) { return true; }
            var bot = reactor.LastAIUser;
            return bot != null && !bot.IsPlayer && !bot.IsDead && bot.SelectedItem == watch.Item;
        }

        /// <summary>The load the plan counts on (% of the output): the peak seen lately plus a margin.</summary>
        private static float PlannedLoad(Watch watch) => Math.Min(100f, watch.Peak + LoadMargin);

        /// <summary>
        /// Points a second each live rod would burn with <paramref name="heat"/> of live fuel (the expected burn: now, or on
        /// automatic control the faster of now and its burn at the planned load): automatic control scales the fission by the heat ratio in the frame the
        /// fuel changes (the balance), manual keeps it, capped by the fuel.
        /// </summary>
        private static float PointsAt(Watch watch, float heat)
        {
            if (heat <= 0f || !Burning(watch)) { return 0f; }
            float now = Total(watch.Container);
            float fission = watch.Reactor.FissionRate;
            if (watch.Reactor.AutoTemp && now > 0f) { fission *= now / heat; }
            fission = Math.Min(fission, Math.Min(100f, heat));
            // Manual or signal control doesn't follow the load (automatic control's equilibrium would misjudge the rods).
            return AutoOf(watch) ? FuelClock.ExpectedBurn(fission, Consumption(watch.Reactor), heat, PlannedLoad(watch)) : FuelClock.BurnNow(fission, Consumption(watch.Reactor));
        }

        /// <summary>
        /// The burn the rod tests use with <paramref name="rods"/> live rods: 2.20.7's measured percent (<see cref="RateFor"/>);
        /// with the fixes, condition points from vanilla's formula, the live heat taken in proportion to the rod count.
        /// </summary>
        private static RodBurn BurnOf(Watch watch, int rods)
        {
            float rate = RateFor(watch, rods);
            if (!Fixes) { return new RodBurn(rate, 0f, false); }
            if (!Burning(watch)) { return new RodBurn(rate, 0f, true); }
            int live = Math.Max(LiveRods(watch.Container).Count(), 1);
            float heat = Total(watch.Container) * Math.Max(rods, 1) / live;
            return new RodBurn(rate, PointsAt(watch, heat), false);
        }

        /// <summary>A player is at the reactor's controls: 2.20.7's own test, or with the board's fuel kind on the roster's (linked controllers too).</summary>
        private static bool PlayerHere(Item reactor) => Fixes ? PlayerWatch.AtItem(reactor) != null : PlayerAt(reactor);
    }

    /// <summary>
    /// A reactor's burn as the rod tests see it: 2.20.7's percent a second of a rod (<see cref="Rate"/>), or with the exact
    /// burn condition points a second per live rod (<see cref="Points"/>; <see cref="Still"/>: nothing burns, so every rod
    /// lasts).
    /// </summary>
    internal readonly struct RodBurn
    {
        /// <summary>2.20.7's measured burn, percent a second of a rod (0: not measured).</summary>
        public readonly float Rate;
        /// <summary>With the fixes: points a second per live rod (0: use <see cref="Rate"/>).</summary>
        public readonly float Points;
        /// <summary>With the fixes: the rods don't burn now (docked at a friendly outpost, fission 0).</summary>
        public readonly bool Still;

        /// <summary>Builds a burn.</summary>
        public RodBurn(float rate, float points, bool still)
        {
            Rate = rate;
            Points = points;
            Still = still;
        }

        /// <summary>Seconds the rod lasts at this burn (+infinity: unknown or not burning).</summary>
        public float SecondsOf(Item rod)
        {
            if (rod == null) { return 0f; }
            if (Points > 0f) { return Math.Max(0f, rod.Condition) / Points; }
            if (Still) { return float.PositiveInfinity; }
            return Rate > 0f ? rod.ConditionPercentage / Rate : float.PositiveInfinity;
        }

        /// <summary>The rod lasts more than <paramref name="seconds"/>; with no burn known, 2.20.7's percent test (&lt;ReactorFuel low&gt;).</summary>
        public bool Outlasts(Item rod, float seconds) =>
            Points > 0f || Still || Rate > 0f ? SecondsOf(rod) > seconds : rod.ConditionPercentage > ReactorFuel.Settings.Low;
    }
}
