// 2.22.2 (K4, ADDENDUM §23.1): the post-battle checklist. When an enemy vessel's incident (IncidentBook, K3's sources) enters
// Closed the crew's after-battle work is listed once, and the parts of it that are CWP's own are raised:
//   1 seal and pump      the damage board as always (nothing new)
//   2 treat everyone     <CareFixes postbattlecare>: a watched small wound is a Support-class Treat offer (Patients.TreatOffer)
//   3 reload and restock the ammo pilot's board jobs get PostBattlePoints more (Rest layer)
//   4 return armour      a cleared vessel near or docked no longer keeps the battle armour on (CombatGear.Triggers)
//   5 salvage            WreckSalvage, only with <IncidentFixes salvage>
// Switch <IncidentFixes checklist> (default on); off: nothing is listed or raised (2.22.1).
// 2.22.5 (K2, SPEC-2.22.5 §3.2): with <IncidentFixes recovery> on the enemy vessel's recovery checklist (RecoveryBook,
// Recovery.Build) carries these items and its completion line replaces this one: the list is still worked out (LastLine,
// Lists: the live check) but not printed; item 3's points are also raised while that checklist has Reload pending.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The post-battle checklist (ADDENDUM §23.1): its line, and what it raises while the battle is over.</summary>
    internal static partial class PostBattle
    {
        /// <summary>Scratch: the live enemy-vessel incidents.</summary>
        private static readonly List<(int Key, IncidentState State)> incidents = new List<(int, IncidentState)>();
        /// <summary>Each incident's state last second.</summary>
        private static Dictionary<int, IncidentState> last => Mine.last;
        /// <summary>Scratch: the idle pumps.</summary>
        private static List<Pump> pumps => Mine.pumps;
        /// <summary>The checklist lines this round.</summary>
        internal static int Lists { get => Mine.Lists; private set => Mine.Lists = value; }
        /// <summary>The last checklist line (the live check and the round report).</summary>
        internal static string LastLine { get => Mine.LastLine; private set => Mine.LastLine = value; }

        /// <summary>The checklist runs: its switch and the enemy-vessel incidents (no incident, nothing to list).</summary>
        internal static bool On => Fixes.IncidentChecklist.On && Fixes.IncidentEnemyVessel.On;

        /// <summary>The battle is over: some enemy vessel is Recovered or Closed and none is detected, assigned or fought.</summary>
        internal static bool After =>
            On && IncidentBook.Any(IncidentKind.EnemyVessel, IncidentState.Recovered, IncidentState.Closed) &&
            !IncidentBook.Any(IncidentKind.EnemyVessel, IncidentState.Detected, IncidentState.Unstaffed, IncidentState.Assigned, IncidentState.Working);

        /// <summary>The vessel's incident is Closed (no able hostile aboard, no turret able to fire): it is no longer the fight.</summary>
        internal static bool Cleared(Submarine sub) =>
            On && sub != null && IncidentBook.State(IncidentKind.EnemyVessel, sub.ID) == IncidentState.Closed;

        /// <summary>
        /// Item 3: the ammo jobs' extra Rest points now (0 outside the after-battle window). 2.22.5 (§3.2): the larger of that
        /// and recovery's Reload points (RecoveryBook.Points: RecoveryPoints while a Running/Overdue checklist has Reload pending).
        /// </summary>
        internal static float Points() => System.Math.Max(After ? Weights.Default.PostBattlePoints : 0f, RecoveryBook.Points(RecoveryItemKind.Reload));

        /// <summary>Item 2 (postbattlecare, retired 2.22.9: always on): a patient's watched small wounds are a Support task now, not an Upkeep one.</summary>
        internal static bool RaisesCare(Character patient) => patient != null && After;

        /// <summary>Once a second (the actuator's monitors): a vessel entering Closed gets its checklist line.</summary>
        internal static void Tick(double now)
        {
            if (!On)
            {
                last.Clear();
                return;
            }
            incidents.Clear();
            IncidentBook.Of(IncidentKind.EnemyVessel, incidents);
            foreach (var (key, state) in incidents)
            {
                bool had = last.TryGetValue(key, out var was);
                last[key] = state;
                if (state != IncidentState.Closed || (had && was == IncidentState.Closed)) { continue; }
                List(key);
            }
        }

        /// <summary>
        /// "[CWP 戰後] 敵船 X 已肅清 → 清單：補洞 a、抽水 b、治療 c、裝填 d、歸還護甲 e、拾回 f". 2.22.5: printed and journaled only
        /// with &lt;IncidentFixes recovery&gt; off (the recovery checklist's line replaces it); LastLine and Lists as before.
        /// </summary>
        private static void List(int key)
        {
            var sub = Entity.FindEntityByID((ushort)key) as Submarine;
            DamageControl.IdlePumps(pumps);
            int hurt = 0;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsDead && c.IsHuman && Sides.IsCrew(c) && c.CharacterHealth != null && c.Vitality < c.MaxVitality) { hurt++; }
            }
            LastLine = $"敵船 {sub?.Info?.Name ?? key.ToString()} 已肅清 → 清單：補洞 {DamageControl.KnownBreaches.Count}、抽水 {pumps.Count}、治療 {hurt}、" +
                $"裝填 {AmmoStock.NeedyLoaders()}、歸還護甲 {CombatGear.Pending()}、拾回 {WreckSalvage.Candidates(sub)}";
            Lists++;
            if (Fixes.IncidentRecovery.On) { return; }
            Log.Key(LogArea.Combat, $"[CWP 戰後] {LastLine}");
            Journal.Note("事故", $"戰後：{LastLine}");
            Audit.Count("戰後", "清單");
        }

        /// <summary>Round start.</summary>
        internal static void Reset()
        {
            last.Clear();
            incidents.Clear();
            Lists = 0;
            LastLine = "";
        }
    }
}
