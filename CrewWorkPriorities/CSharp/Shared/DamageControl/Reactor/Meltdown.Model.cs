using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The meltdown's numbers: vanilla's reactor (Reactor.Update, UpdateAutoTemp, CrewAIOperate) as formulas for how long
    /// cooling it into its range takes, by hand or on automatic control, and how far its blast reaches (reactor.xml). The
    /// pure functions are checked by cwp:selftest.
    /// </summary>
    internal static partial class Meltdown
    {
        /// <summary>
        /// Fission rate a hand at the controls takes off per second: vanilla's bot sets the target 5 below the rate every
        /// 0.2 s (CrewAIOperate → UpdateAutoTemp, clamped to ±5) and the rate follows within a second, about 4.5/s.
        /// </summary>
        private const float ManualRate = 4f;
        /// <summary>The most the fission rate falls in a second: vanilla keeps its target within 5 of it (UpdateAutoTemp).</summary>
        private const float MaxFall = 5f;
        /// <summary>
        /// The automatic control's speed (ReactorBase.Update: UpdateAutoTemp(2)); with an AI user at the controls times
        /// Lerp(0.5, 2, its skill) (<see cref="AutoSpeedWith"/>). It takes 3 × speed off a second above the middle of the
        /// best fission range (at most <see cref="MaxFall"/>), the speed itself below it.
        /// </summary>
        internal const float AutoSpeed = 2f;
        /// <summary>The temperature moves 10 per second towards fission heat minus turbine (Reactor.Update).</summary>
        private const float TempRate = 10f;
        /// <summary>Cooled until the heat settles this far (degrees) below the top of the allowed range.</summary>
        private const float CoolBelow = 5f;
        /// <summary>The fission rate and turbine lag a second behind their targets.</summary>
        private const float Lag = 1f;
        /// <summary>Cooling counts as in time with this share and these seconds to spare (unsure means leaving).</summary>
        private const float CoolMargin = 1.25f, CoolSpare = 2f;
        /// <summary>A way through the sub is this many times the straight line.</summary>
        private const float Detour = 1.5f;
        /// <summary>The walk out of the blast counts this many times (with <see cref="Settings.Lead"/> on top).</summary>
        private const float LeadFactor = 1.5f;
        /// <summary>reactor.xml's blast when the item's own data doesn't say.</summary>
        private const float DefaultBlast = 750f;

        /// <summary>
        /// Seconds to cool the reactor into its allowed range: the fission rate down to where heat minus turbine settles
        /// <see cref="CoolBelow"/> under its top (heat = fission × fuel / 100 × 2), by hand at <see cref="ManualRate"/> or on
        /// automatic control at <paramref name="autoSpeed"/> (<see cref="AutoSpeed"/>: 3 × it, at most <see cref="MaxFall"/>,
        /// above the best range's middle, (fuel + 10) / 2, the speed itself below it), then the temperature down at
        /// <see cref="TempRate"/>, plus <see cref="Lag"/>. The turbine counts as it is (or as the automatic control will
        /// set it, whichever is lower): unsure is slower.
        /// </summary>
        internal static float CoolSeconds(float temperature, float allowedMax, float fission, float fuel, float turbine, bool manual, float autoSpeed = AutoSpeed)
        {
            float limit = allowedMax - CoolBelow;
            float heat = 2f * Math.Max(0f, fuel) / 100f;
            float need = heat > 0f ? Math.Max(0f, (limit + Math.Max(0f, turbine)) / heat) : float.PositiveInfinity;
            float over = float.IsPositiveInfinity(need) ? 0f : Math.Max(0f, fission - need);
            float seconds;
            if (manual) { seconds = over / ManualRate; }
            else
            {
                float speed = Math.Max(0.1f, autoSpeed);
                float mid = (Math.Max(0f, fuel) + 10f) / 2f;
                float fast = Math.Min(over, Math.Max(0f, fission - Math.Max(need, mid)));
                seconds = fast / Math.Min(MaxFall, 3f * speed) + (over - fast) / speed;
            }
            return seconds + Math.Max(0f, temperature - (allowedMax - 1f)) / TempRate + Lag;
        }

        /// <summary>
        /// Seconds for a reactor switched off to cool into its allowed range: vanilla eases the fission rate to 0 with a
        /// second's time constant (and the turbine faster still, so only the heat counts: unsure is slower) while the
        /// meltdown timer keeps running (Reactor.Update → UpdateFailures); then the temperature at <see cref="TempRate"/>.
        /// </summary>
        internal static float ShutdownSeconds(float temperature, float allowedMax, float heat)
        {
            float limit = allowedMax - CoolBelow;
            float settle = heat <= limit ? 0f : limit > 0f ? (float)Math.Log(heat / limit) : float.PositiveInfinity;
            return settle + Math.Max(0f, temperature - (allowedMax - 1f)) / TempRate + Lag;
        }

        /// <summary>
        /// The reactor as it is now (<paramref name="manual"/>: a skilled hand at the controls; else the automatic control
        /// on its own), in its allowed range now. Switched off, it cools itself (<see cref="ShutdownSeconds"/>).
        /// </summary>
        internal static float CoolSeconds(Reactor reactor, bool manual) =>
            reactor == null || DamageControl.AllowedRange(reactor) is not Vector2 allowed ? float.PositiveInfinity : CoolFrom(reactor, allowed.Y, manual, AutoSpeed);

        /// <summary>
        /// Seconds for this hand at the controls to cool the reactor, as vanilla runs them for it (ReactorBase.CrewAIOperate):
        /// its skill becomes the last user's, so the allowed range is its own (<see cref="AllowedMax"/>); by hand only from
        /// skill 0.5 with the automatic control off or the player's order (<see cref="ByHand"/>), else on the automatic
        /// control, sped up by its skill while it stands there (<see cref="AutoSpeedWith"/>).
        /// </summary>
        internal static float HandCoolSeconds(Reactor reactor, Character hand)
        {
            if (reactor == null || hand == null) { return float.PositiveInfinity; }
            float skill = Skill(hand, reactor);
            return CoolFrom(reactor, AllowedMax(skill), ByHand(skill, reactor.AutoTemp, Overrides(hand, reactor)), AutoSpeedWith(skill));
        }

        /// <summary>The cooling once the hand has touched the controls and let go: the automatic control on its own, in the hand's range.</summary>
        internal static float TouchCoolSeconds(Reactor reactor, Character hand) =>
            reactor == null || hand == null ? float.PositiveInfinity : CoolFrom(reactor, AllowedMax(Skill(hand, reactor)), false, AutoSpeed);

        /// <summary>
        /// Where it is heading counts when that is worse: the fission rate rising to its target (nobody at the controls),
        /// the turbine falling to its own or to what the controls will set (the load's).
        /// </summary>
        private static float CoolFrom(Reactor reactor, float allowedMax, bool manual, float autoSpeed)
        {
            float fuel = Fuel(reactor);
            if (!reactor.PowerOn) { return ShutdownSeconds(reactor.Temperature, allowedMax, 2f * fuel / 100f * reactor.FissionRate); }
            float fission = Math.Max(reactor.FissionRate, Math.Min(reactor.TargetFissionRate, fuel));
            float turbine = Math.Min(reactor.TurbineOutput, Math.Min(reactor.TargetTurbineOutput, reactor.CorrectTurbineOutput));
            return CoolSeconds(reactor.Temperature, allowedMax, fission, fuel, turbine, manual, autoSpeed);
        }

        /// <summary>Vanilla's skill for the controls (ReactorBase.LastUser: DegreeOfSuccess, at most 1).</summary>
        private static float Skill(Character c, Reactor reactor) => Math.Min(reactor.DegreeOfSuccess(c), 1f);

        /// <summary>The top of the allowed temperature range with this skill the last user's (Reactor.Update: 70 to 90).</summary>
        internal static float AllowedMax(float skill) => MathHelper.Lerp(70f, 90f, MathHelper.Clamp(skill, 0f, 1f));

        /// <summary>
        /// Vanilla's bot runs the controls by hand from skill 0.5 on, and only with the automatic control off or when its
        /// job is the player's order (Override); its own job (AIObjectiveManager.CreateAutonomousObjectives) leaves the
        /// automatic control on. Below 0.5 it switches the automatic control on (ReactorBase.CrewAIOperate).
        /// </summary>
        internal static bool ByHand(float skill, bool autoTemp, bool overrides) => skill >= 0.5f && (!autoTemp || overrides);

        /// <summary>The automatic control with an AI user at the controls (ReactorBase.Update → Reactor.UpdateAutoTemp with LastAIUser).</summary>
        internal static float AutoSpeedWith(float skill) => AutoSpeed * MathHelper.Lerp(0.5f, 2f, MathHelper.Clamp(skill, 0f, 1f));

        /// <summary>The hand's job at the controls overrides the automatic control: what it runs now, or the order it has.</summary>
        private static bool Overrides(Character c, Reactor reactor)
        {
            if (c?.AIController is not HumanAIController ai) { return false; }
            var manager = ai.ObjectiveManager;
            if (manager.CurrentObjective is AIObjectiveOperateItem current && current.Component == reactor) { return current.Override; }
            return manager.CurrentOrders.Any(o => o.Objective is AIObjectiveOperateItem op && op.Component == reactor && op.Override);
        }

        /// <summary>
        /// The fuel its rods add: vanilla's AvailableFuel is set again by the rods every frame and zeroed at the end of the
        /// reactor's own update, so between frames it can read 0; the rods themselves count too (<see cref="ReactorFuel.Total"/>).
        /// </summary>
        private static float Fuel(Reactor reactor)
        {
            float fuel = reactor.AvailableFuel;
            if (reactor.Item.GetComponent<ItemContainer>() is ItemContainer container) { fuel = Math.Max(fuel, ReactorFuel.Total(container)); }
            return fuel;
        }

        /// <summary>Cooling that takes <paramref name="need"/> seconds still stops a meltdown <paramref name="meltdown"/> seconds away, with time to spare.</summary>
        internal static bool Prevents(float meltdown, float need) => !float.IsNaN(need) && need * CoolMargin + CoolSpare <= meltdown;

        /// <summary>
        /// Leave the blast now: it can't be saved any more (<paramref name="doomed"/>), or the walk out
        /// (<paramref name="walkOut"/> seconds, times <see cref="LeadFactor"/>, plus <paramref name="lead"/>) would otherwise
        /// be too late, unless this is the one saving it (<paramref name="saver"/>: its time is checked by
        /// <see cref="HandMayRun"/>). The others go then even while someone saves it: cooled into range in time ends the
        /// run before that, and an estimate gone wrong doesn't catch them in the blast.
        /// </summary>
        internal static bool MustLeave(float left, float walkOut, float lead, bool doomed, bool saver) =>
            doomed || (!saver && left <= walkOut * LeadFactor + lead);

        /// <summary>Seconds for the bot to get to the controls (none at them already), the way through the sub <see cref="Detour"/> times the straight line.</summary>
        internal static float ReachSeconds(Character c, Item item) =>
            c == null || item == null ? float.PositiveInfinity : c.SelectedItem == item ? 0f
            : FireSafety.SecondsOut(Vector2.Distance(c.WorldPosition, item.WorldPosition) * Detour, c.AnimController.GetCurrentSpeed(useMaxSpeed: true));

        /// <summary>Seconds for the bot to walk from <paramref name="distance"/> px out past <paramref name="reach"/> px.</summary>
        private static float WalkOut(Character c, float distance, float reach) =>
            FireSafety.SecondsOut(Math.Max(0f, reach - distance) * Detour, c.AnimController.GetCurrentSpeed(useMaxSpeed: true));

        private static readonly Dictionary<ItemPrefab, float> blasts = new Dictionary<ItemPrefab, float>();

        /// <summary>
        /// How far the blast hurts: the widest explosion the item sets off when it breaks that does damage or burns
        /// (reactor.xml: 750; the 2000 one is EMP and radiation). From the data, so a modded reactor counts.
        /// </summary>
        internal static float BlastRange(ItemPrefab prefab)
        {
            if (prefab == null) { return DefaultBlast; }
            if (blasts.TryGetValue(prefab, out float known)) { return known; }
            float range = 0f;
            var root = prefab.ConfigElement?.Element;
            foreach (var effect in root?.Descendants().Where(e => Named(e, "StatusEffect") && string.Equals(Attr(e, "type"), "OnBroken", StringComparison.OrdinalIgnoreCase)) ?? Enumerable.Empty<XElement>())
            {
                foreach (var blast in effect.Elements().Where(e => Named(e, "Explosion")))
                {
                    bool hurts = blast.Elements().Where(e => Named(e, "Affliction")).Any(a =>
                        AfflictionPrefab.Prefabs.TryGet(Attr(a, "identifier").ToIdentifier(), out AfflictionPrefab hurt) &&
                        (hurt.AfflictionType == AfflictionPrefab.DamageType || hurt.AfflictionType == AfflictionPrefab.BurnType));
                    if (hurts && float.TryParse(Attr(blast, "range"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float r)) { range = Math.Max(range, r); }
                }
            }
            if (blasts.Count > 64) { blasts.Clear(); }
            return blasts[prefab] = range > 0f ? range : DefaultBlast;
        }

        private static bool Named(XElement e, string name) => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase);

        private static string Attr(XElement e, string name) =>
            e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value ?? "";

        /// <summary>A room to wait in: its middle beyond the blast and the margin, and no part of it within the blast.</summary>
        internal static bool Beyond(Hull hull, Item reactor)
        {
            if (hull == null || reactor == null) { return false; }
            float range = BlastRange(reactor.Prefab);
            var at = reactor.WorldPosition;
            var r = hull.WorldRect;
            var nearest = new Vector2(MathHelper.Clamp(at.X, r.X, r.Right), MathHelper.Clamp(at.Y, r.Y - r.Height, r.Y));
            return Vector2.Distance(hull.WorldPosition, at) >= range + Settings.Margin && Vector2.Distance(nearest, at) >= range;
        }

        /// <summary>The point is beyond the blast and the margin.</summary>
        internal static bool Beyond(Vector2 world, Item reactor) =>
            reactor == null || Vector2.Distance(world, reactor.WorldPosition) >= BlastRange(reactor.Prefab) + Settings.Margin;
    }
}
