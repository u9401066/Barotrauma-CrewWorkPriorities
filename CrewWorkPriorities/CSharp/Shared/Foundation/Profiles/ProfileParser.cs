using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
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
                element.Attributes().Any(a => a.Name.LocalName is "idle" or "idleroom" or "idlecleanup" or "selfcare" or "firstaid" or "watch");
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
            float watch = Config.GetFloat(element, "watch", float.NaN);
            profile.Watch = float.IsNaN(watch) ? parent?.Watch : MathHelper.Clamp(watch, 0f, 10f);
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
            // mod="A,B": only while one of these mods is enabled (the table's key, a name, a Workshop id); notmod: only while none is. Skipped quietly.
            string mod = e.Attribute("mod")?.Value, notmod = e.Attribute("notmod")?.Value;
            if ((mod != null && !Mods.Enabled(mod)) || (notmod != null && Mods.Enabled(notmod))) { return false; }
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
            string preference = e.Attribute("prefer")?.Value?.Trim();
            entry.PreferValue = string.Equals(preference, "value", StringComparison.OrdinalIgnoreCase);
            if (string.Equals(preference, "performance", StringComparison.OrdinalIgnoreCase))
            {
                if (entry is not CarryEntry || entry.Items.Length == 0 || entry.Treats.Length != 0 ||
                    !ItemPrefab.Prefabs.TryGet(entry.Items[0], out ItemPrefab first) || !entry.SelectTool(first))
                {
                    warnings.Add($"{owner}：<{tag}> performance 需要可攜帶的焊槍或切割器 ID 及相容的耗材");
                    return false;
                }
            }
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
                else { warnings.Add($"{owner}：未知的條件 when=\"{token}\"（可用 combat, peace, docked, undocked, outpost, nonoutpost, home, boarded, notboarded）"); }
            }
            return result;
        }
    }
}
