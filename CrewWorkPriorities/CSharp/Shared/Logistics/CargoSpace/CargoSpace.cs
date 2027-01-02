using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One request to make room on the cargo racks, with the player's consent for this stop only.
    /// Storage owns the count and every move. A selected cargo mission is a reminder, never consent.
    /// </summary>
    internal static partial class CargoSpace
    {
        private const string Tag = "貨位";
        private const double TryFor = 300.0;

        /// <summary>The visit ends when we leave this trading outpost, including a departure without a round change.</summary>
        private sealed class Stay
        {
            public bool MissionAsked, Selected, Decided, Held;
            public double PollAfter, Deadline;
            public Character OrderedBy, Told;
            public readonly System.Collections.Generic.HashSet<Item> Unsettled = new System.Collections.Generic.HashSet<Item>();
        }

        /// <summary>Remember an interrupted pickup until its item is actually stored again, or the order ends.</summary>
        internal static void CheckArrival(Item item)
        {
            if (!Clearing || item == null || item.Removed || Storage.CargoRack(item.Container) || Stored(item)) { return; }
            if (Mine.visit.Unsettled.Add(item)) { Journal.Note(Tag, $"已離架但尚未入櫃：{item.Name}，等待重新收納"); }
        }

        private static bool Stored(Item item) => item.GetRootInventoryOwner() is Item root &&
            !root.Removed && root.ParentInventory == null && root.Submarine == Storage.MapVessel &&
            !Storage.CargoRack(root) && root.GetComponent<Barotrauma.Items.Components.Holdable>() == null;

        internal static bool ClearConfirmed(int left, bool inTransit, int unsettled) =>
            left == 0 && !inTransit && unsettled == 0;

        /// <summary>The module checks for a docking once a second across all the bots.</summary>
        internal static Module Register() => new Module("貨位") { Tick = (m, c) => Tick() };

        /// <summary>While clearing or after finishing, keep new gear off these racks. Stop even before our next tick.</summary>
        internal static bool Reserved => Mine.visit is Stay s && s.Held && (s.Deadline == 0 || GameClock.Now < s.Deadline)
            && CanWork && PurchaseList.AtStore;

        /// <summary>Only the agreed, time-limited part permits Storage to start moves.</summary>
        internal static bool Clearing => Reserved && Mine.visit.Deadline > 0;

        private static bool CanWork => Config.IsAuthority && Config.Enabled && Fixes.Requests.On && BoardJobs.Wave2
            && Storage.Settings.Enabled && Storage.Settings.Reshelve;

        private static bool CanAsk => CanWork && Storage.Settings.CargoPrompt && ShipMode.Gate(ShipGate.Chores)
            && ShipMode.Gate(ShipGate.Calm) && !Speech.Policy.InCrisis;

        /// <summary>A connected player of this crew who can answer. A bot taken over in solo is the player.</summary>
        private static bool Here(Character c) => Players.Able(c)
            && (GameMain.NetworkMember == null ? c == Character.Controlled : Compat.ClientOf(c) != null);

        /// <summary>The crew's first choice for a conversation. Prefer the captain, then the host, then another player.</summary>
        internal static Character Listener() => PickPlayer(aboard: false);

        /// <summary>Routine outpost questions go to someone on our sub or at the connected station.</summary>
        internal static Character PickPlayer(bool aboard, System.Func<Character, bool> canAnswer = null)
        {
            if (GameMain.NetworkMember == null)
            {
                var player = Character.Controlled;
                return Here(player) && (canAnswer == null || canAnswer(player)) && (!aboard || (player.Submarine != null && WorldState.IsAvailable(player))) ? player : null;
            }
            Character owner = null, admin = null, other = null;
            foreach (var c in Character.CharacterList)
            {
                if (!Here(c) || (canAnswer != null && !canAnswer(c)) || (aboard && (c.Submarine == null || !WorldState.IsAvailable(c)))) { continue; }
                if (Speech.IsJob(c, "captain")) { return c; }
                var client = Compat.ClientOf(c);
                if (SettingsAccess.IsOwner(client)) { owner = c; }
                else if (SettingsAccess.MayEdit(client)) { admin ??= c; }
                else { other ??= c; }
            }
            return owner ?? admin ?? other;
        }

        /// <summary>Another officer with a panel can answer instead. Keep the chat recipient if nobody else has authority.</summary>
        private static Character CargoRespondent()
        {
            var first = PickPlayer(aboard: true);
            if (first == null || CrewDecisions.CanShow(first)) { return first; }
            return PickPlayer(aboard: true, canAnswer: c => MayRedirect(CrewDecisions.CanShow(c),
                Speech.IsJob(c, "captain"), SettingsAccess.MayEdit(Compat.ClientOf(c)))) ?? first;
        }

        internal static bool MayRedirect(bool panel, bool captain, bool manager) => panel && (captain || manager);

        /// <summary>What the crew has selected before departure. Delivery items do not exist yet.</summary>
        private static bool MissionSelected()
        {
            var selected = GameMain.GameSession?.StartLocation?.SelectedMissions;
            if (selected != null)
            {
                foreach (var mission in selected) { if (mission is CargoMission) { return true; } }
            }
            return false;
        }

        /// <summary>Check the order even when asking is disabled. The extra reminder is once, even if the player toggles the mission.</summary>
        private static void Tick()
        {
            if (!Config.IsAuthority) { return; }
            double now = GameClock.Now;
            var crew = Mine;
            if (!Cadence.Due(ref crew.next, now, 1.0)) { return; }
            var s = Current(now);
            if (s == null || s.Decided || !CanAsk) { return; }
            bool mission = MissionSelected();
            bool justSelected = mission && !s.Selected;
            s.Selected = mission;
            if (!justSelected && now < s.PollAfter) { return; }
            s.PollAfter = now + 5.0;
            var player = CargoRespondent();
            if (player == null || CrewDecisions.Busy) { return; }
            if (s.Told == player && (!mission || s.MissionAsked) && !CrewDecisions.CanShow(player)) { return; }
            int n = Storage.CargoBlockers(out int free);
            if (n > 0) { Ask(s, player, mission, n, free, now); }
        }

        /// <summary>Only capture the visit and rack counts when asking, never on the per-bot tick's fast path.</summary>
        private static void Ask(Stay s, Character player, bool mission, int n, int free, double now)
        {
            string ask = mission
                ? Lines.Get("cargo.mission", "選了運貨任務，貨架還有 [free] 格空位。要搬開 [n] 件裝備嗎？打 !貨位 清空，或 !貨位 略過。", ("free", free.ToString()), ("n", n.ToString()))
                : Lines.Get("cargo.ask", "貨架還有 [free] 格空位，有 [n] 件潛水衣或砲塔彈藥箱佔位。要我們騰位就打 !貨位 清空，或打 !貨位 略過。", ("free", free.ToString()), ("n", n.ToString()));
            // Walking to the player takes time. Never ask after an answer, a departure or a change of mission.
            double checkedAt = now;
            bool Wanted()
            {
                if (Mine.visit != s || s.Decided || !CanAsk || !PurchaseList.AtStore
                    || !Here(player) || player.Submarine == null || !WorldState.IsAvailable(player)) { return false; }
                // A walk rechecks several times per second. Keep cancellation immediate but bound the full searches.
                if (GameClock.Now - checkedAt < 1.0) { return true; }
                if (mission != MissionSelected() || player != CargoRespondent()
                    || Storage.CargoBlockers(out int left) != n || left != free) { return false; }
                checkedAt = GameClock.Now;
                return true;
            }
            string Question(string lang) => mission
                ? Lines.GetIn(lang, "choice.delivery", "已選運貨任務。貨架還空 [free] 格，要搬開 [n] 件潛水衣或彈藥箱，預留到離港嗎？", ("free", free.ToString()), ("n", n.ToString()))
                : Lines.GetIn(lang, "choice.cargo", "貨架還空 [free] 格。要搬開 [n] 件潛水衣或彈藥箱，為運貨預留到離港嗎？", ("free", free.ToString()), ("n", n.ToString()));
            void Decide(byte choice)
            {
                if (choice == 3) { s.Decided = true; return; }
                checkedAt = double.NegativeInfinity;
                if (!Wanted()) { return; }
                var client = Compat.ClientOf(player);
                Compat.DirectMessage(client, Answer(choice == 1 ? Intent.Clear : Intent.Skip, player, client, false));
            }
            // A queued walk isn't delivery. Remember only a successful chat fallback, never as a HUD reply.
            void Chat()
            {
                if (s.Told == player && (!mission || s.MissionAsked)) { return; }
                checkedAt = double.NegativeInfinity;
                if (!Wanted() || !Compat.DirectMessage(Compat.ClientOf(player), ask)) { return; }
                s.Told = player;
                s.MissionAsked = mission;
            }
            if (CrewDecisions.Ask("cargo", null, Question, Wanted, Decide, recipient: player, fallback: Chat,
                interrupted: () => s.PollAfter = GameClock.Now + 5.0))
            {
                Journal.Note(Tag, $"請示 {player.Name}：貨架空 {free} 格，佔位裝備 {n} 件，已選運貨任務 {mission}");
            }
        }

        /// <summary>Refresh the order before a reply as well as on the tick. A carried item may already be off its rack.</summary>
        private static Stay Current(double now)
        {
            var crew = Mine;
            var s = crew.visit;
            if (!PurchaseList.AtStore)
            {
                crew.visit = null;
                if (s?.Held == true) { Finish(s, false, Lines.Get("cargo.left", "已離開前哨站，這次的騰位和預留都結束了。")); }
                return null;
            }
            if (s == null) { return crew.visit = new Stay(); }
            if (!s.Held) { return s; }
            if (!CanWork) { Finish(s, false, Unavailable()); }
            else if (s.Deadline > 0)
            {
                int n = Storage.CargoBlockers(out int free);
                s.Unsettled.RemoveWhere(item => item.Removed || Stored(item) || Storage.CargoRack(item.Container));
                if (ClearConfirmed(n, Storage.CargoInTransit, s.Unsettled.Count))
                {
                    Finish(s, true, Lines.Get("cargo.done", "貨架上能搬的裝備都移開了，目前空 [free] 格。空位會留到離港，打 !貨位 略過 可解除。", ("free", free.ToString())));
                }
                else if (now >= s.Deadline)
                {
                    Finish(s, false, Lines.Get("cargo.timeout", "五分鐘到了，先停止騰位和預留。貨架目前空 [free] 格，請確認其他櫃子有空間再試。", ("free", free.ToString())));
                }
            }
            return s;
        }

        /// <summary>Close the request before reporting. Keep only the reservation on success.</summary>
        private static void Finish(Stay s, bool hold, string report)
        {
            var player = s.OrderedBy;
            s.Unsettled.Clear();
            s.Held = hold;
            s.Deadline = 0;
            Journal.Note(Tag, report);
            bool Wanted() => hold ? Mine.visit == s && Reserved && !Clearing : !Reserved;
            Tell(Here(player) ? player : Listener(), "cwpcargoend", report, Wanted);
        }

        /// <summary>One private line by a crew member, with a direct message if nobody can speak.</summary>
        private static bool Tell(Character player, string id, string text, Func<bool> wanted = null)
        {
            if (player == null) { return false; }
            return Speech.TellPlayer(player, id, text, wanted) || Compat.DirectMessage(Compat.ClientOf(player), text);
        }
    }
}
