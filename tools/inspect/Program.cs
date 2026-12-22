using System;
using System.Text;

namespace CwpInspect
{
    /// <summary>Checks of the mod's source and builds that need a compiler (run through tools\inspect.ps1).</summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            switch (args.Length > 0 ? args[0] : "")
            {
                case "compare": return Compare.Run(args[1..]);
                case "registry": return Registry.Print(args[1..]);
                case "patches": return Registry.Patches(args[1..]);
                case "structure": return Structure.Run(args[1..]);
                case "bands": return Bands.Run(args[1..]);
                // 2.22.3 (C0; body K4): the static list of every setting key (Fixes, root attributes, SectionReader reads).
                case "settings": return Settings.Run(args[1..]);
                // 2.22.10 (C0, SPEC-2.22.10 §4.4; K1 owns it after): unreferenced members in both builds, a report only.
                case "deadcode": return DeadCode.Run(args[1..]);
                // 2.24.0 (L1): every Traditional Chinese text that reaches a player, for tools/texts.py.
                case "texts": return Texts.Run(args[1..]);
                default:
                    Console.WriteLine("commands: compare, registry, patches, structure, bands, settings, deadcode, texts");
                    return 2;
            }
        }
    }
}
