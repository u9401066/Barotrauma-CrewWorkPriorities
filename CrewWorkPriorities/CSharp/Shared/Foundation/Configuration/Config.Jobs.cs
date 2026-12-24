using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Which profile a bot works by: his own, his job's, or (2.27.0, M21) that of the listed job with the same main skill.</summary>
    internal static partial class Config
    {
        /// <summary>Returns the profile for a bot, or null when the bot keeps vanilla behaviour.</summary>
        public static Profile GetProfile(Character character)
        {
            if (!Enabled || character?.Info == null) { return null; }
            if (CharacterProfiles.TryGetValue(character.Name ?? "", out var byName)) { return byName; }
            var job = character.Info.Job?.Prefab?.Identifier ?? Identifier.Empty;
            if (!job.IsEmpty && JobProfiles.TryGetValue(job, out var byJob)) { return byJob; }
            // Unmapped jobs (modded ones) on our crew still work instead of idling: as the job with the same main skill does, else the default.
            if (DefaultProfile == null || !character.OnOurTeam()) { return null; }
            return ProfileBySkill(character.Info.Job?.PrimarySkill?.Identifier ?? Identifier.Empty) ?? DefaultProfile;
        }

        /// <summary>The profile by main skill, for jobs without a &lt;Job&gt; line; made anew at every load.</summary>
        private static Dictionary<Identifier, Profile> skillProfiles = new Dictionary<Identifier, Profile>();

        /// <summary>
        /// 2.27.0 (M21): the profile of the first mapped job (in the file's order) whose main skill is this: a mod's armourer has
        /// weapons, so he works as the security officer does. Null when no mapped job has it.
        /// </summary>
        internal static Profile ProfileBySkill(Identifier skill) => skillProfiles.TryGetValue(skill, out var p) ? p : null;

        private static Dictionary<Identifier, Profile> BySkill(IEnumerable<KeyValuePair<Identifier, Profile>> jobs)
        {
            var bySkill = new Dictionary<Identifier, Profile>();
            foreach (var job in jobs)
            {
                if (JobPrefab.Prefabs.TryGet(job.Key, out var prefab) && prefab.PrimarySkill != null) { bySkill.TryAdd(prefab.PrimarySkill.Identifier, job.Value); }
            }
            return bySkill;
        }
    }
}
