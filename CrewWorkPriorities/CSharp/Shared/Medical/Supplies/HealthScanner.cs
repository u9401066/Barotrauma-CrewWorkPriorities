using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 健康掃描器 (the health scanner, 2.20.0). What a scanner is comes from the item, never its id: it has a StatusHUD (shows
    /// afflictions), it is worn on the head or held, and it may need a battery. With Neurotrauma "healthscanner" is a
    /// handheld that needs a battery; in vanilla it is a head-worn HUD that needs none. The user asked that the medic pick the
    /// better one (a helmet aboard while one is needed: the scanner goes in the bag), without three side effects:
    /// - never less awareness: what only a scanner shows counts with a charged scanner carried, and not with an empty one
    ///   (<see cref="Usable"/>: the patient assessment, the surgery exams, the left-over report);
    /// - never in the way of blood typing and blood-bank draws: the scanner sits in a bag slot, never the hands, and every
    ///   chore for it ranks <see cref="Settings.Priority"/> (21), below both (22);
    /// - no battery busywork: bots read afflictions directly and never use the scanner, so a cell lasts; an empty or low
    ///   one is swapped by the medic itself when free (Recharge, an empty slot too), brought by an idle crewmate while the
    ///   medic is busy (Teamwork, assistants preferred) and put in on the spot (2.21.1: before, the medic waited
    ///   <see cref="Settings.Wait"/> seconds for a crewmate nobody had asked while it was busy).
    /// 2.21.1 (HealthScanner.Upkeep.cs): every scanner of the crew is kept charged, not only the medic's: the spares in the
    /// cabinets, crates and on the floor (the play of 12-09: two in the medbay had no cell all evening, the players took them)
    /// and, with players="true", a player's.
    /// The plan (<see cref="Decide"/>) is pure and self-tested; <see cref="TryStart"/> carries it out from the restock pass.
    /// </summary>
    internal static partial class HealthScanner
    {
        internal static Module Register() => new Module("健康掃描器") { Tick = (m, c) => Upkeep(), Reset = Reset, Sections = new[] { new SettingsSection("Scanner", Settings.Load) } };

        /// <summary>&lt;Scanner&gt;: which scanner a caregiver keeps, and its battery.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>Every scanner chore: below blood typing and the blood bank's draws (22).</summary>
            public static float Priority = 21f;
            /// <summary>While a helmet is needed (combat, boarders, a dive) a helmet aboard goes on and the scanner into the bag.</summary>
            public static bool Helmet = true;
            /// <summary>
            /// Seconds a caregiver waits for a crewmate already bringing a charged battery before fetching one itself; also
            /// how long a spare is left to the others (assistants first) before a medic goes for it.
            /// </summary>
            public static float Wait = 90f;
            /// <summary>2.21.1: the spares at home (cabinets, crates, the floor) are kept charged too.</summary>
            public static bool Spares = true;
            /// <summary>2.21.1: a scanner's cell below this (%) is swapped (other gear: &lt;Recharge below&gt;); 1..85, under a charged cell's 90.</summary>
            public static float Below = 80f;
            /// <summary>2.21.1: a player's scanner without a cell, or nearly empty (HealthScanner.Upkeep.cs PlayerBelow), gets one brought and put in.</summary>
            public static bool Players = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Priority = r.Priority("priority", 21f);
                Helmet = r.Bool("helmet", true);
                Wait = r.Float("wait", 90f, 0f, 600f);
                Spares = r.Bool("spares", true);
                // At most 85: a charged cell counts from 90 % (Recharge.FreshCondition); higher swapped charged cells for ever.
                Below = r.Float("below", 80f, 1f, Recharge.FreshCondition - 5f);
                Players = r.Bool("players", true);
            }
        }

        private static readonly Identifier BatteryTag = "mobilebattery".ToIdentifier();
        private const double ScanInterval = 10.0;
        private const double FailWait = 120.0;
        /// <summary>Head protection worth wearing over nothing (Outfit's score).</summary>
        private const float HelmetMin = 3f;

        private static readonly Dictionary<Character, double> nextScan = new Dictionary<Character, double>();
        /// <summary>When each scanner was first seen needing a cell (2.21.1: the spares and carried ones, HealthScanner.Upkeep.cs; cleared once it has one).</summary>
        private static readonly Dictionary<Item, double> flat = new Dictionary<Item, double>();
        private static readonly Dictionary<ItemPrefab, bool> prefabScanner = new Dictionary<ItemPrefab, bool>();
        /// <summary>The last item each caregiver went for, and when (the same one isn't tried again within FailWait).</summary>
        private static readonly Dictionary<Character, (Item Item, double At)> tried = new Dictionary<Character, (Item, double)>();
        private static int fetched, helmets;

        public static void Reset()
        {
            nextScan.Clear();
            flat.Clear();
            tried.Clear();
            ForceHelmet = null;
            prefabScanner.Clear();
            fetched = helmets = 0;
            ResetUpkeep();
        }

        // ---------------------------------------------------------------- what an item is

        /// <summary>Shows afflictions: a StatusHUD that shows its texts (vanilla's HUD, Neurotrauma's handheld, any mod's).</summary>
        internal static bool IsScanner(Item item) => item != null && IsScanner(item.Prefab);

        /// <summary>
        /// The prefab has a StatusHUD that shows health texts. Live run 135: the DLC's planter goggles, thermal goggles and
        /// wiring goggles are StatusHUDs too (showtexts="false": plants, heat, wires) and the medic was given planter goggles
        /// as its "scanner". The server's StatusHUD has no such properties, so the item's XML is read.
        /// </summary>
        internal static bool IsScanner(ItemPrefab prefab)
        {
            if (prefab == null) { return false; }
            if (!prefabScanner.TryGetValue(prefab, out bool known))
            {
                known = prefab.ConfigElement?.Element?.Elements().Any(e => e.Name.LocalName.Equals("StatusHUD", StringComparison.OrdinalIgnoreCase) && ShowsHealth(Attribute(e, "showtexts"))) == true;
                prefabScanner[prefab] = known;
            }
            return known;
        }

        /// <summary>A StatusHUD's showtexts attribute (missing: true, vanilla's default): only those show afflictions. Checked by cwp:selftest.</summary>
        internal static bool ShowsHealth(string showTexts) => !"false".Equals(showTexts?.Trim(), StringComparison.OrdinalIgnoreCase);

        private static string Attribute(System.Xml.Linq.XElement e, string name) =>
            e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;

        /// <summary>A scanner worn on the head (a Wearable for the head slot).</summary>
        internal static bool HeadWorn(Item item) => IsScanner(item) && item.GetComponent<Wearable>() is Wearable w && w.AllowedSlots.Contains(InvSlotType.Head);

        /// <summary>Runs on a battery: one of its containers takes a battery cell.</summary>
        internal static bool NeedsBattery(Item item) => Recharge.CellContainer(item) != null;

        /// <summary>The battery in it (null: none, or none needed).</summary>
        internal static Item Battery(Item item) =>
            item?.GetComponents<ItemContainer>().SelectMany(c => c.Inventory.AllItems).FirstOrDefault(i => i.HasTag(BatteryTag));

        /// <summary>Works now: needs no battery, or has one with charge left.</summary>
        internal static bool Charged(Item item) => IsScanner(item) && ChargedRule(NeedsBattery(item), Battery(item)?.ConditionPercentage);

        /// <summary>The rule of <see cref="Charged(Item)"/> (pure): no battery needed, or a cell with more than 1 % in it.</summary>
        internal static bool ChargedRule(bool needsBattery, float? cellPercent) => !needsBattery || (cellPercent is float p && p > 1f);

        /// <summary>Carries (or wears) a charged scanner: what only a scanner shows counts for this character.</summary>
        internal static bool Usable(Character c) => c?.Inventory?.FindItem(i => Charged(i), recursive: true) != null;

        /// <summary>The scanner it carries or wears, charged or not (null: none).</summary>
        internal static Item Carried(Character c) => c?.Inventory?.FindItem(IsScanner, recursive: true);

        /// <summary>A helmet is worth more than a head-worn scanner now: combat, boarders, or out in the water.</summary>
        internal static bool HelmetNeeded(Character c) => ForceHelmet ?? (WorldState.InCombat || WorldState.Boarded || (c != null && c.CurrentHull == null));

        /// <summary>For the test harness ("scanner helmet|nohelmet"): whether a helmet is needed, whatever the situation (null: the situation).</summary>
        internal static bool? ForceHelmet;

        /// <summary>
        /// A caregiver's scanner that needs a cell while a crewmate is already bringing one (Teamwork), for at most
        /// <see cref="Settings.Wait"/> seconds of that walk: the medic doesn't fetch a second one itself (Recharge, Loadout's
        /// fill). 2.21.1: nobody on the way, the medic swaps it itself (before, it always waited, also for a crewmate nobody
        /// had asked).
        /// </summary>
        internal static bool WaitsForBattery(Character c, Item scanner)
        {
            if (!Settings.Enabled || !IsScanner(scanner) || !WorldState.IsCaregiver(c)) { return false; }
            if (!NeedsCell(scanner, out _)) { return false; }
            double underway = Teamwork.BatteryUnderway(scanner);
            return underway >= 0.0 && underway < Settings.Wait;
        }

        /// <summary>
        /// A profile's &lt;Wear&gt; of a head-worn scanner waits while a helmet is needed (combat, boarders, a dive): the
        /// head is for the helmet then, and a scanner in the bag counts as well.
        /// </summary>
        internal static bool HoldsWear(Character c, GearEntry entry) =>
            Settings.Enabled && entry != null && entry.Items.Length > 0 && HelmetNeeded(c) &&
            entry.Items.All(id => ItemPrefab.Prefabs.TryGet(id, out ItemPrefab p) && IsScanner(p) && p.ConfigElement?.Element?.Elements().Any(e => e.Name.LocalName.Equals("Wearable", StringComparison.OrdinalIgnoreCase)) == true);

        // ---------------------------------------------------------------- the plan

        /// <summary>What a caregiver does about its scanner.</summary>
        internal enum Plan { Keep, Charge, WearHead, CarryHandheld, CarryHeadWorn, WearHelmet, None }

        /// <summary>
        /// The pure rule. Has a charged scanner: keep it, unless a helmet is needed, one is aboard and the head is taken by a
        /// head-worn scanner or free (the scanner goes in the bag). Has one without charge: charge it (no second scanner).
        /// Has none: a head-worn one on the head while no helmet is needed and the head is free, else a handheld carried, else
        /// a head-worn one carried in the bag.
        /// </summary>
        internal static Plan Decide(bool helmetNeeded, bool usable, bool carriesFlat, bool wearsHeadScanner, bool headFree,
            bool headWornAboard, bool handheldAboard, bool helmetAboard, bool helmetRule = true)
        {
            if (usable)
            {
                return helmetRule && helmetNeeded && helmetAboard && (wearsHeadScanner || headFree) ? Plan.WearHelmet : Plan.Keep;
            }
            if (carriesFlat) { return Plan.Charge; }
            if (!helmetNeeded && headWornAboard && headFree) { return Plan.WearHead; }
            if (handheldAboard) { return Plan.CarryHandheld; }
            if (headWornAboard) { return Plan.CarryHeadWorn; }
            return Plan.None;
        }

        internal static string PlanName(Plan p) => p switch
        {
            Plan.Keep => "照舊",
            Plan.Charge => "換電池",
            Plan.WearHead => "戴頭戴式掃描器",
            Plan.CarryHandheld => "帶手持掃描器",
            Plan.CarryHeadWorn => "頭戴式掃描器收在背包",
            Plan.WearHelmet => "戴頭盔、掃描器收在背包",
            _ => "船上沒有掃描器",
        };

        public static string Summary() => !Settings.Enabled ? "健康掃描器：關閉" :
            $"健康掃描器：拿了 {fetched} 次、換頭盔 {helmets} 次、原地裝電池 {installed} 次｜{SparesLine()}｜醫官：" + string.Join("、", Character.CharacterList
                .Where(c => !c.IsDead && WorldState.IsCaregiver(c) && Patients.IsCrew(c))
                .Select(c => Carried(c) is Item s ? $"{c.Name} {s.Name}{(NeedsBattery(s) ? $"（電池 {(Battery(s)?.ConditionPercentage ?? 0f):0}%）" : "")}" : $"{c.Name} 沒有"));
    }
}
