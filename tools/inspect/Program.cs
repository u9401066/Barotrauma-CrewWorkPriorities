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
                default:
                    Console.WriteLine("commands: compare, registry, patches, structure, bands");
                    return 2;
            }
        }
    }
}
