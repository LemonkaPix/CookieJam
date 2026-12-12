using System;

namespace DutchGame
{
    public enum CardSuit
    {
        Hearts = 0,
        Diamonds = 1,
        Clubs = 2,
        Spades = 3
    }

    public enum CardRank
    {
        Ace = 1,
        Two = 2,
        Three = 3,
        Four = 4,
        Five = 5,
        Six = 6,
        Seven = 7,
        Eight = 8,
        Nine = 9,
        Ten = 10,
        Jack = 11,
        Queen = 12,
        King = 13
    }

    public enum DealerDifficulty
    {
        Easy = 0,
        Normal = 1,
        Hard = 2,
        Shark = 3
    }

    public static class DealerDifficultyExtensions
    {
        public static string GetPolishName(this DealerDifficulty diff)
        {
            return diff switch
            {
                DealerDifficulty.Easy => "Łatwy",
                DealerDifficulty.Normal => "Normalny",
                DealerDifficulty.Hard => "Trudny",
                DealerDifficulty.Shark => "Rekin",
                _ => "Normalny"
            };
        }
    }

    public enum CardOwner
    {
        Deck,
        Discard,
        PlayerHand,
        DealerHand,
        HeldByPlayer,
        HeldByDealer
    }

    public enum GamePhase
    {
        IntroSequence,
        StartupPrompt,
        Dealing,
        InitialPeek,
        PlayerTurnChoose,
        PlayerHoldingDrawnCard,
        PlayerHoldingDiscardCard,
        PlayerTurnEnd,
        PlayerAbilityJackSelectOwn,
        PlayerAbilityJackSelectDealer,
        PlayerAbilityQueenSelectAny,
        PlayerAbilityQueenViewing,
        DealerTurn,
        Animating,
        PlayerDrugPenalty,
        RoundOver
    }

    [Serializable]
    public struct CardData : IEquatable<CardData>
    {
        public CardSuit Suit;
        public CardRank Rank;

        public CardData(CardSuit suit, CardRank rank)
        {
            Suit = suit;
            Rank = rank;
        }

        public bool IsRed => Suit == CardSuit.Hearts || Suit == CardSuit.Diamonds;

        /// <summary>
        /// Dutch card scoring rules:
        /// Red King = 0, Ace = 1, 2-10 = face value, Jack = 11, Queen = 12, Black King = 13.
        /// </summary>
        public int GetDutchValue()
        {
            if (Rank == CardRank.King && IsRed)
                return 0;

            return (int)Rank;
        }

        public bool HasSpecialAbility =>
            Rank == CardRank.Jack || Rank == CardRank.Queen;

        public string GetPolishName()
        {
            string rankStr = Rank switch
            {
                CardRank.Ace => "As",
                CardRank.Jack => "Walet",
                CardRank.Queen => "Dama",
                CardRank.King => IsRed ? "Czerwony Król (0 pkt)" : "Czarny Król (13 pkt)",
                _ => ((int)Rank).ToString()
            };

            string suitStr = Suit switch
            {
                CardSuit.Hearts => "Kier",
                CardSuit.Diamonds => "Karo",
                CardSuit.Clubs => "Trefl",
                CardSuit.Spades => "Pik",
                _ => ""
            };

            return $"{rankStr} {suitStr}";
        }

        public string GetShortCode()
        {
            string r = Rank switch
            {
                CardRank.Ace => "A",
                CardRank.Jack => "J",
                CardRank.Queen => "Q",
                CardRank.King => "K",
                _ => ((int)Rank).ToString()
            };

            string s = Suit switch
            {
                CardSuit.Hearts => "♥",
                CardSuit.Diamonds => "♦",
                CardSuit.Clubs => "♣",
                CardSuit.Spades => "♠",
                _ => "?"
            };

            return r + s;
        }

        public bool Equals(CardData other) => Suit == other.Suit && Rank == other.Rank;
        public override bool Equals(object obj) => obj is CardData other && Equals(other);
        public override int GetHashCode() => ((int)Suit * 31) ^ (int)Rank;
        public override string ToString() => GetShortCode();
    }
}
