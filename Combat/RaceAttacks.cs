using System.Collections.Generic;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// Every unit gets its race's innate attack(s) for free, always available regardless of
    /// equipment; weapons grant additional attacks on top of these. Generalized from one Move
    /// per Race to a list, on request - summoned creatures can now have a real kit of several
    /// moves (e.g. the Dusk Roachlin's Claw Crush/Leap/Syphon), not just a single attack, the
    /// same way a hero's weapon grants several. A summon still can't cast SpellCards from a
    /// hand (no deck/hand exists for one), but costing MP on top of AP - same as a hero's spell -
    /// is exactly what several of these new multi-move kits do, per the request that added them.
    /// </summary>
    public static class RaceAttacks
    {
        private static readonly Dictionary<Race, List<Move>> InnateMoves = new Dictionary<Race, List<Move>>
        {
            [Race.Human] = new List<Move> { new Move(
                "Punch", "A quick jab - very little behind it, but reliable, and a strong enough puncher can put the target flat on their back.",
                apCost: 1, mpCost: 0, range: 1,
                baseAccuracy: 0.95f, baseDamage: 1, damageType: DamageType.Blunt, strengthDivisor: 5f,
                critChance: 0.01f, critMultiplier: 3f,
                knockbackBase: 1, knockbackDamagePerTile: 5,
                canInflictKnockdown: true, knockdownChanceIfStrongerStr: 0.80f, knockdownChanceOtherwise: 0.02f,
                knockdownStandUpApCost: 1) { AttackType = AttackType.Melee } },

            [Race.Lethios] = new List<Move> { new Move(
                "Bite", "A vicious, hard-to-land bite - but when it connects, it's devastating and draws heavy blood.",
                apCost: 1, mpCost: 0, range: 1,
                baseAccuracy: 0.40f, baseDamage: 12, damageType: DamageType.Sharp, strengthDivisor: 2f,
                critChance: 0.25f, critMultiplier: 3f,
                inflictsStatusEffect: "Bleeding", bleedRank: StatusRank.Moderate) { AttackType = AttackType.Melee } },

            [Race.Vectium] = new List<Move> { new Move(
                "Swipe", "A precise claw strike - far more reliable than a bite and quicker to find a vital spot, though it draws less blood.",
                apCost: 1, mpCost: 0, range: 1,
                baseAccuracy: 0.80f, baseDamage: 3, damageType: DamageType.Sharp, strengthDivisor: 1.5f,
                critChance: 0.40f, critMultiplier: 3f,
                inflictsStatusEffect: "Bleeding", bleedRank: StatusRank.Minor) { AttackType = AttackType.Melee } },

            // Summoned-creature races (not playable heroes) get their attack list the same way -
            // via their race's innate moves - since summons don't have cards/weapons of their
            // own. Dusk Roachlin is the first to get a real multi-move kit (Claw Crush/Leap) -
            // see Game1.CastLeap/ExecuteLeapOntoUnit/ExecuteLeapToTile for Leap's own dedicated
            // targeting, and RoachlinSyphon below (deliberately NOT in this list - see its own
            // doc comment) for the third move of the kit, Syphon.
            [Race.Roachlin] = new List<Move>
            {
                // 1:1 STR scaling, on request (see Units.Summons.DuskRoachlin's own Strength =
                // 9) - baseDamage 0, strengthDivisor 1f, so damage is simply EffectiveStrength
                // itself (9 at baseline). Previously a flat 5 + STR/2.5 (~8 at the old STR of 8) -
                // same rough output, just expressed as a direct 1:1 ratio instead of a
                // base-plus-divisor formula, same new convention applied to every other beast's
                // own main attack below (see each one's own comment).
                new Move("Claw Crush", "A crushing clawed strike aimed to wound.",
                    apCost: 1, mpCost: 0, range: 1,
                    baseAccuracy: 0.90f, baseDamage: 0, damageType: DamageType.Sharp, strengthDivisor: 1f,
                    inflictsStatusEffect: "Bleeding", bleedRank: StatusRank.Weak, statusEffectChance: 0.15f) { AttackType = AttackType.Melee },
                new Move("Leap", "Wings hidden along its back unfurl - not for flight, just for distance - as it pounces toward its mark.",
                    apCost: 2, mpCost: 3, range: 3,
                    baseAccuracy: 1f, baseDamage: 0, isLeap: true) { AttackType = AttackType.Melee },
            },

            // Shadow Weave reworked into a cone, on request ("The caster targets a tile, and
            // shoots an 'Area of effect' shadow that damages anything in its path, towards the
            // target. It should have a radius of three tiles.") - Move.HitsCone's reach IS its
            // Range (see Frost Blast, WeaponCatalog.cs, the game's other cone attack), so "radius
            // of three tiles" is just Range: 3, unchanged from before. Damage type changed from
            // Magical to the new Dark (Combat.DamageType) per "should deal DARK magic damage" -
            // INT scaling (intelligenceDivisor) also unchanged, since "Scales off of the Priest's
            // INT" describes keeping the existing scaling, not re-deriving new numbers.
            [Race.DuskRoachlinPriest] = new List<Move> { new Move(
                "Shadow Weave", "A cone of living shadow, scouring everything between caster and target.",
                apCost: 1, mpCost: 0, range: 3,
                baseAccuracy: 0.75f, baseDamage: 3, damageType: DamageType.Dark, intelligenceDivisor: 3.5f,
                hitsCone: true, animationType: AttackAnimationType.Shooting) { AttackType = AttackType.Ranged } },

            // Consume moved to Combat.AbilityCatalog (on request): it was originally an innate
            // Move here, but since it only ever does anything while standing on a grass tile,
            // it's really the same shape as a Rank-granted Ability (something a unit just HAS,
            // shown only when it can currently do something) rather than an always-present
            // attack-menu move - see AbilityCatalog.ConsumeGrass.
            [Race.AetherfluffBeetle] = new List<Move>
            {
                new Move("Nudge", "A harmless little bump - this creature isn't built to fight.",
                    apCost: 1, mpCost: 0, range: 1,
                    baseAccuracy: 0.90f, baseDamage: 0, damageType: DamageType.Blunt) { AttackType = AttackType.Melee },
            },

            // 1:1 STR scaling, on request: each of these beasts' main attack is now baseDamage 0,
            // strengthDivisor 1f - damage is simply EffectiveStrength itself - with that STR
            // value set (see each one's own Units.Summons.* constructor) to whatever the attack
            // used to deal at the beast's OLD Strength, so moving to the new flat-ratio
            // convention didn't change actual combat output, just how it's expressed. Cinder
            // Dust (LanternmothCinderwing) and Shadow Weave (DuskRoachlinPriest) are deliberately
            // excluded - both scale with Intelligence, not Strength, as actual caster-type
            // attacks, not beasts throwing their own weight around; Nudge (AetherfluffBeetle) is
            // excluded too - 0 damage either way, "this creature isn't built to fight."
            // Maul buffed on request ("Bearat's MAUL deals very little damage. It should be much
            // higher, as this should be a simple 'attack' summon. Additionally, 'Maul' should
            // have a decent chance to stun. Also add a bleeding chance."): still flat 1:1 STR
            // (strengthDivisor 1f, no BaseDamage), just off a much higher Strength now (see
            // Units.Summons.Bearat - raised 11 -> 18) rather than a new formula. 20% Stunned
            // (matching the "decent chance to stun" every Blunt weapon with a stun chance
            // already uses, e.g. Warhammer/Mace in WeaponCatalog) as the main InflictsStatusEffect,
            // plus a 25% Bleeding roll (Minor, same rank Brambleboar's own Gore uses) as the
            // independent SecondaryStatusEffect (e.g. Ice Spike's own main+secondary status shape)
            // so a single hit can land a stun, a bleed, both, or neither.
            [Race.Bearat] = new List<Move> { new Move(
                "Maul", "A heavy, clubbing swipe from a thick-hided brute.",
                apCost: 1, mpCost: 0, range: 1,
                baseAccuracy: 0.75f, baseDamage: 0, damageType: DamageType.Blunt, strengthDivisor: 1f,
                inflictsStatusEffect: "Stunned", statusEffectChance: 0.20f, statusDurationTurns: 1,
                secondaryStatusEffect: "Bleeding", secondaryStatusEffectChance: 0.25f, bleedRank: StatusRank.Minor) { AttackType = AttackType.Melee } },

            [Race.MirebackSlogger] = new List<Move> { new Move(
                "Shove", "Puts its full armored weight behind a crushing push.",
                apCost: 1, mpCost: 0, range: 1,
                baseAccuracy: 0.70f, baseDamage: 0, damageType: DamageType.Blunt, strengthDivisor: 1f,
                knockbackBase: 1, knockbackDamagePerTile: 3) { AttackType = AttackType.Melee } },

            // Ember Spray added on request: "give it one mid-range fire attack which deals a
            // small amount of fire damage, and has a chance to burn the unit and/or the tile."
            // Mid-range: 4, a tile further than Cinder Dust's own 3. Small Fire damage (2 +
            // INT/4, weaker scaling than Cinder Dust's INT/3.2 since this move's value is split
            // with its two burn chances): 35% Weak Burning on the unit (InflictsStatusEffect/
            // StatusEffectChance, same mechanism Flame Burst already uses) and, independently,
            // a 25% chance to ignite the target's own tile (new Move.TileIgniteChance/
            // AttackOutcome.IgnitesTargetTile/Game1.ApplyFireIgnitions - Flame Burst's own
            // IgnitesGrassInRadius is unconditional and radius-based, so it couldn't be reused
            // as-is for a single-target, chance-gated burn).
            [Race.LanternmothCinderwing] = new List<Move> {
                new Move(
                    "Cinder Dust", "Scatters a glowing, faintly searing dust at range.",
                    apCost: 1, mpCost: 0, range: 3,
                    baseAccuracy: 0.80f, baseDamage: 2, damageType: DamageType.Magical, intelligenceDivisor: 3.2f) { AttackType = AttackType.Ranged },
                new Move(
                    "Ember Spray", "Flings a spray of glowing embers that can catch flesh, grass, or both alight.",
                    apCost: 1, mpCost: 0, range: 4,
                    baseAccuracy: 0.75f, baseDamage: 2, damageType: DamageType.Fire, intelligenceDivisor: 4f,
                    inflictsStatusEffect: "Weak Burning", statusEffectChance: 0.35f, statusDurationTurns: 5)
                    { AttackType = AttackType.Ranged, TileIgniteChance = 0.25f },
            },

            [Race.Brambleboar] = new List<Move> { new Move(
                "Gore", "A thorn-backed charge that tears flesh and leaves it bleeding.",
                apCost: 1, mpCost: 0, range: 1,
                baseAccuracy: 0.75f, baseDamage: 0, damageType: DamageType.Sharp, strengthDivisor: 1f,
                inflictsStatusEffect: "Bleeding", bleedRank: StatusRank.Minor, statusEffectChance: 0.35f) { AttackType = AttackType.Melee } },

            [Race.SiltfinMawpike] = new List<Move> { new Move(
                "Snap Bite", "A fast, jagged-jawed bite from the shallows.",
                apCost: 1, mpCost: 0, range: 1,
                baseAccuracy: 0.80f, baseDamage: 0, damageType: DamageType.Sharp, strengthDivisor: 1f) { AttackType = AttackType.Melee } },

            [Race.GloamravenOssuary] = new List<Move> { new Move(
                "Precision Strike", "Dives onto a target up to 3 tiles away and lands beside it on the ground - hit or miss. A hit leaves it bleeding. Costs 1 AP. The further and higher the dive, the harder it hits but the less likely it is to land: a point-blank strike from the ground barely scratches but almost never misses; a dive from the Sky 3 tiles out is devastating but rarely connects.",
                apCost: 1, mpCost: 0, range: 3,
                baseAccuracy: 0.95f, baseDamage: 2, damageType: DamageType.Sharp, strengthDivisor: 4f,
                critChance: 0.30f, critMultiplier: 3f,
                inflictsStatusEffect: "Bleeding", bleedRank: StatusRank.Minor, statusEffectChance: 1f)
                // A dive. Reaches any target within 3 tiles that's at or below the Ossuary
                // (it can't dive upward). Damage and accuracy scale with dive steps (distance +
                // levels above the target). The dive itself is a flat 1 AP - the height's AP
                // cost is paid by climbing (Grounded -> Sky = 2 AP), so soar + full dive fits in
                // one 3-AP turn. Lands beside the target on the ground afterward, hit or miss.
                { AttackType = AttackType.Melee, HeightReachAboveSelf = 0.0, HeightReachBelowSelf = 99.0,
                  DamagePercentPerDiveStep = 1.25f, DiveStepAccuracyPenalty = 0.175f,
                  MovesAdjacentToTarget = true } },

            // Golem kit, on request. Golem Slam: heavy, scales with STR and DEF, big stun chance
            // (2 AP so a 3-AP golem can't slam twice a turn and chain stuns). Boulder Toss:
            // up to 4 tiles, ~60% to hit, fair STR damage, 20% stun.
            [Race.RootmossStonegloom] = new List<Move> {
                new Move(
                    "Golem Slam", "Brings its full stone weight down on an adjacent target. Hits harder the stronger and tougher the golem is (STR and DEF), and will likely stun the target for a turn.",
                    apCost: 2, mpCost: 0, range: 1,
                    baseAccuracy: 0.80f, baseDamage: 2, damageType: DamageType.Blunt, strengthDivisor: 1.5f,
                    inflictsStatusEffect: "Stunned", statusEffectChance: 0.60f, statusDurationTurns: 1)
                    { AttackType = AttackType.Melee, DefenseDivisor = 2f },
                new Move(
                    "Boulder Toss", "Tears loose a boulder and hurls it at a target up to 4 tiles away. Clumsy, but it hurts (scales with STR), with a chance to stun for a turn.",
                    apCost: 1, mpCost: 0, range: 4,
                    baseAccuracy: 0.60f, baseDamage: 2, damageType: DamageType.Blunt, strengthDivisor: 1.5f,
                    inflictsStatusEffect: "Stunned", statusEffectChance: 0.20f, statusDurationTurns: 1,
                    animationType: AttackAnimationType.Shooting)
                    { AttackType = AttackType.Ranged, AnimationArcPixels = 40f, AnimationProjectileScale = 2.2f } },
        };

        /// <summary>
        /// Syphon - the third move of the Dusk Roachlin's kit, only usable while "Pinning" (see
        /// Game1.CastSyphon) - deliberately kept OUT of InnateMoves/GetInnateMoves (so it never
        /// shows in the generic Attack Menu or AI's GetUsableAttacks): its real target is always
        /// the specific unit the Roachlin is currently pinning (StatusEffect.PinnedTarget), never
        /// a free choice from "every enemy in range" the generic attack-target list would offer,
        /// and its lifesteal + stacking self-buff (see CastSyphon) aren't expressible as plain
        /// Move/AttackResolver data anyway - this Move's BaseDamage/StrengthDivisor/DamageType
        /// are the only fields CastSyphon actually reads (via the normal GetDamage(roachlin,
        /// target) formula, same as any other move); BaseAccuracy is 1f (no roll, same as a trap
        /// trigger). Deliberately only a MILD +STR/5 modifier on top of its flat base - on
        /// request, NOT the full 1:1 ratio Claw Crush and every other beast's main attack now
        /// use (see InnateMoves above) - Syphon is the Roachlin's secondary, Pinning-only move,
        /// not its main attack.
        /// </summary>
        public static readonly Move RoachlinSyphon = new Move(
            "Syphon", "A sharp proboscis, driven deep - what it drains, the Roachlin keeps.",
            apCost: 1, mpCost: 2, range: 1,
            baseAccuracy: 1f, baseDamage: 5, damageType: DamageType.Sharp, strengthDivisor: 5f)
        { AttackType = AttackType.Melee };

        public static List<Move> GetInnateMoves(Race race) => InnateMoves[race];
    }
}
