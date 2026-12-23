// 2.25.0 (<StockFixes armorykey>): who can draw a weapon out of the cabinet it is put into. The crew wears pistols in peace and
// fetches rifles from the armory when it is attacked; a rifle behind a lock is one only the key holders can fetch.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Weapons and ammunition, and whatever finds no room in its own zone, stored where the crew that would use them can open the cabinet.</summary>
    internal static partial class Storage
    {
        private const double ReachFor = 10.0;
        /// <summary>How many of the armed crew can open each cabinet, as of the last look.</summary>
        private static Dictionary<Item, (double Until, int Hands)> reachOf => Mine.reachOf;
        /// <summary>The home places whose locked armory was named this round.</summary>
        private static HashSet<HomePlace> fewSaid => Mine.fewSaid;

        /// <summary>
        /// How many bots with an &lt;Arm&gt; can open this cabinet, for a weapon or ammunition (between two cabinets of the same tier and
        /// label the one more of them can open wins); 0 for any other kind, so nothing else changes.
        /// </summary>
        private static int Reach(Item cabinet, StoreKind kind)
        {
            if (!Fixes.ArmoryKey.On || kind is not (StoreKind.Weapon or StoreKind.Ammo)) { return 0; }
            double now = GameClock.Now;
            if (reachOf.TryGetValue(cabinet, out var known) && now < known.Until) { return known.Hands; }
            int hands = 0;
            foreach (var c in Character.CharacterList) { if (Armed(c) && cabinet.HasAccess(c)) { hands++; } }
            if (reachOf.Count > 256) { reachOf.Clear(); }
            reachOf[cabinet] = (now + ReachFor, hands);
            return hands;
        }

        /// <summary>Whether most of a cabinet's users can open it, as of the last look (true: those who treat, false: all bots).</summary>
        private static Dictionary<(Item, bool), (double Until, bool Most)> openTo => Mine.openTo;

        /// <summary>
        /// 2.26.0 (play 12-23: the blood analyser went into the weapon safe, the nearest cabinet left; the medic can't open it): at least
        /// half of those who use the kind can open this cabinet: who treats, for medicine and medical devices, every bot of ours
        /// otherwise. Asked only between cabinets outside the kind's zone (<see cref="Candidates"/>), kept <see cref="ReachFor"/> s.
        /// </summary>
        private static bool MostOpen(Item cabinet, StoreKind kind)
        {
            if (!Fixes.ArmoryKey.On) { return false; }
            bool care = kind is StoreKind.Medicine or StoreKind.MedicalDevice;
            double now = GameClock.Now;
            if (openTo.TryGetValue((cabinet, care), out var known) && now < known.Until) { return known.Most; }
            int users = 0, hands = 0;
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !Config.IsManagedBot(c) || (care && !WorldState.IsCaregiver(c))) { continue; }
                users++;
                if (cabinet.HasAccess(c)) { hands++; }
            }
            bool most = hands * 2 >= users;
            if (openTo.Count > 256) { openTo.Clear(); }
            openTo[(cabinet, care)] = (now + ReachFor, most);
            return most;
        }

        /// <summary>One of our bots that would fetch a weapon.</summary>
        private static bool Armed(Character c) => !c.Removed && !c.IsDead && Config.IsManagedBot(c) && Config.GetProfile(c)?.Arm != null;

        /// <summary>
        /// A weapon is being put away and every armory cabinet with room for it opens for fewer than half of the armed crew: said
        /// once per place and round, with the cabinet a player would unlock (the part of "nobody can open it", TellLocked, where
        /// somebody can). Nothing when none has room: that is the full armory's line.
        /// </summary>
        private static void WarnFew(Item item, HomePlace place)
        {
            var kind = KindOf(item.Prefab);
            if (!Fixes.ArmoryKey.On || kind != StoreKind.Weapon || fewSaid.Contains(place)) { return; }
            Item most = null;
            int hands = 0;
            foreach (var cabinet in WithRoom(item, place))
            {
                if (!Belongs(cabinet, item)) { continue; }
                int n = Reach(cabinet, kind);
                if (most != null && n <= hands) { continue; }
                most = cabinet;
                hands = n;
            }
            int armed = Character.CharacterList.Count(Armed);
            // Nobody at all is TellLocked's.
            if (most == null || hands == 0 || hands * 2 >= armed) { return; }
            fewSaid.Add(place);
            string room = HullName(most.CurrentHull);
            Log.Key(LogArea.Logistics, $"[CWP 收納] {HomeScope.PlaceName(place)}的軍械櫃有空位的都上鎖：{most.Name} @ {room} 只有 {hands}/{armed} 個會用槍的 bot 打得開 → 敵人來時其他人拿不到裡面的武器；" +
                "讓船員打得開它，或把沒上鎖的櫃子指定成放武器（!櫃子 武器）", Microsoft.Xna.Framework.Color.Orange);
            Speech.Say(Speech.Anyone(c => HomeScope.SpeaksFor(c, most.Submarine)), Talk.Report, Topic.Armory,
                Lines.Get("storage.locked.few", "[cabinet]（[room]）只有我們 [n] 個人打得開，敵人來時其他人拿不到裡面的武器。把它解鎖，或指定一個沒上鎖的櫃子放武器。",
                    ("cabinet", most.Name), ("room", room), ("n", hands.ToString())),
                $"cwpstoragefew{(int)place}", 600f, crew: true);
        }
    }
}
