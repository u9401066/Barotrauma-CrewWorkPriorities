using Barotrauma;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What is short, for the crew and cwp_status.</summary>
    internal static partial class AmmoStock
    {
        private static string KindText(Kind k)
        {
            string partial = k.Partial > 1 ? $"，其中 {k.Partial} 箱沒滿" : "";
            string good = k.Stored.Count(b => PreciousRounds.Saved(k.Loaders[0], b.Prefab)) is int n && n > 0 ? $"，另外留著好彈 {n} 箱" : "";
            return $"{k.Name} 裝填 {k.LoadedShare:0.#}/{k.Slots}｜備用 {k.StoredShare:0.#} 箱（目標 {k.Target:0.#}{partial}）{good}";
        }

        /// <summary>The stock in the console when it changes (at most every <see cref="LedgerInterval"/> s).</summary>
        private static void Ledger(double now)
        {
            if (kinds.Count == 0 || now - lastLedgerAt < LedgerInterval) { return; }
            string text = $"{string.Join("；", kinds.Select(KindText))}｜空箱 {empties.Count}";
            if (text == lastLedger) { return; }
            lastLedger = text;
            lastLedgerAt = now;
            Log($"[CWP 彈藥庫存] {text}", Color.LightBlue);
        }

        /// <summary>The current turret ammo shortages (null when none), for the readiness check.</summary>
        internal static string ShortageText { get => Mine.ShortageText; private set => Mine.ShortageText = value; }

        /// <summary>
        /// Kinds below their reserve that can't be made right now; radioed once per stay at an outpost (unless the
        /// readiness check is on: it says them together with everything else).
        /// </summary>
        private static void Shortages(double now)
        {
            var shorts = kinds.Where(k => k.StoredShare + 0.5f <= k.Target && k.Missing != null).ToList();
            bool atOutpost = WorldState.Holds(Cond.Outpost);
            if (!atOutpost) { outpostNoted = false; }
            if (shorts.Count == 0)
            {
                ShortageText = null;
                return;
            }
            string text = string.Join("；", shorts.Select(k => $"{k.Name} 備用只剩 {k.StoredShare:0.#} 箱（目標 {k.Target:0.#}，{k.Missing}）"));
            ShortageText = text;
            if (now - lastShortNote >= ShortNoteInterval)
            {
                lastShortNote = now;
                Log($"[CWP 彈藥庫存] 不足：{text}", Color.Orange);
            }
            if (atOutpost && !outpostNoted && !Readiness.Settings.Enabled)
            {
                outpostNoted = true;
                var speaker = Speaker();
                Speech.Say(speaker, Talk.Report, Topic.AmmoStock, $"靠港了，記得補砲彈：{text}", "cwpammostock", 300f, delay: 2f);
            }
        }

        /// <summary>2.27.0: the crew fills up the boxes of this kind of loader itself, as far as known (at the last try nothing was lacking for one).</summary>
        internal static bool Makes(ItemPrefab loader) =>
            Settings.Enabled && Settings.Make != "off" && kinds.Exists(k => k.Key == loader.Identifier && k.Missing == null);

        private static Character Speaker() =>
            Character.CharacterList
                .Where(c => Config.IsManagedBot(c) && WorldState.IsAvailable(c) && c.CanSpeak)
                .OrderByDescending(c => c.Info?.Job?.Prefab.Identifier == "captain")
                .FirstOrDefault();

        public static string Summary()
        {
            if (!Settings.Enabled || kinds.Count == 0) { return ""; }
            string working = job == null ? "" : $"｜進行中：{job.Bot.Name} {job.What}";
            string making = running == null ? "" : $"｜{running.Fab.Item.Name} 正在做 {running.Recipe.TargetItem.Name.Value}";
            string missing = string.Join("", kinds.Where(k => k.Missing != null).Select(k => $"｜{k.Name}：{k.Missing}"));
            return $"彈藥庫存：{string.Join("；", kinds.Select(KindText))}｜空箱 {empties.Count}{working}{making}{missing}";
        }

        private static void Log(string message, Color color) => CrewWorkPriorities.Log.Line(message, color);
    }
}
