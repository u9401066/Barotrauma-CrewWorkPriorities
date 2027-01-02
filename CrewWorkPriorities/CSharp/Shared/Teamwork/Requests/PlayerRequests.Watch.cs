// 2.22.1 P2 (player requests): <HomeRequests> (aliases), what the monitors read (I11: every request answered; I12: no bot
// picks up what the take gate refuses), and the pick-up record behind I12.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>One request as the I11 monitor and the self check see it.</summary>
    internal readonly struct RequestView
    {
        /// <summary>The request's serial this round.</summary>
        public readonly int Serial;
        /// <summary>The player's name.</summary>
        public readonly string Player;
        /// <summary>What was asked ("鋼 ×5").</summary>
        public readonly string Words;
        /// <summary>Game seconds it was asked.</summary>
        public readonly double AskedAt;
        /// <summary>Game seconds of the first answer (NaN: none).</summary>
        public readonly double RepliedAt;
        /// <summary>When the player cancelled, moved on or left (NaN while an answer is still owed).</summary>
        public readonly double WithdrawnAt;

        /// <summary>Freeze unanswered time on withdrawal. A genuinely late answer or withdrawal still counts.</summary>
        internal double ReplyDelay(double now) =>
            (!double.IsNaN(RepliedAt) ? RepliedAt : !double.IsNaN(WithdrawnAt) ? WithdrawnAt : now) - AskedAt;

        /// <summary>Done one way or the other.</summary>
        public readonly bool Closed;
        /// <summary>A bot held one of its leases.</summary>
        public readonly bool Held;
        /// <summary>A reason was said (busy, shortage, nothing there, board off).</summary>
        public readonly bool Reasoned;
        /// <summary>How many arrived.</summary>
        public readonly int Delivered;
        /// <summary>Its loads on the board now (offered or held).</summary>
        public readonly int Loads;

        /// <summary>Builds a view.</summary>
        public RequestView(int serial, string player, string words, double askedAt, double repliedAt, bool closed, bool held, bool reasoned, int delivered, int loads, double withdrawnAt)
        {
            Serial = serial;
            Player = player ?? "";
            Words = words ?? "";
            AskedAt = askedAt;
            RepliedAt = repliedAt;
            WithdrawnAt = withdrawnAt;
            Closed = closed;
            Held = held;
            Reasoned = reasoned;
            Delivered = delivered;
            Loads = loads;
        }
    }

    /// <summary>One pick-up by a managed bot that the take gate refused at that moment (I12).</summary>
    internal readonly struct RefusedPickUp
    {
        /// <summary>The bot.</summary>
        public readonly Character Bot;
        /// <summary>The item's entity id (the monitor's key).</summary>
        public readonly ushort ItemId;
        /// <summary>The item's name.</summary>
        public readonly string Item;
        /// <summary>Why the gate refused.</summary>
        public readonly PlayerFirstVerdict Verdict;
        /// <summary>What the bot was doing (its current objective, or the home job's mechanism).</summary>
        public readonly string Mechanism;

        /// <summary>Builds a record.</summary>
        public RefusedPickUp(Character bot, ushort itemId, string item, PlayerFirstVerdict verdict, string mechanism)
        {
            Bot = bot;
            ItemId = itemId;
            Item = item ?? "";
            Verdict = verdict;
            Mechanism = mechanism ?? "";
        }
    }

    /// <summary>The settings and the watch records of the player requests.</summary>
    internal static partial class PlayerRequests
    {
        /// <summary>Refused pick-ups kept until the monitor reads them.</summary>
        private const int GrabsMax = 64;

        /// <summary>&lt;HomeRequests&gt;'s aliases: extra words for an item, by identifier (&lt;Alias item="steel" words="鋼,鋼條" /&gt;).</summary>
        private static readonly Dictionary<string, List<string>> Aliases = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Pick-ups the gate refused, not yet read by I12.</summary>
        private static List<RefusedPickUp> grabs => Mine.grabs;

        /// <summary>Pick-ups the gate refused this round (read or not).</summary>
        internal static int RefusedPickUps { get => Mine.RefusedPickUps; private set => Mine.RefusedPickUps = value; }

        /// <summary>Reads &lt;HomeRequests&gt;: its &lt;Alias item words&gt; children (words split by "," "，" "、").</summary>
        private static void LoadSettings(SectionReader r)
        {
            Aliases.Clear();
            var ids = new List<Identifier>();
            foreach (var e in r.Children("Alias"))
            {
                string item = e.Attribute("item")?.Value?.Trim();
                string words = e.Attribute("words")?.Value;
                if (string.IsNullOrEmpty(item) || string.IsNullOrWhiteSpace(words))
                {
                    r.Warn("HomeRequests：<Alias> 要有 item 和 words，略過");
                    continue;
                }
                if (!Aliases.TryGetValue(item, out var list)) { Aliases[item] = list = new List<string>(); }
                list.AddRange(words.Split(new[] { ',', '，', '、' }, StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim()).Where(w => w.Length > 0));
                ids.Add(item.ToIdentifier());
            }
            r.WarnUnknownItems(ids, "Alias");
            candidates = null;
        }

        /// <summary>Every request of this round, as the monitor sees it.</summary>
        internal static IEnumerable<RequestView> Requests() =>
            book.Select(r => new RequestView(r.Serial, r.Player?.Name, r.Words, r.AskedAt, r.RepliedAt, r.Closed, r.EverHeld, r.Reasoned,
                r.Parts.Sum(p => p.Delivered), LoadsOf(r).Count(), r.WithdrawnAt));

        /// <summary>The refused pick-ups since the last call (the I12 monitor drains them).</summary>
        internal static List<RefusedPickUp> TakeRefusedPickUps()
        {
            var list = new List<RefusedPickUp>(grabs);
            grabs.Clear();
            return list;
        }

        /// <summary>
        /// Prefix of <see cref="Inventory.PutItem"/>: a managed bot taking an item into its inventory (not a move inside it,
        /// not someone handing it over) that the take gate refuses now is recorded for I12, with what the bot was doing. The
        /// gate is asked as the bot's own job would ask it: for the player of its Deliver load, for the bin's Decon job.
        /// Only a pick-up by a home job that is bound by the gate counts (the bot holds a Deliver or Restock lease and that
        /// lease's objective is the one running): vanilla's own fetches and the older features that never ask the gate
        /// (refuelling, outfitting, a suit's oxygen) are not this rule's to judge (2.22.1 review). Reads only; never changes the put.
        /// </summary>
        public static void PickPrefix(Inventory __instance, Item item, int i, Character user)
        {
            try
            {
                if (!Config.Enabled || !Config.IsAuthority || !TakeGate.On || item == null || item.Removed || __instance == null) { return; }
                var taker = __instance.Owner as Character ?? (__instance.Owner as Item)?.GetRootInventoryOwner() as Character;
                if (taker == null || (user != null && user != taker) || !Config.IsManagedBot(taker) || item.GetRootInventoryOwner() == taker) { return; }
                var lease = Leases.Of(taker);
                if (lease == null || (lease.Key.Kind != WorkKind.Deliver && lease.Key.Kind != WorkKind.Restock) || lease.Objective == null) { return; }
                var running = (taker.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective;
                if (running != lease.Objective) { return; }
                bool forBin = lease != null && lease.Key.Kind == WorkKind.Restock && lease.Key.Sub == (int)HomeTask.Decon;
                var forPlayer = DeliveringFor(taker);
                var verdict = TakeGate.Judge(item, forPlayer, forBin);
                if (verdict is PlayerFirstVerdict.Free or PlayerFirstVerdict.Hauled) { return; }
                RefusedPickUps++;
                if (grabs.Count >= GrabsMax) { grabs.RemoveAt(0); }
                grabs.Add(new RefusedPickUp(taker, item.ID, item.Name, verdict, MechanismOf(taker, lease, forPlayer)));
            }
            catch (Exception e) { ModLog.Error("PlayerRequests.PickPrefix", e); }
        }

        /// <summary>What the bot was doing at the pick-up: its delivery, its home job's owner, else its current objective.</summary>
        private static string MechanismOf(Character bot, BoardLease lease, Character forPlayer)
        {
            if (forPlayer != null) { return Audit.Mechanism.Request; }
            if (lease != null && lease.Key.Kind == WorkKind.Restock) { return HomeJobs.MechanismOf(lease.Key); }
            var current = (bot.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective;
            return current == null ? "原版" : "原版：" + Journal.Describe(current);
        }
    }
}
