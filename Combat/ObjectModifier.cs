using System;
using System.Collections.Generic;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// A modifier attached to one individual object - a weapon, a piece of equipment, a map item,
    /// any Item (see Item.Modifiers) - changing its stats or giving it an extra effect. Lives on
    /// that one instance only: enchanting the Warrior's sword doesn't touch any other sword.
    ///
    /// Today's effects:
    ///   - OnHit bonus damage (e.g. Enchant Weapon): when an attack made WITH this item lands,
    ///     deal extra damage of OnHitDamageType = OnHitFlatDamage + Source's INT x
    ///     OnHitSourceIntScaling. OnHitPhysicalAttacksOnly limits it to the weapon's physical
    ///     (Sharp/Blunt) attacks.
    ///   - AttackPowerBonus: flat bonus to the weapon's own attacks' damage.
    /// More effect fields can be added here as new spells/items need them.
    /// </summary>
    public class ObjectModifier
    {
        /// <summary>Display name, also the stacking key: applying a modifier with the same Name replaces the old one rather than stacking.</summary>
        public string Name { get; init; }
        public string Description { get; init; }

        /// <summary>Whoever applied it (e.g. the Sorcerer who cast Enchant Weapon) - its INT drives OnHitSourceIntScaling. Null for a modifier an item simply comes with.</summary>
        public BaseUnit Source { get; init; }

        /// <summary>-1 = lasts until the match ends.</summary>
        public int TurnsRemaining { get; set; } = -1;

        public int AttackPowerBonus { get; init; }

        public int OnHitFlatDamage { get; init; }
        public float OnHitSourceIntScaling { get; init; }
        public DamageType OnHitDamageType { get; init; } = DamageType.Magical;
        public bool OnHitPhysicalAttacksOnly { get; init; }

        public bool HasOnHitDamage => OnHitFlatDamage > 0 || OnHitSourceIntScaling > 0f;

        /// <summary>Extra damage this modifier adds to a landed hit by `move` (0 if it doesn't apply to that move).</summary>
        public int GetOnHitDamage(Move move)
        {
            if (!HasOnHitDamage || (OnHitPhysicalAttacksOnly && !move.DamageType.IsPhysical()))
                return 0;
            int intelligence = Source?.EffectiveIntelligence ?? 0;
            return (int)Math.Round(OnHitFlatDamage + intelligence * OnHitSourceIntScaling);
        }

        /// <summary>One line per effect, for tooltips and the weapon picker - e.g. "+7 Magical damage on physical hits".</summary>
        public IEnumerable<string> DescribeEffects()
        {
            if (AttackPowerBonus != 0)
                yield return $"{AttackPowerBonus:+0;-0} attack damage";
            if (HasOnHitDamage)
            {
                int intelligence = Source?.EffectiveIntelligence ?? 0;
                int total = (int)Math.Round(OnHitFlatDamage + intelligence * OnHitSourceIntScaling);
                string scaling = OnHitSourceIntScaling > 0f && Source != null
                    ? $" ({OnHitFlatDamage} + {OnHitSourceIntScaling:0.##} x {Source.Name}'s INT {intelligence})"
                    : "";
                yield return $"+{total} {OnHitDamageType} damage on {(OnHitPhysicalAttacksOnly ? "physical " : "")}hits{scaling}";
            }
            if (TurnsRemaining > 0)
                yield return $"{TurnsRemaining} turn{(TurnsRemaining == 1 ? "" : "s")} left";
            else if (TurnsRemaining < 0)
                yield return "Lasts until the match ends";
        }

        // ------------------------------------------------------------ Catalog

        /// <summary>Enchant Weapon: physical hits with this weapon also deal 4 + 0.25 x caster INT Magical (arcane) damage, mitigated by RES.</summary>
        public static ObjectModifier CreateEnchantWeapon(BaseUnit caster) => new ObjectModifier
        {
            Name = "Enchanted",
            Description = "Arcane force woven into the weapon: its physical hits also deal arcane magic damage.",
            Source = caster,
            OnHitFlatDamage = 4,
            OnHitSourceIntScaling = 0.25f,
            OnHitDamageType = DamageType.Magical,
            OnHitPhysicalAttacksOnly = true,
        };
    }
}
