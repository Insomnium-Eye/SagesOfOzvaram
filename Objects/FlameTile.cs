namespace SagesOfOzvaram.Objects
{
    /// <summary>
    /// A burning grass tile (Burning status, on request - "it has a chance to 'spread' to
    /// adjacent units... this effect can also affect certain tiles... in the current version,
    /// lets make it so that it only affects 'grass' tiles"), tracked the same standalone way
    /// Trap is (Game1._flameTiles) rather than as a BaseUnit - no HP, no turn, not targetable,
    /// and must never appear in any pathfinding/targeting collection built from _units. Every
    /// tile this ever sits on has already had its own grass object permanently consumed
    /// (Maps.Tile.GrassConsumed = true) the moment it ignited - the same flag Consume Grass
    /// uses - which is also what makes the wildfire naturally stop spreading rather than loop
    /// forever: a tile that's already burned has no fuel left to catch fire again. See
    /// Game1.TickFireAndFlames/TryIgniteTile.
    /// </summary>
    public class FlameTile
    {
        public (int col, int row) Tile;

        /// <summary>How many more of this fire's own round-ticks remain before it burns itself out and is removed from Game1._flameTiles. Does NOT affect how long it keeps igniting neighbors or hurting units while still alive - see Game1.TickFireAndFlames.</summary>
        public int TurnsRemaining;
    }
}
