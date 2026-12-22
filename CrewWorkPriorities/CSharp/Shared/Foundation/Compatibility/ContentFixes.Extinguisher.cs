using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// An extinguisher whose definition lost vanilla's effect on people. Vanilla's extinguisher has two RepairTools: one
    /// puts out fires and ignores characters, the other hits characters and takes 15 "burning" a second off whoever it
    /// sprays. An override that keeps only the first (Enhanced Immersion's tools.xml does) can't put out a burning
    /// person any more; with Neurotrauma's burning (limb by limb, slow to fade above 10) that person keeps burning for
    /// about half a minute. While such a spray is used, the same ray vanilla's second tool would cast is cast here, and
    /// the first character it hits loses burning as vanilla's definition takes it. Only where health is decided.
    /// </summary>
    internal static partial class ContentFixes
    {
        /// <summary>Vanilla's extinguisher takes this much burning a second off a person it sprays (Content/Items/Tools/tools.xml).</summary>
        internal const float BurningPerSecond = 15f;
        private static readonly Identifier BurningId = "burning".ToIdentifier();
        /// <summary>What vanilla's character-hitting RepairTool collides with (its Repair: walls, items, characters...).</summary>
        private const Category SprayHits = Category.Cat1 | Category.Cat2 | Category.Cat5 | Category.Cat6 | Category.Cat8 | Category.Cat9;
        /// <summary>Per item prefab: it sprays fire but its definition puts out nobody.</summary>
        private static readonly Dictionary<ItemPrefab, bool> lacking = new Dictionary<ItemPrefab, bool>();

        /// <summary>
        /// From the item's definition (pure over its XML): a RepairTool puts out fires (extinguishamount above 0) while
        /// ignoring characters, and nothing anywhere in the definition reduces burning. Anything that does, however it
        /// is written, counts as having the effect, so it is never doubled. Checked by cwp:selftest.
        /// </summary>
        internal static bool LacksEffect(XElement definition)
        {
            if (definition == null) { return false; }
            bool sprays = definition.Elements().Any(e => Is(e, "RepairTool") && Number(e, "extinguishamount") > 0f && Attribute(e, "ignorecharacters")?.Trim().ToLowerInvariant() == "true");
            if (!sprays) { return false; }
            return !definition.Descendants().Any(e => Is(e, "ReduceAffliction") &&
                new[] { "identifier", "type", "name" }.Any(a => string.Equals(Attribute(e, a)?.Trim(), "burning", StringComparison.OrdinalIgnoreCase)));
        }

        private static bool Is(XElement element, string name) => element.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase);

        /// <summary>Vanilla reads attributes ignoring case.</summary>
        private static string Attribute(XElement element, string name) =>
            element.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;

        private static float Number(XElement element, string name) =>
            float.TryParse(Attribute(element, name), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : 0f;

        /// <summary>Whether this prefab needs the repair, worked out once and said once.</summary>
        private static bool Lacks(ItemPrefab prefab)
        {
            if (prefab == null) { return false; }
            bool lacks;
            lock (gate)
            {
                if (lacking.TryGetValue(prefab, out lacks)) { return lacks; }
                lacks = LacksEffect(prefab.ConfigElement?.Element) && AfflictionPrefab.Prefabs.ContainsKey(BurningId);
                lacking[prefab] = lacks;
            }
            if (lacks)
            {
                string pack = PackageName(prefab.ContentPackage);
                string name = prefab.Name?.Value ?? prefab.Identifier.Value;
                Say($"{pack}|{prefab.Identifier.Value.ToLowerInvariant()}|extinguisher",
                    $"{pack} 的「{name}」：噴到人時不會撲滅身上的火（定義裡少了原版的這項效果）→ 已補上：被噴到的人燃燒每秒減 {BurningPerSecond:0}，和原版一樣");
            }
            return lacks;
        }

        /// <summary>What vanilla's second tool's ray stops at (its Repair, one target): no gaps, holes' sensors, broken items or the tool itself.</summary>
        private static bool Stops(Fixture fixture, Item tool)
        {
            object data = fixture.Body?.UserData;
            if (data == null || data is Gap || data is VineTile || data as string == "ruinroom") { return false; }
            if ((fixture.IsSensor || fixture.CollisionCategories == Category.Cat9) && data is PhysicsBody) { return false; }
            if (tool.StaticFixtures.Contains(fixture)) { return false; }
            return !(data is Item item) || item.Condition > 0f;
        }

        /// <summary>
        /// Postfix on RepairTool.Repair: for a spray that puts out fires but nobody, the first character on the ray
        /// (before any wall, as vanilla's second tool would see it) loses burning. Every other repair tool leaves at the
        /// first two property reads.
        /// </summary>
        private static void RepairPostfix(RepairTool __instance, Vector2 rayStart, Vector2 rayEnd, float deltaTime, Character user, List<Body> ignoredBodies, float maxFraction)
        {
            if (__instance.ExtinguishAmount <= 0f || !__instance.IgnoreCharacters || !Settings.Extinguisher || !Config.IsAuthority || PlayMode.LeftAlone) { return; }
            try
            {
                var tool = __instance.Item;
                if (tool == null || !Lacks(tool.Prefab)) { return; }
                var body = Submarine.PickBody(rayStart, rayEnd, ignoredBodies, SprayHits, ignoreSensors: false, f => Stops(f, tool), allowInsideFixture: true);
                if (body == null || Submarine.LastPickedFraction > maxFraction) { return; }
                var target = body.UserData is Limb limb ? limb.character : body.UserData as Character;
                if (target == null || target.Removed || target.CharacterHealth == null) { return; }
                target.CharacterHealth.ReduceAfflictionOnAllLimbs(BurningId, BurningPerSecond * deltaTime, null, user);
            }
            catch (Exception e) { ModLog.Error("相容修正（滅火器）", e); }
        }
    }
}
