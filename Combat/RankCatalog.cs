using System.Collections.Generic;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// Starting Max AP per UnitRank - on request, "for now the only thing making them different."
    /// Weak (1)/Normal (3)/Elite (5) are the real, explicitly requested values. Hero/Boss/
    /// Legendary/Mythical aren't used by any current unit, so their numbers below just continue
    /// the stated +2-per-step pattern rather than being separately specified - unconfirmed
    /// placeholders, not real balance, until an actual unit of one of those ranks exists.
    /// </summary>
    public static class RankCatalog
    {
        private static readonly Dictionary<UnitRank, int> MaxAPByRank = new Dictionary<UnitRank, int>
        {
            [UnitRank.Weak] = 1,
            [UnitRank.Normal] = 3,
            [UnitRank.Elite] = 5,
            [UnitRank.Hero] = 7,
            [UnitRank.Boss] = 9,
            [UnitRank.Legendary] = 11,
            [UnitRank.Mythical] = 13,
        };

        public static int GetMaxAP(UnitRank rank) => MaxAPByRank[rank];

        /// <summary>
        /// Fog of War vision radius (tiles) by Rank, on request - replacing the previous "hero
        /// default 5, every Beast/Roachlin summon explicitly overrides to 3" setup with a real
        /// Rank-driven table, so vision depends on what KIND of unit this is rather than a plain
        /// default plus ad hoc per-unit overrides. Weak/Normal (3) and Elite/Hero (5) are the
        /// real, explicitly requested values - Normal landing on 3 and Elite on 5 happens to
        /// reproduce the exact numbers every current unit already had (the 4 Apprentice heroes
        /// are Elite, every summon is Normal), so this is a pure refactor for them, not a balance
        /// change. Boss/Legendary/Mythical (10, "everything above them") aren't used by any
        /// current unit - unconfirmed placeholders, not real balance, until one exists. Vision
        /// still isn't tied to a unit's Level at all (on request, explicitly) - only Rank, and
        /// explicit modifiers layered on top afterward (e.g. Open World's own ViewRange = 10
        /// override, Track's temporary radius) - never read directly; always go through
        /// BaseUnit.ViewRange, which this only sets the STARTING value of at construction.
        /// </summary>
        private static readonly Dictionary<UnitRank, int> ViewRangeByRank = new Dictionary<UnitRank, int>
        {
            [UnitRank.Weak] = 3,
            [UnitRank.Normal] = 3,
            [UnitRank.Elite] = 5,
            [UnitRank.Hero] = 5,
            [UnitRank.Boss] = 10,
            [UnitRank.Legendary] = 10,
            [UnitRank.Mythical] = 10,
        };

        public static int GetViewRange(UnitRank rank) => ViewRangeByRank[rank];
    }
}
