// 2.23.0 K3 (SPEC-2.23.0 §3): what a nest is burned with, and what must not be near the flame. A tool is recognised by its
// repair component: it does fire damage, doesn't cut walls (a plasma cutter would), hits items and works in air. What explodes
// is recognised by what the item does when it burns or breaks (vanilla's fuel, oxygen and oxygenite tanks: OnFire wears them
// down, OnBroken is an Explosion of 150), never by name.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The nests' flame tools, their fuel, and the dangers beside the vent.</summary>
    internal static partial class Nests
    {
        /// <summary>The tools and the explosives are looked up this often while there is a nest (s).</summary>
        private const double ToolsEvery = 5.0;
        /// <summary>A tool that starts fires isn't used with something explosive this close to the vent (display units).</summary>
        private const float FireClear = 400f;
        /// <summary>Any flame keeps this far from something explosive (the blast's half reach).</summary>
        internal const float FlameClear = 75f;
        /// <summary>A fuel unit with less than this in it (percent) isn't worth loading.</summary>
        private const float LowFuel = 10f;
        /// <summary>A nest that would take longer than this to burn needs another tool or steadier hands (s).</summary>
        private const float LongestBurn = 60f;

        /// <summary>Whether an item prefab is a flame tool, and whether it explodes when it burns or breaks (looked at once per prefab).</summary>
        private static readonly Dictionary<ItemPrefab, bool> flamePrefabs = new Dictionary<ItemPrefab, bool>(), blastPrefabs = new Dictionary<ItemPrefab, bool>();
        /// <summary>The tools the crew may take, and the explosive things at home, at the last look.</summary>
        private static List<Item> tools => Mine.tools;
        private static List<Item> blasts => Mine.blasts;
        /// <summary>Scratch of the item scans.</summary>
        private static List<Item> found => Mine.found;
        private static ref double nextTools => ref Mine.nextTools;

        /// <summary>Round start: looked up again (the prefabs' kinds don't change).</summary>
        private static void ResetTools()
        {
            tools.Clear();
            blasts.Clear();
            nextTools = 0;
        }

        /// <summary>Every <see cref="ToolsEvery"/> s while there is a nest: the tools and what may explode.</summary>
        private static void StepTools(double now)
        {
            if (!Cadence.Due(ref nextTools, now, ToolsEvery)) { return; }
            tools.Clear();
            ItemScan.Candidates(IsFlame, found);
            foreach (var item in found)
            {
                if (IsFlame(item.Prefab) && item.Condition > 0f && Burns(item) != null && TakeableOrHeld(item)) { tools.Add(item); }
            }
            blasts.Clear();
            ItemScan.Candidates(Explodes, found);
            foreach (var item in found)
            {
                if (Explodes(item.Prefab) && item.Condition > 0f && item.CurrentHull != null && HomeScope.IsHome(item.Submarine)) { blasts.Add(item); }
            }
        }

        /// <summary>The prefab has a repair component with fire damage (which one it is in use, <see cref="Burns"/> says).</summary>
        private static bool IsFlame(ItemPrefab prefab)
        {
            if (prefab == null) { return false; }
            if (flamePrefabs.TryGetValue(prefab, out bool known)) { return known; }
            bool flame = false;
            foreach (var part in prefab.ConfigElement.Elements())
            {
                flame |= part.Name.ToString().ToLowerInvariant() == "repairtool" && part.GetAttributeFloat("firedamage", 0f) > 0f;
            }
            return flamePrefabs[prefab] = flame;
        }

        /// <summary>The prefab explodes when it burns or breaks.</summary>
        private static bool Explodes(ItemPrefab prefab)
        {
            if (prefab == null) { return false; }
            if (blastPrefabs.TryGetValue(prefab, out bool known)) { return known; }
            return blastPrefabs[prefab] = Blast(prefab.ConfigElement, 0);
        }

        /// <summary>A StatusEffect of type OnFire or OnBroken with an Explosion, in the element or its components.</summary>
        private static bool Blast(ContentXElement element, int depth)
        {
            foreach (var part in element.Elements())
            {
                if (part.Name.ToString().ToLowerInvariant() == "statuseffect")
                {
                    string type = part.GetAttributeString("type", "").ToLowerInvariant();
                    if (type != "onfire" && type != "onbroken") { continue; }
                    foreach (var child in part.Elements()) { if (child.Name.ToString().ToLowerInvariant() == "explosion") { return true; } }
                }
                else if (depth < 1 && Blast(part, depth + 1)) { return true; }
            }
            return false;
        }

        /// <summary>The item's component a nest can be burned with (null: none): carried in the hands, works in air, hits items, cuts no walls.</summary>
        internal static RepairTool Burns(Item item)
        {
            var tool = item?.GetComponent<RepairTool>();
            if (tool == null || tool.FireDamage <= 0f || tool.StructureFixAmount < 0f || !tool.HitItems || tool.DisallowUsingByCharacters || tool.Range <= 0f) { return null; }
            if (tool.UsableIn is RepairTool.UseEnvironment.Water or RepairTool.UseEnvironment.None) { return null; }
            return item.GetComponent<Holdable>() != null && item.GetComponent<Turret>() == null ? tool : null;
        }

        /// <summary>Stored or loose and the crew's to take, or on one of our bots.</summary>
        private static bool TakeableOrHeld(Item item)
        {
            if (item.GetRootInventoryOwner() is Character holder) { return Config.IsManagedBot(holder); }
            return SupplySource.Judge(item, SupplyAsk.Delivery(null, DrawNeed.Restock)) == SupplyMiss.None && TakeGate.Judge(item) == PlayerFirstVerdict.Free;
        }

        /// <summary>
        /// The tool's fuel is in it. Never an oxygen source: vanilla's flame tools take one and explode (a use effect of the tool on
        /// a contained oxygen tank).
        /// </summary>
        internal static bool Fuelled(RepairTool tool)
        {
            if (!tool.RequiredItems.ContainsKey(RelatedItem.RelationType.Contained)) { return true; }
            if (tool.Item.OwnInventory == null) { return false; }
            foreach (var item in tool.Item.OwnInventory.AllItems) { if (item.Condition > 0f && IsFuel(tool, item)) { return true; } }
            return false;
        }

        /// <summary>The item is fuel the tool asks for, and no oxygen source.</summary>
        private static bool IsFuel(RepairTool tool, Item item)
        {
            if (item.HasTag(Tags.OxygenSource) || !tool.RequiredItems.TryGetValue(RelatedItem.RelationType.Contained, out var asked)) { return false; }
            foreach (var need in asked) { if (need.MatchesItem(item)) { return true; } }
            return false;
        }

        /// <summary>A fuel unit for the tool: the bot's own, then the nearest the crew may take (null: none).</summary>
        internal static Item FuelFor(RepairTool tool, Character bot)
        {
            foreach (var own in bot.Inventory.AllItems) { if (own.Condition > LowFuel && IsFuel(tool, own)) { return own; } }
            return SupplySource.Pick(i => i.Condition > LowFuel && IsFuel(tool, i) && (i.Container == null || Storage.IsStorageLike(i.Container)) &&
                TakeGate.Judge(i) == PlayerFirstVerdict.Free, SupplyAsk.Delivery(bot, DrawNeed.Restock), out _);
        }

        /// <summary>
        /// The best tool for this bot at this nest: one that starts no fires before one that does, a fuelled one before an empty
        /// one, its own, then the nearest. Null with why.
        /// </summary>
        internal static Item ToolFor(Nest nest, Character bot, out string why)
        {
            why = tools.Count == 0 ? "沒有能噴火的工具（焊槍、噴火器）" : "手不夠穩，燒的比長的慢";
            Item best = null;
            float bestScore = float.MaxValue;
            foreach (var item in tools)
            {
                var tool = item.Removed ? null : Burns(item);
                if (tool == null || (item.GetRootInventoryOwner() is Character holder && holder != bot)) { continue; }
                if (Seconds(nest, tool, bot) > LongestBurn) { continue; }
                bool fires = tool.FireProbability > 0f;
                if (BlastBy(nest, fires) is Item danger)
                {
                    why = $"旁邊有會爆炸的 {danger.Name}，請先搬走";
                    continue;
                }
                float walk = item.CurrentHull == null || nest.Hull == null ? 400f : Math.Min(400f, HullChart.Seconds(item.CurrentHull, nest.Hull));
                float score = (fires ? 2000f : 0f) + (Fuelled(tool) ? 0f : 500f) + (item.IsOwnedBy(bot) ? 0f : walk);
                if (score < bestScore) { (best, bestScore) = (item, score); }
            }
            return best;
        }

        /// <summary>Seconds of flame this bot needs for the whole nest (APPROX: from full growth, at its degree of success).</summary>
        internal static float Seconds(Nest nest, RepairTool tool, Character bot) =>
            DirtRules.BurnSeconds(1f, DirtRules.BurnRate(tool.FireDamage, nest.State.PerDamage, bot == null ? 1f : DirtRules.Steady(tool.DegreeOfSuccess(bot)), nest.State.GrowSeconds));

        /// <summary>Something explosive too close to the vent for this kind of tool (null: none); what people carry moves with them and doesn't count.</summary>
        private static Item BlastBy(Nest nest, bool fires)
        {
            float clear = fires ? FireClear : FlameClear;
            foreach (var item in blasts)
            {
                if (item.Removed || item.CurrentHull != nest.Hull || item.GetRootInventoryOwner() is Character) { continue; }
                if (Vector2.DistanceSquared(item.WorldPosition, nest.Vent.WorldPosition) < clear * clear) { return item; }
            }
            return null;
        }

        /// <summary>What stands in the flame's way (null: nothing): a person or a pet, or something explosive, within reach of the line.</summary>
        internal static string InTheWay(Character burner, Vector2 from, Vector2 to)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c == burner || c.Removed || c.IsDead || HomeScope.HostileHere(c)) { continue; }
                if (c.Submarine == burner.Submarine && Mining.SegmentDistance(c.WorldPosition, from, to) < PersonClear) { return c.DisplayName; }
            }
            foreach (var item in blasts)
            {
                if (item.Removed || item.CurrentHull != burner.CurrentHull || item.GetRootInventoryOwner() is Character) { continue; }
                if (Mining.SegmentDistance(item.WorldPosition, from, to) < FlameClear) { return item.Name; }
            }
            return null;
        }

        /// <summary>A person this close to the flame's line stops it (display units).</summary>
        private const float PersonClear = 70f;

        /// <summary>No tool that any hand could burn this nest with, in words (null: there is one, whoever holds it).</summary>
        private static string ToolLack(Nest nest)
        {
            if (nest.Burner != null) { return null; }
            string why = "沒有能噴火的工具（焊槍、噴火器），請買或做一把";
            foreach (var item in tools)
            {
                var tool = item.Removed ? null : Burns(item);
                if (tool == null || Seconds(nest, tool, null) > LongestBurn) { continue; }
                if (BlastBy(nest, tool.FireProbability > 0f) is Item danger)
                {
                    why = $"旁邊有會爆炸的 {danger.Name}，請先搬走";
                    continue;
                }
                return null;
            }
            return why;
        }
    }
}
