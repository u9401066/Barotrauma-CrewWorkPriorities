using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Isolated sandbox only. Compare decisions to the identities in the actual inventories after a refill.</summary>
    internal static partial class DevTest
    {
        private static void ToolScenario(List<Character> crew, string[] args)
        {
            var bot = crew.FirstOrDefault(b => b.Inventory is CharacterInventory && b.AIController is HumanAIController && !b.LockHands);
            if (bot == null || !EmptyProductionRound()) { Log("tooltest no available crew"); return; }
            var entry = crew.SelectMany(b => Config.GetProfile(b)?.Carry.AsEnumerable() ?? Enumerable.Empty<CarryEntry>())
                .FirstOrDefault(e => e.ReferenceWork > 0f);
            if (entry == null) { Log("tooltest no welding profile"); return; }
            string kit = args.FirstOrDefault(a => a.StartsWith("kit="))?.Substring(4);
            string sample = args.FirstOrDefault(a => a.StartsWith("sample="))?.Substring(7) ?? "antibleeding1";
            var keys = new List<string> { "weldingtool", "weldingfueltank", "oxygentank", "plasmacutter", "revolver", "revolverround", sample };
            if (kit != null) { keys.Add(kit); }
            if (keys.Distinct().Count() != keys.Count) { Log("tooltest duplicate fixture"); return; }
            var parts = new Dictionary<string, Item>();
            foreach (var id in keys)
            {
                if (!Prefab(id, out var prefab)) { Log($"tooltest missing {id}"); return; }
                Entity.Spawner.AddItemToSpawnQueue(prefab, bot.WorldPosition, onSpawned: item =>
                {
                    if (!EmptyProductionRound()) { return; }
                    parts[id] = item;
                    if (parts.Count == keys.Count) { Run(); }
                });
            }
            void Run()
            {
                var inv = (CharacterInventory)bot.Inventory;
                foreach (var i in inv.AllItems.Where(i => i.ParentInventory == inv).Distinct().ToList()) { i.Drop(bot); }
                bool Put(Item i) => inv.TryPutItem(i, bot, new[] { InvSlotType.Any });
                var tool = parts["weldingtool"];
                var target = tool.GetComponent<ItemContainer>();
                foreach (var i in target.Inventory.AllItems.ToList()) { i.Drop(bot); }
                var fuel = parts["weldingfueltank"];
                var air = parts["oxygentank"];
                var gun = parts["revolver"];
                var ammo = parts["revolverround"];
                if (gun.OwnInventory != null && gun.GetComponent<RangedWeapon>() is RangedWeapon component && Weapons.Get(gun) is WeaponInfo info)
                {
                    foreach (var i in gun.OwnInventory.AllItems.ToList()) { i.Drop(bot); }
                    float? Rating() => Armory.WeaponValue(gun, bot, info, info.Score, 1f, canFetch: false);
                    bool dry = component.FindProjectile() == null && Rating() == null;
                    bool loaded = gun.OwnInventory.TryPutItem(ammo, bot) && component.FindProjectile()?.Item == ammo && Rating() > 0f;
                    Log($"tooltest weapon={gun.Prefab.Identifier} dry={dry} loaded={loaded}");
                }
                bool setup = Put(tool) && Put(fuel) && Put(air);
                float score = Loadout.ScoreItem(entry, tool, bot);
                bool hazard = Loadout.WrongTank(parts["plasmacutter"], fuel) &&
                    target.Inventory.TryPutItem(air, bot) && Loadout.UnsafeLoad(tool) && !Loadout.ReadyUpgrade(entry, tool);
                var objective = new AIObjectiveToolFill(bot, ((HumanAIController)bot.AIController).ObjectiveManager, target, entry, 50f, 40f);
                objective.Act(0.1f);
                bool exchanged = fuel.Container == tool && air.GetRootInventoryOwner() == bot && air.Container != tool && objective.CheckObjectiveState();
                bool stable = score > 0f && Loadout.ReadyUpgrade(entry, tool) && !Pockets.CanOffer(bot, fuel);
                fuel.Condition = 0f;
                bool refill = Loadout.NeedsFill(entry, tool, out _) && Loadout.ScoreItem(entry, tool, bot) == score &&
                    !StockTargets.Improves(entry, tool, tool.Prefab, tool.Quality, bot) && !Loadout.ReadyUpgrade(entry, tool);
                bool same = tool.GetRootInventoryOwner() == bot && !entry.Matches(parts["plasmacutter"]);
                var cutter = crew.SelectMany(b => Config.GetProfile(b)?.Carry.AsEnumerable() ?? Enumerable.Empty<CarryEntry>()).FirstOrDefault(e => e.ReferenceWork < 0f);
                foreach (var profile in new[] { entry, cutter }.Where(e => e != null))
                {
                    var seen = ItemCatalog.All.Where(f => profile.Items.Any(tag => f.Prefab.Identifier == tag || f.Prefab.Tags.Contains(tag)))
                        .Select(f => $"{f.Prefab.Identifier}={Loadout.ToolScore(profile, f.Prefab, 0):0.##}");
                    Log("tooltest catalogue " + string.Join(" ", seen));
                }
                Log($"tooltest setup={setup} hazard={hazard} exchanged={exchanged} stable={stable} refill={refill} same={same} score={score:0.##}");
                if (kit == null) { return; }
                var pocket = parts[kit];
                var dose = parts[sample];
                bool stored = Put(pocket) && pocket.OwnInventory?.TryPutItem(dose, bot) == true;
                if (!stored) { Log($"tooltest kit={kit} sample={sample} stored=False"); return; }

                // A real task can claim newly spawned fixtures. Verify it blocks lending, then release
                // just that automatic claim on these test objects to exercise the unclaimed path too.
                bool claimsSafe = true;
                foreach (var x in new[] { dose, pocket })
                {
                    var claim = CarryLedger.LiveClaim(bot, x, GameClock.Now);
                    if (claim == null) { continue; }
                    claimsSafe &= !Pockets.CanOffer(bot, dose);
                    CarryLedger.Release(bot, x, claim.Owner);
                }
                var receiver = crew.FirstOrDefault(c => c != bot && !c.LockHands && c.Inventory is CharacterInventory);
                if (receiver == null) { Log("tooltest no recipient"); return; }
                receiver.TeleportTo(bot.WorldPosition);
                bool Valid() => Lending.MayLend(bot, receiver, dose, i => i == dose);
                bool offer = Valid();
                var hand = new AIObjectiveHandOver(bot, ((HumanAIController)bot.AIController).ObjectiveManager, dose, receiver, 40f, Valid);
                hand.Act(0.1f);
                Outfit.Reserve(pocket, bot, 15);
                bool blocked = !Valid();
                Outfit.Unreserve(pocket, bot);
                bool released = Valid();
                hand.CurrentSubObjective?.Act(0.1f);
                bool received = hand.HandedOver && dose.GetRootInventoryOwner() == receiver && pocket.GetRootInventoryOwner() == bot;
                Log($"tooltest kit={kit} sample={sample} claims={claimsSafe} offer={offer} reserved={blocked} released={released} received={received}");
            }
        }
    }
}
