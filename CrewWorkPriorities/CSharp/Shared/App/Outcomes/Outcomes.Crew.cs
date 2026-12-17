// 2.21.1 (Q1): the crew as the monitors read it once a second, the deliberately simple "idle" test (orders apart), what a bot's
// current work aims at, a crew member in words for loss lines, and which mechanism a lease belongs to.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The crew read once a second for the monitors, and the words the loss and casualty lines use.</summary>
    internal static partial class Outcomes
    {
        /// <summary>A crew member's last state while alive (a dead bot's objective list may already be gone).</summary>
        private sealed class Snapshot
        {
            /// <summary>The room's name.</summary>
            public string Room = "";
            /// <summary>What it was doing.</summary>
            public string Doing = "";
            /// <summary>Its leases in words.</summary>
            public string Leases = "";
            /// <summary>Its orders in words.</summary>
            public string Orders = "";
        }

        /// <summary>Humans of the crew (managed bots and players), alive or just dead, this second.</summary>
        private static readonly List<Character> crew = new List<Character>();
        /// <summary>Managed bots alive this second.</summary>
        private static readonly List<Character> bots = new List<Character>();
        /// <summary>The idle bots this second (<see cref="IsIdle"/>): the ones the clock watch's nearest-idle walk may name.</summary>
        private static readonly List<Character> idle = new List<Character>();
        /// <summary>Bots idle under a player's order this second (a standing order with nothing to do): shown apart, never "free".</summary>
        private static readonly List<Character> idleOrdered = new List<Character>();
        /// <summary>Players of the crew this second.</summary>
        private static readonly List<Character> players = new List<Character>();
        /// <summary>What each aboard bot's current work aims at (a breach, an item, a patient, a room) this second.</summary>
        private static readonly Dictionary<Entity, Character> aims = new Dictionary<Entity, Character>();
        /// <summary>Each crew member's last state while alive.</summary>
        private static readonly Dictionary<Character, Snapshot> snapshots = new Dictionary<Character, Snapshot>();
        /// <summary>
        /// The monitors' inputs before any filter (the miswiring flag "看了 0 件（輸入 N 件）"): AI-driven humans alive on the
        /// main sub itself, players alive, and humans alive on the main sub, whatever their team or management.
        /// </summary>
        private static int rawBots, rawPlayers, rawHumans;

        /// <summary>Reads the crew: the lists above, the aims and the snapshots.</summary>
        private static void ReadCrew(double now)
        {
            crew.Clear();
            bots.Clear();
            idle.Clear();
            idleOrdered.Clear();
            players.Clear();
            aims.Clear();
            rawBots = rawPlayers = rawHumans = 0;
            var main = Submarine.MainSub;
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed || !c.IsHuman) { continue; }
                if (!c.IsDead)
                {
                    if (PlayerWatch.IsHuman(c)) { rawPlayers++; }
                    if (c.Submarine != null && c.Submarine == main)
                    {
                        rawHumans++;
                        if (c.IsBot && c.AIController is HumanAIController) { rawBots++; }
                    }
                }
                if (!c.OnOurTeam()) { continue; }
                crew.Add(c);
                if (c.IsDead) { continue; }
                if (PlayerWatch.IsHuman(c)) { players.Add(c); }
                if (!Config.IsManagedBot(c)) { continue; }
                bots.Add(c);
                if (IsIdle(c)) { (Roster.Ordered(Manager(c)) ? idleOrdered : idle).Add(c); }
                if (Aboard(c) && Executor.AimOf(Manager(c)?.CurrentObjective) is Entity aim && !aims.ContainsKey(aim)) { aims[aim] = c; }
            }
            foreach (var c in crew)
            {
                if (c.IsDead) { continue; }
                if (!snapshots.TryGetValue(c, out var s)) { snapshots[c] = s = new Snapshot(); }
                s.Room = PlayerWatch.RoomName(c.CurrentHull);
                s.Doing = DoingWords(c);
                s.Leases = LeaseWords(c);
                s.Orders = OrderWords(c);
            }
        }

        /// <summary>Forgets the crew lists and the snapshots.</summary>
        private static void ResetCrew()
        {
            crew.Clear();
            bots.Clear();
            idle.Clear();
            idleOrdered.Clear();
            players.Clear();
            aims.Clear();
            snapshots.Clear();
            rawBots = rawPlayers = rawHumans = 0;
        }

        /// <summary>The bot's objective manager (null: not a human AI).</summary>
        private static AIObjectiveManager Manager(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;

        /// <summary>On the main sub or something docked to it (not open water, not a wreck).</summary>
        private static bool Aboard(Character c)
        {
            var main = Submarine.MainSub;
            return c?.Submarine != null && main != null && (c.Submarine == main || c.Submarine.IsConnectedTo(main));
        }

        /// <summary>
        /// Idle, deliberately simple and without the roster's other claims: a conscious managed bot aboard whose current
        /// objective is none or vanilla's idle. A standing loop order with nothing to do (priority 0) leaves vanilla's idle
        /// current; such a bot is idle but not free (the roster, the dispatch and the fire team never take an ordered bot),
        /// so ReadCrew lists it apart (<see cref="idleOrdered"/>) and the clock watch never names it as the nearest idle bot.
        /// </summary>
        private static bool IsIdle(Character c)
        {
            if (!Config.IsManagedBot(c) || c.IsIncapacitated || c.IsUnconscious || !Aboard(c)) { return false; }
            var m = Manager(c);
            if (m == null) { return false; }
            return m.CurrentObjective == null || m.CurrentObjective is AIObjectiveIdle;
        }

        /// <summary>
        /// The idle bots' names ("Bot1、Bot2"; "沒有"), at most four, then the ones idle under a player's order apart
        /// ("Bot3（有命令）"): idle but not free for any mechanism.
        /// </summary>
        private static string IdleWords()
        {
            string free = idle.Count == 0 ? "沒有" : string.Join("、", idle.Take(4).Select(c => c.Name)) + (idle.Count > 4 ? $" 等 {idle.Count} 人" : "");
            if (idleOrdered.Count == 0) { return free; }
            return free + "；" + string.Join("、", idleOrdered.Take(3).Select(c => $"{c.Name}（有命令）")) + (idleOrdered.Count > 3 ? $" 等 {idleOrdered.Count} 人" : "");
        }

        /// <summary>What a crew member is doing, in the journal's words ("修理配電箱", "閒著"; a player: what PlayerWatch sees).</summary>
        private static string DoingWords(Character c)
        {
            if (PlayerWatch.IsHuman(c)) { return $"玩家：{Journal.PlayerWords(PlayerWatch.Doing(c))}"; }
            var m = Manager(c);
            return m == null ? "沒有 AI" : Leases.Doing(m);
        }

        /// <summary>The live leases in words ("砲位（下右）、燃料留守（暫停）"; "沒有").</summary>
        private static string LeaseWords(Character c)
        {
            var list = Leases.All(c).ToList();
            if (list.Count == 0) { return "沒有"; }
            return string.Join("、", list.Select(l => l.State == LeaseState.Parked ? $"{l.Label}（暫停）" : l.Label));
        }

        /// <summary>The bot's orders in words ("fixleaks、operatereactor"; "沒有").</summary>
        private static string OrderWords(Character c)
        {
            var m = Manager(c);
            if (m == null || m.CurrentOrders.Count == 0) { return "沒有"; }
            return string.Join("、", m.CurrentOrders.Where(o => o != null).Select(o => o.Identifier.Value));
        }

        /// <summary>Why the character died or is down: vanilla's cause of death, else its strongest affliction now.</summary>
        private static string CauseWords(Character c)
        {
            if (c.IsDead && c.CauseOfDeath is CauseOfDeath cause)
            {
                return cause.Affliction != null ? $"{cause.Affliction.Name.Value}（{cause.Type}）" : cause.Type.ToString();
            }
            var (type, affliction) = c.CharacterHealth.GetCauseOfDeath();
            return affliction?.Prefab != null ? $"{affliction.Prefab.Name.Value}（{type}）" : type.ToString();
        }

        /// <summary>
        /// A crew member in words for a loss or casualty line (Audit.Describe): "在 機艙｜原因 溺水｜潛水衣 沒有｜在做 修理配電箱｜
        /// 租約 沒有｜命令 沒有"; a dead one's objective, leases and orders are its last second alive's.
        /// </summary>
        internal static string Describe(Character c)
        {
            if (c == null) { return ""; }
            snapshots.TryGetValue(c, out var last);
            bool dead = c.IsDead && last != null;
            string room = dead ? last.Room : PlayerWatch.RoomName(c.CurrentHull);
            string suit = HumanAIController.HasDivingSuit(c, 0f, requireOxygenTank: false, requireSuitablePressureProtection: false) ? "有" : "沒有";
            string doing = dead ? $"{last.Doing}（生前最後一秒）" : DoingWords(c);
            string leases = dead ? last.Leases : LeaseWords(c);
            string orders = dead ? last.Orders : OrderWords(c);
            return $"在 {room}｜原因 {CauseWords(c)}｜潛水衣 {suit}｜在做 {doing}｜租約 {leases}｜命令 {orders}";
        }

        /// <summary>The mechanism a lease belongs to (its kind's owner; the board's kinds: the clearing).</summary>
        private static string MechanismOf(BoardLease lease) => lease == null ? Audit.Mechanism.Vanilla : lease.Kind switch
        {
            WorkKind.Treat or WorkKind.Help or WorkKind.Carry => Audit.Mechanism.Treat,
            WorkKind.Fuel => Audit.Mechanism.Warden,
            WorkKind.FireTeam => Audit.Mechanism.FireTeam,
            WorkKind.DamageDuty => Audit.Mechanism.Dispatch,
            WorkKind.DoorJob => Audit.Mechanism.DoorJob,
            WorkKind.Errand => Audit.Mechanism.Errand,
            WorkKind.Keep => Audit.Mechanism.HomePort,
            WorkKind.Deliver => Audit.Mechanism.Request,
            WorkKind.Restock => HomeJobs.MechanismOf(lease.Key),
            WorkKind.Cover or WorkKind.Relief => Audit.Mechanism.Mind,
            _ => lease.Drafted ? Audit.Mechanism.Mind : Audit.Mechanism.Clearing,
        };

        /// <summary>
        /// What explains a bot's current choice: the lease bound to its current objective, else its live exclusive lease,
        /// else vanilla's own AI (<see cref="Audit.Mechanism.Vanilla"/>).
        /// </summary>
        private static string MechanismOf(Character bot)
        {
            var current = Manager(bot)?.CurrentObjective;
            BoardLease exclusive = null;
            foreach (var l in Leases.All(bot))
            {
                if (current != null && l.Objective == current) { return MechanismOf(l); }
                if (l.Hold == LeaseHold.Exclusive && l.State != LeaseState.Parked) { exclusive ??= l; }
            }
            return exclusive != null ? MechanismOf(exclusive) : Audit.Mechanism.Vanilla;
        }

        /// <summary>A publisher's source in the audit's words ("Dispatch" → 損管派工); unknown: the source itself, or the kind's owner.</summary>
        private static string SourceWords(in WorkOffer offer) => offer.Source switch
        {
            "Dispatch" => Audit.Mechanism.Dispatch,
            "FireFighting" => Audit.Mechanism.FireTeam,
            "DoorControl" => Audit.Mechanism.DoorJob,
            "燃料管理" => Audit.Mechanism.Warden,
            "" => WorkKinds.Label(offer.Key.Kind),
            _ => offer.Source,
        };
    }
}
