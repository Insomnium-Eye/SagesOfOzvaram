using System;
using SagesOfOzvaram.Combat;

namespace SagesOfOzvaram.Objects
{
    /// <summary>
    /// A solid map object sitting on top of a Forest tile - NOT a tile type itself (Forest
    /// terrain is untouched; a Tree just occupies some Forest tiles) and NOT a BaseUnit (on
    /// request, corrected from two earlier passes that tried Race.Tree and then a BaseUnit
    /// subclass - "Trees shouldn't act like units at all... They are not descendants of units").
    /// Has its own 10 HP and its own damage rule (+40% from Sharp physical attacks) entirely
    /// independent of BaseUnit.TakeDamage/RaceCatalog - see TakeDamage below. Blocks movement by
    /// registering a Blocking Maps.MapObject on its own tile (see Game1.SpawnTree/RemoveTree),
    /// which piggybacks on the pathfinding blocking check Maps.Pathfinder.IsPassable already does
    /// against Tile.Objects - no separate blocking-tile system needed. Attacked through a
    /// dedicated path (Game1.ExecuteAttackOnTree) rather than Combat.AttackResolver, since that
    /// pipeline is BaseUnit-to-BaseUnit only. No sprite art exists for it yet, so Game1 draws a
    /// simple procedural placeholder instead (see DrawTreePlaceholder) rather than loading a
    /// texture.
    /// </summary>
    public class Tree : MapObject
    {
        public const int MaxHP = 10;

        public int HP = MaxHP;

        /// <summary>True once Weak Burning's wildfire has set this Tree alight - see Game1.TickFireAndFlames. While true, the tree takes TreeBurnDamagePerTick fire damage every round and FireTicksEndured counts upward until either it dies outright or TreeBurnDurationTurns is reached (forcing it to finish burning down even if its HP math alone wouldn't quite finish the job).</summary>
        public bool IsBurning;

        /// <summary>How many of its own fire-ticks this Tree has already endured since IsBurning was set - see TreeBurnDurationTurns.</summary>
        public int FireTicksEndured;

        /// <summary>True once this Tree died specifically to fire (TickFireAndFlames' own kill, not a weapon hit) - read once, immediately before removal, to decide whether it drops Wood (a normal kill) or Ash (a fire kill) - see Game1.TickFireAndFlames/ExecuteAttackOnTree.</summary>
        public bool DiedToFire;

        /// <summary>The Maps.MapObject id registered on this tile purely so Maps.Pathfinder.IsPassable's existing Tile.Objects blocking check treats this tile as solid - see Game1.SpawnTree/RemoveTree.</summary>
        public string BlockerId;

        /// <summary>
        /// This Tree's own height, in Height-feature units (2m each) - on request, randomized
        /// per tree between 2 (4m) and 10 (20m) at spawn time (Game1.SpawnTree). This is the
        /// tree's own "how tall it is" constant, the same role a unit's per-Race height constant
        /// plays (see BaseUnit height discussion) - once Tile.Height itself exists, a tree's
        /// effective top height will be TileHeight + this, same formula already agreed for any
        /// object resting on sloped ground. For now (Tile.Height not yet implemented), this only
        /// drives DrawTreePlaceholder's own visual scale, on request ("reflected in the
        /// placeholder sprite").
        /// </summary>
        public double HeightUnits;

        public Tree((int col, int row) tile)
        {
            Tile = tile;
        }

        /// <summary>
        /// Applies damage directly - not a BaseUnit, so none of BaseUnit.TakeDamage's own DEF/RES
        /// mitigation or RaceCatalog vulnerability pipeline applies here. A Tree has exactly one
        /// rule of its own instead: +40% extra from Sharp physical attacks (blades, points,
        /// claws, bites, arrows/bolts - on request).
        /// </summary>
        public void TakeDamage(int amount, DamageType damageType)
        {
            float raw = amount;
            if (damageType == DamageType.Sharp)
                raw *= 1.4f;

            // Wet: same Fire -30% / Electric +50% a Wet unit gets (see StatusEffect.CreateWet).
            if (IsWet && damageType == DamageType.Fire)
                raw *= 0.7f;
            else if (IsWet && damageType == DamageType.Electric)
                raw *= 1.5f;

            HP -= (int)Math.Round(raw);
            if (HP <= 0)
            {
                HP = 0;
                IsActive = false;
            }
        }
    }
}
