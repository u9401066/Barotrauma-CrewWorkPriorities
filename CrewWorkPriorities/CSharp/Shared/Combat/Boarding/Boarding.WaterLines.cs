// 2.22.5 K1 (SPEC-2.22.5 §3.1, §10.1): the water publisher's spells, lines and counts. The grant line and water.go, the
// dead-letter line (once per 30 s per charge) and water.nobody (Life, key water:<charge>, once per 60 s, after 5 s of dead
// letter; not for the StayInside reason within 30 s of the window opening, when the enemy-vessel line already said "stay
// inside": APPROX, the window's opening stands for that line), water.ask by an escort out with the charge, the take-over of a
// vessel cover, and the retreat of a water holder released because the enemy craft fires.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The Boarding kind's water publisher: its spells, its lines, its counts.</summary>
    internal static partial class Boarding
    {
        /// <summary>The water publisher's lines and counts (2.22.5 §10).</summary>
        internal static partial class Water
        {
            /// <summary>One charge's spell of needing help (from the first offer until its cover is dropped).</summary>
            internal sealed class Episode
            {
                /// <summary>Game seconds the spell began.</summary>
                public double Since;
                /// <summary>Game seconds the rule last asked for help (q_raw &gt; 0, or down with a threat near).</summary>
                public double LastNeed;
                /// <summary>The offers' q now.</summary>
                public float Q;
                /// <summary>q_raw at the last reading (Σ weights − BoardThreat × fighters).</summary>
                public float QRaw;
                /// <summary>Threats near at the last reading.</summary>
                public int Threats;
                /// <summary>Someone was granted in this spell (counted once in <see cref="Covered"/>).</summary>
                public bool Granted;
                /// <summary>A dead letter is open now (counted once per run of it in <see cref="DeadLetters"/>).</summary>
                public bool Dead;
                /// <summary>water.ask was said (once per spell).</summary>
                public bool Asked;
                /// <summary>Game seconds of the last dead-letter journal line.</summary>
                public double DeadNoted = double.NegativeInfinity;
                /// <summary>Game seconds water.nobody was last said.</summary>
                public double NobodySaid = double.NegativeInfinity;
                /// <summary>The turret-lane hold at the last reading (FiringLanes.RescueHold; null: none).</summary>
                public string Lane;
                /// <summary>Game seconds of the last lane reading.</summary>
                public double LaneAt = double.NegativeInfinity;
                /// <summary>Where the charge was when the offers were last published (the self-check's (d)).</summary>
                public Place Place = Place.Water;
            }

            /// <summary>The rule's last reading of a charge (the shadow's comparison).</summary>
            private readonly struct Note
            {
                /// <summary>Game seconds of the reading.</summary>
                public readonly double At;
                /// <summary>q_raw.</summary>
                public readonly float QRaw;
                /// <summary>Threats near.</summary>
                public readonly int Threats;
                /// <summary>The rule asked for help.</summary>
                public readonly bool Need;

                /// <summary>Builds a reading.</summary>
                public Note(double at, float qRaw, int threats, bool need)
                {
                    At = at;
                    QRaw = qRaw;
                    Threats = threats;
                    Need = need;
                }
            }

            /// <summary>Seconds between two readings of a charge's turret-lane hold (it asks the gunners, so not every second).</summary>
            private const double LaneEvery = 3.0;
            /// <summary>A charge's dead-letter journal line at most this often (§10.1).</summary>
            private const double DeadNoteEvery = 30.0;
            /// <summary>water.nobody at most this often per charge (§3.1).</summary>
            private const double NobodyEvery = 60.0;
            /// <summary>water.nobody only after the dead letter is this old (§3.1).</summary>
            private const double NobodyAfter = 5.0;
            /// <summary>The StayInside reason is not said within this long of the window opening (one message per event, §3.1).</summary>
            private const double StaySaidWindow = 30.0;

            /// <summary>The rule's last reading per charge id.</summary>
            private static readonly Dictionary<int, Note> notes = new Dictionary<int, Note>();
            /// <summary>The live water leases (by id): their end may bring the holder home (<see cref="Ends"/>).</summary>
            private static readonly HashSet<int> waterLeases = new HashSet<int>();
            /// <summary>Dead letters this round by the reason's kind (the round line's 最常見).</summary>
            private static readonly Dictionary<string, int> reasons = new Dictionary<string, int>();
            /// <summary>Scratch: threat names and counts for the grant line.</summary>
            private static readonly List<(string Name, int Count)> names = new List<(string, int)>();
            /// <summary>StayInside held at the last tick.</summary>
            private static bool stayWas;
            /// <summary>Game seconds the StayInside window last opened.</summary>
            private static double stayOpenedAt = double.NegativeInfinity;

            /// <summary>water.nobody lines said this round (RESULT water_nobody).</summary>
            internal static int Nobody { get; private set; }

            /// <summary>Notes when the StayInside window opens (water.nobody's one-message rule).</summary>
            private static void NoteStay(string stay, double now)
            {
                bool holds = stay != null;
                if (holds && !stayWas) { stayOpenedAt = now; }
                stayWas = holds;
            }

            /// <summary>Remembers the rule's reading of a charge (the shadow compares with it).</summary>
            private static void Remember(Character c, float qRaw, int n, bool need, double now)
            {
                if (notes.Count > 64) { notes.Clear(); }
                notes[c.ID] = new Note(now, qRaw, n, need);
            }

            /// <summary>The shadow's words for the board's side: "要求（q 0.42）", "沒有要求（q_raw −0.10）", "沒有讀到".</summary>
            internal static string Explain(Character charge)
            {
                if (charge == null || !notes.TryGetValue(charge.ID, out var note) || Timing.TotalTime - note.At > 5.0) { return "沒有讀到（不是船外的對象）"; }
                return note.Need ? $"要求（敵人 {note.Threats}，q_raw {note.QRaw:0.00}）" : $"沒有要求（敵人 {note.Threats}，q_raw {note.QRaw:0.00}）";
            }

            /// <summary>Game seconds of the rule's last reading of the charge (NaN: none; the self-check's (a) asks only about a charge the publisher read).</summary>
            internal static double SeenAt(Character charge) => charge != null && notes.TryGetValue(charge.ID, out var note) ? note.At : double.NaN;

            /// <summary>
            /// The rule wanted someone out for this charge at its last reading, at most 2 s ago (2.22.6 recheck 6, rescue-2: the
            /// outside rescue's self-check (b) asks for cover only where the water party answers; false while it is not live).
            /// </summary>
            internal static bool Needs(Character charge) =>
                charge != null && notes.TryGetValue(charge.ID, out var note) && note.Need && Timing.TotalTime - note.At <= 2.0;

            /// <summary>One disagreement of the old HelpRule with the board (Escort.ShadowHelp).</summary>
            internal static void NoteDiff() => Diff++;

            /// <summary>The most common dead-letter reason this round ("" none).</summary>
            internal static string TopReason()
            {
                string top = "";
                int most = 0;
                foreach (var pair in reasons)
                {
                    if (pair.Value > most)
                    {
                        most = pair.Value;
                        top = pair.Key;
                    }
                }
                return top;
            }

            /// <summary>"在水中" / "在殘骸" / "在遺跡" / "在別的船" / "在前哨站".</summary>
            internal static string PlaceWords(Character c) => Sides.PlaceOf(c) switch
            {
                Place.Wreck => "在殘骸",
                Place.Ruin => "在遺跡",
                Place.OtherVessel => "在別的船",
                Place.Outpost => "在前哨站",
                _ => "在水中",
            };

            /// <summary>A bot escort out with <paramref name="charge"/> that can speak (null: none).</summary>
            private static Character EscortOf(Character charge)
            {
                foreach (var c in Character.CharacterList)
                {
                    if (c == null || c.Removed || c.IsDead || c.IsIncapacitated || !c.IsBot) { continue; }
                    if (Escort.Of(c) is { IsOut: true } e && e.Charge == charge && Speech.CanSpeak(c)) { return c; }
                }
                return null;
            }

            /// <summary>water.ask, once per spell, by an escort out with the charge (none: not said; the old rule's caller).</summary>
            private static void Ask(Character charge, int n, Stake stake)
            {
                var by = EscortOf(charge);
                if (by == null) { return; }
                Speech.Say(by, Talk.Alert, Topic.Escort, Lines.Get("water.ask", "[charge]被[n]個敵人圍住，請求支援！", ("charge", Who(charge)), ("n", n.ToString())),
                    $"cwpreinforceask{charge.ID}", null, stake, 30f, crew: true);
            }

            /// <summary>
            /// Once a second after the sweep: each water cover's dead letter (counted once per run, the journal line once per
            /// 30 s) and water.nobody to a conscious player charge.
            /// </summary>
            private static void Speak(double now)
            {
                foreach (var cover in covers.Values)
                {
                    var ep = cover.Episode;
                    if (cover.Vessel != 0 || ep == null) { continue; }
                    WorkBoard.DeadLetter dead = null;
                    for (int i = 1; i <= cover.Hands && dead == null; i++)
                    {
                        WorkBoard.DeadLetters.TryGetValue(KeyOf(cover.Player, i), out dead);
                    }
                    if (dead == null)
                    {
                        ep.Dead = false;
                        continue;
                    }
                    var charge = cover.Player;
                    if (!ep.Dead)
                    {
                        ep.Dead = true;
                        DeadLetters++;
                        string kind = Kind(dead.Reason);
                        reasons[kind] = reasons.TryGetValue(kind, out int k) ? k + 1 : 1;
                    }
                    if (now - ep.DeadNoted >= DeadNoteEvery)
                    {
                        ep.DeadNoted = now;
                        Journal.Note(Tag, $"{charge.Name} {PlaceWords(charge)}，派不出人：{dead.Reason}", always: true);
                    }
                    if (!Players.Is(charge) || Players.Helpless(charge) || now - dead.Since < NobodyAfter || now - ep.NobodySaid < NobodyEvery) { continue; }
                    // APPROX (A35): the enemy-vessel line that said "stay inside" is taken as said when the StayInside window opened.
                    if (dead.Reason == HazardMap.BarredOutside && now - stayOpenedAt < StaySaidWindow) { continue; }
                    var speaker = Speaker(charge);
                    if (speaker == null) { continue; }
                    ep.NobodySaid = now;
                    if (Speech.Say(speaker, Talk.Alert, Topic.Escort, Lines.Get("water.nobody", "[player]，船上派不出人去支援你（[why]），先往船上撤！",
                        ("player", Who(charge)), ("why", SaidWhy(dead, ep))), $"cwpwaternobody{charge.ID}", $"water:{charge.ID}", Speech.LifeWarning, 60f))
                    {
                        Nobody++;
                    }
                }
            }

            /// <summary>A dead letter's reason kind (before the first "：" or "（"), the round's tally.</summary>
            private static string Kind(string reason)
            {
                if (string.IsNullOrEmpty(reason)) { return "?"; }
                int cut = reason.IndexOfAny(Cut);
                return cut > 0 ? reason.Substring(0, cut) : reason;
            }

            /// <summary>Where a reason's kind ends.</summary>
            private static readonly char[] Cut = { '：', '（', '，' };

            /// <summary>
            /// The [why] of water.nobody in the speech language. 2.22.10 (SPEC-2.22.10 §3.7, D-10.10): a switch over the dead
            /// letter's <see cref="WhyId"/> (the board's own when it set one, else read from its journal reason by
            /// <see cref="WhyOf"/>), with water.why.* where the water wording differs (stay, lane, risk, busy, nobody) and the
            /// generic why.* words (<see cref="WhyWords.Of"/>) for the rest. O(1), no allocation. Review experience-3: an Other
            /// id is read from the journal reason too, so the line falls back to "nobody can go out", never "unknown reason".
            /// </summary>
            private static string SaidWhy(WorkBoard.DeadLetter dead, Episode ep) => (dead.Why is not (WhyId.None or WhyId.Other) ? dead.Why : WhyOf(dead.Reason, ep)) switch
            {
                // 2.22.6.1 H6: the stay window is named as such (12-18: 「（砲火射界）」 read as a turret lane; the lane keeps its word).
                WhyId.StayInside => Lines.Get("water.why.stay", "不出艙的時段（敵船砲塔在射程內）"),
                WhyId.Lane => Lines.Get("water.why.lane", "會擋到砲火射界"),
                WhyId.Danger => Lines.Get("water.why.risk", "外面太危險"),
                WhyId.Busy => Lines.Get("water.why.busy", "人手都在忙"),
                WhyId.Nobody => Lines.Get("water.why.nobody", "沒有人能出去"),
                WhyId other => WhyWords.Of(other),
            };

            /// <summary>
            /// The water reason of a dead letter's journal text (the board's reason before it carries a <see cref="WhyId"/>):
            /// the stay-inside window, the charge's turret lane, the board's risk refusal, everyone busy; else nobody.
            /// </summary>
            internal static WhyId WhyOf(string reason, Episode ep)
            {
                if (reason == HazardMap.BarredOutside) { return WhyId.StayInside; }
                if (ep?.Lane != null && reason == ep.Lane) { return WhyId.Lane; }
                if (reason != null && reason.StartsWith(Actuator.RiskWhy, StringComparison.Ordinal)) { return WhyId.Danger; }
                if (reason == "沒有人有空" || (reason != null && reason.StartsWith("人手都在", StringComparison.Ordinal))) { return WhyId.Busy; }
                return WhyId.Nobody;
            }

            /// <summary>Who tells the player: a bot escort out with him, else the nearest managed bot that can speak.</summary>
            private static Character Speaker(Character player)
            {
                var escort = EscortOf(player);
                if (escort != null) { return escort; }
                Character best = null;
                float bestD = float.MaxValue;
                foreach (var c in Character.CharacterList)
                {
                    if (!Config.IsManagedBot(c) || !Speech.CanSpeak(c)) { continue; }
                    float d = Vector2.DistanceSquared(c.WorldPosition, player.WorldPosition);
                    if (d < bestD)
                    {
                        bestD = d;
                        best = c;
                    }
                }
                return best;
            }

            /// <summary>
            /// The vessel publisher drops a cover: when its player is a water charge now (he swam off the enemy vessel), the
            /// water publisher keeps it (same keys: a holder's lease carries on, §3.1 "Covers"). True: taken over.
            /// </summary>
            internal static bool TakeOver(Cover cover, double now)
            {
                if (cover?.Player == null || !Live || !IsCharge(cover.Player)) { return false; }
                cover.Vessel = 0;
                cover.VesselName = "";
                cover.Aboard = 0;
                cover.Blocked = false;
                cover.BlockWhy = null;
                cover.WaterTick = waterTick;
                cover.Episode = new Episode { Since = now, LastNeed = now, Asked = true };
                Requests++;
                for (int i = 1; i <= cover.Hands; i++)
                {
                    var holder = Leases.Holder(KeyOf(cover.Player, i));
                    if (holder != null)
                    {
                        waterLeases.Add(holder.Id);
                        cover.Episode.Granted = true;
                    }
                }
                Journal.Note(Tag, $"{cover.Player.Name} 離開敵船、{PlaceWords(cover.Player)} → 改為船外支援（同一組人）", always: false);
                return true;
            }

            /// <summary>
            /// A water cover's grant (after Executor.Bind): counted once per spell, the journal line with the threats, q, the
            /// rescuer's own risk and the cap (§10.1), and water.go.
            /// </summary>
            internal static void Granted(BoardLease lease, Cover cover)
            {
                var charge = cover.Player;
                var bot = lease.Bot;
                waterLeases.Add(lease.Id);
                var ep = cover.Episode;
                if (ep != null && !ep.Granted)
                {
                    ep.Granted = true;
                    Covered++;
                }
                float risk = RiskNow(lease);
                var stake = lease.Offer.Stake;
                float cap = Risk.Cap(WorkClass.Life, stake.Lives * stake.Q, Weights.Default);
                Journal.Note(Tag, $"{charge.Name} {PlaceWords(charge)}（敵人：{ThreatWords(charge)}，q {stake.Q:0.00}）→ {bot.Name} 跟出去（自身風險 {risk:0.00}，上限 {cap:0.00}）", always: true);
                Speech.Say(bot, Talk.Report, Topic.Escort, cover.Fetch ? Lines.Get("water.fetch", "[charge]倒在外面，我去把人帶回來！", ("charge", charge.DisplayName))
                    : Lines.Get("water.go", "收到，我帶武器出去支援[charge]！", ("charge", Who(charge))),
                    $"cwpreinforce{bot.ID}", null, stake, 30f, fresh: true);
            }

            /// <summary>
            /// A Boarding lease ended: true when it was a water lease released because the enemy craft fires (StayInside), so
            /// its holder comes home rather than staying out as a reinforcement (never a second casualty).
            /// </summary>
            internal static bool Ends(BoardLease lease, string why)
            {
                if (lease == null || !waterLeases.Remove(lease.Id)) { return false; }
                return why == HazardMap.BarredOutside;
            }

            /// <summary>"2 隻 Crawler、1 人" (the cached threats within waterrange of the charge, up to 3 kinds).</summary>
            private static string ThreatWords(Character charge)
            {
                names.Clear();
                float range = Fixes.WaterRange.Value * PixelsPerMetre;
                float range2 = range * range;
                for (int i = 0; i < threats.Count; i++)
                {
                    if (Vector2.DistanceSquared(where[i], charge.WorldPosition) > range2) { continue; }
                    string name = threats[i].IsHuman ? "人" : threats[i].DisplayName;
                    int at = -1;
                    for (int k = 0; k < names.Count; k++) { if (names[k].Name == name) { at = k; break; } }
                    if (at >= 0) { names[at] = (name, names[at].Count + 1); }
                    else { names.Add((name, 1)); }
                }
                if (names.Count == 0) { return "—"; }
                var text = new System.Text.StringBuilder();
                for (int k = 0; k < names.Count && k < 3; k++)
                {
                    if (k > 0) { text.Append('、'); }
                    text.Append(names[k].Count).Append(names[k].Name == "人" ? " " : " 隻 ").Append(names[k].Name);
                }
                if (names.Count > 3) { text.Append("…"); }
                names.Clear();
                return text.ToString();
            }

            /// <summary>
            /// 2.22.6.1 H6 self-check: the water covers published this tick whose charge is at an enemy vessel already contained
            /// (StayWaived) but still blocked as 不出艙的時段 (names into <paramref name="into"/>; <paramref name="looked"/> counts
            /// the covers asked). Only while a stay window holds and boardwater is on.
            /// </summary>
            internal static void StayWaivedWrong(List<string> into, out int looked)
            {
                looked = 0;
                if (!Fixes.BoardWater.On || StayInside.Holds == null) { return; }
                foreach (var cover in covers.Values)
                {
                    if (cover.Vessel != 0 || cover.WaterTick != waterTick || !StayWaived(cover.Player)) { continue; }
                    looked++;
                    if (cover.BlockWhy == HazardMap.BarredOutside) { into.Add(cover.Player.Name); }
                }
            }
        }
    }
}
