using Barotrauma;
using System;
using System.Linq;
using System.Reflection;

namespace CrewWorkPriorities
{
    // Ref R282: the public v1 reservation and external assignment queries.
    /// <summary>Read-only handoff through the public v1 API. Bind once per enabled package snapshot on the host.
    /// https://github.com/RarestImport/crew-initiative-bugs/blob/main/API.md
    /// </summary>
    internal sealed class ExpeditionAdapter : CodeAdapter
    {
        internal ExpeditionAdapter(ModRow row) : base(row) { }

        public override void Declare(Facts facts)
        {
            if (!Config.IsAuthority) { return; }
            var api = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("CrewInitiative.CrewInitiativeAPI", false))
                .FirstOrDefault(t => t != null);
            if (api != null) { Bind(api, facts); }
        }

        /// <summary>No dependency on a foreign assembly, event subscription or queries in the absence of a v1 provider.</summary>
        internal static void Bind(Type api, Facts facts)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
            var version = api.GetMethod("GetApiVersion", flags, null, Type.EmptyTypes, null);
            if (version?.Invoke(null, null) is not string raw || !Version.TryParse(raw, out var v) || v.Major != 1) { return; }
            var signature = new[] { typeof(Character) };
            var held = api.GetMethod("IsBotReserved", flags, null, signature, null);
            var ask = api.GetMethod("CanAssignExternalTask", flags, null, signature, null);
            if (held?.ReturnType != typeof(bool) || ask == null) { return; }
            Func<Character, bool> declines;
            if (ask.ReturnType == typeof(string))
            {
                var answer = ask.CreateDelegate<Func<Character, string>>();
                declines = bot => answer(bot) == "No";
            }
            else if (ask.ReturnType.IsEnum && Enum.IsDefined(ask.ReturnType, "No"))
            {
                var make = typeof(ExpeditionAdapter).GetMethod(nameof(Refusal), BindingFlags.NonPublic | BindingFlags.Static);
                declines = (Func<Character, bool>)make.MakeGenericMethod(ask.ReturnType).Invoke(null, new object[] { ask });
            }
            else { return; }
            facts.RegisterAssignments(held.CreateDelegate<Func<Character, bool>>(), declines);
        }

        /// <summary>Compare the provider's own enum value. No reflection, boxing or string conversion per candidate.</summary>
        private static Func<Character, bool> Refusal<T>(MethodInfo method) where T : struct, Enum
        {
            var answer = method.CreateDelegate<Func<Character, T>>();
            T no = Enum.Parse<T>("No");
            return bot => System.Collections.Generic.EqualityComparer<T>.Default.Equals(answer(bot), no);
        }
    }
}
