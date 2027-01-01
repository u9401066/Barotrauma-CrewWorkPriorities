using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Definition-level differences in a package's XML. No prefab resolution or game state is assumed.</summary>
    internal static class ModFacts
    {
        private static bool Wrapper(string name) =>
            name is "items" or "afflictions" or "override" or "overrides" or "itemassembly" or "itemassemblies";

        // Afflictions files may use the concrete class name in place of <Affliction>.
        private static bool Condition(XElement node, string kind) =>
            kind is "affliction" or "internaldamage" or "bleeding" or "burn" or "acidburn" or "oxygenlow" or
                "bloodloss" or "stun" or "slow" or "pressure" or "afflictionhusk" or "afflictionspaceherpes" or
                "afflictionpsychosis" or "buffdurationincrease" or "infection" ||
            (Attribute(node, "type").Length > 0 && (Attribute(node, "maxstrength").Length > 0 || Attribute(node, "limbspecific").Length > 0));

        // Vanilla medical supplies use concrete names (e.g. <AntiRad>) directly in <Items>.
        // A category also identifies a standalone mod item outside this collection.
        private static bool ItemDefinition(XElement node, string kind, string collection) =>
            kind == "item" || (collection != "afflictions" && kind != "affliction" &&
            (collection == "items" || Attribute(node, "category").Length > 0));

        /// <summary>Accept a single definition as well as a collection. Reject unrelated root nodes before replacing a baseline.</summary>
        internal static bool SupportedRoot(XElement root)
        {
            if (root == null) { return false; }
            string kind = Key(root);
            return Wrapper(kind) || kind is "item" or "affliction" ||
                (Attribute(root, "identifier").Length > 0 && (Condition(root, kind) || ItemDefinition(root, kind, "")));
        }

        /// <summary>Read definitions in document order. Never descend into a definition's ingredients or effects.</summary>
        internal static IEnumerable<XElement> Read(XElement root)
        {
            if (root == null) { yield break; }
            var pending = new Stack<(XElement Node, bool Assembly, string Collection)>();
            pending.Push((root, false, ""));
            while (pending.Count > 0)
            {
                var (node, assembly, collection) = pending.Pop();
                string kind = Key(node);
                if (!Wrapper(kind))
                {
                    bool item = ItemDefinition(node, kind, collection);
                    if (!item && collection != "afflictions" && !Condition(node, kind)) { continue; }
                    string id = Attribute(node, "identifier").ToLowerInvariant();
                    // Saved assemblies place existing prefabs by entity ID rather than defining them.
                    if (id.Length > 0 && !(assembly && Attribute(node, "id").Length > 0))
                    {
                        yield return Describe(node, item ? "item" : "affliction", id);
                    }
                    continue;
                }
                bool placed = assembly || kind is "itemassembly" or "itemassemblies";
                string scope = kind is "override" or "overrides" ? collection : kind;
                foreach (var part in node.Elements().Reverse()) { pending.Push((part, placed, scope)); }
            }
        }

        private static string Key(XElement e) => e.Name.LocalName.ToLowerInvariant();

        private static string Attribute(XElement e, string key) =>
            e.Attributes().FirstOrDefault(a => key.Equals(a.Name.LocalName, StringComparison.OrdinalIgnoreCase))?.Value.Trim() ?? "";

        private static string ListOf(IEnumerable<string> values) =>
            string.Join(",", values.Where(v => v.Length > 0).Distinct(StringComparer.Ordinal).OrderBy(v => v, StringComparer.Ordinal));

        private static string Tokens(string value) => ListOf(value.ToLowerInvariant().Split(',').Select(v => v.Trim()));

        private static bool Has(string value, string token) =>
            value.Split(',').Any(s => token.Equals(s.Trim(), StringComparison.OrdinalIgnoreCase));

        // Direct Item components only. Container preferences are read separately for the storage planner.
        // Include an unfamiliar component from a third-party mod, even if CWP has no specialised rule for it.
        private static bool Component(string name) => !Presentation(name) && name is not
            ("body" or "staticbody" or "aitarget" or "trigger" or "statuseffect" or "upgrade" or "upgrades" or
            "preferredcontainer" or "skillrequirement" or "fabricationrequirement" or "deconstruct" or "fabricate" or "suitabletreatment");

        private static bool Presentation(string name) => name is
            "sprite" or "inventoryicon" or "icon" or "description" or "price" or "sound" or "soundelement" or
            "spritedecoration" or "particleemitter" or "particle" or "lighttexture" or "hud" or "guistyle" or "guiframe" or
            "skillrequirementhint" or "minimapicon" or "statuseffecticon" ||
            name.EndsWith("sprite", StringComparison.Ordinal);

        private static bool Treatment(string key) => key is
            "suitabletreatment" or "treatment" or "reduceaffliction" or "removeaffliction" or "healaffliction" or "cureaffliction";

        private static bool MedicalAttribute(string key) => key is "canbeusedinhealthinterface" or "useinhealthinterface" or
            "useonself" or "useonothers" or "medicalskillrequirement" or "allowuseonothers" or "allowuseonself" or
            "useonsecondaryuse" or "allowusewhenworn";

        private static bool Medicine(XElement item) =>
            Has(Attribute(item, "category"), "medical") || Has(Attribute(item, "tags"), "medical") ||
            Attribute(item, "canbeusedinhealthinterface").Equals("true", StringComparison.OrdinalIgnoreCase) ||
            item.Elements().Any(e => Treatment(Key(e)));

        private static bool MedicalNode(XElement e, string key, bool medicine) =>
            Treatment(key) || (medicine && key is "requiredskill" or "requireditem" or "affliction") ||
            (key == "statuseffect" && (medicine || Has(Attribute(e, "statuseffecttags"), "medical") ||
                e.Elements().Any(n => Key(n) == "affliction" || Treatment(Key(n)))));

        /// <summary>Use explicit field boundaries so concatenation cannot silently merge neighbouring values.</summary>
        private static void Field(StringBuilder buffer, string value) => buffer.Append(value.Length).Append(':').Append(value);

        private static string Digest(StringBuilder buffer)
        {
            if (buffer.Length == 0) { return ""; }
            byte[] bytes = Encoding.UTF8.GetBytes(buffer.ToString());
            return Convert.ToHexString(SHA256.HashData(bytes)).Substring(0, 24);
        }

        private static void Properties(XElement e, StringBuilder target, bool definition = false, StringBuilder medical = null)
        {
            foreach (var a in e.Attributes().Where(a => !a.IsNamespaceDeclaration)
                .OrderBy(a => a.Name.LocalName, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Name.LocalName, StringComparer.Ordinal))
            {
                string key = a.Name.LocalName.ToLowerInvariant();
                if (definition && key is "identifier" or "tags") { continue; }
                // Input/output names identify the power and signal pins used by PowerWiring.
                if (key == "name" && Key(e) is not ("input" or "output")) { continue; }
                if (key is "description" or "textidentifier" or "msg" or "texture" or "sourcerect" or
                    "spritecolor" or "inventoryiconcolor" or "impactsoundtag" or "hideinmenus" or "subcategory" or
                    "minfacetint" or "maxfacetint" or "minbodytint" or "maxbodytint") { continue; }
                string value = a.Value.Trim();
                if (key is "tags" or "statuseffecttags" or "suitablefabricators" or "category") { value = Tokens(value); }
                else if (key is "identifier" or "variantof" or "tag" or "type" or "target") { value = value.ToLowerInvariant(); }
                else if (bool.TryParse(value, out bool flag)) { value = flag ? "true" : "false"; }
                var destination = medical != null && MedicalAttribute(key) ? medical : target;
                Field(destination, key);
                Field(destination, value);
            }
        }

        /// <summary>Keep child order, including repeated effects, without recursive descent through arbitrary mod XML.</summary>
        private static void Append(XElement root, StringBuilder target, StringBuilder medical = null, bool medicine = false)
        {
            var stack = new Stack<(XNode Node, StringBuilder To, bool Closing)>();
            stack.Push((root, target, false));
            while (stack.Count > 0)
            {
                var (node, to, closing) = stack.Pop();
                if (closing) { to.Append(')'); continue; }
                if (node is XText text)
                {
                    string content = text.Value.Trim();
                    if (content.Length > 0) { Field(to, content); }
                    continue;
                }
                if (node is not XElement e) { continue; }
                string key = Key(e);
                if (Presentation(key)) { continue; }
                if (medical != null && to != medical && MedicalNode(e, key, medicine))
                {
                    to = medical;
                    Field(to, Key(e.Parent ?? root));
                }
                to.Append('(');
                Field(to, key);
                Properties(e, to);
                stack.Push((node, to, true));
                if (e.FirstNode == null) { continue; }
                foreach (var child in e.Nodes().Reverse()) { stack.Push((child, to, false)); }
            }
        }

        private static XElement Describe(XElement item, string kind, string id)
        {
            var parts = new StringBuilder();
            var recipes = new StringBuilder();
            var storage = new StringBuilder();
            var medical = new StringBuilder();
            var components = new List<string>();
            if (kind == "affliction")
            {
                Field(medical, Key(item));
                Properties(item, medical, definition: true);
                foreach (var child in item.Elements()) { Append(child, medical); }
            }
            else
            {
                if (Key(item) != "item") { Field(parts, Key(item)); }
                bool medicine = Medicine(item);
                Properties(item, parts, definition: true, medical: medical);
                foreach (var child in item.Elements())
                {
                    string name = Key(child);
                    if (name is "fabricate" or "deconstruct" or "fabricationrecipe" or "deconstructionrecipe")
                    {
                        Append(child, recipes);
                    }
                    else if (name == "preferredcontainer") { Append(child, storage); }
                    else if (MedicalNode(child, name, medicine)) { Append(child, medical); }
                    else if (Component(name) || name is "statuseffect" or "body" or "staticbody" or "aitarget" or "trigger")
                    {
                        if (Component(name)) { components.Add(name); }
                        Append(child, parts, medical, medicine);
                    }
                }
            }
            return new XElement("Entry", new XAttribute("kind", kind), new XAttribute("id", id),
                new XAttribute("tags", Tokens(Attribute(item, "tags"))), new XAttribute("components", ListOf(components)),
                new XAttribute("parts", Digest(parts)), new XAttribute("recipes", Digest(recipes)),
                new XAttribute("medical", Digest(medical)), new XAttribute("storage", Digest(storage)));
        }
    }
}
