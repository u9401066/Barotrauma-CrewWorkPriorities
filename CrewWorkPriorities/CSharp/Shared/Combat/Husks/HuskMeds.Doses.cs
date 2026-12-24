using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Getting a dose to whoever needs it.</summary>
    internal static partial class HuskMeds
    {
        /// <summary>Antibiotics our crew can get at: on board in cabinets or the floor, or carried by a bot.</summary>
        private static int Stock()
        {
            int count = 0;
            ItemScan.CandidatesNow(Antibiotics, stockScratch);
            foreach (var item in stockScratch)
            {
                if (!IsAntibiotic(item) || HomeScope.NotOurs(item)) { continue; }
                var root = item.GetRootInventoryOwner();
                if (root is Character holder) { if (holder.IsBot && holder.OnOurTeam() && !holder.IsDead) { count++; } continue; }
                if (WorldState.IsCrewSub(item.Submarine ?? root?.Submarine)) { count++; }
            }
            stockScratch.Clear();
            return count;
        }

        /// <summary>Scratch: the items <see cref="Stock"/> looks at (emptied after it: the next husks may be rounds away).</summary>
        private static readonly List<Item> stockScratch = new List<Item>();
        /// <summary>The antibiotics' prefabs, and the setting they are of.</summary>
        private static ItemScan.PrefabFilter antibiotics;
        private static Identifier[] antibioticsOf;

        /// <summary>Where an antibiotic can be found (2.26.0: before, every item in the world was asked, once a second): the caller asks <see cref="IsAntibiotic"/>.</summary>
        internal static ItemScan.PrefabFilter Antibiotics
        {
            get
            {
                if (antibiotics == null || antibioticsOf != Settings.Items)
                {
                    var ids = antibioticsOf = Settings.Items;
                    antibiotics = new ItemScan.PrefabFilter(p => ids.Any(id => p.Identifier == id || p.Tags.Contains(id)), noBanned: false, ids);
                }
                return antibiotics;
            }
        }

        /// <summary>Gets a dose to the one who needs it; true if one is now committed to them.</summary>
        private static bool Serve(Need need, double now)
        {
            var who = need.Who;
            if (jobs.ContainsKey(who) || fetching.Values.Any(f => f.For == who)) { return true; }
            // A bot able to act injects itself (fetching one first if it has to).
            if (who.IsBot && Config.IsManagedBot(who) && !who.IsIncapacitated && !who.BothHandsDisabled)
            {
                var own = Carried(who);
                if (own != null)
                {
                    Inject(who, who, own, need.Treat, need.Infection);
                    return true;
                }
                return Fetch(who, who, need, now, $"抗生素（{(need.Treat ? "壓住寄生蟲" : "防畫皮")}）");
            }
            // A player carrying one uses it himself: remind them (once a minute), nobody else comes meanwhile.
            if (Patients.IsPlayerPatient(who) && !who.IsIncapacitated && Carried(who) != null)
            {
                if (!playerNoted.TryGetValue(who, out double noted) || now - noted > PlayerNote)
                {
                    playerNoted[who] = now;
                    var speaker = Dispensers(who, now, need.Treat, giving: false).FirstOrDefault();
                    if (speaker != null && Husks.Settings.Announce)
                    {
                        Speech.Say(speaker, Talk.Alert, Topic.Antibiotics, need.Treat
                            ? $"{who.DisplayName}，你身上有抗生素，打一針壓住寄生蟲（{need.Infection:0}%）！"
                            : $"{who.DisplayName}，你在跟畫皮近身，身上有抗生素可以先打一針（10 分鐘內感染速度減半，會有點器官損傷）。", $"cwpabself{who.ID}", 60f);
                    }
                }
                return true;
            }
            // Players and the downed: one crewmate brings a dose and injects it (not into a melee).
            if (RearAid.EnemyNear(who)) { return false; }
            foreach (var dispenser in Dispensers(who, now, need.Treat))
            {
                var dose = Carried(dispenser);
                if (dose == null || dispenser.AIController is not HumanAIController ai) { continue; }
                float priority = need.Treat ? TreatPriority(need.Infection) : PreventPriority;
                var objective = new AIObjectiveDose(dispenser, ai.ObjectiveManager, who, need.Treat, priority);
                ai.ObjectiveManager.AddObjective(objective);
                jobs[who] = new Job { Dispenser = dispenser, Objective = objective, Started = now };
                Log.Line($"[CWP 防疫] {dispenser.Name} → 去幫 {who.Name} 打抗生素（{(need.Treat ? $"已感染 {need.Infection:0}%" : "近身接觸畫皮，預防")}）", Color.LightGreen);
                return true;
            }
            // Nobody carries one: one crewmate (caregivers first) fetches one for them.
            var runner = Dispensers(who, now, need.Treat).FirstOrDefault(d => !fetching.ContainsKey(d));
            return runner != null && Fetch(runner, who, need, now, $"抗生素（給 {who.Name}）");
        }

        /// <summary>
        /// Who can bring a dose: not already bringing one, not just failed this patient; caregivers first, then other
        /// bots; carrying one first; nearest first; on the same sub (or both outside, close). 2.21.1 (7b, &lt;CareFixes
        /// huskroster&gt;): free through the roster ("HuskMeds.Giver": the ship's watch isn't sent off the boat while someone
        /// else could go; treating an infection is Life work). <paramref name="giving"/> false: only who says the reminder.
        /// </summary>
        private static IEnumerable<Character> Dispensers(Character patient, double now, bool treat, bool giving = true)
        {
            var need = new FreeNeed(WorkKind.Errand, treat ? WorkClass.Life : WorkClass.Support, float.NaN, patient.CurrentHull, FreeFlags.AllowOrdered, FreeClaims.None);
            return Character.CharacterList
                .Where(c => c != patient && c.IsBot && Config.IsManagedBot(c) && !c.IsIncapacitated && !c.BothHandsDisabled && SameSide(c, patient) &&
                    !jobs.Values.Any(j => j.Dispenser == c) && !(failed.TryGetValue((c, patient), out double until) && now < until) &&
                    // 2.22.8 K5 (ROADMAP W4, <BoardFixes jobswave2>): the old verdict reads the bot's state too (Down blocks).
                    (!giving || RosterSweep.Free(c, need, "HuskMeds.Giver")))
                .OrderBy(c => WorldState.IsCaregiver(c) ? 0 : 1)
                .ThenBy(c => Carried(c) != null ? 0 : 1)
                .ThenBy(c => Vector2.DistanceSquared(c.WorldPosition, patient.WorldPosition));
        }

        private static bool SameSide(Character a, Character b)
        {
            if (a.Submarine == null || b.Submarine == null)
            {
                return a.Submarine == null && b.Submarine == null && Vector2.DistanceSquared(a.WorldPosition, b.WorldPosition) < CrewThreatRange * CrewThreatRange;
            }
            return a.Submarine == b.Submarine || a.Submarine.IsConnectedTo(b.Submarine);
        }

        private static bool Fetch(Character bot, Character patient, Need need, double now, string label)
        {
            if (fetching.ContainsKey(bot)) { return fetching[bot].For == patient; }
            if (fetchRetry.TryGetValue(bot, out double retry) && now < retry) { return false; }
            if (!Loadout.OnOwnSub(bot) || bot.AIController is not HumanAIController ai) { return false; }
            if (!Item.ItemList.Any(i => IsAntibiotic(i) && i.GetRootInventoryOwner() is not Character && Loadout.IsRestockSource(i, bot))) { return false; }
            var manager = ai.ObjectiveManager;
            float priority = need.Treat ? TreatPriority(need.Infection) : PreventPriority;
            var active = Executor.Trips.Active(manager, out var info);
            if (active != null && Executor.Trips.PriorityFor(info) >= priority) { return false; }
            Executor.Trips.Prune(manager, below: priority);
            var objective = new AIObjectiveGetItem(bot, Settings.Items, manager, equip: false, checkInventory: false)
            {
                ItemCount = 1,
                AllowStealing = false,
                SpeakIfFails = false,
                AllowToFindDivingGear = DamageControl.Flooding,
                ItemFilter = i => IsAntibiotic(i) && Loadout.IsRestockSource(i, bot)
            };
            Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Carry, label, priority, Cond.None) { Medical = true });
            fetching[bot] = (objective, patient);
            Log.Line($"[CWP 防疫] {bot.Name}：去拿{label}", Color.LightBlue);
            return true;
        }

        internal static void Inject(Character user, Character patient, Item dose, bool treat, float infection)
        {
            var limb = patient.AnimController?.GetLimb(LimbType.Torso) ?? patient.AnimController?.MainLimb;
            string name = dose.Name;
            DoseLog.OwnUse++; // recheck 2 (r2c-3): not a rescuer's choice for check (2)
            try { dose.ApplyTreatment(user, patient, limb); }
            finally { DoseLog.OwnUse--; }
            string why = treat ? $"壓住寄生蟲（{infection:0}%）" : "近身接觸畫皮，預防";
            Log.Line(user == patient
                ? $"[CWP 防疫] {user.Name}：自己打了 {name}（{why}）"
                : $"[CWP 防疫] {user.Name}：幫 {patient.Name} 打了 {name}（{why}）", Color.LightGreen);
            if (user != patient && Husks.Settings.Announce)
            {
                Speech.Say(user, Talk.Report, Topic.Antibiotics, $"{patient.DisplayName}，幫你打了抗生素（{why}）。", $"cwpabgiven{patient.ID}", 20f);
            }
        }

        /// <summary>Still needs the dose the dispenser is bringing (any source counts: a fresh dose shows as resistance).</summary>
        internal static bool StillNeeds(Character patient, bool treat)
        {
            if (patient == null || patient.Removed || patient.IsDead) { return false; }
            float infection = Husks.Strength(patient, out var prefab);
            float active = prefab?.ActiveThreshold ?? ActiveDefault;
            float resistance = ResistanceOf(patient);
            if (treat) { return infection >= 1f && infection < active && !Husks.CureAtHand && resistance < JustDosed; }
            return infection < 1f && resistance < ResistanceLeft;
        }

        internal static bool CarriesDose(Character c) => Carried(c) != null;

        internal static Item DoseOf(Character c) => Carried(c);
    }
}
