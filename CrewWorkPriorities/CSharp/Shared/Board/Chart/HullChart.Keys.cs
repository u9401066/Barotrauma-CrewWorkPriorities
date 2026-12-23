// 2.22.8 K6 (FIXPLAN-1218 §3.1 8S-3, <BoardFixes dockhulls>): the chart's room keys. Vanilla builds the docking passage's two
// temporary hulls and frees their ids right away (v1.15.40.0 DockingPort.cs:714 and :848, hulls[i].FreeID(); Entity.cs:311-334
// removes the id from the entity dictionary and sets IdFreed, Entity.cs:41; Ref R124). The next entity made takes the same id,
// so the two passage hulls (and whatever came after them) share an id: the chart (HullGraph.Index keeps the first room of an
// id) merged them, and at Milda the board said 「海圖說走不到，逐間搜尋說走得到」 for the dock passage (selfcheck-7). With
// dockhulls a hull whose id was freed gets a key of its own above any entity id (ids are ushort), and the path cache, keyed by
// game ids, is not asked for it. With the switch off every key is hull.ID, the 2.22.7 chart.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The chart's room keys: the entity id, or a key of its own for a hull whose id vanilla freed (8S-3).</summary>
    internal static partial class HullChart
    {
        /// <summary>The first synthetic key: above every entity id (Entity.ID is a ushort).</summary>
        public const int FreedKeyBase = 70000;

        /// <summary>The synthetic keys given this round (hull → key) and back.</summary>
        private static Dictionary<Hull, int> freedKeys => Mine.freedKeys;
        private static Dictionary<int, Hull> freedHulls => Mine.freedHulls;
        /// <summary>The id-clash line was said this round.</summary>
        private static ref bool clashSaid => ref Mine.clashSaid;

        /// <summary>Hulls with a freed id in the chart at the last build (the self-check / F3 count).</summary>
        internal static int FreedRooms { get => Mine.FreedRooms; private set => Mine.FreedRooms = value; }

        /// <summary>
        /// The chart's key of <paramref name="hull"/>: its entity id, or (dockhulls on, the id freed by vanilla) a key of its
        /// own from <see cref="FreedKeyBase"/>, the same for that hull all round. 0: no hull.
        /// </summary>
        internal static int KeyOf(Hull hull)
        {
            if (hull == null) { return 0; }
            if (!hull.IdFreed || !Fixes.BoardDockHulls.On) { return hull.ID; }
            if (freedKeys.TryGetValue(hull, out int key)) { return key; }
            key = FreedKeyBase + freedKeys.Count;
            while (freedHulls.ContainsKey(key)) { key++; }
            freedKeys[hull] = key;
            freedHulls[key] = hull;
            return key;
        }

        /// <summary>The hull of a chart key (a synthetic key, or an entity id); null: none now.</summary>
        internal static Hull HullOfKey(int key) =>
            key >= FreedKeyBase ? (freedHulls.TryGetValue(key, out var h) && !h.Removed ? h : null) : Leases.HullOf(key);

        /// <summary>The path cache (keyed by entity ids) may answer for this hull: dockhulls off, or its id not freed.</summary>
        private static bool CacheKnows(Hull hull) => hull == null || !hull.IdFreed || !Fixes.BoardDockHulls.On;

        /// <summary>
        /// At a build: counts the freed-id hulls in the chart, forgets the keys of removed ones, and says once a round when two
        /// rooms of the chart share an entity id 「ID 撞號（港口通道）」 (with dockhulls off: that the chart merges them).
        /// </summary>
        private static void CheckKeys()
        {
            int freed = 0, clashes = 0;
            var seen = new HashSet<int>();
            foreach (var hull in Hull.HullList)
            {
                if (!InChart(hull)) { continue; }
                if (hull.IdFreed) { freed++; }
                if (!seen.Add(hull.ID)) { clashes++; }
            }
            FreedRooms = freed;
            if (freedKeys.Count > 32)
            {
                var gone = new List<Hull>();
                foreach (var h in freedKeys.Keys) { if (h.Removed) { gone.Add(h); } }
                foreach (var h in gone)
                {
                    freedHulls.Remove(freedKeys[h]);
                    freedKeys.Remove(h);
                }
            }
            if (clashes == 0 || clashSaid) { return; }
            clashSaid = true;
            // dockhulls on: the clash is handled, so the line is Detail (no orange self-check
            // line for a case that is not wrong); off: the chart really merges rooms (Key).
            if (Fixes.BoardDockHulls.On)
            {
                Log.Detail(LogArea.Board, $"[CWP 工作板] 海圖 ID 撞號（港口通道）：{clashes} 間和別的房間同號，改用自己的編號（共 {freed} 間）");
                return;
            }
            Log.Key(LogArea.Board, $"[CWP 工作板] 自檢：海圖 ID 撞號（港口通道）：{clashes} 間和別的房間同號，海圖把它們當成同一間（dockhulls 關閉）", Color.Orange);
        }

        /// <summary>Round start: the synthetic keys and the line (with <see cref="Reset"/>).</summary>
        private static void ResetKeys()
        {
            freedKeys.Clear();
            freedHulls.Clear();
            clashSaid = false;
            FreedRooms = 0;
        }
    }
}
