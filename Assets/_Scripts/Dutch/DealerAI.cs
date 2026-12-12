using System.Collections.Generic;
using UnityEngine;

namespace DutchGame
{
    /// <summary>
    /// Fair, memory-based AI for the Dealer with 4 distinct difficulty levels:
    /// - Easy   (Łatwy):    Memorizes 1 initial card, occasionally forgets, ignores player pickups, passive Dutch.
    /// - Normal (Normalny): Memorizes 2 initial cards, solid basic swaps, single post-turn match check.
    /// - Hard   (Trudny):   Tracks public player pickups & failed reveals, chains matches before & after turn,
    ///                      values J/Q abilities, steals known low cards with Jack, estimates player threat.
    /// - Shark  (Rekin):    Ruthless Dutch tactics — pair-shedding double dumps, aggressive discard denial,
    ///                      precision Jack theft, and cutthroat Dutch timing (still 100% fair, never cheats).
    /// </summary>
    public class DealerAI
    {
        public DealerDifficulty Difficulty { get; set; } = DealerDifficulty.Shark;

        private readonly Dictionary<CardEntity, CardData> _memory = new Dictionary<CardEntity, CardData>();
        private readonly HashSet<CardEntity> _playerKeptCards = new HashSet<CardEntity>();

        private const float AvgUnknownValue = 6.3f;

        public void ResetForRound()
        {
            _memory.Clear();
            _playerKeptCards.Clear();
        }

        public void MemorizeCard(CardEntity card)
        {
            if (card != null)
                _memory[card] = card.Data;
        }

        public void ForgetCard(CardEntity card)
        {
            if (card != null)
            {
                _memory.Remove(card);
                _playerKeptCards.Remove(card);
            }
        }

        public bool KnowsCard(CardEntity card)
        {
            return card != null && _memory.ContainsKey(card);
        }

        /// <summary>
        /// Called when Player swaps a blind card drawn from Deck into their hand.
        /// </summary>
        public void NotePlayerSwappedIn(CardEntity card)
        {
            if (card == null) return;
            if (Difficulty >= DealerDifficulty.Normal)
                _playerKeptCards.Add(card);
        }

        /// <summary>
        /// Called when a Player's card is publicly seen (picked face-up from Discard Pile, or revealed during a failed match penalty).
        /// Hard & Shark remember publicly visible table information just like an attentive human player!
        /// </summary>
        public void NotePlayerPublicCard(CardEntity card)
        {
            if (card == null) return;

            if (Difficulty >= DealerDifficulty.Normal)
                _playerKeptCards.Add(card);

            if (Difficulty >= DealerDifficulty.Hard)
                _memory[card] = card.Data;
        }

        /// <summary>
        /// Dealer memorizes initial cards at round start (1 on Easy, 2 on Normal/Hard/Shark)
        /// and returns the chosen cards so they can be visibly lifted toward the Dealer.
        /// </summary>
        public List<CardEntity> MemorizeInitialCards(List<CardEntity> dealerHand)
        {
            _memory.Clear();
            List<CardEntity> peeked = new List<CardEntity>();
            if (dealerHand == null || dealerHand.Count == 0) return peeked;

            List<int> indices = new List<int>();
            for (int i = 0; i < dealerHand.Count; i++)
                indices.Add(i);

            int peekCount = Difficulty == DealerDifficulty.Easy ? 1 : 2;
            int count = Mathf.Min(peekCount, indices.Count);

            for (int k = 0; k < count; k++)
            {
                int pick = Random.Range(0, indices.Count);
                int idx = indices[pick];
                indices.RemoveAt(pick);
                CardEntity chosen = dealerHand[idx];
                MemorizeCard(chosen);
                peeked.Add(chosen);
            }

            return peeked;
        }

        /// <summary>
        /// On Easy difficulty, Dealer can occasionally suffer a memory slip at the start of its turn.
        /// </summary>
        public void OnDealerTurnStart(List<CardEntity> dealerHand)
        {
            if (Difficulty != DealerDifficulty.Easy || dealerHand == null || dealerHand.Count <= 1)
                return;

            if (Random.value < 0.18f)
            {
                List<CardEntity> knownOwn = new List<CardEntity>();
                for (int i = 0; i < dealerHand.Count; i++)
                {
                    if (_memory.ContainsKey(dealerHand[i]))
                        knownOwn.Add(dealerHand[i]);
                }
                if (knownOwn.Count > 1)
                {
                    CardEntity slip = knownOwn[Random.Range(0, knownOwn.Count)];
                    _memory.Remove(slip);
                }
            }
        }

        public bool CanChainMatchesAfterOwnTurn()
        {
            return Difficulty >= DealerDifficulty.Normal;
        }

        public int GetMaxMatchesPerWindow()
        {
            return Difficulty switch
            {
                DealerDifficulty.Easy => 1,
                DealerDifficulty.Normal => 1,
                DealerDifficulty.Hard => 4,
                DealerDifficulty.Shark => 8,
                _ => 1
            };
        }

        /// <summary>
        /// Checks if Dealer remembers a card in its own hand matching the top discard rank.
        /// </summary>
        public CardEntity FindKnownMatchingCard(List<CardEntity> dealerHand, CardRank topDiscardRank, bool isAfterOwnTurn)
        {
            if (dealerHand == null || dealerHand.Count == 0) return null;

            // Easy misses opportunistic matches frequently and never chains after its own turn
            if (Difficulty == DealerDifficulty.Easy)
            {
                if (isAfterOwnTurn) return null;
                if (Random.value < 0.45f) return null;
            }
            else if (Difficulty == DealerDifficulty.Normal && isAfterOwnTurn)
            {
                if (Random.value < 0.30f) return null;
            }

            // Pick a known matching card (if multiple exist, e.g. Red King vs Black King, NEVER dump Red King 0 if Black King 13 is available!)
            CardEntity bestMatch = null;
            int bestVal = -1;

            for (int i = 0; i < dealerHand.Count; i++)
            {
                CardEntity c = dealerHand[i];
                if (_memory.TryGetValue(c, out CardData remembered) && remembered.Rank == topDiscardRank)
                {
                    int val = remembered.GetDutchValue();
                    // On Hard/Shark, still worth dumping Red King (0) ONLY if it shrinks hand? Actually 0 == 0, shrinking hand is neutral/good,
                    // but always prioritize dumping Black King (13) first!
                    if (val > bestVal)
                    {
                        bestVal = val;
                        bestMatch = c;
                    }
                }
            }

            return bestMatch;
        }

        public float EstimateHandScore(List<CardEntity> hand, out int unknownCount, bool isPlayerHand = false)
        {
            float sum = 0f;
            unknownCount = 0;
            if (hand == null) return 0f;

            for (int i = 0; i < hand.Count; i++)
            {
                CardEntity c = hand[i];
                if (_memory.TryGetValue(c, out CardData data))
                {
                    sum += data.GetDutchValue();
                }
                else
                {
                    unknownCount++;
                    // If estimating Player's hand, cards the Player deliberately kept are likely lower (~3.0)
                    if (isPlayerHand && _playerKeptCards.Contains(c))
                        sum += 3.0f;
                    else
                        sum += AvgUnknownValue;
                }
            }
            return sum;
        }

        /// <summary>
        /// Decides whether Dealer should skip its turn and call "Dutch!".
        /// </summary>
        public bool ShouldCallDutch(List<CardEntity> dealerHand, List<CardEntity> playerHand, int roundTurnCount)
        {
            if (dealerHand == null || dealerHand.Count == 0) return true;

            float dealerEst = EstimateHandScore(dealerHand, out int unknowns, isPlayerHand: false);
            float playerEst = EstimateHandScore(playerHand, out _, isPlayerHand: true);

            switch (Difficulty)
            {
                case DealerDifficulty.Easy:
                    if (roundTurnCount < 4) return false;
                    return unknowns == 0 && dealerEst <= 5f;

                case DealerDifficulty.Normal:
                    if (roundTurnCount < 2) return false;
                    if (unknowns == 0 && dealerEst <= 7f) return true;
                    if (unknowns <= 1 && dealerEst <= 6.5f && roundTurnCount >= 3) return true;
                    if (dealerHand.Count <= 2 && dealerEst <= 8f && roundTurnCount >= 3) return true;
                    if (roundTurnCount >= 7 && dealerEst <= 9.5f && unknowns <= 1) return true;
                    return false;

                case DealerDifficulty.Hard:
                    if (roundTurnCount < 2) return false;
                    if (unknowns == 0 && dealerEst <= 8f && dealerEst <= playerEst - 2.5f) return true;
                    if (unknowns == 0 && dealerEst <= 5.5f) return true;
                    if (unknowns <= 1 && dealerEst <= 7.5f && dealerEst <= playerEst - 4f) return true;
                    if (dealerHand.Count <= 2 && unknowns == 0 && dealerEst <= 9f && playerHand.Count >= 3) return true;
                    if (roundTurnCount >= 5 && unknowns <= 1 && dealerEst <= playerEst - 5f && dealerEst <= 11f) return true;
                    return false;

                case DealerDifficulty.Shark:
                    if (roundTurnCount < 2) return false;
                    // Cutthroat timing: cut the player off before they optimize!
                    if (unknowns == 0 && dealerEst <= 6.5f) return true;
                    if (unknowns == 0 && dealerEst <= playerEst - 3.0f && dealerEst <= 11f) return true;
                    if (unknowns <= 1 && dealerEst <= playerEst - 4.5f && dealerEst <= 10.5f) return true;
                    if (dealerHand.Count < playerHand.Count && unknowns <= 1 && dealerEst <= playerEst - 2.5f && dealerEst <= 10f) return true;
                    if (roundTurnCount >= 4 && unknowns <= 1 && dealerEst <= 9f && playerHand.Count >= 3) return true;
                    return false;
            }

            return false;
        }

        /// <summary>
        /// Evaluates the net strategic gain of placing 'incoming' into slot 'i' of dealerHand.
        /// Positive value = good swap; higher is better.
        /// </summary>
        private float EvaluateSwapGain(List<CardEntity> dealerHand, int slotIdx, CardData incoming)
        {
            CardEntity current = dealerHand[slotIdx];
            int inVal = incoming.GetDutchValue();

            if (_memory.TryGetValue(current, out CardData curData))
            {
                int curVal = curData.GetDutchValue();
                float gain = curVal - inVal;

                // Hard & Shark value triggering a free Jack or Queen ability when swapping out J/Q!
                if (Difficulty >= DealerDifficulty.Hard)
                {
                    if (curData.Rank == CardRank.Queen) gain += 2.5f;
                    else if (curData.Rank == CardRank.Jack) gain += 3.2f;
                }

                // Shark recognizes pair-shedding! If Dealer holds ANOTHER card of the same rank as curData,
                // swapping curData onto the discard pile lets Dealer IMMEDIATELY chain-drop the 2nd copy too!
                if (Difficulty == DealerDifficulty.Shark)
                {
                    int extraCopies = CountKnownRankInHand(dealerHand, curData.Rank, excludeIndex: slotIdx);
                    if (extraCopies > 0 && curVal > 0)
                    {
                        gain += extraCopies * curVal * 0.9f;
                    }
                }

                return gain;
            }
            else
            {
                // Swapping out an unknown card also provides information value!
                float infoBonus = Difficulty switch
                {
                    DealerDifficulty.Easy => -1.5f,
                    DealerDifficulty.Normal => 0.0f,
                    DealerDifficulty.Hard => 0.8f,
                    DealerDifficulty.Shark => 1.3f,
                    _ => 0f
                };
                return (AvgUnknownValue + infoBonus) - inVal;
            }
        }

        private int CountKnownRankInHand(List<CardEntity> hand, CardRank rank, int excludeIndex)
        {
            int count = 0;
            for (int i = 0; i < hand.Count; i++)
            {
                if (i == excludeIndex) continue;
                if (_memory.TryGetValue(hand[i], out CardData d) && d.Rank == rank)
                    count++;
            }
            return count;
        }

        /// <summary>
        /// Decides whether Dealer wants to pick the top face-up Discard card instead of drawing from Deck.
        /// </summary>
        public bool ShouldTakeDiscard(List<CardEntity> dealerHand, CardData topDiscard)
        {
            if (dealerHand == null || dealerHand.Count == 0) return false;

            int val = topDiscard.GetDutchValue();

            if (Difficulty == DealerDifficulty.Easy)
                return val <= 2 && Random.value < 0.75f;

            if (Difficulty == DealerDifficulty.Normal)
            {
                if (val > 4) return false;
                float bestNormalGain = GetBestSwapGain(dealerHand, topDiscard, out _);
                return bestNormalGain >= 3.0f;
            }

            // Hard & Shark: take any card <= 5 (or <= 6 on Shark if dumping a pair/King) if expected gain is strong!
            int maxDiscardVal = Difficulty == DealerDifficulty.Shark ? 6 : 5;
            if (val > maxDiscardVal) return false;

            float bestGain = GetBestSwapGain(dealerHand, topDiscard, out _);
            float threshold = Difficulty == DealerDifficulty.Shark ? 2.8f : 3.5f;
            return bestGain >= threshold;
        }

        private float GetBestSwapGain(List<CardEntity> dealerHand, CardData incoming, out int bestIndex)
        {
            bestIndex = -1;
            float bestGain = float.MinValue;
            for (int i = 0; i < dealerHand.Count; i++)
            {
                float g = EvaluateSwapGain(dealerHand, i, incoming);
                if (g > bestGain)
                {
                    bestGain = g;
                    bestIndex = i;
                }
            }
            return bestGain;
        }

        /// <summary>
        /// Chooses which slot in Dealer's hand to swap the held card into, or -1 to discard it.
        /// </summary>
        public int ChooseSwapSlot(List<CardEntity> dealerHand, CardData heldCard, bool mustSwap)
        {
            if (dealerHand == null || dealerHand.Count == 0) return -1;

            // If drawn from deck and it's Jack (11) or Queen (12), discard directly to trigger special ability!
            if (!mustSwap && (heldCard.Rank == CardRank.Jack || heldCard.Rank == CardRank.Queen))
            {
                return -1;
            }

            // Shark bonus check: if drawn card from deck matches a high known card in Dealer's hand (>= 5),
            // discarding the drawn card lets Dealer immediately chain-drop its own copy!
            if (!mustSwap && Difficulty == DealerDifficulty.Shark)
            {
                int copiesInHand = CountKnownRankInHand(dealerHand, heldCard.Rank, -1);
                if (copiesInHand > 0 && heldCard.GetDutchValue() >= 4)
                {
                    float matchBenefit = copiesInHand * heldCard.GetDutchValue();
                    float swapGain = GetBestSwapGain(dealerHand, heldCard, out _);
                    if (matchBenefit >= swapGain)
                        return -1;
                }
            }

            float bestGain = GetBestSwapGain(dealerHand, heldCard, out int bestIdx);

            if (mustSwap)
                return bestIdx >= 0 ? bestIdx : 0;

            float minGain = Difficulty switch
            {
                DealerDifficulty.Easy => 2.8f,
                DealerDifficulty.Normal => 1.5f,
                DealerDifficulty.Hard => 0.9f,
                DealerDifficulty.Shark => 0.4f,
                _ => 1.5f
            };

            return (bestIdx >= 0 && bestGain >= minGain) ? bestIdx : -1;
        }

        /// <summary>
        /// Chooses which own card and which player card to swap when Dealer discards a Jack.
        /// </summary>
        public bool ChooseJackSwap(List<CardEntity> dealerHand, List<CardEntity> playerHand, out CardEntity dealerCard, out CardEntity playerCard)
        {
            dealerCard = null;
            playerCard = null;
            if (dealerHand == null || playerHand == null || dealerHand.Count == 0 || playerHand.Count == 0)
                return false;

            // 1. Find Dealer's worst card to give away
            int worstOwnVal = -1;
            CardEntity worstOwnKnown = null;
            CardEntity ownUnknown = null;

            for (int i = 0; i < dealerHand.Count; i++)
            {
                if (_memory.TryGetValue(dealerHand[i], out CardData d))
                {
                    int v = d.GetDutchValue();
                    if (v > worstOwnVal)
                    {
                        worstOwnVal = v;
                        worstOwnKnown = dealerHand[i];
                    }
                }
                else if (ownUnknown == null)
                {
                    ownUnknown = dealerHand[i];
                }
            }

            // 2. Find Player's best (lowest) card to steal
            CardEntity bestKnownLowPlayer = null;
            int lowestKnownPlayerVal = 99;
            List<CardEntity> keptPlayerCandidates = new List<CardEntity>();
            List<CardEntity> unknownPlayerCandidates = new List<CardEntity>();

            for (int i = 0; i < playerHand.Count; i++)
            {
                CardEntity pc = playerHand[i];
                if (_memory.TryGetValue(pc, out CardData pd))
                {
                    int pv = pd.GetDutchValue();
                    if (pv < lowestKnownPlayerVal)
                    {
                        lowestKnownPlayerVal = pv;
                        bestKnownLowPlayer = pc;
                    }
                }
                else
                {
                    if (_playerKeptCards.Contains(pc))
                        keptPlayerCandidates.Add(pc);
                    else
                        unknownPlayerCandidates.Add(pc);
                }
            }

            // Select Dealer's outgoing card
            float ownExpected = worstOwnKnown != null ? worstOwnVal : AvgUnknownValue;
            if (worstOwnKnown != null && (worstOwnVal >= 6 || ownUnknown == null))
            {
                dealerCard = worstOwnKnown;
                ownExpected = worstOwnVal;
            }
            else if (ownUnknown != null)
            {
                dealerCard = ownUnknown;
                ownExpected = AvgUnknownValue;
            }

            if (dealerCard == null) return false;

            // Easy: only swaps if holding >= 9, picks random player card
            if (Difficulty == DealerDifficulty.Easy)
            {
                if (worstOwnVal < 9) return false;
                dealerCard = worstOwnKnown;
                playerCard = playerHand[Random.Range(0, playerHand.Count)];
                return true;
            }

            // Hard & Shark: if Dealer KNOWS Player holds a strictly lower card (e.g. Red King 0 or Ace 1), STEAL IT!
            if (Difficulty >= DealerDifficulty.Hard && bestKnownLowPlayer != null)
            {
                float gain = ownExpected - lowestKnownPlayerVal;
                float minStealGain = Difficulty == DealerDifficulty.Shark ? 2.0f : 3.0f;
                if (gain >= minStealGain)
                {
                    playerCard = bestKnownLowPlayer;
                    return true;
                }
            }

            // Otherwise, skip if Dealer's worst card is already very low
            int minGiveVal = Difficulty == DealerDifficulty.Shark ? 5 : 6;
            if (ownExpected < minGiveVal) return false;

            // Target a card the Player deliberately swapped in (very likely low!), else an unknown player card (never steal a card Dealer knows is high!)
            if (keptPlayerCandidates.Count > 0)
            {
                playerCard = keptPlayerCandidates[Random.Range(0, keptPlayerCandidates.Count)];
                return true;
            }

            if (unknownPlayerCandidates.Count > 0)
            {
                playerCard = unknownPlayerCandidates[Random.Range(0, unknownPlayerCandidates.Count)];
                return true;
            }

            // Fallback: only swap with known player card if it actually improves Dealer's hand
            if (bestKnownLowPlayer != null && lowestKnownPlayerVal < ownExpected)
            {
                playerCard = bestKnownLowPlayer;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Chooses which card to peek at when Dealer discards a Queen.
        /// Prioritizes learning its own unknown cards first, then Player's high-priority unknown cards.
        /// </summary>
        public CardEntity ChooseQueenPeekTarget(List<CardEntity> dealerHand, List<CardEntity> playerHand)
        {
            if (Difficulty == DealerDifficulty.Easy)
            {
                List<CardEntity> all = new List<CardEntity>();
                if (dealerHand != null) all.AddRange(dealerHand);
                if (playerHand != null) all.AddRange(playerHand);
                return all.Count > 0 ? all[Random.Range(0, all.Count)] : null;
            }

            // 1. Own unknown cards first
            if (dealerHand != null)
            {
                for (int i = 0; i < dealerHand.Count; i++)
                {
                    if (!_memory.ContainsKey(dealerHand[i]))
                        return dealerHand[i];
                }
            }

            // 2. Hard & Shark: prioritize peeking at a card the Player deliberately swapped in!
            if (Difficulty >= DealerDifficulty.Hard && playerHand != null)
            {
                for (int i = 0; i < playerHand.Count; i++)
                {
                    if (!_memory.ContainsKey(playerHand[i]) && _playerKeptCards.Contains(playerHand[i]))
                        return playerHand[i];
                }
            }

            // 3. Any unknown Player card
            if (playerHand != null)
            {
                for (int i = 0; i < playerHand.Count; i++)
                {
                    if (!_memory.ContainsKey(playerHand[i]))
                        return playerHand[i];
                }
            }

            if (playerHand != null && playerHand.Count > 0)
                return playerHand[Random.Range(0, playerHand.Count)];
            if (dealerHand != null && dealerHand.Count > 0)
                return dealerHand[0];
            return null;
        }
    }
}
