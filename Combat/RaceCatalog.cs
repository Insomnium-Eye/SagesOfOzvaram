using System.Collections.Generic;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// Racial perks - a stat bonus (or two) paired with a specific elemental vulnerability,
    /// applied automatically to EVERY unit of that race regardless of class. Mirrors
    /// ClassCatalog's per-class weapon specializations, but keyed by Race instead of HeroClass.
    /// Stat bonuses feed into BaseUnit's Effective*/MitigationPercent properties - nothing reads
    /// Strength/Defense/Resistance/Evasion directly in combat math, only the Effective* versions.
    /// </summary>
    public static class RaceCatalog
    {
        public class RacialModifiers
        {
            public int StrengthBonus { get; init; }
            public int DefenseBonus { get; init; }
            public int ResistanceBonus { get; init; }
            public int EvasionBonus { get; init; }

            /// <summary>
            /// This race's own height, in the Height feature's units (2m each) - NOT an additive
            /// bonus like every other field here, the absolute "how tall is this species"
            /// constant read by BaseUnit.HeightUnits for every unit of this race regardless of
            /// class. On request: Human 0.5 (average human height), Vectium 0.3, Lethios 1.0,
            /// Aetherfluff Beetle 1.3 ("the cows of Ozvaram"), Gloamraven Ossuary 0.6 ("a
            /// primitive giant corvid"). Every other current beast is a judgment call from its
            /// own flavor text, not yet confirmed by the user.
            /// </summary>
            public double HeightUnits { get; init; } = 0.5;

            /// <summary>
            /// Every DamageType this race takes extra damage from, and by how much (0.02 = +2%),
            /// applied in BaseUnit.TakeDamage BEFORE normal DEF/RES mitigation (so DEF/RES still
            /// mitigates part of the inflated amount, rather than being tacked on after - this
            /// doc previously said "after", which was wrong; the code was always "before").
            /// Generalized from a single nullable VulnerableTo+VulnerabilityBonusPercent pair to
            /// a dictionary so a race can have more than one (e.g. Roachlin: Fire +50%). A
            /// DamageType present here with 0% (e.g. Roachlin: Light) is still "vulnerable" for
            /// GuaranteedWeakBlindFrom below, just with no extra damage.
            /// </summary>
            public Dictionary<DamageType, float> DamageVulnerabilities { get; init; } = new Dictionary<DamageType, float>();

            /// <summary>
            /// If set, being hit by THIS DamageType always inflicts Weak Blind (100% - no roll,
            /// regardless of whatever InflictsStatusEffect the move itself carries) - e.g.
            /// Roachlin + Light. Deliberately narrow (just this one status, not a generic "any
            /// status on any damage type" reaction system) since it's the only current case that
            /// needs it - generalize later if a second one ever comes up.
            /// </summary>
            public DamageType? GuaranteedWeakBlindFrom { get; init; }
        }

        private static readonly RacialModifiers None = new RacialModifiers();

        private static readonly Dictionary<Race, RacialModifiers> Modifiers = new Dictionary<Race, RacialModifiers>
        {
            [Race.Vectium] = new RacialModifiers { EvasionBonus = 5, HeightUnits = 0.3, DamageVulnerabilities = new Dictionary<DamageType, float> { [DamageType.Electric] = 0.02f } },
            [Race.Human] = new RacialModifiers { ResistanceBonus = 7, HeightUnits = 0.5, DamageVulnerabilities = new Dictionary<DamageType, float> { [DamageType.Poison] = 0.04f } },
            [Race.Lethios] = new RacialModifiers { StrengthBonus = 2, DefenseBonus = 2, HeightUnits = 1.0, DamageVulnerabilities = new Dictionary<DamageType, float> { [DamageType.Frost] = 0.10f } },
            [Race.Roachlin] = new RacialModifiers
            {
                HeightUnits = 0.5,
                DamageVulnerabilities = new Dictionary<DamageType, float> { [DamageType.Fire] = 0.50f, [DamageType.Light] = 0f },
                GuaranteedWeakBlindFrom = DamageType.Light,
            },

            // Summon-only races (see Units.Race) - HeightUnits is the only field any of these
            // need here, since summons set every other stat directly in their own constructor
            // rather than via an additive racial bonus. Values marked "judgment call" below were
            // the assistant's own estimate from each creature's flavor text, not yet confirmed
            // by the user - open to correction once actually tested in-game.
            [Race.DuskRoachlinPriest] = new RacialModifiers { HeightUnits = 0.5 }, // judgment call - same family as Roachlin
            [Race.AetherfluffBeetle] = new RacialModifiers { HeightUnits = 1.3 }, // confirmed: "the cows of Ozvaram"
            [Race.Bearat] = new RacialModifiers { HeightUnits = 0.55 }, // judgment call
            [Race.MirebackSlogger] = new RacialModifiers { HeightUnits = 0.8 }, // judgment call
            [Race.LanternmothCinderwing] = new RacialModifiers { HeightUnits = 0.25 }, // judgment call - small moth
            [Race.Brambleboar] = new RacialModifiers { HeightUnits = 0.35 }, // judgment call
            [Race.SiltfinMawpike] = new RacialModifiers { HeightUnits = 0.3 }, // judgment call
            [Race.GloamravenOssuary] = new RacialModifiers { HeightUnits = 0.6 }, // confirmed: "a primitive giant corvid"
            [Race.RootmossStonegloom] = new RacialModifiers { HeightUnits = 0.9 }, // judgment call
        };

        public static RacialModifiers GetModifiers(Race race) => Modifiers.TryGetValue(race, out var mods) ? mods : None;
    }
}
