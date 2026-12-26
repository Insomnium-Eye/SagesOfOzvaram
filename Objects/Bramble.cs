using SagesOfOzvaram.Units;

namespace SagesOfOzvaram.Objects
{
    /// <summary>
    /// A patch of thorns left behind by a trail-leaving unit (BaseUnit.LeavesBrambleTrail - on
    /// request, the Brambleboar), on request: "leaves a trail of brambles... behind it, as it
    /// walks." Passable (on request, "the brambles should be passable") - never registers as a
    /// Blocking Maps.MapObject the way Tree does, so it never affects pathfinding. Tracked in its
    /// own list (Game1._brambles), same reasoning Trap/FlameTile already use: no HP-bearing turn
    /// of its own, must never appear in any "every living unit" collection built from _units.
    ///
    /// "Easily destroyed" (on request, confirmed with the user): 1 HP - any attack that actually
    /// deals damage to a unit standing on this tile destroys it instantly (Game1.ApplyBrambleDestruction),
    /// no dedicated targeting of its own needed. Also expires naturally after TurnsRemaining
    /// rounds (on request, "only lasting up to 3 turns") - whichever comes first.
    /// </summary>
    public class Bramble : MapObject
    {
        public const int MaxHP = 1;

        public int HP = MaxHP;

        /// <summary>How many more rounds (see Game1.TickBrambles) this patch survives before withering away on its own - reset to BrambleDurationTurns every time the trail-leaver re-enters this same tile.</summary>
        public int TurnsRemaining;

        /// <summary>Whoever left this patch - credited for the aggro its hazard effect generates (Game1.ApplyAfflictionPlacementAggro), same as Trap.Owner. May no longer be alive/on the field; the patch still works.</summary>
        public BaseUnit Source;

        public Bramble((int col, int row) tile, int turnsRemaining, BaseUnit source)
        {
            Tile = tile;
            TurnsRemaining = turnsRemaining;
            Source = source;
        }
    }
}
