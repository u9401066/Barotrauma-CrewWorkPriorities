using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The hostiles in and at the breached rooms, the armed bot that clears a room first, the call for turret cover, and
    /// what the console and the radio say about who isn't sent where.
    /// </summary>
    internal static partial class SealGuard
    {
        /// <summary>
        /// Inside: the intruders the crew knows of (<see cref="WorldState.Intruders"/>), in the room or one joined to it
        /// without a door. Outside: any hostile within <see cref="Settings.Reach"/> of one of the room's known breaches,
        /// its size counted (the crew knows the breach; what bites through it is seen by whoever looks at it).
        /// </summary>
        private static void FindHostiles(double now)
        {
            foreach (var c in WorldState.Intruders)
            {
                var hull = c.CurrentHull;
                if (hull == null || !c.Enabled) { continue; }
                foreach (var room in rooms.Values)
                {
                    if (room.Hull != hull && !room.Hull.linkedTo.Contains(hull)) { continue; }
                    room.Inside.Add(c);
                    room.InsideAt = now;
                }
            }
            float reach = Settings.Reach * 100f;
            if (reach <= 0f) { return; }
            foreach (var c in Character.CharacterList)
            {
                if (c.CurrentHull != null || !c.Enabled || !HomeScope.HostileHere(c)) { continue; }
                float size = Math.Min(ConvertUnits.ToDisplayUnits(c.AnimController?.Collider?.GetMaxExtent() ?? 0f), 300f);
                foreach (var room in rooms.Values)
                {
                    if (!room.Gaps.Any(g => Vector2.Distance(g.WorldPosition, c.WorldPosition) - size < reach)) { continue; }
                    room.Outside.Add(c);
                    room.OutsideAt = now;
                }
            }
        }

        /// <summary>
        /// One armed bot per room with a hostile inside goes and clears it (its fight ranks above the jobs,
        /// <see cref="Clears"/>): one whose profile fights intruders and who knows of this one; the one already on it stays,
        /// then gunners at their posts last, security first, the nearest.
        /// </summary>
        private static void Clearers(double now)
        {
            foreach (var room in rooms.Values)
            {
                var enemy = room.Inside.FirstOrDefault();
                if (enemy == null || room.Access == Access.Open)
                {
                    // Out of sight for a moment (it hops between rooms): the same bot stays on it while the room is still held.
                    if (room.Access == Access.Open || now - room.InsideAt >= DangerHold || room.Clearer == null || room.Clearer.Removed || !WorldState.IsAvailable(room.Clearer)) { room.Clearer = null; }
                    continue;
                }
                Character best = null;
                float bestScore = float.MaxValue;
                foreach (var c in Character.CharacterList)
                {
                    if (!CanClear(c, enemy) || rooms.Values.Any(r => r != room && r.Clearer == c)) { continue; }
                    float score = Vector2.Distance(c.WorldPosition, enemy.WorldPosition) + (c == room.Clearer ? -100000f : 0f) + (Gunnery.HoldsPost(c) ? 50000f : 0f) + (c.IsSecurity ? -5000f : 0f);
                    if (score >= bestScore) { continue; }
                    best = c;
                    bestScore = score;
                }
                if (best != null && best != room.Clearer)
                {
                    Speech.Say(best, Talk.Alert, Topic.Damage, $"{Storage.HullName(room.Hull)}裡有{enemy.DisplayName}，我先進去清掉，沒帶武器的先別進來！", $"cwpsealclear{room.Hull.ID}", 60f, crew: true);
                }
                room.Clearer = best;
            }
        }

        private static bool CanClear(Character c, Character enemy)
        {
            if (!c.IsBot || !Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || !HomeScope.IsAtHome(c) || Casualty.IsWounded(c) || Triage.OffDuty(c)) { return false; }
            // No player order (it outranks the fight anyway), and a fight its profile lists and has active now (the priority rules raise only that).
            if (c.AIController is not HumanAIController ai || ai.ObjectiveManager.CurrentOrder != null || Escort.HasActiveOrders(ai.ObjectiveManager) || !RescueFight.Armed(c)) { return false; }
            return ai.ObjectiveManager.GetObjective<AIObjectiveFightIntruders>() is AIObjectiveFightIntruders fight && Config.GetProfile(c)?.Find(fight, out _) is TaskEntry entry &&
                TaskSpawner.IsActive(entry) && Awareness.Knows(c, Awareness.Kind.Intruder, enemy);
        }

        /// <summary>
        /// What changed for a room goes to the console: who isn't sent and why ("X 不派去 房間：裡面有 敵人（…）→ …"), the
        /// room's welders and who waits; a hostile outside gets a call for turret cover every second it is there.
        /// </summary>
        private static void Report(Room room, List<Character> welders, HashSet<Character> armed, float other, double now)
        {
            bool inside = now - room.InsideAt < DangerHold, outside = now - room.OutsideAt < DangerHold;
            string name = Storage.HullName(room.Hull);
            // Out of time and still nobody armed to send (the crew calls for help: Call).
            bool pressed = room.Access == Access.ClearFirst && (room.Overdue || room.Clock < Settings.Force);
            if (inside || outside) { Call(room, name, inside, pressed); }
            string cover = "";
            if (room.Outside.Count > 0 && room.Access != Access.Deferred && room.Access != Access.Open)
            {
                var by = room.Allowed.FirstOrDefault() ?? welders.FirstOrDefault() ?? Speech.Anyone();
                foreach (var e in room.Outside) { FieldsOfFire.RequestCover(e, by, $"要補{name}的破洞"); }
                cover = FieldsOfFire.Covers(room.Outside[0], out string byGun, includeMannable: true) ? $"砲塔掩護：{byGun}" : $"沒有砲塔打得到：{byGun ?? "射界關閉"}";
            }
            var waiting = welders.Where(w => !room.Allowed.Contains(w) && !allotted.ContainsKey(w) && Reaches(w, room)).OrderBy(w => Cost(w, room)).ToList();
            string who = room.Allowed.Count == 0 ? "沒有人" : string.Join("、", room.Allowed.Select(c => c.Name));
            string enemies = inside ? string.Join("、", room.Inside.Select(e => e.DisplayName).Distinct().DefaultIfEmpty("敵人"))
                : string.Join("、", room.Outside.Select(e => $"{e.DisplayName}（離破洞 {room.Gaps.Min(g => Vector2.Distance(g.WorldPosition, e.WorldPosition)) / 100f:0} 公尺）").Distinct().DefaultIfEmpty("敵人"));
            string key = $"{room.Access}|{room.Overdue}|{room.Slots}|{room.Clearer?.ID}|{string.Join(",", room.Allowed.Select(c => c.ID).OrderBy(i => i))}|{inside}{outside}|{waiting.Count > 0}";
            if (key == room.Said) { return; }
            room.Said = key;
            string head = $"{name}（破洞 {room.Gaps.Count}{(room.Ballast ? "、只影響浮力" : "")}{(float.IsInfinity(room.Clock) ? "" : $"、{DamageControl.Seconds(room.Clock)}內會失去")}）";
            bool limited = waiting.Count > 0 && room.Allowed.Count >= room.Slots;
            if (room.Access == Access.Open)
            {
                if (limited || room.Notable)
                {
                    DebugConsole.NewMessage($"[CWP 損管] {head}：補洞 {who}（這間最多 {room.Cap} 人{(room.Occupied > 0 ? $"，被下命令的 {room.Occupied} 人也算" : "")}）" +
                        $"{(waiting.Count > 0 ? $"｜排隊或先做別的：{string.Join("、", waiting.Take(5).Select(c => c.Name))}" : "")}", Color.LightBlue);
                    room.Notable = true;
                }
                return;
            }
            room.Notable = true;
            if (room.Access == Access.Deferred && !inside && !outside)
            {
                string why = WorldState.Boarded ? "船上有入侵者" : WorldState.InCombat ? "戰鬥中" : $"還有更急的（{DamageControl.Seconds(other)}）";
                // 2.22.0 <ShipFixes ballastsinking>: the line names the clock it used (12-10 printed the crush clock as "loses its buoyancy").
                string clock = Fixes.BallastSinking.On ? RiskWords() : $"全船 {DamageControl.Seconds(DamageControl.HullClock)}後才失去浮力";
                DebugConsole.NewMessage($"[CWP 損管] {head}：{clock}、{why} → 先不派人補", Color.LightBlue);
                return;
            }
            held++;
            string where = inside ? "裡面有" : "破洞外面有";
            string weapon = room.Clearer?.Inventory?.FindItem(Weapons.IsWeapon, recursive: true)?.Name;
            string what = room.Access switch
            {
                Access.ClearFirst when inside => room.Clearer != null ? $"{room.Clearer.Name}（{weapon}）先進去清掉，清完再補" : "沒有帶武器的人能去清，等配槍、等牠離開或玩家處理",
                Access.ClearFirst => $"沒有帶武器的人能去補，等牠離開或被打掉（{cover}）",
                Access.ArmedOne => $"只派帶武器的 {who} 去補，其他人等牠離開（{cover}）",
                Access.Forced => $"{(room.Overdue ? $"已經等了 {Settings.MaxWait:0} 秒" : $"{DamageControl.Seconds(room.Clock)}內會失去")}、等不了，只派帶武器的 {who}{(room.Clearer != null ? $"，{room.Clearer.Name} 清敵人" : "")}{(cover.Length > 0 ? $"（{cover}）" : "")}",
                Access.LastResort => $"船 {DamageControl.Seconds(Math.Min(DamageControl.HullClock, DamageControl.FloodClock))}內就保不住、{Settings.LastResort:0} 秒都沒有帶武器的人能去 → 來不及了，照派 {who}",
                _ => $"只影響浮力，先不補{(cover.Length > 0 ? $"（{cover}）" : "")}"
            };
            if (pressed) { what = $"{(room.Overdue ? $"已經等了 {Settings.MaxWait:0} 秒" : $"{DamageControl.Seconds(room.Clock)}內會失去")}，但沒有帶武器的人能去補 → 沒帶武器的還是不派，用無線電求援｜{what}"; }
            DebugConsole.NewMessage($"[CWP 損管] {head}：{where} {enemies} → {what}", room.Access == Access.LastResort ? Color.Red : Color.Orange);
            foreach (var w in waiting.Take(Math.Max(room.Cap, 2)))
            {
                if (barredSaid.TryGetValue((w, room.Hull), out double said) && now - said < 20.0) { continue; }
                if (barredSaid.Count > 256) { barredSaid.Clear(); }
                barredSaid[(w, room.Hull)] = now;
                turnedAway++;
                DebugConsole.NewMessage($"[CWP 損管] {w.Name} 不派去 {name}：{where} {enemies}（{(armed.Contains(w) ? "有武器，但這間現在不派更多人" : "沒帶武器")}）→ {what}", Color.Orange);
            }
        }

        /// <summary>
        /// The radio, every second the room is held (each line has its own pause): cover for the welders sent in under
        /// threat, help when the breach can't wait and nobody armed can go, help when nobody armed can clear the room.
        /// </summary>
        private static void Call(Room room, string name, bool inside, bool pressed)
        {
            if (room.Access is not (Access.Forced or Access.LastResort) && !pressed && !(room.Clearer == null && room.Access == Access.ClearFirst)) { return; }
            var speaker = room.Clearer ?? room.Allowed.FirstOrDefault() ?? Speech.Anyone();
            if (speaker == null) { return; }
            string spot = inside ? "裡面" : "外面";
            string foes = string.Join("、", (inside ? room.Inside : room.Outside).Select(e => e.DisplayName).Distinct().DefaultIfEmpty("敵人"));
            if (room.Access is Access.Forced or Access.LastResort)
            {
                Speech.Say(speaker, Talk.Help, Topic.Damage, $"{name}的破洞不能再等了，{spot}還有{foes}，補洞的人需要掩護！", $"cwpsealforce{room.Hull.ID}", 60f, crew: true);
            }
            else if (pressed)
            {
                Speech.Say(speaker, Talk.Help, Topic.Damage, $"{name}的破洞不能再等了，可是{spot}有{foes}，沒有帶武器的人能去補，需要支援！", $"cwpsealpress{room.Hull.ID}", 60f, crew: true);
            }
            else
            {
                Speech.Say(speaker, Talk.Help, Topic.Damage, $"{name}的破洞{spot}有{foes}，沒有帶武器的人能去，先不補，需要支援！", $"cwpsealhelp{room.Hull.ID}", 90f, crew: true);
            }
        }
    }
}
