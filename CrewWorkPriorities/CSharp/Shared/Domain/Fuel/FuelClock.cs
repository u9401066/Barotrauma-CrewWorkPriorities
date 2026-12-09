// target: CrewWorkPriorities/CSharp/Shared/Domain/Fuel/FuelClock.cs
// contract 2.21.0 (base commit, revision 2), filled by WP8 fuel. Pure: BCL only, no game type, no clock.
// The one-line formulas are vanilla 1.15's (ReactorBase.Update, Reactor.UpdateAutoTemp; refresh-fuel.md section 2).
using System;

namespace CrewWorkPriorities
{
    /// <summary>One rod in a reactor, in condition points (not percent: thorium 200, uranium 100, quality +10 % a level).</summary>
    internal readonly struct FuelRod
    {
        /// <summary>The item's entity id.</summary>
        public readonly int Id;
        /// <summary>Condition points left.</summary>
        public readonly float Condition;
        /// <summary>Its maximum condition points.</summary>
        public readonly float MaxCondition;
        /// <summary>The heat it adds while above 0 (its OnContaining AvailableFuel: uranium 80, thorium 100, fulgurium 150).</summary>
        public readonly float Heat;

        /// <summary>Builds a rod.</summary>
        public FuelRod(int id, float condition, float maxCondition, float heat)
        {
            Id = id;
            Condition = condition;
            MaxCondition = maxCondition;
            Heat = heat;
        }

        /// <summary>Percent left.</summary>
        public float Percent => MaxCondition > 0f ? 100f * Condition / MaxCondition : 0f;
    }

    /// <summary>One reactor's reading at one moment.</summary>
    internal readonly struct FuelReading
    {
        /// <summary>Condition points per second per rod at fission 100 (vanilla's GetFuelConsumption(), 0.2 for reactor1).</summary>
        public readonly float Consumption;
        /// <summary>Its fission rate now (0..100).</summary>
        public readonly float Fission;
        /// <summary>The load to plan for, percent (the peak seen plus a margin).</summary>
        public readonly float Load;
        /// <summary>On automatic control (not manual, no signal into its fission or turbine).</summary>
        public readonly bool Auto;
        /// <summary>Burning at all (false docked at a friendly outpost, or off).</summary>
        public readonly bool Burning;
        /// <summary>The rods in it.</summary>
        public readonly FuelRod[] Rods;

        /// <summary>Builds a reading.</summary>
        public FuelReading(float consumption, float fission, float load, bool auto, bool burning, FuelRod[] rods)
        {
            Consumption = consumption;
            Fission = fission;
            Load = load;
            Auto = auto;
            Burning = burning;
            Rods = rods ?? Array.Empty<FuelRod>();
        }

        /// <summary>The heat of the rods still above 0 (vanilla's AvailableFuel).</summary>
        public float LiveHeat
        {
            get
            {
                float f = 0f;
                foreach (var r in Rods) { if (r.Condition > 0f) { f += r.Heat; } }
                return f;
            }
        }
    }

    /// <summary>
    /// Seconds-to-empty from vanilla's real consumption: every live rod loses fission/100 × consumption condition points a
    /// second, however many rods there are. Expected uses the burn now or automatic control's at the planned load,
    /// whichever is faster; Safe the fastest burn possible (manual control: fission up to min(100, live heat) at once;
    /// automatic control: its ramp of <see cref="AutoRamp"/> a second toward a full load), so Safe ≤ Expected always:
    /// decisions that take walking use Safe, the swap at the reactor uses the burn now.
    /// </summary>
    internal static class FuelClock
    {
        /// <summary>Points per second each live rod burns now.</summary>
        public static float BurnNow(float fission, float consumption) => Math.Max(0f, fission) / 100f * Math.Max(0f, consumption);

        /// <summary>Points per second at load <paramref name="load"/> % on automatic control: k × min(100, F, 50 (L + 50) / F) / 100.</summary>
        public static float BurnAt(float consumption, float liveHeat, float load)
        {
            if (liveHeat <= 0f) { return 0f; }
            float fission = Math.Min(100f, Math.Min(liveHeat, 50f * (Math.Max(0f, load) + 50f) / liveHeat));
            return consumption * fission / 100f;
        }

        /// <summary>The most points per second any control mode can burn: k × min(100, F) / 100.</summary>
        public static float BurnMax(float consumption, float liveHeat) => consumption * Math.Min(100f, Math.Max(0f, liveHeat)) / 100f;

        /// <summary>
        /// How fast automatic control can raise the fission rate, per second: vanilla 1.15 clamps TargetFissionRate to
        /// FissionRate ± 5 every frame (Reactor.UpdateAutoTemp) and ReactorBase.Update lerps FissionRate toward it by deltaTime,
        /// so the fission rises by at most 5 a second whatever the operator's skill (its speed factor only reaches the clamp
        /// sooner).
        /// </summary>
        public const float AutoRamp = 5f;

        /// <summary>The most death steps <see cref="Critical"/> simulates (a reactor has at most a handful of slots).</summary>
        public const int MaxSteps = 8;

        /// <summary>The fission automatic control settles at for a 100 % load: heat = turbine 100 + temperature 50 = fission × F / 50, capped at min(100, F).</summary>
        public static float FullLoadFission(float liveHeat) =>
            liveHeat <= 0f ? 0f : Math.Min(100f, Math.Min(liveHeat, 7500f / liveHeat));

        /// <summary>The expected burn on automatic control, points a second per live rod: the burn now or its burn at the planned load, whichever is faster (manual control: the burn now).</summary>
        public static float ExpectedBurn(float fission, float consumption, float liveHeat, float load) =>
            Math.Max(BurnNow(fission, consumption), BurnAt(consumption, liveHeat, load));

        /// <summary>
        /// Safe seconds of <paramref name="condition"/> points: on manual or signal control (or with a player at the controls)
        /// the hard bound <see cref="BurnMax"/>, since anyone can push the fission to min(100, F) at once; on automatic control
        /// the fission can only ramp up at <see cref="AutoRamp"/> a second from <paramref name="fissionNow"/> toward the
        /// equilibrium of a 100 % load (<see cref="FullLoadFission"/>), so the bound is the time that ramp takes to burn the
        /// points. Never above the seconds at the burn now, never below the hard bound.
        /// </summary>
        public static float SafeSeconds(float condition, float consumption, float fissionNow, float liveHeat, bool auto)
        {
            if (condition <= 0f) { return 0f; }
            float hard = Seconds(condition, BurnMax(consumption, liveHeat));
            if (!auto || float.IsInfinity(hard)) { return hard; }
            float top = FullLoadFission(liveHeat);
            float f0 = Math.Max(0f, fissionNow);
            float atNow = Seconds(condition, BurnNow(f0, consumption));
            if (f0 >= top) { return Math.Max(hard, atNow); }
            // Fission-seconds the points take: points = consumption / 100 × ∫ fission dt.
            float need = condition * 100f / consumption;
            float rampTime = (top - f0) / AutoRamp;
            float rampArea = f0 * rampTime + 0.5f * AutoRamp * rampTime * rampTime;
            float t = need <= rampArea
                ? (-f0 + (float)Math.Sqrt(f0 * f0 + 2f * AutoRamp * need)) / AutoRamp
                : rampTime + (need - rampArea) / top;
            return Math.Min(Math.Max(t, hard), atNow);
        }

        /// <summary>Seconds a rod lasts at a burn; +infinity when nothing burns.</summary>
        public static float Seconds(float condition, float burn) => burn > 0f ? Math.Max(0f, condition) / burn : float.PositiveInfinity;

        /// <summary>
        /// The critical rod: the one whose burning out takes the live heat below <paramref name="neededHeat"/> (the last live rod
        /// at the latest), with its expected and safe seconds. Every live rod loses the same points a second, so they die in
        /// order of condition; each death lowers the live heat, and automatic control (the balance) raises the fission by
        /// old/new in that frame, so the survivors burn faster (manual control keeps the fission, capped by the fuel). The
        /// seconds add up the steps before it. Index into <see cref="FuelReading.Rods"/>; -1 (and +infinity) when nothing
        /// burns.
        /// </summary>
        public static int Critical(in FuelReading reading, float neededHeat, out float expected, out float safe)
        {
            expected = float.PositiveInfinity;
            safe = float.PositiveInfinity;
            var rods = reading.Rods;
            float k = reading.Consumption;
            if (!reading.Burning || k <= 0f || rods.Length == 0) { return -1; }
            // The live rods by condition (a few slots: an insertion sort, no allocation beyond the index array).
            int live = 0;
            foreach (var r in rods) { if (r.Condition > 0f) { live++; } }
            if (live == 0) { return -1; }
            var order = new int[live];
            int n = 0;
            for (int i = 0; i < rods.Length; i++)
            {
                if (rods[i].Condition <= 0f) { continue; }
                int j = n++;
                while (j > 0 && rods[order[j - 1]].Condition > rods[i].Condition) { order[j] = order[j - 1]; j--; }
                order[j] = i;
            }
            float heat = reading.LiveHeat;
            float fission = Math.Min(Math.Max(0f, reading.Fission), Math.Min(100f, heat));
            float fissionSafe = fission;
            float burnt = 0f;
            float tExp = 0f, tSafe = 0f;
            for (int s = 0; s < live && s < MaxSteps; s++)
            {
                var rod = rods[order[s]];
                float points = Math.Max(0f, rod.Condition - burnt);
                // Manual or signal control doesn't follow the load: the burn now (the safe clock covers a push to the top).
                float rate = reading.Auto ? ExpectedBurn(fission, k, heat, reading.Load) : BurnNow(fission, k);
                if (rate <= 0f) { return -1; }
                float stepExp = Seconds(points, rate);
                float stepSafe = Math.Min(SafeSeconds(points, k, fissionSafe, heat, reading.Auto), stepExp);
                tExp += stepExp;
                tSafe += stepSafe;
                burnt = rod.Condition;
                float after = heat - rod.Heat;
                if (after < neededHeat || s == live - 1 || s == MaxSteps - 1)
                {
                    expected = tExp;
                    safe = Math.Min(tSafe, tExp);
                    return order[s];
                }
                // Where the safe path's fission got to by the end of the step (auto: the ramp; manual: the hard bound).
                fissionSafe = reading.Auto ? Math.Min(FullLoadFission(heat), fissionSafe + AutoRamp * stepSafe) : Math.Min(100f, heat);
                float scale = reading.Auto && after > 0f ? heat / after : 1f;
                fission = Math.Min(fission * scale, Math.Min(100f, after));
                fissionSafe = Math.Min(fissionSafe * scale, Math.Min(100f, after));
                heat = after;
            }
            return -1;
        }

        /// <summary>The leash: walking seconds the warden may be from the reactor, min(setting, safe − margin − fetch), never below 0.</summary>
        public static float Leash(float setting, float safe, float margin, float fetch) =>
            Math.Max(0f, Math.Min(setting, safe - margin - fetch));

        /// <summary>The warden must head back now: walking back, fetching and the margin no longer fit in the safe seconds, or it is beyond the leash.</summary>
        public static bool MustRecall(float walkBack, float fetch, float margin, float safe, float setting) =>
            walkBack + fetch + margin >= safe || walkBack > setting;

        /// <summary>Whether the warden may take work at a site: getting there, the work, walking back, fetching and the margin fit in the safe seconds, and the site is within the leash.</summary>
        public static bool Accepts(float toSite, float work, float siteToReactor, float fetch, float margin, float safe, float leash) =>
            siteToReactor <= leash && toSite + work + siteToReactor + fetch + margin <= safe;

        /// <summary>
        /// Swap now: the rod has at most <paramref name="swapAt"/> seconds left at the burn now (or is out). The caller passes
        /// &lt;ReactorFuel swapat&gt; (1 s) when the other live rods carry the load now, &lt;ReactorFuel lastswapat&gt; (5 s)
        /// otherwise (the last live rod: a blackout follows its death); read every frame in the warden's Act, not at 1 Hz.
        /// </summary>
        public static bool SwapNow(float condition, float burnNow, float swapAt) => condition <= 0f || condition <= burnNow * swapAt;
    }
}
