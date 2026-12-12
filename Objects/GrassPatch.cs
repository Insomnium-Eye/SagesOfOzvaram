namespace SagesOfOzvaram.Objects
{
    /// <summary>
    /// A grass tuft map object (see MapObject's own doc comment - "fully migrate grass to a
    /// MapObject instance") - no HP (can't be attacked or damaged at all), doesn't block
    /// movement, doesn't deal damage to anything standing on it. Seeded once per "grass" tile
    /// when Arena/Test Mode's map is built (see Game1.SeedMapObjects) and removed (not just
    /// flagged inactive - IsActive is unused here, the instance is simply taken out of
    /// Game1._grassPatches) the moment it's eaten by Consume Grass (Game1.ExecuteConsume) or
    /// ignited into a FlameTile (Game1.TryIgniteTile). Scoped to Arena/Test Mode only - Open
    /// World's own grass tufts are purely decorative (no Consume Grass, no fire there) and keep
    /// using the older Maps.Tile.HasGrassObject flag instead, which is all they ever needed.
    /// </summary>
    public class GrassPatch : MapObject
    {
        public GrassPatch((int col, int row) tile)
        {
            Tile = tile;
        }
    }
}
