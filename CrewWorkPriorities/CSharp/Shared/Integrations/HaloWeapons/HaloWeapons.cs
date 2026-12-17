using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// HaloWeapons (workshop 2613399046, 1.2; 2.22.2 §21.5, §24.3). Its UNSC Hemostatic Foam (haloitem.xml) is used in the
    /// health interface and declares SuitableTreatment for bleeding, burns, lacerations, bite wounds and gunshot wounds, but
    /// its healing effects are target="Character": vanilla turns such an effect onto whoever uses the item
    /// (ItemComponent.ApplyStatusEffects, Barotrauma/BarotraumaShared/SharedSource/Items/Components/ItemComponent.cs:1061 @
    /// v1.15.40.0, Ref R13). On oneself it works; given to someone else it heals the giver. Whether that is the author's
    /// intent can't be told for sure, so by the user's policy nothing is patched: bots use it only on themselves
    /// (<see cref="TreatmentFacts"/>), players are unaffected, and cwp_compat lists it as 「未修」. Its items' roles are
    /// declared from their definitions.
    /// </summary>
    internal sealed class HaloWeapons : CodeAdapter
    {
        /// <summary>The foam.</summary>
        private static readonly Identifier Foam = "hemostaticfoam".ToIdentifier();

        /// <summary>Wraps the data adapter.</summary>
        public HaloWeapons(DataAdapter data) : base(data) { }

        /// <summary>The foam only on oneself; the items' roles.</summary>
        public override void Declare(Facts facts)
        {
            if (ItemPrefab.Prefabs.ContainsKey(Foam)) { facts.SelfOnly(Foam); }
            DeclareRoles(facts, OwnItems());
        }

        /// <summary>One "未修" entry: the foam (listed, nothing changed).</summary>
        public override IEnumerable<ContentFix> Fixes()
        {
            yield return new ContentFix
            {
                Id = "haloweapons.foam.selfonly",
                Reason = "未修：UNSC Hemostatic Foam 給別人用時效果落在使用者身上（不確定是否本意；bot 只對自己用）",
                Switch = Key,
                Apply = null,
            };
        }
    }
}
