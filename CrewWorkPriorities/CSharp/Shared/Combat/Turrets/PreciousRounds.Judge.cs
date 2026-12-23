// 2.26.0: decided from what the item definitions say, never by an item's or a mod's name. Over the 77 mods of 12-23 it takes in the alien
// shell, every physicorium, dementonite, fulgurium and incendium round, vanilla's and the mods', the mods' dear railgun shells (300 marks
// and more a shot) and the exploding coilgun box (a C4 block for half the shots of a plain box, 5.8 times its price shot for shot);
// not the shredder (2.1 times), the piercing (3.5) nor the exploding flak box (2.8).
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace CrewWorkPriorities
{
    /// <summary>Which rounds are precious for a gun, read from the item definitions once.</summary>
    internal static partial class PreciousRounds
    {
        /// <summary>How deep a recipe's ingredients are looked into (a nuclear shell: a block of IC4: incendium).</summary>
        private const int Depth = 4;
        /// <summary>What one shot takes of a round that is gone with it (%).</summary>
        private const float WholeRound = 100f;

        /// <summary>What a round is for one kind of loader (whatever is out there now, and whatever the switch says).</summary>
        private readonly struct Verdict
        {
            /// <summary>Too good for small fry.</summary>
            public readonly bool Precious;
            /// <summary>...and the one to bring for what is worth it: no gravity shell, no nuclear one.</summary>
            public readonly bool Better;
            /// <summary>Its author holds it back, or it is a nuclear one he gave no rank: no plain round, and never brought first.</summary>
            public readonly bool HeldBack;
            /// <summary>Gone with its shot (a shell; a box has many).</summary>
            public readonly bool OneShot;

            public Verdict(bool precious, bool better, bool heldBack, bool oneShot)
            {
                Precious = precious;
                Better = better;
                HeldBack = heldBack;
                OneShot = oneShot;
            }
        }

        /// <summary>The verdict per loader and round prefab, and the plain round per loader prefab: the price of a share of it, and how hard it hits.</summary>
        private static readonly Dictionary<(ItemPrefab Loader, ItemPrefab Round), Verdict> verdicts = new Dictionary<(ItemPrefab Loader, ItemPrefab Round), Verdict>();
        private static readonly Dictionary<ItemPrefab, (float Price, float Hit)> plainShots = new Dictionary<ItemPrefab, (float Price, float Hit)>();
        /// <summary>The rounds a loader prefab takes, as a standing question to the item scan.</summary>
        private static readonly Dictionary<ItemPrefab, ItemScan.PrefabFilter> rounds = new Dictionary<ItemPrefab, ItemScan.PrefabFilter>();

        /// <summary>A round start: the definitions are read again.</summary>
        private static void Forget()
        {
            verdicts.Clear();
            plainShots.Clear();
            rounds.Clear();
        }

        /// <summary>What this round is for this loader's gun.</summary>
        private static Verdict Judge(ItemContainer loader, ItemPrefab round)
        {
            var key = (loader.Item.Prefab, round);
            if (verdicts.TryGetValue(key, out var known)) { return known; }
            float price = round.DefaultPrice?.Price ?? 0f, takes = ShotTakes(round), rank = round.BotPriority;
            var plain = PlainShot(loader);
            bool precious = PreciousRule.IsPrecious(AlienMade(round, 0), price, price * takes, plain.Price);
            var shot = Weapons.Shot(TurretRounds.ProjectileOf(round));
            bool heldBack = PreciousRule.IsHeldBack(rank, shot.Blast);
            return verdicts[key] = new Verdict(precious, PreciousRule.IsBetter(precious, heldBack, rank, shot.Hit, plain.Hit), heldBack, takes >= WholeRound);
        }

        /// <summary>Too good for small fry in this loader's gun.</summary>
        private static bool IsPrecious(ItemContainer loader, ItemPrefab round) => Judge(loader, round).Precious;

        /// <summary>An alien material itself (vanilla files it under both), or something no recipe makes without one.</summary>
        private static bool AlienMade(ItemPrefab prefab, int depth)
        {
            if (prefab == null) { return false; }
            if (prefab.Category.HasFlag(MapEntityCategory.Alien) && prefab.Category.HasFlag(MapEntityCategory.Material)) { return true; }
            if (depth >= Depth || prefab.FabricationRecipes == null || prefab.FabricationRecipes.Count == 0) { return false; }
            foreach (var recipe in prefab.FabricationRecipes.Values)
            {
                bool alien = false;
                foreach (var need in recipe.RequiredItems)
                {
                    // The spent box a recycling takes says nothing about what goes into it.
                    if (Empties.IsRecycleRequirement(need)) { continue; }
                    bool any = false, all = true;
                    foreach (var p in need.ItemPrefabs)
                    {
                        any = true;
                        if (!AlienMade(p, depth + 1)) { all = false; break; }
                    }
                    if (any && all) { alien = true; break; }
                }
                if (!alien) { return false; }
            }
            return true;
        }

        /// <summary>How much of a box one shot takes (%), from the box's own OnUse effect; a shell is gone with its shot.</summary>
        private static float ShotTakes(ItemPrefab round)
        {
            float most = 0f;
            if (round.ConfigElement?.Element is not System.Xml.Linq.XElement root) { return WholeRound; }
            foreach (var box in root.Elements())
            {
                if (!TurretRounds.Named(box, "ItemContainer")) { continue; }
                foreach (var e in box.Elements())
                {
                    if (TurretRounds.Named(e, "StatusEffect") && string.Equals(TurretRounds.AttrText(e, "type"), "OnUse", StringComparison.OrdinalIgnoreCase))
                    {
                        most = Math.Max(most, -TurretRounds.Attr(e, "condition", 0f));
                    }
                }
            }
            return most > 0f ? most : WholeRound;
        }

        /// <summary>The cheapest shot the loader takes that anybody can make (no blueprint, nothing to pay): price × share of the box (0: none), and its hit.</summary>
        private static (float Price, float Hit) PlainShot(ItemContainer loader)
        {
            var kind = loader.Item.Prefab;
            if (plainShots.TryGetValue(kind, out var known)) { return known; }
            float least = 0f;
            ItemPrefab plain = null;
            foreach (var p in ItemPrefab.Prefabs)
            {
                float price = p.DefaultPrice?.Price ?? 0f;
                if (price <= 0f || !Takes(loader.ContainableItemIdentifiers, p) || !Ordinary(p)) { continue; }
                float shot = price * ShotTakes(p);
                if (plain != null && shot >= least) { continue; }
                least = shot;
                plain = p;
            }
            return plainShots[kind] = (least, plain == null ? 0f : Weapons.Shot(TurretRounds.ProjectileOf(plain)).Hit);
        }

        /// <summary>A fabricator makes it for anybody.</summary>
        private static bool Ordinary(ItemPrefab prefab)
        {
            foreach (var recipe in prefab.FabricationRecipes.Values)
            {
                if (!recipe.RequiresRecipe && recipe.RequiredMoney <= 0 && !recipe.HideForNonTraitors) { return true; }
            }
            return false;
        }

        /// <summary>A loader that takes these identifiers and tags takes the prefab.</summary>
        private static bool Takes(ImmutableHashSet<Identifier> ids, ItemPrefab prefab)
        {
            if (ids.Contains(prefab.Identifier)) { return true; }
            foreach (var tag in prefab.Tags)
            {
                if (ids.Contains(tag)) { return true; }
            }
            return false;
        }
    }
}
