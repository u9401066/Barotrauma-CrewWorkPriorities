// 2.25.1: who counts as a player, in one place. Three questions were mixed up before ("a player's living character", "there to
// be asked", "able to do something"), so a player whose client had left was still asked for blood, counted as a hand aboard
// and guarded as if awake. Ref: GameServer.cs (v1.15.40.0): a client that left keeps its living character stunned
// (Character.ClientDisconnected, SetStun(1) each frame) until KillDisconnectedTime; Client.KickAFKTimer counts the seconds
// without any input and stays at 0 for the host and for clients with every permission.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The players of the crew: whose character it is, whether he is there, and whether he can do something (2.25.1).</summary>
    internal static class Players
    {
        /// <summary>Without any input this long (s) a player isn't counted on: not asked, and not counted as a hand.</summary>
        public const float IdleAfter = 60f;

        /// <summary>A human player's living character, also one whose client left.</summary>
        public static bool Is(Character c) => c != null && c.IsPlayer && c.IsHuman && !c.IsDead && !c.Removed;

        /// <summary>A player who is there: his client is connected (in single player always).</summary>
        public static bool Present(Character c) => Is(c) && !Compat.Disconnected(c);

        /// <summary>A player of the crew who can do something now: there, up, with a hand, and not idle for <see cref="IdleAfter"/> s.</summary>
        public static bool Able(Character c) => Present(c) && WorldState.IsAble(c) && !Idle(c);

        /// <summary>There, but without any input for <see cref="IdleAfter"/> s (never the host, nor single player).</summary>
        public static bool Idle(Character c) => Compat.IdleFor(c) >= IdleAfter;

        /// <summary>This body can't help itself: down, or its player's client left (vanilla keeps it stunned where it is).</summary>
        public static bool Helpless(Character c) => c != null && (c.IsIncapacitated || (Is(c) && Compat.Disconnected(c)));

        /// <summary>The able player nearest to a point, among those <paramref name="ok"/> lets through (null: none).</summary>
        public static Character NearestAble(Vector2 at, Func<Character, bool> ok = null)
        {
            Character best = null;
            float bestDistance = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (!Able(c) || (ok != null && !ok(c))) { continue; }
                float d = Vector2.DistanceSquared(c.WorldPosition, at);
                if (d < bestDistance) { (best, bestDistance) = (c, d); }
            }
            return best;
        }
    }
}
