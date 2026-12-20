// 2.22.8 C0 (SPEC-2.22.8 §3.10 C2, §4.4): the single-writer rule. Called by Analyzers.Check. 2.22.10 (K1, SPEC-2.22.10 §3.2
// V5): extended to the helm (Steering's autopilot and target writes only in Navigation/Helm/) and the pumps (no CWP writer).
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CwpInspect
{
    /// <summary>
    /// CWP120 (2.22.8): the write points of the devices a ship domain declares itself the only writer of are only in that
    /// writer's files. A write point is a call of <c>.TrySetState(</c>, an assignment to <c>.AutoTemp</c>,
    /// <c>.TargetFissionRate</c>, <c>.FissionRate</c>, <c>.TargetTurbineOutput</c>, <c>.PowerOn</c>, <c>.RechargeSpeed</c> or
    /// <c>.IsOn</c> (a relay's state: no CWP file may write it, 電力 (d)),
    /// or the <c>WasPlayerSetter.Invoke</c> of the reactor's player flag (syntax only, like CWP100: comments and strings
    /// are not code). Allowed: the table's files of the flag's writer, and Dev/. The rule also checks that each flag of the
    /// table is in the matching domain's <c>Writes</c> (the overrides in App/Domains), so the declaration and the code agree.
    /// 2.22.10 (V5): the helm's write points are assignments to Steering's <c>AutoPilot</c>, <c>MaintainPos</c>,
    /// <c>PosToMaintain</c>, <c>LevelStartSelected</c>, <c>LevelEndSelected</c>, <c>TargetVelocity</c>, <c>SteeringInput</c>,
    /// <c>DockingModeEnabled</c> and calls of its <c>SetDestinationLevelStart</c>/<c>LevelEnd</c>/<c>Tactical</c> and
    /// <c>SetMaintainPosition</c> (Barotrauma v1.15.40.0 Items/Components/Machines/Steering.cs, Ref R139); the pumps' are assignments
    /// to <c>FlowPercentage</c> and to a <c>Pump</c>'s <c>IsActive</c> (Pump.cs :47, :85: IsOn is IsActive; Ref R140).
    /// </summary>
    internal static class Cwp120
    {
        /// <summary>The rule runs.</summary>
        public const bool On = true;

        /// <summary>A writer's flag (ShipWrites), the domain class that declares it, and the files that may write (path prefixes or exact paths).</summary>
        private static readonly (string Flag, string Domain, string[] Files)[] Table =
        {
            ("Doors", "DamageDomain", new[] { "Navigation/Doorways/DoorGate" }),
            ("Reactor", "PowerDomain", new[] { "DamageControl/Reactor/ReactorOwner", "DamageControl/Reactor/ReactorFuel.Job.cs",
                "DamageControl/Assessment/DamageControl.Reactor.cs" }),
            // Batteries: vanilla writes the recharge speed through its operate objective (PowerContainer.CrewAIOperate); CWP none.
            ("Batteries", "PowerDomain", Array.Empty<string>()),
            // Relays (2.22.8 review, SPEC §10.3 電力 (d)): PowerFeed only asks about an open relay; CWP never writes one.
            // No domain declares it (nobody may write), so the Writes check skips it.
            ("Relays", null, Array.Empty<string>()),
            // 2.22.10 (K1, SPEC-2.22.10 §3.2 V5): the helm's one writer is the helm watch (hold, ascend, steer).
            ("Helm", "NavigationDomain", new[] { "Navigation/Helm/" }),
            // 2.22.10 (V5): pumps have no CWP writer today (vanilla's AIObjectivePumpWater sets them); nobody may write one.
            // No domain declares it, so the Writes check skips it (ARCHITECTURE lists it as vanilla's).
            ("Pumps", null, Array.Empty<string>()),
        };

        /// <summary>The assigned members that are write points, and their writer's flag.</summary>
        private static readonly Dictionary<string, string> Members = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["AutoTemp"] = "Reactor", ["TargetFissionRate"] = "Reactor", ["FissionRate"] = "Reactor", ["TargetTurbineOutput"] = "Reactor",
            ["PowerOn"] = "Reactor", ["RechargeSpeed"] = "Batteries", ["IsOn"] = "Relays",
            ["AutoPilot"] = "Helm", ["MaintainPos"] = "Helm", ["PosToMaintain"] = "Helm", ["LevelStartSelected"] = "Helm",
            ["LevelEndSelected"] = "Helm", ["TargetVelocity"] = "Helm", ["SteeringInput"] = "Helm", ["DockingModeEnabled"] = "Helm",
            ["FlowPercentage"] = "Pumps",
        };

        /// <summary>2.22.10: the called methods that are write points (Steering's destination and hold calls), and their flag.</summary>
        private static readonly Dictionary<string, string> Calls = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["SetDestinationLevelStart"] = "Helm", ["SetDestinationLevelEnd"] = "Helm", ["SetDestinationTactical"] = "Helm",
            ["SetMaintainPosition"] = "Helm",
        };

        /// <summary>Adds one problem per write point outside its writer's files and per flag missing from a domain's Writes; returns the write points looked at.</summary>
        public static int Check(Compilation compilation, IEnumerable<SyntaxTree> trees, string root, List<string> problems)
        {
            int looked = 0;
            var declared = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var tree in trees)
            {
                string path = Path.GetRelativePath(root, tree.FilePath).Replace('\\', '/');
                var node = tree.GetRoot();
                string At(SyntaxNode n) => $"{path}:{tree.GetLineSpan(n.Span).StartLinePosition.Line + 1}";
                foreach (var prop in node.DescendantNodes().OfType<PropertyDeclarationSyntax>())
                {
                    if (prop.Identifier.Text != "Writes" || prop.Parent is not ClassDeclarationSyntax cls) { continue; }
                    declared[cls.Identifier.Text] = (prop.ExpressionBody?.Expression ?? prop.Initializer?.Value)?.ToString() ?? "";
                }
                bool dev = path.StartsWith("Dev/", StringComparison.Ordinal);
                foreach (var call in node.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (call.Expression is not MemberAccessExpressionSyntax m) { continue; }
                    string name = m.Name.Identifier.Text;
                    string flag = name == "TrySetState" ? "Doors" : name == "Invoke" && m.Expression.ToString() == "WasPlayerSetter" ? "Reactor"
                        : Calls.TryGetValue(name, out var called) ? called : null;
                    if (flag == null) { continue; }
                    looked++;
                    if (!dev && !Allowed(flag, path)) { problems.Add($"CWP120 {At(call)}: {m} writes a {flag} device outside its single writer ({Files(flag)}): go through the writer"); }
                }
                SemanticModel model = null;
                foreach (var assign in node.DescendantNodes().OfType<AssignmentExpressionSyntax>())
                {
                    if (assign.Left is not MemberAccessExpressionSyntax m) { continue; }
                    // 2.22.10: IsActive is every component's; only a Pump's is a pump write (the receiver's type, semantically).
                    if (!Members.TryGetValue(m.Name.Identifier.Text, out var flag))
                    {
                        if (m.Name.Identifier.Text != "IsActive") { continue; }
                        model ??= compilation.GetSemanticModel(tree);
                        if (model.GetTypeInfo(m.Expression).Type?.Name != "Pump") { continue; }
                        flag = "Pumps";
                    }
                    looked++;
                    if (!dev && !Allowed(flag, path)) { problems.Add($"CWP120 {At(assign)}: {m} = … writes a {flag} device outside its single writer ({Files(flag)}): go through the writer"); }
                }
            }
            foreach (var (flag, domain, _) in Table)
            {
                if (domain == null) { continue; }
                if (!declared.TryGetValue(domain, out var writes)) { problems.Add($"CWP120: {domain} has no Writes override (it should declare ShipWrites.{flag})"); }
                else if (!writes.Contains("ShipWrites." + flag, StringComparison.Ordinal)) { problems.Add($"CWP120: {domain}.Writes is \"{writes}\" without ShipWrites.{flag} (the single-writer table names it)"); }
            }
            return looked;
        }

        /// <summary>The file may write a device of <paramref name="flag"/>.</summary>
        private static bool Allowed(string flag, string path)
        {
            foreach (var (f, _, files) in Table)
            {
                if (f != flag) { continue; }
                foreach (var allowed in files)
                {
                    if (path.StartsWith(allowed, StringComparison.Ordinal)) { return true; }
                }
            }
            return false;
        }

        /// <summary>The writer's files in words.</summary>
        private static string Files(string flag)
        {
            foreach (var (f, _, files) in Table)
            {
                if (f == flag) { return files.Length == 0 ? "none: vanilla writes it" : string.Join(", ", files); }
            }
            return "none";
        }
    }
}
