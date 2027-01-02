// contract 2.22.1 (base commit). Owner after fan-out: P3 stock targets. Its switches and numbers on <HomeFixes> in priorities.xml
// (written by the base with its note; the owner keeps its attributes' lines of the note). 2.22.9: cwp_board legacy (which
// turned every switch off for a round) is retired.
namespace CrewWorkPriorities
{
    /// <summary>
    /// &lt;HomeFixes&gt; (2.22.1 母港自主, SPEC §9): the stock targets, the crafting and the deconstruct bin. On by default; "false" is
    /// 2.22.0. &lt;StockFixes&gt; (2.22.7): the stock ledger, its file, the purchase list and the storage rows.
    /// </summary>
    internal static partial class Fixes
    {
        /// <summary>stock (P3): docked at home, stocks below their target (suits, oxygen, welding fuel, extinguishers, rods, cells) are refilled.</summary>
        public static readonly Switch HomeStock = Add("HomeFixes", "stock", true, "在家補到目標量");
        /// <summary>craft (P3, D5): a stock still short is crafted, when the materials are there and no life-critical target needs them (2.22.7 D-7.4: also the stock ledger's crafts at sea, in calm).</summary>
        public static readonly Switch HomeCraft = Add("HomeFixes", "craft", true, "自動製作（在家與海上）");
        /// <summary>A crew member can propose a batch for an unfilled loadout entry.</summary>
        public static readonly Switch GearOrders = Add("HomeFixes", "gearorders", true, "船員裝備請製");
        /// <summary>Seconds before another request for the same equipment after approval or a skip.</summary>
        public static readonly Number GearWishDelay = AddNumber("HomeFixes", "gearwishdelay", 180f, 30f, 1800f);
        /// <summary>Check routine medical stock at port. A patient's treatment stays independent.</summary>
        public static readonly Switch MedOrders = Add("HomeFixes", "medorders", true, "醫官出航前備藥請示");
        /// <summary>deconbin (P3, D6): what players put in the designated deconstruct bin (cwp_storage decon) is taken to the deconstructor.</summary>
        public static readonly Switch DeconBin = Add("HomeFixes", "deconbin", true, "指定拆解箱");

        // 2.22.7 C0 (SPEC-2.22.7 §4.4, §8): <StockFixes>, a new section on the Logistics tab. Frozen after C0 (integrator); K1
        // reads ledger, persist, advisebuy, triphours and keeptrips, K2 storage.
        // Kinds, tabs and timing: SchemaLayout.cs.
        /// <summary>
        /// ledger (K1, §3.1, Feature): one target table at sea and in port (StockRules), each stock's level and target written once
        /// (ShipLedger.Want), every gap a need with its remedies in order. Off: 2.22.6 (StockTargets counts itself docked).
        /// </summary>
        public static readonly Switch StockLedger = Add("StockFixes", "ledger", true, "庫存帳");
        /// <summary>
        /// persist (K1, §3.5, Ops; read at the round start): the consumption rates and the trip ledger in a host-side file per
        /// campaign (never in the save, D8). Off: nothing read or written, default rates.
        /// </summary>
        public static readonly Switch StockPersist = Add("StockFixes", "persist", true, "記錄消耗");
        /// <summary>
        /// advisebuy (K1, §3.4, Feature; needs ledger): the purchase list (cwp_ready, the docked summary, one calm line per stay,
        /// with the cheapest store's price when docked). Off: no list, no line.
        /// </summary>
        public static readonly Switch StockAdviseBuy = Add("StockFixes", "advisebuy", true, "建議購買");
        /// <summary>
        /// storage (K2, §3.2 Storage row, Feature): free cabinet room per zone is a ledger row (10 % free); full, the crew moves
        /// or piles for sale at home. Off: no storage rows.
        /// </summary>
        public static readonly Switch StockStorage = Add("StockFixes", "storage", true, "收納容量");
        /// <summary>
        /// noplace (FIXPLAN-1218 S7-1, 2.22.7 F1): "nowhere to put this kind" is one crew-wide memory per kind and home place
        /// (Storage.NoPlace.cs) that tidying, the floor sweep and vanilla's cleanup filter all read, cleared when something of
        /// the kind is put into a home cabinet or the place's room grows; it names its cause (full, locked, no cabinet takes
        /// it, unreachable, fire); a trip that timed out far from its cabinet marks it unreachable only when the bot got no
        /// closer. Off: 2.22.7 before the 12-18 rounds (each feature's own wait, every far stop marks the cabinet).
        /// </summary>
        public static readonly Switch StockNoPlace = Add("StockFixes", "noplace", true, "沒地方放的記憶共用");
        /// <summary>
        /// mainrepick (FIXPLAN-1218 S7-4, 2.22.7 F1): a main cabinet full for 5 minutes, or main for more kinds than its size
        /// allows, gives a kind to a cabinet of the same zone with far more usable room (never one the players set with
        /// cwp_storage home); a new main is chosen by usable free slots, not by size. Off: a main cabinet is kept for good.
        /// </summary>
        public static readonly Switch StockMainRepick = Add("StockFixes", "mainrepick", true, "主櫃滿了換櫃");
        /// <summary>
        /// surgical (2.22.10.2 C0 contract, K5, SPEC-2.22.10.2 §2 K5; Feature; applies now; needs ledger): the surgical
        /// consumables get stock rows, appended to the targets (never replacing them): sutures (one fabricator batch, 16), per
        /// operating table one analgesic tank and one dialyzer or tox filter (the table's own slots), drainage 2, needles as
        /// the medical kit has them, implants 1 (said only); remedies move, draw, craft, then advise. Off: 2.22.10.1 (no
        /// surgical rows).
        /// </summary>
        public static readonly Switch StockSurgical = Add("StockFixes", "surgical", true, "手術耗材入庫存帳");
        /// <summary>
        /// homelist (2.22.10.2 K5.2, review correctness-7; Feature; applies now; needs advisebuy and ledger): docked at our own
        /// station, the purchase list is said once per docking too, as what to buy at the next port (with the prices when the home
        /// location has stores). Off: 2.22.10.1 (the list is said only at a port with stores that is not our own station).
        /// </summary>
        public static readonly Switch StockHomeList = Add("StockFixes", "homelist", true, "在家說下個港口要買什麼");
        /// <summary>triphours (K1, with ledger): the trip length (hours) assumed until the ledger has recorded trips.</summary>
        public static readonly Number TripHours = AddNumber("StockFixes", "triphours", 1f, 0.25f, 6f);
        /// <summary>keeptrips (K1, with persist): trips kept in the trip ledger file (the oldest pruned past it).</summary>
        public static readonly Number KeepTrips = AddNumber("StockFixes", "keeptrips", 200f, 50f, 1000f);

        // 2.22.7, from the 12-18 rounds (FIXPLAN-1218 §2, package F2: canisters). Plain Fixes switches (Restore, Advanced tab);
        // false is the 2.22.7 path before these rounds.
        /// <summary>
        /// emptybin (S7-2): the empties bin is a cabinet that takes an empty oxygen tank (a crate shelf takes only crates); a bin
        /// marked before that can't is unmarked and chosen again, said once. Off: any general cabinet of four slots.
        /// </summary>
        public static readonly Switch EmptyBinSmall = Add("StockFixes", "emptybin", true, "空罐箱要收得下氧氣瓶");
        /// <summary>
        /// shelfswap (S7-3): a spent tank or cell in a bot's hands with every shelf of its place full of full ones is swapped on
        /// a shelf in one trip (the full one out into the pocket, the spent one in its slot, the full one to its cabinet); a
        /// full shelf of full ones gives one to its cabinet so a slot stays free, and gathering never fills that last slot.
        /// Off: the spent one has nowhere to go until a shelf frees up.
        /// </summary>
        public static readonly Switch ShelfSwap = Add("StockFixes", "shelfswap", true, "架子滿了就換位、留一格");
        /// <summary>
        /// cellsuse (canisters-3): a single-use oxygen source (no refillableoxygensource tag) is never taken out for the
        /// departure top-up, only when due; one taken out partly used is put with a same-kind partly used one and combined
        /// (ItemLedger.Combine). Off: topped up like a tank, the partly used one stored alone.
        /// </summary>
        public static readonly Switch CellsUse = Add("StockFixes", "cellsuse", true, "一次性氧氣電池用到底");
    }
}
