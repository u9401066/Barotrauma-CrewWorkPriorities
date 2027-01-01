// 2.23.0 K3 (SPEC-2.23.0 §3): a nest's two board jobs (kind Job, ErrandSource.NestBurn and NestGuard), published once a second
// from App/BoardKinds.Logistics: one bot burns, and once somebody does an armed one covers. Not home jobs (HomeJobs): a nest
// with pests keeps the home loop busy, and only burning it ends that; the sub's own nests are burned at sea too. The station
// gate holds as for any station chore, and lets them through while the fight is the nest's pests' alone (Nests.Fight.cs).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The nests' jobs: who may take them, how a grant is carried out, and their ends.</summary>
    internal static partial class Nests
    {
        /// <summary>
        /// The jobs' points on the board and their objectives' priority: above refuelling (30), the upkeep round (28) and the
        /// home jobs (24), under a player's delivery (45), wounds, repairs and every order (SPEC §2's order of answers).
        /// </summary>
        private const float Points = 40f;
        /// <summary>After a failed try the nest is left alone this long (s), each failure in a row that much longer, up to the most.</summary>
        private const double SkipFor = 60.0, SkipMost = 600.0;
        /// <summary>One try may take this long (s): the walk, the tool, the wait for cover, the flame.</summary>
        private const double TryLimit = 240.0;
        /// <summary>The report's group of both jobs.</summary>
        private const string Group = "蟲巢";

        /// <summary>Once a second (BoardJobs.Sources): every nest somebody may work at now, and the cover for a burner under way.</summary>
        internal static void Publish(double now)
        {
            if (!BoardJobs.Wave2 || !On) { return; }
            StepFight(now);
            foreach (var nest in nests)
            {
                if (!nest.Known || nest.Stuck.Length > 0 || !nest.State.Infested) { continue; }
                if (nest.Burner == null && now < nest.SkipUntil) { continue; }
                nest.BurnJob ??= MakeBurn(nest);
                // Make the waiting guard visible. The board admits it only while the burner has a usable lease.
                if (!BoardJobs.Publish(nest.BurnJob) && nest.Burner == null) { continue; }
                nest.GuardJob ??= MakeGuard(nest);
                BoardJobs.Publish(nest.GuardJob);
            }
        }

        /// <summary>The offer of one of the two jobs (Rest points, no lives claimed; class Support: help for a crewmate and the station).</summary>
        private static WorkOffer OfferFor(Nest nest, ErrandSource source, string label, WorkNeeds needs) =>
            BoardJobs.ChoreOffer(nest.Vent.ID, (int)source, label, Tag, Points, WorkClass.Support, nest.Hull,
                needs: needs | (HomeScope.PlaceOf(nest.Hull.Submarine) == HomePlace.Station ? WorkNeeds.Far : WorkNeeds.None));

        /// <summary>The burner's job (made once per nest).</summary>
        private static BoardJob MakeBurn(Nest nest) => new BoardJob
        {
            Offer = OfferFor(nest, ErrandSource.NestBurn, $"燒蟲巢：{Storage.HullName(nest.Hull)}", WorkNeeds.BothHands),
            Appraise = (bot, offer) => AppraiseBurn(nest, bot),
            ActFor = bot => ActBurn(nest, bot),
            // Once somebody burns, until its objective ends: the nest gone, the tool still goes back to its cabinet.
            Wanted = () => nest.Burner != null || (nest.State.Infested && nest.Stuck.Length == 0),
            Closed = (bot, cause, why) => BurnClosed(nest, bot, cause, why),
            Group = Group,
        };

        /// <summary>The covering bot's job (made once per nest).</summary>
        private static BoardJob MakeGuard(Nest nest) => new BoardJob
        {
            Offer = OfferFor(nest, ErrandSource.NestGuard, $"掩護燒蟲巢：{Storage.HullName(nest.Hull)}", WorkNeeds.Armed),
            Appraise = (bot, offer) => AppraiseGuard(nest, bot),
            ActFor = bot => ActGuard(nest, bot),
            Wanted = () => nest.State.Infested && nest.Known && nest.Stuck.Length == 0 &&
                (nest.Burner != null || (WorkFeed.TryGet(nest.BurnJob.Offer.Key, out var primary) && primary.IsLive)),
            Closed = (bot, cause, why) => { if (nest.Guard == bot) { (nest.Guard, nest.Cover) = (null, null); } },
            Group = Group,
        };

        /// <summary>What keeps any bot off the nest's room (null: it may go): not able, wounded, the station's gate.</summary>
        private static string WhyNot(Nest nest, Character bot)
        {
            if (!ChoreBoard.Able(bot)) { return "不能去"; }
            if (Casualty.IsWounded(bot)) { return "受傷了"; }
            return HomeScope.WhyNotAt(bot, nest.Hull.Submarine, HomeWork.Upkeep, lifeCritical: PestsOnly(), quiet: true);
        }

        /// <summary>A burner's cell: a tool it can burn the nest with, then the walk to it and on to the vent, plus the flame's seconds.</summary>
        private static Appraisal AppraiseBurn(Nest nest, Character bot)
        {
            if (nest.Burner != null && nest.Burner != bot) { return Appraisal.Blocked("別人在燒"); }
            if (nest.Guard == bot) { return Appraisal.Blocked("在掩護"); }
            if (WhyNot(nest, bot) is string why) { return Appraisal.Blocked(why); }
            if (ToolFor(nest, bot, out string lack) is not Item tool) { return Appraisal.Blocked(lack); }
            return ChoreBoard.Trip(bot, tool.IsOwnedBy(bot) ? null : tool.CurrentHull, nest.Hull, WorkClass.Support, tool.IsOwnedBy(bot) ? 0 : tool.ID);
        }

        /// <summary>A covering bot's cell: a weapon on it, then the walk.</summary>
        private static Appraisal AppraiseGuard(Nest nest, Character bot)
        {
            if (nest.Guard != null && nest.Guard != bot) { return Appraisal.Blocked("別人在掩護"); }
            if (nest.Burner == null || nest.Burner == bot) { return Appraisal.Blocked("自己在燒"); }
            if (WhyNot(nest, bot) is string why) { return Appraisal.Blocked(why); }
            if (!IsArmed(bot)) { return Appraisal.Blocked("沒帶武器"); }
            return ChoreBoard.Trip(bot, null, nest.Hull, WorkClass.Support);
        }

        /// <summary>The bot carries a weapon (its sidearm counts).</summary>
        private static bool IsArmed(Character bot)
        {
            foreach (var item in bot.Inventory.AllItems) { if (item.Condition > 0f && Weapons.IsWeapon(item)) { return true; } }
            return false;
        }

        /// <summary>The burner's grant: its tool, its objective, and the word to the crew. Null: not now.</summary>
        private static Actuation ActBurn(Nest nest, Character bot)
        {
            if (nest.Burner != null || bot?.AIController is not HumanAIController ai || StopWhy(nest) != null) { return null; }
            if (ToolFor(nest, bot, out _) is not Item tool || (!tool.IsOwnedBy(bot) && !TakeGate.May(tool, bot, Tag))) { return null; }
            var objective = new AIObjectiveBurnNest(bot, ai.ObjectiveManager, nest, tool);
            double started = GameClock.Now;
            var act = BoardJobs.Carry(bot, objective, Info(nest, "燒蟲巢"), abort: lease => StopWhy(nest) ?? (GameClock.Now - started > TryLimit ? "太久了" : null));
            if (act == null) { return null; }
            act.AbortTimedOut = lease => GameClock.Now - started > TryLimit;
            (nest.Burner, nest.Burn, nest.By) = (bot, objective, bot);
            string room = Storage.HullName(nest.Hull);
            var flame = Burns(tool);
            Journal.Note(Tag, $"{bot.Name} 帶 {tool.Name} 去燒 {room} 的蟲巢（每秒 {DirtRules.BurnRate(flame.FireDamage, nest.State.PerDamage, DirtRules.Steady(flame.DegreeOfSuccess(bot)), nest.State.GrowSeconds):P0}，長滿的約 {Seconds(nest, flame, bot):0} 秒）", always: true);
            Speech.Say(bot, Talk.Report, Topic.Damage, Lines.Get("nest.go", "[room]的通風口長了蟲巢，我去燒掉。", ("room", room)), $"cwpnest{nest.Vent.ID}", 120f, crew: true);
            return act;
        }

        /// <summary>The covering bot's grant.</summary>
        private static Actuation ActGuard(Nest nest, Character bot)
        {
            if (nest.Guard != null || nest.Burner == null || nest.Burner == bot || bot?.AIController is not HumanAIController ai || StopWhy(nest) != null) { return null; }
            var objective = new AIObjectiveGuardNest(bot, ai.ObjectiveManager, nest);
            var act = BoardJobs.Carry(bot, objective, Info(nest, "掩護燒蟲巢"), abort: lease => StopWhy(nest) ?? (nest.Burner == null ? "燒的人停了" : null));
            if (act == null) { return null; }
            (nest.Guard, nest.Cover) = (bot, objective);
            Journal.Note(Tag, $"{bot.Name} 去掩護 {nest.Burner.Name}（{Storage.HullName(nest.Hull)}）");
            return act;
        }

        /// <summary>The trip's record: ranked at <see cref="Points"/>, deferred by damage control as any stock trip.</summary>
        private static TripInfo Info(Nest nest, string word) => new TripInfo(GearKind.Stock, Storage.HullName(nest.Hull), Points, Cond.None) { Word = word };

        /// <summary>The burner's run ended: done, called away (offered again at once), or failed (left alone for a minute, said).</summary>
        private static void BurnClosed(Nest nest, Character bot, EndCause cause, string why)
        {
            if (nest.Burner != bot) { return; }
            nest.Flame += nest.Burn?.Flame ?? 0f;
            string reason = nest.Burn?.Failure ?? why;
            (nest.Burner, nest.Burn) = (null, null);
            if (cause == EndCause.Done || (VentFacts.Read(nest.Vent) is VentState state && !state.Infested)) { return; }
            if (BoardJobs.Interrupted(cause))
            {
                Journal.Note(Tag, $"{bot?.Name ?? "?"} 先不燒 {Storage.HullName(nest.Hull)} 的蟲巢：{reason}");
                return;
            }
            failed++;
            nest.LastFailure = reason;
            double skip = System.Math.Min(SkipMost, SkipFor * ++nest.Tries);
            nest.SkipUntil = GameClock.Now + skip;
            Journal.Note(Tag, $"{bot?.Name ?? "?"} 沒燒掉 {Storage.HullName(nest.Hull)} 的蟲巢：{reason}，{skip:0} 秒後再試", always: true);
        }

        /// <summary>The covering bot stands ready: in the vent's room or within a few metres of the burner.</summary>
        internal static bool Covered(Nest nest, Character burner)
        {
            var guard = nest.Guard;
            return guard != null && !guard.Removed && !guard.IsIncapacitated &&
                (guard.CurrentHull == nest.Hull || Microsoft.Xna.Framework.Vector2.DistanceSquared(guard.WorldPosition, burner.WorldPosition) < CoverRange * CoverRange);
        }

        /// <summary>A covering bot this close to the burner covers it from next door too (display units).</summary>
        private const float CoverRange = 600f;

        /// <summary>A living pest is in the room.</summary>
        internal static bool PestsIn(Hull hull)
        {
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsDead && !c.Removed && c.CurrentHull == hull && HomeFacts.IsPest(c)) { return true; }
            }
            return false;
        }
    }
}
