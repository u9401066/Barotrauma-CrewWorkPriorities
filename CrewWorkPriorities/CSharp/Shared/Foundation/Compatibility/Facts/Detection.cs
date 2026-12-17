// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §24.2). Owner after fan-out: K1. Drift-prone vanilla calls (ContentPackage) are
// made here, in Foundation/Compatibility, and nowhere else.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Whether one other mod is enabled, and as what (2.22.2 §24.2).</summary>
    internal readonly struct Detection
    {
        /// <summary>It is enabled.</summary>
        public readonly bool Found;
        /// <summary>The package's name as enabled ("HaloWeapons").</summary>
        public readonly string Name;
        /// <summary>Its version (ContentPackage.ModVersion; "" when not found).</summary>
        public readonly string Version;
        /// <summary>Its Steam workshop id or DLC app id ("" when none).</summary>
        public readonly string Id;

        /// <summary>A detection.</summary>
        public Detection(bool found, string name, string version, string id)
        {
            Found = found;
            Name = name ?? "";
            Version = version ?? "";
            Id = id ?? "";
        }

        /// <summary>
        /// Finds the first enabled package whose name is in <paramref name="names"/>, whose workshop id is in
        /// <paramref name="workshopIds"/>, or whose filelist says steamappid <paramref name="dlcAppId"/> (empty: none).
        /// </summary>
        public static Detection Of(string[] names, string[] workshopIds, string dlcAppId)
        {
            try
            {
                foreach (var p in ContentPackageManager.EnabledPackages.All)
                {
                    string id = p.UgcId.TryUnwrap(out var ugc) ? ugc.ToString() : "";
                    bool byName = names != null && names.Contains(p.Name, StringComparer.OrdinalIgnoreCase);
                    bool byId = id.Length > 0 && workshopIds != null && workshopIds.Contains(id);
                    bool byDlc = !string.IsNullOrEmpty(dlcAppId) && DlcAppId(p) == dlcAppId;
                    if (byName || byId || byDlc) { return new Detection(true, p.Name, p.ModVersion, byDlc ? dlcAppId : id); }
                }
            }
            catch (Exception e) { ModLog.Error("整合偵測", e); }
            return new Detection(false, names?.FirstOrDefault(), "", "");
        }

        /// <summary>The item prefabs an enabled package (by its name as detected) defines.</summary>
        public static IEnumerable<ItemPrefab> ItemsOf(string packageName)
        {
            if (string.IsNullOrEmpty(packageName)) { yield break; }
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                if (prefab.ContentPackage?.Name == packageName) { yield return prefab; }
            }
        }

        /// <summary>The steamappid attribute of a package's filelist (a DLC; "" when none or unreadable).</summary>
        private static string DlcAppId(ContentPackage p)
        {
            try { return string.IsNullOrEmpty(p.Path) ? "" : (string)XDocument.Load(p.Path).Root?.Attribute("steamappid") ?? ""; }
            catch (Exception) { return ""; }
        }
    }
}
