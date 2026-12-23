using Barotrauma;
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
    internal static partial class HuskMeds
    {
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
            double now = GameClock.Now;
            if (!Cadence.DueNow(ref nextUpdate, now, Interval)) { return; }
            Prune(now);
            if (!Settings.Enabled || Settings.Items.Length == 0)
            {
                Threat = false;
                return;
            }
            bool husks = HusksNear(mainSub);
            var needs = Needs(husks, now, out int infected);
            Threat = infected > 0 || husks;
            // Counted only when something below asks (2.26.0).
            int stock = Threat != wasThreat || needs.Count > 0 ? Stock() : 0;
            if (Threat != wasThreat)
            {
                wasThreat = Threat;
                if (Threat)
                {
                    string prevent = Settings.Prevent == "all" ? "每人一劑預防" : Settings.Prevent == "off" ? "不做預防" : "和畫皮近身接觸的人先打預防";
                    Log.Line($"[CWP 防疫] 畫皮威脅：{prevent}；感染者在拿不到 Calyxanide 時用抗生素壓住（每劑約 33 器官損傷）｜船上 {stock} 劑", Color.Orange);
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
                if (husk.Removed || husk.IsDead || husk.OnOurTeam() || !Husks.IsHusk(husk)) { continue; }
                if (HomeScope.IsAtHome(husk)) { return true; }
                if (Vector2.DistanceSquared(husk.WorldPosition, mainSub.WorldPosition) < ThreatRange * ThreatRange) { return true; }
                foreach (var c in Character.CharacterList)
                {
                    if (!c.IsHuman || !c.OnOurTeam() || c.IsDead) { continue; }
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
                if (husk.Removed || husk.IsDead || husk.OnOurTeam() || !Husks.IsHusk(husk) || Husks.IsDown(husk)) { continue; }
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
                if (c.Removed || c.IsDead || !c.IsHuman || !c.OnOurTeam() || c.CharacterHealth == null) { continue; }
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
                float order = (contact ? 2f : 0f) + (Patients.IsPlayerPatient(c) ? 1f : 0f);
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
                Log.Line($"[CWP 防疫] {c.Name} 器官損傷已有 {organ:0}（上限 {Settings.MaxOrganDamage:0}），先不打抗生素（先用止痛藥處理）", Color.Orange);
            }
            return false;
        }
    }
}
