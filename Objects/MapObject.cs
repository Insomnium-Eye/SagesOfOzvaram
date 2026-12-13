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

        /// <summary>
        /// Wetness, same idea as a unit's Wet status (see Combat.StatusEffect.CreateWet): 0 = dry,
        /// -1 = wet for as long as the rain that soaked it lasts (dried when it stops), &gt;0 =
        /// wet for that many more rounds (e.g. a future water spell). A wet object can't catch
        /// fire, and a burning one is put out the moment it gets wet - see Game1.ApplyWetToTile.
        /// A FlameTile is never wet: getting wet removes it outright.
        /// </summary>
        public int WetTurnsRemaining;

        public bool IsWet => WetTurnsRemaining != 0;

        /// <summary>Soak this object for `durationTurns` (-1 = until the rain stops). Never shortens existing wetness: indefinite beats any count, otherwise the longer count wins.</summary>
        public void MakeWet(int durationTurns)
        {
            if (WetTurnsRemaining == -1 || durationTurns == -1)
                WetTurnsRemaining = -1;
            else
                WetTurnsRemaining = System.Math.Max(WetTurnsRemaining, durationTurns);
        }
    }
}
