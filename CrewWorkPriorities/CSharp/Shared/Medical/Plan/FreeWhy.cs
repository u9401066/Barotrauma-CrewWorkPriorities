// 2.22.10 K2 (SPEC-2.22.10 §3.7, D-10.10; the 2.22.9 "left for later" reason ids for free-text reasons, experience-2). The
// medical, helm and station lines' reasons are Traditional Chinese free text built by many gates (SurgeonGate, CloserGate,
// PatientGate, Roster.WhyNot, the bed rows, the care plan); outside Traditional Chinese the spoken word now comes from a
// WhyId (WhyWords, three languages) and the free text stays the journal's detail (K-10); a zh-TW speech language keeps the
// free text, which is written in it (no loss for the zh-TW host, G5 holds for the others). APPROX (A-10.9): a free
// text's id is the first fragment of this table it contains, in table order; none → the caller's fallback. Off the tick
// paths: called when a line is said (at most once a minute per patient or stretch), a loop over a fixed array, no allocation.
namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.10 (§3.7): the <see cref="WhyId"/> of a free-text Traditional Chinese reason, so a spoken line says it in the
    /// speech language (<see cref="WhyWords.Of"/>) while the console and the journal keep the detail.
    /// </summary>
    internal static class FreeWhy
    {
        /// <summary>
        /// The fragments, most specific first: an order before a busy bot (a bot "有指令" is also not free), the patient's own
        /// state before the room, a missing tool before a skill (a suture count mentions neither).
        /// </summary>
        private static readonly (string Fragment, WhyId Why)[] Table =
        {
            ("命令", WhyId.Ordered), ("指令", WhyId.Ordered),
            ("倒下", WhyId.Downed), ("不能行動", WhyId.Downed),
            ("自己受傷", WhyId.Hurt), ("手不能用", WhyId.Hurt),
            ("走不到", WhyId.Unreachable), ("到不了", WhyId.Unreachable), ("找不到路", WhyId.Unreachable), ("不在船上", WhyId.Unreachable), ("太遠", WhyId.Unreachable),
            ("條／要", WhyId.NoTool), ("拿不到", WhyId.NoTool), ("止痛", WhyId.NoTool), ("工具", WhyId.NoTool), ("器械", WhyId.NoTool),
            ("技能", WhyId.NoSkill), ("不是能開刀", WhyId.NoSkill), ("不是能縫合", WhyId.NoSkill),
            ("潛水", WhyId.NoGear),
            ("不出艙", WhyId.StayInside), ("射界", WhyId.Lane), ("掩護", WhyId.Cover),
            ("急救", WhyId.Saving), ("CPR", WhyId.Saving), ("在救", WhyId.Saving), ("先止血", WhyId.Saving),
            ("不安全", WhyId.Danger), ("危險", WhyId.Danger), ("風險", WhyId.Danger), ("被登艦", WhyId.Danger), ("戰鬥中", WhyId.Danger),
            ("規則", WhyId.Rule), ("<", WhyId.Rule),
            ("燃料", WhyId.NoFuel),
            ("在忙", WhyId.Busy), ("在做", WhyId.Busy), ("有空", WhyId.Busy), ("人手", WhyId.Busy), ("更要緊", WhyId.Busy), ("更急", WhyId.Busy),
            ("替別人", WhyId.Busy), ("在幫", WhyId.Busy), ("在砲位", WhyId.Busy), ("手不空", WhyId.Busy), ("醫護都在", WhyId.Busy), ("走不開", WhyId.Busy),
            ("沒有人能", WhyId.Nobody),
        };

        /// <summary>The id of <paramref name="text"/> (the first fragment it contains), else <paramref name="fallback"/>.</summary>
        public static WhyId Of(string text, WhyId fallback)
        {
            if (string.IsNullOrEmpty(text)) { return fallback; }
            for (int i = 0; i < Table.Length; i++)
            {
                if (text.IndexOf(Table[i].Fragment, System.StringComparison.Ordinal) >= 0) { return Table[i].Why; }
            }
            return fallback;
        }

        /// <summary>
        /// The spoken words of a reason. Traditional Chinese, the language the free text is written in, says
        /// <paramref name="text"/> as it is (the detail the owner reads today); any other language says <paramref name="typed"/>
        /// when a board dead letter carried one, else the id of <paramref name="text"/> (<see cref="Of"/>), never the zh-TW
        /// text (G5). <paramref name="fallback"/> None and no match: the caller's own generic line (null here). 2.22.10 audit
        /// (reasons-7, A-10.9): a typed Other is read like None (the text first), so a known fragment replaces "unknown reason";
        /// release audit 2 (a2a-3): with no known fragment it stays Other, never the caller's fallback (HelmWatch's Busy).
        /// </summary>
        public static string Words(WhyId typed, string text, WhyId fallback)
        {
            if (!string.IsNullOrEmpty(text) && Lines.Language.IndexOf("Traditional", System.StringComparison.OrdinalIgnoreCase) >= 0) { return text; }
            var why = typed is not (WhyId.None or WhyId.Other) ? typed : Of(text, typed == WhyId.Other ? WhyId.Other : fallback);
            return why == WhyId.None ? null : WhyWords.Of(why);
        }
    }
}
