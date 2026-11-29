using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Development harness, inert unless LocalMods/CrewWorkPriorities/devtest.flag exists (delete it for normal play).
    /// A dedicated server ignores redirected console input, so commands come from devtest_cmd.txt in the same folder
    /// (one per line, read once a second, then deleted): "cwp:..." runs a CWP check or scenario, anything else goes to
    /// the server console (gamemode, startgame, spawnitem...). Output: "[CWP 測試]" lines.
    /// </summary>
    internal static class DevTest
    {
        private const string Dir = "LocalMods/CrewWorkPriorities";
        private static string Flag => Path.Combine(Dir, "devtest.flag");
        private static string CmdFile => Path.Combine(Dir, "devtest_cmd.txt");
        private static double next;
        private static readonly List<(double At, string Name, Action Act)> scheduled = new List<(double, string, Action)>();
        private static int pass, fail;

        public static void Init()
        {
            if (!File.Exists(Flag)) { return; }
            GameMain.LuaCs.Hook.Add("think", "cwp.devtest", (object[] args) =>
            {
                Think();
                return null;
            });
            Log("開發測試通道已啟用（devtest.flag 存在；正式遊玩請刪掉）");
        }

        private static void Log(string text, Color? color = null) => DebugConsole.NewMessage($"[CWP 測試] {text}", color ?? Color.Cyan);

        private static void Think()
        {
            // A dedicated server with nobody connected counts "the whole crew down" and ends the round after 120 s.
#if SERVER
            if (GameMain.Server != null && GameMain.GameSession?.IsRunning == true) { GameMain.Server.EndRoundTimer = 0f; }
#endif
            double now = Timing.TotalTime;
            for (int i = scheduled.Count - 1; i >= 0; i--)
            {
                if (scheduled[i].At > now) { continue; }
                var (_, name, act) = scheduled[i];
                scheduled.RemoveAt(i);
                try { act(); }
                catch (Exception e) { Log($"{name} 例外：{e}", Color.Red); }
            }
            if (now < next) { return; }
            next = now + 1.0;
            if (!File.Exists(CmdFile)) { return; }
            string[] lines;
            try
            {
                lines = File.ReadAllLines(CmdFile);
                File.Delete(CmdFile);
            }
            catch { return; }
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) { continue; }
                Log($"> {line}");
                try
                {
                    if (line.StartsWith("cwp:")) { Run(line.Substring(4).Trim()); }
                    else { DebugConsole.ExecuteCommand(line); }
                }
                catch (Exception e) { Log($"{line} 例外：{e}", Color.Red); }
            }
        }

        private static void After(double seconds, string name, Action act) => scheduled.Add((Timing.TotalTime + seconds, name, act));

        private static void Run(string command)
        {
            var parts = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (parts.Length > 0 ? parts[0] : "")
            {
                case "selftest": SelfTest(); break;
                case "bots": Log(Bots()); break;
                case "inv": Log(Inventories()); break;
                case "status": Log(Reports.Status()); break;
                case "ready": Log(Readiness.Report()); break;
                case "perf": Log(Perf.Report()); break;
                case "cpu": CpuTest(parts.Length > 1 && int.TryParse(parts[1], out int span) ? span : 40); break;
                case "storage": Log(Storage.Report()); break;
                case "orders": Log(Orders(parts.Length > 1 ? string.Join(" ", parts.Skip(1)) : "")); break;
                case "arms": Log(Arms(parts.Length > 1 ? string.Join(" ", parts.Skip(1)) : "")); break;
                case "watch":
                    int seconds = parts.Length > 1 && int.TryParse(parts[1], out int s) ? s : 60;
                    for (int t = 10; t <= seconds; t += 10) { After(t, "watch", () => Log(Bots())); }
                    break;
                case "scenario": Scenario(parts.Length > 1 ? parts[1] : "", parts); break;
                case "quiet": QuietTest(); break;
                case "shelves": Log(Shelves()); break;
                default: Log($"不認得 cwp:{command}", Color.Orange); break;
            }
        }

        /// <summary>
        /// Every bot says vanilla's quiet lines (fireturret, killedtarget with a different target each) and one that isn't
        /// on the list (outofammo): the quiet ones should go out once for the crew, the other one from everyone.
        /// The lines that get through show up as chat lines in the server output.
        /// </summary>
        private static void QuietTest()
        {
            var bots = Character.CharacterList.Where(c => Speech.CanSpeak(c)).Take(4).ToList();
            if (bots.Count < 2)
            {
                Log("quiet：要至少 2 個能說話的 bot", Color.Orange);
                return;
            }
            string before = Speech.Summary();
            int i = 0;
            foreach (var bot in bots)
            {
                i++;
                bot.Speak($"（測試 {i}）開火！", null, 0f, "fireturret".ToIdentifier(), 0f);
                bot.Speak($"（測試 {i}）目標已死", null, 0f, $"killedtarget{9000 + i}".ToIdentifier(), 0f);
                bot.Speak($"（測試 {i}）沒彈藥了", null, 0f, "outofammo".ToIdentifier(), 0f);
            }
            Log($"quiet：{bots.Count} 個 bot 各說 fireturret、killedtarget、outofammo 一次；預期 fireturret 與 killedtarget 各只出現 1 句，" +
                $"outofammo {bots.Count} 句（不在清單）｜之前：{before}");
            After(3, "quiet", () => Log($"quiet 之後：{Speech.Summary()}"));
        }

        /// <summary>
        /// The whole server process with CWP on and off in turns (CPU time per second of game time): what all its patches
        /// cost together, not only the timed ones.
        /// </summary>
        private static void CpuTest(int seconds)
        {
            var process = System.Diagnostics.Process.GetCurrentProcess();
            TimeSpan cpu = default;
            double wall = 0;
            var on = new List<double>();
            var off = new List<double>();
            bool enabled = Config.Enabled;
            int rounds = 6;
            void Mark()
            {
                process.Refresh();
                cpu = process.TotalProcessorTime;
                wall = System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
            }
            for (int i = 0; i < rounds; i++)
            {
                int n = i;
                After(1 + n * seconds, "cpu", () =>
                {
                    if (n > 0)
                    {
                        process.Refresh();
                        double took = (process.TotalProcessorTime - cpu).TotalMilliseconds / (System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency - wall);
                        (Config.Enabled ? on : off).Add(took);
                    }
                    Config.Enabled = n % 2 == 0;
                    Mark();
                });
            }
            After(1 + rounds * seconds, "cpu end", () =>
            {
                process.Refresh();
                double took = (process.TotalProcessorTime - cpu).TotalMilliseconds / (System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency - wall);
                (Config.Enabled ? on : off).Add(took);
                Config.Enabled = enabled;
                Log($"cpu 結果（伺服器整個程序，每秒 CPU 毫秒）：開 CWP {on.Average():0.0}（{string.Join("、", on.Select(x => $"{x:0}"))}）｜關 CWP {off.Average():0.0}（{string.Join("、", off.Select(x => $"{x:0}"))}）｜差 {on.Average() - off.Average():0.0} 毫秒");
            });
            Log($"cpu：開、關 CWP 輪流各 {seconds} 秒，共 {rounds} 段");
        }

        /// <summary>Crate shelves of our sub, the crates on them and whether storage counts them as cabinets.</summary>
        private static string Shelves()
        {
            var sb = new StringBuilder("貨架：");
            int shelves = 0, crates = 0, stored = 0;
            foreach (var shelf in Item.ItemList.Where(i => !i.Removed && WorldState.IsCrewSub(i.Submarine) && i.ParentInventory == null &&
                i.GetComponent<ItemContainer>() is ItemContainer c && c.ItemsUseInventoryPlacement && !c.HideItems && Storage.IsStorageLike(i)))
            {
                shelves++;
                var inside = shelf.OwnInventory.AllItems.ToList();
                sb.Append($"\n  {shelf.Name} @ {Storage.HullName(shelf.CurrentHull)}（{inside.Count}/{shelf.GetComponent<ItemContainer>().Capacity}）：");
                foreach (var crate in inside)
                {
                    crates++;
                    bool box = Storage.IsStorage(crate);
                    if (box) { stored++; }
                    sb.Append($"{crate.Name}{(box ? "［收納櫃］" : "")}（{crate.OwnInventory?.AllItems.Count() ?? 0} 件） ");
                }
            }
            sb.Append($"\n  共 {shelves} 個貨架、{crates} 個箱子，其中 {stored} 個算收納櫃");
            return sb.ToString();
        }

        // ---------------- checks without a round (real prefabs: vanilla and every enabled mod) ----------------

        private static void Check(string name, bool ok, string detail = "")
        {
            if (ok) { pass++; } else { fail++; }
            Log($"{(ok ? "通過" : "失敗")}：{name}{(detail.Length > 0 ? $"（{detail}）" : "")}", ok ? Color.LightGreen : Color.Red);
        }

        private static void SelfTest()
        {
            pass = fail = 0;
            // Zone of what an item is for (2.6 put nearly everything into the armory).
            var expected = new (string Id, Zone Zone)[]
            {
                ("weldingfueltank", Zone.Workshop), ("weldingtool", Zone.Workshop), ("plasmacutter", Zone.Workshop),
                ("wrench", Zone.Workshop), ("screwdriver", Zone.Workshop), ("iron", Zone.Workshop), ("steel", Zone.Workshop),
                ("batterycell", Zone.Engineering), ("fulguriumbatterycell", Zone.Engineering), ("fuelrod", Zone.Engineering),
                ("smg", Zone.Armory), ("smgmagazine", Zone.Armory), ("revolver", Zone.Armory), ("shotgun", Zone.Armory),
                ("antibleeding1", Zone.Medical), ("antidama1", Zone.Medical), ("antibiotics", Zone.Medical),
                ("divingsuit", Zone.Airlock), ("divingmask", Zone.Airlock), ("oxygentank", Zone.Airlock),
            };
            foreach (var (id, zone) in expected)
            {
                if (!ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out ItemPrefab prefab)) { Log($"略過 {id}（沒有這個物品）", Color.Orange); continue; }
                var got = Storage.ZoneOf(prefab);
                Check($"分區 {prefab.Name.Value}[{id}] → {Storage.Name(zone)}", got == zone, $"得到 {Storage.Name(got)}");
            }
            var counts = ItemPrefab.Prefabs.GroupBy(p => Storage.ZoneOf(p)).ToDictionary(g => g.Key, g => g.Count());
            int total = counts.Values.Sum();
            Log("各區物品數：" + string.Join("、", counts.OrderBy(p => (int)p.Key).Select(p => $"{Storage.Name(p.Key)} {p.Value}")));
            counts.TryGetValue(Zone.Armory, out int armory);
            Check("軍械不超過全部物品四成", armory < total * 0.4, $"{armory}/{total}");

            // Refill tags on the vanilla prefabs.
            bool Tagged(string id, string tag) => ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out ItemPrefab p) && p.Tags.Contains(tag.ToIdentifier());
            Check("氧氣瓶可充氣（refillableoxygensource）", Tagged("oxygentank", "refillableoxygensource"));
            Check("電池可充電（mobilebattery）", Tagged("batterycell", "mobilebattery"));
            Check("氧氣瓶架是充氣處", Tagged("oxygentankshelf", "oxygentankrefiller"));
            Check("充電座是充電處", Tagged("chargingdock", "batterycellrecharger"));

            // Readiness substitutes: what counts as a painkiller / bleeding treatment.
            foreach (var (label, items, treats) in new[] { ("止痛", "antidama1,antidama2", "damage"), ("止血", "antibleeding1", "bleeding") })
            {
                var entry = new CarryEntry { Items = Config.SplitIds(items).ToArray(), Treats = Config.SplitIds(treats).ToArray() };
                var names = entry.Equivalents.OrderByDescending(p => p.Value).Select(p => ItemPrefab.Prefabs.TryGet(p.Key, out ItemPrefab ip) ? ip.Name.Value : p.Key.Value).ToList();
                Check($"整備「{label}」認得列出的藥和替代品", entry.Equivalents.Count >= 2, $"{names.Count} 種：{string.Join("、", names.Take(12))}");
            }

            // Pockets: a syringe and a wrench are packable (they have melee components), a real gun is not.
            Check("扳手不算武器（可收進工具帶）", ItemPrefab.Prefabs.TryGet("wrench".ToIdentifier(), out ItemPrefab wrench) && !(Weapons.Get(wrench).IsWeapon && ItemCatalog.Of(wrench)?.ToolTags.Count == 0),
                $"IsWeapon={Weapons.Get(wrench)?.IsWeapon} tools={ItemCatalog.Of(wrench)?.ToolTags.Count}");
            Check("衝鋒槍是武器（留在手邊）", ItemPrefab.Prefabs.TryGet("smg".ToIdentifier(), out ItemPrefab smg) && Weapons.Get(smg).IsWeapon);

            // Weapon ammo read like vanilla's RelatedItem (tags= too); an attachment slot (flashlight) is never ammo.
            // Glowing rounds (flares, glowing harpoons) are real ammo; an attachment lamp is not: guessed ammo never includes a lamp.
            var lamps = ItemPrefab.Prefabs.Where(p => p.ConfigElement?.Element?.Elements().Any(e => e.Name.LocalName.Equals("LightComponent", StringComparison.OrdinalIgnoreCase)) == true).ToList();
            var lampGuess = Weapons.All().Where(w => w.IsWeapon && w.AmmoSource == "推測" && lamps.Any(l => Weapons.IsAmmoFor(l, w))).Select(w => w.Prefab.Identifier.Value).ToList();
            Check("推測出的彈藥不含會發光的配件", lampGuess.Count == 0, string.Join(",", lampGuess.Take(10)));
            if (ItemPrefab.Prefabs.TryGet("flashlight".ToIdentifier(), out ItemPrefab flashlight))
            {
                var users = Weapons.All().Where(w => w.IsWeapon && Weapons.IsAmmoFor(flashlight, w)).Select(w => w.Prefab.Identifier.Value).ToList();
                Check("沒有武器把手電筒當彈藥", users.Count == 0, string.Join(",", users.Take(10)));
                Check("手電筒不歸軍械", Storage.ZoneOf(flashlight) != Zone.Armory, $"得到 {Storage.Name(Storage.ZoneOf(flashlight))}");
            }
            if (ItemPrefab.Prefabs.TryGet("scp_ump45".ToIdentifier(), out ItemPrefab ump))
            {
                var info = Weapons.Get(ump);
                Check("模組槍的彈藥讀得到 tags=（Coalition Heavy SMG）", info.AmmoSource == "需求" && info.Ammo.Contains("45ammo".ToIdentifier()) && (flashlight == null || !Weapons.IsAmmoFor(flashlight, info)),
                    $"{string.Join(",", info.Ammo)}（{info.AmmoSource}）");
            }
            var guessed = Weapons.All().Count(w => w.IsWeapon && w.Ranged && w.AmmoSource == "推測");
            Log($"遠程武器彈藥來源：需求 {Weapons.All().Count(w => w.IsWeapon && w.Ranged && w.AmmoSource == "需求")}、推測 {guessed}、無 {Weapons.All().Count(w => w.IsWeapon && w.Ranged && w.Ammo.Length == 0)}");

            // With a round: the loaded sub.
            var sub = Submarine.MainSub;
            if (sub != null)
            {
                var reactors = Item.ItemList.Where(i => i.Submarine == sub && i.GetComponent<Reactor>() != null).ToList();
                int decor = reactors.Count(WorldState.IsDecor);
                Check("潛艇有真的反應爐", reactors.Count - decor >= 1, $"反應爐 {reactors.Count} 個，裝飾 {decor} 個");
                string ready = Readiness.Report();
                Check("整備清單不報裝飾反應爐", ready.Split('\n').Count(l => l.Contains("爐內燃料")) == reactors.Count - decor, ready.Split('\n').FirstOrDefault(l => l.Contains("爐內燃料")) ?? "");
            }
            Log($"自我測試：通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
        }

        // ---------------- round scenarios ----------------

        private static IEnumerable<Character> ManagedBots() => Character.CharacterList.Where(c => Config.IsManagedBot(c) && c.CurrentHull != null);

        private static string Bots()
        {
            var sb = new StringBuilder("船員：");
            foreach (var c in ManagedBots())
            {
                var ai = (HumanAIController)c.AIController;
                var current = ai.ObjectiveManager.CurrentObjective;
                string what = current == null ? "無" : Managed.TryGet(current, out var info) ? info.Describe() : current.Identifier.Value;
                var suit = c.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear);
                sb.Append($"\n  {c.Name}[{c.Info?.Job?.Prefab.Identifier}] @{c.CurrentHull?.DisplayName?.Value} 做 {what} p={current?.Priority:0}" +
                    $"｜命令 {ai.ObjectiveManager.CurrentOrders.Count}｜{(suit != null ? $"穿著 {suit.Name}（氧氣 {suit.OwnInventory?.AllItems.Where(i => i.HasTag(Tags.OxygenSource)).Select(i => i.ConditionPercentage).DefaultIfEmpty(0).Max():0}%）" : "沒穿潛水衣")}");
            }
            return sb.ToString();
        }

        /// <summary>A bot's orders and objectives with their state (name: any part of it; empty: every bot, aboard or not).</summary>
        private static string Orders(string name)
        {
            var sb = new StringBuilder("指令與工作：");
            foreach (var c in Character.CharacterList.Where(c => Config.IsManagedBot(c) && (name.Length == 0 || c.Name.Contains(name))))
            {
                var m = ((HumanAIController)c.AIController).ObjectiveManager;
                sb.Append($"\n  {c.Name} @{(c.CurrentHull?.DisplayName?.Value ?? "船外")} sub={c.Submarine?.Info?.Name ?? "無"}｜目前 {m.CurrentObjective?.Identifier.Value ?? "無"} p={m.CurrentObjective?.Priority:0.#}｜強制 {m.ForcedOrder?.Identifier.Value ?? "無"}");
                foreach (var o in m.CurrentOrders)
                {
                    var ob = o?.Objective;
                    sb.Append($"\n    命令 {o?.Identifier.Value}（手動優先 {o?.ManualPriority}）→ {ob?.GetType().Name ?? "沒有目標"} p={ob?.Priority:0.#} 放棄={ob?.Abandon} 完成={ob?.IsCompleted}");
                }
                foreach (var o in m.Objectives.Where(o => o.Priority > 0f)) { sb.Append($"\n    工作 {o.Identifier.Value} p={o.Priority:0.#}"); }
            }
            return sb.ToString();
        }

        /// <summary>The loose weapons aboard as a bot ranks them (boarding value with its &lt;Arm&gt;, rounds it could have).</summary>
        private static string Arms(string name)
        {
            var bot = ManagedBots().FirstOrDefault(c => name.Length == 0 || c.Name.Contains(name));
            var arm = bot == null ? null : Config.GetProfile(bot)?.Arm;
            if (bot == null || arm == null) { return "沒有這個 bot 或它沒有 <Arm>"; }
            var sb = new StringBuilder($"武器評分（{bot.Name}，順位 {arm.Rank}，ammo {arm.Ammo}）：");
            var held = Armory.BestHeld(bot, arm, out float heldScore);
            sb.Append($"\n  身上：{held?.Name ?? "無"}（{heldScore:0.#}）｜{Sidearm.Summary()}");
            var rows = Item.ItemList.Where(Armory.IsLoose)
                .Select(i => (Item: i, Info: Weapons.Get(i), Score: Armory.Rated(arm, i, bot, arm.Ammo, canFetch: true)))
                .OrderByDescending(r => r.Score ?? -1f).Take(12);
            foreach (var (item, info, score) in rows)
            {
                float rounds = Armory.Rounds(item, bot, info, canFetch: true);
                sb.Append($"\n  {item.Name}[{item.Prefab.Identifier}] 排名 {info.Score:0}｜{(info.Ammo.Length == 0 ? "不用彈藥" : $"彈藥 {rounds:0.##} 份（槍裡 {Armory.LoadedAmmo(item, info):0.##}）")}" +
                    $"｜評分 {(score is float s ? s.ToString("0.#") : "沒用（空槍又沒彈藥）")}{(Armory.IsLocked(item, bot) ? "｜上鎖" : "")}");
            }
            return sb.ToString();
        }

        private static string Inventories()
        {
            var sb = new StringBuilder("身上物品：");
            foreach (var c in ManagedBots())
            {
                var inv = c.Inventory;
                int free = Enumerable.Range(0, inv.Capacity).Count(i => inv.SlotTypes[i] == InvSlotType.Any && inv.GetItemAt(i) == null);
                sb.Append($"\n  {c.Name}（背包空位 {free}）：");
                for (int i = 0; i < inv.Capacity; i++)
                {
                    var items = inv.GetItemsAt(i).ToList();
                    if (items.Count == 0) { continue; }
                    var first = items[0];
                    string inside = first.OwnInventory != null && first.OwnInventory.AllItems.Any()
                        ? $"［{string.Join("、", first.OwnInventory.AllItems.GroupBy(x => x.Name).Select(g => g.Count() > 1 ? $"{g.Key}×{g.Count()}" : g.Key))}］" : "";
                    sb.Append($"{inv.SlotTypes[i]}:{first.Name}{(items.Count > 1 ? $"×{items.Count}" : "")}{inside} ");
                }
            }
            return sb.ToString();
        }

        private static bool Prefab(string id, out ItemPrefab prefab)
        {
            if (ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out prefab)) { return true; }
            Log($"沒有物品 {id}", Color.Orange);
            return false;
        }

        /// <summary>A storage cabinet of ours anyone may open, with room, not a refiller.</summary>
        private static Item OpenCabinet(Func<Item, bool> extra = null) => Item.ItemList
            .Where(i => Storage.IsStorage(i) && i.Submarine == Submarine.MainSub && !i.HasTag("securecontainer".ToIdentifier()) &&
                !Storage.IsRefiller(i, false) && !Storage.IsRefiller(i, true) && i.OwnInventory != null &&
                Enumerable.Range(0, i.OwnInventory.Capacity).Any(s => i.OwnInventory.GetItemAt(s) == null) && (extra?.Invoke(i) ?? true))
            .OrderBy(i => i.ID).FirstOrDefault();

        private static void Scenario(string name, string[] parts)
        {
            if (Submarine.MainSub == null) { Log("沒有進行中的回合", Color.Orange); return; }
            var spawner = Entity.Spawner;
            switch (name)
            {
                case "suit":
                {
                    // Ordered to prepare for an expedition, suited up, then called off ("算了"): the suit must go back.
                    var bot = ManagedBots().FirstOrDefault(c => c.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear) == null);
                    // A suit out of a locker (as when it's really put on), so a locker has room for it again.
                    var lockerSuit = Item.ItemList.FirstOrDefault(i => i.HasTag(Tags.HeavyDivingGear) && i.Container != null && i.Container.HasTag("divingsuitcontainer".ToIdentifier()) && i.Submarine == Submarine.MainSub);
                    if (bot == null || lockerSuit == null) { Log("沒有可用的 bot 或櫃子裡沒有潛水衣", Color.Orange); return; }
                    var from = lockerSuit.Container;
                    {
                        var suit = lockerSuit;
                        bool worn = bot.Inventory.TryPutItem(suit, bot, new List<InvSlotType> { InvSlotType.OuterClothes });
                        Log($"情境 suit：從 {from.Name} @ {from.CurrentHull?.DisplayName?.Value} 拿出 {suit.Name}");
                        // As in play: CWP's chores keep vanilla's own unequip from ever running, so only CWP can take it off.
                        DivingGear.TestBlockVanilla = bot;
                        var order = new Order(OrderPrefab.Prefabs["prepareforexpedition".ToIdentifier()], null, null, null);
                        bot.SetOrder(order, isNewOrder: true, speak: false);
                        Log($"情境 suit：{bot.Name} 穿上 {suit.Name}（{(worn ? "已穿" : "沒穿上")}），下令準備出艙；15 秒後取消");
                        After(15, "suit dismiss", () =>
                        {
                            bot.SetOrder(order.GetDismissal(), isNewOrder: true, speak: false);
                            Log($"情境 suit：取消 {bot.Name} 的出艙命令（剩 {((HumanAIController)bot.AIController).ObjectiveManager.CurrentOrders.Count} 道命令）");
                        });
                        for (int t = 25; t <= 150; t += 15)
                        {
                            int at = t;
                            After(t, "suit watch", () =>
                            {
                                var worn2 = bot.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear);
                                Log($"情境 suit +{at}s：{bot.Name} {(worn2 != null ? "還穿著潛水衣" : "已脫下")}；潛水衣在 {suit.Container?.Name ?? (suit.ParentInventory?.Owner as Character)?.Name ?? "地上"}" +
                                    $"{(suit.Container == from ? "（放回原來的櫃子）" : "")}｜CWP：{DivingGear.StowReason(bot) ?? "還沒判斷"}");
                                if (at >= 150) { DivingGear.TestBlockVanilla = null; }
                            });
                        }
                    }
                    break;
                }
                case "recharge":
                {
                    // A scooter with a nearly dead cell put away in a cabinet: someone swaps the cell, the old one goes to a dock.
                    var cabinet = OpenCabinet();
                    if (cabinet == null || !Prefab("underwaterscooter", out var scooterPrefab) || !Prefab("batterycell", out var cellPrefab)) { Log("沒有可用的櫃子", Color.Orange); return; }
                    spawner.AddItemToSpawnQueue(scooterPrefab, cabinet.OwnInventory, onSpawned: scooter =>
                    {
                        foreach (var old in scooter.OwnInventory.AllItems.ToList()) { Entity.Spawner.AddItemToRemoveQueue(old); }
                        spawner.AddItemToSpawnQueue(cellPrefab, scooter.OwnInventory, condition: 8f, onSpawned: cell =>
                            Log($"情境 recharge：{cabinet.Name} @ {cabinet.CurrentHull?.DisplayName?.Value} 放了 {scooter.Name}，電池剩 {cell.ConditionPercentage:0}%"));
                        for (int t = 30; t <= 240; t += 30)
                        {
                            int at = t;
                            After(t, "recharge watch", () =>
                            {
                                var cell = scooter.OwnInventory.AllItems.FirstOrDefault();
                                Log($"情境 recharge +{at}s：{scooter.Name} 的電池 {(cell == null ? "沒有" : $"{cell.ConditionPercentage:0}%")}｜{Recharge.Summary()}");
                            });
                        }
                    });
                    break;
                }
                case "refill":
                {
                    // A 20% tank and a 10% cell left in an ordinary cabinet: reshelving takes them to a shelf / dock.
                    var cabinet = OpenCabinet();
                    if (cabinet == null || !Prefab("oxygentank", out var tankPrefab) || !Prefab("batterycell", out var cellPrefab)) { Log("沒有可用的櫃子", Color.Orange); return; }
                    Item tank = null, cell = null;
                    spawner.AddItemToSpawnQueue(tankPrefab, cabinet.OwnInventory, condition: 20f, onSpawned: i => tank = i);
                    spawner.AddItemToSpawnQueue(cellPrefab, cabinet.OwnInventory, condition: 10f, onSpawned: i => cell = i);
                    Log($"情境 refill：{cabinet.Name} @ {cabinet.CurrentHull?.DisplayName?.Value} 放 20% 氧氣瓶、10% 電池");
                    for (int t = 30; t <= 300; t += 30)
                    {
                        int at = t;
                        After(t, "refill watch", () => Log($"情境 refill +{at}s：氧氣瓶在 {tank?.Container?.Name ?? "?"}（{tank?.ConditionPercentage:0}%）、電池在 {cell?.Container?.Name ?? "?"}（{cell?.ConditionPercentage:0}%）"));
                    }
                    break;
                }
                case "rotate":
                {
                    // Every charging dock full of charged cells, a dead one in a cabinet: one charged cell must make room.
                    var cabinet = OpenCabinet();
                    if (cabinet == null || !Prefab("batterycell", out var cellPrefab)) { Log("沒有可用的櫃子", Color.Orange); return; }
                    int added = 0;
                    foreach (var dock in Storage.Refillers(battery: true).ToList())
                    {
                        var inv = dock.OwnInventory;
                        if (inv == null) { continue; }
                        for (int s = 0; s < inv.Capacity; s++)
                        {
                            if (inv.GetItemAt(s) != null) { continue; }
                            spawner.AddItemToSpawnQueue(cellPrefab, inv, condition: 100f);
                            added++;
                        }
                    }
                    Item dead = null;
                    spawner.AddItemToSpawnQueue(cellPrefab, cabinet.OwnInventory, condition: 10f, onSpawned: i => dead = i);
                    Log($"情境 rotate：充電座補滿 {added} 顆充飽的電池；{cabinet.Name} @ {cabinet.CurrentHull?.DisplayName?.Value} 放一顆 10% 的");
                    for (int t = 30; t <= 300; t += 30)
                    {
                        int at = t;
                        After(t, "rotate watch", () => Log($"情境 rotate +{at}s：沒電的電池在 {dead?.Container?.Name ?? (dead?.ParentInventory?.Owner as Character)?.Name ?? "?"}（{dead?.ConditionPercentage:0}%）"));
                    }
                    break;
                }
                case "floor":
                {
                    // Things on the floor next to a bot: the cleanup puts each into its zone.
                    var bot = ManagedBots().FirstOrDefault();
                    if (bot == null) { return; }
                    foreach (var id in new[] { "weldingfueltank", "batterycell", "fuelrod", "iron", "smgmagazine", "antibleeding1", "wrench" })
                    {
                        if (Prefab(id, out var p)) { spawner.AddItemToSpawnQueue(p, bot.WorldPosition + new Vector2(Rand.Range(-60f, 60f), 0f)); }
                    }
                    Log($"情境 floor：在 {bot.Name} 旁邊（{bot.CurrentHull?.DisplayName?.Value}）丟了 7 樣東西");
                    break;
                }
                case "pockets":
                {
                    // A bot with a toolbelt and loose tools/medicine: they go into the belt.
                    var bot = ManagedBots().FirstOrDefault(c => c.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == null);
                    if (bot == null || !Prefab("toolbelt", out var belt)) { Log("每個 bot 都有背包欄的東西了", Color.Orange); return; }
                    spawner.AddItemToSpawnQueue(belt, bot.Inventory, slot: InvSlotType.Bag, onSpawned: b => Log($"情境 pockets：{bot.Name} 背上 {b.Name}（{bot.Inventory.GetItemInLimbSlot(InvSlotType.Bag)?.Name ?? "沒背上"}）"));
                    After(20, "pockets", () => Log(Inventories()));
                    break;
                }
                case "escortkit":
                {
                    // A new hire with every pocket full and no bag gets the escort order: no juggling through the hands, no loop.
                    var bots = ManagedBots().ToList();
                    if (bots.Count < 2 || !OrderPrefab.Prefabs.TryGet(Escort.OrderId, out OrderPrefab escortPrefab)) { Log("要兩個 bot 和陪同指令", Color.Orange); return; }
                    string role = parts.Length > 2 ? parts[2] : "guard";
                    var escort = bots.FirstOrDefault(c => c.Info?.Job?.Prefab.Identifier == "assistant".ToIdentifier()) ?? bots[0];
                    var charge = bots.First(c => c != escort);
                    var bag = escort.Inventory.GetItemInLimbSlot(InvSlotType.Bag);
                    if (bag != null) { bag.Drop(escort); Log($"情境 escortkit：{escort.Name} 卸下 {bag.Name}"); }
                    int free = Enumerable.Range(0, escort.Inventory.Capacity).Count(i => escort.Inventory.SlotTypes[i] == InvSlotType.Any && escort.Inventory.GetItemAt(i) == null);
                    if (Prefab("flashlight", out var junk))
                    {
                        for (int i = 0; i < free; i++) { spawner.AddItemToSpawnQueue(junk, escort.Inventory); }
                    }
                    if (role == "assist" && OpenCabinet() is Item cabinet && Prefab("toolbelt", out var belt))
                    {
                        spawner.AddItemToSpawnQueue(belt, cabinet.OwnInventory, onSpawned: b => Log($"情境 escortkit：{cabinet.Name} @ {cabinet.CurrentHull?.DisplayName?.Value} 放一條 {b.Name}"));
                    }
                    Log($"情境 escortkit：{escort.Name} 口袋空位 {free} 格塞滿手電筒；3 秒後由 {charge.Name} 下陪同指令（{role}）");
                    After(3, "escortkit order", () =>
                    {
                        var order = new Order(escortPrefab, null, null, null).WithOption(role.ToIdentifier()).WithOrderGiver(charge).WithManualPriority(CharacterInfo.HighestManualOrderPriority);
                        escort.SetOrder(order, isNewOrder: true, speak: false);
                        Log(Inventories());
                    });
                    for (int t = 15; t <= 150; t += 15)
                    {
                        int at = t;
                        After(t, "escortkit watch", () =>
                        {
                            var held = string.Join("、", escort.HeldItems.Where(h => h != null).Select(h => h.Name));
                            Log($"情境 escortkit +{at}s：{Escort.Of(escort)?.Status ?? "沒有陪同指令"}｜手上：{(held.Length > 0 ? held : "空")}");
                            if (at % 45 == 0) { Log(Inventories()); }
                        });
                    }
                    break;
                }
                case "trail":
                {
                    // A suited bot deep in a passage the sub can't be seen from, with the way it came recorded, ordered back.
                    var sub = Submarine.MainSub;
                    var bot = ManagedBots().FirstOrDefault(c => c.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear) == null);
                    var lockerSuit = Item.ItemList.FirstOrDefault(i => i.HasTag(Tags.HeavyDivingGear) && i.Container != null && i.Submarine == sub && i.OwnInventory?.AllItems.Any(t => t.HasTag(Tags.OxygenSource)) == true);
                    var exit = Hull.HullList.Where(h => h.Submarine == sub && Escort.IsExit(h)).OrderBy(h => h.WorldPosition.Y).FirstOrDefault();
                    if (bot == null || lockerSuit == null || exit == null) { Log("要一個沒穿潛水衣的 bot、櫃子裡有氧氣的潛水衣、一個出口房間", Color.Orange); return; }
                    bool Hidden(Vector2 a, Vector2 b) => Submarine.CheckVisibility(ConvertUnits.ToSimUnits(a), ConvertUnits.ToSimUnits(b), ignoreLevel: false, ignoreSubs: true, ignoreSensors: true) != null;
                    var level = WayPoint.WayPointList.Where(w => w.Submarine == null).ToList();
                    var start = level.OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, exit.WorldPosition)).FirstOrDefault();
                    if (start == null) { Log("關卡沒有路點", Color.Orange); return; }
                    var prev = new Dictionary<WayPoint, WayPoint> { [start] = null };
                    var length = new Dictionary<WayPoint, float> { [start] = 0f };
                    var queue = new Queue<WayPoint>();
                    queue.Enqueue(start);
                    WayPoint far = null;
                    while (queue.Count > 0)
                    {
                        var w = queue.Dequeue();
                        foreach (var e in w.linkedTo)
                        {
                            if (e is not WayPoint n || n.Submarine != null || prev.ContainsKey(n)) { continue; }
                            prev[n] = w;
                            length[n] = length[w] + Vector2.Distance(w.WorldPosition, n.WorldPosition);
                            if (length[n] > 40000f) { continue; }
                            queue.Enqueue(n);
                            // The nearest spot (along the waypoints) from which rock hides the sub, at least 15 m out.
                            if (length[n] > 1500f && Hidden(n.WorldPosition, exit.WorldPosition) && (far == null || length[n] < length[far])) { far = n; }
                        }
                    }
                    if (far == null) { Log($"沒有被岩壁擋住看不到船的路點（關卡路點 {level.Count} 個，走得到 {prev.Count} 個）", Color.Orange); return; }
                    var nodes = new List<Vector2>();
                    for (var w = far; w != null; w = prev[w]) { nodes.Add(w.WorldPosition); }
                    nodes.Reverse();
                    var route = new List<Vector2> { nodes[0] };
                    for (int i = 1; i < nodes.Count; i++)
                    {
                        Vector2 a = nodes[i - 1], b = nodes[i];
                        int steps = Math.Max(1, (int)(Vector2.Distance(a, b) / 100f));
                        for (int k = 1; k <= steps; k++) { route.Add(Vector2.Lerp(a, b, k / (float)steps)); }
                    }
                    bool suited = bot.Inventory.TryPutItem(lockerSuit, bot, new List<InvSlotType> { InvSlotType.OuterClothes });
                    Log($"情境 trail：{bot.Name} 穿上 {lockerSuit.Name}（{(suited ? "已穿" : "沒穿上")}），路線 {route.Count} 點、約 {length[far] / 100f:0} 公尺，終點看不到船");
                    After(2, "trail start", () =>
                    {
                        // The test is the way back, not the suit's depth rating: no crushing or drowning for this bot.
                        bot.GodMode = true;
                        Trail.TestRoute(bot, route);
                        bot.TeleportTo(route[route.Count - 1]);
                        Log($"情境 trail：{bot.Name} 傳送到路線終點（{(bot.CurrentHull == null ? "船外" : bot.CurrentHull.DisplayName.Value)}）");
                    });
                    // Once it is really out there (in the same frame vanilla still counts it aboard and the order completes at once).
                    After(4, "trail order", () =>
                    {
                        // As the command menu gives it: at the top manual priority (0 would rank below everything).
                        var order = new Order(OrderPrefab.Prefabs["return".ToIdentifier()], null, null, null).WithManualPriority(CharacterInfo.HighestManualOrderPriority);
                        bot.SetOrder(order, isNewOrder: true, speak: false);
                        Log($"情境 trail：下令 {bot.Name} 返回潛水艇（{(bot.CurrentHull == null ? "在船外" : $"在 {bot.CurrentHull.DisplayName.Value}")}）");
                        Log(Orders(bot.Name));
                    });
                    After(5, "trail orders", () => Log(Orders(bot.Name)));
                    After(15, "trail orders", () => Log(Orders(bot.Name)));
                    for (int t = 10; t <= 300; t += 10)
                    {
                        int at = t;
                        After(t, "trail watch", () =>
                        {
                            var current = ((HumanAIController)bot.AIController).ObjectiveManager.CurrentObjective;
                            Log($"情境 trail +{at}s：{bot.Name} {(bot.CurrentHull != null ? $"在船內 {bot.CurrentHull.DisplayName.Value}" : $"在船外，離出口 {Vector2.Distance(bot.WorldPosition, exit.WorldPosition) / 100f:0} 公尺")}" +
                                $"｜{(bot.IsDead ? "死亡" : $"氧氣 {bot.Oxygen:0}")}｜做 {current?.Identifier.Value ?? "無"}｜{Trail.TestState(bot)}");
                            if (at >= 300 || bot.CurrentHull != null) { bot.GodMode = false; }
                        });
                    }
                    break;
                }
                case "floor2":
                {
                    // A duffel bag with things in it and a modded item without a preferred container on the floor.
                    var bot = ManagedBots().FirstOrDefault();
                    if (bot == null || !Prefab("duffelbag", out var duffel)) { return; }
                    var plain = ItemPrefab.Prefabs.Where(p => !p.PreferredContainers.Any() && p.Tags.Contains("smallitem".ToIdentifier()) && p.ConfigElement?.Element != null &&
                            p.ConfigElement.Element.Elements().Any(e => e.Name.LocalName.Equals("Holdable", StringComparison.OrdinalIgnoreCase) || e.Name.LocalName.Equals("Pickable", StringComparison.OrdinalIgnoreCase)) &&
                            !Weapons.Get(p).WeaponLike && ItemCatalog.Of(p)?.TurretAmmo != true && !p.HideInMenus)
                        .OrderBy(p => p.Identifier.Value).Take(2).ToList();
                    Vector2 at = bot.WorldPosition;
                    spawner.AddItemToSpawnQueue(duffel, at + new Vector2(40f, 0f), onSpawned: bag =>
                    {
                        foreach (var id in new[] { "wrench", "antibleeding1", "batterycell" })
                        {
                            if (Prefab(id, out var p)) { Entity.Spawner.AddItemToSpawnQueue(p, bag.OwnInventory); }
                        }
                        Log($"情境 floor2：{bot.CurrentHull?.DisplayName?.Value} 地上放 {bag.Name}（裡面 扳手、繃帶、電池）");
                    });
                    foreach (var p in plain) { spawner.AddItemToSpawnQueue(p, at + new Vector2(-50f, 0f)); }
                    Log($"情境 floor2：再丟沒有指定收納櫃的 {string.Join("、", plain.Select(p => $"{p.Name.Value}[{p.Identifier}]"))}");
                    for (int t = 30; t <= 240; t += 30)
                    {
                        int sec = t;
                        After(t, "floor2 watch", () => Log($"情境 floor2 +{sec}s：{FloorSweep.Summary()}"));
                    }
                    break;
                }
                case "escortout":
                {
                    // The player suits up and goes out first; the escort, aboard without a suit, has to get one and follow.
                    // "flood": the exit room fills with water as when the player opened the outer hatch.
                    var sub = Submarine.MainSub;
                    var bots = ManagedBots().ToList();
                    if (bots.Count < 2 || !OrderPrefab.Prefabs.TryGet(Escort.OrderId, out OrderPrefab escortPrefab)) { Log("要兩個 bot 和陪同指令", Color.Orange); return; }
                    var escort = bots.FirstOrDefault(c => c.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear) == null && c.Info?.Job?.Prefab.Identifier == "assistant".ToIdentifier())
                        ?? bots.FirstOrDefault(c => c.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear) == null);
                    var charge = bots.FirstOrDefault(c => c != escort);
                    var lockerSuit = Item.ItemList.FirstOrDefault(i => i.HasTag(Tags.HeavyDivingGear) && i.Container != null && i.Submarine == sub && i.OwnInventory?.AllItems.Any(t => t.HasTag(Tags.OxygenSource)) == true);
                    var exit = Hull.HullList.Where(h => h.Submarine == sub && Escort.IsExit(h)).OrderBy(h => h.WorldPosition.Y).FirstOrDefault();
                    if (escort == null || charge == null || exit == null) { Log("要一個沒穿潛水衣的 bot、另一個 bot 和一個出口房間", Color.Orange); return; }
                    // Out in open water: not a level waypoint the sub happens to sit on (that is inside a hull).
                    var spot = WayPoint.WayPointList.Where(w => w.Submarine == null && Hull.FindHull(w.WorldPosition, null, useWorldCoordinates: true) == null &&
                            Vector2.Distance(w.WorldPosition, sub.WorldPosition) > Math.Max(sub.Borders.Width, sub.Borders.Height) / 2f + 150f &&
                            Vector2.Distance(w.WorldPosition, exit.WorldPosition) > 600f)
                        .OrderBy(w => Math.Abs(Vector2.Distance(w.WorldPosition, exit.WorldPosition) - 1000f)).FirstOrDefault();
                    if (spot == null) { Log("關卡沒有路點", Color.Orange); return; }
                    if (charge.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear) == null && lockerSuit != null)
                    {
                        charge.Inventory.TryPutItem(lockerSuit, charge, new List<InvSlotType> { InvSlotType.OuterClothes });
                    }
                    bool flood = parts.Length > 2 && parts[2] == "flood";
                    Log($"情境 escortout：{charge.Name}（陪同對象，{(charge.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear) != null ? "穿好潛水衣" : "沒潛水衣")}）先出去到 {spot.WorldPosition}（離 {Storage.HullName(exit)} {Vector2.Distance(spot.WorldPosition, exit.WorldPosition) / 100f:0} 公尺）；" +
                        $"{escort.Name} 沒穿潛水衣，3 秒後接到陪同（助手）{(flood ? "；出口房間灌滿水" : "")}");
                    charge.GodMode = true;
                    // Stays put like a player waiting out there (its own AI would swim back in).
                    if (charge.AIController != null) { charge.AIController.Enabled = false; }
                    Vector2 hold = spot.WorldPosition;
                    charge.TeleportTo(hold);
                    if (flood) { exit.WaterVolume = exit.Volume; }
                    After(3, "escortout order", () =>
                    {
                        var order = new Order(escortPrefab, null, null, null).WithOption("assist".ToIdentifier()).WithOrderGiver(charge).WithManualPriority(CharacterInfo.HighestManualOrderPriority);
                        escort.SetOrder(order, isNewOrder: true, speak: false);
                    });
                    // The charge stays out there (its own AI would swim back in).
                    for (int t = 1; t <= 180; t++) { After(t, "escortout hold", () => { if (Vector2.DistanceSquared(charge.WorldPosition, hold) > 100f * 100f) { charge.TeleportTo(hold); } }); }
                    for (int t = 10; t <= 180; t += 10)
                    {
                        int at = t;
                        After(t, "escortout watch", () =>
                        {
                            var m = ((HumanAIController)escort.AIController).ObjectiveManager;
                            var chain = m.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).Select(o => o.Identifier.Value) ?? Enumerable.Empty<string>();
                            var suit = escort.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear);
                            Log($"情境 escortout +{at}s：{escort.Name} {(escort.CurrentHull != null ? $"在 {Storage.HullName(escort.CurrentHull)}" : "在船外")}，離 {charge.Name} {Vector2.Distance(escort.WorldPosition, charge.WorldPosition) / 100f:0} 公尺" +
                                $"｜{(suit != null ? $"穿著 {suit.Name}" : "沒穿潛水衣")}｜{Escort.Of(escort)?.Status ?? "沒有陪同指令"}｜做 {string.Join(" > ", chain)}");
                            if (at >= 180)
                            {
                                charge.GodMode = false;
                                if (charge.AIController != null) { charge.AIController.Enabled = true; }
                            }
                        });
                    }
                    break;
                }
                case "haul":
                {
                    // Two diving suits and an ammo box out in the water (things that don't fit in a backpack): ordered to
                    // haul the first suit, the bot takes both suits (same kind), then the box added by a second order.
                    var sub = Submarine.MainSub;
                    var bots = ManagedBots().ToList();
                    if (bots.Count < 2 || !OrderPrefab.Prefabs.TryGet(Haul.OrderId, out OrderPrefab haulPrefab)) { Log("要兩個 bot 和搬運指令", Color.Orange); return; }
                    var hauler = bots.FirstOrDefault(c => c.Info?.Job?.Prefab.Identifier == "assistant".ToIdentifier()) ?? bots[0];
                    var giver = bots.First(c => c != hauler);
                    var exit = Hull.HullList.Where(h => h.Submarine == sub && Escort.IsExit(h)).OrderBy(h => h.WorldPosition.Y).FirstOrDefault();
                    var spot = exit == null ? null : WayPoint.WayPointList.Where(w => w.Submarine == null && Hull.FindHull(w.WorldPosition, null, useWorldCoordinates: true) == null &&
                            Vector2.Distance(w.WorldPosition, sub.WorldPosition) > Math.Max(sub.Borders.Width, sub.Borders.Height) / 2f + 150f &&
                            Vector2.Distance(w.WorldPosition, exit.WorldPosition) > 600f)
                        .OrderBy(w => Math.Abs(Vector2.Distance(w.WorldPosition, exit.WorldPosition) - 1000f)).FirstOrDefault();
                    if (spot == null || !Prefab("divingsuit", out var suitPrefab) || !Prefab("coilgunammobox", out var boxPrefab)) { Log("找不到船外的位置或物品", Color.Orange); return; }
                    var items = new List<Item>();
                    Vector2 at = spot.WorldPosition;
                    for (int i = 0; i < 2; i++) { spawner.AddItemToSpawnQueue(suitPrefab, at + new Vector2(i * 60f, 0f), onSpawned: it => items.Add(it)); }
                    spawner.AddItemToSpawnQueue(boxPrefab, at + new Vector2(-60f, 0f), onSpawned: it => items.Add(it));
                    Log($"情境 haul：船外 {Vector2.Distance(at, exit.WorldPosition) / 100f:0} 公尺（{Storage.HullName(exit)} 外）放 2 件潛水服、1 個彈藥箱；3 秒後 {giver.Name} 叫 {hauler.Name} 搬潛水服，8 秒後再加彈藥箱");
                    hauler.GodMode = true;
                    After(3, "haul order", () =>
                    {
                        var suit = items.FirstOrDefault(i => i.Prefab == suitPrefab);
                        if (suit == null) { Log("潛水服沒生成", Color.Orange); return; }
                        hauler.SetOrder(new Order(haulPrefab, suit, suit.GetComponent<Pickable>(), giver).WithManualPriority(CharacterInfo.HighestManualOrderPriority), isNewOrder: true, speak: false);
                    });
                    After(8, "haul order 2", () =>
                    {
                        var box = items.FirstOrDefault(i => i.Prefab == boxPrefab);
                        if (box == null) { Log("彈藥箱沒生成", Color.Orange); return; }
                        hauler.SetOrder(new Order(haulPrefab, box, box.GetComponent<Pickable>(), giver).WithManualPriority(CharacterInfo.HighestManualOrderPriority), isNewOrder: true, speak: false);
                    });
                    for (int t = 10; t <= 300; t += 10)
                    {
                        int sec = t;
                        After(t, "haul watch", () =>
                        {
                            var m = ((HumanAIController)hauler.AIController).ObjectiveManager;
                            var haul = m.CurrentOrders.Select(o => o?.Objective).OfType<AIObjectiveHaul>().FirstOrDefault();
                            string Where(Item i) => i.Removed ? "不見了" : i.GetRootInventoryOwner() is Character c ? $"在 {c.Name} 身上" : i.Container != null ? $"在 {i.Container.Name}" : i.CurrentHull != null ? $"{Storage.HullName(i.CurrentHull)} 地上" : "船外";
                            Log($"情境 haul +{sec}s：{hauler.Name} {(hauler.CurrentHull != null ? $"在 {Storage.HullName(hauler.CurrentHull)}" : "在船外")}｜{haul?.Status ?? "沒有搬運指令"}｜命令 {m.CurrentOrders.Count}｜" +
                                string.Join("、", items.Select(i => $"{i.Name}：{Where(i)}")) + $"｜做 {string.Join(" > ", m.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).Select(o => o.Identifier.Value) ?? Enumerable.Empty<string>())}");
                            if (sec >= 300) { hauler.GodMode = false; }
                        });
                    }
                    break;
                }
                case "wounded":
                {
                    // A bot bleeding hard at about 20% in the middle of its work: it should drop the work and go to the medic.
                    var bot = ManagedBots().FirstOrDefault(c => !c.IsMedic);
                    var medic = ManagedBots().FirstOrDefault(c => c.IsMedic) ?? ManagedBots().FirstOrDefault(c => c != bot);
                    if (bot == null || medic == null || !AfflictionPrefab.Prefabs.TryGet("bleeding".ToIdentifier(), out AfflictionPrefab bleeding) ||
                        !AfflictionPrefab.Prefabs.TryGet("lacerations".ToIdentifier(), out AfflictionPrefab cuts)) { Log("要兩個 bot", Color.Orange); return; }
                    var torso = bot.AnimController.GetLimb(LimbType.Torso);
                    bot.CharacterHealth.ApplyAffliction(torso, cuts.Instantiate(60f));
                    bot.CharacterHealth.ApplyAffliction(torso, bleeding.Instantiate(25f));
                    Log($"情境 wounded：{bot.Name}（{bot.Info?.Job?.Prefab.Identifier}）撕裂傷 60、出血 25，生命 {AIObjectiveRescueAll.GetVitalityFactor(bot):0}%；醫護 {medic.Name}");
                    for (int t = 5; t <= 90; t += 5)
                    {
                        int sec = t;
                        After(t, "wounded watch", () =>
                        {
                            var m = ((HumanAIController)bot.AIController).ObjectiveManager;
                            var mm = ((HumanAIController)medic.AIController).ObjectiveManager;
                            Log($"情境 wounded +{sec}s：{bot.Name} 生命 {AIObjectiveRescueAll.GetVitalityFactor(bot):0}% 出血 {bot.Bleeding:0} @{Storage.HullName(bot.CurrentHull)} 做 {m.CurrentObjective?.Identifier.Value ?? "無"} p={m.CurrentObjective?.Priority:0}" +
                                $"｜{medic.Name} @{Storage.HullName(medic.CurrentHull)} 做 {mm.CurrentObjective?.Identifier.Value ?? "無"}（治療 {WorldState.RescueTarget((HumanAIController)medic.AIController)?.Name ?? "無"}）" +
                                $"，相距 {Vector2.Distance(bot.WorldPosition, medic.WorldPosition) / 100f:0} 公尺｜{Casualty.Summary()}");
                        });
                    }
                    break;
                }
                case "fuel":
                {
                    // fuel same: one uranium rod at 6%, uranium spares -> swapped one for one.
                    // fuel heavy: the only spares are fulgurium (150) -> swapped, the fission rate follows.
                    // fuel double: two extra uranium rods put in next to the worn one (what 2.11.0 did) -> one comes out again.
                    // fuel keep: a worn rod next to a good thorium one -> not replaced.
                    string mode = parts.Length > 2 ? parts[2] : "same";
                    var reactorItem = Item.ItemList.FirstOrDefault(i => !i.Removed && i.Submarine == Submarine.MainSub && i.GetComponent<Reactor>() != null && !i.NonInteractable);
                    var container = reactorItem?.GetComponent<ItemContainer>();
                    if (container == null || !Prefab("fuelrod", out var uranium) || !Prefab("fulguriumfuelrod", out var fulgurium) || !Prefab("thoriumfuelrod", out var thorium)) { Log("主潛艇沒有反應爐或燃料棒", Color.Orange); return; }
                    var reactor = reactorItem.GetComponent<Reactor>();
                    // Vanilla's own full restart, so the test starts from a steady reactor.
                    foreach (var rod in container.Inventory.AllItems.ToList()) { spawner.AddItemToRemoveQueue(rod); }
                    foreach (var rod in Item.ItemList.Where(i => i.HasTag(ReactorFuel.FuelTag) && i.Container != reactorItem && WorldState.IsCrewSub(i.Submarine)).ToList()) { spawner.AddItemToRemoveQueue(rod); }
                    After(2, "fuel rods in", () =>
                    {
                        spawner.AddItemToSpawnQueue(uranium, container.Inventory);
                        reactor.PowerOn = true;
                        reactor.AutoTemp = true;
                    });
                    double started = Timing.TotalTime;
                    float maxTemp = 0f, minVoltage = 10f;
                    int fires = 0, hot = 0;
                    bool counting = false;
                    After(40, "fuel start", () =>
                    {
                        var sparePrefab = mode == "heavy" ? fulgurium : uranium;
                        for (int i = 0; i < 3; i++) { spawner.AddItemToSpawnQueue(sparePrefab, reactorItem.WorldPosition + new Vector2(-120f, 0f)); }
                        if (mode == "keep") { spawner.AddItemToSpawnQueue(thorium, container.Inventory); }
                        if (mode == "double") { for (int i = 0; i < 2; i++) { spawner.AddItemToSpawnQueue(uranium, container.Inventory); } }
                        After(1, "fuel wear", () =>
                        {
                            var worn = container.Inventory.AllItems.FirstOrDefault(i => i.Prefab == uranium);
                            if (worn != null && mode != "double") { worn.Condition = worn.MaxCondition * 0.06f; }
                        });
                        counting = true;
                        Log($"情境 fuel {mode}：開始（穩定運轉 {Timing.TotalTime - started:0} 秒後）：{ReactorFuel.Summary()}");
                    });
                    for (int sec = 1; sec <= 140; sec++)
                    {
                        int at = sec;
                        After(at, "fuel watch", () =>
                        {
                            if (counting)
                            {
                                maxTemp = Math.Max(maxTemp, reactor.Temperature);
                                if (DamageControl.IsOverheating(reactor)) { hot++; }
                                fires = Math.Max(fires, Hull.HullList.Where(h => WorldState.IsCrewSub(h.Submarine)).Sum(h => h.FireSources.Count));
                                minVoltage = Math.Min(minVoltage, Item.ItemList.Where(i => i.Submarine == Submarine.MainSub).Select(i => i.GetComponent<OxygenGenerator>()).FirstOrDefault(o => o != null)?.Voltage ?? 10f);
                            }
                            if (at % 5 == 0 || (at >= 40 && at <= 60))
                            {
                                Log($"情境 fuel {mode} +{at - 40}s：溫度 {reactor.Temperature:0} 分裂 {reactor.FissionRate:0} 渦輪 {reactor.TurbineOutput:0} 燃料量 {ReactorFuel.Total(container):0}｜" +
                                    string.Join("、", container.Inventory.AllItems.Select(i => $"{i.Name} {i.ConditionPercentage:0}%")));
                            }
                            if (at == 140) { Log($"情境 fuel {mode} 結果：最高溫度 {maxTemp:0}、過熱 {hot} 秒、起火 {fires} 處、最低電壓 {minVoltage:0.00}｜{ReactorFuel.Summary()}", fires > 0 || hot > 3 ? Color.Red : Color.LightGreen); }
                        });
                    }
                    break;
                }
                case "boss":
                {
                    // A boss right of the sub, idle (no clients): known through the periscopes, it should start the boss fight.
                    var sub = Submarine.MainSub;
                    string species = parts.Length > 2 ? parts[2] : "moloch";
                    float radius = Math.Max(sub.Borders.Width, sub.Borders.Height) / 2f + 1500f;
                    var pos = sub.WorldPosition + new Vector2(radius, 0f);
                    spawner.AddCharacterToSpawnQueue(species.ToIdentifier(), pos, c => Log($"情境 boss：{c.DisplayName}（戰力 {c.Params.AI?.CombatStrength ?? 0:0}、生命 {c.MaxVitality:0}，BOSS={Gunnery.IsBoss(c)}）出現在 {(c.WorldPosition - sub.WorldPosition) / 100f}"));
                    Log($"情境 boss：在船右方 {radius / 100f:0} 公尺放一隻 {species}");
                    for (int sec = 5; sec <= 90; sec += 5)
                    {
                        int at = sec;
                        After(at, "boss watch", () =>
                        {
                            var bots = ManagedBots().ToList();
                            int suited = bots.Count(c => HumanAIController.HasDivingSuit(c));
                            Log($"情境 boss +{at}s：BOSS 戰={Gunnery.BossActive}（{Gunnery.Boss?.DisplayName ?? "無"}）穿潛水衣={DamageControl.SuitUp}，{suited}/{bots.Count} 人穿著｜{Gunnery.Summary()}");
                        });
                    }
                    break;
                }
                case "medic":
                {
                    // The medic with no medicine on them and a crewmate bleeding: someone should bring the medic some.
                    var medic = ManagedBots().FirstOrDefault(c => c.IsMedic);
                    var bot = ManagedBots().FirstOrDefault(c => c != medic);
                    if (medic == null || bot == null || !AfflictionPrefab.Prefabs.TryGet("bleeding".ToIdentifier(), out AfflictionPrefab bleed) ||
                        !AfflictionPrefab.Prefabs.TryGet("lacerations".ToIdentifier(), out AfflictionPrefab cut)) { Log("要醫師和另一個 bot", Color.Orange); return; }
                    var medicine = medic.Inventory.FindAllItems(i => ItemCatalog.Of(i)?.IsMedicine == true, recursive: true).ToList();
                    foreach (var m in medicine) { Entity.Spawner.AddItemToRemoveQueue(m); }
                    var torso = bot.AnimController.GetLimb(LimbType.Torso);
                    bot.CharacterHealth.ApplyAffliction(torso, cut.Instantiate(25f));
                    bot.CharacterHealth.ApplyAffliction(torso, bleed.Instantiate(10f));
                    Log($"情境 medic：拿走 {medic.Name} 身上的 {medicine.Count} 件藥；{bot.Name} 撕裂傷 25、出血 10");
                    for (int sec = 5; sec <= 90; sec += 5)
                    {
                        int at = sec;
                        After(at, "medic watch", () =>
                        {
                            var mm = ((HumanAIController)medic.AIController).ObjectiveManager;
                            int carried = medic.Inventory.FindAllItems(i => ItemCatalog.Of(i)?.IsMedicine == true, recursive: true).Count();
                            Log($"情境 medic +{at}s：{medic.Name} 身上的藥 {carried} 件，做 {mm.CurrentObjective?.Identifier.Value ?? "無"}｜{bot.Name} 生命 {AIObjectiveRescueAll.GetVitalityFactor(bot):0}% 出血 {bot.Bleeding:0}｜{Teamwork.Summary()}");
                        });
                    }
                    break;
                }
                case "battle":
                {
                    // Monsters on every side of an undamaged sub: the crew should man the turrets that face them.
                    var sub = Submarine.MainSub;
                    string species = parts.Length > 2 ? parts[2] : "crawler";
                    int count = parts.Length > 3 && int.TryParse(parts[3], out int n) ? n : 4;
                    var center = sub.WorldPosition;
                    var dirs = new[] { new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(0f, 1f), new Vector2(0f, -1f), new Vector2(0.7f, 0.7f), new Vector2(-0.7f, -0.7f) };
                    float radius = Math.Max(sub.Borders.Width, sub.Borders.Height) / 2f + 1500f;
                    for (int i = 0; i < count; i++)
                    {
                        Vector2 pos = center + dirs[i % dirs.Length] * radius;
                        spawner.AddCharacterToSpawnQueue(species.ToIdentifier(), pos, c => Log($"情境 battle：{c.DisplayName} 出現在 {(c.WorldPosition - center) / 100f}"));
                    }
                    Log($"情境 battle：在船的四周放 {count} 隻 {species}（離中心 {radius / 100f:0} 公尺）");
                    for (int t = 5; t <= 120; t += 5)
                    {
                        int at = t;
                        After(t, "battle watch", () => Log($"情境 battle +{at}s：戰鬥中={WorldState.InCombat}｜{Gunnery.Summary()}" + (at % 30 == 0 ? $"｜{Speech.Summary()}" : "")));
                    }
                    break;
                }
                default:
                    Log($"情境：suit / recharge / refill / rotate / floor / pockets / escortkit [guard|assist] / trail / floor2 / escortout [flood] / battle [物種] [數量] / haul / wounded / fuel / boss [物種] / medic", Color.Orange);
                    break;
            }
        }
    }
}
