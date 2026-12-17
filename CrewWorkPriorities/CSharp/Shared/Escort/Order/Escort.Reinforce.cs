using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 增援 (2.20.2). In play the player went down outside with one guard against eight fish: four of the crew stood by
    /// aboard and nobody came, because "an escort out there takes care of it" and a rescue from the sub waits until no
    /// hostile is near. When a party out there is outnumbered, has someone down with hostiles around, or has no one left
    /// who can fight, the crew sends armed hands out on its own: each gets an escort objective (guard) for the one in
    /// trouble, which brings the suit, the gun, the way out, the fight and the drag home with it. It is a plain
    /// objective, not an order: nothing is saved with the campaign, and any order from a player replaces it. The gunners
    /// are asked to cover what is near the party. It ends when the one in trouble is back aboard.
    /// </summary>
    internal static partial class Escort
    {
        private sealed class Sortie
        {
            public Character Bot;
            public Character Charge;
            public AIObjectiveEscort Objective;
            public double Since;
            /// <summary>2.21: its Errand lease expired (the bot hasn't been at it for the class's limit): ended like a lost sortie.</summary>
            public bool Lapsed;
        }

        private static readonly Dictionary<Character, Sortie> sorties = new Dictionary<Character, Sortie>();
        private static readonly Dictionary<Character, double> lastNeed = new Dictionary<Character, double>();
        private static readonly Dictionary<Character, double> nextSend = new Dictionary<Character, double>();
        private static readonly Dictionary<Character, double> noneNoted = new Dictionary<Character, double>();

        /// <summary>This many hostiles on a party count as a swarm.</summary>
        internal const int Swarm = 3;
        private const double SendInterval = 3.0;
        private const double NeedMemory = 15.0;
        private const float PartyRange = 1200f;
        /// <summary>A bot out in the water this close to the one in trouble can be sent without coming from the sub.</summary>
        private const float NearOutside = 3000f;

        /// <summary>Above every job aboard, below a player's orders.</summary>
        internal static float ReinforcePriority => AIObjectiveManager.LowestOrderPriority - 0.05f;

        /// <summary>The escort objective the crew gave this bot on its own (no order behind it).</summary>
        internal static AIObjectiveEscort AutoOf(Character bot) =>
            sorties.Count > 0 && bot != null && sorties.TryGetValue(bot, out var s) && !s.Objective.Abandon ? s.Objective : null;

        /// <summary>Hands sent out to this party so far (the test harness reads it).</summary>
        internal static int SentTo(Character charge) => sorties.Values.Count(s => s.Charge == charge);

        private static void ResetReinforce()
        {
            sorties.Clear();
            lastNeed.Clear();
            nextSend.Clear();
            noneNoted.Clear();
        }

        /// <summary>
        /// Why a party out there needs hands from the sub (null: it copes). <paramref name="fighters"/>: guards able and
        /// with rounds, plus the one escorted if up. Checked by cwp:selftest.
        /// </summary>
        internal static string HelpRule(bool chargeDown, int matesDown, int hostiles, int fighters)
        {
            if (hostiles <= 0) { return null; }
            if (chargeDown) { return "倒下了，旁邊還有敵人"; }
            if (matesDown > 0) { return $"有 {matesDown} 人倒下，旁邊還有敵人"; }
            if (hostiles >= Swarm && hostiles > 2 * fighters) { return $"敵人 {hostiles} 隻，能打的只有 {fighters} 人"; }
            return null;
        }

        private static void UpdateReinforce(double now)
        {
            foreach (var s in sorties.Values.ToList())
            {
                var manager = (s.Bot.AIController as HumanAIController)?.ObjectiveManager;
                bool needed = lastNeed.TryGetValue(s.Charge, out double at) && now - at < NeedMemory;
                string end = s.Bot.Removed || s.Bot.IsDead ? "增援的人不在了"
                    : manager == null || !manager.Objectives.Contains(s.Objective) ? "有別的指令"
                    : s.Lapsed ? "一直在做別的（租約逾時）"
                    : s.Charge.Removed || s.Charge.IsDead ? $"{s.Charge.Name} 已經不在了"
                    : !IsAway(s.Charge) && s.Objective.OnStandby && !needed && now - s.Since > 10.0 ? $"{s.Charge.Name} 回到船上了" : null;
                if (end == null) { continue; }
                sorties.Remove(s.Bot);
                s.Objective.Abandon = true;
                CrewWorkPriorities.Log.Line($"[CWP 增援] {s.Bot.Name} 結束增援：{end}", Color.LightGreen);
            }
            var mainSub = Submarine.MainSub;
            if (!Settings.Reinforce || Settings.Reinforcements <= 0 || mainSub == null) { return; }
            foreach (var charge in Parties())
            {
                var team = TeamOf(charge);
                var group = team.Select(e => e.character).Append(charge).ToList();
                var foes = Character.CharacterList.Where(c => c.Enabled && !c.IsIncapacitated && HomeScope.HostileHere(c) &&
                    group.Any(g => Vector2.DistanceSquared(g.WorldPosition, c.WorldPosition) < PartyRange * PartyRange))
                    .OrderBy(c => Vector2.DistanceSquared(c.WorldPosition, charge.WorldPosition)).ToList();
                int fighters = team.Count(e => e.Role == EscortRole.Guard && e.HasRounds && !Casualty.IsWounded(e.character)) + (charge.IsIncapacitated ? 0 : 1);
                int matesDown = MatesOf(charge).Count(c => c.IsIncapacitated);
                string why = HelpRule(charge.IsIncapacitated, matesDown, foes.Count, fighters);
                if (why == null) { continue; }
                lastNeed[charge] = now;
                var caller = team.FirstOrDefault()?.character ?? (charge.IsIncapacitated ? null : charge);
                foreach (var foe in foes.Take(3)) { FieldsOfFire.RequestCover(foe, caller ?? charge, "船外的人被圍"); }
                if (SentTo(charge) >= Settings.Reinforcements || (nextSend.TryGetValue(charge, out double next) && now < next)) { continue; }
                nextSend[charge] = now + SendInterval;
                // 2.22.0.2 (lanerescue): the one in trouble lies in a turret's lane whose shots nothing holds: wait, ask the gunner.
                if (FiringLanes.RescueHold(charge) is string inLane)
                {
                    if (!noneNoted.TryGetValue(charge, out double laneNoted) || now - laneNoted > 30.0)
                    {
                        noneNoted[charge] = now;
                        CrewWorkPriorities.Log.Line($"[CWP 增援] {charge.Name} {why}，先不派人：{inLane}（lanerescue）", Color.Orange);
                    }
                    continue;
                }
                var bot = PickReinforcement(charge, mainSub, out string none);
                if (bot?.AIController is not HumanAIController ai)
                {
                    if (!noneNoted.TryGetValue(charge, out double noted) || now - noted > 30.0)
                    {
                        noneNoted[charge] = now;
                        CrewWorkPriorities.Log.Line($"[CWP 增援] {charge.Name} {why}，但派不出人：{none}", Color.Orange);
                    }
                    continue;
                }
                var objective = new AIObjectiveEscort(bot, ai.ObjectiveManager, charge, GuardOption, 1f) { Auto = true };
                ai.ObjectiveManager.AddObjective(objective);
                var sortie = new Sortie { Bot = bot, Charge = charge, Objective = objective, Since = now };
                sorties[bot] = sortie;
                // Present while the escort is alive in its list: a guard fights through vanilla's own combat objective (added
                // beside the escort, not under it), so "the escort is current" would end a sortie in the middle of the fight.
                var escortOf = ai.ObjectiveManager;
                RosterSweep.Claim(bot, ErrandSource.Sortie, bot.ID, $"增援@{charge.Name}", "Escort", WorkClass.Station, null, objective,
                    held: () => sorties.TryGetValue(bot, out var s) && s == sortie, lapse: () => sortie.Lapsed = true,
                    working: () => Executor.Alive(escortOf, objective));
                float meters = Vector2.Distance(bot.WorldPosition, charge.WorldPosition) / 100f;
                CrewWorkPriorities.Log.Line($"[CWP 增援] {charge.Name} {why} → 派 {bot.Name} 帶武器出艙（{meters:0} 公尺，武器 {bot.GetSkillLevel(Tags.WeaponsSkill):0}）", Color.Orange);
                if (caller != null && caller.IsBot)
                {
                    Speech.Say(caller, Talk.Alert, Topic.Escort, charge.IsIncapacitated
                        ? $"{charge.DisplayName} 倒下了，敵人還有 {foes.Count} 隻，請求增援！我先把人往船上拖！"
                        : $"敵人 {foes.Count} 隻，擋不住，請求增援！{charge.DisplayName}，往船上撤！", $"cwpreinforceask{charge.ID}", 30f, crew: true);
                }
                Speech.Say(bot, Talk.Report, Topic.Escort, $"收到，我帶武器出去支援 {charge.DisplayName}！", $"cwpreinforce{bot.ID}", 30f, fresh: true);
                FiringLanes.Announce(bot, charge);
            }
        }

        /// <summary>Whoever is out there with escorts, and anyone of ours down in the water near the sub.</summary>
        private static List<Character> Parties()
        {
            var list = Charges();
            foreach (var s in sorties.Values) { if (!list.Contains(s.Charge)) { list.Add(s.Charge); } }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsHuman || !Sides.IsCrew(c) || !c.IsIncapacitated || list.Contains(c)) { continue; }
                if (c.Submarine == null && (c.CurrentHull ?? c.AnimController?.CurrentHull) == null && !WorldState.Unplaced(c)) { list.Add(c); }
            }
            list.RemoveAll(c => c.Removed || c.IsDead || !IsAway(c) || DistanceToCrewSub(c.WorldPosition) > Settings.ReinforceRange);
            return list;
        }

        private static float DistanceToCrewSub(Vector2 position)
        {
            float best = float.MaxValue;
            foreach (var hull in Hull.HullList)
            {
                if (hull.Removed || !HomeScope.IsHome(hull.Submarine)) { continue; }
                var rect = hull.WorldRect;
                float x = MathHelper.Clamp(position.X, rect.X, rect.X + rect.Width);
                float y = MathHelper.Clamp(position.Y, rect.Y - rect.Height, rect.Y);
                best = Math.Min(best, Vector2.Distance(position, new Vector2(x, y)));
            }
            return best;
        }

        /// <summary>
        /// The best hand to send: aboard, able, without orders or a job that can't wait, with a suit to be had; never the
        /// medic; by weapons skill, a gun already carried, and not taken off a turret or the helm unless nobody else can.
        /// <see cref="Settings.KeepAboard"/> of the able crew stay aboard (aboard: at home, our station joined to the sub included).
        /// </summary>
        private static Character PickReinforcement(Character charge, Submarine mainSub, out string none)
        {
            none = "沒有閒著的人";
            int aboard = Character.CharacterList.Count(c => c.IsHuman && Sides.IsCrew(c) && WorldState.IsAvailable(c) && HomeScope.IsAtHome(c));
            bool spare = aboard - 1 >= Settings.KeepAboard;
            if (!spare) { none = $"船上只剩 {aboard} 人能行動（至少留 {Settings.KeepAboard} 人）"; }
            Character best = null;
            float bestScore = float.MinValue;
            bool noSuit = false;
            foreach (var c in Character.CharacterList)
            {
                if (c == charge || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                // 2.21: the common part through the roster (far work: a tethered bot, the reactor warden, stays aboard).
                bool legacy = WorldState.IsAvailable(c) && !HasActiveOrders(ai.ObjectiveManager) && !WorldState.IsCaregiver(c) && !Casualty.IsWounded(c) &&
                    !Triage.OffDuty(c) && !FireFighting.IsAssigned(c) && !OutsideRescue.IsRescuer(c) && !BuddyAid.IsHelping(c) && !SelfRescue.IsBreaching(c);
                var need = FreeNeed.Legacy(float.NaN, FreeClaims.Unfit | FreeClaims.Caregiver | FreeClaims.FireTeam | FreeClaims.Rescuer | FreeClaims.Buddy |
                    FreeClaims.Breach, FreeFlags.Far | FreeFlags.MainSub, null, WorkClass.Station);
                if (!RosterSweep.Free(c, need, "Escort.PickReinforcement", legacy)) { continue; }
                // From aboard (while the sub can spare one), or already out there near them without an order (2.20.4).
                bool near = c.CurrentHull == null && c.Submarine == null && Vector2.DistanceSquared(c.WorldPosition, charge.WorldPosition) < NearOutside * NearOutside;
                if (!near && !(spare && HomeScope.IsAtHome(c))) { continue; }
                if (sorties.ContainsKey(c) || Of(c) != null) { continue; }
                bool suited = HumanAIController.HasDivingSuit(c, OutsideRescue.MinTank, true, true);
                if (!suited && !OutsideRescue.SuitObtainable(c))
                {
                    noSuit = true;
                    continue;
                }
                bool gun = c.Inventory?.FindItem(i => Weapons.IsWeapon(i) && Weapons.Get(i).Ranged, recursive: true) != null;
                float score = c.GetSkillLevel(Tags.WeaponsSkill) + (gun ? 30f : 0f) + (suited ? 15f : 0f)
                    - (Gunnery.HoldsPost(c) ? 40f : 0f) - (c.Info?.Job?.Prefab?.Identifier == CaptainJob ? 50f : 0f)
                    - Math.Min(Vector2.Distance(c.WorldPosition, charge.WorldPosition) / 100f, 30f) + (near ? 100f : 0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            if (best == null && noSuit) { none = "有人手，但沒有能穿的潛水衣"; }
            return best;
        }
    }
}
