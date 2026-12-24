// 2.23.0 K4 (SPEC-2.23.0 §4). The deconstructor with stacks (Ref R240, R242): vanilla works off the input from its last slot, one
// piece after the other, and moves the rest up (MoveInputQueue), so a loaded input runs by itself; it locks the input for players
// while it runs, but a bot's TryPutItem still goes in (vanilla's own deconstruct order does the same). The safe-scrap rule S7
// ("only this item in its input") means for a load: every piece in the input is one this haul put there, each judged again just
// before the start; nobody else has the machine selected; it isn't running, unless it is running this very load.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>2.23.0 (K4): a crate's load in the deconstructor, and what comes out of it.</summary>
    internal static partial class BulkHaul
    {
        /// <summary>A load in a machine, watched until the machine has worked it off.</summary>
        private sealed class MachineRun
        {
            /// <summary>The machine.</summary>
            public Deconstructor Machine;
            /// <summary>The pieces put in, each with why it goes.</summary>
            public readonly Dictionary<Item, Pile> Pieces = new Dictionary<Item, Pile>();
            /// <summary>What lay in its output before (not ours).</summary>
            public HashSet<Item> Before;
            /// <summary>What comes out belongs to this home place.</summary>
            public HomePlace Side;
            /// <summary>Who loaded it.</summary>
            public string By;
            /// <summary>It was started.</summary>
            public bool Started;
            /// <summary>Said that it lies there not started (once).</summary>
            public bool Said;
            /// <summary>When it stopped with pieces still in it (NaN: it hasn't).</summary>
            public double StoppedAt = double.NaN;
        }

        /// <summary>A machine that stopped with our pieces in it gets this long before they are let go.</summary>
        private const double StoppedFor = 20.0;
        /// <summary>The bot waits at the machine for a slot this long at most (seconds of the machine's work).</summary>
        private const float StayFor = 20f;

        /// <summary>The loads under way.</summary>
        private static List<MachineRun> runs => Mine.runs;

        /// <summary>The run of a machine (null: none of ours).</summary>
        private static MachineRun RunOf(Deconstructor machine)
        {
            foreach (var r in runs) { if (r.Machine == machine) { return r; } }
            return null;
        }

        /// <summary>
        /// The deconstructor at home for these pieces (null: none): working, powered, open to <paramref name="who"/>, never a
        /// resident's, one that gives something for them; a free one first, then one on the pieces' own side, then the nearest. A busy one is waited for beside it.
        /// </summary>
        private static Deconstructor MachineFor(List<Item> items, HomePlace side, Character who) =>
            ItemScan.Of(ScanBucket.Deconstructor).Select(i => i.GetComponent<Deconstructor>())
                .Where(d => d != null && !d.Item.Removed && HomeScope.IsHome(d.Item.Submarine) && !HomeScope.IsHarborMachine(d.Item) &&
                    d.Item.Condition > 0f && d.HasPower && d.InputContainer != null && d.OutputContainer != null && d.Item.HasAccess(who) && items.Any(i => Empties.MachineYields(i, d.Item)))
                .OrderBy(d => WhyBusy(d) == null ? 0 : 1)
                .ThenBy(d => Feeds(d) ? 1 : 0) // 2.26.2: two machines, two piles
                .ThenBy(d => HomeScope.PlaceOf(d.Item.Submarine) == side ? 0 : 1)
                .ThenBy(d => Vector2.DistanceSquared(d.Item.WorldPosition, items[0].WorldPosition)).FirstOrDefault();

        /// <summary>
        /// Why the machine can't take a piece of ours now (null: it can): broken or gone, no power, someone at it, running for someone
        /// else, someone else's things in it, or its output full. <paramref name="except"/>: the bot that stands there to load it.
        /// </summary>
        private static string WhyBusy(Deconstructor d, Character except = null)
        {
            if (d.Item.Removed || d.Item.Condition <= 0f || d.InputContainer == null || d.OutputContainer == null) { return "拆解機壞了"; }
            if (!d.HasPower) { return "拆解機沒電"; }
            if (Empties.AtMachine(d.Item, except) is Character user) { return $"{user.Name} 在用拆解機"; }
            var ours = RunOf(d);
            if (d.IsActive && ours == null) { return "拆解機在拆別的東西"; }
            if (d.InputContainer.Inventory.AllItems.Any(i => ours?.Pieces.ContainsKey(i) != true)) { return "拆解機裡有別人的東西"; }
            if (ours?.Started == true && !d.IsActive && !d.InputContainer.Inventory.IsEmpty() && PlayerTouch.Since(d.Item, GameClock.Now) < Fixes.PlayerHold.Value) { return "玩家剛關掉拆解機"; }
            return FreeSlots(d.OutputContainer.Inventory) == 0 ? "拆解機的輸出格滿了" : null;
        }

        /// <summary>
        /// The piece may still go into the machine: the machine makes something of it, nothing is in it, and its own reason holds:
        /// scrap by the safe rules and untouched by a player since (S1 to S6), still marked by the player, or from the players' bin.
        /// </summary>
        private static bool MayFeed(Pile from, Deconstructor d, Item item)
        {
            if (item.Removed || item.OwnInventory?.IsEmpty() == false || !Empties.MachineYields(item, d.Item)) { return false; }
            return from switch
            {
                Pile.Empties => Empties.Classify(item) == EmptyKind.Scrap && !Ownership.PlayerTouched(item),
                Pile.Marked => Item.DeconstructItems.Contains(item),
                _ => true,
            };
        }

        /// <summary>What <see cref="Feed"/> did.</summary>
        internal enum Fed
        {
            /// <summary>A piece went in (or was set aside): go on.</summary>
            Piece,
            /// <summary>Everything is in and the machine runs.</summary>
            Done,
            /// <summary>A slot frees soon: stay.</summary>
            Stay,
            /// <summary>It takes longer: put the crate down and come back.</summary>
            Later,
        }

        /// <summary>
        /// One step at the machine: the next piece out of the crate into the input; when no more goes in, the machine is started
        /// (once: a running load only grows). <paramref name="why"/>: what it waits for.
        /// </summary>
        internal static Fed Feed(Haul h, Character bot, out string why)
        {
            var d = h.Machine;
            var input = d.InputContainer.Inventory;
            var ours = RunOf(d);
            why = WhyBusy(d, bot);
            if (why != null)
            {
                if (ours == null || !d.IsActive) { StowOutput(d, 1); }
                return Fed.Later;
            }
            // 2.26.2: before the first piece: a pile gives more than one thing, so two slots of the output should be free.
            if (ours == null && !d.IsActive) { StowOutput(d, 2); }
            var next = h.Box.Inventory.AllItems.FirstOrDefault(i => h.Load.Contains(i) && (!MayFeed(h.From, d, i) || input.CanBePut(i)));
            if (next != null && !MayFeed(h.From, d, next))
            {
                // Refused: beside the machine, for the empties' own routine; the others go on.
                next.Drop(bot);
                Leave(h, next, "拆解機拆不出東西，或玩家改了主意");
                return Fed.Piece;
            }
            if (next != null && input.TryPutItem(next, bot))
            {
                if (ours == null)
                {
                    // 2.26.2: what a machine aboard makes of the station's used-up things stays where things are made of it.
                    var side = h.From == Pile.Empties && HomeScope.PlaceOf(d.Item.Submarine) is HomePlace at and not HomePlace.Away ? at : h.Side;
                    ours = new MachineRun { Machine = d, Before = new HashSet<Item>(d.OutputContainer.Inventory.AllItems), Side = side, By = bot.Name };
                    runs.Add(ours);
                }
                ours.Pieces[next] = h.From;
                if (d.IsActive) { ItemLedger.Fed(d, next, bot, "大批拆解"); }
                Delivered(h, next);
                return Fed.Piece;
            }
            if (ours != null && !d.IsActive && !input.IsEmpty() && !StartLoad(ours, bot)) { why = "拆解機啟動不了"; return Fed.Later; }
            if (h.Load.Count == 0) { return Fed.Done; }
            // The slot that is worked off next is the last one: how long until it is empty.
            var last = input.LastOrDefault();
            float slot = last == null ? 0f : input.AllItems.Count(i => i.Prefab == last.Prefab && input.FindIndex(i) == input.FindIndex(last)) * MachineSeconds(last, d);
            why = "拆解機滿了，等它拆";
            return slot <= StayFor ? Fed.Stay : Fed.Later;
        }

        /// <summary>The machine is started with what is in it (all of it ours: WhyBusy); it needs nobody beside it after that.</summary>
        private static bool StartLoad(MachineRun r, Character bot)
        {
            var d = r.Machine;
            // S7: every piece once more, right before the start; one that no longer may (a player had it since) comes out beside the machine.
            foreach (var item in d.InputContainer.Inventory.AllItems.Where(i => r.Pieces.TryGetValue(i, out var from) && !MayFeed(from, d, i)).ToList())
            {
                item.Drop(bot);
                r.Pieces.Remove(item);
            }
            if (d.InputContainer.Inventory.IsEmpty()) { return false; }
            ItemLedger.Deconstruct(d, bot, "大批拆解");
            if (!d.IsActive) { return false; }
            r.Started = true;
            var inside = d.InputContainer.Inventory.AllItems.ToList();
            Journal.Note(Tag, $"{bot.Name} 啟動 {d.Item.Name}：{inside.Count} 件，約 {inside.Sum(i => MachineSeconds(i, d)):0} 秒（放著自己拆，不用等）");
            return true;
        }

        /// <summary>The whole load is in the machine and nobody has started it yet.</summary>
        internal static bool NeedsStart(Haul h) =>
            h.Machine != null && h.Load.Count == 0 && RunOf(h.Machine) is { Started: false } && !h.Machine.IsActive && !h.Machine.InputContainer.Inventory.IsEmpty();

        /// <summary>
        /// At the machine with everything in: started, once nobody else stands at it and nothing foreign lies in it (without power it
        /// waits switched on, as vanilla's does).
        /// </summary>
        /// <returns>What it waits for (null: it runs, or nothing is left to start).</returns>
        internal static string StartWhole(Haul h, Character bot)
        {
            var d = h.Machine;
            if (RunOf(d) is not MachineRun r) { return null; }
            if (Empties.AtMachine(d.Item, bot) is Character user) { return $"{user.Name} 在用拆解機"; }
            if (d.InputContainer.Inventory.AllItems.Any(i => !r.Pieces.ContainsKey(i))) { return "拆解機裡有別人的東西"; }
            StartLoad(r, bot);
            h.ProgressAt = GameClock.Now;
            return d.IsActive || d.InputContainer.Inventory.IsEmpty() ? null : "拆解機啟動不了";
        }

        /// <summary>Called away in the middle of loading: what is in already is started, if the machine is still within reach.</summary>
        private static void StartLeft(Haul h, Character bot)
        {
            if (h.Machine == null || RunOf(h.Machine) is not MachineRun r || h.Machine.IsActive || h.Machine.InputContainer.Inventory.IsEmpty()) { return; }
            if (WhyBusy(h.Machine, bot) == null && !bot.IsIncapacitated && bot.CanInteractWith(h.Machine.Item, checkLinked: false)) { StartLoad(r, bot); }
        }

        /// <summary>APPROX: the machine's seconds for one piece at full power (a deconstruct time of its own in outposts, Ref R240).</summary>
        private static float MachineSeconds(Item item, Deconstructor d) =>
            (d.Item.Submarine?.Info?.IsOutpost == true ? item.Prefab.DeconstructTimeInOutposts : item.Prefab.DeconstructTime) / Math.Max(0.1f, d.DeconstructionSpeed);

        /// <summary>A haul that waits for its machine: wanted again once the machine could take a piece.</summary>
        private static void AwaitMachine(Haul h, double now)
        {
            if (h.Machine == null) { h.AwaitsMachine = false; return; }
            if (now - h.IdleSince > GiveUpAfter)
            {
                h.AwaitsMachine = false;
                return;
            }
            if (WhyBusy(h.Machine) != null) { return; }
            var piece = h.Load.FirstOrDefault(i => !i.Removed);
            // Half a crate's room is worth the walk back, or an idle machine.
            if (piece != null && h.Machine.IsActive && h.Machine.InputContainer.Inventory.HowManyCanBePut(piece.Prefab, piece.Condition) < Math.Min(h.Load.Count, 8)) { return; }
            h.AwaitsMachine = false;
            h.IdleSince = now;
        }

        /// <summary>A piece reached its exit.</summary>
        internal static void Delivered(Haul h, Item item)
        {
            h.Load.Remove(item);
            claims.Remove(item);
            h.Done++;
            h.ProgressAt = GameClock.Now;
        }

        /// <summary>A piece is left out of the haul (someone took it, out of reach, refused): everyone's again.</summary>
        internal static void Leave(Haul h, Item item, string why)
        {
            h.Left.Remove(item);
            h.Load.Remove(item);
            claims.Remove(item);
            h.Out++;
            if (h.Out <= 3) { Log.Detail(LogArea.Logistics, $"[CWP {Tag}] 大批搬運不帶 {item.Name}#{item.ID}：{why}"); }
        }

        /// <summary>Once a second: a load worked off gives its products to storage (Empties' made list); one that was stopped is let go.</summary>
        private static void WatchMachines(double now)
        {
            for (int i = runs.Count - 1; i >= 0; i--)
            {
                var r = runs[i];
                var d = r.Machine;
                if (d.Item.Removed) { runs.RemoveAt(i); continue; }
                foreach (var o in d.OutputContainer.Inventory.AllItems)
                {
                    if (!r.Before.Contains(o) && !HomeScope.Recorded(o, out _)) { HomeScope.Record(o, r.Side); }
                }
                bool left = d.InputContainer.Inventory.AllItems.Any(r.Pieces.ContainsKey);
                if (d.IsActive || (left && !r.Started && hauls.Any(h => !h.Over && h.Machine == d)))
                {
                    r.StoppedAt = double.NaN;
                    continue;
                }
                if (left)
                {
                    if (double.IsNaN(r.StoppedAt)) { r.StoppedAt = now; }
                    if (r.Said || now - r.StoppedAt < StoppedFor) { continue; }
                    Journal.Note(Tag, $"{d.Item.Name} {(d.Item.Condition <= 0f ? "壞了" : r.Started ? "被關掉了" : "還沒啟動")}，裡面還有 {d.InputContainer.Inventory.AllItems.Count(r.Pieces.ContainsKey)} 件（{r.By} 放的）：先留在裡面，{(r.Started ? "要拆請再按啟動" : "下一批一起拆")}", always: true);
                    // Never started: still ours, so the next load for this machine goes in beside it and starts both.
                    if (!r.Started) { r.Said = true; continue; }
                }
                runs.RemoveAt(i);
                var fresh = d.OutputContainer.Inventory.AllItems.Where(o => !r.Before.Contains(o)).ToList();
                if (fresh.Count == 0) { continue; }
                Empties.StowOutput(fresh, now);
                Journal.Note(Tag, $"{d.Item.Name} 拆好了：{string.Join("、", fresh.GroupBy(o => o.Name).Select(g => $"{g.Key} ×{g.Count()}"))} → 收進櫃子");
            }
        }

        /// <summary>A full output holds the load up: with fewer than <paramref name="least"/> slots free, what lies in it goes to storage.</summary>
        private static void StowOutput(Deconstructor d, int least)
        {
            if (d.OutputContainer == null || FreeSlots(d.OutputContainer.Inventory) >= least) { return; }
            Empties.StowOutput(d.OutputContainer.Inventory.AllItems.Where(o => TakeGate.Judge(o) == PlayerFirstVerdict.Free).ToList(), GameClock.Now);
        }
    }
}
