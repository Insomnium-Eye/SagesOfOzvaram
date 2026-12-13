namespace SagesOfOzvaram.Units
{
    /// <summary>
    /// Playable/NPC races, per the GDD's race roster (§2).
    /// </summary>
    public enum Race
    {
        Human,
        Lethios,
        Vectium,

        // Summoned-creature races, not playable hero races - see RaceAttacks for each one's
        // innate move. One Race per summon (not a shared species pool) since RaceAttacks only
        // supports one move per Race and each summon needs its own distinct attack - "Race"
        // here functions as "creature type identifier," same as Roachlin already did before
        // these were added.
        Roachlin,
        DuskRoachlinPriest,
        AetherfluffBeetle,
        Bearat,
        MirebackSlogger,
        LanternmothCinderwing,
        Brambleboar,
        SiltfinMawpike,
        GloamravenOssuary,
        RootmossStonegloom,

        /// <summary>Not a creature at all - used by Units.Relics.Portal so it still has a Race to satisfy BaseUnit's constructor; falls back to RaceCatalog's zero-bonus default (no entry needed there), which is exactly right for a structure with no racial perks.</summary>
        GenericPortal,
    }

    public static class RaceExtensions
    {
        /// <summary>"AetherfluffBeetle" -> "Aetherfluff Beetle".</summary>
        public static string DisplayName(this Race race)
        {
            string s = race.ToString();
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (i > 0 && char.IsUpper(s[i]) && !char.IsUpper(s[i - 1]))
                    sb.Append(' ');
                sb.Append(s[i]);
            }
            return sb.ToString();
        }
    }
}
