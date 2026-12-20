using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 隊形 (formation) out in the water. Fighting, guards went vanilla's way: a crewmate in the line of fire made them
    /// swim closer to the enemy, all along the same line, until they floated inside each other. Guards with guns now
    /// stand abreast of the charge, spread out across the line to the enemy: nobody is in front of anybody, and whoever
    /// is still blocked moves farther out to the side. In peace escorts keep an arm's length from each other and the charge.
    /// </summary>
    internal sealed partial class AIObjectiveEscort
    {
        /// <summary>The first place beside the charge (outside its own line of fire), then one every so far.</summary>
        private const float FirstStation = 200f;
        private const float StationSpacing = 170f;
        private const float StationAhead = 30f;
        /// <summary>Moves once it's this far off its place, until it's there: every small correction turns the gun away.</summary>
        private const float OffStation = 140f;
        private const float AtStation = 60f;
        private const float MaxShift = 300f;
        private const double StationInterval = 0.25;
        private const float TooClose = 110f;
        private const float FarEnough = 160f;
        private const float ApartRange = 600f;

        private Vector2 station;
        private double nextStation;
        private float shift;
        private bool takingPlace;
        private bool movingApart;

        /// <summary>
        /// AIObjectiveCombat.Move for a guard out in the water with a gun: holds its place in the line instead of going
        /// after the enemy. False: vanilla moves it (melee, aboard, on foot).
        /// </summary>
        internal bool CombatStation(AIObjectiveCombat combat, Character enemy, float deltaTime)
        {
            var charge = Charge;
            if (!Escort.Settings.Formation || combat.WeaponComponent is not RangedWeapon || charge == null) { return false; }
            if (character.CurrentHull != null && WorldState.IsSite(character.Submarine) && HoldGround(combat, enemy)) { return true; }
            // In the sea, or both in the same flooded room.
            if (character.CurrentHull != charge.CurrentHull || (charge.CurrentHull != null && !WorldState.IsSite(charge.Submarine)) ||
                !character.AnimController.InWater || !charge.AnimController.InWater) { return false; }
            // Vanilla's swim toward the enemy would go on beside this.
            combat.RemoveFollowTarget();
            double now = Timing.TotalTime;
            shift = CloseCombat.HeldUp(character, now) ? Math.Min(shift + 150f * deltaTime, MaxShift) : Math.Max(shift - 50f * deltaTime, 0f);
            if (now >= nextStation)
            {
                nextStation = now + StationInterval;
                station = Station(charge, enemy);
            }
            Vector2 to = station - character.WorldPosition;
            SteeringManager.Reset();
            float off = takingPlace ? AtStation : OffStation;
            takingPlace = to.LengthSquared() > off * off;
            if (takingPlace)
            {
                combat.isMoving = true;
                SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(to));
                SteeringManager.SteeringAvoid(deltaTime, 2f, 0.5f);
            }
            return true;
        }

        private const float HoldRange = 1000f;
        private const float HoldClose = 250f;

        /// <summary>
        /// On the dry floor of a wreck's (ruin's…) room with a clear shot: stands and shoots instead of walking up to the
        /// enemy, through doors into rooms nobody has seen. With a crewmate in the way (held up) vanilla moves it.
        /// </summary>
        private bool HoldGround(AIObjectiveCombat combat, Character enemy)
        {
            if (character.AnimController.InWater || character.IsClimbing || CloseCombat.HeldUp(character, Timing.TotalTime)) { return false; }
            float distance = Vector2.Distance(character.WorldPosition, enemy.WorldPosition);
            if (distance > HoldRange || distance < HoldClose || !character.CanSeeTarget(enemy)) { return false; }
            combat.RemoveFollowTarget();
            combat.isMoving = false;
            SteeringManager.Reset();
            return true;
        }

        private static Character Fighting(AIObjectiveEscort escort) =>
            escort.character.AIController is HumanAIController ai
                ? ai.ObjectiveManager.Objectives.OfType<AIObjectiveCombat>().FirstOrDefault(o => !o.Abandon && o.Enemy != null && !o.Enemy.Removed && !o.Enemy.IsDead)?.Enemy
                : null;

        private Vector2 Station(Character charge, Character enemy)
        {
            var guards = Escort.TeamOf(charge).Where(e => e.Role == EscortRole.Guard && e.character.CurrentHull == charge.CurrentHull).OrderBy(e => e.character.ID).ToList();
            int index = Math.Max(guards.IndexOf(this), 0);
            Vector2 at = charge.WorldPosition;
            // One line for all of them, across the way to everything they fight; enemies all around: each its own.
            Vector2 axis = Vector2.Zero;
            foreach (var e in guards)
            {
                var other = e == this ? enemy : Fighting(e);
                Vector2 toward = other == null ? Vector2.Zero : other.WorldPosition - at;
                if (toward.LengthSquared() > 1f) { axis += Vector2.Normalize(toward); }
            }
            if (axis.LengthSquared() < 0.1f) { axis = enemy.WorldPosition - at; }
            if (axis.LengthSquared() < 1f) { axis = Vector2.UnitX; }
            axis.Normalize();
            Vector2 across = new Vector2(-axis.Y, axis.X);
            float side = index % 2 == 0 ? 1f : -1f;
            var (lateral, ahead) = StationOffset(index, shift);
            float out1 = lateral;
            if (shift > 100f && Note("stepahead", Timing.TotalTime, 20.0))
            {
                Escort.Log(character, $"{charge.Name} 擋在射線上 → 往前站到 {charge.Name} 和 {enemy.DisplayName} 之間再開火");
            }
            // Rock on that side: beyond the others on the other side, else behind the charge.
            foreach (float offset in new[] { side * out1, -side * (out1 + StationSpacing * 0.5f) })
            {
                Vector2 spot = at + across * offset + axis * ahead;
                if (charge.CurrentHull == null ? Open(at, spot) : LocalPath.Clear(charge, spot) && Hull.FindHull(spot, charge.CurrentHull, useWorldCoordinates: true) == charge.CurrentHull) { return spot; }
            }
            return at - axis * FirstStation - across * side * StationSpacing * 0.5f;
        }

        /// <summary>
        /// A guard's place relative to the charge, facing the enemy: beside the charge and a step ahead; the longer a
        /// crewmate (the charge, mostly) is in its line of fire, the farther ahead and out, until the charge is behind
        /// its muzzle (2.20.3: holding fire is no protection; it moves to where it can shoot). Checked by cwp:selftest.
        /// </summary>
        internal static (float Lateral, float Ahead) StationOffset(int index, float shift) =>
            (FirstStation + StationSpacing * (index / 2) + shift * 0.5f, StationAhead + shift);

        private static bool Open(Vector2 from, Vector2 to) =>
            Submarine.CheckVisibility(ConvertUnits.ToSimUnits(from), ConvertUnits.ToSimUnits(to), ignoreLevel: false, ignoreSubs: false, ignoreSensors: true) == null;

        /// <summary>Just following (or waiting) and floating into someone: away from them first.</summary>
        private bool KeepApart(float deltaTime)
        {
            var charge = Charge;
            if (!Escort.Settings.Formation || job is not (Job.Follow or Job.Hold or Job.None) || character.CurrentHull != null || charge.CurrentHull != null ||
                !character.AnimController.InWater || Vector2.DistanceSquared(character.WorldPosition, charge.WorldPosition) > ApartRange * ApartRange)
            {
                movingApart = false;
                return false;
            }
            float range = movingApart ? FarEnough : TooClose;
            Vector2 push = Vector2.Zero;
            foreach (var other in Character.CharacterList)
            {
                if (other == character || other.Removed || other.IsDead || !other.IsHuman || !Sides.IsCrew(other) || other.CurrentHull != null) { continue; }
                Vector2 away = character.WorldPosition - other.WorldPosition;
                float distance = away.Length();
                if (distance >= range) { continue; }
                // Right on top of each other: by ID, so that the two don't pick the same way.
                push += distance > 5f ? away / distance * (1f - distance / range + 0.1f) : new Vector2(character.ID > other.ID ? 1f : -1f, 0.3f);
            }
            movingApart = push.LengthSquared() > 0.0001f;
            if (!movingApart) { return false; }
            SteeringManager.Reset();
            SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(push));
            SteeringManager.SteeringAvoid(deltaTime, 2f, 0.5f);
            return true;
        }

        // ---------------------------------------------------------------- saying what's going on

        /// <summary>What a team fought around its charge since the last "all clear".</summary>
        private sealed class Fight
        {
            public readonly Dictionary<Character, string> Enemies = new Dictionary<Character, string>();
            public double Last;
        }

        private const double ClearAfter = 3.0;
        private static readonly Dictionary<Character, Fight> fights = new Dictionary<Character, Fight>();

        /// <summary>Round start: forgets the fights and the round's counts (8C-6 gap entries, 8C-7 ammo drops).</summary>
        internal static void ResetFights()
        {
            fights.Clear();
            GapEntries = 0;
            GapGaveUp = 0;
            AmmoDrops = 0;
            AmmoDropsUnfed = 0;
        }

        /// <summary>"右下方 12 公尺", seen from the charge (that's who has to look there).</summary>
        private static string Where(Character charge, Character enemy) =>
            $"{Gunnery.Bearing(enemy.WorldPosition - charge.WorldPosition)} {Vector2.Distance(enemy.WorldPosition, charge.WorldPosition) / 100f:0} 公尺";

        /// <summary>One guard says what is being shot at and where; the others only say so when they take another target.</summary>
        private void CallTarget(Character charge, Character enemy, List<AIObjectiveEscort> team, bool attacking)
        {
            double now = Timing.TotalTime;
            if (!fights.TryGetValue(charge, out var fight)) { fights[charge] = fight = new Fight(); }
            fight.Last = now;
            fight.Enemies[enemy] = enemy.DisplayName;
            string where = Where(charge, enemy);
            bool shared = team.Any(e => e != this && Fighting(e) == enemy);
            Escort.Log(character, $"護衛：{(shared ? "一起打" : "迎擊")} {enemy.DisplayName}（{where}{(attacking ? "，正在攻擊我們" : "")}）");
            if (shared) { return; }
            int same = Character.CharacterList.Count(c => c.Enabled && HomeScope.HostileHere(c) && !c.IsIncapacitated && c.SpeciesName == enemy.SpeciesName && WithinLeash(c));
            // 2.22.8 K5 (FIXPLAN-1218 8C-10): people share the species "human" but not the name: 「Bot1 ×7」 counted seven
            // boarders under the nearest one's name. They are counted as enemies, the nearest named. No switch (wording only).
            // 2.22.8 review (experience-3): the fragment is zh-TW like the older host sentence it goes into (one language per line).
            string what = same <= 1 ? enemy.DisplayName
                : enemy.IsHuman ? $"{same} 名敵人（最近的是{enemy.DisplayName}）"
                : $"{enemy.DisplayName} ×{same}";
            bool split = team.Any(e => e != this && Fighting(e) is Character other && other.SpeciesName != enemy.SpeciesName);
            Speech.Say(character, Talk.Alert, Topic.Escort,
                split ? $"我打{where}的 {enemy.DisplayName}！" : $"{where}有 {what}{(attacking ? "，衝著我們來" : "")}，開火！",
                $"cwpescortengage{enemy.SpeciesName}_{charge.ID}", 12f, crew: true);
        }

        /// <summary>Something out there in the dark: named by bearing only, and left alone while it leaves the team alone.</summary>
        private void CallDark(Character charge, Character unseen)
        {
            if (!Note($"dark{unseen.ID}", Timing.TotalTime)) { return; }
            string where = Where(charge, unseen);
            Escort.Log(character, $"{where}有 {unseen.DisplayName}，沒有燈照到也沒在攻擊 → 先不開火");
            Speech.Say(character, Talk.Alert, Topic.Escort, $"{where}好像有東西，太暗看不清楚，先不開火。有燈照一下那邊！", $"cwpescortdark_{charge.ID}", 30f, crew: true);
        }

        /// <summary>Nothing of it left around: what it was, so that nobody wonders whether it's over.</summary>
        private void CallClear(Character charge, bool threat)
        {
            if (!fights.TryGetValue(charge, out var fight)) { return; }
            double now = Timing.TotalTime;
            if (threat || fight.Enemies.Keys.Any(e => !e.Removed && !e.IsDead && !e.IsIncapacitated && WithinLeash(e))) { fight.Last = now; }
            // R20 hold: a charge's fight ends after ClearAfter without enemies
            if (now - fight.Last < ClearAfter) { return; }
            fights.Remove(charge);
            var killed = fight.Enemies.Where(e => e.Key.IsDead || e.Key.Removed || e.Key.IsIncapacitated).GroupBy(e => e.Value).Select(g => g.Count() > 1 ? $"{g.Key} ×{g.Count()}" : g.Key).ToList();
            string result = killed.Count > 0 ? $"解決了 {string.Join("、", killed)}" : "牠們走了";
            Escort.Log(character, $"附近沒有敵人了（{result}）");
            Speech.Say(character, Talk.Report, Topic.Escort, $"附近安全了，{result}。", $"cwpescortclear_{charge.ID}", 10f, crew: true);
        }
    }
}
