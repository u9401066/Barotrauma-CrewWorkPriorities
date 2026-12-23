// 2.26.0: what the gunners, the runner and the keeper do with the answer: who put a round into a gun, what is brought when a boss or a boat
// shows up, what goes back to the shelf when it is over, and the lines about it.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Precious rounds in the guns: a player's own, the ones to bring, the ones to put back.</summary>
    internal static partial class PreciousRounds
    {
        /// <summary>
        /// Something went into a container (Ownership's observer of Inventory.PutItem): a precious round a player puts into a loader is his
        /// from then on, one a bot puts there the crew's. A kept one from a bot's hands is a mistake the self-check names.
        /// </summary>
        internal static void Put(ItemInventory inside, Item round, Character by)
        {
            var loader = inside.Container;
            if (by == null || loader?.Item == null || !On || !FeedsTurret(loader.Item) || !IsPrecious(loader, round.Prefab)) { return; }
            if (by.IsPlayer != round.HasTag(OwnTag))
            {
                if (by.IsPlayer) { round.AddTag(OwnTag); }
                else { round.RemoveTag(OwnTag); }
            }
            if (by.IsPlayer || !Config.IsManagedBot(by) || GameClock.Now - worthAt < OnTheWay || !Kept(loader, round)) { return; }
            // The gun ran dry in a fight: the nearest round was right. Plain ones only behind a door this bot can't open: it had nothing else.
            if ((TurretAmmo.Fighting && LeftIn(loader, besides: round).Dry) || !StockOf(loader).Plain.Exists(i => !i.Removed && i.HasAccess(by))) { return; }
            Wasted++;
            WastedLast = $"{by.Name}：{round.Name} → {loader.Item.Name}";
            Log.Key(LogArea.Combat, $"[CWP] 彈藥：{by.Name} 把好彈 {round.Name} 裝進了 {loader.Item.Name}（外面沒有值得的目標，船上還有普通彈）");
        }

        /// <summary>
        /// Every 2 s from <see cref="TurretAmmo.Update"/>: when the targets become worth the good rounds and when that is over, and once a
        /// round what is kept for them.
        /// </summary>
        internal static void Watch(List<Gunnery.Gun> guns, double now)
        {
            if (!On || guns.Count == 0) { return; }
            bool worth = Worth;
            if (worth) { worthAt = now; }
            if (told && worth == wasWorth) { return; }
            if (!told) { Log.Key(LogArea.Combat, $"[CWP] 彈藥：好彈留給 BOSS 和敵船，平常先裝普通彈；{Listed(guns)}"); }
            if (worth) { Log.Key(LogArea.Combat, $"[CWP] 彈藥：{(Gunnery.Boss is Character boss ? boss.DisplayName : "敵船")} 值得用好彈，砲塔接下來先裝：{Listed(guns)}"); }
            else if (told) { Log.Key(LogArea.Combat, $"[CWP] 彈藥：沒有值得用好彈的目標了，接下來先裝普通彈；{Listed(guns)}"); }
            told = true;
            wasWorth = worth;
        }

        /// <summary>The precious rounds per kind of loader: spares, and how many are in the guns.</summary>
        private static string Listed(List<Gunnery.Gun> guns)
        {
            var parts = new List<string>();
            foreach (var kind in guns.SelectMany(g => TurretAmmo.Loaders(g.Item).Select(l => (Gun: g.Item.Name, Loader: l))).GroupBy(x => x.Loader.Item.Prefab))
            {
                var loader = kind.First().Loader;
                var loaded = kind.Select(x => x.Loader).Distinct().SelectMany(l => l.Inventory.AllItems).Where(i => i.Condition > 0f && IsPrecious(loader, i.Prefab)).ToList();
                var names = StockOf(loader).Good.Concat(loaded).GroupBy(i => i.Prefab).Select(g => $"{g.Key.Name.Value} ×{g.Count()}").ToList();
                if (names.Count > 0) { parts.Add($"{kind.First().Gun} {string.Join("、", names)}{(loaded.Count > 0 ? $"（{loaded.Count} 在砲裡）" : "")}"); }
            }
            return parts.Count == 0 ? "船上現在沒有好彈" : string.Join("；", parts);
        }

        /// <summary>The runner's: something is worth it, and a round better than the plain ones lies aboard for this loader's free or spent slot.</summary>
        internal static bool Calls(ItemContainer loader)
        {
            if (loader == null || !On || !Worth) { return false; }
            foreach (var item in StockOf(loader).Good)
            {
                if (!item.Removed && Judge(loader, item.Prefab).Better) { return true; }
            }
            return false;
        }

        /// <summary>
        /// The runner's: only precious spares are left while the gun still has plain rounds: those are shot first, nobody runs yet. Below
        /// half a load somebody does, one shell a trip: a gun with one last shell was fed too late (killing comes before saving); for what
        /// its author holds back (a nuclear shell) only at that last one.
        /// </summary>
        internal static bool Waits(ItemContainer loader)
        {
            if (loader == null || !On || Worth) { return false; }
            var gun = LeftIn(loader);
            if (!gun.Plain || gun.Dry) { return false; }
            var stock = StockOf(loader);
            return stock.Plain.Count == 0 && stock.Good.Count > 0 && !(gun.Low && stock.Good.Exists(i => !i.Removed && !Judge(loader, i.Prefab).HeldBack));
        }

        /// <summary>The runner says that he brings the good rounds, once a fight (false: he doesn't, or it was said).</summary>
        internal static bool Say(Character runner, ItemContainer loader, string gun) =>
            Calls(loader) && Speech.Say(runner, Talk.Report, Topic.Ammo, Lines.Get("combat.ammo.good", "這個值得！我把好彈送去[gun]！", ("gun", gun)), "cwpgoodrounds", 300f, fresh: true);

        /// <summary>
        /// The keeper's, in calm: a precious round in this loader that goes back to its shelf (null: none). Not a player's own, and none
        /// its author holds back: vanilla's bots take a nuclear shell last of all, so it was meant.
        /// </summary>
        internal static Item Stray(ItemContainer loader)
        {
            if (!On || !Settings.PutBack || GameClock.Now - worthAt < PutBackAfter) { return null; }
            foreach (var item in loader.Inventory.AllItems)
            {
                if (item.Condition > 0f && item.Prefab.BotPriority > PreciousRule.HeldBack && !item.HasTag(OwnTag) && Kept(loader, item)) { return item; }
            }
            return null;
        }
    }
}
