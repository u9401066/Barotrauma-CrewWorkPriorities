namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for 2.20.6's ownership boundary between the sub and our own station (the §3.4 matrix): what
    /// may be stored where by its origin, what a flagged need may take across, how the origin record is kept when someone
    /// takes a thing, salvage, the guard, and Home &amp; Harbor's machines. All pure, without the DLC and without a round.
    /// </summary>
    internal static partial class DevTest
    {
        private static void OwnershipChecks()
        {
            const HomePlace Sub = HomePlace.Sub, Station = HomePlace.Station, Away = HomePlace.Away;

            // Storing, by origin (ResolveOrigin: outermost record, carried, where it lies) and the container's place.
            Check("物歸原處：哨站櫃子裡的東西 → 船上的櫃子：不行",
                !HomeScope.MayStore(HomeScope.ResolveOrigin(null, false, Station), Sub));
            Check("物歸原處：船上的氧氣瓶被在哨站的 bot 帶著（有紀錄或沒紀錄）→ 哨站的架子：不行",
                !HomeScope.MayStore(HomeScope.ResolveOrigin(Sub, true, Station), Station) && !HomeScope.MayStore(HomeScope.ResolveOrigin(null, true, Station), Station));
            Check("物歸原處：船上的東西掉在哨站地上 → 哨站的櫃子：不行（原處跟著東西走），撿起來也還是船上的",
                !HomeScope.MayStore(HomeScope.ResolveOrigin(Sub, false, Station), Station) &&
                HomeScope.TakenRecord(Sub, null, false, false, false, Station) == Sub);
            Check("物歸原處：哨站地上的東西 → 船上的櫃子：不行；撿起來記成哨站的",
                !HomeScope.MayStore(HomeScope.ResolveOrigin(null, false, Station), Sub) &&
                HomeScope.TakenRecord(null, null, false, false, false, Station) == Station);
            Check("物歸原處：船上用完的氧氣瓶 → 哨站的充氣架：不行", !HomeScope.MayStore(Sub, Station));
            Check("物歸原處：外面帶回來的東西 → 船上的櫃子、哨站的架子：都可以",
                HomeScope.MayStore(Away, Sub) && HomeScope.MayStore(Away, Station) && HomeScope.TakenRecord(null, null, false, false, false, Away) == Away);
            Check("物歸原處：同一處照舊可以；外面的櫃子不歸家裡管（只擋船和哨站互放）",
                HomeScope.MayStore(Sub, Sub) && HomeScope.MayStore(Station, Station) && HomeScope.MayStore(Sub, Away) && HomeScope.MayStore(Station, Away));

            // Taking across places: (source, consumer, need, left at the source, its reserve, consumer has a usable one).
            Check("跨處取用：船員自己的裝備（2.26.2，算補貨）：哨站多出保留的可以拿，只剩保留的不行",
                HomeScope.MayDraw(Station, Sub, DrawNeed.Restock, 2, 1, true) && !HomeScope.MayDraw(Station, Sub, DrawNeed.Restock, 1, 1, true));
            Check("跨處取用：一般需要（做藥材料、哨站反應爐燃料）哨站 → 船：不行",
                !HomeScope.MayDraw(Station, Sub, DrawNeed.Normal, 31, 3, false) && !HomeScope.MayDraw(Sub, Station, DrawNeed.Normal, 31, 3, false));
            Check("跨處取用：緊急需要、船上沒有、哨站 31 個 > 保留 3：可以", HomeScope.MayDraw(Station, Sub, DrawNeed.Critical, 31, 3, false));
            Check("跨處取用：緊急需要、哨站只剩保留的 3 個：不行；船上自己有能用的：也不行",
                !HomeScope.MayDraw(Station, Sub, DrawNeed.Critical, 3, 3, false) && !HomeScope.MayDraw(Station, Sub, DrawNeed.Critical, 31, 3, true));
            Check("跨處取用：救命、哨站只剩保留的 3 個：可以（人命比下一趟航程重要）", HomeScope.MayDraw(Station, Sub, DrawNeed.Rescue, 3, 3, false));
            Check("跨處取用：救命、船上只有一瓶 10% 的（不值得用）：算沒有能用的 → 可以",
                !HomeScope.Usable(true, false, false, true) && HomeScope.MayDraw(Station, Sub, DrawNeed.Rescue, 3, 3, HomeScope.Usable(true, false, false, true)));
            Check("跨處取用：能用 = 合用、值得用、沒鎖、拿得到；同一處永遠可以",
                HomeScope.Usable(true, true, false, true) && !HomeScope.Usable(true, true, true, true) && !HomeScope.Usable(true, true, false, false) &&
                HomeScope.MayDraw(Station, Station, DrawNeed.Normal, 0, 3, true));

            // The record when someone takes a thing: (own record, record of what it sits in, own inventory, from someone's
            // hands, just made, where it lay).
            Check("原處紀錄：手上換到口袋不改紀錄（有紀錄的照舊，沒紀錄的不會變成腳下那一處的）",
                HomeScope.TakenRecord(Station, null, true, false, false, Sub) == Station && HomeScope.TakenRecord(null, null, true, false, false, Station) == null);
            Check("原處紀錄：帶著的面罩裡的氧氣瓶跟面罩的紀錄；拿出來也一樣",
                HomeScope.ResolveOrigin(Station, true, Sub) == Station && HomeScope.TakenRecord(null, Station, true, false, false, Sub) == Station);
            Check("原處紀錄：沒紀錄、帶在身上 → 船上的；從別人手上接過來 → 船上的",
                HomeScope.ResolveOrigin(null, true, Station) == Sub && HomeScope.TakenRecord(null, null, false, true, false, Station) == Sub);
            Check("原處紀錄：剛生成的東西（開場的隨身裝備、機器剛做好的）不記原處",
                HomeScope.TakenRecord(null, null, false, false, true, Station) == null);

            // Salvage, the guard, Home & Harbor's machines.
            Check("拆解：哨站的東西不行；船上的、外面帶回來的可以",
                !HomeScope.MaySalvage(Station) && HomeScope.MaySalvage(Sub) && HomeScope.MaySalvage(Away));
            Check("物歸原處的把關不看 <Storage>（關掉、沒管的 bot、不在船上、找不到櫃子都一樣）：bot 不把船上的收進哨站、哨站的收進船上；玩家不擋",
                HomeScope.GuardRefuses(false, true, Sub, Station) && HomeScope.GuardRefuses(false, true, Station, Sub) &&
                !HomeScope.GuardRefuses(true, true, Sub, Station) && !HomeScope.GuardRefuses(false, true, Sub, Sub) && !HomeScope.GuardRefuses(false, true, Away, Station));
            // 2.22.7 (K4, H1): the type names are Home & Harbor's adapter's (HomeFacts); declared only while the DLC is enabled.
            bool harbor = HomeFacts.MachineTypeCount > 0;
            Check(harbor ? "Home & Harbor 的工作站、畜欄、種植箱（資源產生器）不當櫃子；一般櫃子照舊" : "沒有 Home & Harbor：沒有東西算居民的機器；一般櫃子照舊",
                HomeScope.IsHarborMachineType(new[] { HomeAndHarbor.Workstation, HomeAndHarbor.ResourceGenerator, "ItemComponent", "Object" }) == harbor &&
                HomeScope.IsHarborMachineType(new[] { HomeAndHarbor.CreatureGenerator, HomeAndHarbor.ResourceGenerator, "ItemComponent", "Object" }) == harbor &&
                !HomeScope.IsHarborMachineType(new[] { "ItemContainer", "ItemComponent", "Object" }));
        }
    }
}
