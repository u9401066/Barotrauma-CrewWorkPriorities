using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The escort settings.</summary>
    internal static partial class Escort
    {
        /// <summary>&lt;Escort&gt;: the escort order (陪同出艙), bots going out with the player as guard, medic or helper.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>Also follow the player into a friendly outpost (off: they wait aboard there).</summary>
            public static bool Outposts;
            /// <summary>Guards take on hostiles this close to the player (or attacking the team).</summary>
            public static float GuardRange = 1200f;
            /// <summary>Farther than this from the player, escorts drop what they're doing (a chase, a pickup) and catch up.</summary>
            public static float Leash = 2500f;
            /// <summary>Monsters with at least this much health are only fought when they attack (0 = fight anything).</summary>
            public static float BigHealth = 1000f;
            /// <summary>Helpers pick up what the player drops and minerals cut loose; mine with a plasma cutter.</summary>
            public static bool Collect = true;
            public static bool Mine = true;
            public static float CollectRange = 1500f;
            /// <summary>Medics treat the player below this vitality (and crewmates out with them below 60).</summary>
            public static float Care = 90f;
            /// <summary>Spare magazines/stacks a guard takes along.</summary>
            public static int Ammo = 2;
            /// <summary>Waiting aboard: restocking the kit and stowing what was brought back, at this priority.</summary>
            public static float ChorePriority = 40f;
            /// <summary>Take a scooter along when the player carries one.</summary>
            public static bool Scooter = true;
            /// <summary>Free places (backpack and bag slots) a helper sets out with; what it doesn't need stays aboard (0 = off).</summary>
            public static int FreeSlots = 6;
            /// <summary>Out of the player's line of fire while they cut, weld or shoot.</summary>
            public static bool KeepClear = true;
            /// <summary>Guards fight from places abreast of the charge, escorts don't float into each other.</summary>
            public static bool Formation = true;
            /// <summary>A downed charge with hostiles still at them is pulled out after a short clearing (or at once against a swarm).</summary>
            public static bool Evacuate = true;
            /// <summary>The crew sends armed hands out on its own to a party that is outnumbered or has someone down.</summary>
            public static bool Reinforce = true;
            /// <summary>At most this many per party.</summary>
            public static int Reinforcements = 2;
            /// <summary>This many of the able crew (players count) stay aboard.</summary>
            public static int KeepAboard = 1;
            /// <summary>Only for a party this close to the sub (px).</summary>
            public static float ReinforceRange = 15000f;
            /// <summary>Scooter (every managed bot, not only escorts): out over this far (px), away under <see cref="ScooterOff"/>.</summary>
            public static float ScooterOn = 800f;
            /// <summary>A scooter in hand goes back into its slot under this far (px).</summary>
            public static float ScooterOff = 300f;
            /// <summary>A scooter that just came out or went in stays so this long (seconds).</summary>
            public static float ScooterHold = 3.5f;
            /// <summary>No scooter this long after coming out of a room (seconds).</summary>
            public static float ScooterHatch = 2f;
            /// <summary>Dismissed while away (in the water or a site): straight home instead of standing there.</summary>
            public static bool DismissHome = true;
            /// <summary>Stepping out of the charge's line of fire only with a clear line between them, in the same sub.</summary>
            public static bool AsideClear = true;
            /// <summary>Stepping aside holds up following at most this long at a time (seconds; 0 = no limit).</summary>
            public static float AsideMax = 5f;
            /// <summary>Air first: clutter with no cabinet makes way for the spare tank (a container in the room, else the floor).</summary>
            public static bool AirFirst = true;
            /// <summary>What each role takes along besides air (a spare tank), the guard's gun and the helper's cutter.</summary>
            public static List<(EscortRole[] Roles, CarryEntry Entry)> Kit = DefaultKit();

            private static readonly EscortRole[] AllRoles = { EscortRole.Guard, EscortRole.Medic, EscortRole.Assist };

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Outposts = r.Bool("outposts", false);
                GuardRange = r.Float("guardrange", 1200f, 200f, 5000f);
                Leash = r.Float("leash", 2500f, 500f, 10000f);
                BigHealth = r.Float("bighealth", 1000f, 0f, 100000f);
                Collect = r.Bool("collect", true);
                Mine = r.Bool("mine", true);
                CollectRange = r.Float("collectrange", 1500f, 200f, 5000f);
                Care = r.Float("care", 90f, 10f, 100f);
                Ammo = r.Int("ammo", 2, 0, 10);
                ChorePriority = r.Priority("chorepriority", 40f);
                Scooter = r.Bool("scooter", true);
                FreeSlots = r.Int("freeslots", 6, 0, 30);
                KeepClear = r.Bool("keepclear", true);
                Formation = r.Bool("formation", true);
                Evacuate = r.Bool("evacuate", true);
                Reinforce = r.Bool("reinforce", true);
                Reinforcements = r.Int("reinforcements", 2, 0, 6);
                KeepAboard = r.Int("keepaboard", 1, 0, 10);
                ReinforceRange = r.Float("reinforcerange", 15000f, 500f, 30000f);
                ScooterOn = r.Float("scooteron", 800f, 100f, 5000f);
                ScooterOff = Math.Min(r.Float("scooteroff", 300f, 0f, 5000f), ScooterOn);
                ScooterHold = r.Float("scooterhold", 3.5f, 0f, 30f);
                ScooterHatch = r.Float("scooterhatch", 2f, 0f, 30f);
                DismissHome = r.Bool("dismisshome", true);
                AsideClear = r.Bool("asideclear", true);
                AsideMax = r.Float("asidemax", 5f, 0f, 120f);
                AirFirst = r.Bool("airfirst", true);
                var kit = new List<(EscortRole[], CarryEntry)>();
                foreach (var c in r.Children("carry"))
                {
                    var roles = new List<EscortRole>();
                    foreach (var id in Config.SplitIds(c.Attribute("role")?.Value ?? "all"))
                    {
                        if (id == "all") { roles.AddRange(AllRoles); }
                        else if (Enum.TryParse(id.Value, ignoreCase: true, out EscortRole role)) { roles.Add(role); }
                        else { r.Warn($"Escort：<Carry role=\"{id}\"> 無效（可用 guard, medic, assist, all）"); }
                    }
                    var entry = ProfileParser.ParseCarry(c, "Escort", r.Warnings);
                    if (entry != null && roles.Count > 0) { kit.Add((roles.Distinct().ToArray(), entry)); }
                }
                Kit = r.Children("carry").Any() ? kit : DefaultKit();
            }

            /// <summary>Medic: bandages, painkillers, blood; everyone else: a bandage, a burn treatment and a painkiller.</summary>
            private static List<(EscortRole[] Roles, CarryEntry Entry)> DefaultKit()
            {
                CarryEntry Entry(string items, int count, string treats = null) => new CarryEntry
                {
                    Items = Config.SplitIds(items).ToArray(),
                    Count = count,
                    Treats = Config.SplitIds(treats).ToArray()
                };
                return new List<(EscortRole[], CarryEntry)>
                {
                    (new[] { EscortRole.Medic }, Entry("antibleeding3,antibleeding2,antibleeding1", 4, "bleeding")),
                    (new[] { EscortRole.Medic }, Entry("antidama2,antidama1", 2)),
                    (new[] { EscortRole.Medic }, Entry("antibloodloss2,antibloodloss1", 2)),
                    // Out there whoever goes along patches the player up: bleeding, burns (plastiseal) and pain (bites, gunshots).
                    (new[] { EscortRole.Guard, EscortRole.Assist }, Entry("antibleeding2,antibleeding1", 2, "bleeding")),
                    // A burn treatment and a painkiller: these vanilla ones or anything treating as well (modded ones too).
                    (new[] { EscortRole.Guard, EscortRole.Assist }, Entry("antibleeding2", 1, "burn")),
                    (new[] { EscortRole.Guard, EscortRole.Assist }, Entry("antidama1", 1, "damage")),
                    // Paralysis grows by itself once it's there (a paralytic shark's bite) and only this turns it back.
                    (new[] { EscortRole.Guard, EscortRole.Assist, EscortRole.Medic }, Entry("antiparalysis", 1, "paralysis")),
                };
            }
        }
    }
}
