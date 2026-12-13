namespace SagesOfOzvaram.Objects
{
    /// <summary>
    /// A burning grass tile (Weak Burning's own wildfire-spread mechanic, on request) - now a
    /// MapObject (see that class's own doc comment - "trees, grass, and 'fire' are map objects"),
    /// tracked the same standalone way Trap is (Game1._flameTiles) rather than as a BaseUnit - no
    /// HP, no turn, not targetable, and must never appear in any pathfinding/targeting collection
    /// built from _units. Every tile this ever sits on has already had its own GrassPatch removed
    /// (see Game1.TryIgniteTile) the moment it ignited - which is also what makes the wildfire
    /// naturally stop spreading rather than loop forever: a tile that's already burned has no
    /// fuel left to catch fire again. See Game1.TickFireAndFlames/TryIgniteTile.
    /// </summary>
    public class FlameTile : MapObject
    {
        /// <summary>How many more of this fire's own round-ticks remain before it burns itself out and is removed from Game1._flameTiles. Does NOT affect how long it keeps igniting neighbors or hurting units while still alive - see Game1.TickFireAndFlames.</summary>
        public int TurnsRemaining;

        /// <summary>The GrassPatch this fire is burning, taken out of Game1._grassPatches while the fire is alight. If the fire burns out on its own, the grass is gone for good (tile becomes dirt); if water puts it out first (Game1.ApplyWetToTile), this patch is put back - the grass is spared.</summary>
        public GrassPatch BurningGrass;

        public FlameTile((int col, int row) tile, int turnsRemaining, GrassPatch burningGrass = null)
        {
            Tile = tile;
            TurnsRemaining = turnsRemaining;
            BurningGrass = burningGrass;
        }
    }
}
