# CookieJam — Dutch Card Game Architecture

> Technical reference for developers and AI agents working on this Unity 3D project.

---

## 1. Engine & Environment Constraints

| Setting | Value | Notes |
|---|---|---|
| **Unity Version** | `6000.7.0f1` | Avoid deprecated APIs: use `FindAnyObjectByType<T>()` (not `FindObjectOfType`/`FindFirstObjectByType`) and `GetEntityId()` (not `GetInstanceID()`). |
| **Render Pipeline** | URP `17.7.0` | Materials use `Universal Render Pipeline/Lit` (`_BaseMap`, `_BaseColor`, `_EmissionColor`). |
| **Input System** | **New Input System ONLY** (`activeInputHandler: 1`) | **Never** call legacy `UnityEngine.Input`. Always use `UnityEngine.InputSystem` (`Mouse.current`, `Keyboard.current`) and `InputSystemUIInputModule` on `EventSystem`. |
| **UI System** | `UnityEngine.UI` (uGUI) | Built programmatically in `DutchHUD.cs` using `LegacyRuntime.ttf` (full Polish diacritic support: `ą ć ę ł ń ó ś ź ż`). |
| **Active Scene** | `Assets/_Scenes/DutchGame.unity` | Set as Build Index `0`. |

---

## 2. Directory & Script Map

All gameplay scripts live in `Assets/_Scripts/Dutch/` under `namespace DutchGame`:

| File | Role |
|---|---|
| `CardEnums.cs` | Core enums (`CardSuit`, `CardRank`, `DealerDifficulty`, `CardOwner`, `GamePhase`) and `CardData` struct (`GetDutchValue()`, `HasSpecialAbility`, Polish formatting). |
| `CardSpriteAtlas.cs` | `ScriptableObject` (`Assets/Images/CardSpriteAtlas.asset`) holding references to all 22 sliced sprites from the single `CardsSpritesheet.png`. |
| `CardFaceGenerator.cs` | Runtime CPU texture compositor. Dynamically builds and caches mipmapped `512×768` front textures for all 52 cards (including dynamic pip layouts for `2–10`) and extracts the `CardBack` texture from `CardSpriteAtlas`. |
| `CardEntity.cs` | 3D physical card `MonoBehaviour`: slim box body, front/back quads, highlight rim, `BoxCollider`, smooth cubic-eased arc/flat interpolation, hover lift, and levitation bobbing (`SetLevitating`). |
| `DutchGameManager.cs` | Central state machine, input raycasting, dealing, turn orchestration, matching/penalties, Jack/Queen privileges, Dutch showdown & 3-lives match loop, and desperate Dealer brazen cheats. |
| `DealerAI.cs` | Fair memory-based AI (locked to `DealerDifficulty.Shark`). Tracks Dealer's own memorized cards plus publicly visible Player cards (taken face-up from Discard or revealed on failed match penalty). |
| `DutchHUD.cs` | Minimalist uGUI HUD: Top-Left Scoreboard (round, starter, 3 lives `♥♥♥`, points, cards), Top-Center phase prompt & toast banner, hover tooltip, contextual bottom action bar (`Zakryj`, `Odrzuć`, `Zakończ turę`, `Pomiń`), and Round/Match Over modal. |
| `DutchAudio.cs` | Procedural PCM audio synthesizer (`AudioClip.Create`) for card slide, table tap, brass bell, penalty buzz, ability chime, win/lose chords, and sinister Dealer cheat sting. |
| `FirstPersonTableCamera.cs` | Seated First-Person *Buckshot Roulette*-style camera with subtle cursor parallax, idle breathing, and impact shake (`TriggerShake`). Cursor stays unlocked for direct raycast clicking. |
| `DutchBell.cs` | Clickable 3D physical brass desk bell on the table for calling **"DUTCH!"**, with plunger press animation and hover glow. |
| `RulesSheet.cs` | Clickable 3D physical aged-paper rules sheet on the table. Smoothly flies in front of the camera when picked up (LPM or `[H]`) and returns to the table on any click / `[H]` / `[Esc]` / `[Space]`. |

---

## 3. Single-Spritesheet Card Pipeline

### Design Invariant
Cards are **never** stored as 52 pre-rendered card images. All card visuals are dynamically composed at runtime from a single sliced spritesheet: **`Assets/Images/CardsSpritesheet.png` (`2616 × 1568`, RGBA32)**.

### Spritesheet Layout (Unity Bottom-Up Coordinates, Centered on Alpha Bounds)

| Band | Slice Size | Slices |
|---|---|---|
| **Suits (4)** | `244 × 244` (centered squares) | `Suit_Hearts`, `Suit_Diamonds`, `Suit_Clubs`, `Suit_Spades` |
| **Ranks (13)** | `216 × 216` (centered squares) | `Rank_A`..`Rank_8` (row 1), `Rank_9`, `Rank_10`, `Rank_J`, `Rank_Q`, `Rank_K` (row 2) — tinted red/black at runtime |
| **Base, Face Art & CardBack (5)** | `489–524 × 748–786` (tightly centered) | `CardFrontBase` (`17, 17, 489×748`), `Art_Jack` (`538, 17, 490×748`), `Art_Queen` (`1062, 17, 489×748`), `Art_King` (`1588, 17, 490×748`), `CardBack` (`2092, 0, 524×786`) |

### Texture Importer Requirements (`CardsSpritesheet.png`)
- `TextureType = Sprite`, `SpriteMode = Multiple` (22 named slices)
- **`isReadable = true`** (required by `CardFaceGenerator` calling `GetPixels32()`)
- `maxTextureSize = 4096` (prevents downscaling `2560px` width)
- `textureCompression = Uncompressed`

### Dynamic Card Composition (`CardFaceGenerator`)
- **Card Front Background**: Blits `CardSpriteAtlas.CardFrontBase` (`512 × 768`) as the base background of every card face (falls back to `CardPaperColor` if unassigned).
- **Corner indices**: Top-left rank + small suit; bottom-right rank + small suit rotated `180°`.
- **Aces (`A`)**: Stamps a single large suit symbol centered on `CardFrontBase` (no separate Ace artwork).
- **Number cards (`2`–`10`)**: Dynamically blits exact `N` suit pips using `PipLayouts` (bottom-half pips rotated `180°`).
- **Face cards (`J`, `Q`, `K`)**: Blits `Art_Jack`/`Art_Queen`/`Art_King` + stamps suit symbols in the inner corners.
- **Card Back**: Blits `CardSpriteAtlas.CardBack` directly from the spritesheet (procedural fallback only if unassigned).
- Textures are cached per `CardData` and assigned via `MaterialPropertyBlock` (`_BaseMap`) on URP Lit quads.

### 3D Card Orientation Convention (`CardEntity`)
- Local `+Y` = **card front normal**; Local `-Y` = **card back normal**; Local `+Z` = **top of card**.
- Lying flat **Face Up** (upright for Player): `Quaternion.Euler(0, yaw, 0)`
- Lying flat **Face Down**: `Quaternion.Euler(0, yaw, 180)`
- Levitating **Face Up toward Player**: `Quaternion.Euler(-48, 0, 0)` (Player hand) / `Quaternion.Euler(-56, 0, 0)` (Dealer hand during Queen peek)
- Tilted **Face Up toward Dealer** (Player sees Back): `Quaternion.Euler(58, 0, 0)`

---

## 4. Implemented Dutch Rules & State Machine

### Core Rules
- **Card Values**: Red King (`K♥`, `K♦`) = `0`, Ace = `1`, `2–10` = face value, Jack = `11`, Queen = `12`, Black King (`K♠`, `K♣`) = `13`.
- **Match Format**: **3 lives (`MaxLives = 3`)** per player (`♥♥♥`). Loser of each round loses 1 life; reaching `0` ends the match.
- **Alternating Starts**: Odd rounds (`1, 3, 5...`) start with the **Player**; even rounds (`2, 4, 6...`) start with the **Dealer**.
- **Initial Deal & Peek**: Both receive 4 face-down cards. Player peeks at **2 cards** (levitating above their own slots); Dealer simultaneously lifts its **2 memorized cards** tilted away from the Player so the Player can see *which* slots Dealer knows.
- **Round Open**: Top card of Draw Pile flips face-up onto Discard Pile.
- **Player Turn Flow**:
  1. `PlayerTurnChoose`: Draw from Draw Pile (`LPM`), take top face-up Discard (`LPM`), attempt matching discard (`PPM` on own card), or call **"DUTCH!"** (`[D]` or click `DutchBell`).
  2. `PlayerHoldingDrawnCard` / `PlayerHoldingDiscardCard`: Held card levitates above the Deck/Discard spot. Swap into any hand slot (`LPM`), or discard directly if drawn from Deck (`LPM` on Discard / `[Space]` / button).
  3. **Special Privileges** (triggered whenever **Jack** or **Queen** is discarded onto Discard Pile — Ace has **no** special privilege):
     - **Jack (`J`)**: Blind swap 1 own card with 1 Dealer card (`PlayerAbilityJackSelectOwn` → `PlayerAbilityJackSelectDealer`).
     - **Queen (`Q`)**: Peek 1 card of either player (`PlayerAbilityQueenSelectAny` → `PlayerAbilityQueenViewing`). Card levitates directly above its own slot.
  4. `PlayerTurnEnd`: Explicit end-of-turn window! Player may throw matching card(s) via `PPM` onto the newly discarded card without Dealer racing them. Turn passes to Dealer only when Player clicks **`ZAKOŃCZ TURĘ`** (`[Space]` / `[Enter]`).
- **Matching Discard & 7-Card Limit (`MaxHandSize = 7`)**:
  - Allowed **only** during Player's turn (`PlayerTurnChoose` and `PlayerTurnEnd`) via **`PPM`**.
  - Wrong match = card flips face-up publicly (Dealer AI remembers it!), returns face-down, and Player draws 1 penalty card from Deck (up to 7 cards).
  - If a wrong match gives the Player their **7th card** (or happens while already at 7), `_matchThrowLockedThisTurn = true` blocks further match throws for the rest of that turn.
- **Calling "DUTCH!" & Failed Dutch Penalty (`+10 pkt`)**:
  - Skips caller's turn and gives the opponent **1 final turn**, then flips all cards face-up.
  - Caller **must** finish with a **strictly lower** sum than the opponent. On a tie or higher sum, the caller suffers **Failed Dutch**: loses the round, loses 1 life, and takes **`+10 pkt` penalty**.
- **Dealer AI & Brazen Cheats**:
  - Permanently locked to `DealerDifficulty.Shark` (tracks public Player pickups/penalties, chains matching discards before & after its own turn, sheds pairs, values J/Q swaps, steals low cards with Jack).
  - **Desperate Cheating (`_dealerLives == 1 && _playerLives > 1`)**: Once per round (`_dealerCheatedThisRound`), **never during Dutch** (`!_dutchCalled`), Dealer performs one open, brazen cheat accompanied by crimson lamp flickering, camera shake, and `PlayDealerCheat()`:
    1. *Brazen Swap*: steals Player's actual lowest card (`≤ 4`) and dumps Dealer's worst card on Player without a Jack.
    2. *Sleeve Dig*: shoves Dealer's worst card (`≥ 6`) to the bottom of the Deck and pulls the lowest card in the Deck.
    3. *Illegal Dump + Hand Scramble*: illegally tosses Dealer's worst card onto Discard and swaps 2 of Player's cards to break their memory.

---

## 5. Scene Layout (`Assets/_Scenes/DutchGame.unity`)

| Object | Position / Notes |
|---|---|
| `Main Camera` | `(0, 1.42, -0.92)`, Euler `(41, 0, 0)`, FOV `54`, Near Clip `0.05`. Has `FirstPersonTableCamera`. |
| `CardTable` | Felt top at `Y = 0.78`, size `1.56 × 1.06`. Opposite side (`+Z`) intentionally left empty for a future 3D Dealer character. |
| Draw / Discard Zones | Deck `(-0.14, 0.782, 0.01)`, Discard `(+0.14, 0.782, 0.01)`. Card stack step `0.00078m`. |
| Player / Dealer Hands | Single row (`maxPerRow = 7`) at `Z = -0.34` (Player) and `Z = +0.34` (Dealer). |
| `DutchBell` | `(-0.66, 0.78, -0.18)` — clickable brass bell on left side of felt. |
| `RulesSheet` | `(+0.62, 0.7815, -0.14)`, Yaw `-9°` — physical aged-paper leaflet using `Assets/Images/RulesSheetTexture.png` & `Assets/Materials/Mat_RulesSheet.mat`. |
| `OverheadLamp` / `TableSpotLight` | Warm tungsten cone (`intensity = 3.2`) overhead + soft front `PlayerCardFillLight` (`intensity = 0.65`) so lifted cards facing the camera stay legible. |

---

## 6. Key Invariants & Gotchas for Future Agents

1. **Diegetic Controls Policy**: Do **not** re-add HUD buttons for "Rzuć Pasującą", "Ogłoś Dutch", difficulty selection, or a HUD Rules overlay. Those were intentionally moved to physical props & direct controls (`PPM`, `[D]` / `DutchBell`, `RulesSheet` / `[H]`).
2. **No Ability-Phase Deadlocks**: `CheckDealerOpportunisticMatch` waits while `IsPlayerInAbilityPhase()` is true. Always exit `PlayerAbility*` phases cleanly inside `FinishPlayerAbility()` (transitioning to `PlayerTurnEnd` or restoring `_phaseBeforeMatchAbility`).
3. **Flat Hand Sliding**: `RepositionHand()` checks `alreadyInHandPlane` and sets `arc = 0f` for cards already resting in the hand so shifting cards slide smoothly along the felt without hopping. Preserve this check when modifying hand animations.
4. **Updating Card Graphics**: To reskin suits, numbers, face art, or the card back, edit `Assets/Images/CardsSpritesheet.png` within the exact grid rects in Section 3 (or re-slice in Unity Sprite Editor and verify `Assets/Images/CardSpriteAtlas.asset` references). Keep `Read/Write Enabled` and `Max Size >= 4096` on the texture importer.
5. **Adding a 3D Dealer Character**: Place the Dealer rig behind the north rail (`Z ≈ +0.85` to `+1.05`, facing `-Z`). Hook animation triggers into `DutchGameManager` methods: `DealRoundRoutine` (initial peek), `DealerTurnRoutine` (draw/swap/discard), `ResolveDealerSpecialAbilityRoutine` (Jack/Queen), `HandleDealerCallDutch` (bell reach), and `ExecuteDealerBrazenCheatRoutine` (cheat tell/animation).
