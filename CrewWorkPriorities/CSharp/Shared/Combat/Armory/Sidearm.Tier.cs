// 2.25.0 (W1): what is worn in peace. <Sidearm peace="sidearm">: a pistol (WeaponTier.Sidearm); rifles, shotguns and submachine
// guns stay in the armory and are drawn for a fight (Armory.Draw.cs). peace="best": the best weapon of any kind (2.23.0).
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The sidearm by tier: who wears what in peace, and looking for a pistol.</summary>
    internal static partial class Sidearm
    {
        /// <summary>The words of &lt;Sidearm heavyfor&gt;.</summary>
        internal static readonly string[] DrawWords = { "boarding", "station", "escort", "enemy" };
        /// <summary>The bots told once that there is no pistol for them (kept until they have one).</summary>
        private static HashSet<Character> noPistol => Mine.noPistol;

        /// <summary>Weapons are handed out by tier.</summary>
        internal static bool Tiers => Settings.Enabled && Settings.Peace == "sidearm";

        /// <summary>Heavy weapons are drawn for this (one of <see cref="DrawWords"/>).</summary>
        internal static bool HeavyFor(string word)
        {
            foreach (var h in Settings.Heavy) { if (h.Value == word) { return true; } }
            return false;
        }

        /// <summary>
        /// The bot may wear this weapon in peace: a pistol; one its &lt;Arm&gt; names or keeps; one a player gave it; a guard's
        /// heavy weapon with &lt;Sidearm guards&gt;.
        /// </summary>
        internal static bool Wears(Character bot, ArmEntry arm, Item item)
        {
            if (!Tiers) { return true; }
            if (Weapons.Get(item)?.Tier is not WeaponTier tier) { return false; }
            return tier == WeaponTier.Sidearm || arm.Keep || Named(arm, item) || Tidy.IsGiven(item, bot) ||
                (Settings.Guards && tier == WeaponTier.Heavy && CombatRoles.IsSecurityJob(bot));
        }

        /// <summary>The profile's &lt;Arm items&gt; names this weapon.</summary>
        internal static bool Named(ArmEntry arm, Item item) => arm.Items.Length > 0 && arm.IndexOf(item) >= 0;

        /// <summary>The best weapon on the bot it may wear, else the best one of any kind.</summary>
        private static Item BestWorn(Character bot, ArmEntry arm, out float score)
        {
            if (Tiers)
            {
                var worn = Armory.BestHeld(bot, arm, out score, i => Wears(bot, arm, i));
                if (worn != null && score > Useless) { return worn; }
            }
            return Armory.BestHeld(bot, arm, out score);
        }

        /// <summary>The weapon the bot wears in peace (null: none, or only a heavier one for want of it).</summary>
        private static Item Worn(Character bot, ArmEntry arm) => Held(bot, arm) is Item held && Wears(bot, arm, held) ? held : null;

        /// <summary>A pistol aboard the bot could go and get now.</summary>
        private static bool PistolToHave(Character bot, ArmEntry arm) =>
            Tiers && bot.Inventory is CharacterInventory inv && Choose(bot, arm, inv, GameClock.Now, true, out _, out _) != null;

        /// <summary>
        /// What the bot should fetch: with nothing it may wear, the best pistol aboard; an unarmed one with none to be had the
        /// best weapon of any kind that isn't special, as before 2.25.0. <paramref name="pistol"/>: the search was for a pistol.
        /// </summary>
        private static Item Seek(Character bot, ArmEntry arm, CharacterInventory inv, Item held, double now, out bool pistol, out int pool, out int locked)
        {
            pistol = Tiers;
            var best = Choose(bot, arm, inv, now, pistol, out pool, out locked);
            // An unarmed bot doesn't wait for the key to a pistol while a rifle lies open.
            if (!pistol || pool > 0 || held != null) { return best; }
            pistol = false;
            return Choose(bot, arm, inv, now, false, out pool, out locked);
        }

        /// <summary>
        /// A loose weapon the search may take: with <paramref name="pistol"/> only one worn in peace, never a special one. B13 (2.26.0):
        /// for a bot that carries a loaded weapon (<paramref name="armed"/>) also only a pistol with a full load aboard: on 12-23 an
        /// assistant put back a rifle with 3.8 loads for a pistol with 0.3, and the loaded pistols behind the lock were never brought
        /// because that one counted as "there is one to be had". Whoever has nothing still takes it.
        /// </summary>
        private static bool Sought(Character bot, ArmEntry arm, Item item, bool pistol, bool armed) =>
            !Tiers || (pistol ? Wears(bot, arm, item) && !(armed && Armory.Rounds(item, bot, Weapons.Get(item), canFetch: true) < 1f)
                : Weapons.Get(item)?.Tier != WeaponTier.Special || Named(arm, item));

        /// <summary>The bot carries a weapon that is loaded.</summary>
        private static bool HasLoaded(Character bot, ArmEntry arm) => Held(bot, arm) is Item held && Weapons.Get(held) is WeaponInfo info && Armory.IsLoaded(held, bot, info);

        /// <summary>A bot keeps its heavier weapon because there is no pistol for it: said once in the journal.</summary>
        private static void NoteNoPistol(Character bot, Item held, int locked)
        {
            if (!Tiers || !noPistol.Add(bot)) { return; }
            Log.Key(LogArea.Combat, $"[CWP 常備] {bot.Name} 平時該帶手槍，但{(locked > 0 ? $"剩下的 {locked} 把都在打不開的櫃子裡" : "船上沒有空著、子彈又夠的手槍")} → 先留著 {held.Name}（{Weapons.TierWord(Weapons.Get(held).Tier)}）");
        }

        /// <summary>For the status line: pistols worn, and what heavy weapons are drawn for.</summary>
        private static string TierSummary()
        {
            if (!Tiers) { return "｜平時帶最好的（peace=best）"; }
            int worn = 0, heavier = 0;
            foreach (var c in Character.CharacterList)
            {
                if (ArmOf(c) is not ArmEntry arm || c.IsDead || c.Removed || !HomeScope.IsHome(c.Submarine) || Held(c, arm) is not Item held) { continue; }
                if (Wears(c, arm, held)) { worn++; }
                else { heavier++; }
            }
            return $"｜手槍類 {worn}、沒有手槍而帶別的 {heavier}｜重火力用在 {string.Join("、", Settings.Heavy.Select(h => h.Value))}";
        }
    }
}
