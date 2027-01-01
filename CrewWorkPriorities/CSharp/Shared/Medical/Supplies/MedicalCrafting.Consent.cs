using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>One approval binds a particular object, machine, ingredient and final medicine. Never authorizes a substitute.</summary>
    internal static partial class MedicalCrafting
    {
        private sealed class SalvagePermit
        {
            public Item Source;
            public Deconstructor Machine;
            public Identifier Remedy, Product;
            public int Version, Keep, Yield, Need;
            public bool ForPatient;
            public double Until;

            public bool Current(Character medic, double now)
            {
                if (Version != Config.Version || now >= Until || !Config.Enabled || !Config.IsAuthority ||
                    !MedicalKnowledge.Settings.Salvage || !MedicalKnowledge.Settings.Craft || !MayCraft() ||
                    !Config.IsManagedBot(medic) || medic.IsIncapacitated || Source.Removed || Machine.Item.Removed ||
                    (ForPatient && !MedBrief.MissingNow.Contains(Remedy))) { return false; }
                if (!Fabrication.Usable(Source, medic, salvage: ItemBans.Banned(Source.Prefab)) ||
                    WhyKept(Source, medic, now, MissionGoods()) != null || SupplySource.Claimed(Source, out _)) { return false; }
                var reserved = new HashSet<Item>();
                StockTargets.AddOrderClaims(reserved);
                if (reserved.Contains(Source)) { return false; }
                var id = Source.Prefab.Identifier;
                int count = MedStock.Of(id).Count(i => !i.Removed && i.Prefab.Identifier == id && MedicalKnowledge.Ours(i));
                int yield = Yields(Source, new List<Deconstructor> { Machine }).GetValueOrDefault(Product);
                int have = MedStock.Of(Remedy).Count(i => !i.Removed && i.Prefab.Identifier == Remedy && MedicalKnowledge.InStock(i));
                return CanSpendSource(count, Keep, yield, Yield, have, Need);
            }
        }

        /// <summary>Consent never relaxes stock protection or permits a different yield.</summary>
        internal static bool CanSpendSource(int count, int keep, int yield, int expected, int have, int need) =>
            count > keep && expected > 0 && yield == expected && have < need;

        /// <summary>Replanning must find the exact approved step again. Busy, absent and missed are never approval.</summary>
        private static SalvagePermit RequestSalvage(Target t, CraftPlanner.Step step, Character medic, Item source, Deconstructor machine, double now)
        {
            var state = Mine;
            if (state.salvagePermit is SalvagePermit held)
            {
                if (held.Until <= now || held.Version != Config.Version || held.Source.Removed || held.Machine.Item.Removed)
                {
                    state.salvagePermit = null;
                }
                else if (held.Remedy == t.Item && held.Product == step.Makes && held.ForPatient == t.Patient &&
                    held.Source == source && held.Machine == machine && held.Current(medic, now)) { return held; }
                else { return null; }
            }
            if (CrewDecisions.Busy || now < state.salvageRetry.GetValueOrDefault(t.Item)) { return null; }
            var player = CargoSpace.PickPlayer(aboard: true, canAnswer: CrewDecisions.CanShow);
            if (player == null) { return null; }
            var consent = new SalvagePermit
            {
                Source = source, Machine = machine, Remedy = t.Item, Product = step.Makes, ForPatient = t.Patient,
                Keep = step.Source.Keep, Need = t.Need, Version = Config.Version, Until = now + 80,
                Yield = Yields(source, new List<Deconstructor> { machine }).GetValueOrDefault(step.Makes)
            };
            if (!consent.Current(medic, now)) { return null; }
            string Label(Identifier id, string lang) => GameNames.In(Name(id), lang) ?? Name(id);
            string Text(string lang) => Lines.GetIn(lang, "care.salvage.ask", "製作[medicine]還缺材料。要拆掉一件[source]，取得[part] ×[n] 嗎？這件物品會消失。",
                ("medicine", Label(consent.Remedy, lang)), ("source", Label(source.Prefab.Identifier, lang)),
                ("part", Label(consent.Product, lang)), ("n", consent.Yield.ToString()));
            bool Valid() => Mine == state && !source.Removed && !machine.Item.Removed && Config.Version == consent.Version &&
                CargoSpace.PickPlayer(aboard: true, canAnswer: CrewDecisions.CanShow) == player;
            void Decide(byte choice)
            {
                if (Mine != state) { return; }
                double at = GameClock.Now;
                if (choice == 1 && Valid() && consent.Current(medic, at))
                {
                    consent.Until = at + 120.0;
                    state.salvagePermit = consent;
                    skip.Remove(t.Item);
                    idleUntil = at;
                    Journal.Note("醫療", $"核准拆解 {source.Name} #{source.ID} 一件，供 {t.Name} 製作用");
                    return;
                }
                state.salvageRetry[t.Item] = choice == 2 ? double.PositiveInfinity : at + 180.0;
            }
            CrewDecisions.Ask("medical.salvage", medic, Text, Valid, Decide, recipient: player,
                interrupted: () => state.salvageRetry[t.Item] = GameClock.Now + 15.0);
            return null;
        }
    }
}
