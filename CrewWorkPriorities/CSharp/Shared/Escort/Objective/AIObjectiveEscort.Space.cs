using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Room for what's gathered (a helper leaves behind what it doesn't need out there), staying out of the charge's line
    /// of fire, and saying why it isn't mining.
    /// </summary>
    internal sealed partial class AIObjectiveEscort
    {
        private const double SpaceInterval = 10.0;
        private double nextSpaceCheck;
        /// <summary>What this bot put away to make room: not restocked until the order is over.</summary>
        private readonly HashSet<Item> leftBehind = new HashSet<Item>();

        /// <summary>The restock would bring back what it just put away to make room.</summary>
        internal bool LeftBehind(CarryEntry entry) => leftBehind.Any(entry.Matches);

        /// <summary>Backpack and bag slots still free.</summary>
        private int FreePlaces() => OutsideLoad.FreePlaces(character);

        /// <summary>
        /// The kit is complete: a helper who is to gather sets out with at least <see cref="Escort.Settings.FreeSlots"/>
        /// free places. What it doesn't need out there goes back to the cabinets first (the unload chore, one by one).
        /// </summary>
        private bool MakeSpace(double now)
        {
            if (Role != EscortRole.Assist || !Escort.Settings.Collect || Escort.Settings.FreeSlots <= 0 || now < nextSpaceCheck) { return false; }
            nextSpaceCheck = now + SpaceInterval;
            // The unload chore only runs in peace.
            if (!WorldState.Holds(Cond.Peace) || DamageControl.Active) { return false; }
            int free = FreePlaces();
            int missing = Escort.Settings.FreeSlots - free;
            if (missing <= 0) { return false; }
            // Not what no cabinet took a moment ago: it would be listed again every 10 s and never go.
            var items = OutsideLoad.NotNeeded(character, i => IsKit(i) || haul.Contains(i) || OnCooldown(i, now), Charge).Take(missing).ToList();
            if (items.Count == 0)
            {
                if (Note("nospace", now, 300.0)) { Escort.Log(character, $"空位只有 {free} 格（想留 {Escort.Settings.FreeSlots} 格），身上沒有別的東西可以先收起來"); }
                return false;
            }
            foreach (var item in items)
            {
                haul.Add(item);
                strays.Add(item);
                leftBehind.Add(item);
            }
            Loadout.NotePutAway(character, items);
            Escort.Log(character, $"出艙前留空位（現在 {free} 格，要 {Escort.Settings.FreeSlots} 格）：先把 {string.Join("、", items.Select(i => i.Name).Distinct())} 收回櫃子，陪同結束後會補上");
            return true;
        }

        // ---------------------------------------------------------------- line of fire

        /// <summary>Half the width of the charge's line of fire that has to stay free, and how far it counts.</summary>
        private const float LaneHalf = 120f;
        private const float LaneLength = 900f;
        private const float ToolLane = 500f;
        /// <summary>Once moving aside: until this far off the line (no dithering at its edge).</summary>
        private const float LaneClear = 170f;
        private bool steppingAside;

        /// <summary>
        /// The charge is aiming or using a tool or weapon (a plasma cutter in hand counts as aimed): the line from them
        /// toward the cursor, and how far it's dangerous.
        /// </summary>
        internal static bool LineOfFire(Character charge, out Vector2 direction, out float length)
        {
            direction = Vector2.Zero;
            length = 0f;
            if (charge == null || charge.Removed || charge.IsDead || charge.IsIncapacitated) { return false; }
            bool cutter = false, weapon = false;
            foreach (var item in charge.HeldItems)
            {
                if (item == null) { continue; }
                if (item.HasTag(CuttingEquipment)) { cutter = true; }
                else if (Weapons.IsWeapon(item) || item.GetComponent<RepairTool>() != null) { weapon = true; }
            }
            if (!cutter && !(weapon && (charge.IsKeyDown(InputType.Aim) || charge.IsKeyDown(InputType.Shoot)))) { return false; }
            direction = charge.CursorWorldPosition - charge.WorldPosition;
            if (direction.LengthSquared() < 100f) { return false; }
            direction.Normalize();
            length = cutter && !weapon ? ToolLane : LaneLength;
            return true;
        }

        /// <summary>Between the charge and what it's cutting or shooting at: out of the way first, sideways and a little back.</summary>
        private bool StepAside(float deltaTime)
        {
            var charge = Charge;
            double now = GameClock.Now;
            if (!Escort.Settings.KeepClear || job is Job.Treat or Job.Drag or Job.GiveAir or Job.Suit or Job.Kit or Job.Unload || character.IsClimbing ||
                now < asideRestUntil || !LineOfFire(charge, out Vector2 direction, out float length))
            {
                StopAside();
                return false;
            }
            Vector2 offset = character.WorldPosition - charge.WorldPosition;
            float along = Vector2.Dot(offset, direction);
            Vector2 side = offset - direction * along;
            float off = side.Length();
            bool inLane = along > -40f && along < length && off < (steppingAside ? LaneClear : LaneHalf);
            // A wall, a hull or another sub between them: nothing the charge fires reaches it (2.20.5: it moved aside
            // outside the wreck's wall from a cutter inside, instead of following in).
            if (!inLane || (Escort.Settings.AsideClear && !Exposed(charge)))
            {
                StopAside();
                return false;
            }
            if (double.IsNaN(asideSince)) { asideSince = now; }
            if (Escort.Settings.AsideMax > 0f && now - asideSince > Escort.Settings.AsideMax)
            {
                // Out of the line this long and still in it (the charge keeps turning its way): follow first for a while.
                StopAside();
                asideRestUntil = now + AsideRest;
                if (Note("asidecap", now, 60.0)) { Escort.Log(character, $"讓開 {charge.Name} 的射線超過 {Escort.Settings.AsideMax:0} 秒還在線上 → 先跟上，{AsideRest:0} 秒內不再讓"); }
                return false;
            }
            // Right on the line: either side will do, the same one every time.
            Vector2 away = off > 5f ? side / off : new Vector2(-direction.Y, direction.X) * (character.ID % 2 == 0 ? 1f : -1f);
            bool water = character.AnimController.InWater;
            Vector2 steer = away - direction * 0.6f;
            if (!water)
            {
                // On foot there is only left and right: behind the charge.
                if (Math.Abs(direction.X) < 0.3f) { return false; }
                steer = new Vector2(-Math.Sign(direction.X), 0f);
            }
            if (!steppingAside && Note("aside", GameClock.Now, 60.0)) { Escort.Log(character, $"擋在 {charge.Name} 前面（{along / 100f:0.#} 公尺，中間沒有牆）→ 讓開"); }
            steppingAside = true;
            SteeringManager.Reset();
            SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(steer));
            if (water) { SteeringManager.SteeringAvoid(deltaTime, 2f, 0.5f); }
            return true;
        }

        /// <summary>
        /// 2.22.6.1 H8 (&lt;CombatFixes combataside&gt;): in a fight vanilla's AIObjectiveCombat moves the bot and this
        /// objective's Act does not run, so the escort stepped aside only while following (on 12-18 the player's SMG hit
        /// escort Sabrina five times at 2.8 m while she fought a crawler in his line). Escort.CombatMovePrefix asks this first:
        /// out of the charge's line the same way (<see cref="StepAside"/>), the weapon still used by vanilla; one line per 10 s.
        /// </summary>
        internal bool AsideInFight(float deltaTime)
        {
            if (!StepAside(deltaTime)) { return false; }
            if (Note("combataside", GameClock.Now, 10.0)) { Escort.Log(character, $"交戰中讓開 {Charge?.Name ?? "?"} 的射線（combataside）"); }
            return true;
        }

        private const double AsideRest = 8.0;
        private double asideSince = double.NaN;
        private double asideRestUntil;

        private void StopAside()
        {
            steppingAside = false;
            asideSince = double.NaN;
        }

        /// <summary>
        /// In the charge's line of fire for real: in the same sub (both in its rooms) or both out in the water, and nothing
        /// solid between them (vanilla's sight check, windows block).
        /// </summary>
        internal bool Exposed(Character charge) =>
            charge != null && character.Submarine == charge.Submarine && (character.CurrentHull == null) == (charge.CurrentHull == null) && charge.CanSeeTarget(character);

        /// <summary>Stepping out of the line right now (the smoke check reads it).</summary>
        internal bool SteppingAside => steppingAside;

        /// <summary>Following its charge right now (the job, with its go-to in place; the smoke check reads it).</summary>
        internal bool FollowingNow => job == Job.Follow && follow != null && subObjectives.Contains(follow);

        /// <summary>A mineral in the charge's line of fire, or right next to what they are cutting: theirs.</summary>
        private bool ChargesMineral(Item item)
        {
            var charge = Charge;
            if (!LineOfFire(charge, out Vector2 direction, out float length)) { return false; }
            Vector2 offset = item.WorldPosition - charge.WorldPosition;
            float along = Vector2.Dot(offset, direction);
            return along > 0f && along < length && (offset - direction * along).LengthSquared() < LaneClear * LaneClear;
        }

        // ---------------------------------------------------------------- why not mining

        private const double NoMiningInterval = 5.0;
        private double nextNoMining;

        /// <summary>Nothing picked although the charge is at the site: says why (once in a while), it used to just do nothing.</summary>
        private void ExplainNoMining(double now)
        {
            if (!Escort.Settings.Mine || !Escort.Settings.Collect || now < nextNoMining) { return; }
            nextNoMining = now + NoMiningInterval;
            // What it's about, without the numbers: the same reason isn't said again because a count changed.
            string kind = "blocked", why, say = null;
            if (Cutter(ready: false) is not RepairTool tool) { kind = "cutter"; why = "身上沒有切割器（植物還是可以徒手採）"; say = "我沒有切割器，礦沒辦法幫忙採，植物我可以徒手採。"; }
            else if (Cutter(ready: true) == null) { kind = "fuel"; why = Cutters.NotReady(tool.Item); say = $"我的{tool.Item.Name}沒有{Cutters.FuelName(tool.Item)}了，沒辦法採礦。"; }
            else
            {
                var near = Escort.MineralsNear(Charge, Escort.Settings.CollectRange).ToList();
                if (near.Count == 0) { kind = "none"; why = $"{Escort.Settings.CollectRange / 100f:0} 公尺內沒有礦"; }
                else if (near.All(i => !Pockets.HasRoomFor(character, i)))
                {
                    kind = "full";
                    why = $"背包滿了（附近有 {near.Count} 個礦）";
                    say = $"背包滿了，旁邊的礦我裝不下了。要我搬回船上，請用「採礦」指令。";
                }
                else
                {
                    int cooling = near.Count(i => itemCooldown.TryGetValue(i, out double until) && now < until);
                    int claimed = near.Count(i => Escort.ClaimedByOther(i, character));
                    int theirs = near.Count(ChargesMineral);
                    int hidden = near.Count(i => !Visible(i));
                    why = $"附近 {near.Count} 個礦都不能採（被擋住看不到 {hidden}、在 {Charge.Name} 前面 {theirs}、別人在採 {claimed}、剛剛採不動 {cooling}）";
                }
            }
            if (!Note($"nomine{kind}", now, 120.0)) { return; }
            Escort.Log(character, $"現在不採礦：{why}");
            if (say != null) { Speech.Say(character, Talk.Report, Topic.Escort, $"{Charge.DisplayName}，{say}", $"cwpnomine{character.ID}", 90f); }
        }
    }
}
