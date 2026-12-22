// 2.23.0 K3 (SPEC-2.23.0 §3): one room cleaned. Vanilla's own arithmetic (client Sprayer.Spray, Ref R232): the sprayer's
// CleanStrength per second shared by the sections it covers, Hull.CleanSection(section, negative, update). The server collects
// the changed sections in groups of 16 (one event each) and sends them at most every 0.5 s, and walks all sections of the room
// for its mean dirtiness at every one, so the work goes in steps of 0.5 s over at most two groups (32 sections), never a room.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Cleans one room with a sprayer (2.23.0): from where the bot stands the nearest dirty wall section in the sprayer's range
    /// and in sight, with its neighbours in range, a step at a time; out of range it walks along the floor; what it can't
    /// reach is left out. The liquid goes as the item defines (vanilla's own use of the tool); empty, the next bottle is
    /// fetched, and with none above what its other users keep the work stops there. Painted sections are never touched. Done when
    /// nothing within reach is dirty.
    /// </summary>
    internal sealed class AIObjectiveCleanRoom : AIObjectiveHouseTool
    {
        /// <summary>Vanilla's name for the objective type.</summary>
        public override Identifier Identifier { get; set; } = "cwp clean room".ToIdentifier();
        /// <summary>
        /// A resident's priority for it: above idling, under everything their own jobs give them (the station's hands rank it
        /// under every order and emergency anyway).
        /// </summary>
        internal const float ResidentPriority = 11f;
        /// <summary>Seconds of spraying a step.</summary>
        private const float Step = 0.5f;
        /// <summary>Sections the game sends in one event (Hull's sectors).</summary>
        private const int Group = 16;
        /// <summary>Groups a step touches at most.</summary>
        private const int GroupsPerStep = 2;
        /// <summary>The share of the sprayer's range used (vanilla's server allows a client 1.1 of it).</summary>
        private const float RangeShare = 0.9f;
        /// <summary>Dirt thinner than this isn't seen.</summary>
        private const float Trace = 0.02f;
        /// <summary>Vanilla takes a stain off the room's list at this strength (Hull.Update).</summary>
        private const float Gone = 0.001f;
        /// <summary>Walking toward one section at most this long before it is left out (s).</summary>
        private const float WalkLimit = 8f;
        /// <summary>The whole room may take this long (s).</summary>
        private const float RoomLimit = 180f;

        private readonly Sprayer sprayer;
        /// <summary>The room's sections left out (out of reach), by index.</summary>
        private readonly HashSet<int> skipped = new HashSet<int>();
        /// <summary>The section being worked at (-1: pick the next).</summary>
        private int target = -1;
        private float sprayed, walked, worked, liquid;
        /// <summary>Sections sprayed so far (a section counts at every step).</summary>
        private int cleaned;
        private readonly float before;

        /// <summary>The cleaning of <paramref name="room"/> with <paramref name="tool"/> (a sprayer) and, when it is empty, <paramref name="bottle"/>.</summary>
        public AIObjectiveCleanRoom(Character character, AIObjectiveManager objectiveManager, Hull room, Item tool, Item bottle)
            : base(character, objectiveManager, room, tool, bottle)
        {
            sprayer = tool.GetComponent<Sprayer>();
            before = VentFacts.Rule is DirtRule rule ? DirtRules.Value(room.AverageDirtiness, room.DecalCount, rule.PerStain) : 0f;
        }

        /// <summary>There is cleaning liquid in the sprayer.</summary>
        protected override bool Loaded() => Cleaning.LiquidIn(sprayer) != null;

        /// <summary>The next bottle for the room (null: none may be used).</summary>
        protected override Item NextLoad() => Cleaning.NextBottle(Room, OwnPriority > 0f);

        /// <summary>The next due room is this bot's too: the sprayer stays in its hands.</summary>
        protected override bool KeepsTool => OwnPriority <= 0f && Cleaning.MoreToDo(Room);

        /// <summary>One frame in the room: pick a section, get into range, spray; every <see cref="Step"/> s of spraying a few sections get clean.</summary>
        protected override void Work(float deltaTime)
        {
            SteeringManager.Reset();
            if ((worked += deltaTime) > RoomLimit)
            {
                Done(false);
                return;
            }
            if (target < 0 || !Dirty(Room.BackgroundSections[target])) { Next(); }
            if (target < 0)
            {
                Done(true);
                return;
            }
            var at = Center(Room.BackgroundSections[target]);
            Aim(at);
            if (!InReach(at))
            {
                if (StepToward(at, deltaTime) && (walked += deltaTime) < WalkLimit) { return; }
                LeaveOut(at);
                return;
            }
            walked = 0f;
            Trigger();
            if ((sprayed += deltaTime) < Step) { return; }
            float seconds = sprayed;
            sprayed = 0f;
            Clean(seconds);
        }

        /// <summary>The nearest dirty section not left out.</summary>
        private void Next()
        {
            target = -1;
            walked = 0f;
            float best = float.MaxValue;
            var from = character.WorldPosition;
            var sections = Room.BackgroundSections;
            for (int i = 0; i < sections.Count; i++)
            {
                if (skipped.Contains(i) || !Dirty(sections[i])) { continue; }
                float d = Vector2.DistanceSquared(Center(sections[i]), from);
                if (d < best) { (target, best) = (i, d); }
            }
        }

        /// <summary>
        /// A step: the group the target is in and the one under or beside it, their dirty sections in range, each losing its
        /// share of the sprayer's strength (Hull.CleanSection: the dirt and the stains on it, and the update to the clients).
        /// </summary>
        private void Clean(float seconds)
        {
            var sections = Room.BackgroundSections;
            int first = target / Group;
            int second = (target + Room.xBackgroundMax) / Group;
            if (second == first || second * Group >= sections.Count) { second = first > 0 ? first - 1 : first; }
            chosen.Clear();
            for (int g = 0; g < GroupsPerStep; g++)
            {
                int group = g == 0 ? first : second;
                if (g > 0 && group == first) { break; }
                for (int i = group * Group; i < (group + 1) * Group && i < sections.Count; i++)
                {
                    if (Dirty(sections[i]) && (i == target || Near(Center(sections[i])))) { chosen.Add(sections[i]); }
                }
            }
            cleaned += chosen.Count;
            float each = DirtRules.PerSection(sprayer.CleanStrength, seconds, chosen.Count);
            foreach (var section in chosen) { Room.CleanSection(section, -each, updateRequired: true); }
            if (Cleaning.LiquidIn(sprayer) is Item bottle)
            {
                if (!float.IsNaN(lastLiquid) && lastLiquid > bottle.Condition) { liquid += lastLiquid - bottle.Condition; }
                lastLiquid = bottle.Condition;
            }
            else { lastLiquid = float.NaN; }
        }

        /// <summary>Scratch: a step's sections.</summary>
        private readonly List<BackgroundSection> chosen = new List<BackgroundSection>(GroupsPerStep * Group);
        /// <summary>The liquid in the sprayer at the last step (NaN: none seen yet).</summary>
        private float lastLiquid = float.NaN;

        /// <summary>
        /// The section is dirty: dirt on the bare wall, or a stain over a bare wall. A painted section (any colour but the
        /// wall's own dirt colour) is never dirty: cleaning it would take the players' paint off.
        /// </summary>
        private bool Dirty(BackgroundSection section)
        {
            bool bare = section.ColorStrength <= Trace || section.Color == section.DirtColor;
            if (!bare) { return false; }
            if (section.ColorStrength > Trace) { return true; }
            foreach (var decal in Room.decals)
            {
                if (decal.BaseAlpha > Gone && decal.AffectsSection(section)) { return true; }
            }
            return false;
        }

        /// <summary>The section's middle in the world.</summary>
        private Vector2 Center(BackgroundSection section) =>
            Room.GetBackgroundSectionWorldPos(section) + new Vector2(section.Rect.Width / 2f, -section.Rect.Height / 2f);

        /// <summary>Within the sprayer's range of the bot's hands.</summary>
        private bool Near(Vector2 worldPoint) => Vector2.DistanceSquared(Tool.WorldPosition, worldPoint) <= sprayer.Range * RangeShare * sprayer.Range * RangeShare;

        /// <summary>In range and in sight.</summary>
        private bool InReach(Vector2 worldPoint) => Near(worldPoint) && Sees(worldPoint);

        /// <summary>The target can't be reached from anywhere the bot could walk: it and what lies around it are left out.</summary>
        private void LeaveOut(Vector2 around)
        {
            var sections = Room.BackgroundSections;
            for (int i = 0; i < sections.Count; i++)
            {
                if (Vector2.DistanceSquared(Center(sections[i]), around) < LeaveOutRadius * LeaveOutRadius && !Near(Center(sections[i]))) { skipped.Add(i); }
            }
            skipped.Add(target);
            target = -1;
        }

        /// <summary>How far around an unreachable section the others count as unreachable too (display units).</summary>
        private const float LeaveOutRadius = 64f;

        /// <summary>No bottle above the keep: what is done is done, the sprayer goes back; nothing done yet: the job gives up.</summary>
        protected override void RanOut()
        {
            if (cleaned > 0) { Done(false, dry: true); }
            else { Fail("沒有能用的清潔劑"); }
        }

        /// <summary>The work ends, with everything within reach done (<paramref name="all"/>) or not: counted and said, the sprayer goes back.</summary>
        private void Done(bool all, bool dry = false)
        {
            Cleaning.Worked(character, Room, before, worked, liquid, cleaned, all, dry);
            Finish();
        }
    }
}
