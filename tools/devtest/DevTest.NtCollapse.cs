using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Private sandbox only. Recreate a mixed NT emergency without loading a campaign or supplying cures.</summary>
    internal static partial class DevTest
    {
        /// <summary>Stock the two responders before the incident. No care action is forced. End this sandbox round after the run.</summary>
        private static void NtStaffedCollapse(Character medic, List<Character> bots)
        {
            var patient = bots.FirstOrDefault(c => c.Info?.Job?.Prefab.Identifier == "assistant");
            var guard = bots.FirstOrDefault(c => c.Info?.Job?.Prefab.Identifier == "securityofficer");
            var room = Hull.HullList.FirstOrDefault(h => h.Submarine == medic.Submarine &&
                (h.RoomName ?? "").Contains("oxygengenerator", StringComparison.OrdinalIgnoreCase));
            if (room == null || patient == null || guard == null || Entity.Spawner == null ||
                !Prefab("bvm", out var bag) || !Prefab("oxygentank", out var tank))
            {
                Log("NT-COLLAPSE BLOCKED need oxygen room, assistant, security, bag and tank", Color.Orange);
                return;
            }
            medic.Info.SetSkillLevel(MedicalSkillId, 62f);
            foreach (var id in new[] { "mannitol", "liquidoxygenite", "surgerykit", "scp_smallcivkit" })
            {
                if (Prefab(id, out var item)) { Entity.Spawner.AddItemToSpawnQueue(item, medic.Inventory); }
            }
            if (Prefab("autocpr", out var pulse) && Prefab("batterycell", out var cell))
            {
                Entity.Spawner.AddItemToSpawnQueue(pulse, medic.Inventory, onSpawned: unit =>
                    Entity.Spawner.AddItemToSpawnQueue(cell, unit.OwnInventory));
            }
            Entity.Spawner.AddItemToSpawnQueue(bag, guard.Inventory, onSpawned: b =>
                Entity.Spawner.AddItemToSpawnQueue(tank, b.OwnInventory));
            After(2, "NT-COLLAPSE setup", () =>
            {
                if (patient.Removed || patient.IsDead || guard.Removed || medic.Removed) { return; }
                bool loaded = guard.Inventory.FindItem(i => i.Prefab == bag && i.OwnInventory?.GetItemAt(0)?.Prefab == tank, recursive: true) != null;
                bool hasMannitol = medic.Inventory.FindItem(i => i.Prefab.Identifier == "mannitol", recursive: true) != null;
                bool hasPulse = medic.Inventory.FindItem(i => i.Prefab.Identifier == "autocpr" && i.OwnInventory?.GetItemAt(0)?.Condition > 0f, recursive: true) != null;
                Log($"NT-COLLAPSE setup bag={loaded} mannitol={hasMannitol} pulse={hasPulse} medic={medic.GetSkillLevel(MedicalSkillId):0}");
                if (!loaded || !hasMannitol || !hasPulse || medic.GetSkillLevel(MedicalSkillId) < 60f)
                {
                    Log("NT-COLLAPSE BLOCKED incomplete responder kit", Color.Orange);
                    return;
                }
                patient.TeleportTo(StandIn(room));
                NtCollapse(medic, patient);
            });
        }

        /// <summary>Test for recovery sustained through the last thirty seconds, with NT still updating.</summary>
        private static void NtCollapse(Character medic, Character patient)
        {
            const string label = "NT-COLLAPSE";
            const int duration = 300;
            var injuries = new Dictionary<Affliction, float>();
            var airway = new NtAirway();
            float Read(string id) => MedicalKnowledge.Strongest(patient, id.ToIdentifier());
            bool finished = false;
            int stable = 0, carried = 0, unassigned = 0;
            double start = GameClock.Now;
            void Put(string id, float value, LimbType limb = LimbType.Torso)
            {
                if (Afflict(patient, id, value, injuries, limb) == null) { throw new InvalidOperationException(id); }
            }
            if (Read("luabotomy") <= 0f)
            {
                Log($"{label} BLOCKED inactive NT patient", Color.Orange);
                return;
            }
            // Preserve NT's own marker, immunity and blood group. The starting injuries are rounded sandbox values.
            Put("bloodpressure", 151.27f);
            Put("bonedamage", 12.86f);
            foreach (string id in new[] { "heartdamage", "lungdamage", "liverdamage" }) { Put(id, 36.46f); }
            Put("kidneydamage", 37.24f);
            Put("neurotrauma", 145.12f);
            Put("increasedheartrate", 5.94f);
            Put("weakness", 100f);
            Put("acidosis", 36.6f);
            Put("unconsciousness", 100f);
            Put("respiratoryarrest", 100f);
            Put("cpr_fracturebuff", 2f);
            Put("fracturedribs", 100f);
            Put("blunttrauma", 3.15f, LimbType.Head);
            Put("blunttrauma", 101.31f);
            Put("oxygenlow", 30.24f);
            Put("stun", 5f);
            Triage.Forget(patient);
            Log($"{label} patient={patient.Name} medic={medic.Name} skill={medic.GetSkillLevel(MedicalSkillId):0} room={patient.CurrentHull?.RoomName}");
            void Sample(int sec)
            {
                if (finished) { return; }
                if (patient.Removed || patient.IsDead)
                {
                    finished = true;
                    Log($"{label} FAIL lost at {sec}s", Color.Orange);
                    return;
                }
                airway.Sample(patient, start);
                foreach (var run in Teamwork.LifeSaverRuns())
                {
                    if (run.Patient != patient || run.Item?.GetRootInventoryOwner() != run.Runner || run.Runner == null) { continue; }
                    carried++;
                    var job = Leases.Holder(Resuscitation.HelpKey(patient));
                    if (job?.Bot != run.Runner || job.Objective != run.Objective)
                    {
                        if (unassigned == 0) { Log($"{label} lost t={sec} item={run.Item.ID} runner={run.Runner.ID} assigned={job?.Bot?.ID}"); }
                        unassigned++;
                    }
                }
                bool breathing = Read("respiratoryarrest") < 1f && Read("cardiacarrest") < 1f && patient.Oxygen > 50f;
                bool awake = !patient.IsUnconscious && !patient.IsIncapacitated && Read("unconsciousness") < 1f;
                float worst = new[] { "kidneydamage", "heartdamage", "lungdamage", "liverdamage" }.Max(Read);
                stable = breathing && awake && worst < 99f && Read("neurotrauma") < 100f ? stable + 1 : 0;
                if (sec < 10 || sec % 10 == 0)
                {
                    string hands = string.Join(",", Leases.Table.Where(l => l.Key.Target == patient.ID).Select(l => $"{l.Kind}/{l.Bot?.ID}"));
                    Log($"{label} t={sec} O2={patient.Oxygen:0} arrest={Read("respiratoryarrest"):0} hypox={Read("hypoxemia"):0} brain={Read("neurotrauma"):0} kidney={Read("kidneydamage"):0} heart={Read("heartdamage"):0} acid={Read("acidosis"):0} blunt={Read("blunttrauma"):0} awake={awake} steady={stable} nt={Read("luabotomy"):0.0} room={patient.CurrentHull?.RoomName} hands={hands}");
                }
                if (sec != duration) { return; }
                finished = true;
                int before = fail;
                string status = airway.Report(label);
                Check($"{label}：末段持續清醒、呼吸恢復且無器官衰竭", stable >= 30, $"持續 {stable} 秒");
                if (carried > 0) { Check($"{label}：送件途中工作板仍指派該員", unassigned == 0, $"失去指派 {unassigned}/{carried}"); }
                Log($"{label} DONE ok={fail == before} stable={stable} lost={unassigned}/{carried} {status}");
            }
            Sample(0);
            for (int i = 1; i <= duration; i++)
            {
                int sec = i;
                After(sec, label, () => Sample(sec));
            }
        }
    }
}
