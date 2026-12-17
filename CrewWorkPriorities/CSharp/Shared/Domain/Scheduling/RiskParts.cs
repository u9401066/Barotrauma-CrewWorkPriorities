// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §4.4). Owner after fan-out: K2. Read by K4 (Actuator.Watch, the risk abort) and
// by the journal's "why"; the terms are frozen after C0 (more may be added at the end). Pure: BCL only.
namespace CrewWorkPriorities
{
    /// <summary>
    /// A rescuer's own risk by term (2.22.2 §4.4, every term APPROX A4): the chance (0..1) each hazard on the route and at the
    /// site kills them. Combined by <see cref="Risk.Combine"/>; the largest term names the danger in lines ("太危險：火").
    /// </summary>
    internal readonly struct RiskParts
    {
        /// <summary>Lethal pressure without protection.</summary>
        public readonly float Pressure;
        /// <summary>Drowning (a full room without suit oxygen).</summary>
        public readonly float Drowning;
        /// <summary>Low air without suit oxygen.</summary>
        public readonly float LowAir;
        /// <summary>Fire.</summary>
        public readonly float Fire;
        /// <summary>Radiation.</summary>
        public readonly float Radiation;
        /// <summary>A known hostile in a room on the way.</summary>
        public readonly float Hostile;
        /// <summary>An outside leg in a turret's firing lane.</summary>
        public readonly float Lane;

        /// <summary>The terms, each 0..1.</summary>
        public RiskParts(float pressure, float drowning, float lowAir, float fire, float radiation, float hostile, float lane)
        {
            Pressure = pressure;
            Drowning = drowning;
            LowAir = lowAir;
            Fire = fire;
            Radiation = radiation;
            Hostile = hostile;
            Lane = lane;
        }

        /// <summary>The largest term in a word ("水壓", "溺水", "缺氧", "火", "輻射", "敵人", "射界"; "" when every term is 0).</summary>
        public string Worst()
        {
            float best = 0f;
            string word = "";
            Pick(Pressure, "水壓", ref best, ref word);
            Pick(Drowning, "溺水", ref best, ref word);
            Pick(LowAir, "缺氧", ref best, ref word);
            Pick(Fire, "火", ref best, ref word);
            Pick(Radiation, "輻射", ref best, ref word);
            Pick(Hostile, "敵人", ref best, ref word);
            Pick(Lane, "射界", ref best, ref word);
            return word;
        }

        /// <summary>
        /// 2.22.2 review (consistency-3): the largest term as a key for a localized word ("pressure", "drowning", "lowair",
        /// "fire", "radiation", "hostile", "lane"; "" when every term is 0); the same order as <see cref="Worst"/>.
        /// </summary>
        public string WorstKey()
        {
            float best = 0f;
            string word = "";
            Pick(Pressure, "pressure", ref best, ref word);
            Pick(Drowning, "drowning", ref best, ref word);
            Pick(LowAir, "lowair", ref best, ref word);
            Pick(Fire, "fire", ref best, ref word);
            Pick(Radiation, "radiation", ref best, ref word);
            Pick(Hostile, "hostile", ref best, ref word);
            Pick(Lane, "lane", ref best, ref word);
            return word;
        }

        /// <summary>Keeps the larger of the best so far and this term.</summary>
        private static void Pick(float value, string name, ref float best, ref string word)
        {
            if (value > best) { best = value; word = name; }
        }
    }
}
