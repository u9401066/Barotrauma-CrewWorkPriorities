using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The physics of dragging somebody (also used aboard and by escorts).</summary>
    internal static partial class OutsideRescue
    {
        /// <summary>
        /// Prefix of Ragdoll.SimplePhysicsEnabled's setter. Far from every player (20 m indoors, 100 m outside) vanilla
        /// puts a bot into simple physics, and there its animation ends before DragCharacter: whoever it drags isn't
        /// pulled at all and sinks. A bot of ours with somebody unconscious in tow stays out of it (with &lt;OutsideRescue
        /// fullphysics&gt;; with &lt;Surgery fullphysics&gt; only while it drags someone to a treatment bed).
        /// </summary>
        public static void SimplePhysicsPrefix(Ragdoll __instance, ref bool value)
        {
            if (!value || !Config.Enabled || !Config.IsAuthority) { return; }
            var bot = __instance.character;
            if (bot?.SelectedCharacter is not Character body || !body.IsHuman || !Players.Helpless(body) || !bot.IsBot || !Config.IsManagedBot(bot)) { return; }
            // <Surgery fullphysics> only for its own drags (no Neurotrauma: no beds, nothing changes).
            bool any = Settings.Enabled && Settings.FullPhysics;
            bool toBed = Surgery.Settings.FullPhysics && Surgery.Active && Surgery.JobOf(body) is Surgery.Job job && job.Carrier == bot;
            if (any || toBed) { value = false; }
        }

        /// <summary>Behind the one towing, in the direction they swim (m).</summary>
        private const float GripBehind = 0.4f;
        private const float GripForce = 5000f;

        /// <summary>
        /// Postfix of HumanoidAnimController.DragCharacter: swimming, vanilla pulls one forearm only and slows down whoever
        /// drags by how far off the body is (half speed at 1 m, none at 1.5 m). On a ladder it also pulls the torso next
        /// to them; under water the same is done here, just behind them (out of a wreck and home: 55-72 s, with vanilla's
        /// hold 82-108 s). Bots of ours with somebody unconscious only.
        /// </summary>
        public static void DragPostfix(HumanoidAnimController __instance, Character target)
        {
            try
            {
                var bot = __instance.character;
                if (!Settings.Enabled || !Settings.Grip || !Config.Enabled || !Config.IsAuthority || target == null || bot == null || !bot.IsBot || bot.SelectedCharacter != target ||
                    !target.IsHuman || !Players.Helpless(target) || !__instance.InWater || bot.IsClimbing || !Config.IsManagedBot(bot)) { return; }
                var mine = __instance.GetLimb(LimbType.Torso);
                var torso = target.AnimController.GetLimb(LimbType.Torso) ?? target.AnimController.MainLimb;
                if (mine == null || torso == null || torso.IsSevered) { return; }
                Vector2 velocity = __instance.Collider.LinearVelocity;
                Vector2 behind = velocity.LengthSquared() > 0.09f ? -Vector2.Normalize(velocity) : new Vector2(-__instance.Dir, 0f);
                torso.PullJointEnabled = true;
                torso.PullJointWorldAnchorB = Submarine.GetRelativeSimPosition(mine.SimPosition + behind * GripBehind, target.Submarine, bot.Submarine);
                torso.PullJointMaxForce = GripForce;
            }
            catch (Exception e) { ModLog.Error("OutsideRescue.Drag", e); }
        }
    }
}
