namespace CrewWorkPriorities
{
    /// <summary>Field care decisions without a round: patient, contact, and which ready escort should respond.</summary>
    internal static partial class DevTest
    {
        internal static void EscortCareChecks()
        {
            Check("隨行救護：施藥後出血下降而生命回升才短暫複查，沒有投藥、失血增加或生命變差都不等",
                AIObjectiveEscort.DressingHelped(true, 32f, 22f, 60f, 75f) &&
                !AIObjectiveEscort.DressingHelped(false, 32f, 22f, 60f, 75f) &&
                !AIObjectiveEscort.DressingHelped(true, 32f, 35f, 60f, 75f) &&
                !AIObjectiveEscort.DressingHelped(true, 32f, 22f, 60f, 55f));
            Check("隨行救護：再出血、生命下降、停滯或時限到立即重新派工",
                AIObjectiveEscort.StillImproving(5, 1, -2, 2) && !AIObjectiveEscort.StillImproving(5, 1, 2, 2) &&
                !AIObjectiveEscort.StillImproving(5, 1, -1, -1) && !AIObjectiveEscort.StillImproving(5, 2, 0, 0) &&
                !AIObjectiveEscort.StillImproving(0, 0, -1, 1));
            // At 55% the charge was still conscious, already bleeding heavily, and above the helper's usual 50%.
            Check("隨行救護：生命 55% 仍清醒但大出血，能治就接手，沒有可治傷勢則不搶著施藥",
                AIObjectiveEscort.CareIndicated(55f, 50f, true, false, true, false) &&
                !AIObjectiveEscort.CareIndicated(55f, 50f, false, false, true, false) &&
                !AIObjectiveEscort.CareIndicated(4f, 50f, true, true, false, false));
            Check("隨行救護：醫療對應判定需要處置的重症不必等生命下降，輕症仍依醫護門檻",
                AIObjectiveEscort.CareIndicated(100f, 90f, false, true, false, true) &&
                !AIObjectiveEscort.CareIndicated(100f, 90f, false, false, false, true) &&
                AIObjectiveEscort.CareIndicated(70f, 90f, false, false, true, false));

            Check("隨行救護：同室目擊不需耳機，站內隔房須收到通報，留船者不因通報直接接手",
                AIObjectiveEscort.CareContact(true, true, true, false) &&
                !AIObjectiveEscort.CareContact(true, true, false, false) &&
                AIObjectiveEscort.CareContact(true, true, false, true) &&
                !AIObjectiveEscort.CareContact(true, false, false, true));
            Check("隨行救護：水中急救不要求艙室，水中仍不能做心肺復甦",
                AIObjectiveEscort.CareContact(false, false, false, false) &&
                !AIObjectiveEscort.CprPossible(true, true));

            var guard = AIObjectiveEscort.CareOrder(EscortRole.Guard, false, false, true, 80f * 80f, 2);
            var helper = AIObjectiveEscort.CareOrder(EscortRole.Assist, false, false, true, 80f * 80f, 4);
            var medic = AIObjectiveEscort.CareOrder(EscortRole.Medic, false, false, true, 110f * 110f, 8);
            var late = AIObjectiveEscort.CareOrder(EscortRole.Medic, false, true, true, 600f * 600f, 8);
            var busy = AIObjectiveEscort.CareOrder(EscortRole.Medic, true, false, true, 90f * 90f, 8);
            var active = AIObjectiveEscort.CareOrder(EscortRole.Guard, false, true, true, 80f * 80f, 2);
            Check("隨行救護：同在傷患旁由醫護優先，其次助手，護衛保留掩護",
                medic.CompareTo(helper) < 0 && helper.CompareTo(guard) < 0);
            Check("隨行救護：危急時不空等遠處或正忙的醫護，已在處置的護衛也不被搶手",
                guard.CompareTo(late) < 0 && guard.CompareTo(busy) < 0 && active.CompareTo(medic) < 0);
            var other = AIObjectiveEscort.CareOrder(EscortRole.Guard, false, false, true, 80f * 80f, 3);
            Check("隨行救護：兩位同距離護衛只選一位，交換評估順序仍選同一人",
                guard.CompareTo(other) < 0 && other.CompareTo(guard) > 0);
            Check("隨行救護：現場互選與兩劑間同室短暫放手，都算有人照顧",
                MedicDuty.EscortContact(false, true, false, false, 190f * 190f) &&
                MedicDuty.EscortContact(false, false, true, true, 110f * 110f));
            Check("隨行救護：改去取藥、被他人接手或已離開，不能壓住救援缺口",
                !MedicDuty.EscortContact(true, true, false, true, 100f * 100f) &&
                !MedicDuty.EscortContact(false, false, false, true, 100f * 100f) &&
                !MedicDuty.EscortContact(false, true, false, true, 210f * 210f));
            Check("隨行救護：隔牆或只是同室還沒走到身邊，不能憑距離認定正在施救",
                !MedicDuty.EscortContact(false, false, true, false, 60f * 60f) &&
                !MedicDuty.EscortContact(false, false, true, true, 190f * 190f));
        }
    }
}
