namespace SagesOfOzvaram.Objects
{
    /// <summary>
    /// Base type for a stationary, non-creature entity that lives at a tile position - entirely
    /// unrelated to Units.BaseUnit (on request, after two earlier passes tried folding this into
    /// Race and then into a BaseUnit subclass: "Trees shouldn't act like units at all... They are
    /// not descendants of units. They can take damage, or sometimes not take damage. Some can
    /// deal damage when passed on, some cant. Lets make it so that trees, grass, and 'fire' are
    /// map objects."). A MapObject never takes a turn, is never a valid Move/spell target through
    /// Combat.AttackResolver, and never appears in Game1._units. Each concrete subclass
    /// (Tree, GrassPatch, FlameTile) decides for itself whether it has HP, blocks movement, or
    /// deals damage to a unit standing on/near it - nothing here assumes any of those apply.
    /// </summary>
    public abstract class MapObject
    {
        public (int col, int row) Tile;

        /// <summary>True until this object is destroyed/consumed/burned out and removed from whichever Game1 list tracks it (_trees, _grassPatches, _flameTiles).</summary>
        public bool IsActive = true;
    }
}
