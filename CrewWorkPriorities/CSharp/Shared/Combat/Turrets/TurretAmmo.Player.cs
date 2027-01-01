// 2.25.2 (<Partners ammo>): the ammunition of a gun a player sits at. The runner's one line goes to him, by name; his empty gun gets a
// runner of its own when the other one is busy at another turret (one at a time was the rule for all: his gun waited for a gun that
// still fired); and when nothing is left aboard he hears it, with a gun that still has some and hits what is out there.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>A player's gun and its ammunition (2.25.2).</summary>
    internal static partial class TurretAmmo
    {
        /// <summary>The guns whose player was told that nothing is left ("dry:id", "low:id"), once each until it is loaded again.</summary>
        private static HashSet<string> toldEmpty => Mine.toldEmpty;

        /// <summary>The player at this turret's controls (null: none, or &lt;Partners ammo&gt; off).</summary>
        private static Character PlayerAt(Item turret) => Partners.Settings.Ammo ? PlayerWatch.AtItem(turret) : null;

        /// <summary>A player sits at it and it has nothing left to shoot.</summary>
        private static bool EmptyForPlayer(Item turret) => IsEmpty(turret) && PlayerAt(turret) != null;

        /// <summary>
        /// The runner tells the player at the gun that the ammunition is on its way, and nobody else (true: a player sits there; the
        /// run's F3 line stands for the words when he was told something a moment ago). The chosen round is unknown until pickup.
        /// </summary>
        private static bool TellRunner(Character runner, Item turret, string gunName, float share)
        {
            if (PlayerAt(turret) is not Character p) { return false; }
            Speech.Tell(runner, p, Word.Gun, Topic.Ammo, IsEmpty(turret)
                ? Lines.Get("partner.ammo.empty", "[player]，[gun]空了，我馬上拿彈藥過去！", ("player", p.DisplayName), ("gun", gunName))
                : Lines.Get("partner.ammo.low", "[player]，[gun]剩 [pct]%，我去拿彈藥，你繼續打！", ("player", p.DisplayName), ("gun", gunName), ("pct", $"{share * 100f:0}")),
                $"cwpammofor{turret.ID}", 15f);
            return true;
        }

        /// <summary>The active runner has the box in hand. Speak once, to the current human gunner if present.</summary>
        private static bool TellGood(Character runner, Item turret, string gunName) =>
            PlayerAt(turret) is Character p
                ? Speech.Tell(runner, p, Word.Gun, Topic.Ammo,
                    Lines.Get("partner.ammo.good", "[player]，這個值得！我把好彈送去[gun]，你繼續打！", ("player", p.DisplayName), ("gun", gunName)), $"cwpgoodfor{turret.ID}", 300f)
                : Speech.Say(runner, Talk.Report, Topic.Ammo, Lines.Get("combat.ammo.good", "這個值得！我把好彈送去[gun]！", ("gun", gunName)), "cwpgoodrounds", 300f, fresh: true);

        /// <summary>Nothing left aboard for the player's gun: said once, with the gun he could use instead when there is one.</summary>
        private static void TellNoAmmo(Gunnery.Gun g, string key)
        {
            if (toldEmpty.Contains(key) || PlayerAt(g.Item) is not Character p || !Speech.MayTell(p, Word.Gun, GameClock.Now) || Speech.VoiceFor(p) is not Character voice) { return; }
            Gunnery.Gun other = null;
            if (Gunnery.Lead is Character enemy && FieldsOfFire.Other(g, enemy, enemy.WorldPosition, out var gunner) is Gunnery.Gun free && gunner == null) { other = free; }
            string text = other != null
                ? Lines.Get("partner.ammo.other", "[player]，[gun]沒有備彈了。[other]還有彈、打得到，現在沒人坐。", ("player", p.DisplayName), ("gun", g.Name), ("other", other.Name))
                : IsEmpty(g.Item) ? Lines.Get("partner.ammo.dry", "[player]，[gun]打空了，船上也沒有備彈，這座不用守了。", ("player", p.DisplayName), ("gun", g.Name))
                : Lines.Get("partner.ammo.none", "[player]，[gun]的備彈用完了，剩下的省著打。", ("player", p.DisplayName), ("gun", g.Name));
            if (Speech.Tell(voice, p, Word.Gun, Topic.Ammo, text, $"cwpnoammo{g.Item.ID}", 60f)) { toldEmpty.Add(key); }
        }
    }
}
