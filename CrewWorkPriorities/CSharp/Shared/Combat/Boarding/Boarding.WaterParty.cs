// 2.25.1 (several players): the water charges read as parties (Crew/Identity/Party). Players near each other are one emergency
// with one set of guards for the one in the most trouble; before, each of them asked for his own two. Someone down keeps his own
// offers (he has to be dragged home). A player whose client left counts as down.
// Also 2.25.1: who fetches someone down in a wreck, a ruin or a beacon with no enemy near? Nobody did: vanilla's first aid stays
// on the bot's own and docked subs, the outside rescue (OutsideRescue.IsCandidate) wants open water, and this publisher wanted
// an enemy. Now one bot is sent for him (<see cref="Water.Fetch"/>): the same guard, who needs no gun for it.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The Boarding kind's water publisher, by party (2.25.1).</summary>
    internal static partial class Boarding
    {
        /// <summary>The water charges as parties, and the one down somewhere out there with nobody near.</summary>
        internal static partial class Water
        {
            /// <summary>One charge's reading this second.</summary>
            private struct Reading
            {
                /// <summary>Threats near.</summary>
                public int Threats;
                /// <summary>Their weights less the fighters' (the rule's q before the clamp).</summary>
                public float QRaw;
                /// <summary>A mate within range is down.</summary>
                public bool MateDown;
                /// <summary>He needs hands from the sub now.</summary>
                public bool Need;
            }

            /// <summary>Scratch: the players up out there this second.</summary>
            private static readonly List<Character> awake = new List<Character>();
            /// <summary>The members of each party of two or more, by member id (this tick): the first one carries the offers.</summary>
            private static Dictionary<int, List<Character>> parties => Mine.parties;

            /// <summary>The party this charge belongs to, the one who carries the offers first (null: he is alone).</summary>
            private static List<Character> PartyOf(Character c) => c != null && parties.TryGetValue(c.ID, out var party) ? party : null;

            /// <summary>The names of a charge's party (himself alone) for a line in the speech language.</summary>
            private static string Who(Character c) => PartyOf(c) is List<Character> party ? Party.Names(party) : c.DisplayName;

            /// <summary>Every charge: those down one by one, the players up by party.</summary>
            private static void Scan(double now)
            {
                int hands = Math.Min(Math.Max(1, (int)Math.Round(Fixes.BoardHands.Value)), Escort.Settings.Reinforcements);
                bool reinforce = Escort.Settings.Reinforce && hands > 0;
                string stay = StayInside.Holds;
                NoteStay(stay, now);
                awake.Clear();
                parties.Clear();
                foreach (var c in Character.CharacterList)
                {
                    if (!IsCharge(c)) { continue; }
                    // The vessel publisher covered him this second: its offers (a stale vessel cover, enemyvessel off, is ours).
                    if (covers.TryGetValue(c.ID, out var cover) && cover.Vessel != 0 && now - vesselAt < 0.5) { continue; }
                    if (!Players.Helpless(c)) { awake.Add(c); continue; }
                    var r = ReadOf(c, reinforce, now);
                    bool fetch = reinforce && !r.Need && r.Threats == 0 && Fetch(c);
                    if (fetch) { r.Need = true; }
                    Offer(c, r, fetch ? 1 : hands, fetch, stay, now);
                }
                if (awake.Count == 0) { return; }
                foreach (var party in Party.Of(awake, SameFront))
                {
                    if (party.Count == 1) { Offer(party[0], ReadOf(party[0], reinforce, now), hands, false, stay, now); }
                    else { OfferParty(party, hands, reinforce, stay, now); }
                }
            }

            /// <summary>Do not count a diver on the other side of a closed hatch as nearby cover.</summary>
            private static bool SameFront(Character a, Character b)
            {
                var here = a.CurrentHull ?? a.AnimController?.CurrentHull;
                var there = b.CurrentHull ?? b.AnimController?.CurrentHull;
                return here == there || (here != null && here.Submarine == there?.Submarine && LinkedOpen(here, there));
            }

            /// <summary>For equal urgency keep the existing escort pair. Otherwise use the actual threatened member.</summary>
            internal static bool PreferCharge(bool need, float q, bool held, int id, bool otherNeed, float otherQ, bool otherHeld, int otherId)
            {
                if (need != otherNeed) { return need; }
                if (need && q != otherQ) { return q > otherQ; }
                return held != otherHeld ? held : id < otherId;
            }

            /// <summary>A lease and its escort objective represent the same hand. A companion can outlive the lease.</summary>
            internal static int Vacancies(int hands, int held, int sent) => Math.Max(0, hands - Math.Max(held, sent));

            private static int HeldCount(Character c)
            {
                if (!covers.TryGetValue(c.ID, out var cover)) { return 0; }
                int count = 0;
                for (int i = 1; i <= cover.Hands; i++) { if (Leases.Holder(KeyOf(c, i))?.Bot is Character bot && WorldState.IsAble(bot)) { count++; } }
                return count;
            }

            /// <summary>One set of new offers per party, with the leader, lane, threats and route from the same reading.</summary>
            private static void OfferParty(List<Character> party, int hands, bool reinforce, string stay, double now)
            {
                Reading worst = default;
                Character at = null;
                int reserved = 0;
                foreach (var c in party)
                {
                    parties[c.ID] = party;
                    int held = HeldCount(c);
                    reserved += held;
                    var r = ReadOf(c, reinforce, now);
                    if (at != null && !PreferCharge(r.Need, r.QRaw, held > 0, c.ID, worst.Need, worst.QRaw, HeldFor(at), at.ID)) { continue; }
                    (at, worst) = (c, r);
                }
                int free = Vacancies(hands, reserved, Escort.TrimReinforcements(at, party, hands));
                int index = party.IndexOf(at);
                party[index] = party[0];
                party[0] = at;
                for (int i = party.Count - 1; i > 0; i--)
                {
                    var c = party[i];
                    if (!HeldFor(c) || !covers.TryGetValue(c.ID, out var cover) || cover.Episode == null) { continue; }
                    var r = ReadOf(c, reinforce, now);
                    // Never keep sending a guard for a safe member indefinitely just because the parties met.
                    if (r.Need) { cover.Episode.Needed(now, seen); }
                    r.Need = false;
                    Offer(c, r, hands, false, stay, now, 0);
                }
                // ReadOf repopulates the shared target list used by FieldsOfFire.
                Offer(at, ReadOf(at, reinforce, now), hands, false, stay, now, free);
            }

            /// <summary>One charge read, and the rule: no threat near, or up and able to cope: no need. Down with a threat near: always (§3.1).</summary>
            private static Reading ReadOf(Character c, bool reinforce, double now)
            {
                var r = new Reading { Threats = Read(c, Fixes.WaterRange.Value * PixelsPerMetre, out float sum, out int fighters, out bool mateDown), MateDown = mateDown };
                r.QRaw = sum - Weights.Default.BoardThreat * fighters;
                r.Need = reinforce && r.Threats > 0 && (r.QRaw > 0f || Players.Helpless(c));
                Remember(c, r.Need, now);
                return r;
            }

            /// <summary>
            /// The charge's offers: published while he needs hands, held for a while after (no flap at the range's edge), else none. B10
            /// (2.26.0): nothing is held once everything that made him need them is dead: on 12-23 two bots took their gear for a
            /// shark that died 0.7 s after the grant, and were called off after 10 s.
            /// </summary>
            private static void Offer(Character c, Reading r, int hands, bool fetch, string stay, double now, int free = -1)
            {
                covers.TryGetValue(c.ID, out var cover);
                if (free < 0) { free = Vacancies(hands, HeldCount(c), Escort.TrimReinforcements(c, null, hands)); }
                // Something else is near, though he copes with it: held as before, and nobody says that it is over.
                bool over = !r.Need && r.Threats == 0 && cover?.Episode != null && cover.Episode.Over;
                bool hold = false;
                if (cover?.Episode is Episode ep)
                {
                    ep.EndReason = null;
                    for (int i = 1; i <= cover.Hands; i++)
                    {
                        var lease = Leases.Holder(KeyOf(c, i));
                        if (lease == null) { continue; }
                        bool moving = ep.Moving(lease, now);
                        if (KeepContact(over, now - ep.LastNeed, moving)) { hold = true; }
                    }
                    if (!r.Need && !hold)
                    {
                        ep.EndReason = over ? "威脅已清除" : r.Threats == 0 ? "敵情中斷，增援等候期滿" : "現場人手已足夠";
                    }
                }
                if (!r.Need && !hold)
                {
                    if (over) { CallOff(c, cover); }
                    return;
                }
                if (free == 0 && !HeldFor(c)) { return; }
                float q = r.Need ? Math.Clamp(r.QRaw, MinQ, MaxQ) : cover.Episode.Q;
                if (Players.Helpless(c) || r.MateDown) { q = Math.Max(q, DownedQ); }
                // 2.22.6.1 H6 (boardwater): at an enemy vessel already contained, the stay window neither blocks nor recalls.
                Publish(c, cover, q, r.QRaw, r.Threats, r.Need, Math.Max(1, hands), fetch, StayWaived(c) ? null : stay, now, free);
            }

            /// <summary>
            /// B10: the cover ends (the sweep of this tick lets its holders go) before anybody has left the sub: the first of them says that
            /// they stay in, if they had said that they were coming (<see cref="Episode.Said"/>). With one of them out there he sees them come.
            /// </summary>
            private static void CallOff(Character c, Cover cover)
            {
                if (!cover.Episode.Said) { return; }
                cover.Episode.Said = false;
                Character voice = null;
                for (int i = 1; i <= cover.Hands; i++)
                {
                    var bot = Leases.Holder(KeyOf(c, i))?.Bot;
                    if (bot == null) { continue; }
                    if (Escort.IsAway(bot)) { return; }
                    voice ??= bot;
                }
                if (voice == null) { return; }
                bool said = Speech.Say(voice, Talk.Report, Topic.Escort, Lines.Get("water.off", "[charge]，危險過了，我們先不出去。", ("charge", Who(c))), $"cwpwateroff{c.ID}", 30f, crew: true, fresh: true);
                // He was told that nobody comes: when somebody does come after all, he hears that too, however soon.
                if (said) { Speech.Forget($"cwpreinforce{c.ID}"); }
            }

            /// <summary>
            /// Down with nobody hostile near, in a room out there (a wreck, a ruin, a beacon, another vessel): one bot fetches him.
            /// In open water the outside rescue does; there only the guard already bringing him goes on. Only when the crew knows
            /// (told, seen, or gone silent on the radio), nobody has hold of him, and no escort of his is with him.
            /// </summary>
            private static bool Fetch(Character c)
            {
                if (HeldFor(c)) { return true; }
                if ((c.CurrentHull ?? c.AnimController?.CurrentHull) == null || c.SelectedBy != null) { return false; }
                return OutsideRescue.CrewKnows(c) && !Escort.Handles(c);
            }
        }
    }
}
