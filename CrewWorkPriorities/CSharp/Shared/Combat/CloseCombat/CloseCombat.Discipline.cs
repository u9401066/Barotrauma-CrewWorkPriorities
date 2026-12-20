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
    /// 射擊紀律 (2.20.4). A vanilla bot pulls the trigger whenever its barrel is within 45° of the enemy and keeps it pulled:
    /// its aim is perfect whatever its skill, the skill only widens the weapon's own spread (a submachine gun: 13° for
    /// someone trained, 30° for someone who isn't), slows the reload and makes it jam. So an untrained bot emptied its
    /// magazines at fish ten metres off that one round in ten could reach, and had nothing left when they got close (in
    /// play: "沒有彈藥了" two minutes into the trip). Now a bot fires only when enough of its cone lands on the enemy (close
    /// up it always fires, and whatever has hold of it too), and an automatic weapon fires in bursts whose length goes with
    /// the skill, unless the target is near enough that nearly every round hits.
    /// </summary>
    internal static partial class CloseCombat
    {
        private sealed class Burst
        {
            public int Rounds;
            public double Last, PauseUntil;
        }

        private static readonly Dictionary<Character, Burst> bursts = new Dictionary<Character, Burst>();
        private static readonly Dictionary<Character, float> lastChance = new Dictionary<Character, float>();
        private static readonly Dictionary<Character, double> disciplineLog = new Dictionary<Character, double>();
        private const int ChanceSamples = 21;
        /// <summary>This close the trigger is pulled whatever the odds (px).</summary>
        private const float PointBlank = 250f;
        /// <summary>A hit this likely: no pause between bursts.</summary>
        private const float SureHit = 0.6f;
        /// <summary>Weapons that fire this fast are fired in bursts (seconds between rounds).</summary>
        private const float AutomaticReload = 0.25f;
        private const double BurstGap = 0.5;

        private static void ResetDiscipline()
        {
            bursts.Clear();
            lastChance.Clear();
            disciplineLog.Clear();
        }

        /// <summary>Fire (pure): whatever has hold of the bot, anything at arm's length, else only a shot likely enough to land. Checked by cwp:selftest.</summary>
        internal static bool FireRule(float chance, float minHit, float distance, bool onMe) => onMe || distance < PointBlank || chance >= minHit;

        /// <summary>Rounds in a burst by how well the shooter handles the weapon (0 to 1): 3 to 6. Checked by cwp:selftest.</summary>
        internal static int BurstRounds(float success) => 3 + (int)MathF.Round(3f * MathHelper.Clamp(success, 0f, 1f));

        /// <summary>Seconds between bursts: 0.35 for a trained shooter to 0.75 for an untrained one. Checked by cwp:selftest.</summary>
        internal static double BurstPause(float success) => 0.35 + 0.4 * (1.0 - MathHelper.Clamp(success, 0f, 1f));

        /// <summary>The share of the weapon's cone, as held now, that lands on the enemy.</summary>
        private static float HitChance(Character bot, Character enemy, Item weapon, RangedWeapon gun)
        {
            Vector2 muzzle = weapon.WorldPosition + ConvertUnits.ToDisplayUnits(gun.TransformedBarrelPos);
            float rotation = weapon.body?.Rotation ?? weapon.RotationRad;
            if ((weapon.body?.Dir ?? 1f) < 0f) { rotation -= MathHelper.Pi; }
            float half = gun.GetSpread(bot) / 2f + ProjectileSpread(gun.FindProjectile());
            float length = Vector2.Distance(muzzle, enemy.WorldPosition) + 400f;
            var foes = Shapes(enemy, capRadius: false).Select(s => (A: s.A - muzzle, B: s.B - muzzle, s.Radius)).ToList();
            if (foes.Count == 0) { return 0f; }
            bool Lands(float angle)
            {
                var d = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                foreach (var (a, b, r) in foes) { if (RayHit(a, b, r, d, length, out _)) { return true; } }
                return false;
            }
            if (half < 0.0005f) { return Lands(rotation) ? 1f : 0f; }
            int hits = 0;
            for (int i = 0; i < ChanceSamples; i++)
            {
                if (Lands(rotation - half + 2f * half * (i + 0.5f) / ChanceSamples)) { hits++; }
            }
            return hits / (float)ChanceSamples;
        }

        /// <summary>Why the bot doesn't pull the trigger now although nobody is in the way (null: it fires).</summary>
        private static string Undisciplined(Character bot, Character enemy, Item weapon, RangedWeapon gun, double now)
        {
            if (!Settings.Discipline) { return null; }
            float chance = HitChance(bot, enemy, weapon, gun);
            if (lastChance.Count > 64) { lastChance.Clear(); }
            lastChance[bot] = chance;
            float distance = Vector2.Distance(bot.WorldPosition, enemy.WorldPosition) - Size(enemy);
            if (FireRule(chance, Settings.MinHit, distance, OnMe(bot, enemy))) { return null; }
            if (!disciplineLog.TryGetValue(bot, out double last) || now - last >= LogRepeat)
            {
                if (disciplineLog.Count > 64) { disciplineLog.Clear(); }
                disciplineLog[bot] = now;
                Log.Line($"[CWP 射擊] {bot.Name} 先不開火（{enemy.DisplayName}，{distance / 100f:0} 公尺）：打得中的機會 {chance * 100f:0}%（散布 ±{MathHelper.ToDegrees(gun.GetSpread(bot)) / 2f:0}°、武器技能 {bot.GetSkillLevel(Tags.WeaponsSkill):0}），等牠近一點", Color.Yellow);
            }
            return "命中率太低";
        }

        /// <summary>
        /// Called for every round about to leave a managed bot's automatic weapon: false while it pauses between bursts.
        /// </summary>
        private static bool BurstAllows(Character bot, RangedWeapon gun, double now)
        {
            if (!Settings.Discipline || gun.Reload > AutomaticReload) { return true; }
            if (lastChance.TryGetValue(bot, out float chance) && chance >= SureHit) { return true; }
            if (!bursts.TryGetValue(bot, out var burst))
            {
                if (bursts.Count > 64) { bursts.Clear(); }
                bursts[bot] = burst = new Burst();
            }
            // R20 instance: one shooter's burst pause
            if (now < burst.PauseUntil) { return false; }
            if (now - burst.Last > BurstGap) { burst.Rounds = 0; }
            float success = gun.DegreeOfSuccess(bot);
            if (burst.Rounds >= BurstRounds(success))
            {
                burst.Rounds = 0;
                burst.PauseUntil = now + BurstPause(success);
                Count("點發間隔");
                return false;
            }
            burst.Rounds++;
            burst.Last = now;
            return true;
        }
    }
}
