# Bonus level: analysis and implementation sheet

Written 2026-12-02. Status: implemented and verified in the editor on 2026-12-02 (as-built summary: docs/CONTRACT.md section 36); not yet played in a built player. Audience: the lead and the agents of the waves below.
Binding documents it builds on: docs/CONTRACT.md (sections 11, 15, 31, 34, 35), docs/skills/SKILLS_CONTRACT.md (sections 1, 4,
6, 7, 9), docs/europe/PROGRESSION.md, docs/ADS.md. Where this plan proposes a new API it says "new"; every other name is
read from the current code.

Designer request (translated): "At the end of each level, the goal is to arrive on a bonus level. Every 2 victories (it will
be configurable in the future) we land on a bonus level: a small field full of bonuses. The goal is to pick up as many coins
and bonuses as possible: speed, invincibility, etc., which accumulate for the NEXT round (4 invincibility bonuses of 5 s =
the next round starts with 20 s of invincibility; 4 speed bonuses of 10 s = 40 s of boosted speed). We can also find
CREDITS in these bonus levels, with sprites that look like the credits of the skill tree, but better modelled, in 3D."

Prerequisite (wave 0 dependency): the Bomb field bonus (SKILLS_CONTRACT section 9) is integrated and verified BEFORE any
bonus level work starts. After it there are three field bonus types (`BonusType.Boost`, `Shield`, `Bomb`;
`BonusTypes.Count = 3`).

---

## 1. Summary and player journey

The bonus level is a 30 second collection run on a small square field where the human is alone. It is earned by every
second conquest. What is picked up becomes (a) skill credits, paid at once, and (b) a STOCK of Boost and Shield seconds that
the next country round starts with, both timers running from the first instant of that round.

Journey (defaults of section 2):

| # | Step | What the player sees | Where it lives |
|---|---|---|---|
| 1 | Victory | The round ends with rank 1 (`EuropeProgress.IsCountedWin`); it is the 2nd, 4th, 6th ... conquest | `GameDirector.ShowResults` -> `EuropeProgress.OnRoundResults` (returns true on a first win) |
| 2 | Results | Unchanged results screen; "SUIVANT" / "NEXT" | `ResultsScreen.OnNextCountry` (through `AdDirector.aLeaveResults`, so an interstitial may play here as today) |
| 3 | Skill tree | Opens as today after a counted victory in tree mode (`ResultsScreen.TreeDueAfter`, `UiRoot.OpenSkillTree`) | unchanged |
| 4 | Bonus level intro | When the tree closes (or directly when the tree is not due): the bonus field appears, the round waits at the ready gate, an intro card reads "NIVEAU BONUS" / "BONUS LEVEL" with "Ramasse un maximum de crédits et de bonus en 30 s ! Ils seront actifs au début de ta prochaine manche." / "Grab as many credits and bonuses as you can in 30 s! They will be active at the start of your next round." | new `GameDirector.StartBonusLevel`, new `BonusLevelHud` |
| 5 | The bonus level | First steering input (or 3 s) starts the 30 s timer; the pawn runs on its own domain (it never trails, nothing can kill it); spinning 3D credit coins and the Boost / Shield pickups fly to their HUD counter when touched | new Core collectibles, new `CollectibleView`, `CoinView` |
| 6 | Summary | At time up (or when everything is collected): "Niveau bonus terminé !" / "Bonus level complete!", "+3 crédits", "Vitesse : 40 s", "Bouclier : 20 s", "Actifs au début de ta prochaine manche"; buttons "SUIVANT" (country screen) and "ARBRE" (skill tree, only when credits were won) | new `BonusSummaryScreen` |
| 7 | Country screen | A line "Bonus de départ : vitesse 40 s · bouclier 20 s" / "Starting bonus: speed 40 s · shield 20 s" under the difficulty line; a "NIVEAU BONUS !" button when a bonus level is still pending (app closed or level skipped) | `EuropeScreen` |
| 8 | Next round | At the ready gate a badge under the timer shows the stock; at the first instant of the round (sim t = 0, i.e. first input or auto start) the boost and the shield start together, with the usual toasts "Boost ! 40 s" and the shield toast, the SpeedUp and ShieldShimmer sounds and the chips counting down | Core start effects (new `SimSetup.StartBoostSeconds` / `StartShieldSeconds`), `Hud` chips |

---

## 2. Functional specification

Legend: **[R]** from the request, **[P]** proposed default (to confirm).

### 2.1 Trigger

| Rule | Value | Tag |
|---|---|---|
| Frequency | One bonus level every 2 victories | [R] |
| Which victories count | FIRST wins only (conquests: `EuropeProgress.Current.WonCount` increments). Replays of a won country do not count (they give no credit either, `SkillProgress.CreditsEarned`), which bounds the feature to 23 bonus levels over the 46 countries and removes the farming loop "replay an easy country". | [P] |
| Where the counter lives | Derived, nothing to increment: `earned = WonCount / WinsPerBonusLevel` (integer division); saved: `played` (bonus levels completed). `pending = max(0, earned - played)`. Same philosophy as `SkillProgress.CreditsEarned` (derived from the campaign), so `-europe-wins` and a campaign reset need no extra bookkeeping. | [P] |
| Defeat | Changes nothing (no reset of the progress toward the next level, wins need not be consecutive). | [P] |
| Square arena, probe, DevShot, tests | Never trigger (no country, `CountsForStats` false). | [P] |
| Tree mode off (page mode) | Triggers the same way; credits accrue (spendable when the tree is on again), the stock applies. | [P] |
| Configurable constant | `BonusLevelRules.WinsPerBonusLevel = 2` (new, Core). Read only through `BonusLevelProgress.WinsPerLevel` (new) so a future option or remote config plugs in at one place. A lower N later creates pending levels at once; a higher N clamps `played` (no level until `earned > played`). | [R] value, [P] place |

### 2.2 The field

| Rule | Value | Tag |
|---|---|---|
| Shape and size | Rounded square, `ArenaHalfSize` 16 u (32 x 32 u, grid 256 x 256 cells), corner radius 5 u. With the 18 u camera width this is about 1.8 screens wide and one screen tall in portrait: small, readable, every corner reachable in the time. Ignores the "country size" option. | "small field" [R], numbers [P] |
| Duration / end | 30 s countdown (`RoundDuration` 30, TimeUp ends it). Ends early, after a 0.6 s beat, when the last item is collected. | [P] |
| Opponents, hazards | None in v1: the human is alone, nothing can eliminate it. | [P] |
| Domain and trail | The pawn simply runs: the whole arena is the human's domain from the start (`SimSetup.Domain` fills every non-Void cell with the human's id), so the head is always Home, never exits, never trails, never self-crosses, never captures. Conquest goal off (`ConquestShare = 0`, else the full domain would win at once). | "pick up as many as possible" [R], mechanism [P] |
| Skills that still apply | Movement skills of the human: Conduction (always on its domain, so x1.15 to x1.5) and the border ride (along the rim). The field bonuses of the tree are stripped from the bonus level config (no Boost / Shield / Bomb spawns, no effect is applied during the level). | [P] |
| Biome, ground picture | The current biome and the usual ground picture rule (`GroundPictures`); nothing new. | [P] |

### 2.3 What lies on the field

| Rule | Value | Tag |
|---|---|---|
| Kinds | Credit coins, Boost pickups, Shield pickups. No Bomb in v1 (see open question Q6). | coins, speed, invincibility, credits [R]; no bomb [P] |
| Counts per level | 3 credit coins, 6 Boost, 6 Shield (15 items). | [P] |
| Layout | Deterministic from a per-level seed (`BonusLevelProgress.LevelSeed(levelIndex)`, so a retry shows the same field): items inside the arena inset by `ArenaMargin + CollectibleRadius`, at least 2.5 u apart, at least 3 u from the start point (arena centre), Boost and Shield laid in short lines of 3 (routes to follow), the 3 credit coins on the 3 accepted candidates farthest from the start (corners and rim: worth a detour, rewarded by the border ride skill). | [P] |
| Respawn | None: what is collected is gone. | [P] |
| Lifetime / blinking | None (they stay the whole level; the field bonuses' 25 s lifetime and blink do not apply). | [P] |

### 2.4 Collecting

A head picks an item up when its tick segment passes within `HeadRadius + CollectibleRadius` (0.45 + 0.6 = 1.05 u, the
same reach as a field bonus, `SimConfig.BonusPickupRadius`) of the item's centre; the pickup instant is the analytic contact
instant inside the tick (same instant at every tick rate on a straight path). Every kind is collectable whatever the human
owns in the tree. **[P]**

### 2.5 The stock

| Rule | Value | Tag |
|---|---|---|
| Accumulation | Seconds add up per type: N pickups x seconds per pickup. | [R] |
| Seconds per pickup | Fixed values, independent of the tree: Boost 10 s, Shield 5 s (the designer's example numbers). The tree durations (`PlayerSkills.BoostDuration` 3/5/8 s, `ShieldDuration` 3/5/7 s) are NOT used, so a player without the skill gets the same reward and the HUD numbers are simple. | numbers [R], independence [P] |
| Owner without the skill | The stock still applies at the next round start (a start effect does not need `HasBoost` / `HasShield`). | [P] |
| Caps | Boost 60 s, Shield 30 s (= everything of one level). A stock left unspent (only possible through test hooks: two pending levels in a row) adds up and is clamped to the caps. | [P] |
| Bomb, other bonuses | No stock form in v1 (Q6). | [P] |
| Effect semantics | Boost = the field Boost (`SimConfig.BoostSpeedFactor` 1.3). "Invincibility" = the field Shield semantics (contract 35, `PlayerState.ShieldEnd`): enemy heads cannot cut the trail and a shielded player survives a bomb (SKILLS_CONTRACT 9.2), but crossing its own exposed trail without the skill and losing all its domain still eliminate. | Boost [R]; shield semantics [P], see Q11 |

### 2.6 Spending the stock in the next round

| Rule | Value | Tag |
|---|---|---|
| Which round | The next country round started by the player (`GameDirector.StartRound` with a country, `CountsForStats` true): first round after the summary, REJOUER included. Never the square arena, never a bonus level. | "NEXT round" [R], details [P] |
| When it starts | At sim time 0, i.e. when the ready gate opens (`GameSession.Begin`: first steering input or auto start). While the round waits at the gate the HUD shows the stock as a badge. | [P] |
| Together or one after the other | Together: both start at t = 0 (the example "start the round with 20 s of invincibility" and "40 s of boosted speed"). | [R] reading, [P] |
| Field bonuses during the round | A picked field Boost / Shield keeps its rule "the end never moves earlier, no stacking" (`EventResolver.StepBonusPickups`): it extends the effect only when its own end is later than the stock's. | [P] |
| When it is consumed | Saved as spent at the first `Begin` of that round, whatever happens next (an elimination at 3 s loses the rest). Leaving that round before the gate opened (pause, MENU, RECOMMENCER) keeps it. | [P] |
| App closed in between | The stock is saved when the bonus level ends; it survives a restart and waits for the next country round. | [P] |
| Bots | Never get a stock (it is the human's reward). | [P] |

### 2.7 Credits

| Rule | Value | Tag |
|---|---|---|
| Coins | 3 credit coins per level, each worth 1 credit (`BonusLevelRules.CreditsPerCoin = 1`). Over the campaign: at most 23 x 3 = 69 credits. Economy check: tree 157 (`SkillTree.TotalCost`), conquests 138, ad bonus credits at most 46; with this feature the tree becomes completable without ads, around the 35th conquest for a player who collects everything. | credits in the level [R], numbers [P] |
| How they add | Like the ad bonus credits: to `SkillProgress.Credits` only. NOT to `CreditsEarned`, NOT to the opponents' budget base `SkillProgress.BotCredits` (the opponents do not grow stronger because the human collected coins). `SkillProgress.Sanitize` counts them in the affordable total. | [P] (mirrors ADS.md rule) |
| Anti-farming | A bonus level index pays once (saved per index, like `GrantBonus` per country). Only first wins create levels. Only the levels whose index is below `earned` count, so a campaign reset takes the credits back (as `BonusCredits` counts only countries still won). Quitting a level pays nothing and keeps it pending; the field is the same on retry (same seed), so retrying only helps a player who failed to collect. | [P] |

### 2.8 Ads, stats, tutorial, options

| Topic | Rule | Tag |
|---|---|---|
| Ads | No interstitial when leaving the bonus summary, and the bonus level is not a "round end" for `AdPolicy` (`AdDirector.OnRoundEnded` is not called, so `AdRewards` help and the frequency counters are untouched). No rewarded offer in v1 (a "double the haul" rewarded ad is an option, Q10). The interstitial of the victory results still plays before the tree, as today. | [P] |
| Stats | `SaveData.RoundsPlayed`, `Wins`, `BestArea` unchanged by a bonus level (`CountsForStats` false). The progress keeps `played`, total credits won and the last haul (for a future stats panel). Logs: `[PainterIO] bonus level k: credits c boost b shield s`. | [P] |
| Tutorial | The intro card is the tutorial (shown at every bonus level, shorter after the first: the first one adds "Les bonus ne s'activent pas maintenant : ils t'attendent pour la prochaine manche." / "Bonuses do not trigger now: they wait for your next round."). The `TutorialOverlay` is hidden during a bonus level. | [P] |
| "Tout réinitialiser" (Options) | Does not touch the bonus progress (it is progression, not an option; `SaveData.ResetOptionsAndPowers` does not touch the campaign either). | [P] |
| Campaign reset (hidden Europe reset, `-europe-reset`) | `played` is clamped to `earned` (0), the stock is dropped, the credits of dropped levels stop counting. | [P] |
| Launch flags (tests, shots) | `-bonuslevel` (start a bonus level at boot), `-bonus-stock <boost>,<shield>` (set the stock), `-bonus-reset` (new). | [P] |

---

## 3. Technical analysis

### 3a. How to run the bonus level

| Option | Pros | Cons |
|---|---|---|
| A. A special `GameSession` on the existing `Simulation`: 1 player (`ExternalController`), small square arena, whole arena owned, conquest off, collectibles in Core | Reuses everything: input (`SteeringInput`), camera (`CameraRig.ArenaHalfOf` follows the session's arena), rendering (`LiquidRenderer`, `DomainField`, `PearlView`), pause, ready gate, sounds, border ride and Conduction feel identical to a round; deterministic and testable with the dotnet loop | Needs collectibles in Core; a 16 u arena has never been rendered (all shipped arenas are 32 u or larger); the flow must keep it out of stats, ads and the campaign |
| B. A separate mini-game (own scene objects, own pawn, own physics) | No Core change | Duplicates pawn movement, camera, input and rendering; a different feel from the game; nothing testable in Core; much more code |

**Recommendation: A.** Notes for the implementer: `Simulation` throws for more than 4 players without start positions and
`DefaultStart(0)` is (-16, -16), on the rim of a 16 u arena, so `SimSetup.StartPositions = { (0, 0) }` is mandatory;
`SimSetup.PlayerCount = 1`, `HumanIndex = 0`; `ConquestShare = 0` (`Simulation.ConquestReached` returns false); the last
survivor rule needs n >= 2 so it never fires; TimeUp at `RoundDuration` ends the level. The config is built from scratch in
a new `BonusLevelSession.Create(...)` (new file), not through `GameSession.RoundConfig` (which applies the page powers,
the field bonuses and the round time): `Skills = { human skills with BoostDuration, ShieldDuration, BombRadius = 0 }` in
tree mode (Conduction and the border ride kept), `BorderRide = On`. A `GameSession` is created with the public constructor
(`new GameSession(config, setup, controllers, false)`), `CountsForStats = false`, then `AwaitStart()`, and marked with the
new `GameSession.IsBonusLevel` property.

### 3b. Many pickups at once

Today the simulation holds at most one bonus per type (`Simulation.bonuses` has `BonusTypes.Count` slots, `BonusSpawner`
spawns only when the slot is empty) and the pickup is a candidate of the event engine (`EventResolver.Kind.BonusPickup`,
`AddPickup` with the R15 contact interval rule).

| Option | Pros | Cons |
|---|---|---|
| A. New deterministic "collectibles" in Core: a list of items placed at start (`SimSetup.Collectibles`, new), a sweep at the end of each tick (step 3, after `BonusSpawner`) that tests each living head's tick segment `PrevPos -> Pos` against each remaining item, raises the new `SimEventType.CollectiblePicked` in order of contact instant then item index | Sim is the truth (one place decides what was picked); same result at 30 / 60 / 144 Hz on a straight path; testable in the dotnet loop; replays and hashes; extensible to bots later; does NOT touch `EventResolver.cs` (1700 lines, bomb file): one hook line in `Simulation.Step` | Core work and a hash rule; the pickup does not interact with other events of the same tick (fine: a collectible has no effect inside the sim) |
| B. Runtime-only overlay: the view tests `GameSession.RenderPos` against the items every frame | No Core change, no hash question | Frame-rate dependent (a fast head can jump over an item at low fps unless swept); untestable outside Unity; two sources of truth (sim and view); not reusable |
| C. Generalize the field bonuses to N per type in the event engine | One mechanism | Deep change of `EventResolver`, `BonusSpawner` and the hash in the files the Bomb work just changed; risk on every pinned hash |

**Recommendation: A.** Details:
- Data (new, `Core/Sim/Collectible.cs`): `enum CollectibleKind { Credit = 0, Boost = 1, Shield = 2 }` (values stable, saved and
  hashed), `struct CollectibleSpec { CollectibleKind Kind; Vec2d Pos; }`, `sealed class Collectible { int Index; Kind; Pos;
  bool Taken; double TakenAt; int TakenBy; }`. `SimConfig.CollectibleRadius` (new, default `Tuning.RingRadius` 0.6).
- Engine (new `Core/Sim/CollectibleField.cs`, internal): contact parameter u in [0, uStop] from the closest approach of the
  segment to the centre (solve |a + u (b - a) - c| = r, take the entry root, or 0 when already inside at the tick start);
  eliminated players skip; after the round ended nothing is picked. Event: `Type = CollectiblePicked, Time = t0 + u dt,
  Player, Point = item position, Other = (int)Kind, Value = item index`, appended at the END of `SimEventType` (after
  `BombExploded`).
- Hash rule: `Simulation.StateHash` appends, ONLY when the round has collectibles, the count and, per item, its taken flag
  and `TakenAt` rounded to 1e-9, in a new section at the very end. A round without collectibles hashes nothing new, so every
  pinned value (classic, traits, skills, bombs, probe hash 246577239DE179C4) stays bit-identical.
- View: `SimView.Collectibles` (IReadOnlyList), `SimView.CollectiblesLeft` (new).
- Layout (new `Core/Sim/CollectibleLayout.cs`): `Generate(ulong seed, Arena arena, double inset, Vec2d start, int credits,
  int boosts, int shields, double minSpacing)` -> `CollectibleSpec[]`, own `Rng`, bounded tries, deterministic.

### 3c. Starting a round with active Boost / Shield time

What exists: the tick speed multiplies by `BoostSpeedFactor` for every tick that starts before `PlayerState.BoostEnd`
(`EventResolver.BeginTick`, line ~196, read whatever the config); the shield ends through the `ShieldEnd` candidate,
computed whenever `PlayerState.Shielded` (`ComputeCandidates`, also independent of the config). But:
1. the boost end is cleared (and `BoostEnded` raised) only by `BonusSpawner.Run`, which runs only when
   `SimConfig.BonusesEnabled` (`Simulation.Step`) and clears only when `BoostBonus.Enabled`; a start boost in a round
   without the Boost bonus would leave `Boosted` true forever;
2. the HeadGrace check of the constructor multiplies by `BoostSpeedFactor` only when the player is "boostable"
   (`PerPlayerSkills ? s.HasBoost : Config.BoostBonus.Enabled`, line ~208);
3. `BoostEnd` and `ShieldEnd` are hashed only in the bonus section (`BonusesEnabled`) or with kill traits.

| Option | Pros | Cons |
|---|---|---|
| A. Core start effects: `SimSetup.StartBoostSeconds` and `StartShieldSeconds` (new, `double[]` per player, null = none). The constructor sets `BoostEnd = s` / `ShieldEnd = s` (t = 0) for entries > 0, the first `Step` raises `BoostStarted` (Value = end) and `ShieldStarted` (Other = -1, Point = head, Value = end) at time 0 before the motion, the boost end clearing runs when a start boost exists even without bonuses, the HeadGrace check counts a start boost, a hash section is appended only when a start effect was given | Deterministic, pinned in Core tests; the existing presentation reacts for free (Hud toasts `toast.boost` / shield toast, Sfx SpeedUp and ShieldShimmer, chips poll `SimView.IsBoosted` / `ShieldEndTime`); per player, so the bots are untouched | Touches `Simulation.cs`, `BonusSpawner.cs`, `SimSetup.cs` (bomb files, after wave 0) |
| B. Runtime calls a debug-style setter after the session is built | No Core change | Outside the determinism rules (not in the hash), events missing, the HeadGrace check bypassed: a future speed skill could break the "segment never exposed" invariant silently |

**Recommendation: A.** Notes: per-player skills are unaffected (a start effect is state, not a skill; `CanPickBonus` stays
skill based); with global rules (tree off) it works the same. HeadGrace: today the largest reachable product is Conduction
1.5 x KillSpeedBoost 1.3 x Boost 1.3 x border ride 3 = 7.6, below `PowerSettings.MaxSpeedProduct` 9.8, so
`ResolvedPowers.CapSpeedFor` (which counts the Boost only for `HasBoost`) never needs to lower anything; T6 pins that margin
in a test instead of editing `PowerSettings.cs`. Seconds are stored as whole numbers in the save, so the doubles given to the
sim are exact. Hud side effect: `ShieldStarted` increments `RewardTally.Shields` (results stats "2 boucliers"); T10 skips the
time-0 start event in that tally. Cross-rate: the boost covers "every tick that starts before BoostEnd", the existing
approximation of the field Boost; tests check outcomes at 30 / 60 / 144 Hz on scripted paths as `BonusTests` does.

### 3d. Persistence

| Option | Pros | Cons |
|---|---|---|
| A. A new static `BonusLevelProgress` (Runtime/Game, new) with its own PlayerPrefs key `pio.bonuslevel` (small JSON via `JsonUtility`), a `StorageKey` test hook and a `Changed` event, like `EuropeProgress` and `SkillProgress` | Isolated from `SaveData` (whose `Changed` relabels every screen and re-checks the attract match); same test isolation pattern as the others (`SkillTreeFlowTests` sets `EuropeProgress.StorageKey`, `SkillProgress.StorageKey`, `SaveData.MemoryOnly`) | One more key to reset in tests and probes |
| B. Fields in `SaveData` | `MemoryOnly` for free | `SaveData.Changed` on every pickup or consume; mixes progression and options; `ResetOptionsAndPowers` semantics get muddy |

**Recommendation: A.** JSON `{"version":1,"played":2,"boost":40,"shield":20,"credits":[{"level":0,"coins":3},...],
"total":6,"last":{...}}`. Sanitize on load (unknown version = empty, negatives = 0, caps applied, credits capped at the
level's coin count). Listens to `EuropeProgress.Changed` (clamp `played`, drop the stock on a reset to 0 wins).
`SkillProgress` reads `BonusLevelProgress.Credits` (credits of levels below `earned`) in `Credits` and `Sanitize`, and
subscribes to `BonusLevelProgress.Changed` to raise its own `Changed` (`BonusLevelProgress` never references
`SkillProgress`, no static init cycle). `GameDirector.Awake` gives it a separate key under `-powerdemocapture` and the skill
tree probe, as it does for the two others.

### 3e. Flow and state machine

`GameState` is `Boot, Menu, Playing, Results`; 74 references across 15 runtime files read it (UiRoot alone 26).

| Option | Pros | Cons |
|---|---|---|
| A. No new state: the bonus level is a `Playing` session flagged `IsBonusLevel`, its summary is the `Results` state with a different screen | Pause, sleep timeout, frame rate, steering, camera, ready gate and `SteeringInput.Back` (Playing: pause; Results: `ToCountryScreen`) work unchanged; few edits | Every `Results` consumer must look at the session kind where it matters: `UiRoot` (which screen), `ResultsScreen.ShowOutcome` (skip), `Sfx` jingle, `GameDirector.ShowResults` (skip stats, campaign, ads) |
| B. New states `BonusPlaying`, `BonusSummary` | Explicit | Every `State == Playing` check (pause, input, HUD, sleep, camera, Sfx, probes) must learn the new values; large diff over bomb files |

**Recommendation: A.** Changes:
- `GameDirector` (new members): `StartBonusLevel()` (allowed in Menu or Results, builds `BonusLevelSession`, `SetSession(...,
  Playing)`, sets the gate delay to 3 s for this session), `InBonusLevel`; in `OnSessionEvent` the last `CollectiblePicked`
  schedules the end beat (0.6 s) like a round end and pauses the runner; `ShowResults` for a bonus session: build the haul
  from the session, `BonusLevelProgress.CompleteLevel(haul)` (pays and saves), skip `RecordStats` (already skipped:
  `CountsForStats` false), `EuropeProgress.OnRoundResults` (skipped the same way) and `AdDirector.OnRoundEnded` (explicit
  skip), then `SetState(Results)`; `UpdateReadyGate`: on the first `Begin` of a counted country round that carries a stock,
  `BonusLevelProgress.ConsumeStock()`.
- `ResultsScreen.OnNextCountry`: the continuation is "bonus level when pending, else country screen", passed to
  `Root.OpenSkillTree(...)` as today's `() => d.ToCountryScreen()` is.
- `UiRoot.OnStateChanged`: the Escape / back path from the victory results (`SteeringInput.Back` -> `ToCountryScreen`, then
  `TakeTreePending` opens the tree) passes the same continuation as the tree's `onClosed`, so both paths reach the bonus
  level. `ApplyVisibility`: `Hud` and `Tutorial` hidden and `BonusLevelHud` shown while `Playing && IsBonusLevel`;
  `Results` hidden and `BonusSummaryScreen` shown while `Results && IsBonusLevel`; `OnSimEvent` forwards events to
  `BonusLevelHud`.
- Pause during a bonus level: allowed (`SetPaused` conditions hold); `PausePanel` hides "RECOMMENCER" (it calls
  `StartRound`, which would start a country round); "MENU" leaves, the level stays pending.
- Summary: Escape / back = "SUIVANT" (`SteeringInput.Back` already calls `ToCountryScreen` in Results); "ARBRE" opens
  `UiRoot.OpenSkillTree(() => d.ToCountryScreen())` (allowed in Results).
- Quit the app mid-level: nothing paid, level pending, same field on retry.

### 3f. HUD and screens

| Element | Recommendation |
|---|---|
| Bonus level HUD | A new `BonusLevelHud : UiScreen` (new file, order 12) rather than modes inside `Hud.cs` (1045 lines, bomb file): its own pause button (same look, `UiKit`), the countdown "0:30" at the top centre (same m:ss format as `Hud`), a counters row: spinning coin icon + "2 / 3", Boost icon + "40 s", Shield icon + "20 s" (icons `TraitIcons.ForPower(PowerIds.BoostBonus / ShieldBonus)`, read only), each counter pops on its `CollectiblePicked`. No area labels, no goal bar, no leaderboard, no mini-map. |
| Intro card | Part of `BonusLevelHud`, shown while `Session.AwaitingStart`: title, one sentence, the three icons with "x3 / x6 / x6", "Glisse pour commencer" / "Swipe to start". Hidden at `Begin`. |
| Summary | A new `BonusSummaryScreen : UiScreen` (new file, order 30, never visible together with `ResultsScreen`): title, the coin with "+3 crédits" (or "Aucun crédit" / "No credit"), the stock lines, the subtitle "Actifs au début de ta prochaine manche", "Tout ramassé !" when complete, buttons SUIVANT and ARBRE; 0.5 s input guard and `PrimaryAction` = SUIVANT (Enter / Space, contract 15.8). |
| Country screen | `EuropeScreen`: stock line under the difficulty line; "NIVEAU BONUS !" button (with the count when more than one) while `BonusLevelProgress.Pending > 0`, calling `GameDirector.StartBonusLevel`. |
| Next round | `Hud.cs` (after wave 0): badge "Départ : vitesse 40 s · bouclier 20 s" under the timer while `AwaitingStart` and a stock is attached; the shield chip ratio uses the longest of KillShield, field Shield and start shield durations (today `shieldDuration = max(KillShieldDuration, ShieldDuration)`, so a 20 s stock would overflow the ring). |
| Texts | A new `BonusLevelTexts.cs` (keys `bonus.*`, French and English), merged into `Strings` by two lines next to the `SkillTreeTexts` and `AdTexts` merges (`Strings.cs`, lines ~427-432). |

### 3g. The 3D-looking credit coin

What exists: the tree's credit is `Resources/SkillTree/Icons/credit.png` (copied from `ArtHandoff/SkillTree/Icons`), a
512 px illustration (gold rim, cyan inner ring, orange field, gold four-point star) with baked light; `SkillTreeArt.AddCredit`
shows it in a `RawImage` cropped by `CreditCrop`, with a drawn fallback `SkillTreeArt.CoinSprite`. In the game view, pickups
are drawn by `BonusView.DrawBonus` into the overlay `QuadBatch` (queue 3004) with shape math only (`OverlayShape` ids 0-5
shared, 6-15 reserved for biomes, 16-21 trait shapes; no texture sampling). The game view is: domain and actor fields
composited by `DomainArea` (main camera, queue Geometry-100, ZWrite off), then beads and overlays at queues 3001-3005
with ZTest Always; the main camera renders every layer except `LiquidLayers.Field` (31) (`CameraRig`: `cullingMask =
~(1 << 31)`). So any MeshRenderer on a normal layer with a render queue above 1900 is drawn over the composite. Precedents:
`MiniMapArrow` fakes a lit 3D dart in a UI mesh; `EuropeMapView` renders real meshes (poles, cloths, medals) with its own
hand-written `EuropeMap.shader`, its own camera (layer 30) and a render texture shown in the UI.

| Option | Look | Cost and risk |
|---|---|---|
| 1. Procedural lit coin in the overlay shader (new shape id 22, spin by horizontal squash, rim band, embossed star from a height function) | 2.5D, convincing at small sizes | Must be added to `Overlay.hlsl` AND to every biome overlay shader (Fire, Electric own their overlays), thin Shader Graph rules, GLES3 + D3D compile tests (contract 26.1); no texture |
| 2. Pre-rendered spin sprite sheet made by an editor tool from a model | Real 3D look, cheap at runtime | Needs a textured sprite shader in the world (the overlay batch cannot sample textures): a new shader anyway; plus a bake tool; frames are fixed light (looks the same in every biome) |
| 3. Real procedural mesh with its own lit shader | True 3D: the light of the composite (key light upper left, `L = normalize(-0.45, 0.6, 0.66)`) on a metal rim and an embossed face, continuous spin, any size | One hand-written URP shader (precedent `EuropeMap.shader`), a mesh builder; for the UI, one bake of a spin atlas through a temporary camera into a render texture (precedent `EuropeMapView`) |
| 4. Art delivered by the designer (turntable PNG sequence or a model) | As good as the art | Blocks on delivery; the pipeline of option 2 or 3 is needed anyway |

**Recommendation: option 3, procedural, no art dependency, with option 4 as a drop-in later.**
- `CoinMesh` (new): a convex coin (cylinder of 48 segments, bevelled rim, about 400 triangles), axis along world Z (facing
  the camera), built once in code. Convex, so `Cull Back` with `ZWrite Off` and `ZTest Always` renders it correctly without
  a depth buffer, exactly like the other actor draws. The emboss is NOT geometry (it would break convexity): the shader
  computes the face normal from a height function of the four-point star and the inner ring (the motif of credit.png).
- `CoinLit.shader` (new, `Assets/Resources/Shaders/`, hand-written URP HLSL like `EuropeMap.shader`, `_PIO_ShaderId`,
  loaded with `Resources.Load<Shader>("Shaders/CoinLit")`, picked up by `ShaderCheck` and the GLES3 / D3D compile tests):
  gold albedo, Blinn-Phong with a tight metal highlight, a fake environment gradient (warm top, dark bottom) for the metal
  look, Fresnel rim, the cyan inner ring slightly emissive, the same key light as `LiquidCommon.hlsl`; no texture.
- `CoinView` (new): pools a few MeshRenderers (one material, per-coin spin through the transform; a coin has 3 instances at
  most, no batching needed), spins about world Y at about 1 turn per 1.6 s with a 15 degree tilt toward the light, a slow
  bob, a soft shadow drawn as an overlay `Disc` at `_PIO_ShadowOffset`; render queue 3002 (over droplets and the composite,
  under pearls 3003, so the pawn passes over a coin). Fallback when the shader is missing: an overlay `Disc` in saffron.
- `CoinIcon` (new): the UI coin. At first use, renders 16 frames of the same mesh with a temporary camera on layer 29 into a
  render texture and keeps them as a sprite atlas; `CoinIcon.Add(parent, name, size)` returns a spinning `Image`; fallback
  `SkillTreeArt.AddCredit`. `CameraRig` excludes layer 29 from the main camera (one line).
- What to ask the designer: (1) confirm the motif (four-point star, cyan inner ring, gold rim, as credit.png) and whether
  the bonus coin should carry a value mark; (2) whether they want to deliver art instead: a model (FBX or GLB, about 500
  triangles, one material) or a turntable PNG sequence (24 frames, 256 x 256, transparent, light from the upper left), which
  would replace the procedural mesh or the UI atlas without code changes elsewhere; (3) the same treatment for the skill
  tree's credit later or not.

### 3h. Sounds and haptics

`Sfx` plays `RingChime` on `BonusPicked`, `SpeedUp` on `BoostStarted`, `ShieldShimmer` on `ShieldStarted` (Sfx.cs,
~956-1004); clips are synthesized (`SfxSynth`, contract 16). Plan: a new synthesized "coin" clip (bright two-note chime,
higher than RingChime) on `CollectiblePicked` with kind Credit; Boost and Shield pickups replay `RingChime` with the pitch
rising with the count collected in the level (a combo feel); a short fanfare when everything is collected; the summary plays
the win jingle (today `PlayResultsJingle` on `Results` reads the outcome; the bonus session takes the win branch). The next
round's start effects need nothing new (the existing `BoostStarted` / `ShieldStarted` cues fire). Haptics: a new
`Haptics.CoinMs = 15` pulse per credit coin, 25 ms when everything is collected.

### 3i. Bots and the opponents' budget

No bot in the bonus level. Bonus level credits are excluded from `SkillProgress.BotCredits` (as the ad bonus credits), so
`BotSkillDraw` budgets and `SkillProgress.AutoDifficulty` (conquests only) are unchanged. In the next round the bots face a
boosted or shielded human through the existing AI reads (enemy shield and effective speed from `SimView`); no AI change. The
Core AI files (`Core/Ai/*`, bomb files) are not touched.

### 3j. Analytics, stats, ads

There is no analytics SDK in the game (ADS.md: "revenue measurement" not done). The plan logs one line per level and keeps
counters in `BonusLevelProgress` (played, total credits, last haul). Ads: see 2.8; the code change is the explicit skip of
`AdDirector.OnRoundEnded` for a bonus session in `GameDirector.ShowResults`; `AdDirector`, `AdPolicy` and `ads.json` are
not modified.

---

## 4. Impact map

### 4.1 Existing files that change

| Area | File | Why | Bomb file? | Task |
|---|---|---|---|---|
| Core | `Core/Sim/SimSetup.cs` | `Collectibles`, `StartBoostSeconds`, `StartShieldSeconds` (new fields) | no | T1 |
| Core | `Core/World/SimConfig.cs` | `CollectibleRadius` (new) | no | T1 |
| Core | `Core/Sim/SimEvents.cs` | append `CollectiblePicked` | no (touched by 9.1) | T1 |
| Core | `Core/Sim/SimView.cs` | `Collectibles`, `CollectiblesLeft` (T1 signatures, T2 bodies) | yes | T1, T2 |
| Core | `Core/Sim/Simulation.cs` | collectibles hook in `Step`, start effects in the constructor and the first `Step`, HeadGrace, hash sections, API | yes | T2 |
| Core | `Core/Sim/BonusSpawner.cs` | clear a start boost even when the Boost bonus is disabled | yes | T2 |
| Runtime game | `Runtime/Game/SkillProgress.cs` | bonus level credits in `Credits` and `Sanitize`, listen to `BonusLevelProgress.Changed` | no | T4 |
| Runtime game | `Runtime/Game/GameSession.cs` | `IsBonusLevel` (T1); `CreateRound` attaches the stock to `SimSetup` for a country round (T6) | yes | T1, T6 |
| Runtime game | `Runtime/Game/GameDirector.cs` | `StartBonusLevel`, `InBonusLevel` (T1 stub); results routing, end beat, stock consumption, probe keys, launch flags (T7) | no (staged edits exist) | T1, T7 |
| Runtime game | `Runtime/Game/Strings.cs` | merge `BonusLevelTexts` (two lines) | yes | T1 |
| UI | `Runtime/UI/ResultsScreen.cs` | continuation after the tree: bonus level when pending | no | T7 |
| UI | `Runtime/UI/UiRoot.cs` | build the two new screens, visibility by session kind, event forwarding, Escape path continuation | no | T7 |
| UI | `Runtime/UI/PausePanel.cs` | hide RECOMMENCER in a bonus level | no | T7 |
| UI | `Runtime/UI/EuropeScreen.cs` | stock line, "NIVEAU BONUS !" button | no | T7 |
| UI | `Runtime/UI/Hud.cs` | start badge, shield chip ratio, tally skip of the start shield | yes | T10 |
| UI | `Runtime/UI/RewardChips.cs` | only if the ratio needs a clamp inside the chip | yes | T10 |
| Actors | `Runtime/Actors/ActorViews.cs` | create, reset, tick `CollectibleView`; route `CollectiblePicked` | yes | T9 |
| Audio | `Runtime/Audio/Sfx.cs` | coin cue, combo pitch, fanfare, summary jingle branch | yes | T9 |
| Audio | `Runtime/Audio/SfxSynth.cs` | coin clip | yes | T9 |
| Audio | `Runtime/Audio/Haptics.cs` | `CoinMs`, `AllCollectedMs` constants | no | T9 |
| View | `Runtime/View/CameraRig.cs` | exclude layer 29 (coin bake) from the main camera | no | T5 |
| Docs | `docs/CONTRACT.md` (new section 36), `docs/skills/SKILLS_CONTRACT.md` (third credit source), `docs/europe/PROGRESSION.md`, `docs/ADS.md` | binding text | n/a | T1, T11 |

Read but not modified: `EventResolver.cs`, `BonusView.cs` (its static `DrawBonus` is reused to draw the Boost and Shield
pickups), `SkillTreeArt.cs` (credit fallback), `TraitIcons.cs` (icons), `PowerSettings.cs` (margin pinned by a test),
`AdDirector.cs`, `DomainField.cs`, `Core/Ai/*`.

### 4.2 New files

| File | Content | Task |
|---|---|---|
| `Core/Sim/Collectible.cs` | `CollectibleKind`, `CollectibleSpec`, `Collectible` | T1 |
| `Core/Skills/BonusLevelRules.cs` | constants (2.1 to 2.7) and pure helpers (`EarnedLevels`, `AddToStock`, `SecondsOf`, `CreditsOf`) | T1 (constants), T3 (helpers) |
| `Core/Sim/CollectibleField.cs` | the end of tick sweep | T2 |
| `Core/Sim/CollectibleLayout.cs` | deterministic layout | T3 |
| `Runtime/Game/BonusLevelProgress.cs` | persistence, pending, stock, credits, `BonusHaul`, `BonusReward` | T1 (API stub), T4 |
| `Runtime/Game/BonusLevelSession.cs` | the bonus level config, setup and session | T6 |
| `Runtime/Game/BonusLevelTexts.cs` | `bonus.*` texts FR / EN | T1 (stub), T8 |
| `Runtime/UI/BonusLevelHud.cs` | HUD and intro card | T1 (stub), T8 |
| `Runtime/UI/BonusSummaryScreen.cs` | summary | T1 (stub), T8 |
| `Runtime/Actors/CollectibleView.cs` | items on the field, pop and fly | T9 |
| `Runtime/Actors/CoinMesh.cs`, `CoinView.cs` | 3D coin mesh and world renderer | T5 |
| `Runtime/UI/CoinIcon.cs` | baked spin atlas for the UI | T5 |
| `Assets/Resources/Shaders/CoinLit.shader` (+ `.meta`) | lit coin shader | T5 |
| Tests: `Tests/EditMode/Core/CollectibleTests.cs`, `StartEffectsTests.cs`, `BonusLevelRulesTests.cs`, `CollectibleLayoutTests.cs`; `Tests/EditMode/Runtime/BonusLevelProgressTests.cs`, `BonusLevelSessionTests.cs`; `Tests/PlayMode/BonusLevelFlowTests.cs`, `BonusLevelShotTests.cs`, `CoinShotTests.cs` | see each task | T2-T9 |

---

## 5. Task list

Ownership is exclusive inside a wave. Core agents use the dotnet loop (`dotnet test tools/CoreTests/PainterIO.CoreTests.csproj
--artifacts-path tools/CoreTests/.art/<task> -v q`), never Unity. Runtime agents write EditMode / PlayMode tests that the lead
runs. Nobody builds the player (the user does). Core test names start with `V26_`.

**T1. Wave 0 contract and shared API (lead).** Size M.
- Goal: bomb integration verified; contract section 36 "Bonus level (rule v2.6)" written from sections 2 and 3 of this plan
  (the confirmed answers to section 7 folded in); a compiling skeleton every agent codes against.
- Files: `docs/CONTRACT.md`; `SimSetup.cs`, `SimConfig.cs`, `SimEvents.cs`, `SimView.cs` (signatures returning empty);
  new `Collectible.cs`, `BonusLevelRules.cs` (constants); `GameSession.cs` (`IsBonusLevel`); `GameDirector.cs`
  (`StartBonusLevel` and `InBonusLevel` stubs); new stubs `BonusLevelProgress.cs` (full public API, bodies returning
  defaults), `BonusLevelTexts.cs`, `BonusLevelHud.cs`, `BonusSummaryScreen.cs` (empty `UiScreen` subclasses with their
  constructors and `ShowHaul(BonusHaul, BonusReward)`), `CoinIcon` / `CoinView` signatures; `Strings.cs` (merge lines).
- Inputs: bomb waves merged and green.
- Acceptance: dotnet full run green (every `V25_` test included), Unity compile clean, probe hash 246577239DE179C4.

**T2. Core: collectibles engine and start effects.** Size M. Wave 1.
- Goal: sections 3b and 3c in the simulation.
- Files: `Simulation.cs`, `BonusSpawner.cs`, `SimView.cs` (bodies), new `CollectibleField.cs`; tests
  `CollectibleTests.cs`, `StartEffectsTests.cs`.
- Inputs: T1.
- Acceptance (dotnet): `V26_NoCollectibles_NoStartEffects_EveryPinnedHashUnchanged` (the existing suite passes untouched);
  `V26_Collectible_PickedOnceAtTheContactInstant_SameAt30_60_144Hz`; `V26_TwoInOneTick_OrderedByInstantThenIndex`;
  `V26_DeadOrEndedPicksNothing`; `V26_CollectiblesHashedOnlyWhenPresent`; `V26_StartBoost_FactorUntilEnd_EventsAtFirstStep_
  BoostEndedWithoutBonuses`; `V26_StartShield_NoCutUntilEnd_ShieldEndedAtExactTime`; `V26_StartShield_SurvivesABomb`;
  `V26_StartBoost_CountsInHeadGraceCheck` (a config that only fits without the boost throws);
  `V26_ZeroOrNullStartEffects_BitIdentical`; `V26_OnePlayerFullDomain_NeverExits_TimeUpAt30s` (the bonus level shape).

**T3. Core: layout and rules.** Size S. Wave 1 (parallel with T2: different files).
- Files: new `CollectibleLayout.cs`; `BonusLevelRules.cs` helpers; tests `BonusLevelRulesTests.cs`,
  `CollectibleLayoutTests.cs`.
- Inputs: T1.
- Acceptance (dotnet): layout deterministic per seed, every item inside the inset arena, spacing >= 2.5 u, start clear 3 u,
  exact counts, credit coins farthest; `EarnedLevels(0..46)` = WonCount / 2; stock accumulation clamps to the caps; seconds
  per pickup 10 / 5.

**T4. Runtime: progress, persistence, credits.** Size M. Wave 1.
- Files: `BonusLevelProgress.cs` (implementation), `SkillProgress.cs`; test `Tests/EditMode/Runtime/BonusLevelProgressTests.cs`.
- Inputs: T1 (API), T3 constants (present from T1).
- Acceptance (EditMode, test keys only): pending appears after 2 first wins (`EuropeProgress.RecordWin` on a test key) and
  not after replays; `CompleteLevel` pays once per index and saves; `SkillProgress.Credits` includes the coins,
  `BotCredits` and `CreditsEarned` do not; `Sanitize` keeps nodes paid with level credits; campaign reset clamps `played`,
  drops the stock and the credits; `ConsumeStock` empties and saves; JSON round trip and sanitizing of a bad value.

**T5. Runtime: the 3D coin.** Size L. Wave 1.
- Files: new `CoinMesh.cs`, `CoinView.cs`, `CoinIcon.cs`, `Resources/Shaders/CoinLit.shader` (+ hand-written `.meta`);
  `CameraRig.cs` (layer 29 mask); test `Tests/PlayMode/CoinShotTests.cs`.
- Inputs: T1 signatures.
- Acceptance: `ShaderCheck` passes; forward pass compiles for GLES3 and D3D (add the shader to the existing compile tests'
  list if they enumerate files); shots `TestResults/coin_{liquid,fire,electric}_{0,45,90}.png` (world coin over the
  composite with a pearl crossing it) and `coin_ui.png` (atlas frames); fallback path drawn when the shader is absent.

**T6. Runtime: bonus level session and stock injection.** Size M. Wave 2.
- Files: new `BonusLevelSession.cs`; `GameSession.cs` (`CreateRound` reads `BonusLevelProgress` and sets
  `setup.StartBoostSeconds[0]` / `StartShieldSeconds[0]` for a country round only); test
  `Tests/EditMode/Runtime/BonusLevelSessionTests.cs`.
- Inputs: T2, T3, T4.
- Acceptance (EditMode): the session has 1 player at the centre, 16 u square arena, `ConquestShare` 0, no field bonus
  enabled, 15 collectibles from the level seed, `CountsForStats` false, `IsBonusLevel` true, the pawn stays Home for a
  scripted 30 s run; a country round built with a stock has `Players[0].BoostEnd` and `ShieldEnd` equal to the stock; the
  square arena never gets it; the speed product margin test (largest tree product x `BoostSpeedFactor` < `MaxSpeedProduct`).

**T7. Runtime: flow and screens wiring.** Size L. Wave 2.
- Files: `GameDirector.cs`, `ResultsScreen.cs`, `UiRoot.cs`, `PausePanel.cs`, `EuropeScreen.cs`; test
  `Tests/PlayMode/BonusLevelFlowTests.cs`.
- Inputs: T4, T6 (T6's factory signature is fixed by T1, so T7 codes in parallel with T6), T8 class names (stubs from T1).
- Acceptance (PlayMode, test keys, `SaveData.MemoryOnly`): two first wins then SUIVANT -> tree -> close -> bonus level
  session (`IsBonusLevel`, intro visible, HUD hidden); the same through Escape on the results; driving
  `HumanController.Desired` collects items; time up -> summary with the haul, credits paid once; SUIVANT -> country screen
  with the stock line; "Jouer ce pays" -> at the first Begin `BoostEnd` / `ShieldEnd` equal the stock and the stock is
  consumed; pause MENU in a level keeps it pending and the country screen shows the button; no interstitial after the
  summary (`AdDirector.InterstitialDue` false); `SaveData.RoundsPlayed` unchanged.

**T8. Runtime: bonus HUD, intro, summary, texts.** Size M. Wave 2.
- Files: `BonusLevelHud.cs`, `BonusSummaryScreen.cs`, `BonusLevelTexts.cs`; test `Tests/PlayMode/BonusLevelShotTests.cs`.
- Inputs: T1 API, T5 (`CoinIcon`).
- Acceptance: shots `TestResults/bonus_intro.png`, `bonus_hud.png`, `bonus_summary.png`, `bonus_summary_empty.png` at
  1080 x 1920 and 1080 x 2400 (safe area), FR and EN; every `bonus.*` key has both languages (extend the existing
  `UiStringsTests` check if it enumerates keys); Enter / Space presses SUIVANT after the guard.

**T9. Runtime: items on the field, sounds, haptics.** Size M. Wave 2.
- Files: new `CollectibleView.cs`; `ActorViews.cs`, `Sfx.cs`, `SfxSynth.cs`, `Haptics.cs`.
- Inputs: T2 (event), T5 (`CoinView`), bomb `BonusView.DrawBonus` signature as merged.
- Acceptance: EditMode `SfxTests` extension (the coin clip is synthesized, non silent, under the length budget); a
  render shot of the field with items (`TestResults/bonus_field.png`, can live in `BonusLevelShotTests` through T8's
  harness, coordinated by the lead) shows coins, Boost chevrons and Shield bubbles, faint none (all collectable).

**T10. Runtime: next round presentation.** Size S. Wave 2 (same agent as T6, after it).
- Files: `Hud.cs`, `RewardChips.cs` (only if needed).
- Inputs: T2, T6.
- Acceptance: EditMode test of the chip ratio helper with a 20 s start shield (never above 1); shot
  `TestResults/bonus_next_round_gate.png` (badge at the ready gate) and `bonus_next_round_play.png` (both chips running).

**T11. Integration and verification (lead).** Size M. Wave 3.
- Unity compile, `tools/verify.ps1 -Steps dotnet,setup,editmode,playmode`, the probe steps (hash 246577239DE179C4 unchanged
  in every biome), read every shot, fix integration gaps, update CONTRACT 36 to as-built, SKILLS_CONTRACT (third credit
  source), PROGRESSION.md, ADS.md; then a device playtest checklist for the user (build by the user).

---

## 6. Scheduling

```mermaid
graph TD
  B[Bomb waves merged and verified] --> T1[T1 contract + shared API, lead]
  T1 --> T2[T2 Core collectibles + start effects]
  T1 --> T3[T3 Core layout + rules]
  T1 --> T4[T4 progress + credits]
  T1 --> T5[T5 3D coin]
  T2 --> T6[T6 session + stock injection]
  T3 --> T6
  T4 --> T6
  T4 --> T7[T7 flow wiring]
  T6 -.signature from T1.-> T7
  T5 --> T8[T8 HUD, intro, summary, texts]
  T2 --> T9[T9 field items, sounds]
  T5 --> T9
  T6 --> T10[T10 next round HUD]
  T6 --> T11[T11 integration + verification, lead]
  T7 --> T11
  T8 --> T11
  T9 --> T11
  T10 --> T11
```

| Wave | Tasks | Agents | Why this grouping | Verification by the lead after the wave |
|---|---|---|---|---|
| 0 | T1 | lead | `Simulation.cs`, `SimView.cs`, `GameSession.cs`, `Strings.cs` are bomb files: nothing starts before the bomb is merged; the stubs let every later agent compile against fixed names | dotnet full run, Unity compile, EditMode + PlayMode suites, probe hash |
| 1 | T2, T3, T4, T5 | 4 (2 Core, 2 Runtime) | Disjoint files: T2 owns `Simulation.cs`, `BonusSpawner.cs`, `SimView.cs`; T3 only new Core files; T4 `BonusLevelProgress.cs` and `SkillProgress.cs`; T5 only new files plus one line of `CameraRig.cs` | dotnet full run (both Core agents also run it with their own artifacts path); Unity compile; EditMode (`BonusLevelProgressTests`); `CoinShotTests` shots read |
| 2 | T6 then T10 (one agent), T7, T8, T9 | 4 | T6 and T10 are small and sequential (T10 needs T6's stock attachment); T7 is the only owner of `GameDirector`, `ResultsScreen`, `UiRoot`, `PausePanel`, `EuropeScreen`; T8 only new UI files; T9 owns `ActorViews`, `Sfx`, `SfxSynth`, `Haptics` | Unity compile; EditMode (`BonusLevelSessionTests`, Sfx); PlayMode (`BonusLevelFlowTests`, shot tests); read every PNG |
| 3 | T11 | lead | Cross-file fixes and docs | `tools/verify.ps1 -Steps dotnet,setup,editmode,playmode` then the probe steps; then the user's build and device playtest |

What cannot run in parallel and why:
- T2 with anything else that edits `Simulation.cs`, `SimView.cs` or `BonusSpawner.cs` (only T2 does in wave 1; T1 wrote the
  signatures before).
- T6 and T10 with each other's files is not an issue, but T10 needs the stock attachment of T6 to test: same agent, in order.
- T7 and T8 share the screens: T7 constructs them in `UiRoot` against T1's stub constructors and never edits their files;
  T8 never edits `UiRoot`. The constructor signatures and screen orders are frozen in T1.
- T9 and T8 both want a field shot: T9 only adds a case to T8's harness file after T8 finished, or the lead adds it in T11.
- Any change to `Strings.cs` beyond the two merge lines is forbidden; texts go to `BonusLevelTexts.cs`.

Bomb files touched again, by task: T1 (`SimView.cs`, `GameSession.cs`, `Strings.cs`), T2 (`Simulation.cs`, `BonusSpawner.cs`,
`SimView.cs`), T6 (`GameSession.cs`), T9 (`ActorViews.cs`, `Sfx.cs`, `SfxSynth.cs`; reads `BonusView.cs`), T10 (`Hud.cs`,
`RewardChips.cs`). Untouched: `EventResolver.cs`, `Core/Ai/*`, `PowerSettings.cs`, `PowerHelpContent.cs`,
`SkillTreeTexts.cs`, `SkillTreeFormat.cs`, `SkillTreeArt.cs`, `TraitIcons.cs`, `BonusView.cs`, `BombBlast.cs`,
`DomainField.cs`.

---

## 7. Risks and open questions for the designer

Ordered by how much the answer changes the work. Each has the default the plan assumes, so work starts without waiting.

| # | Question | Default assumed | Work changed if the answer differs |
|---|---|---|---|
| Q1 | Is the bonus level a free run (nothing can kill you) or a real mini round (paint, trails, maybe a thief bot or hazards)? | Free run on a fully owned field, no opponent, no hazard | Large: hazards or a bot need trails, deaths, AI in a 16 u arena, a fail state and a new layout logic |
| Q2 | Are "coins" a currency of their own (many small coins, for example 10 coins = 1 credit, or a future shop) or are they the credit tokens? | One kind: credit coins, 3 per level, 1 credit each | Medium: a new currency means a new saved counter, conversion rules, HUD and summary changes, maybe a shop |
| Q3 | 3D coin: procedural (no art) or delivered art (model or turntable frames)? Same motif as the tree's credit? | Procedural mesh and shader, motif of credit.png | Medium: art delivery swaps T5's mesh or atlas source; a different motif only changes the shader's height function |
| Q4 | Which victories count: first wins only, or every win (replays too)? | First wins only (bounded, no farming) | Small in code (a saved counter instead of the derived value), large for the economy (credits must then be capped differently) |
| Q5 | What a pickup is worth: fixed (Boost 10 s, Shield 5 s) or the human's tree durations? Do non-owners of the skill get the stock? | Fixed values, everyone | Small: one function in `BonusLevelRules` and the HUD texts |
| Q6 | Bombs (and future bonuses) in the bonus level, and what a "bomb stock" would mean (a bomb at your feet at the start, bomb charges)? | No bomb in v1 | Medium: a bomb stock needs a new start effect in Core and its presentation |
| Q7 | Order after a victory: tree then bonus level (credits spent next time), or bonus level then tree (the coins can be spent at once)? | Tree, then bonus level; the summary offers ARBRE when credits were won | Small: the continuation chain in `ResultsScreen` and `UiRoot` |
| Q8 | Stock timing: both from the first instant (parallel), or one after the other, or triggered by the player (a button)? | Parallel, from sim t = 0 (first input or auto start) | Small for sequential; medium for a button (input, HUD, Core start-on-demand) |
| Q9 | Retry rules: may the player quit and retry a bonus level? Same field on retry? | Allowed, nothing paid until the end, same field | Small |
| Q10 | Rewarded ad "double your haul" on the summary? | No ad around the bonus level in v1 | Small to medium (an `AdOffer` value, `AdDirector.aClaim` branch, `ads.json` switch, Families policy check) |
| Q11 | "Invincibility": the field Shield (cannot be cut, survives bombs, still dies on self-cross or total domain loss) or full invulnerability? | The field Shield semantics | Medium: full invulnerability is a new Core rule touching eliminations in `EventResolver` |
| Q12 | Field size, duration and counts (16 u, 30 s, 3 + 6 + 6), caps (60 s, 30 s) | As listed | Trivial (constants) |
| Q13 | Do the opponents get anything (their own stock) to keep the balance? | No | Small (per-player start effects already exist in the Core design) |

Technical risks (no designer input needed):
- A 16 u arena has never been rendered: `DomainArea.FitArena`, `DomainField` at 256 cells, `CameraRig` clamp and the
  country border texture path must be checked by T8 / T9 shots and the lead in Unity early in wave 2.
- Hash discipline: both new hash sections must be strictly conditional (no collectibles, no start effect = no bytes); T2's
  first test is the untouched pinned suite plus the probe hash in T11.
- Full-domain look in the Fire and Electric composites (one big domain whose only edge is the rim): checked by shots in
  the three biomes.
- The `ShieldStarted` start event also feeds `RewardTally.Shields` and possibly kill-reward toasts that expect a killer
  (`RewardToast(e.Other, ...)` with Other = -1): T10 verifies the toast text and the tally.
- Bomb integration slipping: everything is gated on wave 0; T3, T4 and T5 touch no bomb file and could start earlier on
  stubs if the lead wants to gain time, at the cost of a rebase of the stubs.

---

## 8. Decisions of the designer (2026-12-02) and frozen API

These answers OVERRIDE anything above that contradicts them.

| Question | Answer |
|---|---|
| Q1 type | Free run: alone, whole field owned, nothing can kill |
| Q2 coins | Credit coins, at most 3 per level, 1 credit each (the designer: "2 or 3 extra credits at most each time"). The tree price (157) stays |
| Q3 coin art | Procedural (mesh and shader in code), motif of credit.png |
| Q4 victories | First wins only |
| Q5 pickup value | Fixed: Boost 10 s, Shield 5 s, whatever the player owns in the tree (page mode too) |
| Q6 bombs | No bomb in the bonus level |
| Q7 order | CHANGED: bonus level BEFORE the tree. Victory results, SUIVANT, bonus level (when pending), summary, SUIVANT, skill tree (when due), country screen |
| Q8 to Q13 | The defaults of section 7 |

Flow after Q7 (replaces rows 2 to 6 of section 1 and the continuation notes of 3e):
- `ResultsScreen` SUIVANT (and the Escape / back path of the victory results): when `BonusLevelProgress.Pending > 0`, call
  `GameDirector.StartBonusLevel()`; the tree that was due after the victory stays due (do NOT consume `TakeTreePending`
  before the bonus level). When no level is pending: unchanged (tree when due, then country screen).
- `BonusSummaryScreen` has ONE button, SUIVANT (no ARBRE button): it opens the skill tree when tree mode is on AND (the tree
  was due after the victory OR this level paid at least one credit), with the country screen as the tree's continuation;
  else it goes to the country screen. Escape / back = SUIVANT.
- A bonus level started from the country screen button ("NIVEAU BONUS !") follows the same summary rule.

Frozen names (agents code against these; adapt only the details the existing code forces, and report every deviation):

Core (namespaces of the neighbouring files):
```csharp
// Core/Sim/Collectible.cs
public enum CollectibleKind { Credit = 0, Boost = 1, Shield = 2 }
public struct CollectibleSpec { public CollectibleKind Kind; public Vec2d Pos; public CollectibleSpec(CollectibleKind kind, Vec2d pos); }
public sealed class Collectible { public int Index { get; } public CollectibleKind Kind { get; } public Vec2d Pos { get; }
                                  public bool Taken { get; } public double TakenAt { get; } public int TakenBy { get; } }
// SimSetup: public CollectibleSpec[] Collectibles;  public double[] StartBoostSeconds;  public double[] StartShieldSeconds;   (null = none)
// SimConfig: public double CollectibleRadius = Tuning.RingRadius;
// SimEventType.CollectiblePicked (appended last): Time, Player, Point = item position, Other = (int)Kind, Value = item index
// SimView and Simulation: IReadOnlyList<Collectible> Collectibles;  int CollectiblesLeft;

// Core/Skills/BonusLevelRules.cs
public static class BonusLevelRules
{
    public const int WinsPerBonusLevel = 2;
    public const double ArenaHalfSize = 16.0, CornerRadius = 5.0, Duration = 30.0, GateSeconds = 3.0, EndBeatSeconds = 0.6;
    public const int CreditCoins = 3, BoostPickups = 6, ShieldPickups = 6, CreditsPerCoin = 1;
    public const int BoostSecondsPerPickup = 10, ShieldSecondsPerPickup = 5, BoostStockCap = 60, ShieldStockCap = 30;
    public const double MinSpacing = 2.5, StartClear = 3.0;
    public static int EarnedLevels(int wonCount, int winsPerLevel = WinsPerBonusLevel);
    public static int SecondsOf(CollectibleKind kind);                         // 0 for Credit
    public static int CreditsOf(int coins);
    public static int AddToStock(int currentSeconds, int pickups, CollectibleKind kind);   // clamped to the cap
    public static ulong LevelSeed(int levelIndex);
}
// Core/Sim/CollectibleLayout.cs
public static class CollectibleLayout
{
    public static CollectibleSpec[] Generate(ulong seed, Arena arena, double inset, Vec2d start, int credits, int boosts, int shields, double minSpacing);
    public static CollectibleSpec[] ForLevel(int levelIndex, Arena arena, double inset);   // the counts and spacing of BonusLevelRules, start = (0, 0)
}
```

Runtime (namespace of the neighbouring files):
```csharp
// Runtime/Game/BonusLevelProgress.cs
public struct BonusHaul { public int LevelIndex, Coins, BoostPickups, ShieldPickups, CoinsOnField, BoostOnField, ShieldOnField; public bool Complete { get; } }
public struct BonusReward { public int Credits;                       // credits paid by THIS call (0 when the level was already paid)
                            public int BoostGained, ShieldGained;     // seconds added by this level
                            public int BoostStock, ShieldStock; }     // the stock after the level
public static class BonusLevelProgress
{
    public static event Action Changed;
    public static string StorageKey { get; set; }        // default "pio.bonuslevel"; setting it reloads
    public static int WinsPerLevel { get; }               // BonusLevelRules.WinsPerBonusLevel
    public static int Earned { get; }                      // EuropeProgress.Current.WonCount / WinsPerLevel
    public static int Played { get; }
    public static int Pending { get; }                     // max(0, Earned - Played)
    public static int NextLevelIndex { get; }              // = Played: the index StartBonusLevel plays
    public static int BoostStock { get; }  public static int ShieldStock { get; }  public static bool HasStock { get; }   // seconds
    public static int Credits { get; }                     // credits of the paid levels whose index is below Earned
    public static int TotalCredits { get; }  public static BonusHaul LastHaul { get; }
    public static BonusReward CompleteLevel(BonusHaul haul);   // pays once per index, adds the stock, Played = max(Played, index + 1), saves
    public static void ConsumeStock();
    public static void SetStock(int boostSeconds, int shieldSeconds);     // tests and launch flags
    public static void Reset();
}
// SkillProgress.Credits = max(0, CreditsEarned + BonusCredits + BonusLevelProgress.Credits - CreditsSpent); BotCredits and CreditsEarned unchanged.

// Runtime/Actors/CoinMesh.cs, CoinView.cs; Runtime/UI/CoinIcon.cs
public static class CoinMesh { public static Mesh Get(); }
public sealed class CoinView            // immediate mode over a pool of MeshRenderers
{
    public CoinView(Transform parent);
    public void Begin();                                                          // once per frame, before the draws
    public void Draw(Vector2 pos, float radius, float spinTurns, float alpha = 1f, float scale = 1f);   // world units
    public void End();                                                            // hides the pooled renderers not drawn this frame
    public void Destroy();
}
public static class CoinIcon { public static GameObject Add(Transform parent, string name, float size); }   // spinning UI coin

// Wave 2 (final signatures confirmed by the lead after wave 1)
// Runtime/Game/BonusLevelSession.cs
public static class BonusLevelSession { public static GameSession Create(int levelIndex); public static BonusHaul HaulOf(GameSession session); }
// GameSession: public bool IsBonusLevel { get; internal set; }  public int BonusLevelIndex { get; internal set; }
//              public int StartBoostSeconds { get; internal set; }  public int StartShieldSeconds { get; internal set; }   (stock attached to a country round)
// GameDirector: public bool StartBonusLevel();  public bool InBonusLevel { get; }
// Runtime/UI: public sealed class BonusLevelHud : UiScreen { public BonusLevelHud(UiRoot root); public void OnSimEvent(SimEvent e); }      (sorting order 12)
//             public sealed class BonusSummaryScreen : UiScreen { public BonusSummaryScreen(UiRoot root); public void ShowHaul(BonusHaul haul, BonusReward reward, Action onNext); }   (order 30)
// Runtime/Actors/CollectibleView.cs: built, reset and ticked by ActorViews; draws the session's SimView.Collectibles
```

Agents of the implementation (the task split of section 5, regrouped): wave 1 = Core (T1 Core part + T2 + T3), Progress (T4),
Coin (T5); wave 2 = Session (T6 + T10), Flow (T7), Screens (T8), Field (T9); the lead compiles and tests in Unity after each wave.

---

## 9. Rework after the designer's playtest (2026-12-03): rule v2.7

The designer played the v2.6 bonus level and asked for a complete rework. This section OVERRIDES every earlier section
where they disagree (sections 1 to 8 describe v2.6, kept for history).

### 9.1 What changes

| Topic | v2.7 rule |
|---|---|
| Trigger | The bonus level is played ONLY right after the victory that earns it (the first win that makes `WonCount` a multiple of `WinsPerBonusLevel`). There is no pending level, no catch-up for earlier victories, and NO bonus level button on the country screen. A level that is skipped or left (pause MENU, app closed) is lost and pays nothing. |
| Field | "Infinite": no border is ever seen. The arena is a square big enough that the pawn cannot reach its edge during the level (`BonusLevelRules.ArenaHalfSizeFor(topSpeed)`); the human owns all of it (never trails, nothing can eliminate it) and gets no speed-raising skill in the level. No arena border, no country outline, no domain colour is visible: a dedicated animated ground covers everything. |
| Ground | Fun, colourful, a bit flashy, with colours that slowly shift, but never tiring or hard to read: coins and the pawn must always stand out. Procedural (shader), no art file. |
| Items | ONLY coins, a lot of them, everywhere, laid in patterns that invite routes (lines, arcs, rings, zigzags, clusters). No Boost or Shield pickup in the level any more. 30 s, ready gate as before. |
| Currency | A coin picked up is one "piece" (coin) of a NEW persistent currency, the wallet (`BonusLevelProgress.Coins`), distinct from the skill credits. Coins are never lost when unused. |
| Shop | Coins buy: 1 skill credit for `CoinsPerCredit` (20) coins; a speed pack (60 s of Boost at the start of the next country round) for 20 coins; an immunity pack (30 s of Shield at the start of the next country round) for 20 coins. Stock caps: 120 s of Boost, 60 s of Shield (a pack that would exceed the cap cannot be bought). |
| After the level | A post-level screen shows the coins just collected and the wallet, with the shop to spend them and a CONTINUER button (spending is optional). Then the skill tree when it is due or when a credit was bought, then the country screen. |
| Skill tree | The tree shows the wallet (coin icon and count) next to the credits, with a CONVERTIR button that opens the same shop (credits and the two packs). A pack bought there is applied at the start of the next country round, exactly like one bought after a bonus level. |
| Economy target | A strong run collects about 50 to 65 coins (about 3 credits); an average one 30 to 45. |
| Coin look | The 3D coin is now the look of the "piece": an all-gold coin (gold face, embossed star), clearly different from the skill credit icon of the tree (orange field, cyan ring), since both are shown side by side. |
| Campaign reset | Back to 0 wins: the wallet, the bought credits and the stock are cleared. |

### 9.2 Frozen names (v2.7)

Core:
```csharp
// Core/Skills/BonusLevelRules.cs (obsolete v2.6 members removed: CreditCoins, BoostPickups, ShieldPickups, CreditsPerCoin,
// BoostSecondsPerPickup, ShieldSecondsPerPickup, ArenaHalfSize, CornerRadius, MinSpacing, EndBeatSeconds, SecondsOf, CreditsOf)
public const int WinsPerBonusLevel = 2;
public const double Duration = 30.0, GateSeconds = 3.0, StartClear = 3.0;
public const int CoinsPerCredit = 20, SpeedPackCoins = 20, SpeedPackSeconds = 60, ShieldPackCoins = 20, ShieldPackSeconds = 30;
public const int BoostStockCap = 120, ShieldStockCap = 60;
public static bool IsDueAfterWin(int wonCountAfterTheWin, int winsPerLevel = WinsPerBonusLevel);   // wonCount > 0 && wonCount % winsPerLevel == 0
public static int LevelIndexFor(int wonCountAfterTheWin, int winsPerLevel = WinsPerBonusLevel);   // wonCount / winsPerLevel - 1
public static double ArenaHalfSizeFor(double topSpeed);      // topSpeed x Duration plus a slack, so the edge is out of reach
public static double ReachFor(double topSpeed);              // radius around the start where coins are laid
public static int AddToStock(int currentSeconds, int addedSeconds, int cap);
public static ulong LevelSeed(int levelIndex);
// Core/Sim/CollectibleLayout.cs
public static CollectibleSpec[] CoinField(ulong seed, Vec2d start, double reach);            // every item of kind Credit (= a coin)
public static CollectibleSpec[] CoinFieldForLevel(int levelIndex, double reach);             // start = (0, 0), seed = LevelSeed
// CollectibleKind keeps its three values (hash stability); only Credit (value 0, "a coin") is used by the level.
// CollectibleField: a spatial index so that thousands of items cost nothing per tick; results unchanged.
```

Runtime:
```csharp
// Runtime/Game/BonusLevelProgress.cs (save version 2; a version 1 save is migrated: its paid credits become BoughtCredits, its stock is kept)
public struct BonusHaul { public int LevelIndex; public int Coins; public int CoinsOnField; }
public enum BonusOffer { Credit = 0, SpeedPack = 1, ShieldPack = 2 }
public static class BonusLevelProgress
{
    public static event Action Changed;  public static string StorageKey { get; set; }  public static bool Detached { get; }
    public static int Coins { get; }                 // the wallet
    public static int BoughtCredits { get; }         // credits bought with coins; SkillProgress.Credits adds them (never CreditsEarned / BotCredits)
    public static int Credits { get; }               // = BoughtCredits (name kept for SkillProgress)
    public static int BoostStock { get; }  public static int ShieldStock { get; }  public static bool HasStock { get; }
    public static BonusHaul LastHaul { get; }
    public static bool DueAfterWin(int wonCountAfterTheWin);
    public static int LevelIndexFor(int wonCountAfterTheWin);
    public static int AddHaul(BonusHaul haul);       // adds the coins to the wallet, saves; returns the coins added
    public static int PriceOf(BonusOffer offer);
    public static bool CanBuy(BonusOffer offer);     // enough coins, and for a pack: the stock stays within its cap
    public static bool Buy(BonusOffer offer);        // pays, grants, saves, raises Changed
    public static void ConsumeStock();
    public static void SetStock(int boostSeconds, int shieldSeconds);  public static void SetCoins(int coins);   // tests and launch flags
    public static void Reset();
}
// Removed: BonusReward, Earned, Played, Pending, NextLevelIndex, TotalCredits, CompleteLevel.
// Runtime/Game/BonusLevelSession.cs: Create(int levelIndex), HaulOf(GameSession) keep their signatures.
// GameDirector: StartBonusLevel(bool force = false, bool treeDueAfter = false), InBonusLevel, InBonusSummary, LastBonusHaul, BonusTreeDue,
//               BonusLevelsEnabled; LastBonusReward removed.
// Runtime/UI: BonusLevelHud (unchanged signature); BonusSummaryScreen.ShowHaul(BonusHaul haul, Action onNext) is the post-level screen
//             (coins won, wallet, shop, CONTINUER); bool BoughtCreditSinceShown { get; } tells the flow whether a credit was bought there.
//             BonusShopPanel (new, reusable): the shop widget used by BonusSummaryScreen and by the CONVERTIR popup of SkillTreeScreen.
// Runtime/Render: BonusGround (new) + Resources/Shaders/BonusGround.shader: the animated ground of the bonus level.
```

Agents of the rework (exclusive file ownership): Core; Game (progress, session); Flow (director, results, country screen);
Screens (HUD, post-level screen, shop, skill tree); Ground (ground, coins on the field, coin look); Look and audio (pawn ring
removal, defeat sound, coin sounds).

### 9.3 Level kinds (designer, 2026-12-03, replaces the "coins everywhere" row of 9.1)

Coins are NOT spread all over the field. Each bonus level is built on one gameplay structure, and consecutive levels differ
(`BonusLevelKind { Race, Hunt, Mixed }`, `BonusLevelRules.KindOf(levelIndex)`,
`CollectibleLayout.CoinField(seed, start, reach, kind)`):

| Kind | Structure |
|---|---|
| Race | A few long coin lines leaving the start in different directions: straights, sweeping curves, zigzags, slaloms, spirals, coins closely spaced so that following the line precisely pays. Nothing between the lines. |
| Hunt | A mostly empty field with treasure caches (dense groups of 12 to 30 coins), a few poor spots, and thin breadcrumb trails that lead to the caches; the richest caches are the farthest. |
| Mixed | Race lines that lead to caches. |

The level stays endless (no border), items are still coins only, the ground and the economy target (strong run 50 to 65
coins, careless run about a third) are unchanged. A narrow-corridor level was considered and dropped: a line of coins guides
enough. The intro card names the kind and gives a one-line tip.

## 10. Three games in turn (2026-12-03): rule v2.11

The designer asked for bonus levels that are much more fun, built on different mechanics, and gave two of them: a maze seen
from far above with a treasure in its middle, and a runner in the spirit of endless runners (a path that speeds up, the
pawn steering left and right). Five ideas were weighed; three are built. This section OVERRIDES section 9.3 for the levels
the game plays; everything else of section 9 (trigger, wallet, shop, post-level screen, ground, coin look) is unchanged.

### 10.1 The five ideas

| Idea | Mechanic | Kept |
|---|---|---|
| Mad dash (runner) | A walled track running up the screen; the pawn speeds up all along and only steers left and right; coins in three lanes, blocks sticking out of the walls to steer around | Yes (designer's idea) |
| Maze | The whole maze on screen (strong zoom out); the treasure room in the middle, caches in the dead ends | Yes (designer's idea) |
| Round-up (loop) | The real rule of the game: draw a loop around coins and come home, everything enclosed is taken at once | Yes: the only level that plays the core mechanic |
| Coin rain | Coins that appear and vanish in timed waves around the pawn | No: needs timed items in the Core; closest to the open field of v2.7 |
| Comet | A golden comet to chase, dropping coins behind it | No: needs moving items in the Core, and one optimal route |

### 10.2 Rotation

`BonusLevelRules.ModeOf(levelIndex)`: Runner, Maze, Loop, Runner... (`BonusLevelMode`), so two consecutive levels never play
the same game. The open field of v2.7 (`BonusLevelMode.Field`, its Race / Hunt / Mixed structures) is kept in the code but
out of the rotation; `-bonusmode field|runner|maze|loop` (or `BonusLevelSession.ForcedMode` in tests) plays a given game.
`GameDirector` plays `BonusLevelSession.CreateForLevel(index)`.

### 10.3 The games

| | Runner ("COURSE FOLLE") | Maze ("LABYRINTHE") | Loop ("COUP DE FILET") |
|---|---|---|---|
| Core | `BonusTrack` | `BonusMaze` | `BonusLoopField` |
| Arena | The outline of the track (12 u wide, about 355 u long), a polygon; all of it the human's | The outline of the open space of a 7 x 11 maze (pitch 5 u, walls 1 u, 36 x 56 u), a polygon; all of it the human's | The classic rounded square, half size 24 u; neutral around the usual start disc |
| Length | 30 s | 40 s (`BonusLevelRules.MazeDuration`) | 30 s |
| Motion | Speed ramp x 1.15 to x 2.4 (`SimConfig.SpeedRampStart / End / Seconds`); heading kept within 55 degrees of straight ahead (`ExternalController.ConeAxis`) | The plain pawn; it slides along the walls | The plain pawn; it trails and captures as in a round |
| Coins | 19 segments of 1.5 s of run, 4 coins each (a lane run, a diagonal, a bump): 76 | A treasure of 22 in the room, 4 in every dead end, 1 in a corridor cell out of three: 80 to 105 | 4 clusters of 7, 6 clusters of 8, up to 6 loose coins: 82 at most |
| Obstacle | Blocks from a side wall across the lane the coins just left (6 in 10 gaps); a block holds the pawn, it never kills | The walls; the way to the room is 9 to 20 cells long (the seed is retried until it is) | None; crossing its own trail is always safe here |
| Pickup | By the head | By the head | By the head, and every coin lying on the human's domain (`SimConfig.CollectByDomain`) |
| Camera | 20 u across, x locked on the track, the pawn in the lower quarter (`BonusCamera.Runner`) | Fixed, the whole maze on screen (`BonusCamera.Fit`) | Follows the pawn, 30 u across (`BonusCamera.Wide`) |
| Look | The bonus ground plus the walls | The bonus ground plus the walls | The biome's own ground and paint (no bonus ground) |

Walls: `BonusGround` builds a wall map when the level starts (one channel, 4 texels per unit, the signed distance to the
arena outline within 2 u) and `BonusGround.shader` draws from it the walls (deep violet), a light line along their edge and
a soft shadow on the floor.

### 10.4 Core changes (none of them touches a round without them)

- `SimConfig.SpeedRampStart / SpeedRampEnd / SpeedRampSeconds`: a speed factor shared by every pawn, read at tick start;
  counted in the HeadGrace check. Seconds 0 (the default) = no ramp.
- `SimConfig.CollectByDomain`: after the head sweep, `CollectibleField.RunDomain` takes every item lying on a cell owned by
  a living player, only in a tick where the ownership grid changed.
- `ExternalController.ConeAxis / ConeHalfAngle`: the heading handed to the simulation is kept around an axis; `Desired`
  itself is never changed.

### 10.5 What was checked, and what was not

Checked: the Core tests (`BonusModesTests`: the three layouts over many seeds, a pilot on the track, the way to the
treasure walked in the simulation, the pickup by enclosure), the sessions (`BonusModeSessionTests`), and a PlayMode run of
each game with pictures (`BonusModeShotTests`, `TestResults/bonus_mode_*.png`).

Not checked: nobody has played them. The numbers above (speed ramp, cone, block frequency, maze size and time, cluster
sizes) are first values; the coin economy was sized for a strong run of 50 to 65 coins but only a perfect pilot was
measured on the runner (it takes nearly every coin). Not seen on a phone: the pawn is small in the maze view.

### 10.6 The hidden list of the bonus levels (country screen)

A design and test aid, asked by the designer on 2026-12-03. On the country screen, typing the word "bonus" on a keyboard
(`Keyboard.onTextInput`, case does not matter, a wrong letter starts the word over) opens a popup (`BonusLevelListDialog`)
with one button per bonus level: the three games of the rotation, then the three structures of the open field of rule
v2.7. A button plays that level at once (`GameDirector.StartBonusLevelOf(mode, levelIndex)`), on another field at every
play. The popup closes with FERMER, a tap outside, or Escape (which then leaves the country screen open). A level played
this way pays its coins to the wallet like any forced level (`-bonuslevel`). Test: `BonusLevelListTests` (PlayMode).

On a phone (no keyboard), added on 2026-12-04: holding the "Europe" title of the country screen for 0.8 s
(`UiHoldPress`, on the invisible tap target of the hidden reset) opens the same popup. It works with the mouse too. A
short tap still counts for the hidden reset (five taps); a hold does not, and releasing the finger over the popup neither
clicks the title nor closes the popup. Nothing on screen points at either way in.
