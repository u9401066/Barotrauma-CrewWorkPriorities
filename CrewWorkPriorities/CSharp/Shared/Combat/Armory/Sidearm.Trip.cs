// 2.22.7 (K4): the sidearm's trips, split from Sidearm.cs (the file limit): the old restock-pass pick (TryStart, with
// <BoardFixes jobswave2> off or the board's jobs off), the fetch, the ammo top-up and the keyholder's hand-over, and their
// settling. The board's grants (Sidearm.Board.cs) run the same Fetch/TopUp/BeginHandover with the lease as the claim.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The sidearm's trips: fetch a weapon, top up its ammo, a keyholder's hand-over, and settling them.</summary>
    internal static partial class Sidearm
    {
        /// <summary>From the bot's restock pass (peace, aboard): fetch a weapon it lacks, or ammo for the one it has.</summary>
        internal static bool TryStart(AIObjectiveManager manager, Character character, float above, double now)
        {
            // 2.22.9 recheck 2 (r2a-2): the old pick only with jobswave2 itself off (board off or isolated: vanilla).
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority || Settings.Priority <= above || !ChoreBoard.OldPick) { return false; }
            Settle(manager, character, now);
            if (HasTrip(character) || MedBrief.StandbyPlace(character) != null) { return false; }
            var arm = ArmOf(character);
            if (arm == null) { return false; }
            if (!Open) { return false; }
            // 2.21: the common part through the roster.
            if (!RosterSweep.Free(character, new FreeNeed(WorkKind.Errand, WorkClass.Support, Settings.Priority, null, FreeFlags.MainSub, FreeClaims.None), "Sidearm.TryStart")) { return false; }
            if (character.CurrentHull == null || !Loadout.OnOwnSub(character)) { return false; }
            if (character.LockHands || character.Inventory is not CharacterInventory inv) { return false; }
            if (Armory.LeftBe(character) != null) { return false; }
            var held = Held(character, arm);
            if (held != null && Wears(character, arm, held)) { return ChoreBoard.Ran(TopUp(manager, character, held, now)); }
            return ChoreBoard.Ran(Fetch(manager, character, arm, inv, held, now) || (held != null && TopUp(manager, character, held, now)));
        }

        /// <summary>
        /// The best loose weapon this bot may fetch itself (not issued, reserved, precious, failed lately or locked to it;
        /// carried in a backpack slot, room for it); <paramref name="pool"/>: the fetchable ones, <paramref name="locked"/>:
        /// those behind a lock it can't open; <paramref name="pistol"/>: only what is worn in peace.
        /// </summary>
        private static Item Choose(Character bot, ArmEntry arm, CharacterInventory inv, double now, bool pistol, out int pool, out int locked)
        {
            Item best = null;
            float bestScore = Useless;
            pool = locked = 0;
            bool armed = pistol && HasLoaded(bot, arm);
            foreach (var item in Armory.LooseWeapons(now))
            {
                if (!Armory.IsLoose(item) || Armory.IsIssued(item) || Reserved(item) || Precious.IsPrecious(item)) { continue; }
                // Carried in a backpack slot, hands free for work.
                if (!item.AllowedSlots.Contains(InvSlotType.Any) || !Sought(bot, arm, item, pistol, armed)) { continue; }
                if (Failed(bot, item, now)) { continue; }
                if (Armory.Rated(arm, item, bot, Settings.Ammo, canFetch: true) is not float score || score <= 0f) { continue; }
                if (Armory.IsLocked(item, bot)) { locked++; continue; }
                pool++;
                if (score <= bestScore || !inv.IsAnySlotAvailable(item)) { continue; }
                best = item;
                bestScore = score;
            }
            return best;
        }

        /// <summary>Fetches the best weapon (<see cref="Seek"/>) when none ahead of the bot wants it; or, off the board, has a keyholder bring a locked one.</summary>
        private static bool Fetch(AIObjectiveManager manager, Character bot, ArmEntry arm, CharacterInventory inv, Item held, double now)
        {
            var best = Seek(bot, arm, inv, held, now, out bool pistol, out int pool, out int locked);
            // Every one of them behind a security lock: a crewmate who can open it brings one over, as in a boarding (2.22.7: on
            // the board the hand-over is its own shared job, Sidearm.Board.cs).
            if (best == null && grantLease == null && pool == 0 && locked > 0 && Pockets.FreeAnySlots(inv) > 0 && Ahead(bot, arm) == 0 && Handover(bot, arm, now, pistol)) { return false; }
            if (best == null)
            {
                if (held == null && short_.Add(bot))
                {
                    string why = pool > 0 ? "背包沒有空位" : locked > 0 ? $"剩下的 {locked} 把都在打不開的櫃子裡（保安/艦長 ID）" : "船上沒有空著的武器";
                    Log.Line($"[CWP 常備] {bot.Name} 沒有常備武器：{why}", Color.Orange);
                }
                return false;
            }
            // Weapons are short: those ahead (lower rank, then better with weapons) get theirs first.
            if (Ahead(bot, arm) >= pool) { return false; }
            short_.Remove(bot);
            var objective = new AIObjectiveGetItem(bot, best, manager, equip: false)
            {
                MustBeSpecificItem = true,
                AllowStealing = false,
                SpeakIfFails = false,
                AllowToFindDivingGear = false
            };
            // 2.22.7 review (jobs-1): refused by the trip table (another job's objective of the type kept): no trip.
            if (!Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Arm, $"常備武器{best.Name}", Settings.Priority, Cond.Peace))) { return false; }
            SetTrip(bot, false, new Job { Objective = objective, Gun = best, Started = now, Origin = (best.ParentInventory as ItemInventory)?.Container });
            Claim(bot, bot, $"拿常備武器@{best.Name}");
            var root = best.RootContainer ?? best;
            string where = root != best ? $"{root.Name} @ {Storage.HullName(root.CurrentHull)}" : Storage.HullName(best.CurrentHull);
            Log.Line($"[CWP 常備] {bot.Name} {(held == null ? "身上沒有武器" : $"平時改帶手槍（{held.Name} 收回軍械庫）")} → 去拿 {best.Name}（{where}，{AmmoText(best, bot)}）", Color.LightBlue);
            string line = held == null ? Lines.Get("combat.sidearm.fetch", "我去拿把[item]帶在身上，以防萬一。", ("item", best.Name))
                : Lines.Get("combat.sidearm.swap", "平時帶[item]就好，[old]我收回軍械庫。", ("item", best.Name), ("old", held.Name));
            Speech.Say(bot, Talk.Chatter, Topic.Armory, line, "cwpsidearm", 300f);
            return true;
        }

        /// <summary>The old pick's hand-over (jobswave2 off): the best locked weapon and the nearest free keyholder for it.</summary>
        private static bool Handover(Character bot, ArmEntry arm, double now, bool pistol)
        {
            Item weapon = null;
            Character keyholder = null;
            float bestScore = Useless;
            bool armed = pistol && HasLoaded(bot, arm);
            foreach (var item in Armory.LooseWeapons(now))
            {
                if (!Armory.IsLoose(item) || Armory.IsIssued(item) || Reserved(item) || Precious.IsPrecious(item)) { continue; }
                if (!item.AllowedSlots.Contains(InvSlotType.Any) || !Armory.IsLocked(item, bot) || !Sought(bot, arm, item, pistol, armed)) { continue; }
                if (Failed(bot, item, now)) { continue; }
                if (Armory.Rated(arm, item, bot, Settings.Ammo, canFetch: true) is not float score || score <= bestScore) { continue; }
                var who = Keyholder(item, bot);
                if (who == null) { continue; }
                weapon = item;
                keyholder = who;
                bestScore = score;
            }
            return weapon != null && BeginHandover(bot, weapon, keyholder, now);
        }

        /// <summary>
        /// <paramref name="keyholder"/> takes <paramref name="weapon"/> from its locked cabinet to <paramref name="bot"/>
        /// (AIObjectiveHandOver). The old hand-over and the board's grant (2.22.7) share it.
        /// </summary>
        private static bool BeginHandover(Character bot, Item weapon, Character keyholder, double now)
        {
            if (keyholder?.AIController is not HumanAIController ai) { return false; }
            var objective = new AIObjectiveHandOver(keyholder, ai.ObjectiveManager, weapon, bot, Settings.Priority);
            // 2.22.7 review (jobs-1): never over another job's live hand-over (vanilla keeps one objective of a type).
            if (Executor.Trips.RefuseUntracked(ai.ObjectiveManager, objective, GearKind.Arm, $"遞交{weapon.Name}", Settings.Priority)) { return false; }
            // V1 grant: the board's grant starts it (Sidearm.Board ActHandover, bound to the lease); the jobswave2=false pick shares it (kept to 2.23)
            ai.ObjectiveManager.AddObjective(objective);
            SetTrip(bot, true, new Job { Objective = objective, Gun = weapon, Keyholder = keyholder, Started = now });
            Claim(bot, keyholder, $"幫{bot.Name}拿武器@{weapon.Name}");
            var root = weapon.RootContainer ?? weapon;
            Log.Line($"[CWP 常備] {bot.Name} 打不開放武器的櫃子 → {keyholder.Name} 有權限，從 {root.Name} @ {Storage.HullName(root.CurrentHull)} 拿 {weapon.Name} 給他（{AmmoText(weapon, bot)}）", Color.LightBlue);
            string line = Lines.Get("combat.sidearm.bring", "[name]，我去[where]拿把[item]給你帶著。", ("name", bot.Name), ("where", root.Name), ("item", weapon.Name));
            Speech.Say(keyholder, Talk.Chatter, Topic.Armory, line, $"cwpsidearmgive{bot.ID}", 300f);
            return true;
        }

        /// <summary>The nearest free crewmate at home (our station joined to the sub included) who can open the cabinet (security, captain), not on an order or another errand.</summary>
        private static Character Keyholder(Item weapon, Character recipient)
        {
            Character best = null;
            float bestDistance = float.MaxValue;
            var need = new FreeNeed(WorkKind.Errand, WorkClass.Support, Settings.Priority, weapon.CurrentHull, FreeFlags.MainSub, FreeClaims.None);
            foreach (var c in Character.CharacterList)
            {
                if (c == recipient || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                // 2.21: the common part through the roster, the weapon's room as the site.
                if (!RosterSweep.Free(c, need, "Sidearm.Keyholder") || c.CurrentHull == null || !Loadout.AtHome(c)) { continue; }
                if (HasTrip(c) || Bringing(c) || Armory.IsLocked(weapon, c)) { continue; }
                float d = Vector2.DistanceSquared(c.WorldPosition, weapon.WorldPosition);
                if (d < bestDistance)
                {
                    best = c;
                    bestDistance = d;
                }
            }
            return best;
        }

        /// <summary>Unarmed crewmates who come first for the weapons left: lower rank, or the same rank and better with weapons.</summary>
        private static int Ahead(Character bot, ArmEntry arm)
        {
            int ahead = 0;
            float skill = bot.GetSkillLevel("weapons".ToIdentifier());
            bool armed = Held(bot, arm) != null;
            foreach (var c in Character.CharacterList)
            {
                if (c == bot || !Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || c.CurrentHull == null || !Loadout.AtHome(c) || HasTrip(c)) { continue; }
                var other = ArmOf(c);
                if (other == null || Held(c, other) is Item its && (Wears(c, other, its) || !armed)) { continue; }
                // 2.25.0: whoever has nothing at all comes before one who changes a rifle for a pistol.
                if (armed && Held(c, other) == null) { ahead++; continue; }
                if (other.Rank < arm.Rank || (other.Rank == arm.Rank && c.GetSkillLevel("weapons".ToIdentifier()) > skill)) { ahead++; }
            }
            return ahead;
        }

        /// <summary>The sidearm loaded from the pockets, and a spare stack fetched if it has none.</summary>
        private static bool TopUp(AIObjectiveManager manager, Character bot, Item weapon, double now)
        {
            if (!TopUpWanted(bot, weapon, now, out var info, out float units)) { return false; }
            var objective = new AIObjectiveGetItem(bot, info.Ammo, manager, equip: false, checkInventory: false)
            {
                ItemCount = 1,
                TakeWholeStack = true,
                AllowStealing = false,
                SpeakIfFails = false,
                AllowToFindDivingGear = false,
                // What it carries counts (vanilla counts through the filter: excluding it would pick up stack after stack).
                ItemFilter = i => Armory.MayFetch(i, info, bot)
            };
            // 2.22.7 review (jobs-1): refused by the trip table: no trip.
            if (!Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Ammo, $"常備彈藥{string.Join("/", info.Ammo)}", Settings.Priority, Cond.Peace))) { return false; }
            SetTrip(bot, false, new Job { Objective = objective, Info = info, UnitsAtStart = units, Started = now });
            Claim(bot, bot, $"拿常備彈藥@{weapon.Name}");
            Log.Line($"[CWP 常備] {bot.Name} 的 {weapon.Name} 備彈 {units:0.#}/{Settings.Ammo} 份 → 去拿彈藥", Color.LightBlue);
            return true;
        }

        /// <summary>
        /// The sidearm needs a spare stack fetched (it is loaded from the pockets first): fewer than &lt;Sidearm ammo&gt; stacks,
        /// not waiting after a fruitless trip, ammo aboard and room for it.
        /// </summary>
        private static bool TopUpWanted(Character bot, Item weapon, double now, out WeaponInfo info, out float units)
        {
            units = 0f;
            var w = Weapons.Get(weapon);
            info = w;
            if (w == null || !w.Ranged || w.Ammo.Length == 0 || bot.Inventory == null) { return false; }
            if (!Armory.IsLoaded(weapon, bot, w) && weapon.OwnInventory != null)
            {
                var ammo = bot.Inventory.FindItem(i => Weapons.IsUsableAmmoFor(i, w) && !Armory.InsideWeapon(i) && weapon.OwnInventory.CanBePut(i), recursive: true);
                if (ammo != null && weapon.OwnInventory.TryPutItem(ammo, bot)) { Log.Line($"[CWP 常備] {bot.Name} 的 {weapon.Name} 裝上 {ammo.Name}", Color.LightGreen); }
            }
            if (Settings.Ammo <= 0) { return false; }
            units = Armory.SpareAmmo(bot, w);
            if (units >= Settings.Ammo || AmmoResting(bot, now)) { return false; }
            return Armory.AmmoSupply(w, bot) > 0f && RoomForAmmo(bot, w);
        }

        /// <summary>A free backpack slot, or a carried stack of that ammo with room for more.</summary>
        internal static bool RoomForAmmo(Character bot, WeaponInfo info)
        {
            var inv = bot.Inventory;
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] != InvSlotType.Any) { continue; }
                var item = inv.GetItemAt(i);
                if (item == null) { return true; }
                if (Weapons.IsAmmoFor(item, info) && inv.HowManyCanBePut(item.Prefab, i, null) > 0) { return true; }
            }
            return Pockets.FreeBagSlots(bot) > 0;
        }

        /// <summary>
        /// The bot's trip is over (done, failed, too long, called away; 2.22.7: or its board lease ended): its weapon locked in
        /// as the sidearm, the weapon passed over for a while, or the ammo retried later; a live board lease let go. 2.22.7 recheck 2
        /// (r2b-1): <paramref name="interrupted"/>: its lease ended for something else (BoardJobs.Interrupted: outranked, an order,
        /// revoked…); the actuator has abandoned the objective by then, so that is not the weapon's fault either.
        /// </summary>
        private static void Settle(AIObjectiveManager manager, Character bot, double now, bool interrupted = false)
        {
            if (TripOf(bot) is not Job job) { return; }
            // A hand-over runs in the keyholder's list.
            if (job.Keyholder != null) { manager = (job.Keyholder.AIController as HumanAIController)?.ObjectiveManager ?? manager; }
            bool running = manager.Objectives.Contains(job.Objective) && !job.Objective.Abandon && !(job.Objective is AIObjectiveHandOver { Done: true });
            // 2.26.2: held, or a player is at its gear: called off like an interruption, also what somebody else is bringing it.
            // A personal, elective fetch must not hold the only medic's lease while the standby objective
            // physically keeps the medic at the bed. Do not recall a keyholder bringing equipment to them.
            if (running && job.Keyholder == null && MedBrief.StandbyPlace(bot) != null)
            {
                bool acquired = job.Gun != null ? job.Gun.GetRootInventoryOwner() == bot
                    : Armory.SpareAmmo(bot, job.Info) > job.UnitsAtStart;
                if (!job.Objective.IsCompleted) { Executor.Trips.Drop(manager, job.Objective, TripEnd.Preempted, "醫療待命"); }
                if (!acquired)
                {
                    ClearTrip(bot);
                    LetGo(job, "醫療待命", done: false);
                    return;
                }
                // A pickup on the very same tick still gets the normal lock and storage bookkeeping below.
                running = false;
            }
            if (running && Armory.LeftBe(bot) != null) { job.Lapsed = true; }
            if (running && now - job.Started < JobTimeout && !job.Lapsed) { return; }
            // 2.21: a lapsed lease (at something else all the while) calls it off like an interruption, not the weapon's fault.
            bool lapsed = running && job.Lapsed && now - job.Started < JobTimeout;
            bool timedOut = running && !lapsed;
            if (running) { Executor.Trips.Drop(manager, job.Objective, lapsed ? TripEnd.Preempted : TripEnd.TimedOut, lapsed ? Armory.LeftBe(bot) ?? "常備武器：一直在做別的，租約逾時" : $"常備武器 {JobTimeout:0} 秒還沒拿到"); }
            ClearTrip(bot);
            LetGo(job, "常備武器結束", done: job.Gun != null ? job.Gun.GetRootInventoryOwner() == bot : Armory.SpareAmmo(bot, job.Info) > job.UnitsAtStart);
            if (job.Gun != null)
            {
                if (job.Gun.GetRootInventoryOwner() == bot)
                {
                    if (ArmOf(bot) is ArmEntry arm && LockOf(bot) != job.Gun && Usable(bot, arm, job.Gun) != null) { SetLock(bot, job.Gun, "剛去拿的"); }
                    Log.Line($"[CWP 常備] {bot.Name} 帶上 {job.Gun.Name}{(job.Keyholder != null ? $"（{job.Keyholder.Name} 拿給他）" : "")}（{AmmoText(job.Gun, bot)}）", Color.LightGreen);
                    // 2.26.2: the one it wore, and its rounds, stay in the cabinet this one came from.
                    if (job.Keyholder == null) { Armory.LeaveHere(bot, job.Origin, job.Gun); }
                    return;
                }
                // Interrupted by something more urgent (peace over, a crisis): not the weapon's fault.
                if ((!job.Objective.Abandon || interrupted) && !timedOut) { return; }
                MarkFailed(bot, job.Gun, now);
                Log.Line($"[CWP 常備] {bot.Name} 沒拿到 {job.Gun.Name}（路線不通或被拿走）→ 先找別把", Color.Orange);
                return;
            }
            float units = Armory.SpareAmmo(bot, job.Info);
            if (units <= job.UnitsAtStart) { MarkAmmoRetry(bot, now); }
            else { Log.Line($"[CWP 常備] {bot.Name} 備彈補到 {units:0.#} 份", Color.LightGreen); }
        }

        /// <summary>2.21: the job just set for <paramref name="bot"/> as an Errand lease of whoever does it (a hand-over: the keyholder).</summary>
        private static void Claim(Character bot, Character doer, string label)
        {
            var job = TripOf(bot);
            // 2.22.7: a board grant is the job's lease (Sidearm.Board.cs); only the old pick claims an errand.
            if (grantLease != null)
            {
                job.Lease = grantLease;
                return;
            }
            // R36 kept jobswave2 2.22.10
            RosterSweep.Claim(doer, ErrandSource.Sidearm, bot.ID, label, "Sidearm", WorkClass.Support, null, job.Objective,
                held: () => TripOf(bot) == job, lapse: () => job.Lapsed = true);
        }
    }
}
