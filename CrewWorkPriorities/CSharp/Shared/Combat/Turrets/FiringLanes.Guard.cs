using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
#if SERVER
using System.Linq;
using Barotrauma.Networking;
#endif

namespace CrewWorkPriorities
{
    /// <summary>
    /// The shot guard (2.22.0.2): a turret shot of ours is held at the launch when one of our crew is in front of the
    /// muzzle. Vanilla's Turret.TryLaunch is where every shot leaves on the server (a client never launches: it returns
    /// before anything is spent and is told of the shot by the server's event), so holding it there spends no ammo and no
    /// power and sends nothing; the charge keeps building, and the next try after the lane clears fires.
    /// A player's shot (&lt;CombatFixes playerguard&gt;): the player is told who is in front of which turret. A managed bot's
    /// (turretlane): the close-combat gate (<see cref="CloseCombat.TurretCanShootPostfix"/>) looks at the line from the turret
    /// to the target's centre when vanilla decides; this looks at the barrel as it is when the round leaves.
    /// </summary>
    internal static partial class FiringLanes
    {
        /// <summary>A held turret's answer is reused this long (s): TryLaunch is asked every frame while the trigger is held.</summary>
        private const double HoldCache = 0.1;
        /// <summary>The player is told at most this often (s).</summary>
        private const double TellPlayer = 4.0;
        /// <summary>The journal line per turret at most this often (s).</summary>
        private const double HoldNote = 15.0;

        private static readonly Dictionary<Turret, (double At, Character Near, float Along)> holdCache = new Dictionary<Turret, (double, Character, float)>();
        private static readonly Dictionary<Character, double> told = new Dictionary<Character, double>();
        private static readonly HashSet<Character> toldHow = new HashSet<Character>();
        private static readonly Dictionary<Item, double> holdNoted = new Dictionary<Item, double>();
        private static int heldPlayer, heldBot;

        private static void ResetGuard()
        {
            holdCache.Clear();
            told.Clear();
            toldHow.Clear();
            holdNoted.Clear();
            heldPlayer = heldBot = 0;
        }

        /// <summary>
        /// Prefix of Turret.TryLaunch(deltaTime, character, ignorePower): false holds the shot (the result false, as vanilla's
        /// own "not ready"). Only when vanilla would fire now (charged, reloaded); a turret on auto-operate (no user) is vanilla's.
        /// </summary>
        public static bool TryLaunchPrefix(Turret __instance, Character character, ref bool __result, ref bool ___tryingToCharge)
        {
            try
            {
                if (!Config.IsAuthority || !Config.Enabled || __instance?.Item == null) { return true; }
                var shooter = character ?? (__instance.IsBeingActivelyUsed ? __instance.User : null);
                if (shooter == null || shooter.Removed || !shooter.OnOurTeam()) { return true; }
                bool player = shooter.IsPlayer;
                if (player ? !Fixes.PlayerGuard.On : !(Fixes.TurretLane.On && Config.IsManagedBot(shooter))) { return true; }
                // Not ready yet: vanilla only charges and says no.
                if (__instance.reload > 0f || __instance.currentChargeTime < __instance.CurrentMaxChargeTime) { return true; }
                var near = InShot(__instance, shooter, out float along);
                if (near == null) { return true; }
                ___tryingToCharge = true;
                __result = false;
                Held(__instance, shooter, near, along, player);
                return false;
            }
            catch (Exception e)
            {
                ModLog.Error("FiringLanes.TryLaunch", e);
                return true;
            }
        }

        /// <summary>
        /// The nearest of ours in the cone the round would leave in now: the turret's centre along the firing direction, the
        /// round's whole travel (a hitscan beam that misses flies on), <see cref="Fixes.LaneWidth"/> plus the round's collider
        /// and blast wide, widening by the spread; tested against every limb's physics capsule. <paramref name="along"/>: how
        /// far from the turret (px).
        /// </summary>
        private static Character InShot(Turret gun, Character shooter, out float along)
        {
            double now = Timing.TotalTime;
            if (holdCache.TryGetValue(gun, out var cached) && now - cached.At < HoldCache)
            {
                along = cached.Along;
                return cached.Near;
            }
            float travel = TravelOf(gun, out float half);
            var lane = Build(gun, shooter, travel, half);
            Character best = null;
            along = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (!AtRisk(c, shooter) || !lane.Holds(c, out float at)) { continue; }
                if (at < along)
                {
                    along = at;
                    best = c;
                }
            }
            if (holdCache.Count > 32) { holdCache.Clear(); }
            holdCache[gun] = (now, best, along);
            return best;
        }

        /// <summary>A held shot: counted, journalled per turret, and a player told who is in front of the muzzle.</summary>
        private static void Held(Turret gun, Character shooter, Character near, float along, bool player)
        {
            double now = Timing.TotalTime;
            string metres = Metres(Math.Max(along, 0f));
            if (player) { heldPlayer++; } else { heldBot++; }
            Audit.Count(Mechanism, player ? "擋下玩家的砲" : "擋下 bot 的砲");
            if (!holdNoted.TryGetValue(gun.Item, out double noted) || now - noted >= HoldNote)
            {
                holdNoted[gun.Item] = now;
                Journal.Note(Tag, $"{(player ? "玩家" : "bot 砲手")} {shooter.Name} @ {gun.Item.Name}：{near.Name}{(near.IsIncapacitated ? "（倒著）" : "")} 在砲口前 {metres} 公尺 → 這一砲不發，" +
                    $"射線清了就照開（{(player ? "playerguard" : "turretlane")}；本回合擋下玩家 {heldPlayer} 砲、bot {heldBot} 砲）", always: true);
            }
            if (!player || (told.TryGetValue(shooter, out double at) && now - at < TellPlayer)) { return; }
            told[shooter] = now;
            string text = Lines.Get("combat.guard.player", "[name]在[turret]的砲口前（約 [m] 公尺），這一砲先不發；射線清了就能開火。",
                ("name", near.DisplayName), ("turret", gun.Item.Name), ("m", metres));
            if (toldHow.Add(shooter))
            {
                text += " " + Lines.Get("combat.guard.howto", "（CWP 防誤傷；要照樣開砲，把 priorities.xml 的 <CombatFixes playerguard> 設成 false。）");
            }
            TellPlayerText(shooter, text);
        }

        /// <summary>A line to one player: a server message to that client (MP), the console in single player.</summary>
        private static void TellPlayerText(Character player, string text)
        {
#if SERVER
            var client = GameMain.Server?.ConnectedClients?.FirstOrDefault(c => c.Character == player);
            if (client != null)
            {
                GameMain.Server.SendDirectChatMessage($"[CWP] {text}", client, ChatMessageType.Server);
                return;
            }
#endif
            DebugConsole.NewMessage($"[CWP {Tag}] → {player.Name}：{text}", Color.Orange);
        }
    }
}
