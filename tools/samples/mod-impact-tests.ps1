#requires -Version 7.2
# Pure XML fixtures in an isolated temporary directory. No game or Workshop install required.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'

# Both integration rules must stay inside their optional medical packs.
$mod = Join-Path $PSScriptRoot '../../CrewWorkPriorities'
$ek = [xml](Get-Content "$mod/Integrations/EKMods/medical.xml" -Raw -Encoding utf8)
$parasites = [xml](Get-Content "$mod/Integrations/Barotraumatic/medical.xml" -Raw -Encoding utf8)
if (-not $ek.SelectSingleNode("/Medical/Pack[@mod='ekmods']/Avoid[@item='ek_vladlaserrifleweapon' and @why]") -or
    $ek.SelectSingleNode("//Ban[@item='ek_vladlaserrifleweapon']")) { throw 'EK cautery is excluded from automatic medical use only' }
$rules = $parasites.SelectSingleNode("/Medical/Pack[@mod='barotraumatic']")
$slugs = $rules.SelectSingleNode("Chronic[@affliction='tryposlugs']")
$infestation = $rules.SelectSingleNode("Chronic[@affliction='tryposluginfestation']")
if (-not $slugs.note -or -not $infestation.note -or $slugs.note -eq $infestation.note -or $infestation.note.Contains('0.1')) {
    throw 'The infestation does not share the individual parasites decay rate'
}
$husks = [xml](Get-Content "$mod/Integrations/ImprovedHusks/medical.xml" -Raw -Encoding utf8)
$pack = $husks.SelectSingleNode("/Medical/Pack[@mod='improvedhusks']")
$toxin = $pack.SelectSingleNode("Chronic[@affliction='blacktoxin']")
if ($toxin.note -notmatch '100' -or $toxin.note -notmatch '共生' -or
    -not $pack.SelectSingleNode("Chronic[@affliction='huskheadhijacking1']") -or
    -not $pack.SelectSingleNode("Chronic[@affliction='huskmutation']")) { throw 'Keep toxin risks and separate husk warnings' }
$src = Join-Path $PSScriptRoot '../../CrewWorkPriorities/CSharp/Shared'
$parts = foreach ($name in 'Domain/Mods/ModFacts.cs', 'Domain/Mods/ModImpact.cs', 'Foundation/Safety/ModAudit.cs') {
    Get-Content -LiteralPath (Join-Path $src $name) -Raw -Encoding utf8
}
$imports = @($parts -split "\r?\n" | Where-Object { $_ -match '^using ' } | Sort-Object -Unique)
$code = ($parts | ForEach-Object { $_.Substring($_.IndexOf('namespace CrewWorkPriorities')) }) -join "`n"
$tests = @'
namespace CrewWorkPriorities
{
    using System;
    using System.Linq;
    using System.Xml.Linq;

    /// <summary>Change individual pieces of content and check which player-facing facts the reader reports.</summary>
    internal static class ModFactsTests
    {
        private static XElement One(string xml) => ModFacts.Read(XElement.Parse(xml, LoadOptions.PreserveWhitespace)).Single();

        private static void Check(bool value, string message)
        {
            if (!value) { throw new InvalidOperationException("ModFacts: " + message); }
        }

        private static string Changed(XElement before, XElement after) =>
            string.Join(",", before.Attributes().Where(a => a.Value != (string)after.Attribute(a.Name)).Select(a => a.Name.LocalName));

        internal static void Run()
        {
            var wire = One("<Items><Override><Override><Item identifier=' EKDockyard_CustomWire_Pipe1 ' tags='WIRE,smallitem,wire,ElectricalWire'>" +
                "<Price baseprice='13'/><Sprite texture='a.png'/><Holdable slots='Any'/><Wire width='0.5'/></Item></Override></Override></Items>");
            Check((string)wire.Attribute("id") == "ekdockyard_customwire_pipe1" && (string)wire.Attribute("kind") == "item", "identity");
            Check((string)wire.Attribute("tags") == "electricalwire,smallitem,wire" && (string)wire.Attribute("components") == "holdable,wire",
                "only components, stable tags");
            Check((string)wire.Attribute("medical") == "" && (string)wire.Attribute("recipes") == "", "no spurious treatment or recipe");
            var edited = One("<Item Tags='smallitem,wire,electricalwire' Identifier='ekdockyard_customwire_pipe1'>\n" +
                "<!-- display only --><Price baseprice='10'/><Holdable slots='Any' />  <Wire width='0.5'/>\n</Item>");
            Check(XNode.DeepEquals(wire, edited), "attribute order, case, whitespace, sprite and price");
            static string Impact(XElement left, XElement right) =>
                ModImpact.Compare(new XElement("Package", left), new XElement("Package", right)).Single();
            var powered = "<Item identifier='lamp'><ConnectionPanel><output name='power'/></ConnectionPanel></Item>";
            Check(Impact(One(powered), One(powered.Replace("name='power'", "name='signal_out'"))).Contains("PowerWiring"),
                "connection names affect wiring");
            var stock = "<Item identifier='tool' tags='wrenchitem'><PreferredContainer primary='locker' secondary='crate'/></Item>";
            var storage = Impact(One(stock), One(stock.Replace("locker", "toolbox")));
            Check(storage.Contains("Storage") && !storage.Contains("Loadout") && !storage.Contains("components"),
                "container preference changes sorting only");
            Check(Impact(One(stock), One("<Item identifier='tool' tags='wrenchitem'/>")).Contains("Storage"),
                "removing a container preference");
            const string specific = "<AntiRad identifier='antirad' category='Medical'><Deconstruct>" +
                "<Item identifier='stabilozine'/></Deconstruct><Fabricate><RequiredItem identifier='salt'/></Fabricate></AntiRad>";
            var supply = One("<Items><Override><Override>" + specific + "</Override></Override></Items>");
            Check((string)supply.Attribute("id") == "antirad" && (string)supply.Attribute("kind") == "item" &&
                (string)supply.Attribute("recipes") != "" && XNode.DeepEquals(supply, One(specific)) &&
                ModFacts.SupportedRoot(XElement.Parse(specific)), "concrete item in overrides or at root, exclude ingredients");
            Check(Changed(supply, One(specific.Replace("AntiRad", "ImmunityAid"))) == "parts", "item class changes");
            Check((string)One("<Override><Items><SpecialGear identifier='fieldkit'/></Items></Override>").Attribute("kind") == "item",
                "item collection supplies context even without an explicit category");
            var oldRecipe = "<Deconstruct time='5'><Item identifier='copper' outcondition='0.2'/></Deconstruct>";
            var newRecipe = "<Deconstruct time='1'/><Fabricate suitablefabricators='fabricator,electricianfabricator' displayname='recolor'>" +
                "<RequiredItem tag='electricalwire'/></Fabricate>";
            string Item(string recipe) => "<Item identifier='pipe' tags='wire'><Wire width='0.5'/>" + recipe + "</Item>";
            Check(Changed(One(Item(oldRecipe)), One(Item(newRecipe))) == "recipes", "EK wire recycling and recoloring");
            Check(Changed(One(Item(newRecipe)), One(Item(newRecipe.Replace("electricalwire", "other")))) == "recipes", "recolor input");
            Check(Changed(One(Item("")), One(Item("").Replace("0.5", "0.7"))) == "parts", "wire dimensions");
            Check(Changed(One(Item("")), One(Item("").Replace("tags='wire'", "tags='wire,tool'"))) == "tags", "new tag");
            var origin = "<Item identifier='pack' variantof='kit'><ItemContainer capacity='2'/><Wearable slots='Bag'/>" +
                "<MeleeWeapon/><ItemContainer capacity='4'/></Item>";
            var pack = One(origin);
            Check((string)pack.Attribute("components") == "itemcontainer,meleeweapon,wearable", "multiple containers");
            Check(Changed(pack, One(origin.Replace("kit", "other"))) == "parts", "base definition");
            Check(Changed(pack, One(origin.Replace("'2'", "'3'"))) == "parts", "capacity");
            Check(Changed(pack, One(origin.Replace("'2'", "'5'").Replace("'4'", "'2'").Replace("'5'", "'4'"))) == "parts", "slot order");
            var drug = "<Item identifier='med'><SuitableTreatment type='burn' suitability='5'/><Pickable>" +
                "<StatusEffect type='OnUse' target='Limb'><ReduceAffliction type='burn' amount='2'/></StatusEffect></Pickable></Item>";
            Check(Changed(One(drug), One(drug.Replace("amount='2'", "amount='3'"))) == "medical", "drug dose");
            Check(Changed(One(drug), One(drug.Replace("OnUse", "OnSuccess"))) == "medical", "drug timing");
            Check(Changed(One(drug), One(drug.Replace("suitability='5'", "suitability='1'"))) == "medical", "treatment score");
            var illness = "<Afflictions><Override><Affliction Identifier='Freeze' type='burn' maxstrength='100'>" +
                "<Effect minstrength='1' strengthchange='-0.01'/></Affliction></Override></Afflictions>";
            var cold = One(illness);
            Check((string)cold.Attribute("kind") == "affliction" && (string)cold.Attribute("id") == "freeze" &&
                (string)cold.Attribute("parts") == "" && Changed(cold, One(illness.Replace("-0.01", "-0.02"))) == "medical", "affliction");
            string pierced = "<InternalDamage identifier='pierced' type='damage'><Effect strengthchange='-10000'>" +
                "<StatusEffect><Affliction identifier='bleeding' strength='10'/></StatusEffect></Effect></InternalDamage>";
            var injury = One("<Afflictions><Override>" + pierced + "</Override></Afflictions>");
            Check(ModFacts.SupportedRoot(XElement.Parse(pierced)) && XNode.DeepEquals(injury, One(pierced)) &&
                (string)injury.Attribute("kind") == "affliction" && (string)injury.Attribute("id") == "pierced",
                "concrete condition inside override or at root, no nested injury");
            Check(Changed(injury, One(pierced.Replace("InternalDamage", "Bleeding"))) == "medical" &&
                Impact(injury, One(pierced.Replace("10000", "5000"))).Contains("MedicalKnowledge"), "condition type and effect");
            var custom = One("<Override><Afflictions><CustomInjury identifier='cut'/></Afflictions></Override>");
            Check((string)custom.Attribute("kind") == "affliction" && !ModFacts.SupportedRoot(XElement.Parse("<Unknown identifier='x'/>")),
                "extension inside conditions collection and unrelated root");
            var placed = "<ItemAssembly><Item ID='1' identifier='placed'/><Item identifier='definition'/></ItemAssembly>";
            Check((string)One(placed).Attribute("id") == "definition", "placed items are references");
            Check(!ModFacts.Read(XElement.Parse("<Items><Item/><Item identifier='  '/><Price><Item identifier='material'/></Price></Items>")).Any(),
                "invalid or nested item");
            var deep = new XElement("Item", new XAttribute("identifier", "deep"));
            for (int i = 0; i < 512; ++i) { deep = new XElement("Override", deep); }
            Check((string)ModFacts.Read(deep).Single().Attribute("id") == "deep", "nested overrides");
        }
    }
}
namespace CrewWorkPriorities
{
    /// <summary>Pure snapshot fixtures. Run beside ModImpact.cs without loading a game or a workshop package.</summary>
    internal static class ModImpactTests
    {
        internal static void Run()
        {
            static System.Xml.Linq.XElement Package(string rows) =>
                System.Xml.Linq.XElement.Parse("<Package>" + rows + "</Package>");

            static string[] Delta(string before, string after) =>
                System.Linq.Enumerable.ToArray(ModImpact.Compare(Package(before), Package(after)));

            static void Check(bool valid, string scenario)
            {
                if (!valid) { throw new System.InvalidOperationException("ModImpact " + scenario); }
            }

            const string wire = "<Entry kind='item' id='relay' tags='equipment,wire' components='connectionpanel,wire' parts='a'/>";
            const string caseItem = "<Entry kind='item' id='relay' tags='container' components='itemcontainer' parts='b'/>";
            const string burn = "<Entry kind='affliction' id='relay' medical='burn-a'/>";
            const string gun = "<Entry kind='item' id='gun' tags='weapon' components='rangedweapon' recipes='s'/>";
            const string food = "<Entry kind='item' id='ration' tags='food'/>";
            Check(Delta(wire + burn, burn + wire).Length == 0, "independent entries are order insensitive");
            Check(Delta(food, food.Replace("/>", " medical='' recipes='' parts=''/>")).Length == 0, "missing optional fields");
            Check(Delta("<Entry kind='other' id='relay'/><Folder>" + gun + "</Folder>", "").Length == 0, "package boundary");

            var add = Delta("", wire);
            Check(add.Length == 1 && add[0].Contains("新增/added") && add[0].Contains("+equipment,wire") &&
                add[0].Contains("PowerWiring") && !add[0].Contains("醫療"), "added device");
            var lost = Delta(gun, "");
            Check(lost.Length == 1 && lost[0].Contains("移除/removed") && lost[0].Contains("Armory") &&
                lost[0].Contains("Fabrication") && lost[0].Contains("-rangedweapon"), "removed weapon");
            var change = Delta(wire, caseItem);
            Check(change.Length == 1 && change[0].Contains("+container") && change[0].Contains("-equipment,wire") &&
                change[0].Contains("-connectionpanel,wire") && change[0].Contains("+itemcontainer") &&
                change[0].Contains("PowerWiring") && change[0].Contains("Storage") && change[0].Contains("屬性/parts"),
                "old and new roles");
            var properties = Delta(wire, wire.Replace("parts='a'", "parts='c'"));
            Check(properties.Length == 1 && properties[0].Contains("parts") && properties[0].Contains("PowerWiring") &&
                !properties[0].Contains("components"), "property change without component replacement");
            var recipe = Delta(gun, gun.Replace("recipes='s'", "recipes='q'"));
            Check(recipe.Length == 1 && recipe[0].Contains("配方/recipes") && recipe[0].Contains("Fabrication") &&
                !recipe[0].Contains("Armory"), "recipe-only change");
            var medicine = Delta(gun, gun.Replace("/>", " medical='heal'/>"));
            Check(medicine.Length == 1 && medicine[0].Contains("醫療效果/medical") &&
                medicine[0].Contains("MedicalKnowledge") && !medicine[0].Contains("Fabrication"), "new medical effect");
            var both = Delta(wire + burn, caseItem + burn.Replace("burn-a", "burn-b"));
            Check(both.Length == 2 && both[0].Contains("affliction") && both[0].Contains("MedicalKnowledge") &&
                !both[0].Contains("PowerWiring") && both[1] == change[0], "item and condition share an id");
            Check(Delta(wire + wire, wire + wire).Length == 0, "identical duplicate overrides");
            var count = Delta(wire + wire, wire);
            Check(count.Length == 1 && count[0].Contains("2→1") && !count[0].Contains("removed"), "override count");
            var overrides = Delta(wire + caseItem, caseItem + wire);
            Check(overrides.Length == 1 && overrides[0].Contains("覆寫/override"), "override order changes");
            var late = Delta(wire + wire, wire + caseItem);
            Check(late.Length == 1 && late[0].Contains("Storage") && late[0].Contains("PowerWiring"), "changed override");
            var logistics = Delta("", "<Entry kind='item' id='box' tags='turretammo'/><Entry kind='item' id='helmet' components='wearable'/>");
            Check(logistics.Length == 2 && logistics[0].Contains("TurretAmmo") && logistics[0].Contains("Teamwork") &&
                logistics[1].Contains("GearCompare") && !logistics[1].Contains("PowerWiring"), "limited feature hints");
            var longTags = Delta("", "<Entry kind='item' id='wiregun' tags='a,b,c,d,e,f,g,h,z'/>");
            Check(longTags[0].Contains("+a,b,c…(9)") && !longTags[0].Contains("PowerWiring"), "bounded tags, no id guess");
            var supplies = Delta("", "<Entry kind='item' id='a' tags='handheldammo'/><Entry kind='item' id='b' tags='weldingtoolfuel'/>");
            Check(supplies[0].Contains("Loadout") && !supplies[0].Contains("TurretAmmo") && supplies[1].Contains("Teamwork"),
                "personal ammunition and welding supply use distinct features");
        }
    }
}
namespace CrewWorkPriorities
{
    public static class ModAuditTests
    {
        public static void Run(string folder)
        {
            ModFactsTests.Run();
            ModImpactTests.Run();
            string target = Path.Combine(folder, "current.txt");
            string recent = Path.Combine(folder, "latest.txt");
            string file = Path.Combine(folder, "fixture.xml");
            var input = new ModAudit.Source { Key = "local-fixture", Name = "Fixture", Version = "1", Hash = "a" };
            string Audit(string hash)
            {
                input.Files.Clear();
                input.Files.Add((file, hash));
                return ModAudit.Run(new[] { input }, folder, target, recent, File.WriteAllText);
            }
            void Check(bool ok, string why)
            {
                if (!ok) { throw new Exception(why); }
            }
            string wire = "<Items><Item identifier='testwire' tags='wire'><Wire width='1'/></Item></Items>";
            File.WriteAllText(file, wire);
            Check(Audit("1").Contains("baseline 1") && !File.Exists(recent), "first snapshot");
            input.Incomplete = true;
            Check(Audit("2").Contains("incomplete 1"), "unresolved file paths");
            input.Incomplete = false;
            File.WriteAllText(file, "<Items>");
            Check(Audit("1").Contains("unchanged 1"), "unchanged file should not be parsed");
            Check(Audit("2").Contains("incomplete 1"), "broken update must be isolated");
            File.WriteAllText(file, "<!DOCTYPE Items [<!ENTITY local 'text'>]>" + wire);
            Check(Audit("3").Contains("incomplete 1"), "reject DTD");
            File.WriteAllText(file, wire.Replace("width='1'", "width='2'"));
            string updated = Audit("4");
            Check(updated.Contains("changed 1") && updated.Contains("PowerWiring"), "same-version changes use last good snapshot");
            string kept = File.ReadAllText(recent);
            Check(Audit("4").Contains("unchanged 1") && File.ReadAllText(recent) == kept, "last change retained");
            File.WriteAllText(file, "<Items><Item identifier='kit'><ExtraModContainer size='2'/></Item></Items>");
            Check(Audit("5").Contains("changed 2"), "one deleted, one added");
            File.WriteAllText(file, "<Items><Item identifier='kit'><ExtraModContainer size='3'/></Item></Items>");
            Check(Audit("6").Contains("changed 1"), "external component");
            string cache = Directory.GetFiles(folder, "*.xml").Single(p => p != file);
            string saved = File.ReadAllText(cache);
            string latest = File.ReadAllText(recent);
            File.WriteAllText(cache, saved.Substring(0, saved.IndexOf("</Package>", StringComparison.Ordinal)));
            string recovered = Audit("6");
            Check(recovered.Contains("Damaged baseline rebuilt") && recovered.Contains("baseline 1") &&
                recovered.Contains("changed 0") && File.ReadAllText(cache) == saved && File.ReadAllText(recent) == latest,
                "truncated cache with a matching header is rebuilt without false removals");
            Check(Audit("6").Contains("unchanged 1"), "recovery restores the header fast path");
            File.WriteAllText(cache, "<Package");
            File.WriteAllText(file, "<Items>");
            Check(Audit("7").Contains("incomplete 1") && File.ReadAllText(cache) == "<Package",
                "never replace history while the current file is unreadable");
            File.WriteAllText(file, "<Items><Item identifier='kit'><ExtraModContainer size='3'/></Item></Items>");
            Check(Audit("7").Contains("Damaged baseline rebuilt") && Audit("7").Contains("unchanged 1"),
                "cache parse failure does not block the next comparison");
            File.WriteAllText(cache, File.ReadAllText(cache).Replace("count=\"1\"", "count=\"2\""));
            Check(Audit("8").Contains("Damaged baseline rebuilt") && Audit("8").Contains("unchanged 1"),
                "a bad row count on a changed package can recover");
            input.Files.Clear();
            Check(ModAudit.Run(new[] { input }, folder, target, recent, File.WriteAllText).Contains("changed 1"),
                "remove last item file");
        }
    }
}
'@
Add-Type -TypeDefinition (($imports -join "`n") + "`n" + $code + "`n" + $tests) -Language CSharp
$work = Join-Path ([IO.Path]::GetTempPath()) ('cwp-impact-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $work
try {
    [CrewWorkPriorities.ModAuditTests]::Run($work)
    Write-Output 'PASS ModFacts, ModImpact and ModAudit'
} finally {
    foreach ($file in Get-ChildItem -LiteralPath $work -File) {
        Remove-Item -LiteralPath $file.FullName
    }
    Remove-Item -LiteralPath $work
}
