using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>A security officer's visual equipment check for the human leading an assault.</summary>
    internal static partial class Boarding
    {
        /// <summary>Fresh means seen now. Known includes recent sightings. Key is stable while the same advice applies.</summary>
        internal readonly struct GearAdvice
        {
            public readonly bool Fresh, Known;
            public readonly string Detail, Advice, Key;

            internal GearAdvice(bool fresh, bool known, string detail, string key = "", string advice = "")
            {
                Fresh = fresh;
                Known = known;
                Detail = detail;
                Key = key;
                Advice = advice;
            }
        }

        /// <summary>Only the visible layer and a ranged weapon in hand. No tank, magazine or pack inspection.</summary>
        internal readonly struct VisibleGear
        {
            internal readonly string Suit, Armour, Helmet, Gun;
            internal readonly bool Wet;

            internal VisibleGear(bool wet, string suit = "", string armour = "", string helmet = "", string gun = "")
            {
                Wet = wet;
                Suit = suit ?? "";
                Armour = armour ?? "";
                Helmet = helmet ?? "";
                Gun = gun ?? "";
            }

            private static bool Protective(Item item) =>
                item != null && (item.HasTag(ArmourTag) || (ItemRoles.Of(item.Prefab.Identifier) & ItemRole.Armour) != 0);

            internal static VisibleGear Read(Character player)
            {
                var inv = player.Inventory;
                var outer = inv.GetItemInLimbSlot(InvSlotType.OuterClothes);
                var body = outer ?? inv.GetItemInLimbSlot(InvSlotType.InnerClothes);
                bool suit = outer != null && outer.HasTag(Tags.HeavyDivingGear);
                var head = suit ? null : inv.GetItemInLimbSlot(InvSlotType.Head);
                string gun = "";
                foreach (var item in player.HeldItems)
                {
                    if (item == null || item.Removed || Weapons.Get(item.Prefab) is not { IsWeapon: true, Ranged: true }) { continue; }
                    gun = item.Name;
                    break;
                }
                return new VisibleGear(player.InWater || player.CurrentHull == null,
                    suit ? outer.Name : "", !suit && Protective(body) ? body.Name : "",
                    head != null && (head.HasTag("helmet".ToIdentifier()) || Protective(head)) ? head.Name : "", gun);
            }
        }

        /// <summary>One observer, character and controller per team. A missed look never extends either memory.</summary>
        internal sealed class GearMemory
        {
            private const float Range = 300f;
            internal const double Keep = 30.0;
            private object observer, subject, controller;
            private double seenAt = double.NegativeInfinity, gunAt = double.NegativeInfinity;
            private VisibleGear last;
            private string lastGun = "";

            internal static bool InRange(float squaredDistance, float invisible) =>
                squaredDistance >= 0f && squaredDistance <= Range * Range && invisible <= 0f;

            internal GearAdvice Observe(Character officer, Character leader, bool station, double now)
            {
                if (!Config.IsManagedBot(officer) || !officer.IsHuman || !CombatRoles.IsSecurityJob(officer) ||
                    !WorldState.IsAble(officer) || !Players.Present(leader) || !Sides.IsCrew(leader) ||
                    leader.IsIncapacitated || leader.IsUnconscious || officer == leader)
                {
                    return Forget();
                }
                // CanSeeTarget caches the previous sighting. A closed door must stop a new observation immediately.
                VisibleGear? sight = null;
                if (InRange(Vector2.DistanceSquared(officer.WorldPosition, leader.WorldPosition), leader.InvisibleTimer) &&
                    ISpatialEntity.CheckVisibility(leader, officer, seeThroughWindows: false, checkFacing: true) &&
                    leader.Inventory != null)
                {
                    sight = VisibleGear.Read(leader);
                }
                return Update(officer, leader, Compat.ClientOf(leader), station, now, sight);
            }

            private GearAdvice Forget()
            {
                observer = subject = controller = null;
                seenAt = gunAt = double.NegativeInfinity;
                last = default;
                lastGun = "";
                return new GearAdvice(false, false, "尚無近期目視資料，請到安全官面前確認裝備。");
            }

            /// <summary>Use reference identity, including the controlling client when known. Entity IDs can be reused.</summary>
            internal GearAdvice Update(object officer, object player, object client, bool station, double now, VisibleGear? sight)
            {
                if (officer == null || player == null || ReferenceEquals(officer, player) || !double.IsFinite(now)) { return Forget(); }
                if (!ReferenceEquals(observer, officer) || !ReferenceEquals(subject, player) || !ReferenceEquals(controller, client) ||
                    now < seenAt || now - seenAt >= Keep)
                {
                    if (!sight.HasValue) { return Forget(); }
                    Forget();
                    observer = officer;
                    subject = player;
                    controller = client;
                }
                if (sight is VisibleGear view)
                {
                    last = view;
                    seenAt = now;
                    if (!string.IsNullOrEmpty(view.Gun)) { lastGun = view.Gun; gunAt = now; }
                }
                bool recentGun = now - gunAt < Keep;
                string body = !string.IsNullOrEmpty(last.Suit) ? $"外穿 {last.Suit}" :
                    $"{(string.IsNullOrEmpty(last.Armour) ? "未見外露護甲" : last.Armour)}、{(string.IsNullOrEmpty(last.Helmet) ? "未見頭盔" : last.Helmet)}";
                string hands = !string.IsNullOrEmpty(last.Gun) ? $"手持 {last.Gun}" : recentGun
                    ? $"先前見過 {lastGun}，現未見手持" : "手上未見遠程武器，收起的裝備不明";
                string when = sight.HasValue ? "目前目視" : $"上次目視（{now - seenAt:0} 秒前）";
                var (key, advice) = Suggest(last, station, recentGun);
                return new GearAdvice(sight.HasValue, true, $"{when}：{body}，{hands}。", key, advice);
            }

            /// <summary>One actionable suggestion. Never infer a missing weapon, a full cylinder or a loaded gun.</summary>
            private static (string Key, string Advice) Suggest(VisibleGear view, bool station, bool recentGun)
            {
                bool suit = !string.IsNullOrEmpty(view.Suit);
                if (view.Wet)
                {
                    return suit ? ("water.air", "請確認潛水服的供氧，並預留回程用的氧氣瓶。")
                        : ("water.suit", "先回安全艙穿上適合目前深度的潛水服，確認供氧再出艙。");
                }
                if (!station && !recentGun) { return ("vessel.gun", "登敵船前請確認遠程武器能隨手取用，並帶上相符的備彈。"); }
                if (!suit && string.IsNullOrEmpty(view.Armour))
                {
                    return station ? ("station.armor", "進入站內交火區前，建議穿上防彈衣。")
                        : ("vessel.armor", "登敵船前建議穿上防彈衣，若要游過去則改穿戰鬥潛水服。");
                }
                if (!suit && string.IsNullOrEmpty(view.Helmet))
                {
                    return station ? ("station.helmet", "進站支援前先戴好頭盔。") : ("vessel.helmet", "進入敵艙前先戴好頭盔。");
                }
                if (!recentGun) { return ("station.gun", "請確認武器和相符的備彈放在順手處，留意站內友軍。"); }
                return ("", "");
            }
        }
    }
}
