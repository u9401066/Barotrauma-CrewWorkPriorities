using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>Boss fights: every turret manned, suits on in time.</summary>
    internal static partial class Gunnery
    {
        /// <summary>A boss is close: every turret that can bear is manned, posts stay, everyone suits up.</summary>
        public static bool BossActive => Settings.BossStrength > 0f && Timing.TotalTime < bossUntil;
        public static Character Boss => BossActive ? boss : null;

        internal static bool IsBoss(Character enemy)
        {
            if (Settings.BossStrength <= 0f || enemy == null) { return false; }
            float strength = enemy.Params.AI?.CombatStrength ?? 0f;
            return (strength > 0f ? strength : enemy.MaxVitality) >= Settings.BossStrength;
        }

        /// <summary>
        /// A known boss (see <see cref="IsBoss"/>) within <see cref="Settings.BossRange"/> starts the boss fight: battle
        /// stations before it is in range, every turret that can bear on any part of it manned, the posts kept while it
        /// circles, one hand left for the leaks (DamageControl took the gunners away four times in a minute and a half
        /// while a Praywhale rammed the hull), and everyone into a diving suit before it hits. Radioed once per boss.
        /// </summary>
        private static void BossWatch(Submarine mainSub, double now)
        {
            if (Settings.BossStrength <= 0f) { return; }
            bool aware = Awareness.Enabled;
            Character nearest = null;
            float best = Settings.BossRange;
            foreach (var enemy in Character.CharacterList)
            {
                if (!Outside(enemy) || !IsBoss(enemy) || (aware && !Known(enemy, now))) { continue; }
                float d = Vector2.Distance(enemy.WorldPosition, mainSub.WorldPosition);
                if (d > best) { continue; }
                best = d;
                nearest = enemy;
            }
            bossesCalled.RemoveWhere(e => e.Removed || e.IsDead);
            if (nearest == null)
            {
                if (boss != null && now >= bossUntil)
                {
                    Log($"[CWP] BOSS 戰結束：{(boss.IsDead ? $"{boss.DisplayName} 被擊殺" : $"{boss.DisplayName} 離開了")}", Color.LightGreen);
                    boss = null;
                }
                return;
            }
            bossUntil = now + BossHold;
            boss = nearest;
            if (!bossesCalled.Add(nearest)) { return; }
            float strength = nearest.Params.AI?.CombatStrength ?? 0f;
            string where = Where(nearest, mainSub);
            string text = $"大型怪物！{where}有 {nearest.DisplayName}，全員就戰鬥崗位，先穿好潛水衣！";
            Log($"[CWP] BOSS 戰：{nearest.DisplayName}（戰力 {strength:0}、生命 {nearest.MaxVitality:0}）在{where} → 能瞄準它的砲塔全部上人、崗位不撤、只留一人補洞、全員先穿潛水衣", Color.Orange);
            reported.Add(nearest);
            sideSaid[Side(nearest, mainSub)] = now;
            // This was the battle stations call: the summary would only repeat it; hostiles called out from now on are new ones.
            stationsCalled = true;
            nextBattleCall = now + BattleCallGap;
            var speaker = contacts.TryGetValue(nearest, out var seen) && Speech.CanSpeak(seen.By) && WorldState.IsAvailable(seen.By) ? seen.By
                : Speech.Anyone(c => posts.ContainsKey(c) || c == watcher);
            if (speaker != null) { Speech.Say(speaker, Talk.Alert, Topic.Contact, text, $"cwpboss{nearest.ID}", 0f, crew: true); }
        }
    }
}
