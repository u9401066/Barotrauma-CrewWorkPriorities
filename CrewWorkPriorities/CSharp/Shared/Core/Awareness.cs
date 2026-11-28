using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What the crew knows. A fire, breach, damaged device, injured crewmate, intruder or overheating reactor only
    /// drives the crew once someone perceived it: seen or heard by a crew member (bot or player), shown on a status
    /// monitor, sensed by a skilled crew member nearby, or announced by an alarm. Whoever finds it reports it like
    /// vanilla does (chat line + report icon): over the radio to everyone whose headset receives it, otherwise only
    /// to those within earshot. Room water/oxygen levels are what someone last saw (forgotten after a minute).
    /// </summary>
    internal static class Awareness
    {
        /// <summary>
        /// Line of sight that counts windows, uncached. 1.15's <see cref="Character.CanSeeTarget"/> caches the answer for a
        /// second per target without the window flag, shared with vanilla's own no-window checks (so either would get the
        /// other's answer).
        /// </summary>
        internal static bool SeesThroughWindows(Character c, ISpatialEntity target)
        {
            if (c == null || target == null) { return false; }
            ISpatialEntity eye = (ISpatialEntity)c.AnimController?.GetLimb(LimbType.Head) ?? (ISpatialEntity)c.AnimController?.GetLimb(LimbType.Torso) ?? c;
            return target is Character tc
                ? ISpatialEntity.IsCharacterVisible(tc, eye, seeThroughWindows: true)
                : ISpatialEntity.CheckVisibility(target, eye, seeThroughWindows: true);
        }

        /// <summary>&lt;Awareness&gt;: what the crew knows, how it spreads, and how far apart report lines go out.</summary>
        internal static class Settings
        {
            /// <summary>The crew only acts on what someone perceived (off = everything aboard is known at once).</summary>
            public static bool Enabled = true;
            public static float HearRange = 600f;
            public static float ShoutRange = 800f;
            /// <summary>Repair skill at which a crew member senses a failing device nearby without seeing it (0 = off).</summary>
            public static float SenseSkill = 60f;
            public static float SenseRange = 1000f;
            /// <summary>Single player: the player character reports what the player sees, like the bots do.</summary>
            public static bool PlayerReports = true;
            /// <summary>A player away from the sub hears over the radio when things go wrong aboard (and to come back when serious).</summary>
            public static bool AwayAlerts = true;
            /// <summary>Crew report lines in chat: at least this many seconds apart crew-wide (0 = vanilla, no limit).</summary>
            public static float ChatInterval = 2f;
            /// <summary>The same bot reports in chat at most once per this many seconds.</summary>
            public static float ChatPerBot = 8f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                HearRange = r.Float("hearing", 600f, 0f, 5000f);
                ShoutRange = r.Float("shout", 800f, 0f, 5000f);
                SenseSkill = r.Float("skill", 60f, 0f, 200f);
                SenseRange = r.Float("skillrange", 1000f, 0f, 5000f);
                PlayerReports = r.Bool("playerreports", true);
                AwayAlerts = r.Bool("awayalerts", true);
                ChatInterval = r.Float("chatinterval", 2f, 0f, 60f);
                ChatPerBot = r.Float("chatperbot", 8f, 0f, 300f);
            }
        }

        public enum Kind { Fire, Breach, Device, Patient, Intruder, Overheat }

        private sealed class Event
        {
            public Kind Kind;
            public Entity Target;
            public Hull Hull;
            public Vector2 Position;
            public Submarine Sub;
            /// <summary>Heard within this distance (0 = silent).</summary>
            public float Noise;
            public bool Alive;
            /// <summary>Went out over the radio (or an alarm): no need to report it again.</summary>
            public bool Broadcast;
            public bool Alarmed;
            public readonly HashSet<Character> Knowers = new HashSet<Character>();
        }

        /// <summary>A room's water/oxygen level nobody has looked at for this long counts as normal again.</summary>
        private const double ObservationTtl = 60.0;
        private const double DetectorRescan = 15.0;
        private const float OutsideSight = 1500f;
        /// <summary>The same chat line from anyone in the crew is not repeated within this many seconds.</summary>
        private const double RepeatLine = 30.0;
        private static readonly Identifier[] ReportOrders =
        {
            "reportfire".ToIdentifier(), "reportbreach".ToIdentifier(), "reportbrokendevices".ToIdentifier(),
            "requestfirstaid".ToIdentifier(), "reportintruders".ToIdentifier(), Identifier.Empty,
        };
        private static readonly string[] KindNames = { "火災", "破洞", "損壞裝置", "傷患", "入侵者", "反應爐過熱" };

        private static readonly Dictionary<(Kind, Entity), Event> events = new Dictionary<(Kind, Entity), Event>();
        private static readonly Dictionary<Hull, (float Water, float Oxygen, double Time)> observed = new Dictionary<Hull, (float, float, double)>();
        private static readonly List<Character> crew = new List<Character>();
        private static readonly Dictionary<Character, WifiComponent> radioOut = new Dictionary<Character, WifiComponent>();
        private static readonly List<ItemComponent> detectors = new List<ItemComponent>();
        private static readonly List<(Character Who, Event Event, string How)> finders = new List<(Character, Event, string)>();
        private static readonly HashSet<Hull> seen = new HashSet<Hull>();
        private static readonly List<(Kind, Entity)> stale = new List<(Kind, Entity)>();
        private static readonly List<(string Source, string What)> alarms = new List<(string, string)>();
        private static double nextDetectorScan;
        private static bool speaking;
        private static bool saying;

        private sealed class Told
        {
            public readonly List<string> News = new List<string>();
            public readonly HashSet<Character> Heard = new HashSet<Character>();
            public bool Radio;
        }

        // Chat throttle: crew-wide gap, per-bot gap, identical lines.
        private static readonly Identifier[] UrgentReports =
        {
            "reportfire".ToIdentifier(), "requestfirstaid".ToIdentifier(), "reportintruders".ToIdentifier(),
        };
        private static readonly Dictionary<Character, double> nextLineBy = new Dictionary<Character, double>();
        private static readonly Dictionary<string, double> recentLines = new Dictionary<string, double>();
        private static readonly List<string> oldLines = new List<string>();
        private static double nextLine;
        private static (Character Giver, Identifier Order, double Time) lastOrder;
        private static int mutedLines;

        /// <summary>Off: everything counts as known (old omniscient behaviour).</summary>
        public static bool Enabled => Settings.Enabled && Config.IsAuthority;

        public static void Reset()
        {
            events.Clear();
            observed.Clear();
            detectors.Clear();
            nextDetectorScan = 0;
            nextLineBy.Clear();
            recentLines.Clear();
            nextLine = 0;
            lastOrder = default;
            mutedLines = 0;
        }

        /// <summary>Some crew member knows about it.</summary>
        public static bool Known(Kind kind, Entity target) =>
            !Enabled || (target != null && events.TryGetValue((kind, target), out var e) && e.Knowers.Count > 0);

        public static bool Knows(Character c, Kind kind, Entity target) =>
            !Enabled || (target != null && events.TryGetValue((kind, target), out var e) && e.Knowers.Contains(c));

        /// <summary>The room's water level as last seen by the crew (unseen = dry).</summary>
        public static float Water(Hull hull) => !Enabled ? hull.WaterPercentage : Observation(hull, out var o) ? o.Water : 0f;

        public static float Oxygen(Hull hull) => !Enabled ? hull.OxygenPercentage : Observation(hull, out var o) ? o.Oxygen : 100f;

        public static float WaterVolume(Hull hull) => !Enabled ? hull.WaterVolume : Water(hull) / 100f * hull.Volume;

        private static bool Observation(Hull hull, out (float Water, float Oxygen, double Time) o) =>
            observed.TryGetValue(hull, out o) && Timing.TotalTime - o.Time < ObservationTtl;

        public static void Refresh()
        {
            if (!Enabled || Submarine.MainSub == null)
            {
                if (events.Count > 0 || observed.Count > 0) { Reset(); }
                return;
            }
            double now = Timing.TotalTime;
            ScanEvents(Submarine.MainSub);
            GatherCrew();
            if (now >= nextDetectorScan)
            {
                nextDetectorScan = now + DetectorRescan;
                ScanDetectors();
            }
            finders.Clear();
            alarms.Clear();
            Alarms(now);
            foreach (var c in crew) { Perceive(c, now); }
            Share();
            if (alarms.Count > 0)
            {
                string list = string.Join("；", alarms.GroupBy(a => a.Source).Select(g => $"{g.Key}：{Counted(g.Select(a => a.What).ToList())}"));
                DebugConsole.NewMessage($"[CWP] 警報：{list} → 船上的人都知道了", Color.Orange);
            }
        }

        /// <summary>"A×3、B" (identical entries merged), at most <paramref name="limit"/> distinct ones.</summary>
        private static string Counted(List<string> items, int limit = 4)
        {
            var groups = items.GroupBy(s => s).Select(g => g.Count() > 1 ? $"{g.Key}×{g.Count()}" : g.Key).ToList();
            return string.Join("、", groups.Take(limit)) + (groups.Count > limit ? $" 等 {items.Count} 件" : "");
        }

        // ---------------------------------------------------------------- what is going on

        private static void ScanEvents(Submarine mainSub)
        {
            foreach (var e in events.Values) { e.Alive = false; }
            float hear = Settings.HearRange;
            foreach (var hull in Hull.HullList)
            {
                if (hull.FireSources.Count > 0 && WorldState.IsCrewSub(hull.Submarine)) { Touch(Kind.Fire, hull, hull, hull.WorldPosition, hear); }
            }
            foreach (var gap in Gap.GapList)
            {
                if (!DamageControl.IsLeak(gap)) { continue; }
                var hull = gap.FlowTargetHull ?? gap.linkedTo.OfType<Hull>().FirstOrDefault();
                // Water rushing in through the hull is loud; a hole in an inner wall isn't.
                Touch(Kind.Breach, gap, hull, gap.WorldPosition, gap.IsRoomToRoom ? 0f : hear);
            }
            foreach (var item in Item.RepairableItems)
            {
                if (item.Removed || !WorldState.IsCrewSub(item.Submarine) || !item.Repairables.Any(r => r.IsBelowRepairThreshold)) { continue; }
                // A device that just broke down sparks and goes silent; a worn one is only noticed by looking.
                Touch(Kind.Device, item, item.CurrentHull, item.WorldPosition, item.Condition <= 0f ? hear * 0.5f : 0f);
            }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead) { continue; }
                if (c.IsHuman && c.IsOnPlayerTeam)
                {
                    // Out in the water counts too: a headset reaches the crew.
                    bool outside = c.Submarine == null && c.CurrentHull == null;
                    if (!outside && (c.CurrentHull == null || !WorldState.IsCrewSub(c.Submarine))) { continue; }
                    if (c.IsIncapacitated || AIObjectiveRescueAll.GetVitalityFactor(c) < Patches.CareThreshold(null, null, c))
                    {
                        Touch(Kind.Patient, c, c.CurrentHull, c.WorldPosition, 0f);
                    }
                }
                else if (WorldState.IsHostile(c) && WorldState.IsInside(c, mainSub))
                {
                    float noise = Math.Min(c.AiTarget?.SoundRange ?? 0f, hear * 3f);
                    Touch(Kind.Intruder, c, c.CurrentHull ?? c.AnimController?.CurrentHull, c.WorldPosition, noise);
                }
            }
            foreach (var reactor in DamageControl.Reactors)
            {
                if (!reactor.Item.Removed && DamageControl.IsOverheating(reactor))
                {
                    Touch(Kind.Overheat, reactor.Item, reactor.Item.CurrentHull, reactor.Item.WorldPosition, 0f);
                }
            }
            stale.Clear();
            foreach (var pair in events)
            {
                if (!pair.Value.Alive) { stale.Add(pair.Key); }
                else { pair.Value.Knowers.RemoveWhere(k => k.Removed || k.IsDead); }
            }
            foreach (var key in stale) { events.Remove(key); }
        }

        private static void Touch(Kind kind, Entity target, Hull hull, Vector2 position, float noise)
        {
            if (!events.TryGetValue((kind, target), out var e))
            {
                e = new Event { Kind = kind, Target = target };
                events[(kind, target)] = e;
            }
            e.Alive = true;
            e.Hull = hull;
            e.Position = position;
            e.Sub = target.Submarine ?? hull?.Submarine;
            e.Noise = noise;
        }

        private static void GatherCrew()
        {
            crew.Clear();
            radioOut.Clear();
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || c.IsUnconscious || !c.IsHuman || !c.IsOnPlayerTeam) { continue; }
                crew.Add(c);
                if (c.SpeechImpediment < 100f && ChatMessage.CanUseRadio(c, out var radio)) { radioOut[c] = radio; }
            }
        }

        // ---------------------------------------------------------------- alarms

        /// <summary>Smoke and water detectors whose output is wired to something (an alarm, a light…).</summary>
        private static void ScanDetectors()
        {
            detectors.Clear();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !WorldState.IsCrewSub(item.Submarine)) { continue; }
                ItemComponent detector = item.GetComponent<SmokeDetector>();
                detector ??= item.GetComponent<WaterDetector>();
                if (detector == null || item.Connections == null) { continue; }
                if (item.Connections.Any(c => c.Name == "signal_out" && c.IsConnectedToSomething())) { detectors.Add(detector); }
            }
        }

        private static void Alarms(double now)
        {
            foreach (var reactor in DamageControl.Reactors)
            {
                // The vanilla meltdown siren.
                if (reactor.TemperatureCritical && events.TryGetValue((Kind.Overheat, reactor.Item), out var e)) { Alarm(e, reactor.Item.Name); }
            }
            foreach (var detector in detectors)
            {
                var item = detector.Item;
                if (item.Removed || item.CurrentHull is not Hull hull) { continue; }
                if (detector is SmokeDetector smoke && smoke.FireInRange)
                {
                    foreach (var other in hull.GetConnectedHulls(includingThis: true, searchDepth: 10, ignoreClosedGaps: true))
                    {
                        if (!events.TryGetValue((Kind.Fire, other), out var e)) { continue; }
                        if (other.FireSources.Any(fs => fs.IsInDamageRange(item.WorldPosition, Math.Max(fs.DamageRange * 2f, 500f)))) { Alarm(e, item.Name); }
                    }
                }
                else if (detector is WaterDetector water && water.WaterDetected && !hull.IsWetRoom)
                {
                    Observe(hull, now);
                    foreach (var gap in hull.ConnectedGaps)
                    {
                        if (!gap.IsRoomToRoom && events.TryGetValue((Kind.Breach, gap), out var e)) { Alarm(e, item.Name); }
                    }
                }
            }
        }

        private static void Alarm(Event e, string source)
        {
            foreach (var c in crew)
            {
                if (WorldState.IsCrewSub(c.Submarine)) { e.Knowers.Add(c); }
            }
            e.Broadcast = true;
            if (e.Alarmed) { return; }
            e.Alarmed = true;
            alarms.Add((source, Describe(e)));
        }

        // ---------------------------------------------------------------- perception

        private static void Perceive(Character c, double now)
        {
            seen.Clear();
            var visible = c.IsBot && c.AIController != null ? c.AIController.VisibleHulls : c.GetVisibleHulls();
            if (visible != null)
            {
                foreach (var h in visible) { if (h != null) { seen.Add(h); } }
            }
            if (c.CurrentHull != null) { seen.Add(c.CurrentHull); }
            foreach (var h in seen) { Observe(h, now); }
            var monitor = Monitor(c);
            if (monitor != null && monitor.EnableHullStatus)
            {
                foreach (var h in Hull.HullList)
                {
                    if (SameSub(monitor.Item.Submarine, h.Submarine)) { Observe(h, now); }
                }
            }
            foreach (var e in events.Values)
            {
                if (e.Knowers.Contains(c)) { continue; }
                string how = Perceives(c, e, monitor);
                if (how == null) { continue; }
                e.Knowers.Add(c);
                finders.Add((c, e, how));
            }
        }

        private static string Perceives(Character c, Event e, MiniMap monitor)
        {
            switch (e.Kind)
            {
                case Kind.Overheat:
                    // Only the reactor panel shows it (the siren is an alarm).
                    if (c.SelectedItem == e.Target || c.SelectedSecondaryItem == e.Target) { return "看到"; }
                    return Senses(c, e) ? "技能" : null;
                case Kind.Patient when e.Target == c:
                    return "自己";
                case Kind.Intruder when ((Character)e.Target).InDetectable:
                    return Hears(c, e) ? "聽到" : null;
                case Kind.Patient when e.Hull == null:
                    return Spots(c, (Character)e.Target) ? "看到" : null;
            }
            if (Sees(e)) { return "看到"; }
            if (Hears(c, e)) { return "聽到"; }
            if (monitor != null && SameSub(monitor.Item.Submarine, e.Sub))
            {
                if (e.Kind == Kind.Breach && monitor.ShowHullIntegrity && !((Gap)e.Target).IsRoomToRoom) { return "監控"; }
                if (e.Kind == Kind.Device && monitor.EnableElectricalView) { return "監控"; }
            }
            if (e.Kind == Kind.Device && Senses(c, e)) { return "技能"; }
            return null;
        }

        private static bool Sees(Event e)
        {
            if (e.Target is Gap gap)
            {
                foreach (var entity in gap.linkedTo)
                {
                    if (entity is Hull h && seen.Contains(h)) { return true; }
                }
                return false;
            }
            return e.Hull != null && seen.Contains(e.Hull);
        }

        private static bool Hears(Character c, Event e) =>
            e.Noise > 0f && SameSub(c.Submarine, e.Sub) && Vector2.DistanceSquared(c.WorldPosition, e.Position) <= e.Noise * e.Noise;

        /// <summary>A crewmate out in the water, close by and in sight (through windows too).</summary>
        private static bool Spots(Character c, Character target) =>
            Vector2.DistanceSquared(c.WorldPosition, target.WorldPosition) <= OutsideSight * OutsideSight && SeesThroughWindows(c, target);

        /// <summary>Skilled enough to repair it: notices it acting up nearby, through walls.</summary>
        private static bool Senses(Character c, Event e)
        {
            if (Settings.SenseSkill <= 0f || e.Target is not Item item || !SameSub(c.Submarine, e.Sub)) { return false; }
            if (Vector2.DistanceSquared(c.WorldPosition, e.Position) > Settings.SenseRange * Settings.SenseRange) { return false; }
            foreach (var repairable in item.Repairables)
            {
                foreach (var skill in repairable.RequiredSkills)
                {
                    if (c.GetSkillLevel(skill.Identifier) >= Settings.SenseSkill) { return true; }
                }
            }
            return false;
        }

        /// <summary>A powered status monitor the character is using (directly or linked to the terminal it uses).</summary>
        private static MiniMap Monitor(Character c) => FindMonitor(c.SelectedItem) ?? FindMonitor(c.SelectedSecondaryItem);

        private static MiniMap FindMonitor(Item item)
        {
            if (item == null) { return null; }
            var map = item.GetComponent<MiniMap>();
            if (map == null)
            {
                foreach (var linked in item.linkedTo)
                {
                    if (linked is Item other && (map = other.GetComponent<MiniMap>()) != null) { break; }
                }
            }
            return map != null && map.HasPower ? map : null;
        }

        private static void Observe(Hull hull, double now) => observed[hull] = (hull.WaterPercentage, hull.OxygenPercentage, now);

        private static bool SameSub(Submarine a, Submarine b) => a != null && b != null && (a == b || a.IsConnectedTo(b));

        // ---------------------------------------------------------------- reporting

        /// <summary>
        /// Every finder tells those within earshot; anyone who knows and has a working radio reports it to the radio
        /// net (once per event). A crew member who only heard it shouted relays it over the radio.
        /// </summary>
        private static void Share()
        {
            var told = new Dictionary<Character, Told>();
            foreach (var (who, e, how) in finders)
            {
                // Goes out over the radio below.
                if (radioOut.ContainsKey(who) && !e.Broadcast) { continue; }
                var entry = Entry(told, who);
                int heard = Tell(who, e, null, entry.Heard);
                // Already announced (alarm, radio) and nobody new around: nothing to say.
                if (heard == 0 && e.Broadcast) { continue; }
                entry.News.Add(News(how, e));
                Say(who, e);
            }
            foreach (var e in events.Values)
            {
                if (e.Broadcast || e.Knowers.Count == 0) { continue; }
                Character reporter = null;
                WifiComponent radio = null;
                foreach (var (who, fe, _) in finders)
                {
                    if (fe == e && radioOut.TryGetValue(who, out radio)) { reporter = who; break; }
                }
                if (reporter == null)
                {
                    foreach (var k in e.Knowers)
                    {
                        if (radioOut.TryGetValue(k, out radio)) { reporter = k; break; }
                    }
                }
                if (reporter == null) { continue; }
                e.Broadcast = true;
                var entry = Entry(told, reporter);
                entry.Radio = true;
                Tell(reporter, e, radio, entry.Heard);
                string how = finders.FirstOrDefault(f => f.Who == reporter && f.Event == e).How ?? "轉報";
                entry.News.Add(News(how, e));
                Say(reporter, e);
            }
            foreach (var pair in told)
            {
                if (pair.Value.News.Count == 0) { continue; }
                DebugConsole.NewMessage($"[CWP] 感知：{pair.Key.Name} {Counted(pair.Value.News)} → {(pair.Value.Radio ? "無線電" : "喊話")}通報（{pair.Value.Heard.Count} 人得知）", Color.LightBlue);
            }
        }

        private static Told Entry(Dictionary<Character, Told> told, Character who)
        {
            if (!told.TryGetValue(who, out var entry)) { told[who] = entry = new Told(); }
            return entry;
        }

        private static string News(string how, Event e) => how == "自己" ? $"自己受傷（{Room(e)}）" : how + Describe(e);

        /// <summary>Crew who hear the reporter: on its radio net, or within shouting distance. Returns how many learned it.</summary>
        private static int Tell(Character reporter, Event e, WifiComponent radio, HashSet<Character> heard)
        {
            int count = 0;
            float shout = Settings.ShoutRange * Settings.ShoutRange;
            foreach (var c in crew)
            {
                if (c == reporter || e.Knowers.Contains(c)) { continue; }
                bool near = SameSub(c.Submarine, reporter.Submarine) && Vector2.DistanceSquared(c.WorldPosition, reporter.WorldPosition) <= shout;
                if (!near && (radio == null || !Receives(c, radio))) { continue; }
                e.Knowers.Add(c);
                heard.Add(c);
                count++;
            }
            return count;
        }

        internal static bool Receives(Character c, WifiComponent sender)
        {
            if (c.Inventory == null) { return false; }
            foreach (var item in c.Inventory.AllItems)
            {
                var wifi = item.GetComponent<WifiComponent>();
                if (wifi != null && wifi.LinkToChat && c.HasEquippedItem(item) && wifi.CanReceive(sender)) { return true; }
            }
            return false;
        }

        /// <summary>The vanilla report (report icon + chat line); skipped if the same report is still up. The chat line is throttled.</summary>
        private static void Say(Character reporter, Event e)
        {
            if (reporter.SpeechImpediment >= 100f || reporter.IsUnconscious) { return; }
            if (!reporter.IsBot && (GameMain.NetworkMember != null || !Settings.PlayerReports)) { return; }
            var id = ReportOrders[(int)e.Kind];
            // Out in the water there is no room for a report icon: call it in.
            if (e.Hull == null && e.Target is Character hurt)
            {
                string hurtLine = hurt == reporter ? "我在艙外受傷了，需要支援！" : $"{hurt.DisplayName} 在艙外受傷了！";
                // The player's own character (single player reports) speaks for the player, outside the bots' speech rules.
                if (reporter.IsBot) { Speech.Say(reporter, Talk.Help, Topic.Rescue, hurtLine, $"cwpoutsidehurt{hurt.ID}", 60f); }
                else { reporter.Speak(hurtLine, ChatMessageType.Radio, 0f, $"cwpoutsidehurt{hurt.ID}".ToIdentifier(), 60f); }
                return;
            }
            saying = true;
            try
            {
                if (id.IsEmpty)
                {
                    string text = $"{((Item)e.Target).Name}：{TextManager.Get("reactorwarningoverheating").Value.Replace('\n', ' ')}！";
                    reporter.Speak(text, ChatMessageType.Order, 0f, $"cwpoverheat{e.Target.ID}".ToIdentifier(), 30f);
                    return;
                }
                if (e.Hull == null || GameMain.GameSession?.CrewManager is not CrewManager crewManager || !OrderPrefab.Prefabs.TryGet(id, out var prefab)) { return; }
                var order = new Order(prefab, e.Hull, (e.Target as Item)?.Repairables.FirstOrDefault(), reporter);
                speaking = true;
                try
                {
                    if (!crewManager.AddOrder(order, order.FadeOutTime)) { return; }
                }
                finally { speaking = false; }
                reporter.Speak(order.GetChatMessage(string.Empty, e.Hull.DisplayName?.Value ?? string.Empty, givingOrderToSelf: false), ChatMessageType.Order);
            }
            finally { saying = false; }
        }

        // ---------------------------------------------------------------- chat throttle

        /// <summary>
        /// Report lines of the crew (vanilla and ours): crew-wide gap, per-bot gap, no identical line twice within
        /// <see cref="RepeatLine"/>. Fire, first aid and intruder reports skip the gaps. The report icon is kept.
        /// </summary>
        public static bool SpeakPrefix(Character __instance, string message, ChatMessageType? messageType)
        {
            try
            {
                if (messageType != ChatMessageType.Order || string.IsNullOrEmpty(message) || !Config.IsAuthority) { return true; }
                if (Settings.ChatInterval <= 0f && Settings.ChatPerBot <= 0f) { return true; }
                if (!(__instance.IsBot || saying) || !__instance.IsOnPlayerTeam) { return true; }
                return AllowLine(__instance, message);
            }
            catch (Exception e) { Patches.Log("Awareness.Speak", e); return true; }
        }

        private static bool AllowLine(Character who, string message)
        {
            double now = Timing.TotalTime;
            if (recentLines.TryGetValue(message, out double said) && now - said < RepeatLine) { mutedLines++; return false; }
            bool urgent = lastOrder.Giver == who && now - lastOrder.Time < 0.5 && UrgentReports.Contains(lastOrder.Order);
            if (!urgent && (now < nextLine || (nextLineBy.TryGetValue(who, out double next) && now < next))) { mutedLines++; return false; }
            nextLine = now + Settings.ChatInterval;
            nextLineBy[who] = now + Settings.ChatPerBot;
            if (recentLines.Count > 64)
            {
                oldLines.Clear();
                foreach (var pair in recentLines) { if (now - pair.Value >= RepeatLine) { oldLines.Add(pair.Key); } }
                foreach (var line in oldLines) { recentLines.Remove(line); }
            }
            recentLines[message] = now;
            return true;
        }

        private static string Room(Event e) => e.Hull?.DisplayName?.Value ?? "艙外";

        private static string Describe(Event e)
        {
            string room = Room(e);
            return e.Kind switch
            {
                Kind.Device => $"{((Item)e.Target).Name}（{room}）",
                Kind.Patient or Kind.Intruder => $"{KindNames[(int)e.Kind]} {((Character)e.Target).DisplayName}（{room}）",
                Kind.Overheat => $"{((Item)e.Target).Name}過熱",
                _ => $"{room}{KindNames[(int)e.Kind]}",
            };
        }

        // ---------------------------------------------------------------- vanilla reports

        /// <summary>A report made through the game (player report buttons, vanilla bots' reports): it went out as a chat line.</summary>
        public static void ReportProblemPostfix(Character reporter, Order order, Hull targetHull)
        {
            try { Reported(reporter, order, targetHull); }
            catch (Exception e) { Patches.Log("Awareness.ReportProblem", e); }
        }

        public static void AddOrderPostfix(Order order, bool __result)
        {
            if (!__result || order == null) { return; }
            lastOrder = (order.OrderGiver, order.Identifier, Timing.TotalTime);
            if (speaking) { return; }
            try { Reported(order.OrderGiver, order, order.TargetEntity as Hull); }
            catch (Exception e) { Patches.Log("Awareness.AddOrder", e); }
        }

        private static void Reported(Character reporter, Order order, Hull hull)
        {
            if (!Enabled || reporter == null || order == null || reporter.IsDead || !reporter.IsOnPlayerTeam) { return; }
            int index = Array.IndexOf(ReportOrders, order.Identifier);
            if (index < 0 || ReportOrders[index].IsEmpty) { return; }
            var kind = (Kind)index;
            var hulls = new HashSet<Hull>();
            if (hull != null) { hulls.Add(hull); }
            else { hulls.UnionWith(reporter.GetVisibleHulls()); }
            if (crew.Count == 0) { GatherCrew(); }
            ChatMessage.CanUseRadio(reporter, out var radio);
            var news = new List<string>();
            var heard = new HashSet<Character>();
            foreach (var e in events.Values)
            {
                if (e.Kind != kind || !(InHulls(e, hulls) || e.Target == reporter)) { continue; }
                // Single player reports run through both AddOrder and ReportProblem: log it once.
                bool fresh = e.Knowers.Add(reporter);
                int told = Tell(reporter, e, radio, heard);
                if (radio != null) { e.Broadcast = true; }
                if (fresh || told > 0) { news.Add(Describe(e)); }
            }
            if (news.Count == 0 || !Config.IsAuthority) { return; }
            DebugConsole.NewMessage($"[CWP] 感知：{reporter.Name} 回報 {Counted(news)} → {(radio != null ? "無線電" : "喊話")}（{heard.Count} 人得知）", Color.LightBlue);
        }

        private static bool InHulls(Event e, HashSet<Hull> hulls)
        {
            if (e.Target is Gap gap) { return gap.linkedTo.Any(l => l is Hull h && hulls.Contains(h)); }
            return e.Hull != null && hulls.Contains(e.Hull);
        }

        public static string Summary()
        {
            if (!Enabled) { return "感知：關閉（全知模式）"; }
            var parts = new List<string>();
            foreach (Kind kind in Enum.GetValues(typeof(Kind)))
            {
                int all = 0, known = 0;
                foreach (var e in events.Values)
                {
                    if (e.Kind != kind) { continue; }
                    all++;
                    if (e.Knowers.Count > 0) { known++; }
                }
                if (all > 0) { parts.Add($"{KindNames[(int)kind]} {known}/{all}"); }
            }
            string muted = mutedLines > 0 ? $"；聊天略過 {mutedLines} 行重複/過密回報" : "";
            return $"感知（已知/實際）：{(parts.Count > 0 ? string.Join("、", parts) : "無事件")}{muted}";
        }
    }
}
