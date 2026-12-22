using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A player away from the sub (in the water, a wreck, a ruin) hears nothing specific when things go wrong aboard:
    /// the crew's reports are scattered chat lines. Now a crewmate radios them a summary — boarders, breaches and
    /// flooding, fire, crew down, husk infections, no power — as soon as it starts or gets worse (and again every
    /// minute while it's serious, every two otherwise), with "come back" when it's serious. The escort out with them
    /// says it if there is one, else whoever aboard has a working radio. 2.20.6, docked at our own station: a player in the
    /// station hears the sub's serious news ("船上有火，快回船"), a player on the sub hears the station's trouble where people
    /// are (<see cref="DamageControl.StationLevelNow"/>, intruders or someone down there), and a player away hears both.
    /// </summary>
    internal static partial class SubAlert
    {
        internal static Module Register() => new Module("船況通報") { Tick = (m, c) => Update(), Reset = Reset };

        private const double Interval = 2.0;
        private const double RepeatUrgent = 60.0;
        private const double RepeatWarn = 120.0;
        private const float InfectedShown = 5f;

        private sealed class Said
        {
            public int Level;
            public double Time;
            public string Text;
            /// <summary>What the news is about: the sub (true) or our station.</summary>
            public bool Sub = true;
            /// <summary>Since when nothing has been wrong (NaN while something is).</summary>
            public double QuietSince = double.NaN;
        }

        /// <summary>Quiet this long before "it's calm again" (boarders hop between rooms, infections hover around a value).</summary>
        private const double QuietFor = 20.0;

        private static readonly Dictionary<Character, Said> said = new Dictionary<Character, Said>();
        /// <summary>2.22.10 live check (stableline): when each downed player was last told someone is on the way.</summary>
        private static readonly Dictionary<Character, double> promised = new Dictionary<Character, double>();
        /// <summary>How long after "someone is on the way" the live check looks again (s).</summary>
        private const double PromiseCheck = 60.0;
        private static double nextUpdate;

        public static void Reset()
        {
            said.Clear();
            nextUpdate = 0.0;
            StableHeld = 0;
            HoldingBroken = 0;
            promised.Clear();
            ResetTold();
            ResetAir();
        }

        public static void Update()
        {
            if (!Config.IsAuthority || !Config.Enabled || !Awareness.Settings.AwayAlerts) { return; }
            double now = Timing.TotalTime;
            if (!Cadence.Due(ref nextUpdate, now, Interval)) { return; }
            var mainSub = Submarine.MainSub;
            if (mainSub == null) { return; }
            List<string> parts = null, stationParts = null;
            var subFacts = new List<Fact>();
            var stationFacts = new List<Fact>();
            int level = -1, stationLevel = -1;
            foreach (var player in Character.CharacterList)
            {
                if (player.IsBot || player.Removed || player.IsDead || !player.IsHuman || !player.OnOurTeam()) { continue; }
                CheckPromise(player, now);
                var watch = Watch(player);
                said.TryGetValue(player, out var last);
                if (watch == Place.None || (last != null && last.Sub != (watch != Place.OnSub)))
                {
                    if (last != null && last.Level >= 2 && last.Sub)
                    {
                        Log.Line($"[CWP 船況] {player.Name} 回到船上了", Color.LightGreen);
                    }
                    said.Remove(player);
                    if (watch == Place.None) { continue; }
                    last = null;
                }
                if (level < 0)
                {
                    WorldState.Refresh();
                    parts = Status(mainSub, out level, subFacts);
                    stationParts = StationStatus(out stationLevel, stationFacts);
                }
                bool aboutSub = watch != Place.OnSub;
                int heard = Heard(watch == Place.Away, watch == Place.InStation, level, stationLevel);
                var news = watch == Place.Away ? parts.Concat(stationParts.Select(p => $"哨站{p}")).ToList() : aboutSub ? parts : stationParts;
                string where = aboutSub ? "船上" : "哨站";
                if (heard == 0)
                {
                    if (last == null) { continue; }
                    if (double.IsNaN(last.QuietSince)) { last.QuietSince = now; }
                    if (now - last.QuietSince < QuietFor) { continue; }
                    if (last.Level >= 1 && Fixes.CombatStableLine.On && Hurt(player))
                    {
                        // 2.22.8 K5 (FIXPLAN-1218 8C-11, <CombatFixes stableline>): 「穩定下來了」 to a player at 0 % life (12-18).
                        // Someone is on the way to them: say so; nobody yet: no "stable" line until they are up or someone goes.
                        if (Helper(player) is not Character helper) { continue; }
                        StableHeld++;
                        if (!promised.ContainsKey(player)) { promised[player] = now; }
                        SpeakTo(player, Talk.Report, Lines.Get("combat.alert.holding", "[player]，[where]穩住了，你撐著，[name]過去了。",
                            ("player", player.DisplayName), ("where", aboutSub ? Lines.Get("combat.alert.where.sub", "船上") : Lines.Get("combat.alert.where.station", "哨站")),
                            ("name", helper.DisplayName)), "cwpawayok", 30f);
                        Log.Key(LogArea.Combat, $"[CWP 船況] → {player.Name}：{where}穩住了，他倒下或命危 → 不說「穩定下來」，說 {helper.Name} 過去了（stableline）", Color.LightGreen);
                    }
                    else if (last.Level >= 1)
                    {
                        SpeakTo(player, Talk.Report, $"{player.DisplayName}，{where}的狀況穩定下來了。", "cwpawayok", 30f);
                        Log.Line($"[CWP 船況] → {player.Name}：{where}的狀況穩定下來了", Color.LightGreen);
                    }
                    said.Remove(player);
                    continue;
                }
                var facts = watch == Place.Away ? subFacts.Concat(stationFacts).ToList() : aboutSub ? subFacts : stationFacts;
                Report(player, last, heard, news, facts, aboutSub, watch, now);
            }
            foreach (var gone in said.Keys.Where(c => c.Removed || c.IsDead).ToList()) { said.Remove(gone); }
        }

        /// <summary>8C-11: "calm again" lines turned into "someone is coming" for a downed player this round (the 戰鬥協助 round line reads it).</summary>
        internal static int StableHeld { get; private set; }

        /// <summary>2.22.10 live check (stableline): "someone is on the way" said to a player still down 60 s later with no live care lease on him.</summary>
        internal static int HoldingBroken { get; private set; }

        /// <summary>
        /// 2.22.10 live check (stableline): <see cref="PromiseCheck"/> s after the holding line, a player still down or critical
        /// whom no live Treat/Carry/Extract/Boarding lease points at (<see cref="Helper"/>) counts once, with one line.
        /// </summary>
        private static void CheckPromise(Character player, double now)
        {
            if (!promised.TryGetValue(player, out double at) || now - at < PromiseCheck) { return; }
            promised.Remove(player);
            if (!Hurt(player) || Helper(player) != null) { return; }
            HoldingBroken++;
            Log.Key(LogArea.Combat, $"[CWP 船況]（自檢）{now - at:0} 秒前對 {player.Name} 說有人過去，他還倒著，沒有人的工作指向他（stableline）", Color.Orange);
        }

        /// <summary>8C-11: the player is down or in critical state (vanilla incapacitated, or CWP triage's critical).</summary>
        private static bool Hurt(Character player) => player.IsIncapacitated || Triage.Critical(player);

        /// <summary>
        /// 8C-11: the bot on its way to the player: a live, not parked first-aid, carry, extraction or boarding-cover lease on them (the
        /// board's own record of who goes). Null: nobody yet.
        /// </summary>
        private static Character Helper(Character player)
        {
            var table = Leases.Table;
            for (int i = 0; i < table.Count; i++)
            {
                var lease = table[i];
                // Review combat-7: a parked lease's bot went to other work (still Live until it ends), so it isn't "on its way".
                if (!lease.Live || lease.State == LeaseState.Parked || lease.Key.Target != player.ID || lease.Bot == null || lease.Bot.IsIncapacitated) { continue; }
                if (lease.Key.Kind is WorkKind.Treat or WorkKind.Carry or WorkKind.Extract or WorkKind.Boarding) { return lease.Bot; }
            }
            return null;
        }

        /// <summary>
        /// How serious the news a player hears is (0: none; checked by cwp:selftest): away, the sub's and the station's;
        /// in our joined station, only the sub's serious news (level 2: come back); on the sub at home, the station's (all
        /// of it is about people there).
        /// </summary>
        internal static int Heard(bool away, bool inStation, int subLevel, int stationLevel) =>
            away ? System.Math.Max(subLevel, stationLevel) : inStation ? (subLevel >= 2 ? subLevel : 0) : stationLevel;

        /// <summary>Where a player is, for which news it hears.</summary>
        private enum Place { None, Away, InStation, OnSub }

        /// <summary>
        /// Away (the water, a wreck, a ruin): the sub's news; docked at our station (joined), in the station: the sub's serious
        /// news; on the sub: the station's serious news; otherwise none.
        /// </summary>
        private static Place Watch(Character player)
        {
            if (Escort.IsAway(player)) { return Place.Away; }
            if (!HomeScope.Joined || HomeScope.Station == null) { return Place.None; }
            if (HomeScope.InStation(player)) { return Place.InStation; }
            return WorldState.IsAboard(player, Submarine.MainSub) ? Place.OnSub : Place.None;
        }

        /// <summary>Says the news if it got worse, or again after a while.</summary>
        private static void Report(Character player, Said last, int level, List<string> parts, List<Fact> facts, bool aboutSub, Place watch, double now)
        {
            if (last != null) { last.QuietSince = double.NaN; }
            string text = string.Join("、", parts);
            // Worse = a higher level than the last report (a dip and back within the quiet time doesn't count).
            bool worse = last == null || level > last.Level;
            double repeat = level >= 2 ? RepeatUrgent : RepeatWarn;
            if (!worse && (now - last.Time < repeat || (text == last.Text && level < 2))) { return; }
            said[player] = new Said { Level = level, Time = now, Text = text, Sub = aboutSub };
            var speaker = Speaker(player);
            bool escort = speaker != null && Escort.Of(speaker)?.Charge == player;
            string tail = !aboutSub ? "那邊有人，過去幫忙！" : level >= 2 ? (escort ? "我們快回船！" : "快回船！") : "";
            string line = PhraseBook.Text($"{player.DisplayName}，{(aboutSub ? "船上" : "哨站")}{text}！{tail}");
            // alerttell: the news goes out on the speaker's radio whether or not its chat line shows (<Speech mute="船況">, talk
            // off or a gap only hide the words from the player): the crew learns the same as with the line said.
            bool spoken = speaker != null && Speak(speaker, Talk.Alert, line, "cwpawayalert", 0f);
            if (speaker != null && (spoken || Speech.CanSpeak(speaker))) { Told(speaker, facts, now, muted: !spoken); }
            string at = watch == Place.Away ? "在外面" : watch == Place.InStation ? "在哨站" : "在船上";
            Log.Line($"[CWP 船況] → {player.Name}（{at}）：{(aboutSub ? "" : "哨站")}{text}{(level >= 2 && aboutSub ? "｜叫回船" : "")}（{speaker?.Name ?? "沒有能通話的船員"}）",
                level >= 2 ? Color.Orange : Color.LightBlue);
        }

        /// <summary>
        /// Our station's trouble where people are (2.20.6; all level 2, empty rooms aren't news): water, breaches or fire in an
        /// occupied room (<see cref="DamageControl.StationLevelNow"/>), intruders in the station, a crewmate down there.
        /// </summary>
        private static List<string> StationStatus(out int level, List<Fact> facts)
        {
            level = 0;
            var parts = new List<string>();
            if (HomeScope.Station == null || !HomeScope.Joined) { return parts; }
            if (DamageControl.StationLevelNow >= 2)
            {
                level = 2;
                int breaches = DamageControl.StationBreaches.Count, flooded = DamageControl.StationFlooded;
                if (breaches > 0 || flooded > 0) { parts.Add($"有人的地方進水（破洞 {breaches} 個、淹水 {flooded} 間）"); }
                if (breaches > 0) { AddFacts(facts, Awareness.Kind.Breach, DamageControl.StationBreaches); }
                if (FireFighting.ActiveAt(HomePlace.Station))
                {
                    parts.Add("起火");
                    AddFacts(facts, Awareness.Kind.Fire, FireFighting.BurningRooms.Where(h => HomeScope.PlaceOf(h.Submarine) == HomePlace.Station));
                }
            }
            var intruders = WorldState.Intruders.Where(c => !c.Removed && !c.IsDead && HomeScope.InStation(c)).ToList();
            if (intruders.Count > 0)
            {
                level = 2;
                parts.Add($"有 {intruders.Count} 個敵人（{string.Join("、", intruders.Select(c => c.DisplayName).Distinct().Take(3))}）");
                AddFacts(facts, Awareness.Kind.Intruder, intruders);
            }
            var down = Character.CharacterList.Where(c => c.IsHuman && c.OnOurTeam() && !c.IsDead && !c.Removed && c.IsIncapacitated && HomeScope.InStation(c)).ToList();
            if (down.Count > 0)
            {
                level = 2;
                parts.Add($"{string.Join("、", down.Take(3).Select(c => c.Name))} 倒地");
                AddFacts(facts, Awareness.Kind.Patient, down.Take(3));
            }
            return parts;
        }

        /// <summary>
        /// What is wrong aboard; level 2 = come back (boarders, crisis, crew down, no power), 1 = worth knowing. 2.21.1: the
        /// facts said (boarders, the named downed, the breaches, the burning rooms) go into <paramref name="facts"/> for alerttell.
        /// </summary>
        private static List<string> Status(Submarine mainSub, out int level, List<Fact> facts)
        {
            level = 0;
            var parts = new List<string>();
            // Intruders in our station are the station's news (StationStatus), not "boarded".
            var known = WorldState.Intruders.Where(c => !c.Removed && !c.IsDead).ToList();
            var intruders = known.Where(c => !HomeScope.InStation(c)).ToList();
            if (intruders.Count > 0)
            {
                level = 2;
                var names = intruders.GroupBy(c => c.DisplayName).Select(g => g.Count() > 1 ? $"{g.Key}×{g.Count()}" : g.Key);
                parts.Add($"有 {intruders.Count} 個敵人登艦（{string.Join("、", names.Take(3))}）");
                AddFacts(facts, Awareness.Kind.Intruder, intruders);
            }
            else if (WorldState.Boarded && known.Count == 0)
            {
                // Out of sight for a moment (they hop between rooms): still boarded.
                level = 2;
                parts.Add("有敵人登艦");
            }
            var crew = Character.CharacterList.Where(c => c.IsHuman && c.OnOurTeam() && !c.IsDead && !c.Removed && WorldState.IsAboard(c, mainSub)).ToList();
            var down = crew.Where(c => c.IsIncapacitated).ToList();
            if (down.Count > 0)
            {
                level = 2;
                parts.Add($"{string.Join("、", down.Take(3).Select(c => c.Name))} 倒地");
                AddFacts(facts, Awareness.Kind.Patient, down.Take(3));
            }
            var dead = Character.CharacterList.Count(c => c.IsHuman && c.OnOurTeam() && c.IsDead && !c.Removed && WorldState.IsAboard(c, mainSub));
            if (DamageControl.Level >= 2)
            {
                level = 2;
                parts.Add($"危急（{DamageControl.CrisisReason}）");
            }
            else if (DamageControl.Breaches > 0)
            {
                level = System.Math.Max(level, 1);
                parts.Add($"破洞 {DamageControl.Breaches} 個{(DamageControl.FloodedRooms > 0 ? $"、淹水 {DamageControl.FloodedRooms} 間" : "")}");
            }
            // The breaches are told at every level (a crisis says only "危急" aloud, but whoever hears it learns them too).
            if (DamageControl.Breaches > 0) { AddFacts(facts, Awareness.Kind.Breach, DamageControl.KnownBreaches); }
            if (FireFighting.Active)
            {
                level = System.Math.Max(level, 1);
                parts.Add("起火");
                AddFacts(facts, Awareness.Kind.Fire, FireFighting.BurningRooms.Where(h => WorldState.IsCrewSub(h.Submarine)));
            }
            if (DamageControl.ReactorUrgent)
            {
                level = 2;
                parts.Add("沒有動力");
            }
            var infected = crew.Where(c => Husks.Strength(c, out var prefab) >= Shown(prefab)).ToList();
            if (infected.Count > 0)
            {
                level = System.Math.Max(level, infected.Any(c => Husks.Strength(c, out _) >= 50f) ? 2 : 1);
                parts.Add($"{infected.Count} 人感染畫皮寄生蟲");
            }
            // 2.22.0 <ShipFixes airalert>: the air and lethal-pressure countdowns the crew knows (SubAlert.Air).
            if (Fixes.AirAlert.On) { AirParts(parts, ref level); }
            if (dead > 0) { parts.Add($"已經有 {dead} 人陣亡"); }
            return parts;
        }

        /// <summary>The escort out with the player, else a conscious crewmate whose radio works.</summary>
        private static Character Speaker(Character player)
        {
            var escort = Escort.TeamOf(player).Select(e => e.character).FirstOrDefault(c => !c.IsIncapacitated);
            if (escort != null) { return escort; }
            return Character.CharacterList
                .Where(c => c.IsBot && c.OnOurTeam() && !c.IsDead && !c.IsIncapacitated && !c.Removed && ChatMessage.CanUseRadio(c, out _))
                .OrderByDescending(c => c.Info?.Job?.Prefab?.Identifier == "captain" ? 1 : 0)
                .FirstOrDefault();
        }

        /// <summary>Says it on the radio; true if it was said (or queued).</summary>
        private static bool Speak(Character speaker, Talk kind, string text, string id, float cooldown) =>
            Speech.Say(speaker, kind, Topic.SubAlert, text, id, cooldown);

        private static void SpeakTo(Character player, Talk kind, string text, string id, float cooldown)
        {
            var speaker = Speaker(player);
            if (speaker != null) { Speak(speaker, kind, text, id, cooldown); }
        }
    }
}
