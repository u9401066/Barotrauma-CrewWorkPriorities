// 2.25.2: everyone's share, for "!status": who is at the helm, the guns, the patients, the repairs, outside, at the chores, and who has
// a free hand; the players in the same lists as the bots. Read from what the crew already keeps (PlayerWatch, the gunnery's
// seats, the leases, the current objective); nothing is decided here.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>Who does what, the players included (2.25.2).</summary>
    internal static partial class Partners
    {
        /// <summary>The shares in the order they are listed.</summary>
        private enum Share { Helm, Guns, Patients, Repairs, Outside, Ordered, Chores, Free, Down }

        /// <summary>The list, one share a line ("" with share off, or nobody there).</summary>
        internal static string Shares()
        {
            if (!Settings.Share) { return ""; }
            var lists = new SortedDictionary<Share, List<string>>();
            foreach (var c in Character.CharacterList.Where(c => c.IsHuman && !c.IsDead && !c.Removed && Sides.IsCrew(c) && (Config.IsManagedBot(c) || Players.Present(c))).OrderBy(c => c.IsBot))
            {
                var share = c.IsIncapacitated ? Share.Down : c.IsBot ? ShareOf(c) : ShareOf(PlayerWatch.Doing(c));
                string name = c.IsBot ? c.DisplayName : Lines.Get("share.player", "[name]（玩家）", ("name", c.DisplayName));
                if (!lists.TryGetValue(share, out var list)) { lists[share] = list = new List<string>(); }
                list.Add(name);
            }
            if (lists.Count == 0) { return ""; }
            var sb = new StringBuilder(Lines.Get("share.head", "誰在做什麼："));
            foreach (var pair in lists)
            {
                string names = pair.Value[0];
                for (int i = 1; i < pair.Value.Count; i++) { names = Lines.Get("list.join", "[a]、[b]", ("a", names), ("b", pair.Value[i])); }
                sb.Append('\n').Append(Lines.Get("share.line", "[what]：[who]", ("what", Words(pair.Key)), ("who", names)));
            }
            return sb.ToString();
        }

        /// <summary>A player's share by what he is seen doing.</summary>
        private static Share ShareOf(PlayerDoing doing) => doing switch
        {
            PlayerDoing.Helm => Share.Helm,
            PlayerDoing.Turret => Share.Guns,
            PlayerDoing.Patient => Share.Patients,
            PlayerDoing.Reactor or PlayerDoing.Welding or PlayerDoing.Repairing => Share.Repairs,
            PlayerDoing.Outside => Share.Outside,
            PlayerDoing.Fabricator => Share.Chores,
            _ => Share.Free,
        };

        /// <summary>A bot's share by its seat, its lease, else its current objective.</summary>
        private static Share ShareOf(Character bot)
        {
            var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
            if (bot == HelmWatch.Helmsman) { return Share.Helm; }
            if (Escort.IsOut(bot) || OutsideRescue.IsRescuer(bot) || (bot.CurrentHull ?? bot.AnimController?.CurrentHull) == null) { return Share.Outside; }
            if (Gunnery.IsGunner(bot)) { return Share.Guns; }
            if (Escort.HasActiveOrders(manager)) { return Share.Ordered; }
            if (Surgery.Operates(bot)) { return Share.Patients; }
            if (Leases.Of(bot) is BoardLease lease)
            {
                switch (lease.Kind)
                {
                    case WorkKind.Treat or WorkKind.Carry or WorkKind.Help or WorkKind.SeekCare or WorkKind.SelfCare: return Share.Patients;
                    case WorkKind.DamageDuty or WorkKind.FireTeam or WorkKind.DoorJob or WorkKind.Fuel: return Share.Repairs;
                    case WorkKind.Boarding or WorkKind.Extract: return Share.Outside;
                    case WorkKind.Standby or WorkKind.Keep: return Share.Free;
                    default: return Share.Chores;
                }
            }
            return manager?.CurrentObjective switch
            {
                null or AIObjectiveIdle => Share.Free,
                AIObjectiveRescueAll => Share.Patients,
                AIObjectiveFixLeaks or AIObjectiveRepairItems or AIObjectiveExtinguishFires => Share.Repairs,
                _ => Share.Chores,
            };
        }

        private static string Words(Share share) => share switch
        {
            Share.Helm => Lines.Get("share.helm", "駕駛"),
            Share.Guns => Lines.Get("share.guns", "砲位"),
            Share.Patients => Lines.Get("share.patients", "照顧傷患"),
            Share.Repairs => Lines.Get("share.repairs", "搶修和反應爐"),
            Share.Outside => Lines.Get("share.outside", "船外"),
            Share.Ordered => Lines.Get("share.ordered", "照玩家的命令"),
            Share.Chores => Lines.Get("share.chores", "雜務"),
            Share.Free => Lines.Get("share.free", "有空"),
            _ => Lines.Get("share.down", "倒下"),
        };
    }
}
