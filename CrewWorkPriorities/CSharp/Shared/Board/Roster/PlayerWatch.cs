// target: CrewWorkPriorities/CSharp/Shared/Board/Roster/PlayerWatch.cs
// contract 2.21.0 (base commit). Owner after fan-out: WP3 roster.
// IsHuman, AtItem and Treating keep the contract's meaning; the holds (what each player is doing, with the grace after
// they walk away) are read once a second in PlayerWatch.Observe.cs.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What each player is doing, read from what vanilla exposes (the selected item, the selected character, the held
    /// item and its trigger, where they are), in one place instead of ~25 scattered checks (DESIGN Q.5). A player is never
    /// assigned, ordered or guessed at: only what they are doing now counts, and a hold ends a few seconds after they
    /// walk away (5 s at a station, 3 s on a patient).
    /// </summary>
    internal static partial class PlayerWatch
    {
        /// <summary>Seconds a station stays held after the player walks away.</summary>
        public const float StationGrace = 5f;
        /// <summary>Seconds a patient stays held after the player lets go.</summary>
        public const float PatientGrace = 3f;
        /// <summary>Seconds a weld or a repair stays held after the player stops (the trigger let go for a moment).</summary>
        private const float WorkGrace = 3f;
        /// <summary>A player treats someone only within this many pixels (about 2 m).</summary>
        private const float TreatReach = 200f;
        /// <summary>A treatment counts this many seconds after it was applied.</summary>
        private const float TreatWindow = 3f;
        /// <summary>2.25.1: and this long while the player still has the patient (vanilla selects whose health window is open): reading, choosing the next item.</summary>
        private const float OpenWindow = 15f;

        /// <summary>
        /// The players' observed damage-control work counts (Dispatch: a player welding a breach is one welder fewer to send, a
        /// player at the reactor fills its quota). Follows &lt;Board players&gt; (set by WorkBoard.Settings.Load); false: the
        /// players aren't counted. Only read while the board is active.
        /// </summary>
        public static bool CountsInDamageControl = true;

        /// <summary>Some treatment by a player was reported this round (<see cref="NoteTreatment"/> is connected and ran).</summary>
        public static bool TreatmentHooked { get; private set; }

        /// <summary>The last treatment each player applied: to whom and when (game seconds).</summary>
        private static readonly Dictionary<Character, (Character Patient, double At)> treated = new Dictionary<Character, (Character, double)>();

        /// <summary>2.25.2: when each player last used an item on himself.</summary>
        private static readonly Dictionary<Character, double> selfTreated = new Dictionary<Character, double>();

        /// <summary>A human player's living character (<see cref="Players.Is"/>), also one whose client left: never leased. What a player does is read of those present.</summary>
        public static bool IsHuman(Character c) => Players.Is(c);

        /// <summary>What the player is doing now (with the grace).</summary>
        public static PlayerDoing Doing(Character player)
        {
            EnsureFresh();
            return player != null && holds.TryGetValue(player, out var hold) ? hold.Doing : PlayerDoing.Nothing;
        }

        /// <summary>
        /// What the player is doing, in words (Journal.PlayerWords), with 2.22.2's place (ADDENDUM §19.2, C25): a player
        /// "在船外" who is on an enemy vessel is "在敵船（Dugong_NPC 指揮室）", on another place its words (Sides.Words) with the
        /// room. &lt;IncidentFixes enemyvessel&gt; off: as 2.22.1.
        /// </summary>
        public static string Words(Character player)
        {
            var doing = Doing(player);
            if (doing != PlayerDoing.Outside || !Fixes.IncidentEnemyVessel.On) { return Journal.PlayerWords(doing); }
            var place = Sides.PlaceOf(player);
            var hull = player.CurrentHull ?? player.AnimController?.CurrentHull;
            if (place is Place.Water or Place.Home or Place.Station || hull?.Submarine is not Submarine sub) { return Journal.PlayerWords(doing); }
            return $"{Sides.Words(place)}（{sub.Info?.Name ?? $"#{sub.ID}"} {HullChart.RoomName(hull)}）";
        }

        /// <summary>Entity id of what the player is doing it at (helm, turret, reactor, patient, the room of a weld, the device); 0: nothing.</summary>
        public static int DoingTarget(Character player)
        {
            EnsureFresh();
            if (player == null || !holds.TryGetValue(player, out var hold)) { return 0; }
            return hold.Doing == PlayerDoing.Welding ? hold.Hull?.ID ?? 0 : hold.Target?.ID ?? 0;
        }

        /// <summary>
        /// The player at this item's controls (the item itself, or a controller linked or wired to it, selected as primary or
        /// secondary item), or who was there within <see cref="StationGrace"/> and hasn't sat down at something else; null: none.
        /// </summary>
        public static Character AtItem(Item item) => AtItemNow(item) ?? HeldAt(item);

        /// <summary>The player at this item's controls right now, no grace (the smoke check compares it with the old checks).</summary>
        internal static Character AtItemNow(Item item)
        {
            if (item == null) { return null; }
            foreach (var c in Character.CharacterList)
            {
                if (!Players.Present(c)) { continue; }
                if (Works(c.SelectedItem, item) || Works(c.SelectedSecondaryItem, item)) { return c; }
            }
            return null;
        }

        /// <summary>The selected item works <paramref name="item"/>: it is the item, linked to it, or the controller wired to its turret.</summary>
        private static bool Works(Item selected, Item item) =>
            selected != null && (selected == item || item.linkedTo.Contains(selected) || TurretOf(selected) == item);

        /// <summary>The player who held this station within its grace and has nothing else selected now (walked away, may turn back).</summary>
        private static Character HeldAt(Item item)
        {
            if (item == null) { return null; }
            EnsureFresh();
            foreach (var hold in holds.Values)
            {
                if (hold.Doing is not (PlayerDoing.Helm or PlayerDoing.Turret or PlayerDoing.Reactor or PlayerDoing.Fabricator)) { continue; }
                if (hold.Target != item && hold.Station != item) { continue; }
                var p = hold.Player;
                if (IsHuman(p) && p.SelectedItem == null && p.SelectedSecondaryItem == null) { return p; }
            }
            return null;
        }

        /// <summary>
        /// The player treating this patient: doing CPR on it now, or having applied a treatment to it within the last 3 s
        /// while within about 2 m (<see cref="NoteTreatment"/>), 15 s while he still has hold of it or its health window open.
        /// Holding alone is not treating (<see cref="HandsOn"/>).
        /// </summary>
        public static Character Treating(Character patient)
        {
            if (patient == null) { return null; }
            double now = Timing.TotalTime;
            foreach (var c in Character.CharacterList)
            {
                if (!Players.Present(c)) { continue; }
                if (c.SelectedCharacter == patient && c.AnimController?.Anim == AnimController.Animation.CPR) { return c; }
                if (treated.TryGetValue(c, out var t) && t.Patient == patient && now - t.At <= (c.SelectedCharacter == patient ? OpenWindow : TreatWindow) && Near(c, patient)) { return c; }
            }
            return null;
        }

        /// <summary>
        /// The player who has this patient in his hands: held, dragged, or with the health window open (vanilla selects the
        /// character for each of them); null: none. Asked from the player's side: the patient's own SelectedBy is put aside while a
        /// bot works alongside (FirstAidRules.Held). No allocation. 2.25.1.
        /// </summary>
        public static Character HandsOn(Character patient)
        {
            if (patient == null) { return null; }
            foreach (var c in Character.CharacterList)
            {
                if (c.SelectedCharacter == patient && c != patient && Players.Present(c)) { return c; }
            }
            return null;
        }

        /// <summary>The player who last gave <paramref name="patient"/> something, himself included (2.25.2), and when (null: none this round). 2.25.1.</summary>
        public static Character LastTreated(Character patient, out double at)
        {
            at = double.NegativeInfinity;
            Character who = null;
            foreach (var pair in treated)
            {
                if (pair.Value.Patient == patient && pair.Value.At > at) { (who, at) = (pair.Key, pair.Value.At); }
            }
            if (patient != null && selfTreated.TryGetValue(patient, out double self) && self > at) { (who, at) = (patient, self); }
            return who;
        }

        /// <summary>
        /// A treatment applied by <paramref name="user"/> to <paramref name="patient"/> (to be called from CWP's Item.ApplyTreatment
        /// prefix, Efficacy.TreatmentPrefix, before its managed-bot gate): bots are ignored.
        /// </summary>
        public static void NoteTreatment(Character user, Character patient)
        {
            if (!IsHuman(user) || patient == null) { return; }
            // 2.25.2: what he gives himself is no hold on a patient, but the crew sees he is at work on himself (Surgery.LeftOpen).
            if (patient == user) { selfTreated[user] = Timing.TotalTime; return; }
            treated[user] = (patient, Timing.TotalTime);
            TreatmentHooked = true;
        }

        /// <summary>Within about 2 m of each other.</summary>
        private static bool Near(Character a, Character b) => Vector2.DistanceSquared(a.WorldPosition, b.WorldPosition) <= TreatReach * TreatReach;

        /// <summary>Players welding a breach in this room now (each counts as one pair of hands there).</summary>
        public static int WeldingIn(Hull hull)
        {
            if (hull == null) { return 0; }
            EnsureFresh();
            int n = 0;
            foreach (var hold in holds.Values)
            {
                if (hold.Doing == PlayerDoing.Welding && (hold.Hull == hull || (hold.Gap != null && hold.Gap.linkedTo.Contains(hull)))) { n++; }
            }
            return n;
        }

        /// <summary>The breach the player is welding (null: none): the dispatch counts players per sealing job by its breaches.</summary>
        public static Gap WeldingGap(Character player)
        {
            EnsureFresh();
            return player != null && holds.TryGetValue(player, out var hold) && hold.Doing == PlayerDoing.Welding ? hold.Gap : null;
        }

        /// <summary>The player repairing this device (vanilla's current fixer, or within the short grace after they stopped), null: none.</summary>
        public static Character Repairing(Item item)
        {
            if (item == null) { return null; }
            foreach (var r in item.Repairables)
            {
                if (IsHuman(r.CurrentFixer)) { return r.CurrentFixer; }
            }
            EnsureFresh();
            foreach (var hold in holds.Values)
            {
                if (hold.Doing == PlayerDoing.Repairing && hold.Target == item && IsHuman(hold.Player)) { return hold.Player; }
            }
            return null;
        }

        /// <summary>Forgets the holds, the treatments and the turret map (round start).</summary>
        public static void Reset()
        {
            holds.Clear();
            treated.Clear();
            selfTreated.Clear();
            turrets.Clear();
            notes.Clear();
            operated.Clear();
            TreatmentHooked = false;
            refreshedAt = double.NegativeInfinity;
        }
    }
}
