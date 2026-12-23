// contract 2.22.7 C0 (SPEC-2.22.7 §3.2 Storage row, §3.6, A-7.10, §4.3; the spec's "StorageRoom" is this Storage part by the
// Type.Part.cs rule); body K2. K1's ledger counts the Storage rows through RoomRows. Every 30 s (Cadence) the fixed cabinets
// of each zone at each home place (Storage.Map's boxes) are counted: empty slots against all slots (APPROX A-7.10: an empty
// slot is room for any of the zone's kinds; a part stack is not counted). A zone is full below Weights.StorageFreeShare
// (10 %). The sale pile is the container the players tag with cwp_storage sale <id> (cwpsale, saved with the container like
// cwpdecon; DeconBins.Command is the model); nothing else is ever put there and nothing is taken out of it. Console noise
// (B6): the [CWP 收納] lines print (Key) only when something changes (a zone fills or frees up, a new kind with no cabinet);
// the rest go to the journal (Detail) and are counted, with one digest line per 10 minutes. <StockFixes storage> off: no
// rows, no sale pile, 2.22.6's lines. 2.22.7 F1 (FIXPLAN-1218 S7-6, same switch): a zone's room is its usable general room
// (Storage.Capacity.cs: no refill shelf or cold box, not NonInteractable, ID-locked, burning or irradiated), its full line
// says how many slots to free, the room on part stacks and the biggest hoard; the sale pile takes the lowest tier first
// (loot and clothes, materials, work items, then a life-saving kind's surplus) and only what is at 90 % condition or more.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K2): free cabinet room per zone as ledger rows, the sale pile, and the quiet storage lines.</summary>
    internal static partial class Storage
    {
        /// <summary>The tag of the sale pile (saved with the container).</summary>
        internal static readonly Identifier SaleTag = "cwpsale".ToIdentifier();
        /// <summary>How often the zones' room is counted (game seconds).</summary>
        private const double RoomEvery = 30.0;
        /// <summary>How often the digest of the quiet lines prints (game seconds).</summary>
        private const double DigestEvery = 600.0;
        /// <summary>The ledger variant of each zone (no allocation per count).</summary>
        private static readonly string[] ZoneKeys = { "none", "medical", "workshop", "engineering", "bridge", "airlock", "armory", "cargo" };

        /// <summary>The last count's rows (place, zone).</summary>
        private static List<StockLevel> roomRows => Mine.roomRows;
        /// <summary>Free and total slots per (place, zone) of the count under way (reused).</summary>
        private static Dictionary<(HomePlace, Zone), (int Free, int Total)> roomCount => Mine.roomCount;
        /// <summary>The zones full at the last count.</summary>
        private static HashSet<(HomePlace, Zone)> fullZones => Mine.fullZones;
        /// <summary>2.22.7 review (experience-9): a full zone is said free again only past this share of free slots (full under Weights' StorageFreeShare).</summary>
        private const float FreeAgainShare = 0.15f;
        /// <summary>The kinds already said to have no cabinet this round.</summary>
        private static HashSet<ItemPrefab> homelessSaid => Mine.homelessSaid;
        /// <summary>When the room is counted next, and when the digest prints next.</summary>
        private static ref double roomNext => ref Mine.roomNext;
        private static ref double digestNext => ref Mine.digestNext;
        /// <summary>The round's [CWP 收納] lines printed, held back (journal only), and held back since the last digest.</summary>
        private static ref int linesPrinted => ref Mine.linesPrinted;
        private static ref int linesQuiet => ref Mine.linesQuiet;
        private static ref int quietSinceDigest => ref Mine.quietSinceDigest;
        /// <summary>The round's zones that filled up, and items moved to the sale pile.</summary>
        private static ref int zonesFilled => ref Mine.zonesFilled;
        private static ref int toSalePile => ref Mine.toSalePile;
        /// <summary>The perf slot of the room count (§11: ≤ 0.3 ms per 30 s).</summary>
        private static readonly Perf.Slot RoomPerf = Perf.Own("收納容量");

        /// <summary>The storage rows and the sale pile are on: &lt;StockFixes storage&gt; (off in a cwp_board legacy round).</summary>
        internal static bool RoomOn => Fixes.StockStorage.On;

        /// <summary>
        /// 收納容量 (&lt;StockFixes storage&gt;): one row per zone and home place, the free slots of its fixed cabinets against all of
        /// them (Basis.Known; the ledger's target is Weights.StorageFreeShare of them), into <paramref name="into"/> (cleared
        /// first); the count. The rows are the last 30 s count's (no counting here).
        /// </summary>
        internal static int RoomRows(List<StockLevel> into)
        {
            if (into == null) { return 0; }
            into.Clear();
            if (!RoomOn || !Config.IsAuthority) { return 0; }
            into.AddRange(roomRows);
            return into.Count;
        }

        /// <summary>A container item the crew piles things for sale into (RemedyKind.SalePile, D6), the sub's first; null: none at home, or off.</summary>
        internal static Item SalePile => SalePileAt(HomePlace.Sub) ?? SalePileAt(HomePlace.Station);

        /// <summary>2.22.7 recheck 4 (r4b-3): the sale pile at <paramref name="place"/> (one per home place); null: none there, or off.</summary>
        internal static Item SalePileAt(HomePlace place)
        {
            if (!RoomOn || !Config.IsAuthority) { return null; }
            foreach (var box in boxes.Values)
            {
                if (IsSalePile(box.Item) && HomeScope.IsHome(box.Item.Submarine) && HomeScope.PlaceOf(box.Item.Submarine) == place) { return box.Item; }
            }
            return null;
        }

        /// <summary>The container is the designated sale pile (tag cwpsale).</summary>
        internal static bool IsSalePile(Item container) => container != null && !container.Removed && container.HasTag(SaleTag);

        /// <summary>The item lies in the sale pile (reshelving never takes it out; nothing is put there but the pile's own moves).</summary>
        internal static bool InSalePile(Item item) => RoomOn && item != null && (IsSalePile(item.Container) || (item.RootContainer is Item root && IsSalePile(root)));

        /// <summary>
        /// 2.22.7 review (ledger-1): one item of the full zone <paramref name="zoneRow"/> (a Storage row's stock id) the sale
        /// pile may take, or null: in one of the zone's fixed cabinets at the pile's home place (not a player's main cabinet,
        /// the pile or the decon bin), sellable (ItemPrefab.CanBeSold), a bot may move it (no player's placing or touch,
        /// TakeGate), nothing inside it, room for it in the pile, and surplus: above the ledger's target for its kind
        /// (StockLedger.SurplusOf, with the surplus margin), or a kind the ledger keeps no target for that is salvage or other
        /// loose stock (A-7.15: never medicine, medical devices, weapons, ammunition or explosives; a kind without a target only when it is
        /// salvage or other loose stock, never tools, materials, food or parts). Recheck 4 (r4b-3): the pile of the zone's own
        /// home place.
        /// </summary>
        internal static Item SaleCandidate(StockId zoneRow, double now)
        {
            int zi = Array.IndexOf(ZoneKeys, zoneRow.Variant);
            if (zi < 0) { return null; }
            var zone = (Zone)zi;
            var place = zoneRow.Scope != 0 ? HomePlace.Station : HomePlace.Sub;
            var pile = SalePileAt(place);
            var pileBox = pile?.GetComponent<ItemContainer>();
            if (pileBox?.Inventory == null) { return null; }
            // 2.22.7 F1 (FIXPLAN-1218 S7-6): the lowest tier first (SaleTier: loot and clothes, materials, work, life-saving).
            for (int tier = 0; tier < SaleTiers; tier++)
            {
                foreach (var box in boxes.Values)
                {
                    if (box.Mobile || box.Zone != zone || box.Place != place || box.Item.Removed || box.Container?.Inventory == null) { continue; }
                    if (IsSalePile(box.Item) || DeconBins.IsBin(box.Item) || PlayerHome(box.Item)) { continue; }
                    foreach (var item in box.Container.Inventory.AllItems)
                    {
                        if (SaleTier(item) == tier && ForSale(item, now, place) && pileBox.Inventory.CanBePut(item)) { return item; }
                    }
                }
            }
            return null;
        }

        /// <summary>
        /// The item, in a zone at <paramref name="place"/>, may go to the sale pile (<see cref="SaleCandidate"/>'s rules for one
        /// item). 2.22.7 recheck 4 (r4b-1, r4b-2) and recheck 5: judged against its ledger row, not its prefab (r5a-3): on the
        /// sub, the row's surplus; at the station, the station's spares of the row above what it keeps for the sub (r5a-2); less
        /// the sale moves at that place wanted, under way or done since the ledger's last count of every kind the row counts (the
        /// pile's items are no stock, StockTargets.SpotOf). A kind a station target counts (the station's O2 tanks, its reactor
        /// fuel, r5a-1) is never sold from the station.
        /// </summary>
        private static bool ForSale(Item item, double now, HomePlace place)
        {
            if (item?.Prefab == null || item.Removed || item.Illegitimate || !Sellable(item) || Busy(item)) { return false; }
            // 2.22.7 (12-18, canisters-6): a refillable oxygen tank is kept to be refilled, never piled for sale (one far over
            // target is only named in the docked summary, Harbor.Advice).
            if (item.HasTag(RefillableOxygenTag)) { return false; }
            // 2.22.7 F1 (FIXPLAN-1218 S7-6): only what sells at a fair price (90 % condition or more).
            if (item.ConditionPercentage < SaleCondition) { return false; }
            if (item.HasTag(Tags.IgnoredByAI) || item.OrderedToBeIgnored || (item.OwnInventory != null && !item.OwnInventory.IsEmpty())) { return false; }
            if (skip.TryGetValue(item, out double until) && now < until) { return false; }
            if (PlayerPlaced(item) || Precious.HasHome(item) || Armory.IsIssued(item) || Hazards.CarriesSource(item) || TablePrep.Staged(item)) { return false; }
            if (ItemCatalog.Of(item)?.TurretAmmo == true || TakeGate.Judge(item) != PlayerFirstVerdict.Free) { return false; }
            var kind = KindOf(item.Prefab);
            if (kind is StoreKind.Medicine or StoreKind.MedicalDevice or StoreKind.Weapon or StoreKind.Ammo or StoreKind.Explosive) { return false; }
            if (place == HomePlace.Station && StationKeeps(item.Prefab)) { return false; }
            salesAt = place;
            int surplus = place == HomePlace.Station ? StockLedger.StationSurplusOf(item.Prefab, salesOfRow) : StockLedger.SurplusOf(item.Prefab, salesOfRow);
            if (surplus != int.MinValue) { return surplus > 0; }
            return kind is StoreKind.Salvage or StoreKind.Other;
        }

        /// <summary>
        /// 2.22.7 recheck 4 (r4b-2): a station target (StockTargets, HomeSide.Station) counts this kind. Recheck 5 (r5a-1): the
        /// station's fuel target is StockKind.ReactorFuel, which has no prefab rule of its own (PrefabMay): its rods by the fuel
        /// tag, as StockTargets.StationReserve maps FuelRods to it.
        /// </summary>
        private static bool StationKeeps(ItemPrefab prefab)
        {
            foreach (var t in StockTargets.Settings.Targets)
            {
                if (t.Side != HomeSide.Station) { continue; }
                bool fuel = t.Kind == StockKind.ReactorFuel && t.Variant.Length == 0;
                if (fuel ? prefab.Tags.Contains(ReactorFuelTag) : StockTargets.PrefabMay(t, prefab)) { return true; }
            }
            return false;
        }

        /// <summary>Sale moves done since the ledger's last count (StockLedger.HaveAt): their kind, home place and when (Have still holds them).</summary>
        private static List<(ItemPrefab Prefab, HomePlace Place, double At)> soldSince => Mine.soldSince;
        /// <summary>The home place <see cref="SalesOfRow"/> counts the sales of (set by ForSale right before the ledger asks).</summary>
        private static ref HomePlace salesAt => ref Mine.salesAt;
        /// <summary>SalesOfRow as the ledger's callback, made once (no delegate per judgement).</summary>
        private static readonly Func<StockTarget, int> salesOfRow = SalesOfRow;

        /// <summary>
        /// 2.22.7 recheck 4 (r4b-1), recheck 5 (r5a-3, r5a-4): the units of every kind the target <paramref name="t"/> counts that
        /// the ledger's last count still holds at <see cref="salesAt"/> but the sale pile has or will have: sale moves wanted or
        /// under way (not yet in the pile), and those done after the count whose Have the ledger reads (StockLedger.HaveAt, so
        /// a count's own remedies never take a finished sale off twice). No allocation.
        /// </summary>
        private static int SalesOfRow(StockTarget t)
        {
            int n = 0;
            foreach (var m in moves)
            {
                if (m.Sale && !m.Item.Removed && m.From?.Place == salesAt && !InSalePile(m.Item) && StockTargets.PrefabMay(t, m.Item.Prefab)) { n++; }
            }
            double counted = StockLedger.HaveAt;
            foreach (var (prefab, place, at) in soldSince)
            {
                if (at > counted && place == salesAt && StockTargets.PrefabMay(t, prefab)) { n++; }
            }
            return n;
        }

        /// <summary>A sale move put its item in the pile (Settle): kept until the ledger counts again.</summary>
        private static void NoteSold(Move job, double now)
        {
            double counted = StockLedger.HaveAt;
            for (int i = soldSince.Count - 1; i >= 0; i--)
            {
                if (!(soldSince[i].At > counted)) { soldSince.RemoveAt(i); }
            }
            if (soldSince.Count < 256) { soldSince.Add((job.Item.Prefab, job.From?.Place ?? HomePlace.Sub, now)); }
        }

        /// <summary>
        /// Every 30 s from the module's tick: the zones' room counted into rows, and a zone that filled up or freed up said once
        /// (Key). No LINQ; the dictionaries are reused.
        /// </summary>
        private static void StepRoom(double now)
        {
            // 2.22.7 F1 (FIXPLAN-1218): the same count serves the shared "nowhere" memory (S7-1, noplace) and the main
            // cabinets' re-choice (S7-4, mainrepick) when the rows are off.
            bool rows = RoomOn;
            if (!(rows || NoPlaceOn || MainRepickOn) || !Config.IsAuthority || !Cadence.Due(ref roomNext, now, RoomEvery)) { return; }
            long started = Perf.Begin();
            try
            {
                EnsureMap(now);
                CountRoom();
                if (NoPlaceOn) { StepNoPlace(now); }
                if (MainRepickOn) { StepMains(now); }
                if (!rows) { return; }
                roomRows.Clear();
                float share = Weights.Default.StorageFreeShare;
                foreach (var pair in roomCount)
                {
                    var (place, zone) = pair.Key;
                    var (free, total) = pair.Value;
                    if (total <= 0) { continue; }
                    int scope = place == HomePlace.Station && HomeScope.Station != null ? HomeScope.Station.ID : 0;
                    roomRows.Add(new StockLevel(new StockId(StockKind.Storage, scope, ZoneKeys[(int)zone]), free, total, 0f, Basis.Known, now));
                    // 2.22.7 review (experience-9): hysteresis. A zone turns full under the share and is free again only past
                    // FreeAgainShare, so a zone hovering at the line does not flip its Key line every count.
                    bool wasFull = fullZones.Contains(pair.Key);
                    bool full = wasFull ? free < FreeAgainShare * total : free < share * total;
                    if (full) { SayFull(place, zone, scope); }
                    if (full == wasFull) { continue; }
                    if (full)
                    {
                        fullZones.Add(pair.Key);
                        zonesFilled++;
                        Note($"[CWP 收納] {Name(zone)}（{HomeScope.PlaceName(place)}）滿了（{FullWords(place, zone, free, total, share)}）→ {FullRemedy(place)}", Color.Orange, change: true);
                    }
                    else
                    {
                        fullZones.Remove(pair.Key);
                        Note($"[CWP 收納] {Name(zone)}（{HomeScope.PlaceName(place)}）有空位了（可用空格 {free}/{total}）", Color.LightGreen, change: true);
                    }
                }
                if (Cadence.Due(ref digestNext, now, DigestEvery) && quietSinceDigest > 0)
                {
                    Log.Key(LogArea.Logistics, $"[CWP 收納] 近 10 分鐘 {quietSinceDigest} 行收納細節只記在日誌（cwp_log 打開物流看得到）", Color.LightGray);
                    linesPrinted++;
                    quietSinceDigest = 0;
                }
            }
            finally { Perf.End(RoomPerf, started); }
        }

        /// <summary>
        /// 2.22.7 review (experience-8, spec-3; SPEC-2.22.7 §9): a full zone that nothing aboard can empty (the ledger's row
        /// for it ends at Announce: no move, no decon bin, no sale pile) is said once per zone per hour (storage.full, chatter).
        /// </summary>
        private static void SayFull(HomePlace place, Zone zone, int scope)
        {
            var row = StockLedger.Of(new StockId(StockKind.Storage, scope, ZoneKeys[(int)zone]));
            if (row == null || row.First != RemedyKind.Announce) { return; }
            string zoneWord = Lines.Get($"storage.zone.{ZoneKeys[(int)zone]}", Name(zone));
            Speech.Say(Speech.Anyone(), Talk.Chatter, Topic.Tidy, Lines.Get("storage.full", "[zone]的櫃子滿了，多的東西要賣掉或拆掉嗎？", ("zone", zoneWord)),
                $"cwpstoragefull{(int)place}{ZoneKeys[(int)zone]}", 3600f, crew: true);
        }

        /// <summary>What a full zone's remedy is, in words: the sale pile at its place (r4b-3), or the advice (§3.6 order; the station move is Harbor's).</summary>
        private static string FullRemedy(HomePlace place)
        {
            var pile = SalePileAt(place);
            string decon = DeconBins.Bins.Count > 0 ? "、拆解箱可以放要拆的" : "";
            return pile != null
                ? $"能賣的多餘東西搬去待售櫃 #{pile.ID}（cwp_storage sale #{pile.ID}）{decon}"
                : $"建議賣掉或拆掉（cwp_storage sale <櫃子 ID> 指定待售櫃、cwp_storage decon <櫃子 ID> 指定拆解箱）";
        }

        /// <summary>
        /// A [CWP 收納] line (B6): printed when <paramref name="change"/> (something new), else the journal only and counted
        /// for the digest. &lt;StockFixes storage&gt; off: printed as in 2.22.6.
        /// </summary>
        internal static void Note(string text, Color color, bool change)
        {
            if (!RoomOn)
            {
                Log.Line(text, color);
                return;
            }
            if (change)
            {
                Log.Key(LogArea.Logistics, text, color);
                linesPrinted++;
                return;
            }
            Log.Detail(LogArea.Logistics, text, color);
            linesQuiet++;
            quietSinceDigest++;
        }

        /// <summary>A kind with no cabinet: said (printed) the first time this round, then quiet.</summary>
        private static bool NewHomeless(Item item) => homelessSaid.Count < 512 && homelessSaid.Add(item.Prefab);

        /// <summary>
        /// The round line 收納 (§10.2, the 2.22.x storage line extended): moves done and failed, full zones, sale-pile moves
        /// and the [CWP 收納] lines printed and held back. "" when nothing happened. (App prints it: integrator's line.)
        /// </summary>
        internal static string RoundLine()
        {
            // 2.22.7 F1 (FIXPLAN-1218 S7-1, S7-4): the "nowhere" causes, the memory's work and the main cabinets re-chosen.
            string noPlace = NoPlaceRound() + MainsRound() + MisplacedRound();
            if (moved == 0 && failedMoves == 0 && zonesFilled == 0 && linesPrinted == 0 && linesQuiet == 0 && noPlace.Length == 0) { return ""; }
            return $"收納：歸位 {moved}（充 {refills}、集中 {gathered}）、沒完成 {failedMoves}；滿了的區 {zonesFilled}（現在 {fullZones.Count}）、待售 {toSalePile}；" +
                $"[CWP 收納] 行數 {linesPrinted}（重複省略 {linesQuiet}）{noPlace}";
        }

        /// <summary>RESULT storage_full: zones full now.</summary>
        internal static int FullZones => fullZones.Count;

        /// <summary>RESULT storage_lines: [CWP 收納] lines printed this round.</summary>
        internal static int LinesPrinted => linesPrinted;

        /// <summary>Round start (Storage.Reset): the room's counts and lines start again.</summary>
        private static void ResetRoom()
        {
            roomRows.Clear();
            roomCount.Clear();
            fullZones.Clear();
            homelessSaid.Clear();
            roomNext = digestNext = 0.0;
            linesPrinted = linesQuiet = quietSinceDigest = 0;
            zonesFilled = toSalePile = 0;
            SaleWantAt = double.NegativeInfinity;
            Array.Clear(saleBoxes, 0, saleBoxes.Length);
            soldSince.Clear();
        }

        /// <summary>The items in a container (the sale pile's line).</summary>
        private static int CountIn(Item container)
        {
            int n = 0;
            if (container?.OwnInventory == null) { return 0; }
            foreach (var _ in container.OwnInventory.AllItems) { n++; }
            return n;
        }

        /// <summary>
        /// cwp_storage sale [&lt;container id&gt; | off &lt;container id&gt;]: lists the sale pile, designates one, or clears one
        /// (Storage.Command hands the words after "sale" here; DeconBins.Command is the model). One pile per home place is enough.
        /// </summary>
        internal static string SaleCommand(string args)
        {
            if (!Config.IsAuthority) { return "[CWP] 只有主機端能指定待售櫃（請在 server 主控台執行）"; }
            if (!RoomOn) { return "[CWP] 待售櫃沒開（<StockFixes storage=\"false\">）"; }
            var parts = (args ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            EnsureMap(GameClock.Now);
            if (parts.Length == 0)
            {
                // 2.22.7 recheck 4 (r4b-3): one pile per home place, each listed.
                var sub = SalePileAt(HomePlace.Sub);
                var station = SalePileAt(HomePlace.Station);
                if (sub == null && station == null) { return "[CWP] 還沒有待售櫃（cwp_storage sale <櫃子 ID> 指定；ID 是 cwp_storage 列出的 #數字）"; }
                string Words(Item pile) => $"#{pile.ID} {pile.Name} @ {HullName(pile.CurrentHull)}（{HomeScope.PlaceName(HomeScope.PlaceOf(pile.Submarine))}，{CountIn(pile)} 件）";
                return $"[CWP] 待售櫃：{(sub != null ? Words(sub) : "")}{(sub != null && station != null ? "；" : "")}{(station != null ? Words(station) : "")}";
            }
            bool off = parts[0].Equals("off", StringComparison.OrdinalIgnoreCase);
            string idText = (off ? (parts.Length > 1 ? parts[1] : null) : parts[0])?.TrimStart('#');
            if (!int.TryParse(idText, out int id) || id <= 0 || id > ushort.MaxValue) { return "[CWP] 用法：cwp_storage sale（看）｜cwp_storage sale <櫃子 ID>｜cwp_storage sale off <櫃子 ID>（ID 是 cwp_storage 列出的 #數字）"; }
            var item = Entity.FindEntityByID((ushort)id) as Item;
            if (off)
            {
                if (item == null || !IsSalePile(item)) { return $"[CWP] #{id} 不是待售櫃"; }
                item.RemoveTag(SaleTag);
                return $"[CWP] {item.Name}（#{id}）不再是待售櫃";
            }
            if (DeconBins.WhyNotBin(item) is string why) { return $"[CWP] #{id} 不能當待售櫃：{why}"; }
            if (DeconBins.IsBin(item)) { return $"[CWP] #{id} 是拆解箱（先 cwp_storage decon off #{id}）"; }
            if (!item.HasTag(SaleTag)) { item.AddTag(SaleTag); }
            return $"[CWP] {item.Name}（#{id}）@ {HullName(item.CurrentHull)}（{HomeScope.PlaceName(HomeScope.PlaceOf(item.Submarine))}）是待售櫃了：" +
                "收納滿了的時候，帳上多出來、賣得掉的東西會搬來這裡（不會自動賣；bot 也不會從這裡拿東西）";
        }
    }
}
