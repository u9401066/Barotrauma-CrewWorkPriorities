using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Antibiotics against husks. A dose gives "husk infection resistance" for 10 minutes (the parasite grows at half
    /// speed) and, below the active stage (75%), pushes an infection back by about 30% over a minute — at the price of
    /// about 33 organ damage (a third of a crewmate's health, treated like any injury with painkillers). Vanilla bots
    /// never use them against husks (the parasite barely costs vitality), and CWP only said "use antibiotics". Now:
    /// - the infected (below 75%) get a dose when calyxanide is out of reach and the last dose has worn off (resistance
    ///   gone: about every 9 minutes; sooner once past 50%) — they come first, and the stock is kept for them;
    /// - prevention only for those in contact with a husk (fighting one, or one within a few metres) — or everyone
    ///   while husks are a threat with prevent="all";
    /// - nobody gets one with organ damage already at <see cref="HuskMeds.Settings.MaxOrganDamage"/> or more;
    /// - bots inject themselves (fetching one aboard first); one caregiver (or another bot carrying a dose) brings it to
    ///   players and the downed; a player carrying one is only reminded to use it.
    /// </summary>
    internal static class HuskMeds
    {
        /// <summary>The antibiotics attributes of &lt;Husks&gt;: a preventive dose each while husks are a threat, a dose a minute for the infected.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static Identifier[] Items = { "antibiotics".ToIdentifier() };
            /// <summary>Preventive doses: "contact" (fighting a husk / one close by), "all" (everyone while husks are a threat), "off".</summary>
            public static string Prevent = "contact";
            /// <summary>No antibiotics for someone with this much organ damage already (each dose adds about 33).</summary>
            public static float MaxOrganDamage = 40f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("antibiotics", true);
                // "auto": whatever the item catalog finds granting husk resistance (vanilla antibiotics, modded ones too).
                string text = r.Text("antibioticitems");
                Identifier[] items;
                if (string.IsNullOrEmpty(text) || text.Equals("auto", StringComparison.OrdinalIgnoreCase))
                {
                    items = ItemCatalog.HuskPreventives().Select(p => p.Identifier).ToArray();
                    if (items.Length == 0) { items = new[] { "antibiotics".ToIdentifier() }; }
                }
                else
                {
                    items = Config.SplitIds(text).ToArray();
                    if (Enabled) { Config.WarnUnknownItems(items, "Husks", "Husks antibioticitems", r.Warnings); }
                }
                Items = items;
                Prevent = r.Choice("prevent", "contact", "contact", "all", "off");
                MaxOrganDamage = r.Float("maxorgandamage", 40f, 0f, 200f);
            }
        }

        private static readonly Identifier Resistance = "huskinfectionresistance".ToIdentifier();
        private static readonly Identifier OrganDamage = "organdamage".ToIdentifier();
        private const double Interval = 1.0;
        /// <summary>Resistance from a fresh dose is 600 (300 if botched) and drains 1/s: above this, dosed within the minute.</summary>
        private const float JustDosed = 540f;
        /// <summary>Below this the protection is about to run out.</summary>
        private const float ResistanceLeft = 60f;
        /// <summary>Past this the infected get another dose once the last one's push-back (a minute) is over.</summary>
        private const float Serious = 50f;
        private const float ContactRange = 600f;
        private const float ThreatRange = 3000f;
        private const float CrewThreatRange = 2000f;
        private const double FetchRetry = 30.0;
        private const double JobLimit = 60.0;
        private const double FailCooldown = 30.0;
        private const double PlayerNote = 60.0;
        private const float ActiveDefault = 75f;

        private sealed class Need
        {
            public Character Who;
            public bool Treat;
            public float Infection;
            public float Order;
        }

        private sealed class Job
        {
            public Character Dispenser;
            public AIObjectiveDose Objective;
            public double Started;
        }

        /// <summary>Bot -> its fetch, and whom it is for (itself or a patient).</summary>
        private static readonly Dictionary<Character, (AIObjective Objective, Character For)> fetching = new Dictionary<Character, (AIObjective, Character)>();
        private static readonly Dictionary<Character, double> fetchRetry = new Dictionary<Character, double>();
        /// <summary>Patient -> the dispenser walking over with a dose.</summary>
        private static readonly Dictionary<Character, Job> jobs = new Dictionary<Character, Job>();
        private static readonly Dictionary<(Character Dispenser, Character Patient), double> failed = new Dictionary<(Character, Character), double>();
        private static readonly Dictionary<Character, double> playerNoted = new Dictionary<Character, double>();
        private static readonly Dictionary<Character, double> organNoted = new Dictionary<Character, double>();
        private static double nextUpdate;
        private static bool wasThreat;

        /// <summary>Husks are a danger to the crew right now.</summary>
        public static bool Threat { get; private set; }

        public static float TreatPriority(float infection) =>
            Math.Min(infection >= Serious ? Config.TopPriority + 0.6f : Config.TopPriority - 0.5f, AIObjectiveManager.LowestOrderPriority - 0.1f);

        /// <summary>Below battle stations, ammo runs and fighting boarders: prevention never pulls a bot off the line.</summary>
        public static float PreventPriority => Math.Min(Config.TopPriority - 1f, AIObjectiveManager.LowestOrderPriority - 0.1f);

        public static void Reset()
        {
            fetching.Clear();
            fetchRetry.Clear();
            jobs.Clear();
            failed.Clear();
            playerNoted.Clear();
            organNoted.Clear();
            nextUpdate = 0.0;
            wasThreat = false;
            Threat = false;
        }

        internal static bool IsAntibiotic(Item item) =>
            item != null && !item.Removed && item.Condition > 0f && Settings.Items.Any(id => item.Prefab.Identifier == id || item.HasTag(id));

        private static Item Carried(Character c) => c?.Inventory?.FindItem(IsAntibiotic, recursive: true);

        private static float ResistanceOf(Character c) => c.CharacterHealth?.GetAfflictionStrengthByIdentifier(Resistance, true) ?? 0f;

        private static float OrganDamageOf(Character c) => c.CharacterHealth?.GetAfflictionStrengthByIdentifier(OrganDamage, true) ?? 0f;

        /// <summary>Called from <see cref="Husks.Update"/> (once a second).</summary>
        internal static void Update(Submarine mainSub)
        {
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + Interval;
            Prune(now);
            if (!Settings.Enabled || Settings.Items.Length == 0)
            {
                Threat = false;
                return;
            }
            bool husks = HusksNear(mainSub);
            var needs = Needs(husks, now, out int infected);
            Threat = infected > 0 || husks;
            int stock = Stock(mainSub);
            if (Threat != wasThreat)
            {
                wasThreat = Threat;
                if (Threat)
                {
                    string prevent = Settings.Prevent == "all" ? "每人一劑預防" : Settings.Prevent == "off" ? "不做預防" : "和畫皮近身接觸的人先打預防";
                    DebugConsole.NewMessage($"[CWP 防疫] 畫皮威脅：{prevent}；感染者在拿不到 Calyxanide 時用抗生素壓住（每劑約 33 器官損傷）｜船上 {stock} 劑", Color.Orange);
                }
            }
            foreach (var need in needs.OrderByDescending(n => n.Treat).ThenByDescending(n => n.Order))
            {
                // Prevention only out of what the infected may still need.
                if (!need.Treat && stock <= infected) { break; }
                if (Serve(need, now)) { stock--; }
            }
        }

        private static void Prune(double now)
        {
            foreach (var pair in jobs.ToList())
            {
                var job = pair.Value;
                var manager = (job.Dispenser.AIController as HumanAIController)?.ObjectiveManager;
                bool running = manager != null && manager.Objectives.Contains(job.Objective) && !job.Objective.Abandon && !job.Objective.Done &&
                    now - job.Started < JobLimit && !job.Dispenser.IsIncapacitated && !pair.Key.IsDead && !pair.Key.Removed;
                if (running) { continue; }
                jobs.Remove(pair.Key);
                if (!job.Objective.Done || job.Objective.Abandon) { failed[(job.Dispenser, pair.Key)] = now + FailCooldown; }
                if (manager != null && manager.Objectives.Contains(job.Objective)) { manager.Objectives.Remove(job.Objective); }
            }
            foreach (var pair in fetching.ToList())
            {
                var manager = (pair.Key.AIController as HumanAIController)?.ObjectiveManager;
                if (manager != null && manager.Objectives.Contains(pair.Value.Objective) && !pair.Key.IsDead) { continue; }
                fetching.Remove(pair.Key);
                if (Carried(pair.Key) == null) { fetchRetry[pair.Key] = now + FetchRetry; }
            }
            foreach (var key in failed.Where(p => p.Value <= now).Select(p => p.Key).ToList()) { failed.Remove(key); }
        }

        /// <summary>A living husk aboard, near the sub, or near a crewmate.</summary>
        private static bool HusksNear(Submarine mainSub)
        {
            foreach (var husk in Character.CharacterList)
            {
                if (husk.Removed || husk.IsDead || husk.IsOnPlayerTeam || !Husks.IsHusk(husk)) { continue; }
                if (WorldState.IsInside(husk, mainSub)) { return true; }
                if (Vector2.DistanceSquared(husk.WorldPosition, mainSub.WorldPosition) < ThreatRange * ThreatRange) { return true; }
                foreach (var c in Character.CharacterList)
                {
                    if (!c.IsHuman || !c.IsOnPlayerTeam || c.IsDead) { continue; }
                    if (Vector2.DistanceSquared(husk.WorldPosition, c.WorldPosition) < CrewThreatRange * CrewThreatRange) { return true; }
                }
            }
            return false;
        }

        /// <summary>Fighting a husk, or one (awake) within a few metres.</summary>
        private static bool InContact(Character c)
        {
            if (c.AIController is HumanAIController ai && ai.ObjectiveManager.Objectives.Any(o => o is AIObjectiveCombat combat && !combat.Abandon && Husks.IsHusk(combat.Enemy)))
            {
                return true;
            }
            foreach (var husk in Character.CharacterList)
            {
                if (husk.Removed || husk.IsDead || husk.IsOnPlayerTeam || !Husks.IsHusk(husk) || Husks.IsDown(husk)) { continue; }
                if (Vector2.DistanceSquared(husk.WorldPosition, c.WorldPosition) < ContactRange * ContactRange) { return true; }
            }
            return false;
        }

        private static List<Need> Needs(bool husks, double now, out int infected)
        {
            infected = 0;
            var list = new List<Need>();
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsHuman || !c.IsOnPlayerTeam || c.CharacterHealth == null) { continue; }
                float infection = Husks.Strength(c, out var prefab);
                float active = prefab?.ActiveThreshold ?? ActiveDefault;
                float resistance = ResistanceOf(c);
                if (infection >= 1f && infection < active)
                {
                    infected++;
                    // Calyxanide at hand cures it outright; the first aid rules take care of that.
                    if (Husks.CureAtHand) { continue; }
                    bool due = resistance < ResistanceLeft || (infection >= Serious && resistance < JustDosed);
                    if (due && Tolerates(c, now)) { list.Add(new Need { Who = c, Treat = true, Infection = infection, Order = infection }); }
                    continue;
                }
                if (infection >= 1f || !husks || Settings.Prevent == "off" || resistance >= ResistanceLeft) { continue; }
                bool contact = InContact(c);
                if (Settings.Prevent != "all" && !contact) { continue; }
                if (!Tolerates(c, now)) { continue; }
                float order = (contact ? 2f : 0f) + (Patches.IsPlayerPatient(c) ? 1f : 0f);
                list.Add(new Need { Who = c, Treat = false, Order = order });
            }
            return list;
        }

        /// <summary>Each dose costs about 33 organ damage: not on top of a lot already.</summary>
        private static bool Tolerates(Character c, double now)
        {
            float organ = OrganDamageOf(c);
            if (organ < Settings.MaxOrganDamage) { return true; }
            if (!organNoted.TryGetValue(c, out double noted) || now - noted > 120.0)
            {
                organNoted[c] = now;
                DebugConsole.NewMessage($"[CWP 防疫] {c.Name} 器官損傷已有 {organ:0}（上限 {Settings.MaxOrganDamage:0}），先不打抗生素（先用止痛藥處理）", Color.Orange);
            }
            return false;
        }

        /// <summary>Antibiotics our crew can get at: on board in cabinets or the floor, or carried by a bot.</summary>
        private static int Stock(Submarine mainSub)
        {
            int count = 0;
            foreach (var item in Item.ItemList)
            {
                if (!IsAntibiotic(item) || item.Illegitimate) { continue; }
                var root = item.GetRootInventoryOwner();
                if (root is Character holder) { if (holder.IsBot && holder.IsOnPlayerTeam && !holder.IsDead) { count++; } continue; }
                if (WorldState.IsCrewSub(item.Submarine ?? root?.Submarine)) { count++; }
            }
            return count;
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
            if (Patches.IsPlayerPatient(who) && !who.IsIncapacitated && Carried(who) != null)
            {
                if (!playerNoted.TryGetValue(who, out double noted) || now - noted > PlayerNote)
                {
                    playerNoted[who] = now;
                    var speaker = Dispensers(who, now).FirstOrDefault();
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
            foreach (var dispenser in Dispensers(who, now))
            {
                var dose = Carried(dispenser);
                if (dose == null || dispenser.AIController is not HumanAIController ai) { continue; }
                float priority = need.Treat ? TreatPriority(need.Infection) : PreventPriority;
                var objective = new AIObjectiveDose(dispenser, ai.ObjectiveManager, who, need.Treat, priority);
                ai.ObjectiveManager.AddObjective(objective);
                jobs[who] = new Job { Dispenser = dispenser, Objective = objective, Started = now };
                DebugConsole.NewMessage($"[CWP 防疫] {dispenser.Name} → 去幫 {who.Name} 打抗生素（{(need.Treat ? $"已感染 {need.Infection:0}%" : "近身接觸畫皮，預防")}）", Color.LightGreen);
                return true;
            }
            // Nobody carries one: one crewmate (caregivers first) fetches one for them.
            var runner = Dispensers(who, now).FirstOrDefault(d => !fetching.ContainsKey(d));
            return runner != null && Fetch(runner, who, need, now, $"抗生素（給 {who.Name}）");
        }

        /// <summary>
        /// Who can bring a dose: not already bringing one, not just failed this patient; caregivers first, then other
        /// bots; carrying one first; nearest first; on the same sub (or both outside, close).
        /// </summary>
        private static IEnumerable<Character> Dispensers(Character patient, double now) =>
            Character.CharacterList
                .Where(c => c != patient && c.IsBot && Config.IsManagedBot(c) && !c.IsIncapacitated && !c.BothHandsDisabled && SameSide(c, patient) &&
                    !jobs.Values.Any(j => j.Dispenser == c) && !(failed.TryGetValue((c, patient), out double until) && now < until))
                .OrderBy(c => WorldState.IsCaregiver(c) ? 0 : 1)
                .ThenBy(c => Carried(c) != null ? 0 : 1)
                .ThenBy(c => Vector2.DistanceSquared(c.WorldPosition, patient.WorldPosition));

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
            if (!TaskSpawner.OnOwnSub(bot) || bot.AIController is not HumanAIController ai) { return false; }
            if (!Item.ItemList.Any(i => IsAntibiotic(i) && i.GetRootInventoryOwner() is not Character && TaskSpawner.IsRestockSource(i, bot))) { return false; }
            var manager = ai.ObjectiveManager;
            float priority = need.Treat ? TreatPriority(need.Infection) : PreventPriority;
            var active = Managed.Active(manager, out var info);
            if (active != null && Managed.PriorityFor(info) >= priority) { return false; }
            Managed.Prune(manager, below: priority);
            var objective = new AIObjectiveGetItem(bot, Settings.Items, manager, equip: false, checkInventory: false)
            {
                ItemCount = 1,
                AllowStealing = false,
                SpeakIfFails = false,
                AllowToFindDivingGear = DamageControl.Flooding,
                ItemFilter = i => IsAntibiotic(i) && TaskSpawner.IsRestockSource(i, bot)
            };
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Carry, label, priority, Cond.None) { Medical = true });
            fetching[bot] = (objective, patient);
            DebugConsole.NewMessage($"[CWP 防疫] {bot.Name}：去拿{label}", Color.LightBlue);
            return true;
        }

        internal static void Inject(Character user, Character patient, Item dose, bool treat, float infection)
        {
            var limb = patient.AnimController?.GetLimb(LimbType.Torso) ?? patient.AnimController?.MainLimb;
            string name = dose.Name;
            dose.ApplyTreatment(user, patient, limb);
            string why = treat ? $"壓住寄生蟲（{infection:0}%）" : "近身接觸畫皮，預防";
            DebugConsole.NewMessage(user == patient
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

    /// <summary>Walks (or swims) to the patient and injects the antibiotics it carries; backs off if an enemy gets close.</summary>
    internal sealed class AIObjectiveDose : AIObjective
    {
        private const float HandRange = 130f;

        public override Identifier Identifier { get; set; } = "cwp antibiotics".ToIdentifier();
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool ConcurrentObjectives => true;
        public override bool KeepDivingGearOn => true;

        public readonly Character Patient;
        public bool Done { get; private set; }
        private readonly bool treat;
        private readonly float priority;
        private AIObjectiveEscortReach reach;

        public AIObjectiveDose(Character character, AIObjectiveManager objectiveManager, Character patient, bool treat, float priority)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Patient = patient;
            this.treat = treat;
            this.priority = priority;
        }

        public override float GetPriority()
        {
            if (!Done && (!HuskMeds.StillNeeds(Patient, treat) || !HuskMeds.CarriesDose(character) || RearAid.EnemyNear(Patient)))
            {
                Done = true;
                Abandon = true;
            }
            Priority = Done ? 0f : priority;
            return Priority;
        }

        public override bool CheckObjectiveState() => Done && !Abandon;

        public override void Act(float deltaTime)
        {
            if (Done) { return; }
            if (reach != null && !subObjectives.Contains(reach)) { reach = null; }
            TryAddSubObjective(ref reach,
                () => new AIObjectiveEscortReach(character, objectiveManager, Patient,
                    () => Vector2.DistanceSquared(character.WorldPosition, Patient.WorldPosition) < HandRange * HandRange && character.CanSeeTarget(Patient),
                    () =>
                    {
                        var dose = HuskMeds.DoseOf(character);
                        if (dose == null || !HuskMeds.StillNeeds(Patient, treat)) { return false; }
                        HuskMeds.Inject(character, Patient, dose, treat, Husks.Strength(Patient, out _));
                        return true;
                    }, 45f, HandRange * 0.6f),
                onCompleted: () =>
                {
                    Done = true;
                    IsCompleted = true;
                },
                onAbandon: () =>
                {
                    Done = true;
                    Abandon = true;
                });
        }

        public override void Reset()
        {
            base.Reset();
            reach = null;
        }
    }
}
