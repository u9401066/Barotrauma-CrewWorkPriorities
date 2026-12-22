using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What the crew knows of a contact (2.21.1). 6b, &lt;StationFixes track trackseconds&gt;: two kinds of freshness. Where to
    /// look (the watch's facing, the lead threat, the battle callouts) keeps a contact for trackseconds after it was last
    /// seen, by where it was then (not where it is now: nobody sees that); firing (far fire, a turret's threat, a boss
    /// fight) still needs a contact the crew saw within ContactMemory (15 s). Off: both are 15 s, 2.21.0. 6c,
    /// &lt;StationFixes sonarhide&gt;: what vanilla never shows on the sonar (CharacterParams.HideInSonar) isn't spotted on it.
    /// </summary>
    internal static partial class Gunnery
    {
        /// <summary>The mechanism the 6b/6c audit lines name.</summary>
        private const string TrackMechanism = "砲塔值班";
        /// <summary>No sonar operator (a hostile the sonar doesn't show).</summary>
        private static readonly List<(Character who, Sonar sonar)> NoSonars = new List<(Character who, Sonar sonar)>();
        /// <summary>Leads already written as followed by their last seen position this round (one line each).</summary>
        private static readonly HashSet<Character> staleNoted = new HashSet<Character>();
        /// <summary>Hidden hostiles already written as skipped by the sonar this round (one line each).</summary>
        private static readonly HashSet<Character> hiddenNoted = new HashSet<Character>();

        /// <summary>Round start: forgets the round's lines.</summary>
        private static void ResetTrack()
        {
            staleNoted.Clear();
            hiddenNoted.Clear();
        }

        /// <summary>How long a contact tells where to look: trackseconds, never under ContactMemory (2.22.9: track is retired, always on).</summary>
        private static double TrackHorizon => Math.Max(Fixes.TrackSeconds.Value, ContactMemory);

        /// <summary>A contact is forgotten after this: ContactForget, or the track horizon when that is longer.</summary>
        private static double ForgetAfter => Math.Max(ContactForget, TrackHorizon);

        /// <summary>The crew knows where to look for this hostile: seen within the track horizon.</summary>
        private static bool Tracked(Character enemy, double now) =>
            contacts.TryGetValue(enemy, out var contact) && now - contact.Seen <= TrackHorizon;

        /// <summary>2.23.0 (the station's alert): the hostile is a contact the crew still tracks.</summary>
        internal static bool HasContact(Character enemy) => Tracked(enemy, Timing.TotalTime);

        /// <summary>
        /// Where the crew thinks the hostile is: where it was last seen once that is longer ago than ContactMemory, else where
        /// it is (a fresh contact, or no contact at all).
        /// </summary>
        private static Vector2 PosOf(Character enemy, double now) =>
            enemy != null && contacts.TryGetValue(enemy, out var contact) && now - contact.Seen > ContactMemory ? contact.Pos : enemy?.WorldPosition ?? Vector2.Zero;

        /// <summary>
        /// The lead threat is a contact out of sight (6b): counted for the round report, and one line per hostile per round
        /// saying the watch follows its last seen bearing.
        /// </summary>
        private static void NoteStaleLead(Submarine mainSub, double now)
        {
            if (lead == null || !Awareness.Enabled || Known(lead, now) || !contacts.TryGetValue(lead, out var contact)) { return; }
            Audit.Count(TrackMechanism, "領頭敵人照最後方位（次）");
            if (!staleNoted.Add(lead)) { return; }
            Log($"[CWP 射界] 追蹤：{lead.DisplayName} 已 {now - contact.Seen:0} 秒沒看到，照最後看到的 {Where(lead, mainSub)} 盯著（不開火；機制：{TrackMechanism} track {TrackHorizon:0} 秒）", Color.LightBlue);
        }

        /// <summary>
        /// The sonar can't show this hostile (6c): vanilla skips CharacterParams.HideInSonar when it draws the sonar. Counted,
        /// and one line per hostile per round (2.22.9: sonarhide is retired, always on).
        /// </summary>
        private static bool SonarHidden(Character enemy)
        {
            if (enemy?.Params == null || !enemy.Params.HideInSonar) { return false; }
            Audit.Count(TrackMechanism, "聲納看不到的不算（次）");
            if (hiddenNoted.Add(enemy)) { Log($"[CWP 射界] 聲納：{enemy.DisplayName} 在聲納上不顯示（原版 HideInSonar），不算聲納發現（機制：{TrackMechanism} sonarhide）", Color.LightBlue); }
            return true;
        }
    }
}
