using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 環境危害: what hurts in wrecks, ruins, beacon stations and hostile outposts. An escort in a suit with air stays
    /// with its leader whatever the room (vanilla's followers do too), so it followed through fires, and traps are items
    /// nobody looked at. Once a second the sites someone of ours is in are looked through for
    /// - rooms on fire, and rooms with lethal pressure for whoever's suit isn't rated for it;
    /// - items whose effect is hurting everyone near them right now (gas vents, anomalies, acid; modded ones too: found
    ///   by what they do, not by name), coils that have discharged lately, automatic turrets that can fire;
    /// - places where someone got burned or irradiated with no enemy around.
    /// Ways through them cost more, so bots go round; with no way round they stop at the edge and say what is there
    /// (<see cref="HoldsBack"/>); a bot in one gets out first (<see cref="SafeSpot"/>).
    /// 2.20.1: an item's Always effect reaches out of a cabinet or a bag too (a fuel rod in a wreck's safe), radiation is
    /// never "mild" (Neurotrauma's takes no vitality, and never goes away), and our own sub is watched for sources of it
    /// (Hazards.Aboard.cs).
    /// </summary>
    internal static partial class Hazards
    {
        internal static Module Register() => new Module("環境危害")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("Hazards", Settings.Load) },
            Patches = p => p.Patch(typeof(ElectricalDischarger), "Discharge", typeof(Hazards), postfix: nameof(DischargePostfix), args: Type.EmptyTypes)
        };

        private const double ScanInterval = 1.0;
        private const double ListInterval = 10.0;
        private const double CallInterval = 60.0;
        private const float CallRange = 1500f;
        private const float WayCost = 4000f;
        private const float MildCost = 200f;
        /// <summary>The place to get out to is this far from the edge of a hazard (vanilla stops about a metre short).</summary>
        private const float SafeMargin = 250f;
        private const float MaxRadius = 1000f;
        private const float TurretRange = 2500f;
        private const float LearnedRadius = 300f;
        private const float LearnedStep = 1.5f;
        /// <summary>Not following anyone (out of a wreck, say) and waiting at the edge this long: through it, unless it kills.</summary>
        private const double WaitLimit = 25.0;
        private const double PassTime = 15.0;

        internal sealed class Hazard
        {
            public string Key;
            public string Reason;
            public Submarine Site;
            /// <summary>The whole room; null: everything within <see cref="Radius"/>.</summary>
            public Hull Hull;
            public Vector2 Local;
            public float Radius;
            /// <summary>Only for these (null: everyone).</summary>
            public Func<Character, bool> For;
            /// <summary>Only what it can see (a turret).</summary>
            public bool Sight;
            /// <summary>Kills within seconds: never through it.</summary>
            public bool Lethal;
            /// <summary>Unpleasant, but costs no vitality (nausea, psychosis): told, and gone round if it's cheap, not stopped for.</summary>
            public bool Mild;
            public double Until;
            /// <summary>On our own sub (Hazards.Aboard.cs): kept out of for good, except with a reason that has a clock.</summary>
            public bool Aboard;
            /// <summary>The item that does it, when known.</summary>
            public Item Source;

            public Vector2 World => Hull?.WorldPosition ?? Local + (Site?.Position ?? Vector2.Zero);

            public bool Covers(Vector2 world, Hull hull)
            {
                if (Hull != null) { return hull == Hull; }
                if (Vector2.DistanceSquared(World, world) > Radius * Radius) { return false; }
                return !Sight || Submarine.PickBody(ConvertUnits.ToSimUnits(Local), ConvertUnits.ToSimUnits(world - (Site?.Position ?? Vector2.Zero)), collisionCategory: Physics.CollisionWall) == null;
            }
        }

        private sealed class Emitter
        {
            public Item Item;
            public ItemComponent Component;
            public bool Always;
            public float Radius;
            public string What;
            public bool Mild;
            /// <summary>An Always effect without conditions: it works from inside a cabinet or a bag too.</summary>
            public bool Anywhere;
        }

        private sealed class SiteItems
        {
            public double Next;
            public readonly List<Emitter> Emitters = new List<Emitter>();
            public readonly List<Turret> Turrets = new List<Turret>();
        }

        private sealed class Wait
        {
            public string Key;
            public double Since;
            public double Last;
            public double PassUntil;
        }

        private static readonly List<Hazard> hazards = new List<Hazard>();
        /// <summary>Remembered for a while: coils and places that hurt someone.</summary>
        private static readonly List<Hazard> remembered = new List<Hazard>();
        private static readonly Dictionary<Submarine, SiteItems> items = new Dictionary<Submarine, SiteItems>();
        private static readonly Dictionary<Character, Wait> waits = new Dictionary<Character, Wait>();
        private static readonly Dictionary<Character, Dictionary<Identifier, float>> wounds = new Dictionary<Character, Dictionary<Identifier, float>>();
        private static readonly Dictionary<string, double> called = new Dictionary<string, double>();
        private static readonly Dictionary<Character, double> depthCalled = new Dictionary<Character, double>();
        private static readonly Identifier[] Harms = { "burn".ToIdentifier(), "acidburn".ToIdentifier(), "radiationsickness".ToIdentifier() };
        private static double nextScan;
        private static int found, holds, escapes;

        public static void Reset()
        {
            hazards.Clear();
            remembered.Clear();
            items.Clear();
            waits.Clear();
            wounds.Clear();
            called.Clear();
            depthCalled.Clear();
            ResetAboard();
            nextScan = 0.0;
            found = holds = escapes = 0;
        }

        public static string Summary() => !Settings.Enabled ? "環境危害：關閉" :
            $"環境危害：目前 {hazards.Count} 處{(hazards.Count > 0 ? $"（{string.Join("、", hazards.Select(h => h.Reason).Distinct().Take(4))}）" : "")}｜發現 {found} 處、停在邊緣 {holds} 次、退出來 {escapes} 次{AboardSummary()}";

        internal static bool Any => hazards.Count > 0;

        /// <summary>Dev harness: the hazards known right now.</summary>
        internal static string TestList(Character c) => string.Join("、", hazards.Select(h => $"{h.Reason}{(h.Hull != null ? $"@{Storage.HullName(h.Hull)}" : $" {h.Radius / 100f:0} 公尺")}{(c != null && h.For != null && !h.For(c) ? "（對他無害）" : "")}"));
    }
}
