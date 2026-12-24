// 2.22.7 (K4, SPEC-2.22.7 §3.10, H1; C0 wrote the names): the three Home & Harbor names the home code used to hold as
// literals (Crew/HomeScope, through 2.22.6) live only here now; the home code asks HomeFacts. Names only: nothing of Home &
// Harbor's assembly is referenced or copied (REFERENCES R88: the type names read from HomeAndHarborServer.dll, the tag
// from Content/Characters/Scurrywag/Scurrywag.xml of the DLC 3714450).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K4): the names Home &amp; Harbor's adapter declares, and the self-check of what got declared.</summary>
    internal sealed partial class HomeAndHarbor
    {
        /// <summary>The base type of every Home &amp; Harbor resource generator (workstations, pens, planters).</summary>
        internal const string ResourceGenerator = "ResourceGeneratorBaseComponent";
        /// <summary>A pen's generator: the room it stands in is a pen.</summary>
        internal const string CreatureGenerator = "CreatureResourceGeneratorComponent";
        /// <summary>The tag the vent pests carry in their character file (InfestableVentComponent spawns them).</summary>
        private static readonly Identifier OutpostPest = "outpostpest".ToIdentifier();
        /// <summary>2.26.2: a workstation's attribute that keeps its dweller within this distance of it (the shop, HR and the manager have it).</summary>
        private const string DeskDistance = "DeskJobWanderDistance";
        /// <summary>2.26.2: the attribute that names the role of a workstation's dweller in the DLC's conversations, and the manager's (its own code asks for the same word).</summary>
        private const string SpeakerTag = "ConversationSpeakerTag", ManagerTag = "outpostmanager";
        /// <summary>The adapter's key (integration.xml), to find it among the loaded adapters.</summary>
        private const string AdapterKey = "homeandharbor";

        /// <summary>Declares the two machine types and the pest tag (the load line counts them: "母港事實 3").</summary>
        private static void DeclareHome(Facts facts)
        {
            facts.ResidentMachineType(ResourceGenerator);
            facts.PenType(CreatureGenerator);
            facts.PestTag(OutpostPest);
        }

        /// <summary>
        /// The same three names straight into <see cref="HomeFacts"/>, whenever the DLC is enabled, whatever
        /// &lt;Integrations homeandharbor&gt; says: through 2.22.6 the home code knew them unconditionally (literals), so a
        /// cwp_board legacy round (which turns the Integrations switches off) and the switch off keep the 2.22.6 answers.
        /// The switch only decides whether the load line reports them (Declare).
        /// </summary>
        private static void DeclareBase()
        {
            HomeFacts.ResidentMachineType(ResourceGenerator);
            HomeFacts.PenType(CreatureGenerator);
            HomeFacts.PestTag(OutpostPest);
            HomeFacts.DeskAttribute(DeskDistance);
            HomeFacts.ManagerDesk(SpeakerTag, ManagerTag);
            DeclareCatalog();
        }

        /// <summary>
        /// Self-check 物流 (e) (SPEC-2.22.7 §10.3; App/Outcomes prints it, only when it isn't null): with Home &amp; Harbor
        /// enabled, <see cref="HomeFacts"/> holds its two machine types (one resident machine, one pen) and one pest tag;
        /// without it, nothing at all. Null: as it should be.
        /// </summary>
        internal static string FactsProblem()
        {
            bool found = false;
            foreach (var integration in Integrations.All)
            {
                if (integration.Key != AdapterKey) { continue; }
                try { found = integration.Detect().Found; }
                catch (System.Exception e)
                {
                    ModLog.Error("整合 " + AdapterKey, e);
                    return null;
                }
                break;
            }
            int machines = HomeFacts.MachineTypeCount, pens = HomeFacts.PenTypeCount, pests = HomeFacts.PestTagCount;
            if (found ? machines == 1 && pens == 1 && pests == 1 : HomeFacts.Count == 0) { return null; }
            return found
                ? $"母港事實：Home & Harbor 已啟用，但宣告了居民機器 {machines}、畜欄 {pens}、害蟲標籤 {pests}（應該各 1）"
                : $"母港事實：沒有 Home & Harbor，卻宣告了居民機器 {machines}、畜欄 {pens}、害蟲標籤 {pests}（應該都是 0）";
        }
    }
}
