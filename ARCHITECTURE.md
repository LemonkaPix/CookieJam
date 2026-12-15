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
| **Startup Scenes** | `Assets/_Scenes/StartMenu.unity` → `IntroCutscene.unity` → `DutchGame.unity` | Current global build list excludes StartMenu; IntroCutscene and DutchGame have enabled indices `0`, `1`. Linux/Windows profiles inherit it. Open StartMenu to run the full flow in the Editor. |

---

## 2. Directory & Script Map

All gameplay scripts live in `Assets/_Scripts/Dutch/` under `namespace DutchGame`:

| File | Role |
|---|---|
| `StartMenuController.cs` | Separate startup scene: builds the DUTCH title and START button, uses New Input System UI, opens IntroCutscene once. |
| `IntroCutsceneController.cs` | Preloads DutchGame asynchronously while playing the intro VideoClip; releases scene activation at the end of playback, keeping the final video frame visible until the transition. No loading text or progress UI. |
| `StartupScreenUI.cs` | Small shared runtime uGUI builder for menu/video screens and the pause menu's text/rects, using the existing gold/dark palette. |
| `DutchPauseMenu.cs` | Runtime ESC pause overlay, simulation/audio/input gating, resume, game-scene restart, application exit and music/master sliders. Created by DutchGameManager.Start. |
| `GameAudioSettings.cs` | Loads/saves music/master volume through PlayerPrefs; master uses AudioListener.volume globally, music controls DutchAudio's separate music source. |
| `CardEnums.cs` | Core enums (`CardSuit`, `CardRank`, `DealerDifficulty`, `CardOwner`, `GamePhase`) and `CardData` struct (`GetDutchValue()`, `HasSpecialAbility`, Polish formatting). |
| `CardSpriteAtlas.cs` | `ScriptableObject` (`Assets/Images/CardSpriteAtlas.asset`) holding references to all 22 sliced sprites from the single `CardsSpritesheet.png`. |
| `CardFaceGenerator.cs` | Runtime CPU texture compositor. Dynamically builds and caches mipmapped `512×768` front textures for all 52 cards (including dynamic pip layouts for `2–10`) and extracts the `CardBack` texture from `CardSpriteAtlas`. |
| `CardEntity.cs` | 3D physical card `MonoBehaviour`: slim box body, front/back quads, highlight rim, `BoxCollider`, smooth cubic-eased arc/flat interpolation, hover lift, and levitation bobbing (`SetLevitating`). |
| `DutchGameManager.cs` | Central state machine, cinematic wake-up and story before tutorial/gameplay, input raycasting, dealing, turn orchestration, matching/penalties, Jack/Queen privileges, Dutch showdown & 3-lives match loop, and desperate Dealer brazen cheats. |
| `DealerDialogueData.cs` | Dialogue triggers, placeholder context (including Dealer intoxication stage), and JSON entry schema. New enum members are appended to preserve serialized values. |
| `DealerDialogueSystem.cs` | Loads dialogue, selects the Dealer's sober/first-dose/second-dose lines, handles priority/cooldown queues, typewriter text, voice ticks and top-center uGUI subtitles. |
| `DialogueRichText.cs` | Parses dialogue markup and applies per-character text shake. |
| `DealerDarknessLighting.cs` | Runtime room blackout for hidden Dealer: snapshots lights, ambient/reflections, fog and emissive effects; restores them with emergence or immediate reveal. |
| `DealerVisualController.cs` | Existing sprite-based female boss, darkness/emergence, dialogue poses, dose-dependent idle poses, penalty and collapse animations. |
| `TablePowderLines.cs` | Pouring baggies, three powder lines per side, selection and consumption of round-loss penalties. |
| `PlayerIntoxicationFX.cs` | Wake-up eyelids, dose-dependent screen effects and pass-out visuals, coordinated with the first-person camera. |
| `DealerAI.cs` | Fair memory-based AI (locked to `DealerDifficulty.Shark`). Tracks Dealer's own memorized cards plus publicly visible Player cards (taken face-up from Discard or revealed on failed match penalty). |
| `DutchHUD.cs` | Minimalist uGUI HUD: Top-Left Scoreboard (round, starter, 3 lives `♥♥♥`, points, cards), Top-Center phase prompt & toast banner, hover tooltip, contextual bottom action bar (`Zakryj`, `Odrzuć`, `Zakończ turę`, `Pomiń`), and Round/Match Over modal. |
| `DutchAudio.cs` | Scene-assigned recordings, ambience and dose layers, audio reset/fades, plus procedural fallback and remaining synthesized cues. No victory/defeat stingers. |
| `FirstPersonTableCamera.cs` | Seated First-Person *Buckshot Roulette*-style camera with subtle cursor parallax, idle breathing, and impact shake (`TriggerShake`). Cursor stays unlocked for direct raycast clicking. |
| `DutchBell.cs` | Clickable 3D physical brass desk bell on the table for calling **"DUTCH!"**, with plunger press animation and hover glow. |
| `RulesSheet.cs` | Clickable 3D physical aged-paper rules sheet on the table. Smoothly flies in front of the camera when picked up (LPM or `[H]`) and returns to the table on any click / `[H]` / `[Space]`. ESC opens pause while preserving the reading state. |

---

## 2a. Game Audio & Offline Catalogue

- **Runtime:** `DutchAudio` uses serialized AudioClip references in `Assets/_Scenes/DutchGame.unity`, pointing directly to `Assets/Sounds` (no runtime AssetDatabase, path loading or duplicate Resources copies). Missing assignments retain procedural fallbacks for the old core cues; penalty, ability/match success, cheat, Dealer voice ticks and emergence remain synthesized. Victory/defeat jingles are removed.
- **Music:** `_musicClip` in DutchGame references `Assets/Sounds/the_tick_beneath_the.mp3`, copied without edits from the supplied `The Tick Beneath the.mp3`. It imports as Streaming with audio data preload enabled. DutchAudio creates a separate looping 2D source that plays throughout the gameplay scene (opening, tutorial, rounds, match-over, rematches and pause), independently of the hangar/body fade/reset logic. Default music gain is 0.35; GameAudioSettings changes it live. The source ignores listener pause for volume preview, but respects listener volume and stops on component disable/scene unload. Catalogue PREPARED/LOOP_PREVIEWS/RUNTIME_GAINS include the music; the catalogue generator was updated but not run in this task.
- **Event mapping:** card slide → `card_slide_01`; placement → random `card_place_01`–`03`; draws/pickups → `card_pickup_01`; reveal/conceal/Queen/round reveal → `card_flip_01`; post-round collection → `card_shuffle_01`. `CollectRoundCardsRoutine` animates all cards back to deck positions with staggered arc flights spanning the clip duration (2.77 s), after normal/tutorial/match resolution and before input unlock. Scored hand data is preserved until the next round. Initial/subsequent dealing and mid-turn deck recycling do not play shuffle. Rules pickup → `rules_pickup_01`; return/toss landing → `rules_place_01` (0.62 s delay for the toss). Bell → `dutch_bell_01`; both dose penalties → `drug_snort_01`; bag presentation/discard → `plastic_rustle_01`; pouring → `powder_pour_01`.
- **Timing/mix:** main wake-up → `wake_up_bag_01` for 3.1 s; rematch wake-up fades the same recording at 2 s without pitch changes. Player snort keeps original pitch/gain and its 1.25 s duration before rush. Powder sweep follows the shortened 0.80 s recording, with a 0.14 gain per concurrent baggie. Both final collapses use the exact same `table_hit_01` and 0.4 gain. Shared SFX source has fixed pitch 1; card placement variation selects actual recordings rather than retuning overlapping audio.
- **Atmosphere/body:** `hangar_ambience_01` plays as a stereo loop, fading from silence to 0.45 (0.30 after a Player dose). The rush starts 0.83 s into Player snort; `DutchAudio.SubstanceRushLeadIn` (0.42 s) aligns the generated bass impact, visual rush and dose-dependent tinnitus/heartbeat onset at 1.25 s. Heavy breath follows after 0.35 s. Body recordings are one-shots, not loops. Tinnitus gains are 0.07/0.09/0.11 for doses 1–3 (quarter of the previous amplitude, about −12 dB), mirrored by the first-dose catalogue preview. Match end fades body/ambience; intro, tutorial start, fresh-match transition and rematch reset pending audio coroutines and stale SFX/body layers. Component disable stops all its audio sources. Dealer doses do not add Player intoxication audio.
- **Dealer emergence:** procedural `DealerEmerge` remains 5 s with 1 s attack and 4 s smooth fade, unchanged pitch; visual emergence remains 2.3 s.
- **Collection timing contract:** `CardEntity.AnimationDurationScale` is public so `CollectRoundCardsRoutine` can compensate for the usual movement multiplier and synchronize the actual flight length with shuffle audio. The routine uses elapsed time to launch staggered cards, locks input until collection ends, and settles exact deck positions before showing the continuation hint.
- **Material provenance:** `Assets/Sounds/card_sources.json`, `bell_sources.json`, `wake_sources.json`, `prop_sources.json` and `ambience_sources.json` record original sources, extraction times and processing. The unfiltered snort is source 1.5–2.75 s with 50/150 ms fades. Hangar is a 30 s stereo loop from source 10–42 s, with 2 s tail/head equal-power crossfade. Other files are mono PCM16/44.1 kHz. Sound levels and fades differ per metadata; snort retains its original gain.
- **Generated rush:** `python3 tools/generate_substance_rush.py` (stdlib) writes `substance_rush_01.wav` and `substance_rush_sources.json`: 2.8 s seeded noise/bass/modulated-tail cue, impact at 0.42 s, peak −6 dBFS. The scene uses this file directly.
- **Catalogue:** `python3 tools/sound_catalog.py` writes self-contained `outputs/sound-catalog/index.html`; `--no-open` and `--output` control delivery. `PREPARED` maps recordings to rows, `RUNTIME_GAINS` mirrors playback gains (first dose for body layers), `LOOP_PREVIEWS` loops hangar. “W grze” previews embed assigned WAVs; old procedural samples are labeled as comparisons. Checkboxes track material readiness in browser localStorage and do not control Unity playback. Existing dialogue/demo MP3s remain outside gameplay audio replacement.
- **Maintenance/limits:** update scene references, catalogue mapping/gains and this map together when changing audio. See `tools/README.md`. No automated checks or Unity listening pass were run for integration; auditory balance and scene playback still require manual verification.

## 2b. Narrative & Dialogue Entry Points

- **Content:** `Assets/Resources/Dialogue/dealer_dialogue.json`. Source precedence in `DealerDialogueSystem.LoadRawJsonText`: Inspector TextAsset override, then optional `Assets/StreamingAssets/dealer_dialogue.json`, then Resources. The default scene creates the dialogue component at runtime when none is assigned.
- **Opening:** `DutchGameManager.OpeningSequenceRoutine` wakes the Player at the table, explains the abduction through `IntroBeforeEmerge`, reveals the boss and plays `IntroHangar` → `IntroPoisonedSupply` → `IntroSuspect` → `IntroCardWager` → `IntroStakes`. These beats finish typing, holding and fading individually before the next beat starts. The top-right “POMIŃ FABUŁĘ” button is available throughout the opening and jumps directly to a fresh real-match deal, skipping tutorial, exposition and pouring presentation. It cancels manager/audio/dialogue/eyelid routines, restores the camera via `FinishWakeUpImmediate`, reveals the Dealer, restores lighting and initializes all powder lines. The button hides before tutorial/gameplay; tutorial retains its separate skip button.
- **Hidden Dealer atmosphere:** `SetHiddenInDarknessImmediate` snapshots room lighting through `DealerDarknessLighting`, disables scene lights except a dedicated short-range cool spotlight on the player’s table edge (`IntroPlayerTableLight`, intensity 0.6, range 1.1 m), zeros ambient/probe reflections, suppresses emissive lamps/shafts/dust renderers and adds dense black exponential fog. Enlarged red eye sprites use `Assets/Shaders/DealerEyes.shader` (unlit, additive, unfogged), with per-eye HDR color/opacity through a MaterialPropertyBlock. `Assets/Art/Atmosphere/DealerEyes.mat` is assigned directly on the Dealer in the scene so the shader is retained in player builds. Eye/veil/body fades normalize their threshold ranges with InverseLerp before Mathf.SmoothStep. `DealerVisualController.Update` restores the snapshot using the same 2.3 s emergence blend; `SetFullyVisibleImmediate` (including skip-story/tutorial/rematch) and component disable restore immediately. The manager no longer runs a competing single-lamp fade. The player-edge spotlight fades out during emergence and is disabled on immediate restore; the updated hidden state was visually checked in Play Mode (`outputs/visual/dealer-hidden-player-light.png`), and immediate reveal disabled this light and restored fog density 0.025; its fixed position and short range leave the Dealer’s side dark. Earlier Play Mode visual checks covered the full-black held hidden state (zero active lights before adding the player-edge light, black fog density 0.9), completed emergence and skip-story restoration (nine active lights and original fog density 0.025). Captures: `outputs/visual/dealer-hidden-screen.png` and `dealer-revealed-screen.png`; no player build or automated test suite was run.
- **Premise:** The Player distributes the boss's drugs. Her people abducted him from the street and took him to an old hangar. Someone has been adding poison to the supply; she suspects him but has not established his guilt. She chooses a card game for her amusement/control instead of an immediate forced sample. Each round loser takes a line from the suspect batch, including the boss herself; the third loss ends the match through collapse/pass-out.
- **Personality:** `lines` is cold, curt and condescending while sober. Optional `warmedLines` adds restrained familiarity after her first dose; `intoxicatedLines` adds suggestive, patronizing affection and barbs after her second dose. She remains controlling and suspicious. `DealerDialogueEntry.GetLines` falls back to the previous available stage for entries without variants. Tutorial instructions remain sober and retain their control hints.
- **Stage flow:** `DutchGameManager.TriggerDialogue` supplies `DialogueContext.DealerIntoxicationStage` from Dealer lives lost, independently of Player lives/round number. `DealerTakesDrugPenalty` subtracts the pending dose because that line is spoken before consumption. Result dialogue uses the new stage after consumption; fresh matches reset through the existing life reset. `DealerDialogueSystem.Trigger` selects the stage's lines before random selection and placeholder formatting.
- **Sequential subtitle pages:** A newline (`\n` in a JSON string, or a literal backslash followed by `n`) separates pages inside the same selected dialogue string, e.g. `"Pierwsza kwestia.\nDruga kwestia."`. `DialogueRichTextParser.ParsePages` normalizes line endings, parses styles before splitting (so bold/color/shake tags can span pages) and omits blank pages. `DealerDialogueSystem.TypewriterRoutine` replaces the displayed text after each page's reading pause, preserving one queue item, trigger, tone, priority and start/finish event lifecycle. Queued dialogues wait until the last page; tutorial persistence and extra hold time apply to the last page only. `IsTypingOrQueued` includes intermediate page pauses, and `WaitForDialogueTypingToFinish` has no fixed ten-second cutoff. `HideImmediately` cancels the entire dialogue including all remaining pages. This applies to every personality variant and `SpeakCustom`; separate `lines` array elements remain random alternatives.
- **Manual dialogue advance:** Press **F**. While typing, this reveals the entire current page with its rich-text/shake styles; a subsequent press bypasses its reading hold and advances one page (or finishes the last page). This also releases a persistent tutorial page without advancing tutorial gameplay. The non-interactive hint **F, aby pominąć** appears for five seconds at the first skippable page and disappears sooner if F is used. It is shown only once per `DealerDialogueSystem` lifetime, including across pages, rounds and rematches; no PlayerPrefs state is stored. The dialogue canvas has no advance button or GraphicRaycaster. Every entry is skippable by default; optional JSON `"blockSkipping": true` disables skipping for that entry and all its personality variants. `SpeakCustom` has the same optional `blockSkipping` argument. Advance requests reset per page/dialogue and on `HideImmediately`; fades ignore them. Animations and gameplay steps retain their existing timing.
- **Endings:** `TriggerRoundOrMatchOverDialogue` keeps the Dealer silent after her final collapse. The Player's pass-out ending uses `MatchOverDealerWin`; the optional Player-win text entries do not override the existing silence behavior.
- **Gameplay start:** `Start` → `OpeningSequenceRoutine` → `StartTutorialRound` or `PourBaggiesAndBeginRealMatchRoutine` → `StartNextRound`. Every normal launch starts the tutorial after the story, regardless of `Dutch_TutorialCompleted_v1`; the flag remains saved/resettable but no longer selects the startup route. A rematch uses `RematchSequenceRoutine`, without repeating the original abduction exposition.
- **Discard-pile tutorial guidance:** `TutorialMatchSuccess` explains choosing the top face-up discard instead of drawing blind and the mandatory swap (no immediate re-discard). Its last page still requests the scripted deck exercise; no new mandatory tutorial step is inserted. Taking a discard during tutorial triggers `TutorialTakeFromDiscard` (appended enum value) and a matching HUD hint. Content: `dealer_dialogue.json`; hook: `PlayerTakeFromDiscardRoutine`.
- **Saved tutorial reset:** hold **Delete for 3 seconds** in any game phase, including the in-game opening, while unpaused. `DutchGameManager.Update` checks pause first, then calls `HandleProgressResetHold` before normal input guards; New Input System + unscaled time count only a continuous focused hold. Release, pause, lost focus or component disable clears the timer. The shortcut deletes only `Dutch_TutorialCompleted_v1`, saves PlayerPrefs, and reloads the active build scene (DutchGame), restarting the opening flow (tutorial now appears on every normal launch). It does not return through the menu or MP4 scene. A static release latch survives the reload and prevents another reset until Delete is released. Other PlayerPrefs keys are preserved.

---

## 2c. Menu, MP4 Cutscene & Background Loading

- **Launch:** `StartMenu.unity` contains `StartMenuController`, which builds the UI at runtime (as DutchHUD does). START supports mouse and keyboard/controller UI navigation through `InputSystemUIInputModule`; repeated presses are ignored after the transition starts. It loads the separate `IntroCutscene.unity` scene in Single mode.
- **Preload/activation:** `IntroCutsceneController.Start` immediately calls `LoadSceneAsync` for `Assets/_Scenes/DutchGame.unity` and sets `allowSceneActivation = false`. Preparation and playback run while the game scene loads. At the end of playback (or if the video is absent/unplayable), the coroutine immediately releases activation; Unity completes the transition once the async load is ready. If loading ends first, it waits for the video. If the video ends first, the last frame stays visible until activation; the player is paused rather than stopped so its texture is retained. There is no loading text, percentage or intermediate loading screen, including during preparation or failure fallback. Gameplay components and ambience begin at activation.
- **Film asset:** `Assets/Videos/IntroCutscene.mp4` is the supplied `0001-0720.mp4`, copied without edits. This replaces the earlier film while retaining both video assets' `.meta` GUIDs, so the existing scene reference and the separate voiceover cue at 18 seconds remain connected. The scene's **Intro Video** field references `Assets/Videos/IntroCutscene.webm`, a VP8/Vorbis conversion of the same complete film, preserving 1920×1080, 24 fps and stereo audio (about 30 seconds). The Linux Editor imported the H.264 MP4 as DefaultAsset, so the playable VideoClip uses WebM; see [Unity video compatibility](https://docs.unity.com/en-us/engine/6000.7/manual/video/sources/file-compatibility). Conversion: `ffmpeg -nostdin -n -i Assets/Videos/IntroCutscene.mp4 -map 0:v:0 -map '0:a:0?' -c:v libvpx -crf 6 -b:v 8M -deadline good -cpu-used 2 -c:a libvorbis -q:a 5 Assets/Videos/IntroCutscene.webm`. To replace it, import a supported video and assign **Intro Video** on the `IntroCutscene` root, then save the scene. The VideoClip reference retains the film in builds. A runtime VideoPlayer displays it through RawImage with aspect-preserving letterboxing and plays its first audio track through a 2D AudioSource/scene AudioListener. With the field empty the scene keeps a plain dark background and activates the game when ready, without any UI text. Video errors or a 15-second preparation timeout log a warning and continue loading rather than blocking startup.
- **Intro voiceover:** `Assets/Sounds/intro_voiceover_01.mp3` is the supplied `luvvoice.com-20261213-5z2i77.mp3`, copied without edits and assigned to `_introVoiceover` in `IntroCutscene.unity`. Its audio data is preloaded. `IntroCutsceneController.PlayIntro` starts it once on a separate 2D AudioSource when the playing VideoPlayer's `time` reaches 18 seconds; video preparation and scene loading do not count toward this offset. The film's own audio source remains independent. The voiceover belongs to the intro scene and stops when the scene unloads. No playback/listening verification was run for this cue.
- **Gameplay narrative:** the existing wake-up, Dealer story and tutorial in DutchGame still run after this external cutscene. The MP4 does not replace them.
- **Validation limits:** implementation and scene/build references were inspected in source, the complete WebM conversion finished, and Unity imported the assigned WebM as a VideoClip. No tests, lint, compilation, build, Play Mode or video playback checks were run for this flow; actual playback and the end-of-film transition still require manual verification.

---

## 2d. Pause & Volume Settings

- **Entry/UI:** DutchGameManager.Start adds DutchPauseMenu once to its own GameObject. The menu builds a separate uGUI overlay at sorting order 100 and uses the existing New Input System EventSystem (creates one only if absent). ESC opens/closes it in any gameplay phase, including the in-game opening and reading the rules. Resume, Restart Game and Exit Game are explicit buttons; exit stops Play Mode in the Editor and calls Application.Quit in a player. Restart reloads the current gameplay scene asynchronously, restarting its wake-up/story/tutorial without repeating the external video or deleting saved settings.
- **Pause contract:** the menu runs before gameplay Update, snapshots Time.timeScale, AudioListener.pause and cursor state, then freezes simulation with timeScale 0 and pauses effects/voices through AudioListener.pause. Music continues so its slider can be heard. It blocks HUD navigation/clicks with a CanvasGroup on the HUD canvas, and blocks raw mouse/keyboard input in DutchGameManager and DealerDialogueSystem, including the frame that opens/closes the overlay. Camera LateUpdate is held. Dialogue fades, typing delays, reading holds, cooldowns, advance hint and text shake use scaled time so they freeze along with gameplay. DutchAudio's ambience/body fades also use scaled time. Resume, restart, exit and disabling the pause component restore the captured global state; ESC no longer puts the rules sheet down (use H, Space or click).
- **Volume contract:** the Muzyka and Cała gra sliders span 0–100%, display percentages and apply immediately. GameAudioSettings loads `Dutch_MusicVolume_v1` (default 0.35) and `Dutch_MasterVolume_v1` (default 1) before the first scene. Master controls AudioListener.volume, including effects, dialogue, intro audio and music; the music source gain multiplies this master gain. Closing pause saves PlayerPrefs, including restart/exit. Tutorial progress reset preserves both keys.
- **Validation limits:** the music imported as AudioClip, and the scene reference, pause/input/UI paths, time sources, slider callbacks and cleanup were reviewed in source. No tests, lint, compilation, player build, catalogue generation, Play Mode, visual checks or listening pass were run for these changes. Runtime behavior, balance and layout still need manual assessment.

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
  1. `PlayerTurnChoose`: Draw from Draw Pile (`LPM`), take top face-up Discard (`LPM`), attempt matching discard (`LPM` on own card), or call **"DUTCH!"** (`[D]` or click `DutchBell`).
  2. `PlayerHoldingDrawnCard` / `PlayerHoldingDiscardCard`: Held card levitates above the Deck/Discard spot. Swap into any hand slot (`LPM`), or discard directly if drawn from Deck (`LPM` on Discard / `[Space]` / button).
  3. **Special Privileges** (triggered whenever **Jack** or **Queen** is discarded onto Discard Pile — Ace has **no** special privilege):
     - **Jack (`J`)**: Blind swap 1 own card with 1 Dealer card (`PlayerAbilityJackSelectOwn` → `PlayerAbilityJackSelectDealer`).
     - **Queen (`Q`)**: Peek 1 card of either player (`PlayerAbilityQueenSelectAny` → `PlayerAbilityQueenViewing`). Card levitates directly above its own slot.
  4. `PlayerTurnEnd`: Explicit end-of-turn window! Player may throw matching card(s) via `LPM` onto the newly discarded card without Dealer racing them. Turn passes to Dealer only when Player clicks **`ZAKOŃCZ TURĘ`** (`[Space]` / `[Enter]`).
- **Matching Discard & 7-Card Limit (`MaxHandSize = 7`)**:
  - Allowed **only** during Player's turn (`PlayerTurnChoose` and `PlayerTurnEnd`) via **`LPM`**.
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
| `FactoryRoom` | Factory interior at origin, scale 1, imported from `Assets/Models/pokoj/fabrykaroom.fbx`, exported from the untouched `fabrykaroom.blend`. Replaces the disabled procedural `Room` shell. Existing gameplay camera/table/Dealer/lights remain. |
| `Main Camera` | `(0, 1.42, -1.10)`, Euler `(18, 0, 0)`, FOV `64`, Near Clip `0.05`. Has `FirstPersonTableCamera`. |
| `CardTable` | Original procedural table (currently inactive; imported `Desk` is also in the scene). Gameplay slots retain the felt-top coordinates at `Y = 0.78`. The opposite side is occupied by the sprite-based `DealerVisual`. |
| Draw / Discard Zones | Deck `(-0.14, 0.782, 0.01)`, Discard `(+0.14, 0.782, 0.01)`. Card stack step `0.00078m`. |
| Player / Dealer Hands | Single row (`maxPerRow = 7`) at `Z = -0.34` (Player) and `Z = +0.34` (Dealer). |
| `DutchBell` | `(-0.66, 0.78, -0.18)` — clickable brass bell on left side of felt. |
| `RulesSheet` | `(+0.62, 0.7815, -0.14)`, Yaw `-9°` — physical aged-paper leaflet using `Assets/Images/RulesSheetTexture.png` & `Assets/Materials/Mat_RulesSheet.mat`. |
| `OverheadLamp` / `TableSpotLight` | Warm tungsten cone (`intensity = 2.3`) overhead + soft front `PlayerCardFillLight` (`intensity = 0.32`) so lifted cards facing the camera stay legible. |

### URP factory art direction

- `FactoryAtmosphere` is authored into `DutchGame.unity` by **Dutch → Apply Factory Look** (`Assets/Editor/FactorySceneLook.cs`). Run only with DutchGame open in Edit mode. Reapplying replaces this owned root, updates its assets and saves the scene; it also retunes the existing table lights, camera and selected surface materials. No runtime scene builder is required.
- Gameplay framing uses 64° vertical FOV, pitch 18°, camera `(0, 1.42, -1.10)`, vertical cursor range 15–22° and existing ±6.5° yaw. This keeps the Dealer's face above the table and cards readable. Wake-up shots use absolute pitch via `SetWakeUpPoseImmediate(lookPitch)`: 18° for the opening and 31° for rematch, preserving the original cinematic angles independently of the 18° seated gameplay pitch. The controller converts this target into an offset from `_baseEuler`; head-lift position/roll and eye-level height are unchanged. Dose/pass-out animations still use the existing controller. SMAA High and camera postprocessing are enabled.
- Warm tabletop/practical lighting contrasts with cool window spots and a muted rear-wall bounce. Two lights cast soft shadows (table spotlight and near window), plus the directional moonlight; other added fills are unshadowed. The rear-card spotlight keeps the backs of the Dealer's raised cards visible. Desktop shadow distance is 24 m and the per-object additional-light limit is 8; existing SSAO remains enabled.
- `Assets/Art/Atmosphere/FactoryGrade.asset` supplies ACES tonemapping, restrained bloom, contrast, cooler white balance, desaturation, vignette and fine grain. No depth of field, motion blur or chromatic aberration is added, preserving card readability. Scene uses exponential-squared blue-grey fog, density 0.025.
- `FactoryLightShaft.shader` is a URP transparent additive approximation of window light with soft edges, slow modulation and camera-depth intersection fading. Two saved meshes and a generated window-grid light cookie live in `Assets/Art/Atmosphere`; this is not volumetric light scattering. A seeded prewarmed particle system emits six small dust motes/second, capped at 160 particles.
- `HangarReflections` uses a local, box-projected 128 px cubemap captured into `HangarReflection.exr`; it is assigned as a custom baked texture so scene reload does not rely on the lightmapper's probe index. There is no per-frame cubemap rendering. Reflections represent the static room, not runtime cards or characters.
- Room normals/specular response, desk smoothness, paper tint and card-back tint are toned down. `CardEntity.RefreshHighlight` uses outline emission multiplier 1.15 instead of 1.6. Source model/texture pixels and gameplay rules are preserved.
- Iterated in the Editor and Play Mode using main-camera captures in ignored/untracked `outputs/visual`, including raised card fronts and the camera's upper/lower angles. Visual review also used a strong-model art-direction consultant. No test suite, player build or performance benchmark was run; other aspect ratios, intoxication/endings and target-hardware performance need further assessment.

### Factory room asset pipeline

- Unity could not load the supplied `.blend` as a model; the scene uses its FBX export. Regenerate geometry with `blender -b Assets/Models/pokoj/fabrykaroom.blend -P tools/export_factory_room.py`. The export retains meshes/modifiers and UV mapping scales, excludes Blender cameras/lights and the two Cycles volume boxes. Blender procedural material detail and volumetric fog are not reproduced by URP/Lit.
- `Assets/Models/pokoj/Materials` contains ten URP/Lit materials remapped in `fabrykaroom.fbx.meta`. Base color and normal maps use `textures_2k`; glass is transparent and the bulb emissive. Rubble shares the masonry textures. Existing Unity lighting remains responsible for illumination.
- `python3 tools/prepare_factory_room_textures.py` (Pillow) converts ORM into `textures_unity`: metallic red + inverted roughness alpha, and occlusion replicated to RGB for Unity's green-channel sampling. These data maps import as linear; normal maps use the normal-map importer. Original `.blend` and source texture pixels are unchanged.
- Scene and assets were saved through the Unity Editor. No Play Mode, test suite, build or automated validation was run; final appearance and performance still need manual assessment.

---

## 6. Key Invariants & Gotchas for Future Agents

1. **Diegetic Controls Policy**: Do **not** re-add HUD buttons for "Rzuć Pasującą", "Ogłoś Dutch", difficulty selection, or a HUD Rules overlay. Those were intentionally moved to physical props & direct controls (`LPM` on own card during matching phases, `[D]` / `DutchBell`, `RulesSheet` / `[H]`).
2. **No Ability-Phase Deadlocks**: `CheckDealerOpportunisticMatch` waits while `IsPlayerInAbilityPhase()` is true. Always exit `PlayerAbility*` phases cleanly inside `FinishPlayerAbility()` (transitioning to `PlayerTurnEnd` or restoring `_phaseBeforeMatchAbility`).
3. **Flat Hand Sliding**: `RepositionHand()` checks `alreadyInHandPlane` and sets `arc = 0f` for cards already resting in the hand so shifting cards slide smoothly along the felt without hopping. Preserve this check when modifying hand animations.
4. **Updating Card Graphics**: To reskin suits, numbers, face art, or the card back, edit `Assets/Images/CardsSpritesheet.png` within the exact grid rects in Section 3 (or re-slice in Unity Sprite Editor and verify `Assets/Images/CardSpriteAtlas.asset` references). Keep `Read/Write Enabled` and `Max Size >= 4096` on the texture importer.
5. **Replacing the Sprite Dealer with a 3D Character**: Preserve `DealerVisualController`'s existing darkness/emergence, dialogue, dose-stage and collapse hooks. Place a replacement rig behind the north rail (`Z ≈ +0.85` to `+1.05`, facing `-Z`). Gameplay hooks live in `DutchGameManager`: `DealRoundRoutine` (initial peek), `DealerTurnRoutine` (draw/swap/discard), `ResolveDealerSpecialAbilityRoutine` (Jack/Queen), `HandleDealerCallDutch` (bell reach), and `ExecuteDealerBrazenCheatRoutine` (cheat tell/animation).
