using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Neurotrauma's vital signs, one row each (moved out of Triage.Neurotrauma.cs in 2.21.1 to keep it short).</summary>
    internal static partial class Triage
    {
        /// <summary>
        /// The signs, from Neurotrauma CS 2.0.14 (NTAfflictionsToAdd.cs, HF.OrganDamageCalc: an organ at 99 is set to 100 and
        /// never heals; NTStats: lungs at 100 or a cardiac arrest leave no available oxygen). 2.20.5, checked against 2.0.18:
        /// what bleeds a crewmate to death takes no vitality either, so blood loss and a cut artery are signs too.
        /// </summary>
        internal static readonly Sign[] Signs =
        {
            new Sign { Id = "cardiacarrest", Name = "心跳停止", Serious = 0.5f, Critical = 0.5f, Acute = 0.5f, Grows = true, Arrest = true },
            new Sign { Id = "respiratoryarrest", Name = "呼吸停止", Serious = 0.5f, Critical = 0.5f, Acute = 0.5f, Grows = true, Arrest = true, Breath = true },
            new Sign { Id = "hypoxemia", Name = "缺氧血症", Serious = 10f, Critical = 50f, Acute = 50f, RisingAcute = 15f, Breath = true, AirDriven = true },
            new Sign { Id = "neurotrauma", Name = "腦損傷", Serious = 5f, Critical = 30f, Acute = 80f, RisingAcute = 10f, AirDriven = true },
            new Sign { Id = "heartdamage", Name = "心臟損傷", Serious = 60f, Critical = 90f, Acute = 99f, Irreversible = 99f },
            new Sign { Id = "lungdamage", Name = "肺損傷", Serious = 60f, Critical = 90f, Acute = 99f, Irreversible = 99f, Breath = true },
            new Sign { Id = "liverdamage", Name = "肝損傷", Serious = 60f, Critical = 90f, Irreversible = 99f },
            new Sign { Id = "kidneydamage", Name = "腎損傷", Serious = 60f, Critical = 90f, Irreversible = 99f },
            new Sign { Id = "organdamage", Name = "器官損傷", Serious = 60f, Critical = 90f },
            new Sign { Id = "sepsis", Name = "敗血症", Serious = 0.5f, Critical = 50f, Grows = true },
            new Sign { Id = "infectedcavity", Name = "腹腔感染", Serious = 1f, Critical = 70f, Grows = true, Operate = 20f },
            new Sign { Id = "gangrene", Name = "壞疽", Serious = 10f, Irreversible = 15f },
            new Sign { Id = "pneumothorax", Name = "氣胸", Serious = 5f, Critical = 50f, Acute = 50f, Grows = true, Breath = true, HeldBy = "needlec" },
            new Sign { Id = "tamponade", Name = "心包填塞", Serious = 5f, Critical = 40f, Acute = 40f, Grows = true, HeldBy = "needlec" },
            // 2.20.5: it bleeds strength × 0.025 a second and clots 0.02 a second (blood comes back 0.1 a second): from 12 on
            // the blood loss it adds up to passes 40 (0.625 s² − 5 s + 10), at 40 it is a blood loss of 0.9 a second.
            // It was serious from 20 and acute from 50.
            new Sign { Id = "internalbleeding", Name = "內出血", Serious = 12f, Critical = 30f, Acute = 40f, Grows = true },
            new Sign { Id = "aorticrupture", Name = "主動脈破裂", Serious = 1f, Critical = 1f, Acute = 1f, Grows = true },
            // 2.20.5: the same bleeding as a ruptured aorta (Head.xml: blood loss 4 and internal bleeding 8 every 1 to 3 s).
            new Sign { Id = "carotidarterialcut", Name = "頸動脈出血", Serious = 1f, Critical = 1f, Acute = 1f, Grows = true },
            // 2.20.5: a cut artery (Extremities.xml) takes no vitality and bleeds 1.5 blood loss a second until a tourniquet
            // is on that limb: 40 in 27 s. Held by one it waits for the surgeon. Both are per limb (limbspecific, and the
            // tourniquet only stops the bleeding of its own limb): held only when every cut limb has one (HeldEverywhere).
            new Sign { Id = "arterialcut", Name = "動脈出血", Serious = 1f, Critical = 1f, Acute = 1f, Grows = true, HeldBy = "tourniqueted", Stops = true },
            // 2.20.5: blood loss takes no vitality. Blood pressure follows it (100 − loss without fluids); below 76.5 the
            // heart rate climbs to fibrillation: up to about 35 the blood comes back first (0.1 a second), from about 37 it
            // doesn't, and at 50 fibrillation is half a minute away. Rising from 35: still bleeding (acute). A donor's
            // draw is 30.
            new Sign { Id = "bloodloss", Name = "失血", Serious = 35f, Critical = 50f, RisingAcute = 35f },
            // 2.20.5: it fades by itself (1 a second from 50, the heart taking 0.5 a second meanwhile), so it doesn't
            // "grow"; it stays acute while it lasts: streptokinase only saves the heart within that minute.
            new Sign { Id = "heartattack", Name = "心肌梗塞", Serious = 1f, Critical = 1f, Acute = 1f },
            new Sign { Id = "fibrillation", Name = "心室顫動", Serious = 10f, Critical = 40f, Acute = 40f, Grows = true },
            new Sign { Id = "stroke", Name = "中風", Serious = 1f, Critical = 30f },
            // 2.20.5: above 30 every update has a 20 % chance of a respiratory arrest (above 40 also 10 % of a cardiac
            // arrest); it was critical only from 40.
            new Sign { Id = "traumaticshock", Name = "創傷性休克", Serious = 20f, Critical = 30f, Acute = 30f },
            // 2.20.1 (Neurotrauma CS 2.0.18, NTAfflictionsToAdd.cs radiationsickness): it takes no vitality and shows no icon;
            // above 25 it damages lungs, bones and every organ each second and only fades 0.02 a second, from 50 on it
            // causes seizures (ten seconds out cold, again and again). Play 12-07: five of nine at 50-132 kept working.
            new Sign { Id = "radiationsickness", Name = "輻射病", Serious = 25f, Critical = 50f, CriticalNote = "（會癲癇昏迷、持續傷肺）" },
            // 2.21.1（Neurotrauma CS 2.1.0 NTAfflictionsToAdd.cs alkalosis/acidosis：60 以上每次更新 5% 癲癇 +10／昏迷 +14；只有血液分析儀看得到）。
            // 12-09: Ruthie at alkalosis 100 fainted eight times in 17 minutes and the report only said "反覆昏迷".
            new Sign { Id = "alkalosis", Name = "鹼中毒", Serious = 30f, Critical = 60f, CriticalNote = "（會癲癇昏迷；先處理過度換氣的原因）" },
            new Sign { Id = "acidosis", Name = "酸中毒", Serious = 30f, Critical = 60f, CriticalNote = "（會昏迷、癲癇）" },
            // 2.21.1（NT XML/Afflictions/Overrides.xml:20,90,168：圖示門檻 700，10 以上每秒 +1～+5，只造成缺氧血症）。
            new Sign { Id = "cyanidepoisoning", Name = "氰化物中毒", Serious = 10f, Critical = 30f, Acute = 30f, Grows = true },
            new Sign { Id = "morbusinepoisoning", Name = "窒死毒劑中毒", Serious = 10f, Critical = 40f, Acute = 40f, Grows = true },
            new Sign { Id = "sufforinpoisoning", Name = "升天毒劑中毒", Serious = 10f, Critical = 50f, Grows = true },
            new Sign { Id = FaintsId, Name = "反覆昏迷", Serious = 2f, Critical = 2f, Unit = " 次" },
        };
    }
}
