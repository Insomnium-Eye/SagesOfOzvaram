using SagesOfOzvaram.Units;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// One spell-card deck a unit may cast from: either every card of a class (AllCards) or only
    /// specific named cards from it. A unit can hold several (see BaseUnit.Decks), e.g. a creature
    /// with its own unique kit that can also cast Fireball (Sorcerer) and Dawn and Dusk (Cleric).
    /// A hero with no custom access gets exactly one: All cards of its own Class.
    /// </summary>
    public sealed class DeckAccess
    {
        public HeroClass Class { get; }
        public bool AllCards { get; }

        /// <summary>The specific cards allowed when AllCards is false (matched by SpellCard.Name, case-insensitive).</summary>
        public IReadOnlyList<string> CardNames { get; }

        private DeckAccess(HeroClass heroClass, bool allCards, IEnumerable<string> cardNames)
        {
            Class = heroClass;
            AllCards = allCards;
            CardNames = (cardNames ?? Enumerable.Empty<string>()).ToList();
        }

        public static DeckAccess All(HeroClass heroClass) => new DeckAccess(heroClass, true, null);

        public static DeckAccess Only(HeroClass heroClass, params string[] cardNames) => new DeckAccess(heroClass, false, cardNames);

        /// <summary>True if this deck lets its holder cast `card`. Classless cards (RequiredClass null) come with any full deck, same as SpellCatalog.GetSpellsForClass.</summary>
        public bool Allows(SpellCard card)
        {
            bool inClass = card.RequiredClass == null || card.RequiredClass == Class;
            if (!inClass)
                return false;
            return AllCards || CardNames.Any(n => string.Equals(n, card.Name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Every card this deck allows.</summary>
        public List<SpellCard> GetCards() => SpellCatalog.GetAllCards().Where(Allows).ToList();
    }
}
