using System.Collections.Generic;

namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// Summon cards available. First-pass content - just Dusk Roachlin so far, pending the
    /// actual deck/draw and summon-to-battlefield mechanics described in the GDD (§4.1
    /// Card/Deck System). Numbers are first-pass placeholders pending a balance pass, same as
    /// everywhere else.
    /// </summary>
    public static class SummonCatalog
    {
        public static readonly SummonCard DuskRoachlin = new SummonCard(
            "Dusk Roachlin",
            manaCost: 5,
            unitType: "Roachlin",
            description: "A light-blind cave dweller that swarms prey in numbers, striking from darkness.",
            attack: 9, intelligence: 3, defense: 6, resistance: 4, accuracy: 7, evasion: 6, speed: 9,
            minDamage: 3, maxDamage: 12, hp: 12,
            artAssetPath: "imgs/Cards/Summons/DuskRoachlin_CardArt1");

        public static readonly SummonCard AetherfluffBeetle = new SummonCard(
            "Aetherfluff Beetle",
            manaCost: 1,
            unitType: "Beast",
            description: "At the start of each other unit's turn, restore 5 mana of any unit within 4 tiles.",
            attack: 0, intelligence: 2, defense: 4, resistance: 4, accuracy: 5, evasion: 8, speed: 5,
            minDamage: 0, maxDamage: 0, hp: 10,
            artAssetPath: "imgs/Cards/Summons/AetherBeetle_CardArt1");

        public static readonly SummonCard DuskRoachlinPriest = new SummonCard(
            "Dusk Roachlin Priest",
            manaCost: 15,
            unitType: "Roachlin",
            description: "A quiet spiritual leader of the roachlin: strikes with a cone of shadow and can mend an ally's wounds, healing roachlin kin double.",
            attack: 4, intelligence: 11, defense: 5, resistance: 10, accuracy: 7, evasion: 6, speed: 5,
            minDamage: 3, maxDamage: 9, hp: 18,
            artAssetPath: "imgs/Cards/Summons/GenericSummon_CardArt");

        public static readonly SummonCard Bearat = new SummonCard(
            "Bearat",
            manaCost: 8,
            unitType: "Beast",
            description: "A burly, rodent-like beast with heavy frame, thick hide, and relentless pressure in close combat. Maul hits hard and has a chance to stun or bleed its target.",
            attack: 18, intelligence: 2, defense: 9, resistance: 4, accuracy: 7, evasion: 5, speed: 6,
            minDamage: 13, maxDamage: 23, hp: 24,
            artAssetPath: "imgs/Cards/Summons/GenericSummon_CardArt");

        public static readonly SummonCard MirebackSlogger = new SummonCard(
            "Mireback Slogger",
            manaCost: 7,
            unitType: "Beast",
            description: "A swamp-born brute with a broad armored back and crushing weight, built to hold the line and shove enemies off balance.",
            attack: 10, intelligence: 2, defense: 11, resistance: 4, accuracy: 6, evasion: 3, speed: 4,
            minDamage: 5, maxDamage: 14, hp: 26,
            artAssetPath: "imgs/Cards/Summons/GenericSummon_CardArt");

        public static readonly SummonCard LanternmothCinderwing = new SummonCard(
            "Lanternmoth Cinderwing",
            manaCost: 6,
            unitType: "Beast",
            description: "A luminous cave moth that glows with old magic, spreading small bursts of mana, healing, and calm to nearby allies. Ember Spray can also set a target - or its tile - alight.",
            attack: 3, intelligence: 8, defense: 4, resistance: 8, accuracy: 7, evasion: 7, speed: 7,
            minDamage: 2, maxDamage: 7, hp: 12,
            artAssetPath: "imgs/Cards/Summons/GenericSummon_CardArt");

        public static readonly SummonCard Brambleboar = new SummonCard(
            "Brambleboar",
            manaCost: 6,
            unitType: "Beast",
            description: "A quick, thorn-backed boar, fragile and barely able to hurt on its own - but it drags a trail of brambles behind every step, slowing, cutting, and bleeding anything that wanders through.",
            attack: 3, intelligence: 2, defense: 3, resistance: 3, accuracy: 7, evasion: 5, speed: 10,
            minDamage: 2, maxDamage: 8, hp: 10,
            artAssetPath: "imgs/Cards/Summons/GenericSummon_CardArt");

        public static readonly SummonCard SiltfinMawpike = new SummonCard(
            "Siltfin Mawpike",
            manaCost: 5,
            unitType: "Beast",
            description: "A river-dwelling ambush predator: slow and easy to spot on land, but vanishes beneath the surface in water, striking fast and true before the ripples give it away again.",
            attack: 8, intelligence: 3, defense: 6, resistance: 5, accuracy: 8, evasion: 6, speed: 8,
            minDamage: 4, maxDamage: 12, hp: 16,
            artAssetPath: "imgs/Cards/Summons/GenericSummon_CardArt");

        public static readonly SummonCard GloamravenOssuary = new SummonCard(
            "Gloamraven Ossuary",
            manaCost: 7,
            unitType: "Beast",
            description: "A skeletal-winged scavenger that stalks the edges of battle, marking enemies and cutting through the dark with precise attacks.",
            attack: 7, intelligence: 6, defense: 5, resistance: 6, accuracy: 10, evasion: 8, speed: 9,
            minDamage: 3, maxDamage: 11, hp: 14,
            artAssetPath: "imgs/Cards/Summons/GenericSummon_CardArt");

        public static readonly SummonCard RootmossStonegloom = new SummonCard(
            "Rootmoss Stonegloom",
            manaCost: 9,
            unitType: "Golem",
            description: "A moss-veiled golem grown from ancient petrified roots and old stone: painfully slow and terribly hard to bring down. It crushes whatever stands beside it and hurls boulders at whatever doesn't.",
            attack: 9, intelligence: 3, defense: 16, resistance: 14, accuracy: 6, evasion: 2, speed: 1,
            minDamage: 8, maxDamage: 16, hp: 45,
            artAssetPath: "imgs/Cards/Summons/GenericSummon_CardArt");

        private static readonly List<SummonCard> AllCards = new List<SummonCard>
        {
            DuskRoachlin,
            AetherfluffBeetle,
            DuskRoachlinPriest,
            Bearat,
            MirebackSlogger,
            LanternmothCinderwing,
            Brambleboar,
            SiltfinMawpike,
            GloamravenOssuary,
            RootmossStonegloom
        };

        /// <summary>Assigns every summon card a stable, sequential integer Id starting at 1001 (so it's visually distinct from a SpellCard's 1-based Id at a glance) in the exact declaration order above - see SummonCard.Id and the dev console's "add card &lt;ID&gt;".</summary>
        static SummonCatalog()
        {
            for (int i = 0; i < AllCards.Count; i++)
                AllCards[i].Id = 1001 + i;
        }

        public static List<SummonCard> AllSummons => AllCards;
    }
}
