using Barotrauma;
using Barotrauma.Items.Components;
using System;

namespace CrewWorkPriorities
{
    /// <summary>Vanilla methods changed for the order: its objective, moving in combat, what players drop.</summary>
    internal static partial class Escort
    {
        /// <summary>The escort order has no vanilla objective: build ours (on clients too, so no error is logged).</summary>
        public static bool CreateObjectivePrefix(AIObjectiveManager __instance, Order order, float priorityModifier, Character ___character, ref AIObjective __result)
        {
            try
            {
                if (order == null || order.IsDismissal) { return true; }
                if (order.Identifier == Mining.OrderId)
                {
                    __result = ___character == null ? null : Mining.Create(___character, __instance, order, priorityModifier);
                    return false;
                }
                if (order.Identifier == Haul.OrderId)
                {
                    __result = ___character == null || order.TargetEntity is not Item ? null : Haul.Create(___character, __instance, order, priorityModifier);
                    return false;
                }
                if (order.Identifier == SiteWork.OrderId)
                {
                    __result = ___character == null ? null : SiteWork.Create(___character, __instance, order, priorityModifier);
                    return false;
                }
                if (order.Identifier != OrderId) { return true; }
                var giver = order.OrderGiver;
                if (___character == null || giver == ___character)
                {
                    __result = null;
                    return false;
                }
                // No giver: a campaign save restored the order before the player spawned; the objective finds them later.
                __result = new AIObjectiveEscort(___character, __instance, giver, order.Option, priorityModifier);
                return false;
            }
            catch (Exception e)
            {
                ModLog.Error("Escort.CreateObjective", e);
                return true;
            }
        }

        /// <summary>
        /// Like vanilla followers, an escort fights back while keeping up with its charge instead of chasing or fleeing:
        /// only a guard engaging a threat within the leash moves on its own terms. Retreating (no weapon) stays vanilla.
        /// </summary>
        public static bool CombatMovePrefix(AIObjectiveCombat __instance, float deltaTime)
        {
            try
            {
                if (!Config.IsAuthority || !Config.Enabled || !Settings.Enabled) { return true; }
                if (__instance.Mode == AIObjectiveCombat.CombatMode.Retreat) { return true; }
                var enemy = __instance.Enemy;
                var bot = __instance.character;
                if (enemy == null || enemy.IsPlayer || bot == null || !Sides.IsCrew(bot)) { return true; }
                var escort = Of(bot);
                // Aboard (gathering at the airlock) the crew fights intruders as usual.
                // In the field; or still out in the water while the charge is going (or gone) back in: keep up with them.
                if (escort == null || escort.Charge == null || escort.Charge == enemy) { return true; }
                // 2.22.6.1 H8 (<CombatFixes combataside>): out of the charge's line of fire first; vanilla still fires (OperateWeapon ran before Move).
                if (Fixes.CombatAside.On && escort.AsideInFight(deltaTime))
                {
                    __instance.isMoving = true;
                    return false;
                }
                if (!escort.InField && !(bot.CurrentHull == null && (escort.IsOut || escort.Returning))) { return true; }
                if (escort.InField && escort.Role == EscortRole.Guard && __instance.Mode == AIObjectiveCombat.CombatMode.Offensive && escort.WithinLeash(enemy))
                {
                    return !escort.CombatStation(__instance, enemy, deltaTime);
                }
                var follow = escort.FollowForCombat();
                if (follow == null) { return true; }
                if (!follow.IsCloseEnough) { __instance.isMoving = true; }
                follow.FaceTargetOnCompleted = false;
                follow.ForceAct(deltaTime);
                if (!bot.AnimController.InWater && __instance.IsEnemyClose(300f) && bot.AIController is HumanAIController ai)
                {
                    ai.FaceTarget(enemy);
                    ai.AutoFaceMovement = false;
                    if (!follow.ShouldRun(true)) { __instance.ForceWalkTemporarily = true; }
                }
                return false;
            }
            catch (Exception e)
            {
                ModLog.Error("Escort.CombatMove", e);
                return true;
            }
        }

        /// <summary>Notes whether the item leaves the player's own inventory (the drop itself clears that).</summary>
        public static void DropPrefix(Item __instance, Character dropper, out bool __state)
        {
            __state = false;
            try
            {
                if (!Config.IsAuthority || __instance == null || dropper == null || dropper.IsBot || __instance.Removed) { return; }
                // 2.26.2: out of a bot's pockets by a player's hand (vanilla drops it first, then puts it where he drags it).
                if (Config.Enabled) { Ownership.NoteDressing(__instance, __instance.GetRootInventoryOwner() as Character, dropper); }
                // Thrown flares, glowsticks, grenades are put to use, not handed over.
                if (__instance.GetComponent<Throwable>() != null) { return; }
                __state = __instance.GetRootInventoryOwner() == dropper;
            }
            catch (Exception e) { ModLog.Error("Escort.Drop", e); }
        }

        /// <summary>
        /// The player dropped something on the ground (not just moved it between containers) while out with a helper:
        /// the helper may pick it up and carry it home.
        /// </summary>
        public static void DropPostfix(Item __instance, Character dropper, bool __state)
        {
            try
            {
                if (!__state || __instance.Removed || __instance.ParentInventory != null || !IsAway(dropper)) { return; }
                foreach (var c in Character.CharacterList)
                {
                    if (!c.IsBot || c.Removed || c.IsDead) { continue; }
                    if (Of(c) is AIObjectiveEscort escort && escort.Charge == dropper && escort.Role == EscortRole.Assist)
                    {
                        dropped[__instance] = (dropper, GameClock.Now);
                        return;
                    }
                }
            }
            catch (Exception e) { ModLog.Error("Escort.Drop", e); }
        }

        /// <summary>
        /// Vanilla treats any order as "busy with an order" (bots then walk through burning or flooded rooms on their own
        /// work, don't come to help a crewmate under attack, never pause). An escort waiting aboard isn't.
        /// </summary>
        public static void HasOrdersPostfix(AIObjectiveManager __instance, ref bool __result)
        {
            try
            {
                if (__result && Config.IsAuthority && !HasActiveOrders(__instance)) { __result = false; }
            }
            catch (Exception e) { ModLog.Error("Escort.HasOrders", e); }
        }

        /// <summary>What the order hook's prefix hands its postfix: the escort order before, and whether our line answers.</summary>
        public struct OrderState
        {
            /// <summary>The escort order the bot had before (null: none).</summary>
            public AIObjectiveEscort Escort;
            /// <summary>2.25.1: the player whose order the bot followed before (null: none).</summary>
            public Character By;
            /// <summary>Minds turned vanilla's line off: ours answers in the postfix.</summary>
            public bool Ack;
        }

        /// <summary>
        /// 2.22.2 M4 (SPEC-2.22.2 §4 M4, "OrderHook"): the one prefix of AIObjectiveManager.SetOrder(Order, bool)
        /// (ds_all.cs 87511 @ v1.15.40.0). Escort (normal priority) and Minds (Last) patched it; Harmony ran Escort's prefix
        /// first, then Minds' (its speak=false), and the postfixes in the same order. So does this.
        /// </summary>
        public static void SetOrderPrefix(AIObjectiveManager __instance, Character ___character, ref bool speak, out OrderState __state)
        {
            EscortBefore(__instance, out __state.Escort);
            __state.By = OrderedBy(___character);
            Minds.SetOrderPrefix(__instance, ___character, ref speak, out __state.Ack);
        }

        /// <summary>
        /// The order hook's postfix: the dismissal check, then the in-character answer, then the event (OrderChanged, the bot's
        /// id and room) that marks the board's orders dirty.
        /// </summary>
        public static void SetOrderPostfix(AIObjectiveManager __instance, Character ___character, Order order, AIObjective __result, OrderState __state)
        {
            EscortAfter(__instance, ___character, __state.Escort, order);
            Minds.SetOrderPostfix(__instance, ___character, order, __result, __state.Ack);
            TellTaken(___character, __state.By);
            if (___character != null && Config.IsAuthority) { ShipEvents.Publish(ShipEventKind.OrderChanged, ___character.ID, ___character.CurrentHull?.ID ?? 0); }
        }

        /// <summary>Vanilla clears every order only for a dismissal without an option. An automatic guard has no order icon.</summary>
        internal static bool DismissAutomatic(bool fromPlayer, bool dismissal, bool emptyOption, bool carrying) =>
            fromPlayer && dismissal && emptyOption && !carrying;

        /// <summary>Before the bot's orders change: the escort order it has now (to tell a dismissal afterwards).</summary>
        private static void EscortBefore(AIObjectiveManager __instance, out AIObjectiveEscort __state)
        {
            __state = null;
            try
            {
                if (Config.IsAuthority && Config.Enabled) { __state = Of(__instance); }
            }
            catch (Exception e) { ModLog.Error("Escort.SetOrder", e); }
        }

        /// <summary>
        /// After the orders changed: the escort order is gone (dismissed, or replaced by "dismiss all") and no other order
        /// took its place, with the bot still away (in the water, a wreck, a ruin…): it comes aboard at once. Vanilla's idle
        /// doesn't leave a wreck or ruin, so it stood there for minutes (2.20.5: 2 and 6 minutes, at 20 % air). Never from
        /// our own shuttle or drone out on a trip (<see cref="IsOwnVessel"/>): it would swim off mid-trip.
        /// </summary>
        private static void EscortAfter(AIObjectiveManager __instance, Character ___character, AIObjectiveEscort __state, Order order)
        {
            try
            {
                var bot = ___character;
                if (!Config.IsAuthority || !Config.Enabled || !Config.IsManagedBot(bot)) { return; }
                var active = Of(__instance);
                if (active?.Charge is Character leader) { Mine.declined.Remove((bot, leader)); }
                if (active != null) { return; }
                if (__state == null)
                {
                    if (order != null && sorties.TryGetValue(bot, out var automatic) &&
                        DismissAutomatic(Players.Is(order.OrderGiver), order.IsDismissal, order.Option == Identifier.Empty, CarryingPatient(automatic)))
                    {
                        if (!Gone(automatic.Charge) && IsAway(automatic.Charge)) { Mine.declined.Add((bot, automatic.Charge)); }
                        StopSortie(automatic, __instance, "有別的指令", ordered: true, returnHome: Settings.DismissHome);
                    }
                    return;
                }
                var charge = __state.Charge;
                if (order?.IsDismissal == true && Players.Is(order.OrderGiver) && !Gone(charge) && IsAway(charge))
                {
                    Mine.declined.Add((bot, charge));
                }
                if (!Settings.Enabled || !Settings.DismissHome || HasActiveOrders(__instance)) { return; }
                string where = bot.CurrentHull == null ? "在船外" : $"在{bot.Submarine?.Info?.Name ?? "別的地點"}";
                ReturnIfFree(bot, __instance, $"被解除陪同（{where}）");
            }
            catch (Exception e) { ModLog.Error("Escort.SetOrder", e); }
        }
    }
}
