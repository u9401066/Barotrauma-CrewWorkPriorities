using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The warden's yield, measured only (2.21.1, 5c shadow): the warden gives the reactor up for a crisis only at damage
    /// control level 2 (DangerOf). A 2.21.2 rule would also yield at level 1 while a breach floods a dry room. Here nothing
    /// changes ("burn the rods to 0" stays the user's priority): each stretch where that rule would have yielded is counted
    /// for the round report with the fuel seconds left, and said on the console at most once a minute. Read-only, so no
    /// switch; it honours &lt;Audit enabled&gt;.
    /// </summary>
    internal static partial class ReactorFuel
    {
        /// <summary>The console line of the shadow at most this often (s).</summary>
        private const double ShadowLineGap = 60.0;
        /// <summary>Reactors whose warden the 2.21.2 rule would be yielding right now (a stretch is counted once, when it starts).</summary>
        private static readonly HashSet<Item> shadowYielding = new HashSet<Item>();
        /// <summary>When the shadow's console line may be written next (Cadence.Due; −∞: at once).</summary>
        private static double shadowNext = double.NegativeInfinity;

        /// <summary>Round start: no stretch open, the line may be said at once.</summary>
        private static void ResetShadow()
        {
            shadowYielding.Clear();
            shadowNext = double.NegativeInfinity;
        }

        /// <summary>
        /// After the warden's assessment of <paramref name="watch"/>: with a warden minding it or wanted (<paramref name="minded"/>)
        /// and no danger by today's rule, damage control at level 1 with a breach into a dry room is a stretch the 2.21.2 rule
        /// would yield: counted ("讓路（影子）"), its fuel seconds sampled, one line a minute at most. Nothing else changes.
        /// </summary>
        private static void ShadowYield(Watch watch, Character warden, bool minded, double now)
        {
            if (!Audit.On || watch?.Item == null) { return; }
            var v = watch.View;
            bool would = minded && v.Danger == null && DamageControl.Level == 1 && DamageControl.DryBreaches > 0;
            if (!would)
            {
                shadowYielding.Remove(watch.Item);
                return;
            }
            if (!shadowYielding.Add(watch.Item)) { return; }
            float left = float.IsInfinity(v.Expected) || float.IsNaN(v.Expected) ? -1f : v.Expected;
            Audit.Count(Audit.Mechanism.Warden, "讓路（影子）");
            if (left >= 0f) { Audit.Sample(Audit.Mechanism.Warden, "讓路時剩餘燃料秒", left); }
            if (!Cadence.Due(ref shadowNext, now, ShadowLineGap)) { return; }
            string who = warden != null ? $"顧爐 {warden.Name}" : "還沒有人顧爐";
            string fuel = left >= 0f ? $"剩 {left:0} 秒" : "剩餘秒數未知";
            CrewWorkPriorities.Log.Line($"[CWP 燃料] 影子：Level 1 破洞時會讓路（{fuel}；乾艙破洞 {DamageControl.DryBreaches} 處；{who}；" +
                $"機制：{Audit.Mechanism.Warden}，2.21.2 的規則，現在照樣燒到 0）", Color.LightBlue);
        }
    }
}
