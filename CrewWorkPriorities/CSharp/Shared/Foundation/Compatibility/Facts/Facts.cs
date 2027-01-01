// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §24.2). Owner after fan-out: K1.
using Barotrauma;
using System;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What one adapter declares through (2.22.2 §24.2): the registries' declarations, counted per adapter for its load line
    /// ("事實：只對自己用 1、物品角色 23").
    /// </summary>
    internal sealed class Facts
    {
        /// <summary>The active adapter's reservation and admission checks. Only reservation ends existing work.</summary>
        private static Func<Character, bool, bool> reserved, declines;
        internal bool Assignments { get; private set; }
        internal static bool HasAssignments => reserved != null;

        internal void RegisterAssignments(Func<Character, bool> occupied, Func<Character, bool> refuses)
        {
            reserved = new AssignmentQuery(occupied, "外部派工保留查詢失敗，稍後重試").Denied;
            declines = new AssignmentQuery(refuses, "外部派工接單查詢失敗，稍後重試").Denied;
            Assignments = true;
        }

        internal static bool Reserved(Character bot) => Unavailable(bot, renewing: true);

        /// <summary>
        /// Existing work yields only to a live reservation. A new life-saving assignment still asks both
        /// questions but never waits on an answer remembered from before an outage.
        /// </summary>
        internal static bool Unavailable(Character bot, bool renewing = false, bool liveOnly = false)
        {
            if (reserved == null || bot == null || !Config.IsAuthority) { return false; }
            return reserved(bot, renewing || liveOnly) || (!renewing && declines(bot, liveOnly));
        }

        /// <summary>
        /// One query on one provider binding. A fault affects just that bot and signal. Recent refusals protect
        /// ordinary new grants briefly through an outage. Only a live reservation can take a job away from a working bot.
        /// </summary>
        private sealed class AssignmentQuery
        {
            private const double RetryAfter = 2, RememberFor = 5, ReportAfter = 30;
            private readonly Func<Character, bool> query;
            private readonly string error;
            private double reportAt;
            private readonly ConditionalWeakTable<Character, Answer> answers = new ConditionalWeakTable<Character, Answer>();

            /// <summary>Game seconds, local to the actual character. Entity IDs can be recycled.</summary>
            private sealed class Answer
            {
                public double RetryAt, DeniedUntil;
            }

            public AssignmentQuery(Func<Character, bool> query, string error)
            {
                this.query = query;
                this.error = error;
            }

            public bool Denied(Character bot, bool liveOnly)
            {
                var answer = answers.GetValue(bot, static _ => new Answer());
                double now = GameClock.Now;
                if (now >= answer.RetryAt)
                {
                    try
                    {
                        bool denied = query(bot);
                        answer.DeniedUntil = denied ? now + RememberFor : 0;
                        return denied;
                    }
                    catch (Exception e)
                    {
                        answer.RetryAt = now + RetryAfter;
                        if (now >= reportAt)
                        {
                            reportAt = now + ReportAfter;
                            ModLog.Error(error, e);
                        }
                    }
                }
                return !liveOnly && now < answer.DeniedUntil;
            }
        }

        /// <summary>Treatment corrections declared.</summary>
        public int Treatments;
        /// <summary>Item roles declared.</summary>
        public int Roles;
        /// <summary>Hazard emitters declared.</summary>
        public int Emitters;
        /// <summary>Affliction aliases declared.</summary>
        public int Aliases;
        /// <summary>Kinds of home facts declared (the device catalog, the vents, the station's needs).</summary>
        public int Home;

        /// <summary>A bot uses the item only on itself.</summary>
        public void SelfOnly(Identifier item) { TreatmentFacts.DeclareSelfOnly(item); Treatments++; }

        /// <summary>A bot never uses the item for the affliction.</summary>
        public void NotFor(Identifier item, Identifier affliction) { TreatmentFacts.DeclareNotFor(item, affliction); Treatments++; }

        /// <summary>Bots don't use the item.</summary>
        public void Avoid(Identifier item) { TreatmentFacts.DeclareAvoid(item); Treatments++; }

        /// <summary>The item's roles.</summary>
        public void Role(Identifier item, ItemRole role) { ItemRoles.Declare(item, role); Roles++; }

        /// <summary>The identifier hurts whoever is near.</summary>
        public void Emitter(Identifier id, string hazard) { HazardEmitters.Declare(id, hazard); Emitters++; }

        /// <summary>The affliction's concept.</summary>
        public void Alias(Identifier affliction, Identifier concept) { AfflictionAliases.Declare(affliction, concept); Aliases++; }

        /// <summary>Forgets every registry's declarations (before the adapters declare again).</summary>
        internal static void ClearAll()
        {
            reserved = declines = null;
            TreatmentFacts.Clear();
            ItemRoles.Clear();
            HazardEmitters.Clear();
            AfflictionAliases.Clear();
            Capabilities.Clear();
            HomeFacts.Clear();
            HomeCatalog.Clear();
            HomeNeeds.Clear();
            VentFacts.Clear();
        }
    }
}
