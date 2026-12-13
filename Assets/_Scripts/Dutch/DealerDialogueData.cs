using System;
using System.Collections.Generic;

namespace DutchGame
{
    public enum DialogueTone
    {
        Normal = 0,
        Ominous = 1,
        Mocking = 2,
        Cheat = 3
    }

    /// <summary>
    /// All dialogue trigger IDs. Names match the "id" field in
    /// Assets/Resources/Dialogue/dealer_dialogue.json.
    /// </summary>
    public enum DealerDialogueTrigger
    {
        // 0. Opening Intro & Baggie Pouring Sequence
        IntroWakeUpDarkFirst,
        IntroWakeUpDarkReturning,
        IntroBeforeEmerge,
        IntroEmergeTutorial,
        IntroEmergeSkipTutorial,
        IntroPouringBaggies,
        IntroGameBegins,

        // 1. Match & Round Start
        MatchStartFirst,
        MatchRematchAfterPlayerWin,
        MatchRematchAfterDealerWin,
        RoundStartPlayerFirst,
        RoundStartDealerFirst,
        RoundStartPlayerLastLife,
        RoundStartDealerCheatMode,
        RoundStartSuddenDeath,

        // 2. Initial Peek
        InitialPeekFirstCard,
        InitialPeekSlow,

        // 3. Player Card Actions
        PlayerTakeLowFromDiscard,
        PlayerTakeFromDiscard,
        PlayerDiscardDrawnHigh,
        PlayerDiscardDrawnLow,
        PlayerDiscardDrawnCard,
        PlayerSwapDiscardGoodCard,
        PlayerSwapDiscardHighCard,

        // 4. Matching Discard [LPM]
        PlayerMatchSuccess,
        PlayerMatchDownToLowCards,
        PlayerMatchFail,
        PlayerMatchFailHandLimit,

        // 5. Special Abilities (Jack & Queen)
        PlayerAbilityJackStart,
        PlayerAbilityJackAfterSwap,
        PlayerAbilityJackBadTrade,
        PlayerAbilityJackStoleGood,
        PlayerAbilityQueenPeekOwn,
        PlayerAbilityQueenPeekDealer,
        PlayerAbilitySkipped,
        DealerAbilityJack,
        DealerAbilityJackStealKnown,
        DealerAbilityQueenOwn,
        DealerAbilityQueenPlayer,

        // 6. Dealer Turn & Table Events
        DealerTakeFromDiscard,
        DealerOpportunisticMatch,
        DealerMatchChain,
        DealerLowCardCount,
        DeckReshuffled,

        // 7. Dealer Cheat Mode
        DealerCheatBrazenSwap,
        DealerCheatSleeveDig,
        DealerCheatIllegalDumpScramble,

        // 8. Calling "Dutch!"
        PlayerCallDutch,
        PlayerCallDutchEarly,
        DealerCallDutch,

        // 9. Round Over & Drug Penalty
        DealerTakesDrugPenalty,
        PlayerTakesDrugPenalty,
        RoundOverPlayerWin,
        RoundOverDealerFailedDutch,
        RoundOverDealerWin,
        RoundOverPlayerFailedDutch,
        RoundOverPlayerFailedDutchTie,
        RoundOverZeroPointsPlayer,
        RoundOverZeroPointsDealer,
        RoundOverCloseCall,
        RoundOverPlayerDisaster,

        // 10. Match Over
        MatchOverPlayerWin,
        MatchOverPlayerWinAfterCheat,
        MatchOverDealerWin,

        // 11. Table & Meta Interactions
        RulesSheetReadFirst,
        RulesSheetReadAgain,
        RulesSheetReadAfterCheat,
        PlayerIdleTurn,
        LockedBellClicked,
        TouchDealerCardsForbidden,

        // 12. Guided Interactive Tutorial (free round, no life loss)
        TutorialStartPeek,
        TutorialPeekConfirm,
        TutorialMatchThrow,
        TutorialMatchSuccess,
        TutorialSwapLowCard,
        TutorialEndFirstTurn,
        TutorialDealerTurn,
        TutorialDrawQueen,
        TutorialQueenHolding,
        TutorialQueenSelect,
        TutorialDrawJack,
        TutorialJackHolding,
        TutorialJackSelect,
        TutorialCallDutch,
        TutorialDutchCalled,
        TutorialFinishWin,
        TutorialFinishLose,

        // Story beats are appended to preserve existing serialized enum values.
        IntroHangar,
        IntroPoisonedSupply,
        IntroSuspect,
        IntroCardWager,
        IntroStakes,
        TutorialTakeFromDiscard
    }

    /// <summary>
    /// Optional runtime values substituted into dialogue placeholders:
    /// {card}, {playerScore}, {dealerScore}, {round}.
    /// </summary>
    public struct DialogueContext
    {
        public string CardName;
        public int PlayerScore;
        public int DealerScore;
        public int RoundNumber;
        // Doses actually taken by the Dealer, not the Player or rounds elapsed.
        public int DealerIntoxicationStage;

        public string Format(string template)
        {
            if (string.IsNullOrEmpty(template)) return string.Empty;

            string result = template;
            if (!string.IsNullOrEmpty(CardName))
                result = result.Replace("{card}", CardName);
            result = result.Replace("{playerScore}", PlayerScore.ToString());
            result = result.Replace("{dealerScore}", DealerScore.ToString());
            result = result.Replace("{round}", RoundNumber.ToString());
            return result;
        }
    }

    [Serializable]
    public class DealerDialogueEntry
    {
        public string id;
        public string description;
        public float chance = 1f;
        public int priority = 1;
        public float cooldown = 0f;
        public string tone = "normal";
        // Opt out per dialogue; omitted fields keep existing JSON skippable.
        public bool blockSkipping;
        public string[] lines;
        public string[] warmedLines;
        public string[] intoxicatedLines;

        public string[] GetLines(int dealerIntoxicationStage)
        {
            if (dealerIntoxicationStage >= 2 && intoxicatedLines != null && intoxicatedLines.Length > 0)
                return intoxicatedLines;
            if (dealerIntoxicationStage >= 1 && warmedLines != null && warmedLines.Length > 0)
                return warmedLines;
            return lines;
        }

        public DialogueTone GetTone()
        {
            if (string.IsNullOrEmpty(tone)) return DialogueTone.Normal;
            switch (tone.Trim().ToLowerInvariant())
            {
                case "ominous": return DialogueTone.Ominous;
                case "mocking": return DialogueTone.Mocking;
                case "cheat": return DialogueTone.Cheat;
                default: return DialogueTone.Normal;
            }
        }
    }

    [Serializable]
    public class DealerDialogueDatabase
    {
        public List<DealerDialogueEntry> entries = new List<DealerDialogueEntry>();
    }
}
