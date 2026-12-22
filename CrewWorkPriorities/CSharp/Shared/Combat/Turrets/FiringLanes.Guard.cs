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
        /// <summary>2.25.1: a player in front of the muzzle at most this often (s).</summary>
        private const double TellInLane = 15.0;
        /// <summary>The journal line per turret at most this often (s).</summary>
        private const double HoldNote = 15.0;

        /// <summary>
        /// Each turret's last answer: when, who (null: nobody), how far along from the muzzle, how far off the axis (px) and the
        /// lane's axis point nearest them (2.22.8 K5, FIXPLAN-1218 8C-1/8C-3: the wall test and the held shot's line read it).
        /// </summary>
        private static readonly Dictionary<Turret, Hold> holdCache = new Dictionary<Turret, Hold>();
        private static readonly Dictionary<Character, double> told = new Dictionary<Character, double>();
        private static readonly Dictionary<Item, double> holdNoted = new Dictionary<Item, double>();
        /// <summary>2.22.6.1 H5: each turret's last held try (one press: tries within <see cref="PressGap"/> s of each other).</summary>
        private static readonly Dictionary<Turret, double> lastHeld = new Dictionary<Turret, double>();
        /// <summary>2.22.6.1 H5 (laneshoo): when each bot was last told to get out of a lane.</summary>
        private static readonly Dictionary<Character, double> shooed = new Dictionary<Character, double>();
        /// <summary>Held trigger presses this round (2.22.6 counted every frame of a held trigger).</summary>
        private static int heldPlayer, heldBot;
        /// <summary>Held tries further apart than this (s) are two presses (TryLaunch is asked every frame while held).</summary>
        private const double PressGap = 0.5;

        private static void ResetGuard()
        {
            holdCache.Clear();
            told.Clear();
            holdNoted.Clear();
            lastHeld.Clear();
            shooed.Clear();
            gateCache.Clear();
            heldPlayer = heldBot = 0;
        }

        /// <summary>2.22.6.1 H5 (laneshoo): a shot of this turret was held within <see cref="FireMemory"/> s (its lane stays in use).</summary>
        private static bool HeldLately(Turret gun) =>
            Fixes.LaneShoo.On && lastHeld.TryGetValue(gun, out double at) && Timing.TotalTime - at < FireMemory;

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
                if (shooter == null || shooter.Removed || !Sides.IsCrew(shooter)) { return true; }
                bool player = shooter.IsPlayer;
                if (player ? !Fixes.LanePlayers.On : !Config.IsManagedBot(shooter)) { return true; }
                // Not ready yet: vanilla only charges and says no.
                if (__instance.reload > 0f || __instance.currentChargeTime < __instance.CurrentMaxChargeTime) { return true; }
                var hold = InShot(__instance, shooter);
                if (hold.Near == null) { return true; }
                ___tryingToCharge = true;
                __result = false;
                Held(__instance, shooter, hold, player);
                return false;
            }
            catch (Exception e)
            {
                ModLog.Error("FiringLanes.TryLaunch", e);
                return true;
            }
        }

        /// <summary>Postfix of Turret.TryLaunch: a round really left (ours or an enemy vessel's): the fight's counts and "under fire" (2.25.2, Gunnery.Launched).</summary>
        public static void TryLaunchPostfix(Turret __instance, bool __result)
        {
            if (!__result || !Config.IsAuthority || !Config.Enabled) { return; }
            try { Gunnery.Launched(__instance); }
            catch (Exception e) { ModLog.Error("FiringLanes.Launched", e); }
        }

        /// <summary>
        /// The nearest of ours in the cone the round would leave in now: the turret's centre along the firing direction, the
        /// round's whole travel (a hitscan beam that misses flies on), <see cref="Fixes.LaneWidth"/> plus the round's collider
        /// and blast wide, widening by the spread; tested against every limb's physics capsule. <see cref="Hold.Along"/>: how
        /// far from the turret (px). 2.22.6.1 H5 (muzzlefrom): from where the round leaves, behind it only within the blast.
        /// 2.22.8 K5 (8C-3): also how far off the axis and the axis point nearest them (<see cref="Hold.Toward"/>).
        /// </summary>
        private static Hold InShot(Turret gun, Character shooter)
        {
            double now = Timing.TotalTime;
            if (holdCache.TryGetValue(gun, out var cached) && now - cached.At < HoldCache) { return cached; }
            float travel = TravelOf(gun, out float half);
            var lane = Build(gun, shooter, travel, half);
            var best = new Hold { At = now, Along = float.MaxValue };
            foreach (var c in Character.CharacterList)
            {
                // 2.22.6.1 H5 (lanewall): out of its room but behind an intact wall from the lane: not at risk.
                var toward = lane.Nearest(c.WorldPosition);
                if (!AtRisk(c, shooter, toward) || !lane.Holds(c, out float at)) { continue; }
                if (at < best.Along)
                {
                    best.Along = at;
                    best.Near = c;
                    best.Toward = toward;
                    best.Side = Vector2.Distance(c.WorldPosition, toward);
                }
            }
            if (holdCache.Count > 32) { holdCache.Clear(); }
            holdCache[gun] = best;
            return best;
        }

        /// <summary>
        /// A held shot: counted (2.22.6.1 H5: once per trigger press, not per frame), journalled per turret, a managed bot in
        /// the way told to move (laneshoo, <see cref="Shoo"/>), and a player told who is in front of the muzzle.
        /// </summary>
        private static void Held(Turret gun, Character shooter, in Hold hold, bool player)
        {
            double now = Timing.TotalTime;
            var near = hold.Near;
            float along = hold.Along;
            // 2.22.6.1 H5 (muzzlefrom): along is from the muzzle; behind it (a blast round) is said so, not clamped to 0.
            bool behind = Fixes.MuzzleFrom.On && along < 0f;
            string metres = Metres(Math.Abs(behind ? along : Math.Max(along, 0f)));
            bool press = !lastHeld.TryGetValue(gun, out double lastTry) || now - lastTry > PressGap;
            lastHeld[gun] = now;
            if (press)
            {
                if (player) { heldPlayer++; } else { heldBot++; }
                Audit.Count(Mechanism, player ? "擋下玩家的砲" : "擋下 bot 的砲");
            }
            // 2.22.6.1 review: the shoo is the crew check's move made at once (muzzlelanes is retired in 2.22.9, always on).
            if (Fixes.LaneShoo.On && Config.IsManagedBot(near) && !near.IsIncapacitated) { Shoo(near, gun, shooter, player, hold.Toward, now); }
            if (!holdNoted.TryGetValue(gun.Item, out double noted) || now - noted >= HoldNote)
            {
                holdNoted[gun.Item] = now;
                // 2.22.8 K5 (FIXPLAN-1218 8C-3, wording only): along from the muzzle and off the axis, the blocker's room and why
                // a round reaches it (no room / out of its room's rectangle / aboard the enemy vessel / a room open to the sea).
                Journal.Note(Tag, $"{(player ? "玩家" : "bot 砲手")} {shooter.Name} @ {gun.Item.Name}：{near.Name}{(near.IsIncapacitated ? "（倒著）" : "")} 在砲口{(behind ? "後" : "前")} {metres} 公尺、" +
                    $"偏 {Metres(hold.Side)} 公尺（{WhyExposed(near, shooter)}）→ 這一砲不發，射線清了就照開（{(player ? "playerguard" : "turretlane")}；" +
                    $"本回合擋下玩家 {heldPlayer} 次扳機、bot {heldBot} 次，按一次扳機算一次）", always: true);
            }
            if (Players.Present(near) && (!told.TryGetValue(near, out double warned) || now - warned >= TellInLane))
            {
                // 2.25.1: the player in the way hears it himself (only bots were told to move).
                told[near] = now;
                TellPlayerText(near, Lines.Get("combat.guard.inlane", "[shooter]要用[turret]開砲，你在砲口前，讓開一下！", ("shooter", shooter.DisplayName), ("turret", gun.Item.Name)));
            }
            if (!player || (told.TryGetValue(shooter, out double at) && now - at < TellPlayer)) { return; }
            told[shooter] = now;
            string text = behind
                ? Lines.Get("combat.guard.player.behind", "[name]在[turret]的砲口後方（約 [m] 公尺，在砲彈的爆炸範圍內），這一砲先不發；射線清了就能開火。",
                    ("name", near.DisplayName), ("turret", gun.Item.Name), ("m", metres))
                : Lines.Get("combat.guard.player", "[name]在[turret]的砲口前（約 [m] 公尺），這一砲先不發；射線清了就能開火。",
                    ("name", near.DisplayName), ("turret", gun.Item.Name), ("m", metres));
            // 2.22.9: playerguard is retired (no switch turns the guard off), so the "set playerguard to false" hint is no longer said.
            TellPlayerText(shooter, text);
        }

        /// <summary>
        /// 2.22.6.1 H5 (laneshoo): the managed bot whose limbs hold a shot is told now, not at the crew check's next look
        /// (on 12-18 none of the 50 s a welder held the player's pulse laser had a line for her): one journal line and, at a
        /// player's turret, one radio line per bot and <see cref="SayAgain"/> s; it plans its way again, and out in the water
        /// it comes in unless it is out there for a reason (<see cref="Busy"/>), as <see cref="Tick"/> does.
        /// </summary>
        private static void Shoo(Character bot, Turret gun, Character shooter, bool player, Vector2 toward, double now)
        {
            var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null) { return; }
            // 2.22.8 K5 (FIXPLAN-1218 8C-1's remainder, <CombatFixes lanewall>): out in the water as seen from this lane, so a
            // bot behind an intact wall section (a welder in a breach) is not sent home; off: its room's rectangle alone.
            bool home = (Fixes.LaneWall.On ? Exposed(bot, toward) : Exposed(bot)) && !Busy(manager, bot);
            if (!shooed.TryGetValue(bot, out double said) || now - said >= SayAgain)
            {
                shooed[bot] = now;
                Audit.Count(Mechanism, "叫擋砲的人讓開");
                Journal.Note(Tag, $"{bot.Name} 擋住 {gun.Item.Name}（{shooter.Name} {(player ? "玩家" : "bot")}在開砲）→ 叫他讓開、改走射線外的路{(home ? "、回船內" : "")}（laneshoo）", always: true);
                if (player)
                {
                    Speech.Say(bot, Talk.Alert, Topic.FriendlyFire, Lines.Get("combat.lane.move", "[player]，我擋到你的砲口了，馬上讓開！", ("player", shooter.Name)),
                        $"cwplanemove{bot.ID}", SayAgain);
                }
            }
            if (bot.AIController is HumanAIController ai && ai.PathSteering?.CurrentPath is SteeringPath path && !path.Finished &&
                (!replanned.TryGetValue(bot, out double last) || now - last >= Replan))
            {
                replanned[bot] = now;
                ai.PathSteering.ResetPath();
            }
            if (home) { Stranded.SendHome(manager, bot, $"擋住 {gun.Item.Name} 的射線（laneshoo）", Lines.Get("combat.lane.back", "我在砲口前面，先回船內！")); }
        }

        /// <summary>2.22.8 K5 (FIXPLAN-1218 8C-1/8C-3): one turret's guard answer, kept <see cref="HoldCache"/> s (a struct: no allocation per frame).</summary>
        private struct Hold
        {
            /// <summary>When it was worked out (game seconds).</summary>
            public double At;
            /// <summary>The nearest of ours in the lane (null: nobody).</summary>
            public Character Near;
            /// <summary>How far along from the muzzle (px; negative behind it).</summary>
            public float Along;
            /// <summary>How far the blocker's centre is off the lane's axis (px).</summary>
            public float Side;
            /// <summary>The lane's axis point nearest the blocker (the wall test looks from there).</summary>
            public Vector2 Toward;
        }

        /// <summary>
        /// 2.22.8 K5 (FIXPLAN-1218 8C-3, wording): why a round of ours reaches <paramref name="c"/>, with its room: no room
        /// (out in the water), aboard the enemy vessel, out of its room's rectangle (vanilla keeps the room within 1.5 m of a
        /// gap, Ragdoll.FindHull) by how far, or a room open to the sea. Only for the held shot's journal line.
        /// </summary>
        private static string WhyExposed(Character c, Character gunner)
        {
            var hull = c.CurrentHull;
            if (hull == null) { return "在水中，不在任何房間"; }
            string room = HullChart.RoomName(hull);
            if (c.Submarine != null && c.Submarine != gunner?.Submarine && Sides.IsEnemyVessel(c.Submarine)) { return $"在敵船的{room}"; }
            var rect = hull.WorldRect;
            var p = c.WorldPosition;
            float dx = Math.Max(Math.Max(rect.X - p.X, p.X - (rect.X + rect.Width)), 0f);
            float dy = Math.Max(Math.Max(p.Y - rect.Y, rect.Y - rect.Height - p.Y), 0f);
            if (dx > 0f || dy > 0f) { return $"算在{room}，但在房間範圍外 {Metres(Math.Max(dx, dy))} 公尺，牆擋不到"; }
            return $"在{room}，那間通海";
        }

        /// <summary>A line to one player: a server message to that client (MP), the console in single player.</summary>
        private static void TellPlayerText(Character player, string text)
        {
#if SERVER
            var client = GameMain.Server?.ConnectedClients?.FirstOrDefault(c => c.Character == player);
            if (client != null)
            {
                GameMain.Server.SendDirectChatMessage($"[CWP] {PhraseBook.Said(text, PlayerLanguages.Of(client))}", client, ChatMessageType.Server);
                return;
            }
#endif
            Log.Line($"[CWP {Tag}] → {player.Name}：{text}", Color.Orange);
        }
    }
}
