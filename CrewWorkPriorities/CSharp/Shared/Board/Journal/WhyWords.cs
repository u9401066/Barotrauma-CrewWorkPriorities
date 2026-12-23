// contract 2.22.10 C0 (SPEC-2.22.10 §3.7, §4.2, §9, D-10.10). Owner after fan-out: K1. The id tables are frozen (indexed by
// WhyId, append only); C0 reuses an existing line id wherever one says the same thing (incident.why.*, risk.term.*,
// water.why.stay, care.why.*, fire.why.given) and adds why.* for the rest (Texts/Lines/Board.*.xml, three languages).
// Two forms: Of (a dead letter's reason: "nobody goes because …", the group wording) and Person (one crew member's reason,
// the departure's "not back" list: "Brady (down)"). O(1) array reads, no allocation (§11).
namespace CrewWorkPriorities
{
    /// <summary>The spoken words of a <see cref="WhyId"/> in the speech language (2.22.10 §3.7).</summary>
    internal static partial class WhyWords
    {
        /// <summary>The line id of each reason for a dead letter (index: WhyId; "" for None).</summary>
        private static readonly string[] ids =
        {
            "",
            "incident.why.busy",
            "incident.why.nobody",
            "why.unreachable",
            "why.noskill",
            "why.notool",
            "why.nogear",
            "why.noair",
            "risk.term.high",
            "risk.term.lane",
            "water.why.stay",
            "incident.why.ordered",
            "why.downed",
            "care.why.rule",
            "why.cover",
            "incident.why.saving",
            "incident.why.nofuel",
            "fire.why.given",
            "why.other",
            "why.hurt",
            "why.ontheway",
            "why.notnow",
            "why.costly",
        };

        /// <summary>The Traditional Chinese fallback of each dead-letter id (the text the zh-TW file holds).</summary>
        private static readonly string[] zh =
        {
            "",
            "大家都走不開",
            "沒有人能動",
            "走不到",
            "技能不夠",
            "沒有工具",
            "沒有潛水裝",
            "氧氣不夠",
            "風險太高",
            "砲火射界",
            "不出艙的時段（敵船砲塔在射程內）",
            "大家都在照命令做事",
            "倒下了",
            "規則不讓人過去",
            "要等掩護",
            "大家都在救人",
            "沒有焊槍燃料",
            "滅火器都分給別的火場了",
            "原因不明",
            "受傷",
            "還在路上",
            "算起來還不急",
            "要用掉的物資太珍貴",
        };

        /// <summary>The line id of each reason for one crew member (index: WhyId; the group wording where no person form differs).</summary>
        private static readonly string[] personIds =
        {
            "",
            "why.busy",
            "why.nobody",
            "why.unreachable",
            "why.noskill",
            "why.notool",
            "why.nogear",
            "why.noair",
            "why.danger",
            "risk.term.lane",
            "water.why.stay",
            "why.ordered",
            "why.downed",
            "care.why.rule",
            "why.cover",
            "why.saving",
            "incident.why.nofuel",
            "fire.why.given",
            "why.other",
            "why.hurt",
            "why.ontheway",
            "why.notnow",
            "why.costly",
        };

        /// <summary>The Traditional Chinese fallback of each person id.</summary>
        private static readonly string[] personZh =
        {
            "",
            "在忙別的",
            "動不了",
            "走不到",
            "技能不夠",
            "沒有工具",
            "沒有潛水裝",
            "氧氣不夠",
            "太危險",
            "砲火射界",
            "不出艙的時段（敵船砲塔在射程內）",
            "被命令了",
            "倒下了",
            "規則不讓人過去",
            "要等掩護",
            "在救人",
            "沒有焊槍燃料",
            "滅火器都分給別的火場了",
            "原因不明",
            "受傷",
            "還在路上",
            "算起來還不急",
            "要用掉的物資太珍貴",
        };

        /// <summary>A dead letter's reason id ("" for None or an unknown value).</summary>
        public static string Id(WhyId why) => (int)why < ids.Length ? ids[(int)why] : "";

        /// <summary>One crew member's reason id ("" for None or an unknown value).</summary>
        public static string PersonId(WhyId why) => (int)why < personIds.Length ? personIds[(int)why] : "";

        /// <summary>
        /// A dead letter's reason in the speech language ("" for None). 2.22.10 K1: a None asked here is counted
        /// (<see cref="NoneSpoken"/>, self-check 文字 (a), the RESULT's why_none): a spoken reason must have an id.
        /// </summary>
        public static string Of(WhyId why) => Id(why) is string id && id.Length > 0 ? Lines.Get(id, zh[(int)why]) : Unnamed();

        /// <summary>One crew member's reason in the speech language ("" for None, counted as <see cref="Of"/> does).</summary>
        public static string Person(WhyId why) => PersonId(why) is string id && id.Length > 0 ? Lines.Get(id, personZh[(int)why]) : Unnamed();

        /// <summary>2.22.10 K1: reasons asked for a spoken line without an id this round (self-check 文字 (a); must stay 0).</summary>
        public static int NoneSpoken { get => Mine.NoneSpoken; private set => Mine.NoneSpoken = value; }

        /// <summary>A reason without an id was asked for a spoken line: counted, and nothing is said for it.</summary>
        private static string Unnamed()
        {
            NoneSpoken++;
            return "";
        }

        /// <summary>Round start (WorkBoard's reset): the count starts over.</summary>
        internal static void Reset() => NoneSpoken = 0;
    }
}
