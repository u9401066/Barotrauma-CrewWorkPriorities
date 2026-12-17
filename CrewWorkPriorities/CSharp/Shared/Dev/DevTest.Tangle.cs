using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// cwp:scenario tangle [off] [mortal] [gear] (2.21.3, SPEC §9): the 12-10 fight again. A Team2 boarder (测试入侵者, a
    /// diving knife, GodMode unless "mortal") fights a non-fighter hand to hand while a guard with a submachine gun is
    /// near; phases: stand aside (1), the shooter 1.6 m off (1b), the assist from the wrong and the right side (2a/2b), the
    /// call-back of a losing crewmate (3), the crowd of three shooters with a second boarder (4). Counted every 0.1 s;
    /// a phase whose setup didn't take is "無效", not "失敗". "off": every &lt;CombatFixes&gt; switch off for the run (the
    /// 2.21.2 control; only "no round fired into a tangle" must hold). "gear": the combat loadout's phases (R2) before
    /// phase 1 and after phase 4.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>A phase's length and the reset between phases (s).</summary>
        private const double TanglePhase = 45.0, TangleGap = 5.0;

        /// <summary>One tangle run: who, where, the phase now and the counts.</summary>
        private sealed class TangleRun
        {
            /// <summary>The options.</summary>
            public bool Off, Mortal, Gear;
            /// <summary>The guard, the non-fighter, the front-line fighter, the extra shooters, the boarders.</summary>
            public Character G, A, F, G2, G3, X, X2;
            /// <summary>The fight's room and its floor point.</summary>
            public Hull H;
            /// <summary>The fight's floor point (X's place).</summary>
            public Vector2 Spot;
            /// <summary>Whom X attacks now (re-added every 2 s while it has no combat on it).</summary>
            public Character XTarget;
            /// <summary>The current phase's counts (null between phases).</summary>
            public TanglePhaseStats Now;
            /// <summary>Every phase's verdict line.</summary>
            public readonly List<string> Lines = new List<string>();
            /// <summary>Passes and failures over the run.</summary>
            public int Pass, Fail, Invalid;
            /// <summary>Totals for the last line: tangle, held, worst deadlock seconds, G's rounds, rounds into a tangle.</summary>
            public double TangleSec, HeldSec, Deadlock;
            /// <summary>G's rounds over the run and rounds let go into a tangle.</summary>
            public int Rounds, IntoTangle;
            /// <summary>The switches' values before an "off" run.</summary>
            public readonly Dictionary<Fixes.Switch, bool> Saved = new Dictionary<Fixes.Switch, bool>();
            /// <summary>F's afflictions changed by phase 3 (to put back).</summary>
            public readonly Dictionary<Affliction, float> Touched = new Dictionary<Affliction, float>();
            /// <summary>The run is over (the samplers stop).</summary>
            public bool Done;
        }

        /// <summary>One phase's counts (every 0.1 s).</summary>
        private sealed class TanglePhaseStats
        {
            /// <summary>The phase's name and start.</summary>
            public string Name;
            /// <summary>When it started.</summary>
            public double Start;
            /// <summary>
            /// Seconds with someone wrapped up with X; with G held on a tangle (F1: wrapped up, G armed on X and seeing it, no
            /// round of G's in the last second, whatever rule or vanilla held it, so the off control counts the same way); the
            /// current and worst deadlock.
            /// </summary>
            public double TangleSec, HeldSec, DeadNow, DeadMax;
            /// <summary>Trace counts at the start (rounds into a tangle, call-backs of a bot), G's rounds and (review fix 2) the target's own rounds at X in the phase.</summary>
            public int IntoTangle0, Calls0, GShots, TShots;
            /// <summary>The trace's "退不了" (too close, no room behind) at the start (phase 1b's alternative to backing off).</summary>
            public int NoRoom0;
            /// <summary>When X first hit its target; G first had a combat on X; the tangle began; the target left it (beyond 160 px, retreating).</summary>
            public double XHit = double.NaN, GOnX = double.NaN, TangleAt = double.NaN, LeftAt = double.NaN;
            /// <summary>When the target was hit while aside, and when it began defending itself.</summary>
            public double HitAside = double.NaN, SelfAt = double.NaN;
            /// <summary>
            /// F1: when the lane first cleared (nobody wrapped up, G armed on X and seeing it, nobody near the line of fire, the
            /// cap not full), the current clear stretch's start, the wait of G's first round in a clear stretch, and the longest
            /// clear stretch G let pass without a round.
            /// </summary>
            public double ClearAt = double.NaN, ClearSince = double.NaN, FirstWait = double.NaN, WaitMax;
            /// <summary>G fired in the current clear stretch.</summary>
            public bool Answered;
            /// <summary>Phase 2: G holds the melee weapon; G's first melee hit; an assist started on the near side; the assist's start and end.</summary>
            public double MeleeAt = double.NaN, LandedAt = double.NaN, AssistAt = double.NaN, AssistEnd = double.NaN;
            /// <summary>Phase 2a: an assist from the near side.</summary>
            public bool NearAssist;
            /// <summary>Phase 3: when the call-back was counted, and when F left the tangle after it.</summary>
            public double CallAt = double.NaN, FOutAt = double.NaN;
            /// <summary>Phase 1b: G's distance reached the standoff range − 50 px; a "退不了" standoff seen.</summary>
            public double FarEnoughAt = double.NaN;
            /// <summary>Swings by the stood-aside target outside self-defence ("退開後揮擊"; review fix 1: and in a self-defence that keeps NO_MELEE).</summary>
            public int SwingsAside;
            /// <summary>Review fix 1 (the 12-10 row): A hit by hand within 2 s of stepping aside; why its self-defence began.</summary>
            public bool QuickBlow;
            public string SelfWhy;
            /// <summary>Phase 4: three shooters at X within 2 s; a pair of bearings over 150°.</summary>
            public bool ThreeAtOnce, CrossFire;
            /// <summary>Why the phase isn't valid (empty: valid).</summary>
            public readonly List<string> Invalid = new List<string>();
        }

        /// <summary>
        /// tangle's entry (registered in the scenario list by the integrator). Picks the crew and the room, makes the boarder,
        /// gives the weapons, then runs the phases one after another.
        /// </summary>
        private static void Tangle(string[] p)
        {
            var run = new TangleRun { Off = p.Contains("off"), Mortal = p.Contains("mortal"), Gear = p.Contains("gear") };
            string label = $"tangle{(run.Off ? " off" : "")}{(run.Mortal ? " mortal" : "")}{(run.Gear ? " gear" : "")}";
            var bots = ManagedBots().Where(c => !c.IsDead && !c.IsIncapacitated && CombatRoles.Inside(c)).ToList();
            if (bots.Count < 2) { TangleSkip(label, "要兩個以上在船內的 bot"); return; }
            run.G = bots.FirstOrDefault(CombatRoles.IsSecurityJob) ?? bots.FirstOrDefault(c => !WorldState.IsCaregiver(c)) ?? bots[0];
            CombatRoles.TestFighters.Clear();
            CombatRoles.TestFighters.Add(run.G);
            var rest = bots.Where(c => c != run.G).ToList();
            run.A = rest.Where(CombatRoles.IsNonFighter).OrderByDescending(c => c.IsAssistant).FirstOrDefault();
            if (run.A == null) { TangleSkip(label, "沒有非戰鬥職務的 bot"); return; }
            rest.Remove(run.A);
            run.F = rest.FirstOrDefault();
            run.G2 = rest.Skip(1).FirstOrDefault();
            run.G3 = rest.Skip(2).FirstOrDefault();
            run.H = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && h.Rect.Width >= 600 && h.WaterPercentage < 10f && h.FireSources.Count == 0 &&
                    !Character.CharacterList.Any(c => !c.IsBot && c.IsHuman && c.CurrentHull == h) && FloorPoint(h) != null)
                .OrderByDescending(h => h.Rect.Width).FirstOrDefault();
            if (run.H == null) { TangleSkip(label, "沒有合適的房間（6 公尺寬、乾的、沒火、沒有玩家）"); return; }
            run.Spot = FloorPoint(run.H).WorldPosition;
            if (!Prefab("smg", out var gun) || !Prefab("smgmagazine", out var mag)) { TangleSkip(label, "沒有衝鋒槍或彈匣"); return; }
            if (run.F != null) { CombatRoles.TestFighters.Add(run.F); }
            if (run.Off)
            {
                foreach (var s in Fixes.All.Where(s => s.Section == "CombatFixes")) { run.Saved[s] = s.Value; s.Value = false; }
            }
            CloseCombat.Trace = new Dictionary<string, int>();
            foreach (var shooter in new[] { run.G, run.G2, run.G3 }.Where(c => c != null)) { Arm(shooter, gun, mag, dropMelee: shooter == run.G); }
            GiveMelee(run.A, "crowbar");
            if (run.F != null) { GiveMelee(run.F, "crowbar"); }
            Log($"情境 {label}：G={run.G.Name}（{run.G.Info?.Job?.Name?.Value}）、A={run.A.Name}（{run.A.Info?.Job?.Name?.Value}）、F={run.F?.Name ?? "沒有"}、" +
                $"G2={run.G2?.Name ?? "沒有"}、G3={run.G3?.Name ?? "沒有"}；房間 {Storage.HullName(run.H)}（{run.H.Rect.Width / 100f:0.#} 公尺寬）｜{PhysicsReport()}");
            // The gear phase (R2) runs first with its own far intruder: the fight's boarder comes after it, or the contact
            // clock would see a boarder in the guard's room and refuse every trip.
            After(run.Gear ? 1 : 0, "tangle gear", () => TangleGear(run, () =>
            {
                run.X = SpawnBoarder(run, run.Spot, "測試入侵者");
                After(2, "tangle boarder", () => KeepAttacking(run));
                After(3, "tangle start", () => TanglePhases(run, 0));
            }));
        }

        /// <summary>A walkway point of the room near its middle (not on a ladder), or null.</summary>
        private static WayPoint FloorPoint(Hull h) =>
            WayPoint.WayPointList.Where(w => w.CurrentHull == h && w.SpawnType == SpawnType.Path && w.Ladders == null)
                .OrderBy(w => Math.Abs(w.WorldPosition.X - h.WorldPosition.X)).FirstOrDefault();

        /// <summary>The run can't start: one orange line in the result format.</summary>
        private static void TangleSkip(string label, string why) => Log($"情境 {label} 結果：略過（{why}）｜通過 0、失敗 0", Color.Orange);

        /// <summary>A submachine gun with a loaded magazine and two spares; the guard's melee weapons go (phase 1 has none).</summary>
        private static void Arm(Character c, ItemPrefab gun, ItemPrefab mag, bool dropMelee)
        {
            var spawner = Entity.Spawner;
            if (dropMelee) { foreach (var old in c.Inventory.FindAllItems(i => i.GetComponent<MeleeWeapon>() != null && Weapons.IsWeapon(i), recursive: true).ToList()) { spawner.AddEntityToRemoveQueue(old); } }
            spawner.AddItemToSpawnQueue(gun, c.Inventory, onSpawned: it => spawner.AddItemToSpawnQueue(mag, it.OwnInventory));
            for (int i = 0; i < 2; i++) { spawner.AddItemToSpawnQueue(mag, c.Inventory); }
        }

        /// <summary>A melee weapon (the id, else any loaded one with a combat priority); false: none.</summary>
        private static bool GiveMelee(Character c, string id)
        {
            var prefab = ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out var p) ? p :
                ItemPrefab.Prefabs.Where(x => CloseCombat.AssistUsable(x, out string w) && w == null).OrderBy(x => x.Identifier.Value).FirstOrDefault();
            if (prefab == null) { return false; }
            Entity.Spawner.AddItemToSpawnQueue(prefab, c.Inventory);
            return true;
        }

        /// <summary>A Team2 human with a diving knife (or any melee weapon), kept simulated, GodMode unless "mortal".</summary>
        private static Character SpawnBoarder(TangleRun run, Vector2 at, string name)
        {
            var info = new CharacterInfo(CharacterPrefab.HumanSpeciesName, name: name);
            var x = Character.Create(info, at, ToolBox.RandomSeed(8), hasAi: true);
            x.TeamID = CharacterTeamType.Team2;
            x.GodMode = !run.Mortal;
            x.Params.DisableDistance = float.MaxValue;
            x.Enabled = true;
            if (!ItemPrefab.Prefabs.TryGet("divingknife".ToIdentifier(), out var knife))
            {
                knife = ItemPrefab.Prefabs.Where(p => CloseCombat.AssistUsable(p, out _)).OrderBy(p => p.Identifier.Value).FirstOrDefault();
            }
            if (knife != null) { Entity.Spawner.AddItemToSpawnQueue(knife, x.Inventory); }
            return x;
        }

        /// <summary>Every 2 s while the run lasts: X attacks its target again if its combat is gone (the boarder pursues).</summary>
        private static void KeepAttacking(TangleRun run)
        {
            if (run.Done || run.X == null || run.X.Removed) { return; }
            var t = run.XTarget;
            if (t != null && !t.IsDead && run.X.AIController is HumanAIController ai && !run.X.IsIncapacitated &&
                !ai.ObjectiveManager.Objectives.OfType<AIObjectiveCombat>().Any(o => o.Enemy == t && !o.Abandon))
            {
                ai.AddCombatObjective(AIObjectiveCombat.CombatMode.Offensive, t);
            }
            After(2, "tangle boarder", () => KeepAttacking(run));
        }

        /// <summary>The combat loadout's phase before phase 1 (DevTest.TangleGear, when "gear" is given), then <paramref name="next"/>.</summary>
        private static void TangleGear(TangleRun run, Action next)
        {
            if (run.Gear) { TanglePhaseGear(run.G, GearTally(run), next); }
            else { next(); }
        }

        /// <summary>The gear phases' outcomes counted with the run's own rules ("gear" phase).</summary>
        private static Action<string, bool, string> GearTally(TangleRun run) => (name, pass, detail) => TangleRule(run, "gear", $"{name}（{detail}）", pass);

        /// <summary>Gives a character a combat objective on <paramref name="target"/> (Offensive).</summary>
        private static void Attack(Character c, Character target)
        {
            if (c?.AIController is HumanAIController ai && target != null) { ai.AddCombatObjective(AIObjectiveCombat.CombatMode.Offensive, target); }
        }

        /// <summary>Ends every combat a character has (between phases).</summary>
        private static void StopFighting(Character c)
        {
            if (c?.AIController is not HumanAIController ai) { return; }
            foreach (var o in ai.ObjectiveManager.Objectives.OfType<AIObjectiveCombat>().ToList()) { o.Abandon = true; }
        }

        /// <summary>
        /// The end: the boarders go, the test fighters and the trace are cleared, the switches and F's health are put back;
        /// with "gear" the change-back phase (DevTest.TangleGear) runs then, with the scenario's hostiles gone; then the result.
        /// </summary>
        private static void TangleEnd(TangleRun run)
        {
            run.Done = true;
            foreach (var x in new[] { run.X, run.X2 }.Where(x => x != null && !x.Removed)) { Entity.Spawner.AddEntityToRemoveQueue(x); }
            foreach (var kv in run.Saved) { kv.Key.Value = kv.Value; }
            if (run.F != null && run.Touched.Count > 0) { Restore(run.Touched, run.F); }
            CombatRoles.TestFighters.Clear();
            CloseCombat.Trace = null;
            void Finish()
            {
                string mode = run.Off ? "對照" : "新規則";
                Log($"情境 tangle 結果（{mode}）：纏鬥 {run.TangleSec:0} 秒、停火 {run.HeldSec:0} 秒、僵持 {run.Deadlock:0} 秒、G 開 {run.Rounds} 槍、纏鬥中擊發 {run.IntoTangle}、" +
                    $"{string.Join("、", run.Lines)}｜通過 {run.Pass}、失敗 {run.Fail}{(run.Invalid > 0 ? $"、無效 {run.Invalid}" : "")}",
                    run.Fail == 0 ? Color.LightGreen : Color.Red);
            }
            if (run.Gear) { TanglePhaseRestore(run.G, GearTally(run), Finish); }
            else { Finish(); }
        }

        /// <summary>One pass rule of a phase (the "off" control only counts rule 1; the rest are logged).</summary>
        private static void TangleRule(TangleRun run, string phase, string rule, bool ok, bool required = true)
        {
            if (run.Off && !required)
            {
                Log($"情境 tangle {phase}（對照，不計）：{rule} → {(ok ? "是" : "否")}");
                return;
            }
            if (ok) { run.Pass++; } else { run.Fail++; }
            Log($"情境 tangle {phase}：{(ok ? "通過" : "失敗")}：{rule}", ok ? Color.LightGreen : Color.Red);
        }
    }
}
