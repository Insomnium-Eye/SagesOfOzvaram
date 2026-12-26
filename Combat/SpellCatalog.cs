using System.Collections.Generic;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// Spell cards available: the full 15-card Sorcerer and Warrior rosters, plus the Generic
    /// Spells roster (GDD §4.1) - the kind of thing anyone could pick up without studying magic,
    /// so every one of those has RequiredClass null and shows up for every class's hand. Numbers
    /// are first-pass placeholders pending a balance pass, same as everywhere else. Several of
    /// these (Meditate's stacking/interrupt, Forced Sleep's wake condition, Conjure Potions'
    /// item creation, Execute's low-HP bonus, ...)
    /// describe mechanics with no execution system behind them yet - see Move.cs's non-attack
    /// fields for what IS captured as real data (heal amounts, granted AP, status duration)
    /// versus what's still prose-only.
    ///
    /// AP Cost convention (on request): every spell here costs a flat 1 AP, previously a mix of
    /// 1-4 depending on the spell. A new spell added below should default to `apCost: 1` the
    /// same way - only deviate with an explicit reason (and call it out in that spell's own
    /// comment/Description), since "every spell costs 1 AP" is now the standing rule, not just
    /// today's balance pass. `Move`'s own `apCost` parameter couldn't be given a language-level
    /// default of 1 (it's immediately followed by `mpCost`/`range`, which have none - C# requires
    /// every parameter after the first one with a default to also have one, and those two have no
    /// sensible default), so this has to stay a documented convention rather than something the
    /// compiler enforces. Weapon/racial moves (WeaponCatalog.cs/RaceAttacks.cs) are NOT spells
    /// and are untouched by this - their own AP costs vary by design (e.g. Sword Pierce's extra
    /// reach, Frost Blast's cone) and nothing here changes that.
    /// </summary>
    public static class SpellCatalog
    {
        public static readonly SpellCard ArcaneBolt = new SpellCard(
            "Arcane Bolt",
            "Deals 1 + INT/2 arcane magic damage to a target within 5 tiles.",
            HeroClass.Sorcerer,
            new Move("Arcane Bolt", "A bolt of raw arcane force.",
                apCost: 1, mpCost: 2, range: 5, baseAccuracy: 0.85f, baseDamage: 1,
                intelligenceDivisor: 2f, damageType: DamageType.Magical,
                animationType: AttackAnimationType.Shooting) { AttackType = AttackType.Ranged },
            "imgs/Cards/Spells/ArcaneBolt_CardArt");

        // --- Generic Spells: RequiredClass null, available to any class ---

        public static readonly SpellCard Meditate = new SpellCard(
            "Meditate",
            "Enter a meditative state: each turn, gain a stack of RES/DEF/INT/ACC/STR (up to 3 stacks). "
                + "Taking a hit for 10%+ of max HP interrupts it and loses all stacks. Cast again while "
                + "meditating to end it voluntarily instead, locking in the current bonus for 3 more turns.",
            requiredClass: null,
            new Move("Meditate", "Center yourself and let your focus build.",
                apCost: 1, mpCost: 3, range: 0, baseAccuracy: 1f, baseDamage: 0,
                inflictsStatusEffect: "Meditating", statusDurationTurns: 3, isMeditateSpell: true),
            "imgs/Cards/Spells/Meditate_CardArt");

        public static readonly SpellCard ForcedSleep = new SpellCard(
            "Forced Sleep",
            "Force yourself into Deep Sleep: immobilized, but heal 20% of max HP at the start of "
                + "every turn while asleep. Costs 1 AP to Wake Up early.",
            requiredClass: null,
            new Move("Forced Sleep", "Force yourself into a shallow, restorative sleep.",
                apCost: 1, mpCost: 4, range: 0, baseAccuracy: 1f, baseDamage: 0,
                healPercentMaxHP: 0.20f, inflictsStatusEffect: "Deep Sleep", isSleepSpell: true),
            "imgs/Cards/Spells/ForcedSleep_CardArt");

        public static readonly SpellCard ConjurePotions = new SpellCard(
            "Conjure Potions",
            "Places 1 minor HP potion, 1 minor MP potion, and 1 minor AP potion directly into the caster's inventory.",
            requiredClass: null,
            new Move("Conjure Potions", "Scrounge together a few minor potions from what's on hand.",
                apCost: 1, mpCost: 5, range: 0, baseAccuracy: 1f, baseDamage: 0,
                isConjurePotions: true),
            "imgs/Cards/Spells/ConjurePotions_CardArt");

        public static readonly SpellCard BandageWound = new SpellCard(
            "Bandage Wound",
            "Simple field first-aid: heals 8 HP and cures Bleeding. No training required - just steady hands and clean cloth.",
            requiredClass: null,
            new Move("Bandage Wound", "Wrap a wound tight to stop the bleeding.",
                apCost: 1, mpCost: 2, range: 0, baseAccuracy: 1f, baseDamage: 0,
                healFlat: 8, curesBleed: true),
            "imgs/Cards/Spells/BandageWound_CardArt");

        public static readonly SpellCard SecondWind = new SpellCard(
            "Second Wind",
            "A burst of adrenaline: gain 2 AP on your next turn.",
            requiredClass: null,
            new Move("Second Wind", "Push through the fatigue for one more push.",
                apCost: 1, mpCost: 3, range: 0, baseAccuracy: 1f, baseDamage: 0,
                grantedAP: 2),
            "imgs/Cards/Spells/SecondWind_CardArt");

        public static readonly SpellCard Brace = new SpellCard(
            "Brace",
            "Plant your feet and tense every muscle: +4 DEF/+4 RES for 1 turn. No shield required, just instinct.",
            requiredClass: null,
            new Move("Brace", "Brace for the incoming blow.",
                apCost: 1, mpCost: 2, range: 0, baseAccuracy: 1f, baseDamage: 0,
                inflictsStatusEffect: "Braced", statusDurationTurns: 1,
                defenseBuff: 4, resistanceBuff: 4),
            "imgs/Cards/Spells/Brace_CardArt");

        public static readonly SpellCard RallyCry = new SpellCard(
            "Rally Cry",
            "Shout encouragement to nearby allies: every adjacent ally gains +STR/+ACC for 2 turns.",
            requiredClass: null,
            new Move("Rally Cry", "A shout that puts steel back in the spine.",
                apCost: 1, mpCost: 3, range: 1, baseAccuracy: 1f, baseDamage: 0,
                hitsAllAdjacent: true, targetsAllies: true,
                inflictsStatusEffect: "Rallied", statusDurationTurns: 2,
                strengthBuff: 4, accuracyBuff: 15),
            "imgs/Cards/Spells/RallyCry_CardArt");

        public static readonly SpellCard SteadyHands = new SpellCard(
            "Steady Hands",
            "A moment of focused concentration: +Accuracy for 2 turns. Safer than Meditate, but far less potent.",
            requiredClass: null,
            new Move("Steady Hands", "Breathe. Focus. Steady your hands.",
                apCost: 1, mpCost: 2, range: 0, baseAccuracy: 1f, baseDamage: 0,
                inflictsStatusEffect: "SteadyHands", statusDurationTurns: 2,
                accuracyBuff: 20),
            "imgs/Cards/Spells/SteadyHands_CardArt");

        // --- Sorcerer Spells: burst arcane/elemental damage plus magical utility ---

        public static readonly SpellCard ManaShield = new SpellCard(
            "Mana Shield",
            "Grants a shield that redirects incoming damage to MP instead of HP. Toggle it off on your own "
                + "turn at will; it breaks automatically once your MP is depleted. Costs 5 MP to cast.",
            HeroClass.Sorcerer,
            new Move("Mana Shield", "Wrap yourself in a ward of raw mana.",
                apCost: 1, mpCost: 5, range: 0, baseAccuracy: 1f, baseDamage: 0,
                inflictsStatusEffect: "Mana Shielded", isManaShield: true),
            "imgs/Cards/Spells/ManaShield_CardArt");

        public static readonly SpellCard Blink = new SpellCard(
            "Blink",
            "Teleport up to 3 tiles in an instant - a burst of mobility with no attack attached.",
            HeroClass.Sorcerer,
            new Move("Blink", "Fold the space between here and there.",
                apCost: 1, mpCost: 3, range: 3, baseAccuracy: 1f, baseDamage: 0,
                targetsAllies: true, isBlink: true),
            "imgs/Cards/Spells/Blink_CardArt");

        public static readonly SpellCard FlameBurst = new SpellCard(
            "Flame Burst",
            "Erupts in a 3-tile ring of fire around the caster, dealing low fire damage to every enemy caught in "
                + "it with a 70% chance to inflict Burning for 5 turns (worsening every 3 turns; re-burning a target resets the timer), and setting every grass tile in range alight.",
            HeroClass.Sorcerer,
            new Move("Flame Burst", "A bloom of fire blasts outward from the caster in every direction.",
                apCost: 1, mpCost: 4, range: 0, baseAccuracy: 0.85f, baseDamage: 3,
                intelligenceDivisor: 4f, damageType: DamageType.Fire,
                hitsRadiusAroundSelf: 3, inflictsStatusEffect: "Weak Burning", statusEffectChance: 0.70f,
                statusDurationTurns: 5, ignitesGrassInRadius: true, requiresTarget: false) { AttackType = AttackType.Ranged },
            "imgs/Cards/Spells/Flames_CardArt");

        public static readonly SpellCard IceSpike = new SpellCard(
            "Ice Spike",
            "Shoots a spike of ice: moderate Frost damage plus a little Sharp damage, with a 75% chance to inflict Weak Frostbite for 3 turns and a small chance to cause Bleeding.",
            HeroClass.Sorcerer,
            // Main hit: moderate magical Frost (7 + INT/2.5). Secondary: a minimal Sharp
            // component that scales poorly with STR (1 + 0.09 x STR). Its main purpose is
            // Frostbite (75%, Weak, 3 turns); 5% Bleeding on top.
            new Move("Ice Spike", "A shard of ice, hard and fast enough to punch straight through.",
                apCost: 1, mpCost: 3, range: 4, baseAccuracy: 0.85f, baseDamage: 7,
                intelligenceDivisor: 2.5f, damageType: DamageType.Frost,
                inflictsStatusEffect: "Weak Frostbite", statusEffectChance: 0.75f, statusDurationTurns: 3,
                bleedRank: StatusRank.Weak,
                animationType: AttackAnimationType.Shooting,
                secondaryBaseDamage: 1, secondaryDamageType: DamageType.Sharp, secondaryStrengthScaling: 0.09f,
                secondaryStatusEffect: "Bleeding", secondaryStatusEffectChance: 0.05f) { AttackType = AttackType.Ranged },
            "imgs/Cards/Spells/IceSpike_CardArt");

        public static readonly SpellCard ChainLightning = new SpellCard(
            "Chain Lightning",
            "Strikes the target with Electric damage, then chains 3-5 times: each jump hits a unit within 2 tiles of the last one struck for reduced damage. Any unit can be caught in the chain, allies included.",
            HeroClass.Sorcerer,
            // Primary hit: 8 + INT/3 Electric. Then a 3-5 roll of jumps, each to a random
            // unhit unit within 2 tiles of the last one struck, at 60% damage.
            new Move("Chain Lightning", "Lightning that doesn't stop at just one target.",
                apCost: 1, mpCost: 5, range: 4, baseAccuracy: 0.80f, baseDamage: 8,
                intelligenceDivisor: 3f, damageType: DamageType.Electric,
                inflictsStatusEffect: "Shocked", statusEffectChance: 0.15f,
                animationType: AttackAnimationType.Shooting,
                chainJumpsMin: 3, chainJumpsMax: 5, chainRange: 2, chainDamageMultiplier: 0.6f) { AttackType = AttackType.Ranged },
            "imgs/Cards/Spells/ChainLightning_CardArt");

        public static readonly SpellCard EnchantWeapon = new SpellCard(
            "Enchant Weapon",
            "Enchants one weapon of a unit within range (yourself included): its physical hits also deal arcane magic damage (4 + 0.25 x the caster's INT), until the match ends.",
            HeroClass.Sorcerer,
            new Move("Enchant Weapon", "Weave arcane force into cold steel.",
                apCost: 1, mpCost: 4, range: 3, baseAccuracy: 1f, baseDamage: 0,
                targetsAllies: true, isEnchantWeapon: true),
            "imgs/Cards/Spells/EnchantWeapon_CardArt");

        public static readonly SpellCard Fireball = new SpellCard(
            "Fireball",
            "Channel for 3 turns, then launch a slow fireball at a tile. It explodes on impact: heavy Fire damage, burns, and flames in a wide area.",
            HeroClass.Sorcerer,
            // Heavy, high INT scaling: 14 + INT/1.5. Never misses (the explosion just lands).
            new Move("Fireball", "Fire given form and hurled with intent.",
                apCost: 1, mpCost: 6, range: 9, baseAccuracy: 1f, baseDamage: 14,
                intelligenceDivisor: 1.5f, damageType: DamageType.Fire,
                inflictsStatusEffect: "Moderate Burning", statusEffectChance: 1f, statusDurationTurns: 5,
                requiresTarget: false, unavoidable: true)
            {
                AttackType = AttackType.Ranged,
                ChannelOtherUnitTurns = 3,
                Projectile = new ProjectileSpec
                {
                    InitialTiles = 3,
                    TilesPerTurn = 1,
                    ExplosionRadius = 4,
                    ExplosionInnerRadius = 2,
                    OuterDamageMultiplier = 0.75f,
                    InnerStatusChance = 1f,
                    OuterStatusChance = 0.40f,
                    PlacesFlames = true,
                    MapDescription = "A slow ball of fire drifting toward its target.",
                },
            },
            "imgs/Cards/Spells/Fireball_CardArt");

        public static readonly SpellCard FrostNova = new SpellCard(
            "Frost Nova",
            "A wave of frost bursts out 4 tiles around the caster, dealing very low Frost damage to every unit caught in it and always inflicting Ice Nova for 3 turns (-5% Speed and Evasion), with a 5% chance of Weak Frostbite.",
            HeroClass.Sorcerer,
            // Same shape as Flame Burst (radius around the caster, no target), but larger (4) and
            // Unavoidable so Ice Nova really lands on everyone in range. Low damage: 2 + INT/5.
            new Move("Frost Nova", "The air itself freezes outward in a ring.",
                apCost: 1, mpCost: 4, range: 0, baseAccuracy: 1f, baseDamage: 2,
                intelligenceDivisor: 5f, damageType: DamageType.Frost,
                hitsRadiusAroundSelf: 4, inflictsStatusEffect: StatusEffect.IceNovaName, statusEffectChance: 1f,
                statusDurationTurns: 3, requiresTarget: false,
                secondaryStatusEffect: "Weak Frostbite", secondaryStatusEffectChance: 0.05f,
                unavoidable: true) { AttackType = AttackType.Ranged },
            "imgs/Cards/Spells/FrostNova_CardArt");

        public static readonly SpellCard ArcaneShield = new SpellCard(
            "Arcane Shield",
            "Conjure a shimmering ward of arcane force around yourself or an ally within 3 tiles, absorbing 8 + INT/3 damage before it touches their HP.",
            HeroClass.Sorcerer,
            new Move("Arcane Shield", "Bend light and force into a barrier.",
                apCost: 1, mpCost: 3, range: 3, baseAccuracy: 1f, baseDamage: 8,
                intelligenceDivisor: 3f, damageType: DamageType.Magical,
                targetsAllies: true, isAllyShield: true),
            "imgs/Cards/Spells/ArcaneShield_CardArt");

        /// <summary>Not in the deck right now - Stilled Tongue took its slot (and card ID). Kept for when the "Cursed" affliction is implemented (see README TO DO).</summary>
        public static readonly SpellCard Curse = new SpellCard(
            "Curse",
            "Lays a curse on a distant target, lowering their Strength and Accuracy for 3 turns.",
            HeroClass.Sorcerer,
            new Move("Curse", "Whisper a hex that saps strength and steadiness alike.",
                apCost: 1, mpCost: 3, range: 4, baseAccuracy: 0.85f, baseDamage: 0,
                inflictsStatusEffect: "Cursed", statusEffectChance: 0.80f, statusDurationTurns: 3) { AttackType = AttackType.Ranged },
            "imgs/Cards/Spells/Curse_CardArt");

        public static readonly SpellCard StilledTongue = new SpellCard(
            "Stilled Tongue",
            "Silence a target: no spells or abilities for 1-4 turns. Attacks and items still work. Can be resisted.",
            HeroClass.Sorcerer,
            // No hit roll - the only roll is the 75% Silence chance, scaled by INT vs RES.
            new Move("Stilled Tongue", "Words die in the throat before they can be spoken.",
                apCost: 1, mpCost: 3, range: 4, baseAccuracy: 1f, baseDamage: 0,
                inflictsStatusEffect: StatusEffect.SilencedName, statusEffectChance: 0.75f,
                unavoidable: true)
            {
                AttackType = AttackType.Ranged,
                // Stilled Tongue's own rule: the next turn is certain, then a coin flip at the end
                // of each turn, 4 turns at most. Other Silence sources set their own.
                StatusRollingDuration = new RollingDuration { GuaranteedTurns = 1, MaxTurns = 4, ContinueChance = 0.5f },
            },
            "imgs/Cards/Spells/Curse_CardArt"); // placeholder art

        public static readonly SpellCard TeleportStrike = new SpellCard(
            "Teleport Strike",
            "Teleport to an empty tile up to 3 away. Everything next to where you land takes arcane damage, with a 15% chance to be knocked down.",
            HeroClass.Sorcerer,
            // Very little base damage, high INT scaling: 2 + INT/1.5. Lands on everything
            // adjacent to the arrival tile (allies too) - no hit roll.
            new Move("Teleport Strike", "Here, then there, then already swinging.",
                apCost: 1, mpCost: 4, range: 3, baseAccuracy: 1f, baseDamage: 2,
                intelligenceDivisor: 1.5f, damageType: DamageType.Magical,
                hitsRadiusAroundSelf: 1, requiresTarget: false, unavoidable: true,
                canInflictKnockdown: true, knockdownChanceIfStrongerStr: 0.15f, knockdownChanceOtherwise: 0.15f)
            {
                // Melee, on request ("Attacks themselves should have the type 'Melee' or
                // 'Ranged'") - the teleport closes the distance; the actual hit lands by
                // proximity the instant the caster arrives beside the target ("already
                // swinging"), not a bolt thrown from range.
                AttackType = AttackType.Melee,
                TargetsTile = true,
                RequiresUnoccupiedTile = true,
                TeleportsCaster = true,
            },
            "imgs/Cards/Spells/TeleportStrike_CardArt");

        public static readonly SpellCard ManaBurn = new SpellCard(
            "Mana Burn",
            "Ignite a target's mana: the more MP it has, the more it hurts. Does nothing to a target with no mana.",
            HeroClass.Sorcerer,
            // No base damage: INT/3 + 0.5 per point of the target's current MP, and 0 if it has none.
            new Move("Mana Burn", "Set a target's own reserves alight.",
                apCost: 1, mpCost: 3, range: 4, baseAccuracy: 0.85f, baseDamage: 0,
                intelligenceDivisor: 3f, damageType: DamageType.Magical,
                animationType: AttackAnimationType.Shooting)
            {
                AttackType = AttackType.Ranged,
                DamagePerTargetMP = 0.5f,
            },
            "imgs/Cards/Spells/ManaBurn_CardArt");

        public static readonly SpellCard ArcaneBarrage = new SpellCard(
            "Arcane Barrage",
            "Fire 3-5 small arcane bolts at one target. Each rolls its own hit and crit and its damage varies - and each has a 15% chance to misfire onto a random nearby tile.",
            HeroClass.Sorcerer,
            // Per bolt: 1 + INT/6, varying 60%-140%. 3-5 bolts, each its own hit/crit roll.
            new Move("Arcane Barrage", "A storm of tiny bolts - none of them much alone.",
                apCost: 1, mpCost: 3, range: 5, baseAccuracy: 0.80f, baseDamage: 1,
                intelligenceDivisor: 6f, damageType: DamageType.Magical,
                critChance: 0.05f, critMultiplier: 2f,
                animationType: AttackAnimationType.Shooting)
            {
                AttackType = AttackType.Ranged,
                HitCountMin = 3,
                HitCountMax = 5,
                PerHitDamageVariance = 0.4f,
                MisfireChance = 0.15f,
                MisfireRadius = 2,
                // Each bolt is its own projectile: a quick volley of small, curving shots.
                AnimationStaggerSeconds = 0.14f,
                AnimationArcPixels = 45f,
                AnimationProjectileScale = 0.7f,
            },
            "imgs/Cards/Spells/ArcaneBarrage_CardArt"); // placeholder art

        public static readonly SpellCard ArcaneOrb = new SpellCard(
            "Arcane Orb",
            "Channel for 3 turns, then release a very slow orb at a tile. It explodes on impact, hitting hard at the centre and hurling everyone away from the blast.",
            HeroClass.Sorcerer,
            // Channeled like Fireball, but no fire: 24 + INT/1.2 Magical (vs Fireball's 14 + INT/1.5),
            // 15% crit per unit caught. Short cast range (5), slow (2 tiles on release, then 1 per
            // turn). Blast radius 5 in three bands - 100% at 0-1, 85% at 2-3, 50% at 4-5 - each
            // knocking units straight away from the centre: Major / Moderate / Minor knockback (6 / 4 / 2
            // tiles), bouncing off walls - see Combat.Knockback.
            new Move("Arcane Orb", "Raw arcane power, given time to gather before it's unleashed.",
                apCost: 1, mpCost: 7, range: 5, baseAccuracy: 1f, baseDamage: 24,
                intelligenceDivisor: 1.2f, damageType: DamageType.Magical,
                critChance: 0.15f, critMultiplier: 2.5f,
                requiresTarget: false, unavoidable: true)
            {
                AttackType = AttackType.Ranged,
                ChannelOtherUnitTurns = 3,
                Projectile = new ProjectileSpec
                {
                    InitialTiles = 2,
                    TilesPerTurn = 1,
                    ExplosionRadius = 5,
                    Rings = new[]
                    {
                        new BlastRing(MaxDistance: 1, DamageMultiplier: 1.00f, StatusChance: 0f, Knockback: StatusRank.Major),    // 6 tiles
                        new BlastRing(MaxDistance: 3, DamageMultiplier: 0.85f, StatusChance: 0f, Knockback: StatusRank.Moderate), // 4 tiles
                        new BlastRing(MaxDistance: 5, DamageMultiplier: 0.50f, StatusChance: 0f, Knockback: StatusRank.Minor),    // 2 tiles
                    },
                    PlacesFlames = false,
                    MapDescription = "A slow, humming orb of raw arcane power drifting toward its target.",
                    OuterColor = new Microsoft.Xna.Framework.Color(90, 30, 170, 200),
                    MidColor = new Microsoft.Xna.Framework.Color(160, 90, 255, 230),
                    CoreColor = new Microsoft.Xna.Framework.Color(235, 215, 255, 255),
                    PathColor = new Microsoft.Xna.Framework.Color(190, 140, 255, 200),
                    ExplosionColor = new Microsoft.Xna.Framework.Color(170, 110, 255),
                    SpriteScale = 1.25f,
                },
            },
            "imgs/Cards/Spells/ArcaneOrb_CardArt");

        // --- Cleric Spells: healing, cleansing, warding, and divine light damage ---

        public static readonly SpellCard TezsMercy = new SpellCard(
            "Tez's Mercy",
            "A prayer to Tez, the god of light: restore 15% of the target's maximum HP.",
            HeroClass.Cleric,
            new Move("Tez's Mercy", "A quiet blessing from the god of light.",
                apCost: 1, mpCost: 3, range: 3, baseAccuracy: 1f, baseDamage: 0,
                healPercentMaxHP: 0.15f, targetsAllies: true)
            { HealType = DamageType.Light },
            "imgs/Cards/Spells/TezsMercy_CardArt");

        public static readonly SpellCard ClearMind = new SpellCard(
            "Clear Mind",
            "A measured breath and a prayer to still the soul: reduce an enemy or neutral target's aggression toward the caster by 5. Fails if the target has no aggression toward the caster.",
            HeroClass.Cleric,
            new Move("Clear Mind", "Still the heart so the mind may focus.",
                apCost: 1, mpCost: 2, range: 3, baseAccuracy: 1f, baseDamage: 0)
            { AggroReduction = 5 },
            "imgs/Cards/Spells/ClearMind_CardArt");

        public static readonly SpellCard MinorCleanse = new SpellCard(
            "Minor Cleanse",
            "Purify the target of a single affliction of your choice, expending MP equal to the removed affliction's cost (Weak 1, Minor 2, Moderate 3, Major 4, Severe 5; 2 if it has no severity).",
            HeroClass.Cleric,
            new Move("Minor Cleanse", "Wash away the rot within the spirit.",
                apCost: 1, mpCost: 0, range: 3, baseAccuracy: 1f, baseDamage: 0,
                targetsAllies: true)
            { IsCleanse = true },
            "imgs/Cards/Spells/MinorCleanse_CardArt");

        public static readonly SpellCard RadiantBolt = new SpellCard(
            "Radiant Bolt",
            "A disciplined beam of holy light: deals 5 + INT/5 light damage to a target within 4 tiles.",
            HeroClass.Cleric,
            new Move("Radiant Bolt", "A narrow shaft of pure, sacred light.",
                apCost: 1, mpCost: 3, range: 4, baseAccuracy: 0.85f, baseDamage: 5,
                intelligenceDivisor: 5f, damageType: DamageType.Light,
                animationType: AttackAnimationType.Shooting) { AttackType = AttackType.Ranged },
            "imgs/Cards/Spells/RadiantBolt_CardArt");

        public static readonly SpellCard BlessingOfLight = new SpellCard(
            "Blessing of Light",
            "A radiant sanctification: grant the target +5 DEF and +5 RES, and imbue their weapon with +5 light damage per hit for 2 turns.",
            HeroClass.Cleric,
            new Move("Blessing of Light", "Set the beloved in a holy glow.",
                apCost: 1, mpCost: 4, range: 3, baseAccuracy: 1f, baseDamage: 0,
                targetsAllies: true, statusDurationTurns: 2)
            { TargetedBuff = caster => StatusEffect.CreateBlessed(caster, 2) },
            "imgs/Cards/Spells/BlessingOfLight_CardArt");

        public static readonly SpellCard HallowedWard = new SpellCard(
            "Hallowed Ward",
            "Cast holy light on any tile within 15 tiles: everything within 4 tiles of it is revealed to your team for 2 turns - fog lifted, hidden and invisible units exposed.",
            HeroClass.Cleric,
            new Move("Hallowed Ward", "Let no shadow keep its secrets.",
                apCost: 1, mpCost: 3, range: 15, baseAccuracy: 1f, baseDamage: 0)
            { RevealRadius = 4, RevealTurns = 2 },
            "imgs/Cards/Spells/HallowedWard_CardArt");

        public static readonly SpellCard TezsVigil = new SpellCard(
            "Tez's Vigil",
            "Stand in prayer over a unit within 3 tiles (yourself included): it gains 2 AP on its next turn.",
            HeroClass.Cleric,
            new Move("Tez's Vigil", "A faithful watch against the dark.",
                apCost: 1, mpCost: 2, range: 3, baseAccuracy: 1f, baseDamage: 0,
                grantedAP: 2),
            "imgs/Cards/Spells/TezsVigil_CardArt");

        public static readonly SpellCard DawnfireSmite = new SpellCard(
            "Dawnfire Smite",
            "Call a pillar of dawn light onto a tile within 5 tiles: an enemy there takes 7 + INT/4 Light damage and is Blinded for 2 turns. "
                + "The beam stands for 5 turns - enemies passing through or standing in it take half that damage, allies are slightly healed (5% max HP).",
            HeroClass.Cleric,
            new Move("Dawnfire Smite", "A crack of sunrise, forged into judgment.",
                apCost: 1, mpCost: 4, range: 5, baseAccuracy: 1f, baseDamage: 7,
                intelligenceDivisor: 4f, damageType: DamageType.Light, targetsAllies: true)
            { AttackType = AttackType.Ranged, LightBeamTurns = 5 },
            "imgs/Cards/Spells/DawnfireSmite_CardArt");

        public static readonly SpellCard MercyReach = new SpellCard(
            "Mercy Reach",
            "Extend Tez's hand to an ally within 5 tiles: pull them to your side and mend them slightly (2 + INT/6 LIGHT healing).",
            HeroClass.Cleric,
            new Move("Mercy Reach", "Faith carries farther than the hand can reach.",
                apCost: 1, mpCost: 3, range: 5, baseAccuracy: 1f, baseDamage: 0,
                healFlat: 2, targetsAllies: true)
            { HealType = DamageType.Light, HealIntelligenceDivisor = 6f, PullsToCaster = true },
            "imgs/Cards/Spells/MercyReach_CardArt");

        /// <summary>Formerly "Purify" (too close to Minor Cleanse).</summary>
        public static readonly SpellCard DawnAndDusk = new SpellCard(
            StatusEffect.DawnAndDuskName,
            "Bless an ally within 3 tiles (yourself included) with Dawn and Dusk: they recover 4 + INT/4 HP (LIGHT healing) at the start AND end of each of their turns. Lasts 3 turns, then a coin flip each turn to continue, up to 6.",
            HeroClass.Cleric,
            new Move(StatusEffect.DawnAndDuskName, "Light at the waking, light at the resting.",
                apCost: 1, mpCost: 3, range: 3, baseAccuracy: 1f, baseDamage: 0,
                targetsAllies: true)
            { TargetedBuff = caster => StatusEffect.CreateDawnAndDusk(caster) },
            "imgs/Cards/Spells/DawnAndDusk_CardArt");

        public static readonly SpellCard Consecration = new SpellCard(
            "Consecration",
            "Sanctify yourself and every ally within 3 tiles: all gain +5 DEF and +5 RES for 2 turns.",
            HeroClass.Cleric,
            new Move("Consecration", "The ground itself is blessed by the faithful.",
                apCost: 1, mpCost: 4, range: 3, baseAccuracy: 1f, baseDamage: 0,
                hitsAllAdjacent: true, targetsAllies: true,
                inflictsStatusEffect: "Consecrated", statusDurationTurns: 2,
                defenseBuff: 5, resistanceBuff: 5)
            { IncludesCaster = true },
            "imgs/Cards/Spells/Consecration_CardArt");

        public static readonly SpellCard GuardianStep = new SpellCard(
            "Guardian Step",
            "Guard yourself or an ally within 2 tiles: they take 10% less damage from every source until their next turn.",
            HeroClass.Cleric,
            new Move("Guardian Step", "Stand where the blow was meant to fall.",
                apCost: 1, mpCost: 3, range: 2, baseAccuracy: 1f, baseDamage: 0,
                targetsAllies: true, statusDurationTurns: 1)
            { TargetedBuff = caster => StatusEffect.CreateGuarded(caster, 1) },
            "imgs/Cards/Spells/GuardianStep_CardArt");

        public static readonly SpellCard DivineRebuke = new SpellCard(
            "Divine Rebuke",
            "Judge a target by its hostility: deal LIGHT damage based on its aggression toward you, +1% per point of INT. Barely a sting under 5 aggression; devastating at 20, the most a unit can hold.",
            HeroClass.Cleric,
            new Move("Divine Rebuke", "The heavens answer with stern, burning judgment.",
                apCost: 1, mpCost: 4, range: 3, baseAccuracy: 0.80f, baseDamage: 0,
                damageType: DamageType.Light)
            {
                AttackType = AttackType.Ranged,
                // Base damage by the target's aggro toward the caster (index = aggro; 20 is the aggro cap).
                //                     0-4 (next to none) | 5-9 (low)     | 10-14 (moderate) | 15-19 (high)       | 20 (a lot)
                DamageByTargetAggro = new[] { 1, 1, 1, 1, 1,   3, 3, 4, 4, 5,   7, 8, 9, 10, 11,   13, 14, 15, 16, 17,   25 },
                AggroDamagePercentPerInt = 0.01f, // +1% per INT: +12% for a starting Cleric
            },
            "imgs/Cards/Spells/DivineRebuke_CardArt");

        public static readonly SpellCard HaloOfTez = new SpellCard(
            "Halo of Tez",
            "Toggle: a ring of divine light surrounds you. At the start of each of your turns it heals you and every ally within 5 tiles for 1 + INT/10 (LIGHT healing), costing 1 MP a turn. Lasts until you end it, run out of MP, or it's dispelled.",
            HeroClass.Cleric,
            new Move("Halo of Tez", "A circle of radiant calm.",
                apCost: 1, mpCost: 4, range: 0, baseAccuracy: 1f, baseDamage: 0)
            { HealAuraRadius = 5, HealAuraBase = 1, HealAuraIntDivisor = 10f, HealAuraUpkeepMP = 1, HealType = DamageType.Light },
            "imgs/Cards/Spells/HaloOfTez_CardArt");

        /// <summary>
        /// Reworked from a plain melee-damage spell into a self-buff, on request ("This spell
        /// will introduce a new feature, in which when cast, another card is placed on the
        /// caster's hand"). +3 STR for the full 5 turns is independent of the melee empowerment
        /// (see Move.EmpowersNextMeleeAttack's own doc comment) and keeps ticking down
        /// regardless of whether/when that empowerment is ever actually consumed. "Slightly" (STR)
        /// and "low" (bonus damage/INT scaling) were never given exact numbers, so both are a
        /// judgment call matching this Cleric kit's other low-end buffs/hits (Rally Cry's own
        /// +4 STR, Sunflare Touch's own 4 baseDamage).
        /// </summary>
        public static readonly SpellCard SanctifiedPrelude = new SpellCard(
            "Sanctified Prelude",
            "Empower your next melee strike with 3 + INT/8 LIGHT damage and gain +3 STR, for 5 turns. The first melee blow you land also places a Sanctified Strike card in your hand.",
            HeroClass.Cleric,
            new Move("Sanctified Prelude", "A moment of faith, before the steel falls.",
                apCost: 1, mpCost: 3, range: 0, baseAccuracy: 1f, baseDamage: 0,
                inflictsStatusEffect: "Sanctified Prelude", statusDurationTurns: 5, strengthBuff: 3)
            { EmpowersNextMeleeAttack = true, NextMeleeAttackBonusDamage = 3, NextMeleeAttackBonusIntDivisor = 8f },
            "imgs/Cards/Spells/SanctifiedStrike_CardArt");

        /// <summary>
        /// Auto-granted only, on request ("Sanctified Strike should only be placed in the
        /// caster's hand ONCE while the buff lasts") - mirrors Reshuffle's own exclusion:
        /// deliberately NOT part of AllCards below, so GetSpellsForClass/GetAllCards/every
        /// deck-building path never draws it randomly; it only ever reaches a hand via
        /// SanctifiedPrelude's own melee empowerment (Combat.AttackResolver.ResolveAgainst,
        /// Game1.ApplyGrantedCards). RequiredClass: null, same reasoning as Reshuffle - the grant
        /// logic already decides who gets one, not this card's own data. Reuses the OLD
        /// "Sanctified Strike" name/slot for a brand-new mid-range spell: low LIGHT damage, low
        /// INT scaling, guaranteed (100%) 1-turn Stun - same guaranteed-stun shape as the
        /// Warrior's own Shield Bash (WeaponCatalog). None of "mid-range"/"low" were given exact
        /// numbers, so range 3 (matching Divine Rebuke) and baseDamage/IntelligenceDivisor a
        /// notch below Sunflare Touch's own 4/5f are judgment calls.
        /// </summary>
        public static readonly SpellCard SanctifiedStrike = new SpellCard(
            "Sanctified Strike",
            "A searing mid-range bolt of faith: deal 4 + INT/7 LIGHT damage to a target and stun them for 1 turn.",
            requiredClass: null,
            new Move("Sanctified Strike", "A searing bolt of faith, loosed from a distance.",
                apCost: 1, mpCost: 4, range: 3, baseAccuracy: 0.85f, baseDamage: 4,
                intelligenceDivisor: 7f, damageType: DamageType.Light,
                inflictsStatusEffect: "Stunned", statusEffectChance: 1.0f, statusDurationTurns: 1) { AttackType = AttackType.Ranged },
            "imgs/Cards/Spells/SanctifiedStrike_CardArt");

        /// <summary>
        /// Reworked on request - the old "heal an ally, damage a nearby enemy" dual-target design
        /// turned out to have no real execution path at all (TargetsAllies skips the attack
        /// pipeline entirely, and its own BaseDamage &gt; 0 also failed the self/ally-utility
        /// heal/buff check - no dispatch ever handled it, so casting it just showed "can't be
        /// cast yet"). Dropped the enemy-damage half (confirmed with the user) and kept this a
        /// pure single-target heal + buff, which lets it run through the same proven
        /// `Move.IsTargetedHeal`/`Game1.ExecuteTargetedHeal` path Tez's Mercy/Mercy Reach already
        /// use. New buff, on request: "Increase the target's FIRE damage and decrease ICE
        /// damage. Make it so that it's impossible for that target to get frozen" - read as a
        /// buff ON the healed ally (warmed through, not scorched), not a debuff on an enemy,
        /// since granting frost immunity to a foe would make no sense. +20% Fire dealt (new
        /// `StatusEffect.DamageTypeDealtModifiers`, the dealing-side mirror of the existing
        /// `DamageTypeTakenModifiers` Wet already uses) / -30% Frost taken (the existing
        /// `DamageTypeTakenModifiers` itself, same mechanism, same -30% Wet already uses for
        /// Fire) / immune to getting frozen at all for 3 turns (`BlocksFamilies`, the same
        /// mechanism Wet already uses to block Burning - blocks both Frostbite at any severity
        /// AND Ice Nova, Frost Nova's own affliction, on a follow-up request to cover "freezing"
        /// in general rather than Frostbite alone) - none of "increase"/"decrease" were given
        /// exact numbers or a duration, so all three are judgment calls matching Wet's own scale.
        /// </summary>
        public static readonly SpellCard SunflareTouch = new SpellCard(
            "Sunflare Touch",
            "Warm an ally's soul with sunlight: heal 8 HP, and for 3 turns their own Fire damage is boosted 20%, Frost damage taken is reduced 30%, and they can't be frozen.",
            HeroClass.Cleric,
            new Move("Sunflare Touch", "A touch of sunlight, carried all the way through.",
                apCost: 1, mpCost: 4, range: 2, baseAccuracy: 1f, baseDamage: 0,
                healFlat: 8, targetsAllies: true,
                inflictsStatusEffect: "Sunflare Blessing", statusDurationTurns: 3)
            { HealType = DamageType.Light, FireDamageDealtBonusPercent = 0.20f, FrostDamageTakenReductionPercent = 0.30f, GrantsFreezeImmunity = true },
            "imgs/Cards/Spells/SunflareTouch_CardArt");

        // --- Warrior Spells: buffs (self/allies), summoned weapons/shields/armor, weapon techniques ---

        /// <summary>
        /// Reworked on request: "it should function similarly to Cleric's 'Clear Mind', but it
        /// should generate SEVEN aggression from a single target towards the caster." The old
        /// version inflicted a status named "Taunting" that had no case in
        /// AttackResolver.InflictMoveStatusEffect's switch at all - it silently did nothing
        /// beyond the generic 1-point placement aggro every afflication-placement attempt grants
        /// for free, so Taunt never actually taunted anyone. Now a single-target pick (like Clear
        /// Mind) via the new `Move.AggroGeneration`/`Game1.CastAggroGeneration` pair - the
        /// generating-side mirror of `AggroReduction`/`CastAggroReduction` Clear Mind already
        /// uses, same enemy-or-neutral-within-range targeting, but always succeeds (no "target
        /// has no aggro to remove" failure condition makes sense in reverse).
        /// </summary>
        public static readonly SpellCard Taunt = new SpellCard(
            "Taunt",
            "Demand a single enemy or neutral target's attention: generate 7 aggression from them toward the warrior.",
            HeroClass.Warrior,
            new Move("Taunt", "Make yourself impossible to ignore.",
                apCost: 1, mpCost: 2, range: 3, baseAccuracy: 1f, baseDamage: 0)
            { AggroGeneration = 7 },
            "imgs/Cards/Spells/Taunt_CardArt");

        /// <summary>
        /// Reworked on request into a full positional guard/ward mechanic, replacing the old
        /// "redirect damage from any ally within 3 tiles for 1 turn" version - which, like
        /// several other cards reworked this session, had no case in
        /// AttackResolver.InflictMoveStatusEffect's switch for "Bodyguarding" at all, so it never
        /// actually redirected anything. Now a single ally/neutral target within 1 tile: the
        /// caster gets "Body Guarding {target}" (StatusEffect.BodyGuardTarget), the target gets
        /// "Body Guarded by {caster}" (StatusEffect.BodyGuardedBy) - no fixed duration (like
        /// Pinning, it lasts until broken, not a turn countdown, since nothing about "stay
        /// adjacent" is naturally turn-limited). See Game1's Body Guard region
        /// (CastBodyGuard/ExecuteBodyGuard/MoveUnitTowards' three reactive checks) and
        /// Combat.AttackResolver.ResolveBodyGuardIntercept for what the three requested rules
        /// (follow-and-warn, intercept an approaching enemy, swap places or intercept a ranged
        /// hit) actually do.
        /// </summary>
        public static readonly SpellCard Bodyguard = new SpellCard(
            "Bodyguard",
            "Guard an ally or neutral unit within 1 tile: you must stay adjacent to them, you'll block enemies closing in and intercept ranged hits aimed at them, and you'll swap places and take the hit yourself if one reaches them in melee anyway.",
            HeroClass.Warrior,
            new Move("Bodyguard", "Step between your ally and harm.",
                apCost: 1, mpCost: 3, range: 1, baseAccuracy: 1f, baseDamage: 0,
                targetsAllies: true)
            { IsBodyGuard = true },
            "imgs/Cards/Spells/Bodyguard_CardArt");

        /// <summary>
        /// Reworked on request: "It should not provide stat changes to the caster, but it should
        /// add the 'Rage' buff to the caster, which increases the caster's STR every time it gets
        /// hit, for every % of MAX HP the caster loses." Previously granted no numeric bonus of
        /// its own at all ("Enraged" had no InflictsStatusEffect case, matching every other
        /// fluff-only card found this session), so this isn't a nerf of a working effect - the
        /// old flat +2 damage/+2 DEF-per-hit never actually applied either. Renamed its own
        /// status name from "Enraged" to "Rage" (the user's own name for the buff, and distinct
        /// from the unrelated "ENRAGED towards X" Forced Targeting indicator). +1 STR per 5% max
        /// HP lost per hit (rounded) is a judgment call - see Move.GrantsRageOnHit/
        /// StatusEffect.GainsStrengthFromDamageTaken/BaseUnit.TakeDamage.
        /// </summary>
        public static readonly SpellCard Rage = new SpellCard(
            "Rage",
            "For 3 turns, gain the Rage buff: every hit you take raises your STR, scaled to how much of your max HP it cost you.",
            HeroClass.Warrior,
            new Move("Rage", "Let every wound feed your fury instead of slowing you down.",
                apCost: 1, mpCost: 3, range: 0, baseAccuracy: 1f, baseDamage: 0,
                statusDurationTurns: 3)
            { GrantsRageOnHit = true },
            "imgs/Cards/Spells/Rage_CardArt");

        /// <summary>
        /// Reworked on request into "a simple damage amplifier move": previously a flat
        /// `4 + STR/2` approximation of "150% of the equipped weapon's damage" (the real thing
        /// wasn't possible yet - see the GDD's old note on this), now the real thing - 150% of
        /// whatever the equipped weapon's own basic attack would actually deal (Move.
        /// WeaponAttackMultiplier). Requires a Sword or Dagger/Knife equipped, on request, same
        /// RequiredWeaponTypes auto-equip-from-inventory-for-+1-AP (or refuse outright with
        /// neither carried) every Bow/Crossbow move already uses - there's no separate "Knife"
        /// WeaponType, Dagger covers it.
        /// </summary>
        public static readonly SpellCard MightySlash = new SpellCard(
            "Mighty Slash",
            "Requires a Sword or Dagger/Knife. Channel extra force into it, dealing 150% of its normal damage.",
            HeroClass.Warrior,
            new Move("Mighty Slash", "One devastating swing, whatever's in hand.",
                apCost: 1, mpCost: 3, range: 1, baseAccuracy: 0.90f, baseDamage: 0,
                damageType: DamageType.Sharp, requiredWeaponTypes: new[] { WeaponType.Dagger, WeaponType.OneHandedSword })
            { AttackType = AttackType.Melee, WeaponAttackMultiplier = 1.5f },
            "imgs/Cards/Spells/MightySlash_CardArt");

        /// <summary>
        /// Replaces Summon Blade, on request: "these two are items that will be regularly
        /// equipped to the warrior, and go against his design philosophy [tanky brawler, forces
        /// enemies to attack it, guards and occasionally buffs teammates]." The AoE counterpart
        /// to Taunt (Session 69) - same AggroGeneration mechanism, no targeting step, hits every
        /// enemy/neutral unit within Range at once instead of one chosen target - see
        /// Move.AreaAggroGeneration/Game1.CastChallengingRoar. 4 aggro per target (vs. Taunt's 7
        /// to one) is a judgment call, lower per-target since it can hit many at once.
        /// </summary>
        public static readonly SpellCard ChallengingRoar = new SpellCard(
            "Challenging Roar",
            "Let out a roar that demands the attention of every enemy and neutral unit within range, generating aggression from each of them toward the warrior at once.",
            HeroClass.Warrior,
            new Move("Challenging Roar", "Make yourself impossible for anyone nearby to ignore.",
                apCost: 1, mpCost: 3, range: 3, baseAccuracy: 1f, baseDamage: 0)
            { AreaAggroGeneration = 4 },
            "imgs/Cards/Spells/ChallengingRoar_CardArt");

        /// <summary>
        /// Replaces Summon Shield, on request (see ChallengingRoar's own doc comment for why).
        /// "DEF/RES scale up the LOWER your current HP% is" - a self buff read live off current
        /// HP rather than a fixed number, so it grows (and shrinks, if healed) automatically as
        /// the fight goes on - see Move.LastStandMaxDefResBonus/StatusEffect.
        /// LastStandMaxDefResBonus/BaseUnit.GetLastStandBonus. +20 DEF/+20 RES at 0 HP, scaling
        /// linearly down to +0 at full HP, is a judgment call (no numbers were specified).
        /// </summary>
        public static readonly SpellCard LastStand = new SpellCard(
            "Last Stand",
            "For 3 turns, gain the Last Stand buff: your DEF and RES rise the more hurt you are, up to +20 each at the brink of death.",
            HeroClass.Warrior,
            new Move("Last Stand", "Refuse to go down without a fight.",
                apCost: 1, mpCost: 3, range: 0, baseAccuracy: 1f, baseDamage: 0,
                statusDurationTurns: 3)
            { LastStandMaxDefResBonus = 20f },
            "imgs/Cards/Spells/LastStand_CardArt");

        /// <summary>
        /// Renamed from Conjure Armor, on request: a magical-armor name didn't fit a brawler who
        /// just grits through hits, no conjuring involved. Also a full rework, not just a rename
        /// - the old version's `inflictsStatusEffect: "Conjured Armor"` had no case in
        /// AttackResolver.InflictMoveStatusEffect's switch (the same unwired-fluff gap several
        /// other cards had before their own reworks), so it granted no real DEF/RES at all. Now
        /// a plain flat stat buff via the existing defenseBuff/resistanceBuff self-utility
        /// mechanism Brace already uses (BaseUnit.ApplyBuff, folded into TotalDefense/
        /// TotalResistance) - no new mechanism needed. +6 DEF/+6 RES for 3 turns is a judgment
        /// call (no numbers were specified) - between Brace's +4/+4 for 1 turn and Last Stand's
        /// up-to-+20/+20, a mid-tier flat version of the same DEF/RES buff shape.
        /// </summary>
        public static readonly SpellCard JuggernautsResolve = new SpellCard(
            "Juggernaut's Resolve",
            "Grit your teeth and tense every muscle: +6 DEF/+6 RES for 3 turns.",
            HeroClass.Warrior,
            new Move("Juggernaut's Resolve", "Nothing gets through if you refuse to let it.",
                apCost: 1, mpCost: 5, range: 0, baseAccuracy: 1f, baseDamage: 0,
                inflictsStatusEffect: "Juggernaut's Resolve", statusDurationTurns: 3,
                defenseBuff: 6, resistanceBuff: 6),
            "imgs/Cards/Spells/JuggernautsResolve_CardArt");

        /// <summary>
        /// Reworked, on request: "a short, but very strong damage mitigator for the caster and
        /// all allies within 3 tiles. It should reduce all incoming damage by 50% until the
        /// start of the warrior's next turn... act like an aura, like the cleric's aura spells,
        /// following the warrior wherever he goes." The old version was fluff only - its own
        /// `inflictsStatusEffect: "Shield Walled"` had no case in
        /// AttackResolver.InflictMoveStatusEffect's switch, the same unwired-fluff gap several
        /// other cards had before their own reworks. Now a real damage-reduction aura
        /// (Move.ShieldWallAuraRadius/ShieldWallReductionPercent, Game1.ShieldWallAura.cs) - no
        /// targeting step, range 0 like every other self-centered aura, reaches the caster's
        /// whole team within 3 tiles (up from the old adjacent-only reach) and follows the
        /// caster around in real time exactly like Halo of Tez's own heal aura. 6 MP (up from
        /// the old 3) is a judgment call reflecting how strong a flat 50% team-wide reduction
        /// is, even for only 1 turn.
        /// </summary>
        public static readonly SpellCard ShieldWall = new SpellCard(
            "Shield Wall",
            "Raise a protective aura: you and every ally within 3 tiles take 50% less damage from everything, until the start of your next turn. Follows you as you move.",
            HeroClass.Warrior,
            new Move("Shield Wall", "Nothing gets through while the wall holds.",
                apCost: 1, mpCost: 6, range: 0, baseAccuracy: 1f, baseDamage: 0)
            { ShieldWallAuraRadius = 3, ShieldWallReductionPercent = 0.5f },
            "imgs/Cards/Spells/ShieldWall_CardArt");

        /// <summary>
        /// Reworked again, on request - the first rework (a stationary AoE using
        /// Move.WeaponAttackMultiplier) wasn't what was wanted: "Whirwind should allow the caster
        /// to select a tile within a medium range. The caster will then 'spin' towards that
        /// target, dealing damage... to anything within a radius of the path, based on the
        /// weapon equipped." Now a skill-shot (Move.TargetsTile, range 4 - "medium") that dashes
        /// the caster in a straight line toward the picked tile (Game1.ExecuteWhirlwind, same
        /// movement rule Teleport Strike/Leap/Mercy Reach already use - passing through every
        /// tile on the way, cut short by an obstruction) and hits every living unit within 1 hex
        /// of the ACTUAL path traveled (Move.HitsPathRadius, AttackResolver.GetPathTargets - the
        /// same hex-corridor-dilation trick Piercing Shot's own PathChecker uses). Damage is the
        /// normal WeaponDamagePercent/StrengthDivisor formula ("based on the weapon equipped,
        /// plus slight STR scaling") - the exact same shape and numbers Arrow Rain already uses
        /// (0.5 of the weapon's power, STR/8), no RequiredWeaponTypes gate this time since the
        /// request doesn't call for one, just whatever's actually equipped.
        /// </summary>
        public static readonly SpellCard Whirlwind = new SpellCard(
            "Whirlwind",
            "Pick a tile within medium range and spin toward it in a straight line, striking everything near the path for a slice of your weapon's power plus a little Strength.",
            HeroClass.Warrior,
            new Move("Whirlwind", "A spinning arc of steel, carried forward.",
                apCost: 1, mpCost: 3, range: 4, baseAccuracy: 0.85f, baseDamage: 0,
                strengthDivisor: 8f, damageType: DamageType.Sharp, weaponDamagePercent: 0.5f)
            { AttackType = AttackType.Melee, TargetsTile = true, RequiresUnoccupiedTile = true, HitsPathRadius = 1 },
            "imgs/Cards/Spells/Whirlwind_CardArt");

        /// <summary>
        /// Reworked, on request: "It should simply kill anything at or below 10% of their
        /// maximum health, fails otherwise. 1-tile range." The old version was fluff only - its
        /// own "deals double damage against targets below 25% HP" had nothing checking target
        /// HP% for a damage multiplier, the same unwired-fluff gap several other cards had before
        /// their own reworks. Now a binary HP-threshold kill (Move.ExecutesBelowHPPercent,
        /// AttackResolver.ResolveAgainst's own dedicated branch) - no damage formula, no crit, no
        /// DEF/RES, just "dies outright, or nothing happens." Unavoidable (always connects -
        /// ignores ACC/EVA entirely), since the request's own "fails otherwise" already reads as
        /// the ONLY way this move can fail; a separate miss roll on top would be a second,
        /// unrequested failure condition.
        /// </summary>
        public static readonly SpellCard Execute = new SpellCard(
            "Execute",
            "A finishing blow: instantly kills a target at or below 10% of its maximum HP. Fails outright otherwise.",
            HeroClass.Warrior,
            new Move("Execute", "End it.",
                apCost: 1, mpCost: 3, range: 1, baseAccuracy: 1f, baseDamage: 0,
                damageType: DamageType.Sharp, unavoidable: true)
            { AttackType = AttackType.Melee, ExecutesBelowHPPercent = 0.10f },
            "imgs/Cards/Spells/Execute_CardArt");

        /// <summary>
        /// Reworked, on request: "Should deal low damage, with low STR scaling, but be mostly
        /// used as a gap closer. Should be able to target a tile, not exclusively a unit." The
        /// old version required picking a UNIT (AttackerAdvanceTiles' own single-target advance,
        /// stopping adjacent to whoever was chosen) - now a skill-shot (Move.TargetsTile, same
        /// range 3) that dashes the caster to ANY tile in range (Move.ChargesCaster,
        /// Game1.ExecuteCharge - the same straight-line movement rule Teleport Strike already
        /// uses, passing through every tile on the way, cut short by an obstruction), landing on
        /// an empty tile just as readily as next to an enemy - "mostly a gap closer," so most
        /// uses deal no damage at all. Whoever's adjacent on arrival (HitsRadiusAroundSelf: 1,
        /// same shape Teleport Strike uses) takes a low hit - 2 + STR/6, well below a normal
        /// attack's scaling (e.g. Execute's old 5 + STR/3), a judgment call since no numbers were
        /// specified. Unavoidable, same reasoning Teleport Strike's own radius hit uses - this
        /// isn't an aimed attack roll, just "did the charge land you next to someone."
        /// </summary>
        public static readonly SpellCard Charge = new SpellCard(
            "Charge",
            "Dash to a tile within range, closing the gap instantly. Whoever's next to you on arrival takes a little damage - but most of the time, this is just how you get there.",
            HeroClass.Warrior,
            new Move("Charge", "Close the distance before they can react.",
                apCost: 1, mpCost: 3, range: 3, baseAccuracy: 1f, baseDamage: 2,
                strengthDivisor: 6f, damageType: DamageType.Sharp, unavoidable: true,
                hitsRadiusAroundSelf: 1)
            {
                AttackType = AttackType.Melee,
                TargetsTile = true,
                RequiresUnoccupiedTile = true,
                ChargesCaster = true,
            },
            "imgs/Cards/Spells/Charge_CardArt");

        /// <summary>
        /// Reworked on request: "Should increase STR for caster and allies within 4 tiles." The
        /// old version was fluff only, the same unwired-fluff gap found in several other Warrior
        /// cards this session - its "+STR for 2 turns" had no actual StrengthBuff set, so
        /// InflictsStatusEffect("Battle Cry") had no case in AttackResolver.InflictMoveStatusEffect's
        /// switch and granted nothing. Now wired through the exact same self/ally-buff shape
        /// Consecration already established (HitsAllAdjacent + TargetsAllies + IncludesCaster,
        /// resolved instantly through Combat.SpellCaster.CastSelfUtility, with
        /// Game1.ResolveInstantCast's own GetAlliesInRange reading Move.Range as the actual
        /// radius rather than literal adjacency) - just range 4 instead of Consecration's 3, and
        /// a flat +4 STR instead of DEF/RES, matching Rally Cry's own +4 STR for the same 2-turn
        /// duration, a judgment call since no number was specified.
        /// </summary>
        public static readonly SpellCard BattleCry = new SpellCard(
            "Battle Cry",
            "A roar that hardens resolve: you and every ally within 4 tiles gain +STR for 2 turns.",
            HeroClass.Warrior,
            new Move("Battle Cry", "A roar that steels every muscle for what's next.",
                apCost: 1, mpCost: 2, range: 4, baseAccuracy: 1f, baseDamage: 0,
                hitsAllAdjacent: true, targetsAllies: true,
                inflictsStatusEffect: "Battle Cry", statusDurationTurns: 2,
                strengthBuff: 4)
            { IncludesCaster = true },
            "imgs/Cards/Spells/BattleCry_CardArt");

        /// <summary>
        /// Reworked on request into a real reflexive stance (the old version was fluff only -
        /// its "reflected back at the attacker" had no case in AttackResolver.
        /// InflictMoveStatusEffect's switch, so nothing was ever actually reflected): "The warrior
        /// gains the 'Counter Stance' buff, until the start of the warrior's next turn, which does
        /// the following: increases DEF and RES by a substantial amount while active; if taking
        /// damage from a MELEE source, attacks with equipped weapon, with a slight STR bonus; if
        /// taking damage from a RANGED attack within 4 tiles, the warrior leaps towards the
        /// attacker, and attacks with weapon, with a slight STR [bonus]." +8/+8 DEF/RES
        /// (StatusDurationTurns 1 - the generic per-turn countdown already removes a 1-turn buff
        /// right as ITS OWN bearer's next turn starts, same as Guardian Step's Guarded, so "until
        /// the warrior's next turn" needed no special-cased aura teardown the way Shield Wall's
        /// own cross-unit aura did) is a judgment call for "substantial," double Brace's own +4/+4.
        /// The reflexive counter itself (Move.GrantsCounterStance marks the resulting
        /// StatusEffect.IsCounterStance) lives entirely in AttackResolver.ResolveAgainst, since it
        /// needs the grid/map/unit list to resolve a real counter-hit (and, for the ranged case, a
        /// leap) - not expressible through CastSelfUtility's own instant-effect shape alone. The
        /// counter-hit's own damage is the WeaponDamagePercent/StrengthDivisor shape Whirlwind
        /// already established for "weapon-based, plus a slight STR bonus" (1.0/8 - the full
        /// weapon's power this time, not a fraction, since "attacks with equipped weapon" doesn't
        /// read as a reduced strike the way Whirlwind's "hits a little less hard" did).
        /// </summary>
        public static readonly SpellCard CounterStance = new SpellCard(
            "Counter Stance",
            "Brace for retaliation: +8 DEF/+8 RES until your next turn. Any melee hit you take is answered with your own weapon; a ranged hit from within 4 tiles draws you into melee range to answer it instead.",
            HeroClass.Warrior,
            new Move("Counter Stance", "Let them swing first - it'll be their last mistake.",
                apCost: 1, mpCost: 3, range: 0, baseAccuracy: 1f, baseDamage: 0,
                inflictsStatusEffect: "Counter Stance", statusDurationTurns: 1,
                defenseBuff: 8, resistanceBuff: 8)
            { GrantsCounterStance = true },
            "imgs/Cards/Spells/CounterStance_CardArt");

        /// <summary>
        /// Reworked on request into a real weapon-drop ("cause the target to drop whatever
        /// weapon they have equipped") - the old version was fluff only, its "Disarmed" status
        /// had no case in AttackResolver.InflictMoveStatusEffect's switch, so nothing was ever
        /// actually lowered. Success is now a pure STR-difference chance roll instead of a
        /// separate ACC/EVA check (Unavoidable, "fails otherwise" reading as the only failure
        /// mode, same precedent as Execute's own rework) - see Move.DisarmsOnHit's own doc
        /// comment for the exact formula (guaranteed below the target's own STR, 95% at equal
        /// STR, linearly down to 1% at a 20-point deficit or worse). A successful disarm removes
        /// the target's EquippedWeapon from its Inventory and drops it as a real Combat.
        /// DroppedItem at the target's own feet (Game1.ApplyDisarms) - part of the same "weapons
        /// should count as items" ground-pickup system this request also extended BaseUnit.
        /// CanCarryWeapon/Game1.ExecutePickUp/TurnMenuBuilder's "Pick Up" Action to recognize (a
        /// dropped Weapon, not just a ConsumableItem like Meat), so anyone - including the
        /// disarmed unit itself - can walk over and pick it back up.
        /// </summary>
        public static readonly SpellCard Disarm = new SpellCard(
            "Disarm",
            "A precise strike aimed at the grip: knocks the target's equipped weapon to the ground. Guaranteed if their STR is lower than yours; 95% at equal STR, falling to just 1% once theirs is 20 or more higher.",
            HeroClass.Warrior,
            new Move("Disarm", "A precise strike aimed at the grip, not the target.",
                apCost: 1, mpCost: 2, range: 1, baseAccuracy: 1f, baseDamage: 0, unavoidable: true)
                { AttackType = AttackType.Melee, DisarmsOnHit = true },
            "imgs/Cards/Spells/Disarm_CardArt");

        /// <summary>
        /// Reworked on request: "Instead of giving a DEF/RES buff like many other spells, it
        /// should make it so that the caster is immune to STUN, ROOT, SLEEP, SLOW, or any other
        /// movement limiting effect." The old version was fluff only, the same unwired-fluff gap
        /// found in several other Warrior cards this session - it never actually set a
        /// ResistanceBuff (or anything else), so CastSelfUtility's own hasStatBuff check was
        /// false and the card did nothing at all when cast. Now wired entirely through
        /// Move.GrantsMovementImpairmentImmunity/StatusEffect.GrantsMovementImpairmentImmunity -
        /// see BaseUnit.IsImmuneToMovementImpairment's own doc comment for the three gated entry
        /// points (ApplyStatusEffect, ApplySpeedReduction, ApplyKnockdown) that together cover
        /// every movement-limiting effect currently in the game: Stunned, Snared, every tier of
        /// Root, Deep Sleep, Frostbite's own speed hit, Slowed, and Knocked Down. No DEF/RES
        /// buff at all now, per the request's own "instead of."
        /// </summary>
        public static readonly SpellCard IronWill = new SpellCard(
            "Iron Will",
            "Steels the mind against fear: immune to Stun, Root, Sleep, Slow, Knockdown, and any other movement-limiting effect for 3 turns.",
            HeroClass.Warrior,
            new Move("Iron Will", "Nothing left that can shake you.",
                apCost: 1, mpCost: 2, range: 0, baseAccuracy: 1f, baseDamage: 0,
                inflictsStatusEffect: "Iron Will", statusDurationTurns: 3)
                { GrantsMovementImpairmentImmunity = true },
            "imgs/Cards/Spells/IronWill_CardArt");

        // --- Hunter Spells: ranged damage, traps, and beast-taming ---

        public static readonly SpellCard PlaceTrap = new SpellCard(
            "Place Trap",
            "Places a Bearat Trap on a tile within 3 tiles, visible only to your own team. Triggers when ANY "
                + "unit - any team, even your own - steps onto or through it, dealing a flat 1 physical damage "
                + "with a chance to inflict Weak Bleeding. Flying units are immune.",
            HeroClass.Hunter,
            // The trap's own trigger-time effect (flat damage, Weak Bleeding chance) lives on
            // Objects.Trap/Game1.CreateBearatTrap instead of here - there's no caster present at
            // the moment a trap actually goes off, so nothing here would scale off Strength
            // anyway. Only the casting cost/placement Range are real for this Move.
            new Move("Place Trap", "A trap only your own team will ever see.",
                apCost: 1, mpCost: 3, range: 3, baseAccuracy: 1f, baseDamage: 0, isPlaceTrap: true),
            "imgs/Cards/Spells/PlaceTrap_CardArt");

        public static readonly SpellCard TameBeast = new SpellCard(
            "Tame Beast",
            "Attempts to tame a neutral beast of the hunter's level or lower, placing it under the hunter's control.",
            HeroClass.Hunter,
            new Move("Tame Beast", "Not every bond needs words.",
                apCost: 1, mpCost: 5, range: 3, baseAccuracy: 0.70f, baseDamage: 0, isTameBeast: true),
            "imgs/Cards/Spells/TameBeast_CardArt");

        public static readonly SpellCard EagleEye = new SpellCard(
            "Eagle Eye",
            "Sharpens focus to a hawk's precision: +10 Accuracy for 3 turns.",
            HeroClass.Hunter,
            new Move("Eagle Eye", "See the shot before you take it.",
                apCost: 1, mpCost: 2, range: 0, baseAccuracy: 1f, baseDamage: 0,
                inflictsStatusEffect: "Eagle Eye", statusDurationTurns: 3, accuracyBuff: 10),
            "imgs/Cards/Spells/EagleEye_CardArt");

        public static readonly SpellCard MultiShot = new SpellCard(
            "Multi-Shot",
            "Requires a Bow or Crossbow. Fires 3 arrows, divided among the nearest enemies in range.",
            HeroClass.Hunter,
            new Move("Multi-Shot", "Why loose one arrow when you can loose three.",
                apCost: 1, mpCost: 3, range: 5, baseAccuracy: 0.80f, baseDamage: 5,
                strengthDivisor: 4f, damageType: DamageType.Sharp, animationType: AttackAnimationType.Shooting,
                isMultiShot: true, requiredWeaponTypes: new[] { WeaponType.Bow, WeaponType.Crossbow }) { AttackType = AttackType.Ranged },
            "imgs/Cards/Spells/MultiShot_CardArt");

        public static readonly SpellCard PiercingShot = new SpellCard(
            "Piercing Shot",
            "A single arrow shot hard enough to punch through the target and anyone standing behind them in a line.",
            HeroClass.Hunter,
            new Move("Piercing Shot", "One line, drawn straight through everything in it.",
                apCost: 1, mpCost: 3, range: 5, baseAccuracy: 0.85f, baseDamage: 8,
                strengthDivisor: 3.5f, damageType: DamageType.Sharp, animationType: AttackAnimationType.Shooting,
                hitsLine: true) { AttackType = AttackType.Ranged },
            "imgs/Cards/Spells/PiercingShot_CardArt");

        public static readonly SpellCard ExplosiveTrap = new SpellCard(
            "Explosive Trap",
            "Places a hidden trap within 3 tiles that detonates when triggered, dealing a flat 12 Fire damage "
                + "to the triggering unit and anyone adjacent to it. No snare - it's built to hurt, not hold.",
            HeroClass.Hunter,
            // The trap's own trigger-time effect (flat damage, blast radius) lives on
            // Objects.Trap/Game1.CreateExplosiveTrap instead of here, same reasoning Place Trap's
            // own Move already follows - there's no caster present at the moment a trap actually
            // goes off, so nothing here would scale off Strength anyway. Only the casting
            // cost/placement Range are real for this Move.
            new Move("Explosive Trap", "Not every trap needs to be subtle.",
                apCost: 1, mpCost: 4, range: 3, baseAccuracy: 1f, baseDamage: 0, isPlaceTrap: true),
            "imgs/Cards/Spells/ExplosiveTrap_CardArt");

        // Previously granted a "Camouflaged" StatusEffect with no AccuracyBuff/etc. behind it at
        // all - since IsSelfUtility/CastSelfUtility only ever recognized the 5 stat buffs (the
        // same gap Eagle Eye's own missing accuracyBuff hit before it), this never even had an
        // execution path; the card's own "+Evasion" claim was dead flavor text, not a real,
        // un-implemented bonus. Replaced with real Weak Invisibility instead, on request -
        // "blending into the surroundings" fits hiding from view rather better than a flat
        // Evasion number anyway. See Move.InvisibilityRevealRange/StatusEffect's own field.
        public static readonly SpellCard Camouflage = new SpellCard(
            "Camouflage",
            "Blend into the surroundings: enemies can't see you unless they're within 3 tiles. Any action besides "
                + "moving, guarding, or ending your turn breaks it.",
            HeroClass.Hunter,
            new Move("Camouflage", "Become part of the terrain.",
                apCost: 1, mpCost: 2, range: 0, baseAccuracy: 1f, baseDamage: 0,
                inflictsStatusEffect: "Weak Invisibility", statusDurationTurns: 3, invisibilityRevealRange: 3),
            "imgs/Cards/Spells/Camouflage_CardArt");

        public static readonly SpellCard HuntersMark = new SpellCard(
            "Hunter's Mark",
            "Marks a distant target - they take +15% bonus damage from all sources for 3 turns.",
            HeroClass.Hunter,
            new Move("Hunter's Mark", "Once marked, there's nowhere left to hide.",
                apCost: 1, mpCost: 2, range: 5, baseAccuracy: 0.90f, baseDamage: 0,
                inflictsStatusEffect: "Marked", statusEffectChance: 0.90f, statusDurationTurns: 3) { AttackType = AttackType.Ranged },
            "imgs/Cards/Spells/HuntersMark_CardArt");

        public static readonly SpellCard Disengage = new SpellCard(
            "Disengage",
            "Leap backward out of melee range without provoking an opportunity attack.",
            HeroClass.Hunter,
            new Move("Disengage", "The best shot is the one you live to take.",
                apCost: 1, mpCost: 2, range: 3, baseAccuracy: 1f, baseDamage: 0,
                targetsAllies: true, isBlink: true),
            "imgs/Cards/Spells/Disengage_CardArt");

        public static readonly SpellCard BeastBond = new SpellCard(
            "Beast Bond",
            "Strengthens the bond with a tamed beast companion: +4 STR/+4 Speed for 3 turns. Requires an active Tame Beast.",
            HeroClass.Hunter,
            new Move("Beast Bond", "A word and a gesture your beast already knows.",
                apCost: 1, mpCost: 3, range: 3, baseAccuracy: 1f, baseDamage: 0,
                targetsAllies: true, inflictsStatusEffect: "Bonded", statusDurationTurns: 3,
                isBeastBond: true, strengthBuff: 4, speedBuff: 4),
            "imgs/Cards/Spells/BeastBond_CardArt");

        public static readonly SpellCard ArrowRain = new SpellCard(
            "Arrow Rain",
            "A volley of arrows arcs down over a target area, striking everyone caught beneath it - "
                + "requires a Bow or Crossbow equipped. Small base damage, plus a slice of your weapon's "
                + "own power, plus a touch of Strength.",
            HeroClass.Hunter,
            new Move("Arrow Rain", "The sky itself turns hostile.",
                apCost: 1, mpCost: 4, range: 5, baseAccuracy: 0.75f, baseDamage: 3,
                strengthDivisor: 8f, damageType: DamageType.Sharp,
                requiredWeaponTypes: new[] { WeaponType.Bow, WeaponType.Crossbow },
                weaponDamagePercent: 0.5f, hitsRadius: 4) { AttackType = AttackType.Ranged },
            "imgs/Cards/Spells/RainOfArrows_CardArt");

        public static readonly SpellCard PoisonShot = new SpellCard(
            "Poison Shot",
            "A coated arrowhead - light damage on its own, but leaves a lingering Poison. Requires a Bow or Crossbow.",
            HeroClass.Hunter,
            new Move("Poison Shot", "The wound is the least of their worries.",
                apCost: 1, mpCost: 2, range: 5, baseAccuracy: 0.85f, baseDamage: 4,
                strengthDivisor: 5f, damageType: DamageType.Sharp,
                inflictsStatusEffect: "Poisoned", statusEffectChance: 0.65f, statusDurationTurns: 3,
                requiredWeaponTypes: new[] { WeaponType.Bow, WeaponType.Crossbow }) { AttackType = AttackType.Ranged },
            "imgs/Cards/Spells/PoisonShot_CardArt");

        public static readonly SpellCard NetShot = new SpellCard(
            "Net Shot",
            "Fires a weighted net instead of an arrowhead - minimal damage, but a strong chance to root the target in place.",
            HeroClass.Hunter,
            new Move("Net Shot", "Sometimes the point isn't to hurt them.",
                apCost: 1, mpCost: 2, range: 4, baseAccuracy: 0.85f, baseDamage: 2,
                strengthDivisor: 6f, damageType: DamageType.Sharp,
                inflictsStatusEffect: "Snared", statusEffectChance: 0.80f, statusDurationTurns: 2) { AttackType = AttackType.Ranged },
            "imgs/Cards/Spells/NetShot_CardArt");

        public static readonly SpellCard Track = new SpellCard(
            "Track",
            "Widens your own Silhouette Zone from 3 to 5 tiles past your vision for 3 turns, hinting at enemies sooner.",
            HeroClass.Hunter,
            new Move("Track", "Every trail tells a story, if you know how to read it.",
                apCost: 1, mpCost: 2, range: 0, baseAccuracy: 1f, baseDamage: 0,
                inflictsStatusEffect: "Tracking", statusDurationTurns: 3, silhouetteExtraRangeOverride: 5),
            "imgs/Cards/Spells/Track_CardArt");

        // Reworked on request, into a pure setup buff instead of its own attack: "the next attack
        // by the Hunter is a guaranteed critical hit, and has a 100% hit chance." Resolved the
        // same self-utility way the other self-buffs are (SpellCaster.IsSelfUtility/
        // CastSelfUtility) - the actual guarantee is enforced where EVERY attack's hit/crit roll
        // already happens, AttackResolver.ResolveAgainst, consumed the instant it's used (see
        // StatusEffect.GuaranteesNextAttackCritAndHit's own doc comment for the exact rules).
        // 3 turns to actually land it - a judgment call (no expiry was specified), matching every
        // other Hunter self-buff's own default duration (Eagle Eye/Camouflage/Track) rather than
        // persisting indefinitely.
        public static readonly SpellCard VitalShot = new SpellCard(
            "Vital Shot",
            "Your next attack cannot miss and is a guaranteed critical hit, for 3 turns.",
            HeroClass.Hunter,
            new Move("Vital Shot", "One shot, exactly where it counts.",
                apCost: 1, mpCost: 3, range: 0, baseAccuracy: 1f, baseDamage: 0,
                inflictsStatusEffect: "Vital Shot", statusDurationTurns: 3, grantsGuaranteedNextAttack: true),
            "imgs/Cards/Spells/VitalShot_CardArt");

        /// <summary>
        /// Auto-granted (never drawn normally) once a class's deck AND hand are both completely
        /// empty - see Game1.EnsureReshuffleCardIfNeeded/CastReshuffle. Deliberately NOT part of
        /// AllCards below (so GetSpellsForClass/GetAllCards/every deck-building path never sees
        /// it - a class could otherwise draw it randomly mid-match, defeating the "only once
        /// you're actually out of cards" point of the mechanic) and has no RequiredClass gate of
        /// its own since the grant logic already decides who gets one, not this card's data. 1
        /// AP (the standing convention - see this class's own header comment) / 0 MP flat,
        /// always - exempt from the reshuffle cost increase it itself causes, so reshuffling can
        /// never price itself out of being affordable again later.
        /// </summary>
        public static readonly SpellCard Reshuffle = new SpellCard(
            "Reshuffle",
            "Shuffles every card you've used back into your deck. Each reshuffled card costs 1 more mana than before.",
            requiredClass: null,
            new Move("Reshuffle", "What's spent isn't gone - just harder to spend again.",
                apCost: 1, mpCost: 0, range: 0, baseAccuracy: 1f, baseDamage: 0, isReshuffle: true),
            "imgs/Cards/Spells/Reshuffle_CardArt");

        private static readonly List<SpellCard> AllCards = new List<SpellCard>
        {
            ArcaneBolt,
            Meditate, ForcedSleep, ConjurePotions, BandageWound, SecondWind,
            Brace, RallyCry, SteadyHands,
            ManaShield, Blink, FlameBurst, IceSpike, ChainLightning, EnchantWeapon,
            Fireball, FrostNova, ArcaneShield, StilledTongue, TeleportStrike, ManaBurn, ArcaneBarrage, ArcaneOrb, // Arcane Barrage took Magic Missile's slot (and ID)
            TezsMercy, ClearMind, MinorCleanse, RadiantBolt, BlessingOfLight, HallowedWard, TezsVigil,
            DawnfireSmite, MercyReach, DawnAndDusk, Consecration, GuardianStep, DivineRebuke, HaloOfTez,
            SanctifiedPrelude, SunflareTouch,
            Taunt, Bodyguard, Rage, MightySlash, ChallengingRoar, LastStand, JuggernautsResolve,
            ShieldWall, Whirlwind, Execute, Charge, BattleCry, CounterStance, Disarm, IronWill,
            PlaceTrap, TameBeast, EagleEye, MultiShot, PiercingShot, ExplosiveTrap, Camouflage,
            HuntersMark, Disengage, BeastBond, ArrowRain, PoisonShot, NetShot, Track, VitalShot,
        };

        /// <summary>Assigns every spell card a stable, sequential integer Id (1, 2, 3, ...) in the exact declaration order above - see SpellCard.Id and the dev console's "add card &lt;ID&gt;".</summary>
        static SpellCatalog()
        {
            for (int i = 0; i < AllCards.Count; i++)
                AllCards[i].Id = i + 1;
        }

        /// <summary>Every spell card a given class currently has access to: its class-specific cards plus every Generic (RequiredClass null) card.</summary>
        public static List<SpellCard> GetSpellsForClass(HeroClass heroClass)
        {
            var result = new List<SpellCard>();
            foreach (var card in AllCards)
            {
                if (card.RequiredClass == null || card.RequiredClass == heroClass)
                    result.Add(card);
            }
            return result;
        }

        /// <summary>Every spell card that exists, regardless of class - used by the dev console's "add card" command to look one up by name.</summary>
        public static List<SpellCard> GetAllCards() => new List<SpellCard>(AllCards);
    }
}
