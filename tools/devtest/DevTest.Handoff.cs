using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Deliver through the vanilla queue. Only a witness present at the original call may pass it on.</summary>
    internal static partial class DevTest
    {
        private static void HandoffScenario(string[] parts)
        {
            if (!EmptyProductionRound()) { Log("情境 handoff：限無真人沙盒"); return; }
            var crew = Roster.Bots.Where(c => c.Submarine == Submarine.MainSub && Speech.CanSpeak(c) &&
                Speech.HandoffBot(c) && c.CurrentHull != null).Take(4).ToList();
            var rooms = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && DamageControl.MeantDry(h) && h.FireSources.Count == 0).ToList();
            if (crew.Count < 4 || rooms.Count < 2) { Check("傳話：四名船員、兩個艙室", false); return; }
            var a = rooms.OrderBy(h => h.WorldPosition.X).First();
            var b = rooms.OrderByDescending(h => h.WorldPosition.X).First();
            var speaker = crew[0];
            var witness = crew[1];
            var other = crew[2];
            var runner = crew[3];
            foreach (var c in crew)
            {
                if (ChatMessage.CanUseRadio(c, out var radio)) { radio.Item.Drop(c); }
                c.TeleportTo((c == speaker || c == witness ? a : b).WorldPosition);
            }
            double start = GameClock.Now;
            bool meeting = false, early = false;
            int received = 0;
            After(0.2, "handoff", Announce);

            void Announce()
            {
                if (!EmptyProductionRound() || !Speech.HandoffNear(speaker, witness) || Speech.HandoffHears(speaker, runner) ||
                    Speech.HandoffHears(speaker, other) || !Speech.HandoffNear(other, runner))
                {
                    Check("傳話：聽令者在場，其他人隔艙", false);
                    return;
                }
                bool ok = Speech.TryHandoff(speaker, runner, Topic.Teamwork,
                    $"{runner.Name}，我這裡不用再送焊槍燃料了！", "cwptestpass", EmptyProductionRound,
                    () => { received++; early |= !meeting; }, $"{runner.Name}，{speaker.Name}說不用再送焊槍燃料了！");
                if (!ok) { Check("傳話：收下第一段對話", false); return; }
                After(0.1, "handoff", Sample);
            }

            void Sample()
            {
                if (!EmptyProductionRound() || crew.Any(c => c.Removed)) { Check("傳話：仍是原人員", false); return; }
                double elapsed = GameClock.Now - start;
                speaker.TeleportTo(a.WorldPosition);
                runner.TeleportTo(b.WorldPosition);
                other.TeleportTo(b.WorldPosition);
                meeting = elapsed >= 2.0;
                witness.TeleportTo((meeting ? b : a).WorldPosition);
                if (elapsed < 5.0) { After(0.1, "handoff", Sample); return; }
                Check("傳話：同艙旁人無法代傳，親耳聽見者碰面後恰好交付一次", !early && received == 1,
                    $"提前收到 {early}，交付 {received} 次");
            }
        }
    }
}
