using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Read-only regression checks plus an explicit, unoccupied sandbox craft using the live work board.</summary>
    internal static partial class DevTest
    {
        private static void ProductionChecks()
        {
            // Compare the catalogue with the live component, including mods. The latter is what the game uses.
            var carried = ManagedBots().Where(b => b.Inventory != null).SelectMany(b => b.Inventory.FindAllItems(recursive: true));
            var live = ItemScan.Of(ScanBucket.FixedContainer).Where(i => !i.Removed && i.OwnInventory != null)
                .SelectMany(i => i.OwnInventory.AllItems).Concat(carried)
                .Where(i => !i.Removed && i.GetComponent<Barotrauma.Items.Components.RepairTool>() != null).Distinct().ToList();
            if (live.Count > 0)
            {
                Check($"配裝：{live.Count} 件施工工具的方向與實際元件相符", live.All(i =>
                    ItemCatalog.Of(i) is ItemFacts f && Math.Abs(f.HullWork - i.GetComponent<Barotrauma.Items.Components.RepairTool>().StructureFixAmount) < 0.001f));
            }
            Check("請製：選料保護已綁定，空清單不可開工", Fabrication.CanBindInputs() &&
                (!Prefab("smgmagazine", out var testMag) || testMag.FabricationRecipes.Values.All(recipe =>
                    !Fabrication.ExactSet(recipe, Array.Empty<Item>(), null))));
            int checks = 0;
            bool Valid() { checks++; return true; }
            Check("請製：拒絕、略過、無效選項不取料", !StockTargets.AllowsBatch(2, Valid) &&
                !StockTargets.AllowsBatch(3, Valid) && !StockTargets.AllowsBatch(0, Valid) && checks == 0);
            Check("請製：答覆時材料已用掉不能製作", !StockTargets.AllowsBatch(1, () => false) && StockTargets.AllowsBatch(1, Valid) && checks == 1);
            Check("請製：同款單件可分機，禁止重複請求人、同機和共用備藥",
                StockTargets.Independent(false, false, true, true) && StockTargets.Independent(false, false, false, false) &&
                !StockTargets.Independent(true, false, true, true) && !StockTargets.Independent(false, true, true, true) &&
                !StockTargets.Independent(false, false, true, false));
            Check("請製：開工後本人暫時失能保留訂單，離船或未開工則釋出",
                StockTargets.KeepOrder(true, false, true) && StockTargets.KeepOrder(true, true, false) &&
                !StockTargets.KeepOrder(false, true, true) && !StockTargets.KeepOrder(true, false, false));
            Check("請製：限在崗超過十五秒仍未接單的單件裝備代送",
                StockTargets.RelayDue(true, true, false, 15) && !StockTargets.RelayDue(true, true, false, 14.9) &&
                !StockTargets.RelayDue(false, true, false, 30) && !StockTargets.RelayDue(true, false, false, 30) &&
                !StockTargets.RelayDue(true, true, true, 30));
            Check("軍需：已領的彈匣須由本人持有、可用、未轉交且未逾期",
                StockTargets.PreparationMatches(true, true, true, true) && !StockTargets.PreparationMatches(false, true, true, true) &&
                !StockTargets.PreparationMatches(true, false, true, true) && !StockTargets.PreparationMatches(true, true, false, true) &&
                !StockTargets.PreparationMatches(true, true, true, false));
            foreach (string metal in new[] { "iron", "steel" })
            {
                if (Prefab(metal, out var part) && ItemCatalog.Of(part) is ItemFacts f && f.AmmoFor.Count == 1 &&
                    f.AmmoFor[0].Identifier == "scrapcannon" && part.Tags.Contains("scrapcannonammo".ToIdentifier()))
                {
                    Check($"軍需：廢料砲也能裝的 {metal} 可作為公共原料", StockTargets.PlainMetalOrNonAmmo(f));
                }
            }
            if (Prefab("shotgun", out var gun) && Prefab("shotgunshell", out var shell) && Prefab("revolverround", out var other) &&
                Weapons.Get(gun) is WeaponInfo info && info.Rounds.Contains(shell) && !info.Rounds.Contains(other))
            {
                if (ItemCatalog.Of(shell)?.AmmoFor.Count > 0)
                {
                    Check("軍需：散彈不當一般金屬", !StockTargets.PlainMetalOrNonAmmo(ItemCatalog.Of(shell)));
                }
                Check("軍需：不相容的彈種不報價", !StockTargets.PlainFeed(info, other));
                if (StockTargets.PlainFeed(info, shell))
                {
                    var shot = Weapons.Shot(shell);
                    Check("軍需：散彈有實際投射物且無爆炸傷害", shot.Hit > 0 && shot.Blast <= 0);
                }
            }
            Check("請製：同款只比較保證品質", StockTargets.Better(true, false, 0, 0, 0, 0, 2, 1) &&
                !StockTargets.Better(true, true, 0, 0, 30, 1, 1, 1));
            Check("請製：順位和估值分開", StockTargets.Better(false, false, 0, 1, 1, 30, 0, 0) &&
                !StockTargets.Better(false, true, 0, 1, 1, 30, 0, 0) && !StockTargets.Better(false, false, -1, 1, 30, 1, 0, 0));
            Check("請製：無出料、已消耗、錯機、錯人、錯物、過期都不能領取", Enumerable.Range(0, 64).All(mask =>
                StockTargets.MatchesOutput((mask & 1) != 0, (mask & 2) != 0, (mask & 4) != 0,
                    (mask & 8) != 0, (mask & 16) != 0, (mask & 32) != 0) == (mask == 61)));
            Check("備藥：停靠等同意，拒絕離港仍有效，關閉請示還原自動補藥，病患永遠優先",
                !MedicalCrafting.RoutineRule(false, true, true, false) && !MedicalCrafting.RoutineRule(false, true, false, true) &&
                MedicalCrafting.RoutineRule(false, false, true, true) && MedicalCrafting.RoutineRule(true, true, true, true) &&
                MedicalCrafting.RoutineRule(false, true, false, false));
            Check("備藥：每次產量乘剩餘批次", Fabrication.InProgress(3, 2) == 6 && Fabrication.InProgress(2, 0) == 2);
            Check("備藥：整批取出才完成", !StockTargets.ReceiptComplete(3, 2) && StockTargets.ReceiptComplete(3, 3) &&
                !StockTargets.ReceiptComplete(0, 0));
            Check("請製：救援和改派可交接，拒絕及製造失敗終止", StockTargets.Reassign(null, EndCause.RescuePause) &&
                StockTargets.Reassign(null, EndCause.Handed) && !StockTargets.Reassign(null, EndCause.Refused) &&
                !StockTargets.Reassign("材料已變", EndCause.Failed));
            Check("缺藥：只有跨模組宣告且整組未達門檻可暫緩，危急照常", Enumerable.Range(0, 16).All(mask =>
                MedicalKnowledge.DeferClaim((mask & 1) != 0, (mask & 2) != 0, (mask & 4) != 0, (mask & 8) != 0) == (mask == 11)));
            Check("請製：僅取料失敗可以換兩次，玩家拒絕立即停止", StockTargets.RetryPickup(true, 1, EndCause.Failed) &&
                !StockTargets.RetryPickup(true, 2, EndCause.Failed) && !StockTargets.RetryPickup(true, 0, EndCause.Refused) &&
                !StockTargets.RetryPickup(false, 0, EndCause.Failed));
            var make = BoardKinds.GoalOf(new WorkKey(WorkKind.Job, 301, (int)ErrandSource.CrewMake));
            var get = BoardKinds.GoalOf(new WorkKey(WorkKind.Job, 301, (int)ErrandSource.CrewCollect));
            Check("請製：製作及領取屬同一人的補給目標", make.Kind == GoalKind.Supply && get.Kind == make.Kind && get.Target == make.Target && get.Target == 301);
        }

        private static bool EmptyProductionRound() => GameMain.GameSession?.GameMode?.Preset is GameModePreset mode &&
            mode.Identifier == "sandbox" && Config.IsAuthority && !Character.CharacterList.Any(c => c.IsPlayer);

        private static void ProductionScenario(string[] args) => ProductionScenario(args, 0);

        private static void ProductionScenario(string[] args, int warmup)
        {
            if (!EmptyProductionRound() || !BoardJobs.Wave2 || !Fixes.HomeCraft.On || !Fixes.GearOrders.On)
            {
                Log("production 需要沒有真人、開啟請製和派工的沙盒");
                return;
            }
            var crew = Character.CharacterList.Where(c => Config.IsManagedBot(c) &&
                WorldState.IsAvailable(c) && WorldState.IsCrewSub(c.Submarine)).ToList();
            if (args.Contains("tools")) { ToolScenario(crew, args); return; }
            var fabs = StockTargets.OurFabs();
            var kit = MedicalCrafting.PortKit(fabs);
            Log($"production crew={crew.Count} kit={kit.Count} low={kit.Count(t => t.Have < t.Need)} makers={fabs.Count}");
            if (crew.Count == 0 || fabs.Count == 0) { return; }
            // A cold Humpback reactor can take over 30 s to power the original machine.
            if ((args.Contains("parallel") || args.Contains("armory")) &&
                !fabs.Any(f => f.Item.Prefab.Identifier == "fabricator" && f.HasPower && WorldState.IsCrewSub(f.Item.Submarine)))
            {
                if (warmup >= 65) { Log("production blocked: unpowered fabricator"); return; }
                After(5, "production power", () => ProductionScenario(args, warmup + 5));
                return;
            }
            if (args.Contains("armory")) { ArmoryScenario(crew, args.Contains("empty")); return; }
            if (args.Contains("parallel")) { ParallelProduction(crew, fabs); return; }
            var cabinet = OpenCabinet(c => Enumerable.Range(0, c.OwnInventory.Capacity).Count(n => c.OwnInventory.GetItemAt(n) == null) >= 6);
            if (cabinet == null) { Log("production 需要有六個空格的公用櫃"); return; }
            // Public stock above the default six-unit sea floor. A wrench needs iron, a welder steel and plastic.
            foreach (var id in new[] { "iron", "steel", "plastic", "ballisticfiber", "organicfiber" })
            {
                if (!Prefab(id, out var part)) { continue; }
                for (int i = 0; i < 9; i++) { Entity.Spawner.AddItemToSpawnQueue(part, cabinet.OwnInventory); }
            }
            After(5, "production check", () =>
            {
                if (!EmptyProductionRound()) { return; }
                if (crew.FirstOrDefault(MedicalCrafting.CanReview) is Character medic)
                {
                    var batches = MedicalCrafting.PortBatches(medic, fabs).ToList();
                    Log($"production 醫官 {medic.Name} 可直接製作的備藥配方 {batches.Count} 種");
                }
                var q = crew.Select(c => StockTargets.Equipment(c, crew, GameClock.Now)).FirstOrDefault(x => x != null);
                if (q == null) { Log("production 沒有可製作的缺件，請查看原料、技能和製造台"); return; }
                Log("production quote " + q.Ask("Traditional Chinese") + " | " + q.Ask("English"));
                bool approved = StockTargets.AnswerBatch(q, 1);
                Log($"production approved={approved} duplicate={StockTargets.AnswerBatch(q, 1)} owner={q.Owner.Name}");
                foreach (int t in new[] { 3, 15, 40, 80, 145 })
                {
                    After(t, "production follow", () =>
                    {
                        bool received = q.Output != null && !q.Output.Removed && q.Output.GetRootInventoryOwner() == q.Owner;
                        Log($"production +{t} maker={q.Maker?.Name} started={q.Run?.Started} output={q.Output?.ID} received={received} error={q.Run?.Failure}");
                    });
                }
            });
        }

        /// <summary>Inspect only by default. The explicit empty sandbox makes two distinct proposals and follows the real outputs.</summary>
        private static void ArmoryScenario(List<Character> crew, bool empty)
        {
            if (!EmptyProductionRound()) { return; }
            var officer = crew.FirstOrDefault(c => CombatRoles.IsSecurityJob(c) && c.Info?.Job != null);
            if (officer == null) { Log("arms no security officer"); return; }
            if (!empty)
            {
                var quote = StockTargets.ArmoryOrder(crew, GameClock.Now);
                Log("arms preview " + (quote?.Ask("Traditional Chinese") ?? "no eligible request"));
                return;
            }
            if (!Prefab("smg", out var gun) || !Prefab("smgmagazine", out var magazine)) { Log("arms no fixture"); return; }
            var cabinets = ItemScan.Of(ScanBucket.FixedContainer).Where(c => c.ParentInventory == null &&
                WorldState.IsCrewSub(c.Submarine) && Armory.AssaultCabinet(c, officer)).ToList();
            if (cabinets.Count == 0) { Log("arms no shared cabinets"); return; }
            var all = cabinets.SelectMany(c => c.OwnInventory.FindAllItems(recursive: true))
                .Concat(officer.Inventory.FindAllItems(recursive: true)).ToList();
            foreach (var item in all)
            {
                if (item.Removed || item.IsSalvageMissionItem || Armory.InsideWeapon(item) || HomeScope.NotOurs(item)) { continue; }
                if (Weapons.Get(item)?.Tier == WeaponTier.Heavy || ItemCatalog.Of(item)?.AmmoFor.Count > 0)
                {
                    Entity.Spawner.AddEntityToRemoveQueue(item);
                }
            }
            var skill = "weapons".ToIdentifier();
            float oldSkill = officer.GetSkillLevel(skill);
            if (oldSkill < 80f) { officer.Info.SetSkillLevel(skill, 80f); }
            // Weaponsmith and Munitions Expertise are distinct unlocks. Expertise alone is not a recipe.
            // Supply both to this empty sandbox team, without changing the character's talents.
            var session = GameMain.GameSession;
            var team = officer.TeamID;
            var added = new[] { gun.Identifier, magazine.Identifier }.Where(id => !officer.HasRecipeForItem(id) &&
                session.unlockedRecipes.Add((team, id))).ToList();
            After(246, "arms restore", () =>
            {
                foreach (var id in added) { session.unlockedRecipes.Remove((team, id)); }
                if (!officer.Removed && officer.Info?.Job != null && oldSkill < 80f) { officer.Info.SetSkillLevel(skill, oldSkill); }
            });
            var supplies = new[] { gun, magazine }.SelectMany(i => i.FabricationRecipes.Values)
                .SelectMany(r => r.RequiredItems).Select(r => r.ItemPrefabs.OrderByDescending(i => i.Identifier == "copper").FirstOrDefault(p => p != magazine &&
                    ItemCatalog.Of(p) is ItemFacts f && !f.IsMedicine && !f.Emits && !f.Poisonous && !Precious.IsProtectedType(p)))
                .Where(p => p != null).Distinct().ToList();
            foreach (var part in supplies)
            {
                for (int i = 0; i < 12; i++)
                {
                    Entity.Spawner.AddItemToSpawnQueue(part, officer.Position, officer.Submarine, onSpawned: item =>
                    {
                        if (!EmptyProductionRound()) { return; }
                        var box = cabinets.FirstOrDefault(c => !c.Removed && c.OwnInventory.CanBePut(item));
                        box?.OwnInventory.TryPutItem(item, officer);
                    });
                }
            }
            Log($"arms fixture plain={StockTargets.PlainFeed(Weapons.Get(gun), magazine)} cabinets={cabinets.Count} recipes={added.Count} parts={string.Join(",", supplies.Select(p => p.Identifier))}");
            StockTargets.Batch ammo = null, weapon = null;
            foreach (int at in new[] { 6, 15, 30, 45, 60, 75, 90, 120, 150, 180, 210, 240 })
            {
                After(at, "arms check", () =>
                {
                    if (!EmptyProductionRound() || officer.Removed) { return; }
                    if (ammo == null || (weapon == null && StockTargets.ReceiptComplete(ammo.Recipe.Amount, ammo.Received.Count)))
                    {
                        var q = StockTargets.ArmoryOrder(crew, GameClock.Now);
                        if (q != null && q.Owner == officer && (ammo == null ? q.Ammunition && q.Gun == null :
                            !q.Ammunition && q.Armament == ammo.Armament && q.Feed == ammo.Feed))
                        {
                            Log("arms quote " + q.Ask("Traditional Chinese"));
                            if (StockTargets.AnswerBatch(q, 1))
                            {
                                if (q.Ammunition) { ammo = q; } else { weapon = q; }
                            }
                        }
                        else
                        {
                            Armory.InspectOrders(officer, out bool heavy, out var dry, out _, out var stock);
                            if (ammo?.Output is Item output && !output.Removed)
                            {
                                Log($"arms receipt={output.ID} officer={output.GetRootInventoryOwner() == officer} pocket={Pockets.Accessible(officer, output)} usable={Weapons.IsUsableAmmoFor(output, ammo.Armament)} claim={CarryLedger.LiveClaim(officer, output, GameClock.Now)?.Owner} reserved={SupplySource.Claimed(output, out _)}");
                            }
                            Log($"arms waiting heavy={heavy} need={dry?.ID} feeds={string.Join(",", stock.Select(p => p.Identifier))} quote={q?.Product.Identifier}");
                            if (at is 6 or 45 or 90 or 120)
                            {
                                foreach (var p in new[] { gun, magazine }) { MachineReport(p, crew); }
                                foreach (var p in supplies) { PartReport(p, officer); }
                            }
                        }
                    }
                    if (ammo?.Output != null && weapon?.Run?.Started != true)
                    {
                        var left = ammo.Fab.InputContainer.Inventory.AllItems.Where(i => !i.Removed).ToList();
                        Log($"arms remaining={left.Count} planned={string.Join(",", ammo.Run.Ingredients.Select(i => i.ID))} left={string.Join(",", left.Select(i => i.ID))}");
                    }
                    bool received = weapon?.Output != null && !weapon.Output.Removed && weapon.Output.GetRootInventoryOwner() == officer;
                    Log($"arms +{at} ammo={ammo?.Received.Count}/{ammo?.Recipe.Amount} gun={weapon?.Output?.ID} received={received} error={ammo?.Run?.Failure}/{weapon?.Run?.Failure}");
                });
            }
        }

        private static void MachineReport(ItemPrefab p, List<Character> crew)
        {
            foreach (var fab in StockTargets.OurFabs())
            {
                foreach (var r in p.FabricationRecipes.Values.Where(r => fab.fabricationRecipes.ContainsKey(r.RecipeHash)))
                {
                    int able = crew.Count(c => StockTargets.CanMake(fab, r, c));
                    Log($"production fab={fab.Item.ID} item={p.Identifier} crewSub={WorldState.IsCrewSub(fab.Item.Submarine)} able={able} busy={StockTargets.WhyBusy(fab, GameClock.Now, out _)} full={Fabrication.OutputBlocked(fab, r)}");
                }
            }
        }

        private static void PartReport(ItemPrefab p, Character owner)
        {
            var stock = new List<Item>();
            ItemScan.OfPrefab(p.Identifier, stock);
            var claims = Fabrication.ClaimedItems();
            StockTargets.AddOrderClaims(claims);
            var free = stock.Where(i => !i.Removed && !claims.Contains(i) && Fabrication.Usable(i, owner) &&
                !Fabrication.PlayerMade(i) && TakeGate.Judge(i) == PlayerFirstVerdict.Free).ToList();
            var facts = ItemCatalog.Of(p);
            Log($"production part={p.Identifier} free={free.Count}/{stock.Count} public={free.Count(i => Armory.AssaultCabinet(i.RootContainer, owner))} ammo={facts?.AmmoFor.Count} weapon={facts?.Weapon?.IsWeapon}");
        }

        /// <summary>Opt-in empty sandbox fixture. Two actual machines, two missing wrenches, one stockpile, no changes to profiles.</summary>
        private static void ParallelProduction(List<Character> crew, List<Fabricator> fabs)
        {
            if (!EmptyProductionRound()) { return; }
            var station = fabs.FirstOrDefault(f => f.Item.Prefab.Identifier == "fabricator" && WorldState.IsCrewSub(f.Item.Submarine))?.Item;
            var cabinet = OpenCabinet(c => Enumerable.Range(0, c.OwnInventory.Capacity).Count(n => c.OwnInventory.GetItemAt(n) == null) >= 2);
            if (station == null || cabinet == null || !Prefab("iron", out var iron))
            {
                Log("parallel needs a standard fabricator, iron and a common cabinet");
                return;
            }
            var tools = new List<Item>();
            ItemScan.Candidates(p => p.Identifier == "wrench", tools);
            foreach (var i in tools.Where(i => i.Prefab.Identifier == "wrench" && WorldState.IsCrewSub(i.Submarine)))
            {
                Entity.Spawner.AddEntityToRemoveQueue(i);
            }
            for (int n = 0; n < 24; n++) { Entity.Spawner.AddItemToSpawnQueue(iron, cabinet.OwnInventory); }
            Entity.Spawner.AddItemToSpawnQueue(station.Prefab, station.Position, station.Submarine, onSpawned: item =>
            {
                if (!EmptyProductionRound() || item.GetComponent<Fabricator>() is not Fabricator extra) { return; }
                // Only the added test machine runs without wiring. The original has to obtain power as usual.
                extra.PowerConsumption = 0f;
                extra.MinVoltage = 0f;
                Log($"parallel extra={item.ID} powered={extra.HasPower}");
            });
            After(6, "parallel fixture", () => StartParallel(crew));
        }

        private static void StartParallel(List<Character> crew)
        {
            if (!EmptyProductionRound()) { return; }
            StockTargets.Batch Wrench(Character c)
            {
                var q = StockTargets.Equipment(c, crew, GameClock.Now);
                return q != null && q.Product.Identifier == "wrench" ? q : null;
            }
            var orders = crew.Select(Wrench).Where(q => q != null).Take(2).ToList();
            if (orders.Count < 2)
            {
                Log($"parallel no pair owners={orders.Count} machines={StockTargets.OurFabs().Count}");
                return;
            }
            var a = orders[0];
            var stale = orders[1];
            if (a.Fab != stale.Fab || !StockTargets.AnswerBatch(a, 1)) { Log("parallel first approval unavailable"); return; }
            bool collision = StockTargets.AnswerBatch(stale, 1);
            var b = Wrench(stale.Owner);
            if (collision || b == null || !StockTargets.AnswerBatch(b, 1))
            {
                Log($"parallel second approval unavailable sameMachineAccepted={collision} quoted={b != null} first={a.Fab.Item.ID} second={b?.Fab.Item.ID} batch={a.Recipe.Amount}");
                MachineReport(a.Product, crew);
                if (Prefab("iron", out var iron)) { PartReport(iron, stale.Owner); }
                return;
            }
            bool separate = a.Owner != b.Owner && a.Fab != b.Fab && !a.Pledged.Intersect(b.Pledged).Any();
            Log($"parallel approved={separate} sameMachineAccepted={collision} machines={a.Fab.Item.ID}/{b.Fab.Item.ID}");
            foreach (int at in new[] { 5, 20, 45, 80, 145 })
            {
                After(at, "parallel receipt", () =>
                {
                    if (!EmptyProductionRound()) { return; }
                    bool parts = a.Run?.Started == true && b.Run?.Started == true && !a.Run.Ingredients.Intersect(b.Run.Ingredients).Any();
                    bool received = a.Output != null && b.Output != null && !a.Output.Removed && !b.Output.Removed && a.Output != b.Output &&
                        a.Output.GetRootInventoryOwner() == a.Owner && b.Output.GetRootInventoryOwner() == b.Owner;
                    Log($"parallel +{at} separateParts={parts} output={a.Output?.ID}/{b.Output?.ID} received={received} relay={a.CanRelay}/{b.CanRelay} courier={a.Courier?.ID}/{b.Courier?.ID} error={a.Run?.Failure}/{b.Run?.Failure}");
                });
            }
        }
    }
}
