using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Who spotted what, and where it comes from.</summary>
    internal static partial class Gunnery
    {
        private static bool Known(Character enemy, double now) =>
            contacts.TryGetValue(enemy, out var contact) && now - contact.Seen <= ContactMemory;

        /// <summary>
        /// What the crew sees outside: at a powered sonar or nav terminal everything in its range (passive mode: what
        /// is loud enough to show), at a turret's periscope the turret's reach, outside what is in sight, inside what is
        /// loud and close. New sonar contacts are called out.
        /// </summary>
        private static void Spot(Submarine mainSub, double now)
        {
            var sonars = new List<(Character who, Sonar sonar)>();
            var scopes = new List<(Character who, Gun gun)>();
            var inside = new List<Character>();
            var outside = new List<Character>();
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsHuman || !WorldState.IsAvailable(c)) { continue; }
                var selected = c.SelectedItem;
                if (selected?.GetComponent<Sonar>() is Sonar sonar && sonar.HasPower && selected.Condition > 0f) { sonars.Add((c, sonar)); }
                foreach (var g in guns)
                {
                    if (c.IsAnySelectedItem(g.Controller.Item)) { scopes.Add((c, g)); }
                }
                if (HomeScope.IsAtHome(c)) { inside.Add(c); }
                else { outside.Add(c); }
            }
            foreach (var enemy in Character.CharacterList)
            {
                if (!Outside(enemy)) { continue; }
                var (by, how) = Spotter(enemy, sonars, scopes, inside, outside);
                if (by == null) { continue; }
                bool fresh = !contacts.TryGetValue(enemy, out var contact);
                if (fresh) { contacts[enemy] = contact = new Contact { First = now, FirstHow = how }; }
                contact.Seen = now;
                contact.Pos = enemy.WorldPosition;
                contact.By = by;
                contact.How = how;
                if (fresh && (how == "聲納" || how == FarScopeHow))
                {
                    contact.Caller = by;
                    contact.CallVia = how;
                }
            }
            foreach (var gone in contacts.Where(kv => kv.Key.Removed || kv.Key.IsDead || now - kv.Value.Seen > ForgetAfter).Select(kv => kv.Key).ToList())
            {
                contacts.Remove(gone);
                reported.Remove(gone);
            }
        }

        private static (Character by, string how) Spotter(Character enemy, List<(Character who, Sonar sonar)> sonars,
            List<(Character who, Gun gun)> scopes, List<Character> inside, List<Character> outside)
        {
            Vector2 pos = enemy.WorldPosition;
            float sound = enemy.AiTarget?.SoundRange ?? 0f;
            // 2.21.1 (6c, <StationFixes sonarhide>): what vanilla never draws on the sonar (CharacterParams.HideInSonar) isn't seen on it.
            bool hidden = sonars.Count > 0 && SonarHidden(enemy);
            foreach (var (who, sonar) in hidden ? NoSonars : sonars)
            {
                float d = Vector2.Distance(pos, sonar.Item.WorldPosition);
                if (d <= sonar.Range && (sonar.CurrentMode != Sonar.Mode.Passive || d <= sound)) { return (who, "聲納"); }
            }
            foreach (var (who, g) in scopes)
            {
                float d = Vector2.Distance(pos, g.Item.WorldPosition);
                float reach = Math.Max(g.Turret.AIRange, 1000f) * ThreatReach;
                if (d <= reach) { return (who, "潛望鏡"); }
                // Along the barrel the lookout sees much farther; sweeping the turret covers its whole arc.
                if (Settings.Sweep && d <= reach * FarScope && InBeam(g, pos) &&
                    Submarine.CheckVisibility(ConvertUnits.ToSimUnits(g.Item.WorldPosition), ConvertUnits.ToSimUnits(pos), ignoreLevel: false, ignoreSubs: true, ignoreSensors: true) == null)
                {
                    return (who, FarScopeHow);
                }
            }
            foreach (var who in outside)
            {
                if (Vector2.Distance(pos, who.WorldPosition) <= OutsideSight && Awareness.SeesThroughWindows(who, enemy)) { return (who, "目視"); }
            }
            // Loud and close: thumping on the hull, a roar nearby (as intruder noise).
            float noise = Math.Min(sound, Awareness.Settings.HearRange * 3f);
            foreach (var who in inside)
            {
                if (Vector2.Distance(pos, who.WorldPosition) <= noise) { return (who, "聽到"); }
            }
            return (null, null);
        }

        /// <summary>
        /// The sonar operator calls out new contacts: a bot on the radio; a player's are called to the other players at the guns (2.25.2:
        /// Partners), the bots know them anyway. B8 (2.26.0): one sighting is one call. What a battle call has named isn't
        /// called again, the bots' new contacts are one line by whoever sees the nearest (two of them spoke in one instant), and while
        /// the battle stations (<paramref name="stations"/>) have still to say where the enemy is, nobody speaks before them.
        /// </summary>
        private static void Callout(Submarine mainSub, bool stations, double now)
        {
            foreach (var pair in contacts) { if (pair.Value.Caller != null && reported.Contains(pair.Key)) { pair.Value.Caller = null; } }
            var pending = contacts.Where(kv => kv.Value.Caller != null).OrderBy(kv => Vector2.DistanceSquared(kv.Key.WorldPosition, mainSub.WorldPosition)).ToList();
            foreach (var group in pending.Where(kv => !kv.Value.Caller.IsBot).GroupBy(kv => kv.Value.Caller)) { Call(group.ToList()); }
            if (stations && Settings.Callouts && !stationsCalled) { return; }
            // A bot's contact out of sight again, or in a fight too far away to matter, waits until it is back.
            var ours = pending.Where(kv => kv.Value.Caller?.IsBot == true && Known(kv.Key, now) && (!stations || WorthNaming(kv.Key, mainSub, now))).ToList();
            if (ours.Count > 0) { Call(ours); }

            void Call(List<KeyValuePair<Character, Contact>> group)
            {
                var (nearest, seen) = (group[0].Key, group[0].Value);
                var caller = seen.Caller;
                if (callouts.TryGetValue(caller, out double next) && now < next) { return; }
                callouts[caller] = now + CalloutInterval;
                string via = seen.CallVia == "聲納" ? "聲納" : "潛望鏡";
                foreach (var kv in group) { kv.Value.Caller = null; }
                string what = group.Count == 1 ? nearest.DisplayName : $"{group.Count} 個目標，最近的是 {nearest.DisplayName}";
                string where = Where(nearest, mainSub);
                Log($"[CWP] {via}：{caller.Name} 發現 {what}（{where}）", Color.LightBlue);
                if (caller.IsBot && WorldState.IsAvailable(caller) &&
                    Speech.Say(caller, Talk.Alert, Topic.Contact, $"{via}發現{what}，在{where}！", "cwpsonar", 0f))
                {
                    foreach (var kv in group) { reported.Add(kv.Key); }
                    sideSaid[Side(nearest, mainSub)] = now;
                }
                else if (caller.IsPlayer) { Partners.SonarContact(caller, nearest, group.Count, mainSub); }
            }
        }

        /// <summary>A hostile seen just now is named on the radio in a fight within this many metres, one out of sight within the second (guesses, 2.26.0).</summary>
        private const float NameSeen = 150f, NameLost = 60f;

        /// <summary>B8 (2.26.0): near enough to be named in a fight. On 12-23 the call to battle stations sent everybody's eyes to a creature 267 m away, last seen 40 s before.</summary>
        private static bool WorthNaming(Character enemy, Submarine mainSub, double now) =>
            Meters(enemy, mainSub) <= (!Awareness.Enabled || Known(enemy, now) ? NameSeen : NameLost);

        /// <summary>Direction and distance from the sub, e.g. "左下方 45 公尺".</summary>
        private static string Where(Character enemy, Submarine mainSub) =>
            $"{Bearings[Side(enemy, mainSub)]}方 {Meters(enemy, mainSub):0} 公尺";

        /// <summary>The side the hostile is on, as the crew knows it (its last seen position once it is out of sight, 6b).</summary>
        private static int Side(Character enemy, Submarine mainSub) => BearingIndex(PosOf(enemy, GameClock.Now) - mainSub.WorldPosition);

        /// <summary>Its distance from the sub in metres, as the crew knows it (<see cref="PosOf"/>).</summary>
        private static float Meters(Character enemy, Submarine mainSub) =>
            Vector2.Distance(PosOf(enemy, GameClock.Now), mainSub.WorldPosition) * Physics.DisplayToRealWorldRatio;

        /// <summary>
        /// Battle stations on the radio: when they start, where the known hostiles are, side by side ("戰鬥崗位！左下方
        /// Crawler ×2（40 公尺）、上方 Hammerhead（90 公尺）"); during the fight, hostiles nobody called out yet coming
        /// from a side not called out for a while. Before, only a bot at the sonar called out new contacts, so with the
        /// player at the sonar or the periscopes (the usual case) the fight started without a word about where.
        /// The speaker: the bot that saw them, else a gunner at a post or the watch, else any bot that can talk.
        /// </summary>
        private static void BattleCallouts(Submarine mainSub, bool stations, double now)
        {
            if (!stations)
            {
                if (double.IsNaN(calmSince)) { calmSince = now; }
                else if (stationsCalled && now - calmSince >= CalmReset)
                {
                    stationsCalled = false;
                    reported.Clear();
                }
                return;
            }
            calmSince = double.NaN;
            if (!Settings.Callouts || now < nextBattleCall) { return; }
            reported.RemoveWhere(e => e.Removed || e.IsDead);
            bool aware = Awareness.Enabled;
            // 2.21.1 (6b): where they are is what the crew last saw (Tracked, PosOf); with the track fix off, Tracked is Known.
            var known = Character.CharacterList.Where(e => Outside(e) &&
                (aware ? Tracked(e, now) : Vector2.Distance(e.WorldPosition, mainSub.WorldPosition) <= Sonar.DefaultSonarRange)).ToList();
            if (known.Count == 0) { return; }
            // B8 (2.26.0): only who matters to this fight is named; who is left out stays unreported and is called when it comes near.
            var named = known.Where(e => WorthNaming(e, mainSub, now)).ToList();
            string head;
            List<IGrouping<int, Character>> sides;
            if (!stationsCalled)
            {
                head = WorldState.InCombat ? "戰鬥崗位！" : "戒備！";
                if (named.Count == 0) { named.Add(known.OrderBy(e => Meters(e, mainSub)).First()); }
                sides = named.GroupBy(e => Side(e, mainSub)).ToList();
            }
            else
            {
                var fresh = named.Where(e => !reported.Contains(e)).ToList();
                if (fresh.Count == 0) { return; }
                // More from a side just called out: nothing new to say.
                foreach (var e in fresh) { reported.Add(e); }
                sides = fresh.GroupBy(e => Side(e, mainSub)).Where(g => now - sideSaid[g.Key] >= BearingHold).ToList();
                if (sides.Count == 0) { return; }
                head = "又有敵人：";
            }
            sides = sides.OrderBy(g => g.Min(e => Meters(e, mainSub))).ToList();
            string text = head + string.Join("、", sides.Take(MaxSides).Select(g => Describe(g, mainSub))) +
                (sides.Count > MaxSides ? $"，另外還有 {sides.Count - MaxSides} 個方向" : "") + "！";
            stationsCalled = true;
            foreach (var e in named) { reported.Add(e); }
            foreach (var g in sides) { sideSaid[g.Key] = now; }
            nextBattleCall = now + BattleCallGap;
            var nearest = sides[0].OrderBy(e => Meters(e, mainSub)).First();
            var speaker = contacts.TryGetValue(nearest, out var seen) && Speech.CanSpeak(seen.By) && WorldState.IsAvailable(seen.By) ? seen.By
                : Speech.Anyone(c => posts.ContainsKey(c) || c == watcher);
            Log($"[CWP] 敵蹤通報{(speaker == null ? "（沒有能說話的 bot，只記在主控台）" : $"（{speaker.Name}）")}：{text}", Color.LightBlue);
            if (speaker != null) { Speech.Say(speaker, Talk.Alert, Topic.Contact, text, "cwpbattle", 0f); }
        }

        /// <summary>One side for the radio: "左下方 Crawler ×2（40 公尺）", "上方 Mudraptor 等 3 個（55 公尺）".</summary>
        private static string Describe(IGrouping<int, Character> side, Submarine mainSub)
        {
            var list = side.OrderBy(e => Meters(e, mainSub)).ToList();
            var names = list.Select(e => e.DisplayName).Distinct().ToList();
            string what = names.Count > 1 ? $"{names[0]} 等 {list.Count} 個" : list.Count > 1 ? $"{names[0]} ×{list.Count}" : names[0];
            return $"{Bearings[side.Key]}方 {what}（{Meters(list[0], mainSub):0} 公尺）";
        }

        /// <summary>What the turret faces, e.g. "聲納（Player1）發現 Moloch（左下方 45 公尺）".</summary>
        private static string Toward(Gun g, Submarine mainSub)
        {
            if (g.Lead == null) { return ""; }
            string source = contacts.TryGetValue(g.Lead, out var c) ? $"{c.How}（{c.By.Name}）" : "";
            return $"{source}發現 {g.Lead.DisplayName}（{Where(g.Lead, mainSub)}）";
        }
    }
}
