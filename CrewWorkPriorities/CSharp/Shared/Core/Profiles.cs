using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    [Flags]
    internal enum Cond
    {
        None = 0,
        Combat = 1,
        Peace = 2,
        Docked = 4,
        Undocked = 8,
        Outpost = 16,
        NonOutpost = 32,
        Boarded = 64,
        NotBoarded = 128
    }

    internal sealed class TaskEntry
    {
        public Identifier Order;
        public Identifier Option;
        public Identifier TargetTag;
        public float? Priority;
        public Cond When;
        public bool IsFallback;

        public string Key => (Option.IsEmpty ? Order.Value : $"{Order}:{Option}") + (TargetTag.IsEmpty ? "" : $"@{TargetTag}");

        public bool Matches(AIObjective objective)
        {
            if (objective == null || objective.Identifier != Order) { return false; }
            if (!Option.IsEmpty && objective.Option != Option) { return false; }
            if (TargetTag.IsEmpty) { return true; }
            return objective is AIObjectiveOperateItem op && op.Component?.Item != null && op.Component.Item.HasTag(TargetTag);
        }

        public bool Overlaps(Identifier order, Identifier option) =>
            Order == order && (Option.IsEmpty || option.IsEmpty || Option == option);

        public override string ToString()
        {
            string s = Option.IsEmpty ? Order.Value : $"{Order}({Option})";
            if (!TargetTag.IsEmpty) { s += $"@{TargetTag}"; }
            if (When != Cond.None) { s += $"[{When}]"; }
            return s;
        }
    }

    /// <summary>Something a bot keeps on itself: carried (Carry) or worn (Wear), optionally kept loaded (fill).</summary>
    internal abstract class GearEntry
    {
        public Identifier[] Items = Array.Empty<Identifier>();
        public bool PreferValue;
        /// <summary>Swap for a better one found aboard (the old one goes where the new one was).</summary>
        public bool Upgrade;
        public float Priority = 50f;
        public Cond When;
        /// <summary>Ids/tags to keep inside the item (fuel, batteries, oxygen).</summary>
        public Identifier[] Fill = Array.Empty<Identifier>();
        public float FillMin = 10f;
        /// <summary>
        /// Affliction ids/types: any item that treats them at least as well as the weakest listed item also counts
        /// (e.g. modded medicine), using the same suitability vanilla bots pick treatments by.
        /// </summary>
        public Identifier[] Treats = Array.Empty<Identifier>();
        private Dictionary<Identifier, float> equivalents;

        public abstract string Key { get; }

        public bool Matches(Item item) =>
            item != null && !item.Removed && (IsListed(item) || (Treats.Length > 0 && Equivalents.ContainsKey(item.Prefab.Identifier)));

        public bool IsListed(Item item) => Items.Any(id => item.Prefab.Identifier == id || item.HasTag(id));

        /// <summary>Only an affliction given (treats="burn", no items): the item catalog picks the medicine.</summary>
        public bool ByTreatment => Items.Length == 0 && Treats.Length > 0;

        /// <summary>Ids/tags to search for when fetching: the listed ones first, then the equivalent treatments (best first).</summary>
        public Identifier[] SearchIds => Treats.Length == 0
            ? Items
            : Items.Concat(Equivalents.OrderByDescending(p => p.Value).Select(p => p.Key).Where(id => !Items.Contains(id))).ToArray();

        /// <summary>Equivalent treatments by prefab id, with their ranking value (suitability, addictive ones a bit less).</summary>
        public Dictionary<Identifier, float> Equivalents => equivalents ??= FindEquivalents();

        /// <summary>How well the item does this entry's job, for ranking (0: not an equivalent treatment).</summary>
        public float TreatmentRank(Item item) => item != null && Equivalents.TryGetValue(item.Prefab.Identifier, out float v) ? v : 0f;

        /// <summary>What the entry is in words: its first item's name, or the best medicine for the affliction.</summary>
        public string Label
        {
            get
            {
                if (Items.Length > 0) { return ItemPrefab.Prefabs.TryGet(Items[0], out ItemPrefab p) ? p.Name.Value : Items[0].Value; }
                var best = Equivalents.OrderByDescending(e => e.Value).Select(e => e.Key).FirstOrDefault();
                string name = !best.IsEmpty && ItemPrefab.Prefabs.TryGet(best, out ItemPrefab b) ? b.Name.Value : "藥品";
                return $"{name}等（治 {string.Join("/", Treats)}）";
            }
        }

        /// <summary>
        /// Any item treating the afflictions at least as well as the weakest listed one (modded medicine too), using the
        /// suitability vanilla bots pick treatments by; with no items listed, anything at least half as good as the best.
        /// </summary>
        private Dictionary<Identifier, float> FindEquivalents()
        {
            var result = new Dictionary<Identifier, float>();
            var list = ItemCatalog.Treatments(Treats);
            if (list.Count == 0) { return result; }
            var listed = list.Where(p => Items.Any(id => p.Prefab.Identifier == id || p.Prefab.Tags.Contains(id))).Select(p => p.Suitability).ToList();
            float min = listed.Count > 0 ? listed.Min() : Items.Length > 0 ? 1f : list.Max(p => p.Suitability) * 0.5f;
            foreach (var (prefab, suitability) in list)
            {
                if (suitability >= min) { result[prefab.Identifier] = ItemCatalog.Rank(prefab, suitability); }
            }
            return result;
        }

        /// <summary>Two entries for the same thing: a shared item or tag, or (affliction-only) a shared affliction.</summary>
        public bool SameNeed(GearEntry other) =>
            Items.Intersect(other.Items).Any() || (ByTreatment && other.ByTreatment && Treats.Intersect(other.Treats).Any());

        public bool IsFill(Item item) =>
            item != null && !item.Removed && Fill.Any(id => item.Prefab.Identifier == id || item.HasTag(id));

        protected string WhenText => When == Cond.None ? "" : $"[{When}]";
        protected string FillText => Fill.Length == 0 ? "" : $" 補充={string.Join(",", Fill)}(<{FillMin:0}%)";
    }

    internal sealed class CarryEntry : GearEntry
    {
        public int Count = 1;

        public override string Key => Items.Length > 0 ? string.Join(",", Items.Select(i => i.Value)) : $"treats:{string.Join("+", Treats)}";

        public override string ToString() =>
            $"{Key} x{Count}{(Treats.Length > 0 ? $" (同效：{string.Join(",", Treats)})" : "")}{(PreferValue ? " (價值優先)" : "")}{(Upgrade ? " (自動換更好)" : "")} p={Priority:0}{WhenText}{FillText}";
    }

    internal sealed class WearEntry : GearEntry
    {
        public InvSlotType Slot;
        /// <summary>Swap out a non-matching item already in the slot (it goes to the backpack slots).</summary>
        public bool Replace;

        public override string Key => $"{Slot}{WhenText}";

        public bool FitsSlot(Item item) => item.AllowedSlots.Any(s => s.HasFlag(Slot));

        public override string ToString() =>
            $"{Slot.ToString().ToLowerInvariant()}={string.Join(",", Items)}{(Replace ? " (替換)" : "")}{(Upgrade ? " (自動換更好)" : "")} p={Priority:0}{WhenText}{FillText}";
    }

    /// <summary>How a profile takes part in the boarding response.</summary>
    internal sealed class ArmEntry
    {
        /// <summary>Lower rank is armed first; ties go to the higher weapons skill.</summary>
        public int Rank = 5;
        /// <summary>Optional ids/tags filter; empty = any recognised weapon, best combat value first.</summary>
        public Identifier[] Items = Array.Empty<Identifier>();
        public bool PreferList;
        /// <summary>Spare magazines/stacks to carry besides what is loaded.</summary>
        public int Ammo = 1;
        public float Priority = Config.DefaultArmPriority;
        public bool Keep;

        public int IndexOf(Item item) => Array.FindIndex(Items, id => item.Prefab.Identifier == id || item.HasTag(id));

        public override string ToString() =>
            $"順位={Rank} 武器={(Items.Length == 0 ? "自動辨識" : string.Join(",", Items))}{(PreferList ? "(依清單順序)" : "")} 備彈={Ammo} p={Priority:0.#}{(Keep ? " 不歸還" : "")}";
    }

    /// <summary>Manual mapping for weapons the automatic recognition gets wrong (mostly modded ones).</summary>
    internal sealed class WeaponRule
    {
        public Identifier[] Items = Array.Empty<Identifier>();
        public bool? Include;
        public float? Score;
        public Identifier[] Ammo;

        public bool Matches(ItemPrefab prefab) => Items.Any(id => prefab.Identifier == id || prefab.Tags.Contains(id));
    }

    internal sealed class Profile
    {
        public string Id;
        public List<TaskEntry> Tasks = new List<TaskEntry>();
        public List<CarryEntry> Carry = new List<CarryEntry>();
        public List<WearEntry> Wear = new List<WearEntry>();
        public ArmEntry Arm;
        /// <summary>Listed tasks followed by fallback tasks the profile does not already list.</summary>
        public List<TaskEntry> Effective = new List<TaskEntry>();
        public AIObjectiveIdle.BehaviorType? Idle;
        public string IdleRoom;
        public bool? IdleCleanup;
        public float? SelfCare;
        public bool? FirstAid;

        public TaskEntry Find(AIObjective objective, out int rank)
        {
            for (int i = 0; i < Effective.Count; i++)
            {
                if (Effective[i].Matches(objective))
                {
                    rank = i;
                    return Effective[i];
                }
            }
            rank = -1;
            return null;
        }

        public int ListedRank(TaskEntry entry) => Tasks.IndexOf(entry);
    }

    /// <summary>
    /// Reads &lt;Profile&gt;, &lt;Job&gt;, &lt;Character&gt; and &lt;Default&gt;: tasks, carried and worn gear, the arming rank,
    /// idle behaviour; inheritance resolved, cycles and unknown names reported.
    /// </summary>
    internal static class ProfileParser
    {
        internal static Profile Resolve(string id, Dictionary<string, XElement> defs, Dictionary<string, Profile> done, HashSet<string> visiting, List<string> warnings)
        {
            if (string.IsNullOrEmpty(id)) { return null; }
            if (done.TryGetValue(id, out var existing)) { return existing; }
            if (!defs.TryGetValue(id, out var element))
            {
                warnings.Add($"找不到 profile \"{id}\"");
                return null;
            }
            if (!visiting.Add(id))
            {
                warnings.Add($"profile 繼承形成循環：{string.Join(" -> ", visiting)} -> {id}");
                return null;
            }
            var parent = Resolve(element.Attribute("inherit")?.Value?.Trim(), defs, done, visiting, warnings);
            var profile = Build(id, element, parent, warnings);
            visiting.Remove(id);
            done[id] = profile;
            return profile;
        }

        /// <summary>Job/Character elements may point at a profile and/or define their own tasks on top of it.</summary>
        internal static Profile ResolveInline(string id, XElement element, Dictionary<string, XElement> defs, Dictionary<string, Profile> resolved, List<string> warnings)
        {
            string parentId = (element.Attribute("profile") ?? element.Attribute("inherit"))?.Value?.Trim();
            var parent = string.IsNullOrEmpty(parentId) ? null : Resolve(parentId, defs, resolved, new HashSet<string>(StringComparer.OrdinalIgnoreCase), warnings);
            if (!string.IsNullOrEmpty(parentId) && parent == null) { return null; }
            bool hasOwnData = element.Elements().Any() ||
                element.Attributes().Any(a => a.Name.LocalName is "idle" or "idleroom" or "idlecleanup" or "selfcare" or "firstaid");
            if (!hasOwnData)
            {
                if (parent == null) { warnings.Add($"{id} 沒有指定 profile 也沒有任何工作"); }
                return parent;
            }
            return Build(id, element, parent, warnings);
        }

        internal static Profile Build(string id, XElement element, Profile parent, List<string> warnings)
        {
            var profile = new Profile { Id = id };
            foreach (var t in Config.Children(element, "task"))
            {
                var entry = ParseTask(t, id, warnings);
                if (entry == null) { continue; }
                if (profile.Tasks.Any(x => x.Key == entry.Key))
                {
                    warnings.Add($"{id}：{entry} 重複列出，已略過");
                    continue;
                }
                profile.Tasks.Add(entry);
            }
            foreach (var c in Config.Children(element, "carry"))
            {
                var entry = ParseCarry(c, id, warnings);
                if (entry != null && !profile.Carry.Any(x => x.Key == entry.Key)) { profile.Carry.Add(entry); }
            }
            foreach (var w in Config.Children(element, "wear"))
            {
                var entry = ParseWear(w, id, warnings);
                if (entry == null) { continue; }
                if (profile.Wear.Any(x => x.Key == entry.Key)) { warnings.Add($"{id}：<Wear slot=\"{entry.Slot}\"> 重複（同欄位同條件只能一個），已略過"); continue; }
                profile.Wear.Add(entry);
            }
            var arm = Config.Children(element, "arm").LastOrDefault();
            if (arm != null)
            {
                profile.Arm = Config.GetBool(arm, "enabled", true) ? ParseArm(arm, id, warnings) : null;
            }
            else
            {
                profile.Arm = parent?.Arm;
            }
            if (parent != null)
            {
                profile.Tasks.AddRange(parent.Tasks.Where(t => !profile.Tasks.Any(x => x.Key == t.Key)));
                profile.Carry.AddRange(parent.Carry.Where(c => !profile.Carry.Any(x => x.Key == c.Key)));
                profile.Wear.AddRange(parent.Wear.Where(w => !profile.Wear.Any(x => x.Key == w.Key)));
            }

            string idle = element.Attribute("idle")?.Value?.Trim();
            if (!string.IsNullOrEmpty(idle))
            {
                if (Enum.TryParse(idle, ignoreCase: true, out AIObjectiveIdle.BehaviorType behavior)) { profile.Idle = behavior; }
                else { warnings.Add($"{id}：未知的 idle=\"{idle}\"（可用 patrol / passive / stayinhull / active）"); }
            }
            profile.Idle ??= parent?.Idle;
            profile.IdleRoom = element.Attribute("idleroom")?.Value?.Trim() ?? parent?.IdleRoom;
            profile.IdleCleanup = Config.GetNullableBool(element, "idlecleanup") ?? parent?.IdleCleanup;
            profile.FirstAid = Config.GetNullableBool(element, "firstaid") ?? parent?.FirstAid;
            float selfCare = Config.GetFloat(element, "selfcare", float.NaN);
            profile.SelfCare = float.IsNaN(selfCare) ? parent?.SelfCare : MathHelper.Clamp(selfCare, 0f, 100f);
            return profile;
        }

        internal static TaskEntry ParseTask(XElement t, string owner, List<string> warnings)
        {
            string orderText = t.Attribute("order")?.Value?.Trim();
            if (string.IsNullOrEmpty(orderText)) { return null; }
            var order = orderText.ToIdentifier();
            if (Config.ManualOnly.Contains(order))
            {
                warnings.Add($"{owner}：\"{order}\" 被設為僅限手動（ManualOnly），不會自動執行");
                return null;
            }
            if (!OrderPrefab.Prefabs.TryGet(order, out OrderPrefab prefab))
            {
                warnings.Add($"{owner}：未知的指令 \"{order}\"（用 cwp_catalog 查可用指令）");
                return null;
            }
            if (prefab.IsReport)
            {
                warnings.Add($"{owner}：\"{order}\" 是回報類指令，無法當成工作");
                return null;
            }
            var entry = new TaskEntry
            {
                Order = order,
                Option = (t.Attribute("option")?.Value ?? "").Trim().ToIdentifier(),
                TargetTag = (t.Attribute("targettag")?.Value ?? "").Trim().ToIdentifier(),
                When = ParseConditions(t.Attribute("when")?.Value, owner, warnings)
            };
            if (!entry.Option.IsEmpty && prefab.Options.Any() && !prefab.Options.Contains(entry.Option))
            {
                warnings.Add($"{owner}：{order} 沒有選項 \"{entry.Option}\"（可用：{string.Join(", ", prefab.Options)}）");
            }
            float priority = Config.GetFloat(t, "priority", float.NaN);
            if (!float.IsNaN(priority)) { entry.Priority = MathHelper.Clamp(priority, 1f, Config.TopPriority); }
            return entry;
        }

        internal static CarryEntry ParseCarry(XElement c, string owner, List<string> warnings)
        {
            var entry = new CarryEntry { Count = Math.Max(1, (int)Config.GetFloat(c, "count", 1)), Upgrade = Config.GetBool(c, "upgrade", false) };
            return ParseGear(entry, c, owner, "Carry", 50f, warnings) ? entry : null;
        }

        private static readonly InvSlotType[] WearSlots =
        {
            InvSlotType.Head, InvSlotType.InnerClothes, InvSlotType.OuterClothes, InvSlotType.Headset, InvSlotType.Card, InvSlotType.Bag
        };

        private static WearEntry ParseWear(XElement w, string owner, List<string> warnings)
        {
            string slotText = w.Attribute("slot")?.Value?.Trim();
            if (!Enum.TryParse(slotText ?? "", ignoreCase: true, out InvSlotType slot) || !WearSlots.Contains(slot))
            {
                warnings.Add($"{owner}：<Wear> 的 slot=\"{slotText}\" 無效（可用 head, innerclothes, outerclothes, headset, card, bag）");
                return null;
            }
            var entry = new WearEntry { Slot = slot, Replace = Config.GetBool(w, "replace", false), Upgrade = Config.GetBool(w, "upgrade", false) };
            return ParseGear(entry, w, owner, "Wear", 40f, warnings) ? entry : null;
        }

        private static bool ParseGear(GearEntry entry, XElement e, string owner, string tag, float defaultPriority, List<string> warnings)
        {
            entry.Items = Config.SplitIds(e.Attribute("items")?.Value).ToArray();
            entry.Treats = Config.SplitIds(e.Attribute("treats")?.Value).ToArray();
            foreach (var id in entry.Treats)
            {
                if (!AfflictionPrefab.Prefabs.Any(a => a.Identifier == id || a.AfflictionType == id))
                {
                    warnings.Add($"{owner}：<{tag}> treats 找不到症狀 \"{id}\"（用症狀 ID 或類型，例如 bleeding、burn、damage）");
                }
            }
            // treats="burn" alone: the item catalog picks the medicine (modded ones too).
            if (entry.Items.Length == 0 && (entry.Treats.Length == 0 || entry is not CarryEntry))
            {
                warnings.Add(entry is CarryEntry ? $"{owner}：<{tag}> 缺少 items（或 treats）" : $"{owner}：<{tag}> 缺少 items");
                return false;
            }
            if (entry.ByTreatment && entry.Equivalents.Count == 0)
            {
                warnings.Add($"{owner}：<{tag}> treats=\"{string.Join(",", entry.Treats)}\" 找不到能治的物品");
            }
            Config.WarnUnknownItems(entry.Items, owner, tag, warnings);
            entry.Fill = Config.SplitIds(e.Attribute("fill")?.Value).ToArray();
            Config.WarnUnknownItems(entry.Fill, owner, $"{tag} fill", warnings);
            entry.FillMin = MathHelper.Clamp(Config.GetFloat(e, "fillmin", 10f), 0f, 99f);
            entry.PreferValue = string.Equals(e.Attribute("prefer")?.Value?.Trim(), "value", StringComparison.OrdinalIgnoreCase);
            entry.Priority = MathHelper.Clamp(Config.GetFloat(e, "priority", defaultPriority), 1f, Config.MaxGearPriority);
            entry.When = ParseConditions(e.Attribute("when")?.Value, owner, warnings);
            return true;
        }

        private static ArmEntry ParseArm(XElement a, string owner, List<string> warnings)
        {
            var items = Config.SplitIds(a.Attribute("items")?.Value).ToArray();
            Config.WarnUnknownItems(items, owner, "Arm", warnings);
            return new ArmEntry
            {
                Rank = (int)Config.GetFloat(a, "rank", 5f),
                Items = items,
                PreferList = string.Equals(a.Attribute("prefer")?.Value?.Trim(), "list", StringComparison.OrdinalIgnoreCase),
                Ammo = Math.Max(0, (int)Config.GetFloat(a, "ammo", 1f)),
                Priority = MathHelper.Clamp(Config.GetFloat(a, "priority", Config.DefaultArmPriority), 1f, Config.MaxGearPriority),
                Keep = Config.GetBool(a, "keep", false)
            };
        }

        private static Cond ParseConditions(string text, string owner, List<string> warnings)
        {
            var result = Cond.None;
            foreach (var token in (text ?? "").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (Enum.TryParse(token.Trim(), ignoreCase: true, out Cond c)) { result |= c; }
                else { warnings.Add($"{owner}：未知的條件 when=\"{token}\"（可用 combat, peace, docked, undocked, outpost, nonoutpost, boarded, notboarded）"); }
            }
            return result;
        }
    }
}
