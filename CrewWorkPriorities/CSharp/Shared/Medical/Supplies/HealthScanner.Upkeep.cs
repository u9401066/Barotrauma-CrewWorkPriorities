using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1: every scanner of the crew kept charged. The user: "the scanners the doctors need are very often out of charge
    /// or have no battery; the assistant or the medic himself must keep them ready". The play of 12-09 showed why: the two
    /// scanners the sub came with lay in the medbay's cabinets without a cell all evening (Recharge only looked for a spent
    /// cell in stored gear, never an empty slot, and never at one on the floor) and the players took exactly those; and a
    /// busy medic's own scanner was noticed by nobody until the medic was free again.
    /// - the spares (<see cref="NextSpare"/>): any scanner at home that nobody carries (a cabinet, a crate, the floor) without
    ///   a cell or below <see cref="Settings.Below"/> gets a charged one through Recharge's swap, the medbay's first;
    ///   anyone free does it, a medic only after <see cref="Settings.Wait"/> seconds (assistants first);
    /// - the carried ones (<see cref="Upkeep"/>): a busy medic's (or one waiting longer than <see cref="Settings.Wait"/>)
    ///   and, with players="true", a player's get a charged cell brought (Teamwork), which is put in on the spot;
    /// - no charged cell aboard: said once in ten minutes (<see cref="NoCell"/>), with the fullest cell and the docks.
    /// </summary>
    internal static partial class HealthScanner
    {
        /// <summary>Seconds between two looks at the carried scanners.</summary>
        private const double UpkeepInterval = 5.0;
        /// <summary>Seconds between two lists of the spares.</summary>
        private const double SpareListInterval = 10.0;
        /// <summary>"No charged cell aboard" is said at most this often (seconds).</summary>
        private const double NoCellEvery = 600.0;
        /// <summary>A player's scanner is asked for at most this often (a player may want to swap it himself).</summary>
        private const double PlayerEvery = 300.0;
        /// <summary>
        /// A player's scanner gets a cell brought only when it has none or below this (%): every swap leaves the spent cell in
        /// the player's bag, so not for a cell that still scans for a while.
        /// </summary>
        private const float PlayerBelow = 30f;

        /// <summary>When the carried scanners, the spares list and the no-cell line are due next / were said last.</summary>
        private static ref double nextUpkeep => ref Mine.nextUpkeep;
        private static ref double nextSpareList => ref Mine.nextSpareList;
        private static ref double lastNoCell => ref Mine.lastNoCell;
        /// <summary>The spares that need a cell, from the last look (<see cref="SpareListInterval"/>), the medbay's first.</summary>
        private static List<Item> needy => Mine.needy;
        /// <summary>The spares of <see cref="needy"/> that lie in the medbay.</summary>
        private static HashSet<Item> inMedbay => Mine.inMedbay;
        /// <summary>When a cell was last asked for each player's scanner (<see cref="PlayerEvery"/>).</summary>
        private static Dictionary<Item, double> playerAsked => Mine.playerAsked;
        /// <summary>For cwp_status: the spares that run on a cell, those with a good one, and the cells put in on the spot.</summary>
        private static ref int sparesTotal => ref Mine.sparesTotal;
        private static ref int sparesCharged => ref Mine.sparesCharged;
        private static ref int installed => ref Mine.installed;

        private static void ResetUpkeep()
        {
            nextUpkeep = nextSpareList = 0.0;
            lastNoCell = double.NegativeInfinity;
            needy.Clear();
            inMedbay.Clear();
            playerAsked.Clear();
            sparesTotal = sparesCharged = installed = 0;
        }

        /// <summary>
        /// Runs on a cell and needs one: its cell slot is empty (and has room), or the cell in it is below
        /// <see cref="Settings.Below"/> (<paramref name="spent"/>: that cell; null for an empty slot).
        /// </summary>
        internal static bool NeedsCell(Item scanner, out Item spent)
        {
            spent = null;
            if (scanner == null || scanner.Removed || !IsScanner(scanner) || Recharge.CellContainer(scanner) is not ItemContainer cells || cells.Inventory == null) { return false; }
            var cell = cells.Inventory.AllItems.FirstOrDefault(i => i.HasTag(BatteryTag));
            if (cell == null) { return !cells.Inventory.Locked && cells.Inventory.AllItems.Count() < cells.Capacity; }
            if (cell.ConditionPercentage >= Settings.Below) { return false; }
            spent = cell;
            return true;
        }

        /// <summary>Seconds this scanner has needed a cell (0 the first time it is asked).</summary>
        private static double NeedingFor(Item scanner, double now)
        {
            if (!flat.TryGetValue(scanner, out double since))
            {
                if (flat.Count > 64) { flat.Clear(); }
                flat[scanner] = since = now;
            }
            return now - since;
        }

        /// <summary>
        /// A spare: at home, carried by nobody (a cabinet, a crate, the floor), not in a fabricator or a locked slot. 2.22.10.2 K1:
        /// the home, hands, lock and room tests are the one supply rule's for upkeep where it lies (SupplySource.Judge with
        /// SupplyAsk.Upkeep: nothing leaves, so the sub's and our station's while it is home); the machine test stays (any slot of a
        /// fabricator or deconstructor, not only an output tagged so).
        /// </summary>
        private static bool IsSpare(Item s)
        {
            if (s.Removed || SupplySource.Judge(s, SupplyAsk.Upkeep()) != SupplyMiss.None) { return false; }
            var root = s.RootContainer ?? s;
            return root.GetComponent<Fabricator>() == null && root.GetComponent<Deconstructor>() == null;
        }

        /// <summary>Every <see cref="SpareListInterval"/> seconds: the spares needing a cell, and the count for cwp_status.</summary>
        private static void ListSpares(double now)
        {
            if (!Cadence.Due(ref nextSpareList, now, SpareListInterval)) { return; }
            needy.Clear();
            inMedbay.Clear();
            sparesTotal = sparesCharged = 0;
            foreach (var s in Item.ItemList)
            {
                if (!IsScanner(s) || !NeedsBattery(s) || !IsSpare(s)) { continue; }
                sparesTotal++;
                if (!NeedsCell(s, out _))
                {
                    sparesCharged++;
                    flat.Remove(s);
                    continue;
                }
                NeedingFor(s, now);
                needy.Add(s);
                var root = s.RootContainer ?? s;
                if (Storage.MedicalHull(root.WorldPosition) == root.CurrentHull) { inMedbay.Add(s); }
            }
        }

        /// <summary>
        /// From Recharge's pass (peace, the bot free): the spare this bot should put a charged cell in, the medbay's first,
        /// then the nearest (null: none). A medic leaves one to the others for its first <see cref="Settings.Wait"/> seconds.
        /// </summary>
        internal static (Item Gear, Item Spent) NextSpare(Character bot, double now)
        {
            if (!Settings.Enabled || !Settings.Spares || bot == null) { return (null, null); }
            ListSpares(now);
            Item best = null, bestSpent = null;
            bool bestMed = false;
            float bestDistance = float.MaxValue;
            bool medic = WorldState.IsCaregiver(bot);
            foreach (var s in needy)
            {
                if (!NeedsCell(s, out var spent) || !IsSpare(s) || Recharge.Skipped(s, now) || Recharge.Working(s)) { continue; }
                if (medic && NeedingFor(s, now) < Settings.Wait) { continue; }
                bool med = inMedbay.Contains(s);
                if (bestMed && !med) { continue; }
                if (!Recharge.MayServe(bot, s, s.RootContainer ?? s)) { continue; }
                float distance = Vector2.DistanceSquared(bot.WorldPosition, s.WorldPosition);
                if (med == bestMed && distance >= bestDistance) { continue; }
                best = s;
                bestSpent = spent;
                bestMed = med;
                bestDistance = distance;
            }
            return (best, bestSpent);
        }

        /// <summary>The line for a swap Recharge starts on a scanner (instead of its own "[CWP 充電]" line).</summary>
        internal static void NoteSwap(Character bot, Item scanner, Item spent, bool carriesFresh)
        {
            string who = WorldState.IsCaregiver(bot) ? "（醫官）" : Speech.IsJob(bot, "assistant") ? "（助手）" : "";
            string what = scanner.GetRootInventoryOwner() == bot ? $"{bot.Name} 自己的 {scanner.Name}" : $"備用 {scanner.Name} @ {Where(scanner)}";
            string state = spent == null ? "沒有電池" : $"電池剩 {spent.ConditionPercentage:0}%";
            Log.Line($"[CWP 掃描器] {what} {state} → {bot.Name}{who} 去{(spent == null ? "裝一顆" : "換一顆")}充飽的{(spent != null ? "，舊的拿去充電" : "")}{(carriesFresh ? "（身上就有）" : "")}", Color.LightBlue);
        }

        private static string Where(Item item)
        {
            var root = item.RootContainer;
            string room = (root ?? item).CurrentHull?.DisplayName?.Value ?? "?";
            return root == null ? $"地上（{room}）" : $"{root.Name}（{room}）";
        }

        /// <summary>
        /// No charged cell aboard for this scanner: one line in ten minutes, with the fullest cell there is and the docks
        /// (none that works: said so), so the user knows whether to wait for charging or to buy cells.
        /// </summary>
        internal static void NoCell(Item scanner, Character bot, double now)
        {
            if (now - lastNoCell < NoCellEvery || scanner == null) { return; }
            lastNoCell = now;
            var cells = Recharge.CellContainer(scanner);
            // Any cell of ours that fits and isn't in use in other gear, however low (the fresh rule from 0 %).
            var fullest = cells == null ? null : Item.ItemList.Where(i => i.HasTag(BatteryTag) && i.GetRootInventoryOwner() is not Character &&
                (i.RootContainer ?? i).CurrentHull != null && HomeScope.IsHome((i.RootContainer ?? i).Submarine) && Recharge.IsFreshFor(i, cells, true, bot, 0f))
                .OrderByDescending(i => i.ConditionPercentage).FirstOrDefault();
            var docks = Storage.Refillers(true).ToList();
            int held = docks.Sum(d => d.OwnInventory?.AllItems.Count() ?? 0);
            int slots = docks.Sum(d => d.GetComponent<ItemContainer>()?.Capacity ?? 0);
            string best = fullest == null ? "船上沒有別的電池" : $"最滿的是 {fullest.Name} {fullest.ConditionPercentage:0}% @ {Where(fullest)}";
            string dock = docks.Count == 0 ? "船上沒有能用的充電座（沒電或沒有）" : $"充電座 {docks.Count} 個、放著 {held}/{slots} 顆 → 等充電";
            Log.Problem(LogArea.Medical, $"[CWP 掃描器] 船上沒有充飽的電池可以裝進 {scanner.Name} @ {(scanner.GetRootInventoryOwner() is Character c ? c.Name : Where(scanner))}：{best}；{dock}（10 分鐘內不再說）", Color.Orange);
        }

        /// <summary>
        /// Every <see cref="UpkeepInterval"/> seconds (per-bot hook, once crew-wide): the scanners carried by the crew. A cell
        /// on the carrier goes in on the spot (a bot's own fresh one, or one brought to it); a busy medic (or one whose
        /// scanner has waited <see cref="Settings.Wait"/> seconds) and a player get one brought by a free crewmate, in peace.
        /// </summary>
        private static void Upkeep()
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextUpkeep, now, UpkeepInterval)) { return; }
            ListSpares(now);
            ForgetCharged();
            // Like Recharge's scanner chores: a crewmate is sent across the sub only in peace (a cell already carried goes in any time).
            bool peace = WorldState.Holds(Cond.Peace) && !DamageControl.Active;
            foreach (var c in Character.CharacterList)
            {
                if (c.IsDead || c.Removed || c.Inventory == null || !Patients.IsCrew(c) || !HomeScope.IsAtHome(c)) { continue; }
                bool bot = c.IsBot;
                if (bot ? !Config.IsManagedBot(c) || !WorldState.IsCaregiver(c) : !Settings.Players) { continue; }
                var scanner = c.Inventory.FindItem(i => NeedsCell(i, out _), recursive: true);
                if (scanner == null || !NeedsCell(scanner, out var spent) || Recharge.Working(scanner)) { continue; }
                if (!bot && spent != null && spent.ConditionPercentage >= PlayerBelow) { continue; }
                if (InstallCarried(c, scanner, spent, bot) || !peace || WorldState.Boarded || Teamwork.BatteryUnderway(scanner) >= 0.0) { continue; }
                double waiting = NeedingFor(scanner, now);
                string busy = bot ? Busy(c) : null;
                if (bot && busy == null && waiting < Settings.Wait) { continue; }
                if (!bot && playerAsked.TryGetValue(scanner, out double asked) && now - asked < PlayerEvery) { continue; }
                var cells = Recharge.CellContainer(scanner);
                float min = Recharge.ScannerMin(cells, spent, c);
                if (float.IsNaN(min)) { NoCell(scanner, c, now); continue; }
                if (!Teamwork.RequestBattery(c, scanner, i => Recharge.IsFreshFor(i, cells, true, c, min), Settings.Priority)) { continue; }
                if (!bot)
                {
                    if (playerAsked.Count > 32) { playerAsked.Clear(); }
                    playerAsked[scanner] = now;
                }
                string state = spent == null ? "沒有電池" : $"剩 {spent.ConditionPercentage:0}%";
                string why = !bot ? "（玩家）" : busy != null ? $"（醫官在忙：{busy}）" : $"（等了 {waiting:0} 秒沒人換）";
                Log.Detail(LogArea.Medical, $"[CWP 掃描器] {c.Name}{why} 的 {scanner.Name} {state} → 請有空的人（助手優先）送充飽的電池過去，到了原地裝上", Color.LightBlue);
            }
        }

        /// <summary>
        /// The scanners waiting in <see cref="flat"/> that have a good cell again (anyone swapped it, it was put back charged):
        /// their wait starts anew the next time, so a free medic's next flat scanner isn't taken as "waited an hour".
        /// </summary>
        private static void ForgetCharged()
        {
            if (flat.Count == 0) { return; }
            foreach (var s in flat.Keys.Where(s => s.Removed || !NeedsCell(s, out _)).ToList()) { flat.Remove(s); }
        }

        /// <summary>
        /// A cell a crewmate brought to <paramref name="c"/> (Teamwork) that is clearly fuller than <paramref name="floor"/>
        /// and lies loose or in a bag, never one the carrier has put in other gear (a flashlight, a sonar).
        /// </summary>
        private static bool BroughtFor(Item cell, Character c, float floor)
        {
            if (!Teamwork.Delivered(cell, c) || cell.ConditionPercentage <= floor) { return false; }
            var holder = cell.Container;
            return holder == null || Storage.IsStorageLike(holder) || holder.HasTag(MobileContainerTag);
        }

        private static readonly Identifier MobileContainerTag = "mobilecontainer".ToIdentifier();

        /// <summary>What keeps a medic from swapping the cell itself now (null: it is free for a chore at <see cref="Settings.Priority"/>).</summary>
        private static string Busy(Character c)
        {
            if (!WorldState.IsAvailable(c)) { return "無法行動"; }
            var current = (c.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective;
            return current != null && current is not AIObjectiveIdle && current.Priority >= Settings.Priority ? current.DebugTag : null;
        }

        /// <summary>
        /// A charged cell the carrier has goes in now, like dragging it onto the scanner (the spent one takes its place in the
        /// bag): a bot's own fresh one, or one a crewmate brought (Teamwork; a player's only that). A bot's spent one goes to a dock
        /// (the empties) when the bot is free; otherwise its pocket round takes it later.
        /// </summary>
        private static bool InstallCarried(Character c, Item scanner, Item spent, bool bot)
        {
            var cells = Recharge.CellContainer(scanner);
            if (cells?.Inventory == null) { return false; }
            float min = spent == null ? Recharge.Settings.Below : Recharge.FreshCondition;
            // A cell brought for it goes in for a bot too: with nothing at 90 % aboard the helper is sent for a fuller one
            // (Recharge.ScannerMin, 80-89 %), which a 90 % rule left in the busy medic's bag while a second helper was sent.
            float floor = (spent?.ConditionPercentage ?? 0f) + 5f;
            var fresh = c.Inventory.FindItem(i => i != spent && !IsScanner(i.Container) && i.HasTag(BatteryTag) && cells.CanBeContained(i) &&
                ((bot && Recharge.IsFreshFor(i, cells, true, c, min)) || BroughtFor(i, c, floor)), recursive: true);
            if (fresh == null) { return false; }
            float before = spent?.ConditionPercentage ?? 0f;
            if (spent == null)
            {
                if (!cells.Inventory.TryPutItem(fresh, c)) { return false; }
            }
            else
            {
                int slot = cells.Inventory.FindIndex(spent);
                if (slot >= 0) { cells.Inventory.TryPutItem(fresh, slot, allowSwapping: true, allowCombine: false, c); }
                if (fresh.Container != scanner)
                {
                    if (spent.Container == scanner && !c.Inventory.TryPutItem(spent, c, CharacterInventory.AnySlot)) { return false; }
                    if (!cells.Inventory.TryPutItem(fresh, c))
                    {
                        if (spent.GetRootInventoryOwner() == c) { cells.Inventory.TryPutItem(spent, c); }
                        return false;
                    }
                }
            }
            installed++;
            flat.Remove(scanner);
            Log.Line($"[CWP 掃描器] {c.Name}{(bot ? "" : "（玩家）")} 的 {scanner.Name} 原地裝上 {fresh.Name}（{fresh.ConditionPercentage:0}%）" +
                $"{(spent == null ? "，原本是空的" : $"，換下的剩 {before:0}%")}{(Teamwork.Delivered(fresh, c) ? "（別人送來的）" : "")}", Color.LightGreen);
            if (spent != null && bot && Busy(c) == null && spent.GetRootInventoryOwner() == c) { Empties.Stow(c, spent); }
            return true;
        }

        /// <summary>For cwp_status: the spares at home that run on a cell, how many have a good one.</summary>
        private static string SparesLine() => !Settings.Spares ? "備用：不管" : $"備用 有電 {sparesCharged}/{sparesTotal}";
    }
}
