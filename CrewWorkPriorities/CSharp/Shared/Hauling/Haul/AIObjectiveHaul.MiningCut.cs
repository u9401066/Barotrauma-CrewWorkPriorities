using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Mining, out there: cutting.</summary>
    internal sealed partial class AIObjectiveHaul
    {
        private const float CutCountRange = 500f;
        private readonly HashSet<Item> attached = new HashSet<Item>();

        /// <summary>What came loose this soon after the bot's own cutting or picking is its work (s).</summary>
        private const double WorkWindow = 1.0;
        /// <summary>When the bot last had its beam or hands on the rock.</summary>
        private double workedAt = double.NegativeInfinity;
        /// <summary>What this bot got off the rock (the report's "採下").</summary>
        private readonly HashSet<Item> cutLoose = new HashSet<Item>();
        /// <summary>What this bot has had on it (the rest of <see cref="cutLoose"/> somebody else took, or it still lies out there).</summary>
        private readonly HashSet<Item> handled = new HashSet<Item>();

        /// <summary>
        /// Cut loose next to the bot: counted here, not when the cut reports. Once it's loose it's picked up and the cut
        /// dropped before that, and the beam cuts those next to each other at the same time. Only while the bot is at it, and
        /// not what comes off into someone else's hands (2.23.0 counted the five minerals a player mined next to it: "採下 11
        /// 個，收好 6 件").
        /// </summary>
        private void CountCut()
        {
            double now = GameClock.Now;
            if (cut != null) { workedAt = now; }
            bool working = now - workedAt <= WorkWindow;
            attached.RemoveWhere(i =>
            {
                if (Escort.IsAttachedMineral(i)) { return false; }
                if (working && !i.Removed && !(i.GetRootInventoryOwner() is Character other && other != character) &&
                    Vector2.DistanceSquared(i.WorldPosition, character.WorldPosition) < CutCountRange * CutCountRange)
                {
                    cutLoose.Add(i);
                    wait.Progress();
                }
                return true;
            });
            if (character.CurrentHull == null) { attached.UnionWith(queue.Where(Escort.IsAttachedMineral)); }
            if (cutTarget == null || Escort.IsAttachedMineral(cutTarget)) { return; }
            cutTarget = null;
            RemoveSubObjective(ref cut);
        }

        /// <summary>Where what it cut loose went, other than with this bot: taken by somebody else, and still lying out there.</summary>
        private (int Taken, int Left) CutElsewhere()
        {
            int taken = 0, left = 0;
            foreach (var i in cutLoose)
            {
                if (handled.Contains(i)) { continue; }
                if (!i.Removed && i.ParentInventory == null && !WorldState.IsCrewSub(i.Submarine)) { left++; }
                else { taken++; }
            }
            return (taken, left);
        }

        /// <summary>Loose, or a mineral still stuck to the rock.</summary>
        private static bool Fetchable(Item item) => Haul.Loose(item) || Escort.IsAttachedMineral(item);

        /// <summary>Beside a mineral it can't see this long: the rock is in between (s).</summary>
        private const float HiddenTime = 25f;
        /// <summary>From far off: tried this often before it's left; in between it rests this long (s) while there are others to take.</summary>
        private const int FarTries = 3;
        private const double FarRetry = 20.0;
        private readonly Dictionary<Item, int> farTries = new Dictionary<Item, int>();
        private readonly Dictionary<Item, double> farRest = new Dictionary<Item, double>();
        private Item hiddenItem;
        private float hiddenFor;

        /// <summary>
        /// No way to it from far off, though the piece beside it can be got to (12-24, always the uppermost of four): those first, and this one
        /// again soon, when the bot is there; alone it is tried again at once (<see cref="NextItem"/>). The try counts for everything within
        /// <paramref name="around"/> of it too. False: tried often enough, or it isn't far.
        /// </summary>
        private bool TryLater(Item item, float around = 0f)
        {
            foreach (var i in queue)
            {
                if (i == item || Vector2.DistanceSquared(i.WorldPosition, item.WorldPosition) < around * around) { farTries[i] = farTries.TryGetValue(i, out int tries) ? tries + 1 : 1; }
            }
            if (!farTries.TryGetValue(item, out int tried) || tried >= FarTries || Vector2.DistanceSquared(character.WorldPosition, item.WorldPosition) <= CutRange * CutRange * 4f) { return false; }
            double now = GameClock.Now;
            farRest[item] = now + FarRetry;
            if (Nearest(now, resting: false) is Item other && !Mining.TooDeep(character, other)) { Haul.Log(character, $"{item.Name} 還找不到路過去 → 先採旁邊的，到了那裡再試"); }
            return true;
        }

        /// <summary>The mineral, or its face just in front of the rock (<see cref="Mining.FaceInSight"/>), is in sight.</summary>
        private bool InView(Item mineral) => character.CanSeeTarget(mineral) || Mining.FaceInSight(character.AnimController.AimSourceWorldPos, mineral.WorldPosition);

        /// <summary>Over to the mineral, then the cutter on it; cut loose, it's fetched like any other item.</summary>
        private void Cut(Item item, float deltaTime)
        {
            if (Mining.TooDeep(character, item))
            {
                failed[item] = GameClock.Now + ItemCooldown * 5;
                Haul.Log(character, $"{item.Name} 太深，潛水裝受不了 → 跳過", Color.Orange);
                return;
            }
            RepairTool tool = null;
            if (!Gathering.ByHand(item))
            {
                var cutter = Cutters.Carried(character, ready: true);
                if (cutter == null && Cutters.Carried(character, ready: false) is Item empty)
                {
                    if (Cutters.Reload(character, empty, keepOne: true) is string done)
                    {
                        cutter = empty;
                        Haul.Log(character, done);
                    }
                    else
                    {
                        HeadHome($"{empty.Name} 的{Cutters.FuelName(empty)}用完了", GameClock.Now, danger: false);
                        return;
                    }
                }
                if (cutter == null)
                {
                    HeadHome("身上沒有切割器", GameClock.Now, danger: false);
                    return;
                }
                tool = cutter.GetComponent<RepairTool>();
            }
            bool close = Vector2.DistanceSquared(character.WorldPosition, item.WorldPosition) < CutRange * CutRange;
            bool near = close && InView(item);
            if (!near && cut == null)
            {
                // Beside it with the rock in between: only so long, then another one.
                if (hiddenItem != item) { hiddenItem = item; hiddenFor = 0f; }
                if (close && (hiddenFor += deltaTime) > HiddenTime)
                {
                    hiddenItem = null;
                    RemoveSubObjective(ref fetch);
                    failed[item] = GameClock.Now + ItemCooldown;
                    Haul.Log(character, $"{item.Name} 前面有岩壁擋著 → 採別的", Color.Orange);
                    return;
                }
                ClearJobs(fetch);
                if (fetch != null && fetchTarget != item) { RemoveSubObjective(ref fetch); }
                fetchTarget = item;
                var target = item;
                TryAddSubObjective(ref fetch,
                    () =>
                    {
                        ISpatialEntity spot = Mining.StandSpot(character, target);
                        return new AIObjectiveEscortReach(character, objectiveManager, spot ?? target,
                            () => Vector2.DistanceSquared(character.WorldPosition, target.WorldPosition) < CutRange * CutRange * 0.8f && InView(target),
                            () => true, TravelTimeout, spot == null ? 150f : 40f) { PathOutside = InView(target) == otherSteering };
                    },
                    onCompleted: () => RemoveSubObjective(ref fetch),
                    onAbandon: () =>
                    {
                        RemoveSubObjective(ref fetch);
                        if (TryLater(target)) { return; }
                        failed[target] = GameClock.Now + ItemCooldown;
                        Haul.Log(character, $"到不了 {target.Name} → 採別的", Color.Orange);
                    });
                return;
            }
            ClearJobs(cut);
            if (cut != null && cutTarget != item) { RemoveSubObjective(ref cut); }
            cutTarget = item;
            var mineral = item;
            TryAddSubObjective(ref cut,
                () => AIObjectiveGather.Create(character, objectiveManager, mineral, tool),
                onCompleted: () => RemoveSubObjective(ref cut),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref cut);
                    failed[mineral] = GameClock.Now + ItemCooldown;
                });
        }
    }
}
