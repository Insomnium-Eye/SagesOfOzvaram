namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// Whether an attack-capable Move is a melee strike or a ranged one, on request ("Melee hits
    /// aren't necessarily 1 or less in range... Attacks themselves should have the type 'Melee'
    /// or 'Ranged'") - deliberately its own explicit field rather than inferred from Range, since
    /// Range alone already gets this wrong for real moves in the catalog: the Cleric's own Mace
    /// Bash is Melee despite a Mace specialist's own +1 SpecialistRangeBonus pushing its
    /// EFFECTIVE range to 2 (the head "detaches on a chain" - still a melee weapon, just a long
    /// one), and Sword Pierce is Melee despite a base Range of 2 (a forward lunge, still close
    /// combat) - while Throw Dagger is Ranged despite being the same weapon Stab (Melee) swings.
    /// See Move.AttackType's own doc comment for where this is actually read.
    /// </summary>
    public enum AttackType
    {
        Melee,
        Ranged,
    }
}
