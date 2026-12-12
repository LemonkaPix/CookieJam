using UnityEngine;

namespace DutchGame
{
    /// <summary>
    /// References all sliced sprites from the single CardsSpritesheet.png:
    /// - 4 suit symbols (Hearts, Diamonds, Clubs, Spades)
    /// - 13 rank glyphs (A, 2..10, J, Q, K)
    /// - 1 CardFrontBase sprite (tło awersu karty)
    /// - 3 center illustrations ONLY for Face Cards (Jack, Queen, King)
    /// - 1 CardBack sprite (rewers karty)
    /// </summary>
    [CreateAssetMenu(fileName = "CardSpriteAtlas", menuName = "Dutch/Card Sprite Atlas")]
    public class CardSpriteAtlas : ScriptableObject
    {
        [Header("Source Single Spritesheet Texture (Read/Write Enabled)")]
        public Texture2D SourceSpritesheet;

        [Header("4 Suit Symbols (Hearts, Diamonds, Clubs, Spades)")]
        public Sprite SuitHearts;
        public Sprite SuitDiamonds;
        public Sprite SuitClubs;
        public Sprite SuitSpades;

        [Header("13 Numbers / Letters (Index 0 = Ace, 1 = 2 ... 12 = King)")]
        public Sprite[] RankSprites = new Sprite[13];

        [Header("Card Front Background (Tło awersu karty ze Spritesheetu)")]
        public Sprite CardFrontBase;

        [Header("Illustrations ONLY for Face Cards (Jack, Queen, King)")]
        public Sprite ArtJack;
        public Sprite ArtQueen;
        public Sprite ArtKing;

        [Header("Card Back (Rewers z tego samego Spritesheetu)")]
        public Sprite CardBack;

        [Header("Colors")]
        public Color RedSuitColor = new Color(0.784f, 0.102f, 0.141f, 1f);
        public Color BlackSuitColor = new Color(0.095f, 0.095f, 0.12f, 1f);
        public Color CardPaperColor = new Color(0.972f, 0.956f, 0.922f, 1f);

        public Sprite GetSuitSprite(CardSuit suit)
        {
            return suit switch
            {
                CardSuit.Hearts => SuitHearts,
                CardSuit.Diamonds => SuitDiamonds,
                CardSuit.Clubs => SuitClubs,
                CardSuit.Spades => SuitSpades,
                _ => SuitSpades
            };
        }

        public Sprite GetRankSprite(CardRank rank)
        {
            int idx = (int)rank - 1;
            if (RankSprites != null && idx >= 0 && idx < RankSprites.Length)
                return RankSprites[idx];
            return null;
        }

        public Sprite GetCenterArtSprite(CardRank rank)
        {
            return rank switch
            {
                CardRank.Jack => ArtJack,
                CardRank.Queen => ArtQueen,
                CardRank.King => ArtKing,
                _ => null
            };
        }

        public Color GetColorForSuit(CardSuit suit)
        {
            return (suit == CardSuit.Hearts || suit == CardSuit.Diamonds)
                ? RedSuitColor
                : BlackSuitColor;
        }
    }
}
