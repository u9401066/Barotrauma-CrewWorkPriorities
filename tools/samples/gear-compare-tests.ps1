#requires -Version 7.2
# Run with pwsh -NoProfile -File tools/samples/gear-compare-tests.ps1
# Compiles only the actual client row formatter and these cases, in memory.
[CmdletBinding()]
param(
    [string] $Source = (Join-Path $PSScriptRoot '../../CrewWorkPriorities/CSharp/Shared/App/Settings/GearCompare.Rows.cs')
)

$ErrorActionPreference = 'Stop'
$rows = Get-Content -LiteralPath $Source -Raw -Encoding utf8
$tests = @'
namespace CrewWorkPriorities
{
    using static GearCompare;

    public static class GearCompareRowTests
    {
        private static void Expect(string name, List<Stat> offer, List<Stat> worn, bool sameRegion,
            params (string key, string candidate, string equipped, string change, int benefit)[] expected)
        {
            var actual = Pair(offer, worn, sameRegion);
            if (actual.Count != expected.Length)
            {
                throw new InvalidOperationException($"{name} expected {expected.Length} rows, got {actual.Count}");
            }
            for (int i = 0; i < expected.Length; i++)
            {
                var r = actual[i];
                var cells = (r.Key, r.New, r.Worn, r.Delta, r.Benefit);
                if (cells != expected[i])
                {
                    throw new InvalidOperationException($"{name} row {i} expected {expected[i]}, got {cells}");
                }
            }
        }

        public static void Run()
        {
            var saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                Expect("benefit direction",
                    new() { new("range", 3), new("reload", 2, "s", -1), new("weight", 4, "kg", -1), new("trade", 5, "", 0) },
                    new() { new("range", 4), new("reload", 3, "s", -1), new("weight", 2, "kg", -1), new("trade", 2, "", 0) },
                    true, ("range", "3", "4", "-1", -1), ("reload", "2s", "3s", "-1", 1),
                    ("weight", "4kg", "2kg", "+2", -1), ("trade", "5", "2", "+3", 0));
                Expect("contradictory benefits and rounded tie",
                    new() { new("draw", 3), new("speed", 5.004f) }, new() { new("draw", 2, "", -1), new("speed", 5) },
                    true, ("draw", "3", "2", "+1", 0), ("speed", "5", "5", "=", 0));
                Expect("same armour region, percentage points",
                    new() { new("bite", 65.5f, "%") }, new() { new("bite", 50, "%") }, true,
                    ("bite", "65.5%", "50%", "+15.5", 1));
                foreach (string key in new[] { "bite", "blunt", "laceration", "gunshot", "burn", "bleeding", "explosion" })
                {
                    Expect("different armour regions",
                        new() { new(key, 70, "%"), new("speed", 2) }, new() { new(key, 50, "%"), new("speed", 1) }, false,
                        (key, "70%", "50%", "—", 0), ("speed", "2", "1", "+1", 1));
                }
                Expect("missing is distinct from zero",
                    new() { new("a", 0), new("", 8) }, new() { default, new("b", 0, "%") }, true,
                    ("a", "0", "—", "—", 0), ("b", "—", "0%", "—", 0));
                Expect("unlike units", new() { new("mass", 2, "kg") }, new() { new("mass", 1000, "g") },
                    true, ("mass", "2kg", "1000g", "—", 0));
                Expect("no protection on either side", new() { new("bite", 0, "%") }, new() { new("bite", 0, "%") }, true);
                if (BelowRequest(300, 400, 10, 720) != 310 || BelowRequest(301, 400, 10, 720) != -1)
                {
                    throw new System.Exception("comparison must leave room for decision buttons");
                }
                Expect("occupation and movement", new() { new("helm", 10), new("medical", 0), new("swim", 10, "%") },
                    new() { new("helm", 0), new("medical", 0), new("swim", 0, "%") }, false,
                    ("helm", "10", "0", "+10", 1), ("swim", "10%", "0%", "+10", 1));
                Expect("absent and unprotected differ", new() { new("bite", 0, "%") }, new() { new("bite", 20, "%") },
                    true, ("bite", "0%", "20%", "-20", -1));
                Expect("non-finite input and duplicate fallback",
                    new() { new("a", float.NaN), new("b", 8), new("c", float.PositiveInfinity), new("c", 7), new("c", 5) },
                    new() { new("a", 4), new("b", float.NegativeInfinity), new("c", 3) }, true,
                    ("a", "—", "4", "—", 0), ("b", "8", "—", "—", 0), ("c", "7", "3", "+4", 1));
                Expect("no finite data", new() { new("x", float.NaN) }, new() { new("x", float.PositiveInfinity) }, true);
                var overflow = Pair(new() { new("x", float.MaxValue) }, new() { new("x", float.MinValue) }, true);
                if (overflow.Count != 1 || overflow[0].Delta != "—" || overflow[0].Benefit != 0)
                {
                    throw new InvalidOperationException("An overflowing difference must not imply a benefit.");
                }
            }
            finally { CultureInfo.CurrentCulture = saved; }
        }
    }
}
'@

Add-Type -TypeDefinition ("#define CLIENT`n" + $rows + "`n" + $tests) -Language CSharp
[CrewWorkPriorities.GearCompareRowTests]::Run()
Write-Output 'PASS GearCompare.Pair'
