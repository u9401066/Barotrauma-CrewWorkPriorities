using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What the medic may deconstruct for an ingredient (2.20.5), and the salvage run itself. Expendable is only what
    /// medical.xml's &lt;Salvage&gt; lists or &lt;Ban&gt;s, and of that never gear (a weapon, ammunition, a tool, diving
    /// gear, anything worn, holding things or running on power), medicine unless banned, a mission's or a store's goods (the ore a mining mission
    /// counts at the end of the round too, <see cref="MissionGoods"/>), a precious tool, anything worth more than
    /// &lt;Medical salvagemax&gt;, anything a crewmate carries, reserved, attached or sitting in a machine, and nothing a
    /// player had in hand, or a crewmate carried outside the sub, in the last &lt;Medical salvagewait&gt; seconds: what was
    /// just brought aboard is the captain's to decide about (<see cref="TrackCarried"/>). What one gives is read from the
    /// item's own deconstruction data, for the deconstructors aboard and the item's condition; an output chosen at
    /// random, one that needs a second item, or one that comes out worn doesn't count.
    /// </summary>
    internal static partial class MedicalCrafting
    {
        private const double TrackInterval = 2.0;

        /// <summary>When each item was last seen in a player's inventory, or in a crewmate's outside our subs.</summary>
        private static Dictionary<Item, double> handled => Mine.handled;
        /// <summary>Items a salvage run failed on this round, and kinds that gave nothing: not tried again.</summary>
        private static HashSet<Item> givenUp => Mine.givenUp;
        private static HashSet<Identifier> barren => Mine.barren;
        private static ref double nextTrack => ref Mine.nextTrack;

        /// <summary>
        /// A run that really failed: that item isn't tried again this round, unless the medic has it back in its pockets
        /// (it only waited too long); a kind the machine handed back isn't tried at all.
        /// </summary>
        private static void GiveUpOn(AIObjectiveSalvage run, Character bot)
        {
            if (run.Refused) { barren.Add(run.Source.Prefab.Identifier); }
            if (run.Source.Removed || run.Source.GetRootInventoryOwner() != bot) { givenUp.Add(run.Source); }
        }

        /// <summary>
        /// Notes, every other second, what the players carry and what the rest of the crew carries while outside our
        /// subs: what was put down or brought aboard a moment ago isn't junk yet (<see cref="Kept"/>). The bots count
        /// since the review of 2.20.5: ore a bot hauled back on the captain's order (cwphaul, cwpsite) never passed
        /// through a player's hands and could be deconstructed ten seconds after it reached the cabinet.
        /// </summary>
        private static void TrackCarried(double now)
        {
            if (!MedicalKnowledge.Settings.Salvage || now < nextTrack) { return; }
            nextTrack = now + TrackInterval;
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.Inventory == null || !Patients.IsCrew(c) || !(c.IsPlayer || !WorldState.IsCrewSub(c.Submarine))) { continue; }
                foreach (var item in c.Inventory.FindAllItems(recursive: true)) { handled[item] = now; }
            }
            if (handled.Count <= 2000) { return; }
            foreach (var old in handled.Where(p => p.Key.Removed || now - p.Value > MedicalKnowledge.Settings.SalvageWait).Select(p => p.Key).ToList()) { handled.Remove(old); }
        }

        /// <summary>
        /// Why something on the salvage list is left alone all the same (pure; null: it may be deconstructed). Checked
        /// by cwp:selftest.
        /// </summary>
        internal static string Kept(bool gear, bool medicine, bool mission, bool precious, bool carried, bool inUse, double sinceHandled, double wait, float worth, float cap)
        {
            if (gear) { return "是裝備、武器、彈藥或工具"; }
            if (medicine) { return "是藥品"; }
            if (mission) { return "是任務或別人的東西"; }
            if (precious) { return "是珍貴工具"; }
            if (carried) { return "有人帶在身上"; }
            if (inUse) { return "正在用或有人預定"; }
            if (sinceHandled < wait) { return "剛帶上船，或玩家剛放下"; }
            return worth > cap ? "太值錢" : null;
        }

        /// <summary>
        /// The kinds of item a mission of this round counts: what a mining mission asks for. Vanilla decides that mission
        /// when the round ends, by how many of its own ore items still exist in a crew member's hands or aboard
        /// (MineralMission.EnoughHaveBeenCollected; a removed item doesn't count), and the ore carries no mark at all:
        /// not stolen, not hidden from the AI. Review of 2.20.5: with saline short and no chlorine aboard, the cheapest
        /// source of chlorine was the mission's own pyromorphite, and one deconstructed made 8 into 7.
        /// </summary>
        internal static HashSet<Identifier> MissionGoods()
        {
            var goods = new HashSet<Identifier>();
            if (GameMain.GameSession?.Missions is not IEnumerable<Mission> missions) { return goods; }
            foreach (var mission in missions.OfType<MineralMission>()) { goods.UnionWith(mission.resourceAmounts.Keys); }
            return goods;
        }

        /// <summary>
        /// The mission's part of <see cref="Kept"/> (pure): stolen or a cargo mission's goods (vanilla marks both), hidden
        /// from the AI, or of a kind a mission of this round counts. Checked by cwp:selftest.
        /// </summary>
        internal static bool MissionItem(bool illegitimate, bool ignoredByAI, bool missionKind) => illegitimate || ignoredByAI || missionKind;

        /// <summary>Why this listed item is left alone now (null: it may be deconstructed).</summary>
        private static string WhyKept(Item item, Character medic, double now, HashSet<Identifier> missionGoods)
        {
            if (givenUp.Contains(item) || barren.Contains(item.Prefab.Identifier)) { return "這一趟試過，拆不成"; }
            // 2.20.6 ownership: the station's property is never deconstructed, wherever it lies.
            if (!HomeScope.MaySalvage(HomeScope.SalvageOrigin(item))) { return "是哨站的東西"; }
            double since = handled.TryGetValue(item, out double at) ? now - at : double.PositiveInfinity;
            bool mission = MissionItem(item.Illegitimate, item.IgnoreByAI(medic), missionGoods.Contains(item.Prefab.Identifier));
            // What the medic carries itself is what it fetched for a run that didn't start (the machine was taken meanwhile).
            // A banned medicine (medical.xml <Ban>, 2.20.5) is expendable; every other rule still holds for it.
            return Kept(Gear(item), ItemBans.KeptAsMedicine(Medicine(item.Prefab), ItemBans.Banned(item.Prefab)), mission, Precious.IsPrecious(item), item.GetRootInventoryOwner() is Character holder && holder != medic,
                InUse(item, medic), since, MedicalKnowledge.Settings.SalvageWait, Worth(item.Prefab), MedicalKnowledge.Settings.SalvageMax);
        }

        /// <summary>
        /// Gear by what it does, not by name: a weapon or its ammunition, a tool, diving gear, a tank, a battery, anything
        /// worn, holding things or running on power. A light alone isn't that: every ore glows.
        /// </summary>
        private static bool Gear(Item item)
        {
            if (ItemCatalog.Of(item) is ItemFacts f && (f.Weapon?.WeaponLike == true || f.MeleeHit > 0f || f.AmmoFor.Count > 0 || f.TurretAmmo || f.ToolTags.Count > 0 ||
                f.Diving || f.Oxygen || f.WeldingFuel || f.Battery || f.Container)) { return true; }
            return item.OwnInventory != null || item.GetComponent<Wearable>() != null || Machine(item) || item.GetComponent<RepairTool>() != null ||
                item.GetComponent<RangedWeapon>() != null || item.GetComponent<MeleeWeapon>() != null || item.GetComponent<Projectile>() != null;
        }

        /// <summary>Medicine: used from the health screen, or a remedy (<see cref="Remedy"/>).</summary>
        internal static bool Medicine(ItemPrefab prefab) => prefab.UseInHealthInterface || Remedy(prefab);

        /// <summary>
        /// What first aid would give someone: treating something by its own data or by medical.xml, or a blood pack. Not
        /// everything the health screen takes: an acid or a poison is used there too, and is nothing to fetch for a patient.
        /// </summary>
        internal static bool Remedy(ItemPrefab prefab) =>
            ItemCatalog.Of(prefab)?.Treats.Values.Any(v => v > 0f) == true || MedicalKnowledge.IsRemedy(prefab.Identifier) || MedicalKnowledge.IsBloodPackItem(prefab.Identifier);

        /// <summary>Runs on power, a lamp aside (a reactor, a charger, a fabricator; a cabinet with a light in it is still a cabinet).</summary>
        private static bool Machine(Item item) => item.Components.Any(c => c is Powered && c is not LightComponent);

        /// <summary>
        /// Reserved for someone, fixed in place (ore still in the rock), growing in a planter, sitting in a machine, or in
        /// someone's hands.
        /// </summary>
        private static bool InUse(Item item, Character medic) =>
            Outfit.IsReserved(item, medic) || item.GetComponent<Holdable>()?.Attached == true || medic.IsItemTakenBySomeoneElse(item) ||
            (item.Container != null && (Machine(item.Container) || item.Container.GetComponent<Planter>() != null));

        /// <summary>What one is worth: its base price (nothing when it can't be traded).</summary>
        private static float Worth(ItemPrefab prefab) => prefab.DefaultPrice?.Price ?? 0f;

        /// <summary>
        /// What deconstructing this item gives for sure at one of these deconstructors, by product: not when the output
        /// is picked at random or needs a second item in the machine, only the outputs its condition allows, and only
        /// what comes out whole (a recipe takes nothing less unless it says so).
        /// </summary>
        private static Dictionary<Identifier, int> Yields(Item item, List<Deconstructor> machines)
        {
            var yields = new Dictionary<Identifier, int>();
            var prefab = item.Prefab;
            if (!item.AllowDeconstruct || prefab.RandomDeconstructionOutput || prefab.DeconstructItems.Any(d => d.RequiredOtherItem.Length > 0)) { return yields; }
            float fraction = item.MaxCondition > 0f ? item.Condition / item.MaxCondition : 0f;
            foreach (var d in prefab.DeconstructItems)
            {
                if (fraction < d.MinCondition || fraction > d.MaxCondition || !ItemPrefab.Prefabs.ContainsKey(d.ItemIdentifier)) { continue; }
                if ((d.CopyCondition ? fraction * d.OutConditionMax : d.OutConditionMin) * 100f < Whole || !machines.Any(m => d.IsValidDeconstructor(m.Item))) { continue; }
                yields[d.ItemIdentifier] = yields.GetValueOrDefault(d.ItemIdentifier) + d.Amount;
            }
            return yields;
        }

        /// <summary>
        /// The salvage step as a job: the nearest item of the kind that gives the ingredient, at the nearest deconstructor
        /// that takes it and is idle, powered, empty and has room. Returns why it couldn't start (null: on its way).
        /// </summary>
        private static string StartSalvage(Target t, CraftPlanner.Plan plan, CraftPlanner.Step step, Pass pass, HumanAIController ai, double now, out bool busy)
        {
            busy = false;
            var medic = pass.Medic;
            if (!ItemPrefab.Prefabs.TryGet(step.Makes, out var product)) { return $"沒有物品 {step.Makes}"; }
            var sources = pass.Expendable.Where(i => i.Prefab.Identifier == step.Item && Yields(i, pass.Decons).GetValueOrDefault(step.Makes) > 0)
                .OrderBy(i => Vector2.DistanceSquared(i.WorldPosition, medic.WorldPosition)).ToList();
            string why = $"{Name(step.Item)} 不見了";
            foreach (var source in sources)
            {
                var machines = pass.Decons.Where(d => d.Item.IsInteractable(medic) && source.Prefab.DeconstructItems.Any(x => x.ItemIdentifier == step.Makes && x.IsValidDeconstructor(d.Item)))
                    .OrderBy(d => Vector2.DistanceSquared(d.Item.WorldPosition, source.WorldPosition)).ToList();
                if (machines.Count == 0)
                {
                    why = "沒有能拆它的分解機";
                    continue;
                }
                var machine = machines.FirstOrDefault(d => AIObjectiveSalvage.WhyNot(d, source, product) == null);
                if (machine == null)
                {
                    busy = true;
                    why = AIObjectiveSalvage.WhyNot(machines[0], source, product);
                    continue;
                }
                var manager = ai.ObjectiveManager;
                var consent = RequestSalvage(t, step, medic, source, machine, now);
                if (consent == null)
                {
                    busy = true;
                    why = "等待核准拆解指定物品";
                    if (Mine.salvagePermit != null) { continue; }
                    return why;
                }
                var objective = new AIObjectiveSalvage(medic, manager, machine, source, product)
                {
                    Permit = () => consent.Current(medic, GameClock.Now)
                };
                if (!Assign(manager, objective, $"拆{source.Name}")) { return "醫官現在接不了這件事"; }
                Mine.salvagePermit = null;
                job = new Job { Bot = medic, Objective = objective, Kind = JobKind.Salvage, Target = t.Item, Item = step.Item, Started = now, Patient = t.Patient };
                int aboard = pass.All.GetValueOrDefault(step.Item);
                Log.Line($"[CWP 醫療] {medic.Name}：{t.Name} 不夠（船上 {t.Have}/{t.Need}{(t.Patient ? "，有傷患要用" : "")}）又缺 {product.Name.Value} → " +
                    $"拿 {source.Name}（{(source.GetRootInventoryOwner() == medic ? "在自己身上" : source.Container != null ? $"在{source.Container.Name}" : "在地上")}，船上 {aboard} 個、至少留 {step.Source.Keep} 個）去 {machine.Item.Name} 拆｜{CraftPlanner.Describe(plan, Name)}", Color.LightBlue);
                Speech.Say(medic, Talk.Chatter, Topic.Medic, $"{t.Name}缺{product.Name.Value}，我拿{source.Name}去拆。", "cwpmedcraft", 120f);
                return null;
            }
            return why;
        }

        /// <summary>
        /// A salvage run that came back: with the ingredient, the next pass goes on with the plan; with nothing (the
        /// output went elsewhere, the data promised what the machine didn't give), that kind isn't tried again this round.
        /// Medicine among what the machine put out (a swim bladder gives saline too) is taken out next (<see cref="Expect"/>).
        /// </summary>
        private static void Salvaged(Job j, double now)
        {
            var run = j.Salvage;
            salvaged++;
            Expect(run.Machine.Item, null, j.Patient, now + Settle);
            if (run.Made > 0)
            {
                if (run.Taken > 0)
                {
                    carrier = j.Bot;
                    carrierUntil = now + CarrierHold;
                }
                Log.Detail(LogArea.Medical, $"[CWP 醫療] {j.Bot.Name} 拆了 {Name(j.Item)} → {run.Product.Name.Value}×{run.Made}（帶走 {run.Taken} 個，其餘留在分解機）→ 接著做 {Name(j.Target)}", Color.LightGreen);
                return;
            }
            failed++;
            barren.Add(j.Item);
            skip[j.Target] = now + ShortRetry;
            Log.Problem(LogArea.Medical, $"[CWP 醫療] {j.Bot.Name} 拆了 {Name(j.Item)}，但沒看到 {run.Product.Name.Value}（被拿走了，或拆不出來）→ 這一趟不再拆這種，{Name(j.Target)} {ShortRetry:0} 秒後再試", Color.Orange);
        }
    }
}
