using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using Voronoi2;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The far trigger (asked by <see cref="CloseCombat.TurretCanShootPostfix"/> inside a call whose range was raised): only
    /// the flagged hostile, with the barrel on the point vanilla aims at, nothing but a creature first on the line, and
    /// no crew member in the cone of the round's full travel. And what it did: the shots, the holds, the fight's line.
    /// </summary>
    internal static partial class TurretReach
    {
        /// <summary>Holds closer together than this are one episode (the trigger is asked every frame).</summary>
        private const double HoldEpisode = 1.0;
        /// <summary>The unsteady-aim line at most this often per turret (s).</summary>
        private const double UnsteadyRepeat = 10.0;
        /// <summary>The friendly-fire line at most this often per turret (s).</summary>
        private const double CrewRepeat = 30.0;
        /// <summary>The fight's line once nothing was flagged, fired or fought for this long (s).</summary>
        private const double CalmAfter = 20.0;
        /// <summary>The aim point vanilla leads the hostile by is at most 10 m off it; farther, the hostile itself is used.</summary>
        private const float MaxLead = 1500f;

        private static int fightShots, fightUnsteady, roundShots, roundUnsteady;
        private static float fightFarthest, roundFarthest;
        private static double lastActive = double.NegativeInfinity;
        /// <summary>Held far shots at something else than the flagged hostile this round (what, how often), and shots that went at it anyway.</summary>
        private static readonly Dictionary<string, int> heldOther = new Dictionary<string, int>();
        private static readonly Dictionary<string, int> strayShots = new Dictionary<string, int>();
        /// <summary>Turrets the restore invariant found left raised this round (said once each, repaired), by name.</summary>
        private static readonly Dictionary<Item, string> leakReported = new Dictionary<Item, string>();
        private static string reachText;
        private static double reachSaid = double.NegativeInfinity;

        private static void ResetCounters()
        {
            fightShots = fightUnsteady = roundShots = roundUnsteady = 0;
            fightFarthest = roundFarthest = 0f;
            lastActive = double.NegativeInfinity;
            heldOther.Clear();
            strayShots.Clear();
            leakReported.Clear();
            known.Clear();
            spares.Clear();
            reachText = null;
            reachSaid = double.NegativeInfinity;
            nextStep = nextFlag = 0;
        }

        /// <summary>
        /// Inside a raised call: may this shot go? False holds it. Anything but the flagged hostile (another creature, an
        /// item, nothing) is held: the raised range must not extend vanilla's search for walls, spires and target items.
        /// </summary>
        internal static bool FarShotClear(Turret turret, Character user, ISpatialEntity target, Body body)
        {
            if (!touched.TryGetValue(turret.Item, out var t)) { return true; }
            double now = Timing.TotalTime;
            lastActive = now;
            var hostile = t.Hostile;
            var item = turret.Item;
            if (target == null || target != hostile || !Alive(hostile))
            {
                HoldOther(t, target == null ? Thing(body) : target is Character c ? c.DisplayName : target is Item i ? i.Name : "目標", now);
                return false;
            }
            float d = Vector2.Distance(item.WorldPosition, hostile.WorldPosition);
            // The point vanilla aims at this call (the lead included): the cursor it just set.
            Vector2 aim = user.CursorPosition + (user.Submarine?.Position ?? Vector2.Zero);
            if (Vector2.DistanceSquared(aim, hostile.WorldPosition) > MaxLead * MaxLead) { aim = hostile.WorldPosition; }
            Vector2 toAim = aim - item.WorldPosition;
            Vector2 barrel = turret.GetBarrelDirection();
            float off = Math.Abs(MathUtils.GetShortestAngle(MathUtils.VectorToAngle(toAim), MathUtils.VectorToAngle(barrel)));
            float tolerance = MathF.Atan(Math.Max(ColliderRadius(hostile), MinWidth) / Math.Max(d, 1f));
            if (off > tolerance)
            {
                HoldUnsteady(t, hostile, d, now);
                return false;
            }
            // First thing on the line: a creature (vanilla already refused a friend) or nothing; a rock, a hull, an item: held.
            if (body != null && body.UserData is not Character && body.UserData is not Limb)
            {
                HoldOther(t, Thing(body), now);
                return false;
            }
            if (CrewInCone(user, item.WorldPosition, barrel, t.Round?.Travel ?? MaxTravel, Margin(hostile), t.Round?.HalfAngle ?? 0f) is Character near)
            {
                if (now - t.CrewLog >= CrewRepeat)
                {
                    t.CrewLog = now;
                    DebugConsole.NewMessage($"[CWP 友傷] {user.Name} @ {t.Name}：{near.Name} 在遠距砲彈的整段射程內（{hostile.DisplayName} {d / PxPerMetre:0} 公尺）→ 不開砲", Color.Yellow);
                }
                return false;
            }
            return true;
        }

        /// <summary>What the barrel's line runs into first, for the held-shot list.</summary>
        private static string Thing(Body body) => body?.UserData switch
        {
            null => "沒有目標",
            VoronoiCell => "岩壁或冰刺",
            Submarine or Structure => "船殼或牆",
            Item i => i.Name,
            _ => "障礙物"
        };

        private static void HoldUnsteady(Touch t, Character hostile, float d, double now)
        {
            if (now - t.UnsteadyAt > HoldEpisode)
            {
                fightUnsteady++;
                roundUnsteady++;
            }
            t.UnsteadyAt = now;
            if (now - t.UnsteadyLog < UnsteadyRepeat) { return; }
            t.UnsteadyLog = now;
            DebugConsole.NewMessage($"[CWP 射線] 遠距瞄準未穩，先不開砲（{t.Name} → {hostile.DisplayName} {d / PxPerMetre:0} 公尺）", Color.Yellow);
        }

        private static void HoldOther(Touch t, string what, double now)
        {
            if (now - t.OtherAt > HoldEpisode) { heldOther[what] = (heldOther.TryGetValue(what, out int n) ? n : 0) + 1; }
            t.OtherAt = now;
        }

        /// <summary>
        /// A round left the turret after a raised call: a far shot, counted with the distance that call aimed at; one at
        /// anything but that call's flagged hostile is a stray (the smoke check fails on it, naming what it went at).
        /// </summary>
        private static void CountShot(Touch t)
        {
            fightShots++;
            roundShots++;
            fightFarthest = Math.Max(fightFarthest, t.PrevDist);
            roundFarthest = Math.Max(roundFarthest, t.PrevDist);
            lastActive = Timing.TotalTime;
            if (t.PrevTarget == null || t.PrevTarget != t.PrevHostile)
            {
                string what = $"{t.Name} → {(t.PrevTarget is Character c ? c.DisplayName : t.PrevTarget is Item i ? i.Name : "沒有目標")}";
                strayShots[what] = (strayShots.TryGetValue(what, out int n) ? n : 0) + 1;
            }
        }

        /// <summary>The fight's line once it is over (nothing flagged, fired at or fought for <see cref="CalmAfter"/> seconds).</summary>
        private static void FightLine(double now)
        {
            if (flags.Count > 0 || WorldState.InCombat) { lastActive = now; }
            if ((fightShots == 0 && fightUnsteady == 0) || now - lastActive < CalmAfter) { return; }
            DebugConsole.NewMessage($"[CWP 射界] 遠距開火 {fightShots} 次（最遠 {fightFarthest / PxPerMetre:0} 公尺）、遠距停火（瞄準未穩）{fightUnsteady} 次", Color.LightBlue);
            fightShots = fightUnsteady = 0;
            fightFarthest = 0f;
        }

        /// <summary>Each turret's reach with its loaded round, said when it changes (at most once a minute).</summary>
        private static void ReachLine(IReadOnlyList<Gunnery.Gun> guns, double now)
        {
            var parts = new List<string>();
            foreach (var g in guns)
            {
                if (g?.Turret == null || g.Item.Removed || RoundOf(g.Turret) is not ItemPrefab round) { continue; }
                var rr = ReachOf(g.Turret, round);
                float baseRange = BaseOf(g.Turret) * Multiplier(g.Item);
                bool extended = rr.Reach > baseRange;
                parts.Add($"{g.Name} {(extended ? rr.Reach : baseRange) / PxPerMetre:0} 公尺（{(extended ? "延伸" : "不延伸")}）");
            }
            if (parts.Count == 0) { return; }
            string text = string.Join("、", parts);
            if (text == reachText || now - reachSaid < 60.0) { return; }
            reachText = text;
            reachSaid = now;
            DebugConsole.NewMessage($"[CWP 射界] 砲塔射程：{text}", Color.LightBlue);
        }

        /// <summary>
        /// The restore invariant, once a second outside every call: no turret is left at the range we raised it to (the
        /// postfix and the finalizer put it back). A break is said once per turret in red and repaired.
        /// </summary>
        private static void CheckRestored(double now)
        {
            foreach (var pair in touched)
            {
                var t = pair.Value;
                if (t.Turret?.Item == null || t.Turret.Item.Removed) { continue; }
                // A call takes a frame: still open a second later, its postfix and finalizer never ran.
                bool open = t.InCall && now - t.RaisedAt > StepInterval;
                // A call in progress right now (this hook ran from inside one) is left alone.
                if (t.InCall && !open) { continue; }
                bool leaked = !float.IsNaN(t.RaisedTo) && t.RaisedTo != t.Base && t.Turret.AIRange == t.RaisedTo;
                if (!open && !leaked) { continue; }
                t.InCall = false;
                if (leaked) { t.Turret.AIRange = t.Base; }
                if (leakReported.ContainsKey(pair.Key)) { continue; }
                leakReported[pair.Key] = $"{t.Name}（停在 {t.RaisedTo / PxPerMetre:0} 公尺，原本 {t.Base / PxPerMetre:0}{(open ? "，呼叫沒有結束" : "")}）";
                DebugConsole.NewMessage($"[CWP 射界] 砲塔射程沒有還原：{t.Name} 的 AI 射程停在 {t.RaisedTo / PxPerMetre:0} 公尺（原本 {t.Base / PxPerMetre:0} 公尺）{(open ? "，呼叫沒有結束" : "")}，已改回", Color.Red);
            }
        }

        /// <summary>For the smoke check: every turret we raised this round (base, raised value, now inside a call).</summary>
        internal static IEnumerable<(Item Turret, string Name, float Base, float RaisedTo, bool InCall)> Touched() =>
            touched.Select(p => (p.Key, p.Value.Name, p.Value.Base, p.Value.RaisedTo, p.Value.InCall));

        /// <summary>For the smoke check: the turrets the 1 Hz restore invariant found left raised this round.</summary>
        internal static IEnumerable<string> Leaks() => leakReported.Values;

        /// <summary>For the smoke check: this round's far shots, the farthest (px), the unsteady holds, the held shots at anything else, and shots that went at something else.</summary>
        internal static (int Shots, float Farthest, int Unsteady, IReadOnlyDictionary<string, int> HeldOther, IReadOnlyDictionary<string, int> Stray) Tally() =>
            (roundShots, roundFarthest, roundUnsteady, heldOther, strayShots);

        /// <summary>For the smoke check: the turrets flagged now and their hostile.</summary>
        internal static IEnumerable<(Item Turret, Character Hostile, float Reach)> Flagged() => flags.Select(p => (p.Key, p.Value.Hostile, p.Value.Reach));

        /// <summary>
        /// For the invasive smoke check: flags <paramref name="gun"/> for <paramref name="hostile"/> as the 2 s step would
        /// (cleared at the next step).
        /// </summary>
        internal static void FakeFlag(Gunnery.Gun gun, Character hostile, float reach, RoundReach round) =>
            flags[gun.Item] = new Flag { Gun = gun, Gunner = gun.Gunner, Hostile = hostile, Reach = reach, Round = round };

        /// <summary>For the invasive smoke check: the hostile the flag step expects vanilla's search to pick at <paramref name="range"/>.</summary>
        internal static Character PickAt(Turret turret, Character gunner, float range) => VanillaPick(turret, gunner, range);

        /// <summary>For the invasive smoke check: drops the fake flag again (its hostile was never checked as closing, known or ammo-worthy).</summary>
        internal static void DropFlag(Item turret) => flags.Remove(turret);

        /// <summary>For the smoke check: the turret's range outside a call (the captured base if we left it raised).</summary>
        internal static float BaseRange(Turret turret) => BaseOf(turret);
    }
}
