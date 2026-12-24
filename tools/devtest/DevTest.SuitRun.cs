using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The suit run on a test server (live run 128: three bots died of pressure going for diving suits).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// suitrun [near] [trap] [stay] [order] [off]: a managed bot without a suit in a dry room; every other suit aboard locked
        /// away with its cabinet (vanilla's search only looks at the cabinet: review, the lockers' suits still counted) and
        /// every other managed bot given one (nobody else races). Suit A (full tank) in the room next to it, suit B
        /// in a dry room 8-30 m away that isn't reached through that one. Default: the room next door is 85 % full and
        /// breached three times, so it crushes the bot within seconds of filling: it has to get a suit (B, or A only while
        /// that is still in time) without standing still in front of a wet room (vanilla's unsafe-room rule), changing its
        /// mind more than once or spending any time in a crushing room. near: nothing next door is breached (a far room is,
        /// so the crew suits up): it takes A, no change. trap: its own room is 80 % full too (the unsafe-room rule would stop
        /// it at once). stay: no suit B: unless A is in time it waits in a room that stays survivable, alive, and takes A
        /// once the room next door is sealed and drained at 40 s. order: the bot has a player's order to fix leaks (the
        /// leaks next door: its go-to fetches the suit; review: the suit run made such a bot's searches give up again and
        /// again), same rule. off: the suit run off, for comparison. Every quarter second
        /// for 60 s. cwp:fixall puts the sub right again.
        /// </summary>
        private static void SuitRunScenario(string[] parts)
        {
            bool near = parts.Contains("near"), trap = parts.Contains("trap"), stay = parts.Contains("stay"), off = parts.Contains("off"), order = parts.Contains("order");
            var bots = ManagedBots().Where(c => !c.IsDead && !c.IsIncapacitated).ToList();
            var bot = bots.FirstOrDefault(c => !HumanAIController.HasDivingSuit(c, 0f, requireOxygenTank: false) && DamageControl.MeantDry(c.CurrentHull) &&
                c.CurrentHull.WaterPercentage < 5f && c.CurrentHull.FireSources.Count == 0);
            if (bot == null || !Prefab("divingsuit", out var suitPrefab) || !Prefab("oxygentank", out var tank))
            {
                Log("suitrun：要一個沒穿潛水衣、在乾的房間裡的 bot", Color.Orange);
                return;
            }
            LockSub(parts);
            var here = bot.CurrentHull;
            float minGap = FireSafety.MinGap(bot);
            // The rooms a body reaches from here without going through `without`.
            HashSet<Hull> Reach(Hull from, Hull without)
            {
                var seen = new HashSet<Hull> { from };
                var queue = new Queue<Hull>(seen);
                while (queue.Count > 0)
                {
                    foreach (var gap in queue.Dequeue().ConnectedGaps.Where(g => FireSafety.Passes(g, minGap)))
                    {
                        foreach (var h in gap.linkedTo.OfType<Hull>()) { if (h != without && seen.Add(h)) { queue.Enqueue(h); } }
                    }
                }
                return seen;
            }
            bool Dry(Hull h) => h != null && h.Submarine == here.Submarine && DamageControl.MeantDry(h) && h.WaterPercentage < 10f && h.FireSources.Count == 0 && !Escort.IsExit(h);
            var next = here.ConnectedGaps.Where(g => FireSafety.Passes(g, minGap)).SelectMany(g => g.linkedTo.OfType<Hull>()).Where(h => h != here && Dry(h)).Distinct().ToList();
            var made = new List<Barotrauma.Gap>();
            Hull r1 = null;
            foreach (var h in next.OrderBy(h => Vector2.Distance(h.WorldPosition, bot.WorldPosition)))
            {
                if (!near) { made.AddRange(Breach(h, 3, 0.9f)); }
                if (near || made.Count > 0) { r1 = h; break; }
            }
            var byWay = r1 == null ? new HashSet<Hull>() : Reach(here, r1);
            var r2 = Hull.HullList.Where(h => Dry(h) && h != here && h != r1 && byWay.Contains(h) && Vector2.Distance(h.WorldPosition, bot.WorldPosition) is float d && d >= 800f && d <= 3000f)
                .OrderBy(h => Vector2.Distance(h.WorldPosition, bot.WorldPosition)).FirstOrDefault();
            if (r1 == null || (r2 == null && !stay))
            {
                Log($"suitrun：{Storage.HullName(here)} 旁邊要有能打破外牆的乾房間，另一間 8–30 公尺外、不經過它也到得了的乾房間（{(r1 == null ? "沒有前者" : "沒有後者")}）", Color.Orange);
                return;
            }
            if (!near) { r1.WaterVolume = r1.Volume * 0.85f; }
            else
            {
                var far = Hull.HullList.Where(h => Dry(h) && h != here && h != r1 && h != r2 && Vector2.Distance(h.WorldPosition, bot.WorldPosition) > 1500f).OrderByDescending(h => Vector2.Distance(h.WorldPosition, bot.WorldPosition)).FirstOrDefault();
                if (far != null)
                {
                    made.AddRange(Breach(far, 2, 0.9f));
                    far.WaterVolume = far.Volume * 0.6f;
                }
            }
            if (trap) { here.WaterVolume = here.Volume * 0.8f; }
            // Nobody else races for A or B: every other suit aboard is locked away with its cabinet, every other bot wears one.
            Unlock();
            var others = Item.ItemList.Where(i => !i.Removed && i.HasTag(Tags.HeavyDivingGear) && i.GetRootInventoryOwner() is not Character && WorldState.IsCrewSub((i.RootContainer ?? i).Submarine)).ToList();
            foreach (var i in others)
            {
                Lock(i);
                if (i.GetRootInventoryOwner() is Item box && box != i) { Lock(box); }
            }
            var spawner = Entity.Spawner;
            foreach (var c in bots.Where(c => c != bot && !HumanAIController.HasDivingSuit(c, 0f, requireOxygenTank: false)))
            {
                spawner.AddItemToSpawnQueue(suitPrefab, c.Inventory, onSpawned: s =>
                {
                    if (s.OwnInventory.IsEmpty()) { spawner.AddItemToSpawnQueue(tank, s.OwnInventory); }
                    if (!c.HasEquippedItem(s)) { c.Inventory.TryPutItem(s, c, new List<InvSlotType> { InvSlotType.OuterClothes }); }
                }, slot: InvSlotType.OuterClothes);
            }
            Item suitA = null, suitB = null;
            void Put(Hull room, string label, Action<Item> got) => spawner.AddItemToSpawnQueue(suitPrefab,
                new Vector2(MathHelper.Clamp(room.WorldPosition.X, room.WorldRect.X + 60f, room.WorldRect.Right - 60f), room.WorldRect.Y - room.WorldRect.Height + 60f) - room.Submarine.Position, room.Submarine,
                onSpawned: s =>
                {
                    if (s.OwnInventory.IsEmpty()) { spawner.AddItemToSpawnQueue(tank, s.OwnInventory); }
                    s.DescriptionTag = label;
                    got(s);
                });
            Put(r1, "A", s => suitA = s);
            if (!stay) { Put(r2, "B", s => suitB = s); }
            SuitRun.Settings.Enabled = !off;
            if (order) { bot.SetOrder(new Order(OrderPrefab.Prefabs["fixleaks".ToIdentifier()], null, null, null).WithManualPriority(CharacterInfo.HighestManualOrderPriority), isNewOrder: true, speak: false); }
            string mode = $"{(near ? " near" : "")}{(trap ? " trap" : "")}{(stay ? " stay" : "")}{(order ? " order（命令補漏水）" : "")}{(off ? " off（對照：路線關）" : "")}";
            Log($"情境 suitrun{mode}：{bot.Name} 在 {Storage.HullName(here)}｜A：{Storage.HullName(r1)}（{(near ? "沒有破洞" : $"水 85%、破洞 {made.Count}")}）｜B：{(stay ? "沒有" : $"{Storage.HullName(r2)}（直線 {Vector2.Distance(r2.WorldPosition, bot.WorldPosition) / 100f:0} 公尺）")}");
            var ai = (HumanAIController)bot.AIController;
            Item first = null, last = null;
            int changes = 0;
            float crushed = 0f, clock = 0f, safety = 0f, frozen = 0f;
            double suited = -1;
            bool sheltered = false, ended = false;
            string wore = "";
            Item Target()
            {
                var current = ai.ObjectiveManager.CurrentObjective;
                var find = current?.GetSubObjectivesRecursive(includingSelf: true).OfType<AIObjectiveFindDivingGear>().FirstOrDefault();
                return SuitRun.Committed(bot) ?? find?.getDivingGear?.TargetItem;
            }
            if (stay)
            {
                After(40, "suitrun seal", () =>
                {
                    foreach (var wall in Structure.WallList.Where(w => w.Submarine == r1.Submarine).ToList())
                    {
                        for (int i = 0; i < wall.SectionCount; i++) { if (made.Any(g => g.ConnectedWall == wall)) { wall.AddDamage(i, -100000f); } }
                    }
                    r1.WaterVolume = 0f;
                    Log($"情境 suitrun +40s：{Storage.HullName(r1)} 封好、抽乾");
                });
            }
            for (int k = 1; k <= 240; k++)
            {
                double at = k / 4.0;
                After(at, "suitrun watch", () =>
                {
                    if (ended) { return; }
                    var target = bot.IsDead ? null : Target();
                    if (target != null && target != last && target.GetRootInventoryOwner() != bot)
                    {
                        if (last != null) { changes++; }
                        first ??= target;
                        last = target;
                    }
                    if (!bot.IsDead && !bot.IsProtectedFromPressure && bot.CurrentHull?.LethalPressure >= SuitRun.DeadlyPressure) { crushed += 0.25f; }
                    clock = Math.Max(clock, bot.IsDead ? 0f : bot.PressureTimer);
                    sheltered |= SuitRun.Sheltering(bot);
                    safety = Math.Max(safety, ai.ObjectiveManager.GetObjective<AIObjectiveFindSafety>()?.Priority ?? 0f);
                    if (ai.PathSteering?.CurrentPath?.Unreachable == true && ai.ObjectiveManager.CurrentObjective is AIObjectiveFindDivingGear or AIObjectiveAirPocket) { frozen += 0.25f; }
                    var worn = DivingGear.WornDivingGear(bot, out _);
                    if (suited < 0 && worn != null && worn.HasTag(Tags.HeavyDivingGear))
                    {
                        suited = at;
                        wore = worn.DescriptionTag ?? worn.Name;
                    }
                    if (at % 5 == 0)
                    {
                        Log($"情境 suitrun +{at:0}s：{bot.Name} 做 {Doing(bot)} p={ai.ObjectiveManager.CurrentObjective?.Priority:0.0} @{Storage.HullName(bot.CurrentHull)}" +
                            $"（水 {bot.CurrentHull?.WaterPercentage:0}%、壓力 {bot.CurrentHull?.LethalPressure:0}）｜目標 {(target == null ? "無" : target.DescriptionTag ?? target.Name)}｜{SuitRun.Describe(bot)}｜A 那間 水 {r1.WaterPercentage:0}%、壓力 {r1.LethalPressure:0}");
                    }
                    if (at < 60 && !bot.IsDead) { return; }
                    ended = true;
                    SuitRun.Settings.Enabled = true;
                    Submarine.LockY = false;
                    Unlock();
                    if (order && !bot.IsDead) { bot.SetOrder(new Order(OrderPrefab.Dismissal, null), isNewOrder: true, speak: false); }
                    string firstName = first?.DescriptionTag ?? first?.Name ?? "無";
                    // What counts is the outcome: alive, never in a crushing room, not stood still by vanilla's unsafe-room
                    // rule, at most one change of mind, suited (A in time is fine: the room next door can be reached before
                    // it turns deadly; the log says which it went for first).
                    bool pass = !bot.IsDead && crushed <= 0.25f && frozen <= 0.5f && (near ? firstName == "A" && changes == 0 && suited >= 0
                        : stay ? suited >= 0 && wore == "A"
                        : changes <= 1 && suited >= 0 && suited <= 45);
                    Log($"情境 suitrun 結果：{bot.Name} {(bot.IsDead ? $"死亡（{bot.CauseOfDeath?.Type}）" : "活著")}｜第一個目標 {firstName}｜換目標 {changes} 次｜在致命水壓 {crushed:0.0} 秒、最高水壓計時 {clock:0}%｜" +
                        $"{(suited < 0 ? "沒穿上潛水衣" : $"+{suited:0}s 穿上 {wore}")}｜躲水壓 {(sheltered ? "有" : "沒有")}｜原版停住（路被判不安全）{frozen:0.0} 秒｜原版找安全處最高 p={safety:0}｜{SuitRun.Summary()}" +
                        $"{(off ? "（對照，不判定）" : "")}（cwp:fixall 復原）", off ? Color.LightBlue : pass ? Color.LightGreen : Color.Red);
                });
            }
        }

        /// <summary>What suitrun locked away, and whether each was locked before: put back at its end, by cwp:fixall and on a new round (review: a cut-short run left them locked).</summary>
        private static readonly List<(Item Item, bool Was)> locked = new List<(Item, bool)>();

        private static void Lock(Item item)
        {
            if (item == null || locked.Any(l => l.Item == item)) { return; }
            locked.Add((item, item.NonInteractable));
            item.NonInteractable = true;
        }

        private static void Unlock()
        {
            foreach (var (item, was) in locked) { if (!item.Removed) { item.NonInteractable = was; } }
            locked.Clear();
        }
    }
}
