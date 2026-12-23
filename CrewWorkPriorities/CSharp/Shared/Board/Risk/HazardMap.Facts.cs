// 2.22.2 (K2, SPEC-2.22.2-ADDENDUM §4.4). The facts the risk terms read, once per frame: each room's flames, water, air,
// crushing pressure and known hostiles; each bot's protection, breath, vitality and arms; the crew's sole skill holders; the
// absence term O and the stock term C. Ref R16 (API use; Barotrauma/BarotraumaShared/SharedSource @ v1.15.40.0):
// Map/Hull.cs:277 LethalPressure, :378 WaterPercentage, :380 OxygenPercentage, :466 FireSources; Map/FireSource.cs:364
// DamageCharacters; Characters/Health/CharacterHealth.cs:197 OxygenAmount, :479 GetResistance; Characters/Character.cs:6362
// IsProtectedFromPressure, :2884 HasEquippedItem; Characters/AI/HumanAIController.cs:2020 HasDivingGear; Items/Components/
// Wearable.cs:390 DamageModifiers; Characters/Health/DamageModifier.cs:135/148 MatchesAfflictionType/MatchesAffliction.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The per-frame facts behind the risk terms.</summary>
    internal static partial class HazardMap
    {
        /// <summary>One room's hazards now.</summary>
        internal readonly struct HullFacts
        {
            /// <summary>The width of its flames (pixels; vanilla's FireSource.Size.X summed).</summary>
            public readonly float Fire;
            /// <summary>Water percent.</summary>
            public readonly float Water;
            /// <summary>Oxygen percent.</summary>
            public readonly float Oxygen;
            /// <summary>Lethal pressure in it (Hull.LethalPressure above 0).</summary>
            public readonly bool Lethal;
            /// <summary>Known hostiles in it (WorldState.Intruders; on an enemy vessel its able hostiles).</summary>
            public readonly int Hostiles;

            /// <summary>Facts.</summary>
            public HullFacts(float fire, float water, float oxygen, bool lethal, int hostiles)
            {
                Fire = fire;
                Water = water;
                Oxygen = oxygen;
                Lethal = lethal;
                Hostiles = hostiles;
            }
        }

        /// <summary>One bot's protection now.</summary>
        internal readonly struct BotFacts
        {
            /// <summary>Protected from the pressure at its depth (a suit).</summary>
            public readonly bool Protected;
            /// <summary>Breathing gear with air (suit or mask with a tank).</summary>
            public readonly bool Gear;
            /// <summary>Seconds of breath without gear (BreathSeconds × its oxygen).</summary>
            public readonly float Breath;
            /// <summary>0..1: how much of a burn its worn gear and its resistances keep off.</summary>
            public readonly float BurnProtection;
            /// <summary>Its full vitality.</summary>
            public readonly float MaxVitality;
            /// <summary>1 / max(vitality share, VitalityFloor).</summary>
            public readonly float Frailty;
            /// <summary>Carries a weapon.</summary>
            public readonly bool Armed;
            /// <summary>Wears armour.</summary>
            public readonly bool Armour;

            /// <summary>Facts.</summary>
            public BotFacts(bool isProtected, bool gear, float breath, float burnProtection, float maxVitality, float frailty, bool armed, bool armour)
            {
                Protected = isProtected;
                Gear = gear;
                Breath = breath;
                BurnProtection = burnProtection;
                MaxVitality = maxVitality;
                Frailty = frailty;
                Armed = armed;
                Armour = armour;
            }
        }

        /// <summary>The frame the caches below belong to.</summary>
        private static ref double factsAt => ref Mine.factsAt;
        /// <summary>Rooms read this frame.</summary>
        private static Dictionary<int, HullFacts> hulls => Mine.hulls;
        /// <summary>Bots read this frame.</summary>
        private static Dictionary<int, BotFacts> bots => Mine.bots;
        /// <summary>Known hostiles per room this frame.</summary>
        private static Dictionary<int, int> hostiles => Mine.hostiles;
        /// <summary>The only conscious holder of each skill this frame (0: none or several), and the people aboard.</summary>
        private static ref int soleMedical => ref Mine.soleMedical;
        private static ref int soleMechanical => ref Mine.soleMechanical;
        private static ref int soleElectrical => ref Mine.soleElectrical;
        private static ref int soleHelm => ref Mine.soleHelm;
        private static ref int aboard => ref Mine.aboard;
        private static readonly Identifier BurnId = "burn".ToIdentifier();
        private static readonly Identifier DamageType = "damage".ToIdentifier();

        /// <summary>Starts a new frame's caches when the game time moved.</summary>
        private static void Frame()
        {
            double now = GameClock.Now;
            if (now == factsAt) { return; }
            factsAt = now;
            hulls.Clear();
            bots.Clear();
            hostiles.Clear();
            foreach (var h in WorldState.Intruders)
            {
                // 2.23.0 review (nests-3): a vent pest is no deadly room (vitality 12, it runs from people; Ref R231): at a boarder's
                // risk every pest took the one burning its nest, and the one covering, off the job within 2 s.
                if (h?.CurrentHull is Hull hull && !h.IsDead && !h.IsIncapacitated && !HomeFacts.IsPest(h)) { hostiles[hull.ID] = hostiles.TryGetValue(hull.ID, out int n) ? n + 1 : 1; }
            }
            // 2.22.2 review fix: the able hostiles aboard an enemy vessel count too (WorldState.Intruders only knows our sub and
            // station), so boarding and extraction see the fight they walk into. Server truth, APPROX A12 (as Sides.AbleHostile).
            foreach (var c in Character.CharacterList)
            {
                if (c?.CurrentHull is not Hull hull || !Sides.AbleHostile(c) || !Sides.IsEnemyVessel(hull.Submarine)) { continue; }
                hostiles[hull.ID] = hostiles.TryGetValue(hull.ID, out int n) ? n + 1 : 1;
            }
            Crew();
        }

        /// <summary>The people aboard our subs (main and own docked) and the sole holders of the four skills (players count; §4.4 CapabilityLives).</summary>
        private static void Crew()
        {
            var w = Weights.Default;
            int med = 0, mech = 0, elec = 0, helm = 0, medN = 0, mechN = 0, elecN = 0, helmN = 0;
            aboard = 0;
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed || c.IsDead || !c.IsHuman || !Sides.IsCrew(c)) { continue; }
                // 2.22.2 review fix: §4.1's nAboard is the main sub and the docked ones (WorldState.IsCrewSub), one count
                // for the default stakes and Dispatch's stated ones alike (the main sub alone was half of it with a shuttle).
                if (WorldState.IsCrewSub(c.Submarine)) { aboard++; }
                if (c.IsIncapacitated) { continue; }
                Holder(c, Tags.MedicalSkill, w, ref med, ref medN);
                Holder(c, Tags.MechanicalSkill, w, ref mech, ref mechN);
                Holder(c, Tags.ElectricalSkill, w, ref elec, ref elecN);
                Holder(c, Tags.HelmSkill, w, ref helm, ref helmN);
            }
            soleMedical = medN == 1 ? med : 0;
            soleMechanical = mechN == 1 ? mech : 0;
            soleElectrical = elecN == 1 ? elec : 0;
            soleHelm = helmN == 1 ? helm : 0;
        }

        /// <summary>Counts a holder of a skill (at or above SkillHolder).</summary>
        private static void Holder(Character c, Identifier skill, Weights w, ref int id, ref int count)
        {
            if (c.GetSkillLevel(skill) < w.SkillHolder) { return; }
            count++;
            id = c.ID;
        }

        /// <summary>The crew humans alive aboard our subs (the one nAboard of every stake, §4.1; players count).</summary>
        internal static int Aboard()
        {
            Frame();
            return aboard;
        }

        /// <summary>CapabilityLives (§4.4, APPROX A5): the lives of each skill this bot is the only conscious holder of.</summary>
        internal static float CapabilityLives(Character bot)
        {
            if (bot == null) { return 0f; }
            Frame();
            var w = Weights.Default;
            float lives = 0f;
            if (soleMedical == bot.ID) { lives += w.SoleSkillMedical; }
            if (soleMechanical == bot.ID) { lives += w.SoleSkillMechanical; }
            if (soleElectrical == bot.ID) { lives += w.SoleSkillElectrical; }
            if (soleHelm == bot.ID) { lives += w.SoleSkillHelm; }
            return lives;
        }

        /// <summary>
        /// O (§4.4, APPROX A5): the sole medical holder away from the crew for τ + d + τ: CasualtyRate (combat or calm) × minutes
        /// × UntreatedDeath. 0 for medical work itself (the absence is the work) and for everyone else.
        /// </summary>
        internal static float Absence(Character bot, WorkKind kind, float seconds, float workSeconds)
        {
            if (bot == null || kind is WorkKind.Treat or WorkKind.Carry or WorkKind.Help or WorkKind.SeekCare or WorkKind.SelfCare) { return 0f; }
            Frame();
            if (soleMedical != bot.ID) { return 0f; }
            var w = Weights.Default;
            float minutes = Math.Max(0f, 2 * seconds + workSeconds) / 60;
            return (WorldState.InCombat ? w.CasualtyRateCombat : w.CasualtyRateCalm) * minutes * w.UntreatedDeath;
        }

        /// <summary>
        /// C (§4.4, APPROX A5; 2.22.2 welding fuel only): ReserveLives × tanks used / (1 + tanks after) while the tanks after the
        /// work would be under the reserve, from the ship's ledger (0 when the ledger doesn't count it).
        /// </summary>
        internal static float Stock(in StockUse uses)
        {
            if (uses.IsEmpty) { return 0f; }
            return StockOf(uses.First, uses.FirstAmount) + StockOf(uses.Second, uses.SecondAmount);
        }

        /// <summary>
        /// One stock's C. 2.22.7 (K1, SPEC-2.22.7 §3.3 L5): the welding fuel's reserve is the stock ledger's reorder point
        /// (ShipLedger.TryWant, in condition points) when it writes one, else Weights.ReserveWeldFuelTanks (the 2.22.6 constant).
        /// </summary>
        private static float StockOf(StockId id, float amount)
        {
            if (id.Kind != StockKind.WeldFuel || amount <= 0f || !ShipLedger.TryStock(id, out var level)) { return 0f; }
            var w = Weights.Default;
            float per = Math.Max(1f, w.WeldFuelPerTank);
            float reserve = w.ReserveWeldFuelTanks;
            if (ShipLedger.TryWant(id, out var want) && want.ReorderPoint > 0f)
            {
                reserve = want.ReorderPoint / per;
                ReserveSource = want.Source;
            }
            else { ReserveSource = ReserveConstant; }
            float used = amount / per, after = level.Amount / per - used;
            if (after >= reserve) { return 0f; }
            return w.ReserveLivesWeldFuel * used / (1f + Math.Max(0f, after));
        }

        /// <summary>The source word of the fallback reserve (the stock ledger's self-check 物流 (d) compares it).</summary>
        internal const string ReserveConstant = "Weights.ReserveWeldFuelTanks";

        /// <summary>2.22.7 (K1): where the last welding fuel reserve came from (the want's source, or <see cref="ReserveConstant"/>; "": never read).</summary>
        internal static string ReserveSource { get => Mine.ReserveSource; private set => Mine.ReserveSource = value; }

        /// <summary>A room's hazards this frame.</summary>
        internal static HullFacts Facts(Hull hull)
        {
            Frame();
            if (hulls.TryGetValue(hull.ID, out var f)) { return f; }
            float fire = 0f;
            if (hull.FireSources != null)
            {
                foreach (var fs in hull.FireSources) { if (fs is not DummyFireSource) { fire += Math.Max(0f, fs.Size.X); } }
            }
            f = new HullFacts(fire, hull.WaterPercentage, hull.OxygenPercentage, hull.LethalPressure > 0f, hostiles.TryGetValue(hull.ID, out int n) ? n : 0);
            hulls[hull.ID] = f;
            return f;
        }

        /// <summary>A bot's protection this frame.</summary>
        internal static BotFacts Facts(Character bot)
        {
            Frame();
            if (bots.TryGetValue(bot.ID, out var f)) { return f; }
            var w = Weights.Default;
            bool gear = HumanAIController.HasDivingGear(bot);
            float oxygen = bot.CharacterHealth?.OxygenAmount ?? 100f;
            float breath = w.BreathSeconds * Math.Max(0f, oxygen) / 100f;
            float maxVitality = Math.Max(1f, bot.MaxVitality);
            float share = bot.Vitality / maxVitality;
            float through = Through(bot, BurnId, BurnId);
            float resist = 0f;
            try { resist = bot.CharacterHealth?.GetResistance(AfflictionPrefab.Burn, LimbType.Torso) ?? 0f; }
            catch (Exception e) { ModLog.Error("危險地圖：燒傷抗性", e); }
            float burnProtection = 1f - through * (1f - Math.Max(0f, Math.Min(1f, resist)));
            bool armed = false;
            foreach (var row in Roster.Rows) { if (row.Id == bot.ID) { armed = row.Armed; break; } }
            bool armour = Through(bot, Identifier.Empty, DamageType) <= w.ArmourFactor;
            f = new BotFacts(bot.IsProtectedFromPressure, gear, breath, Math.Max(0f, Math.Min(1f, burnProtection)), maxVitality, Risk.Frailty(share, w), armed, armour);
            bots[bot.ID] = f;
            return f;
        }

        /// <summary>
        /// The share of an affliction that gets through the bot's worn items (Π of their matching damage multipliers; 1: none
        /// match). Only items it wears (Character.HasEquippedItem), as vanilla's limb damage applies them.
        /// </summary>
        private static float Through(Character bot, Identifier affliction, Identifier type)
        {
            float through = 1f;
            if (bot.Inventory == null) { return through; }
            foreach (var item in bot.Inventory.AllItems)
            {
                if (item.GetComponent<Wearable>() is not Wearable wearable || !bot.HasEquippedItem(item)) { continue; }
                foreach (var m in wearable.DamageModifiers)
                {
                    if (affliction.IsEmpty ? m.MatchesAfflictionType(type) : m.MatchesAffliction(affliction, type)) { through *= Math.Max(0f, m.DamageMultiplier); }
                }
            }
            return through;
        }

        /// <summary>Round start: nothing cached.</summary>
        internal static void ResetFacts()
        {
            factsAt = double.NaN;
            hulls.Clear();
            bots.Clear();
            hostiles.Clear();
            soleMedical = soleMechanical = soleElectrical = soleHelm = aboard = 0;
            ReserveSource = "";
        }
    }
}
