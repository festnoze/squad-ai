# Skill tree contract (rule v2.1)

Audience: the agents that implement the skill tree. This file and the code it names are binding; where an older document
disagrees (docs/europe/skill-tree.json, ArtHandoff/SkillTree/HANDOFF.md, docs/powers_api.md), this one wins.

## 1. What the designer decided (2026-12-01)

- "Powers" are renamed "skills" ("compétences" in French) in every text the player sees. Code identifiers keep their
  names (`PowerSettings`, `PowerIds`, ...): no mass rename of classes.
- A new option "Skill tree" ("Arbre de compétences"), ON by default, is the first row of the skills page. When it is on,
  the power switches of the page (biome powers, field bonuses, lasso, safe self-crossing) are ignored and shown disabled:
  each participant plays the skills of ITS OWN tree. When it is off, the page works as before (same rules for everyone).
- The human earns `SkillTree.CreditsPerWin` (3) credits per FIRST win on a country and buys nodes in the tree, at any
  time (a button on the home screen opens the tree; it also opens after every victory). A refund button gives every
  credit back.
- Each opponent has skills of its own: a draw in the same tree with a budget of 60 to 100 percent of the credits the
  human has EARNED, in a direction of its own (`BotSkillDraw`). So opponents get stronger as the human progresses
  (see also the automatic difficulty below; in a real round the share of the budget follows the bot difficulty, see
  "budget share by difficulty" below).
- SHARED skills (designer rule, same day): the two field bonuses (BoostBonus, ShieldBonus). What the HUMAN owns puts the
  bonus on the field for EVERYONE: same spawn interval and same duration for whoever picks it up, human or bot. A bot
  never buys these nodes (`SkillTree.IsShared`), and its budget base is the human's earned credits MINUS what the human
  spent on them (`SkillProgress.BotCredits`). In the runtime, every participant's `PlayerSkills` carries the human's four
  bonus values (`SkillTree.CopyShared`, or `BotSkillDraw.Skills(seed, index, SkillProgress.BotCredits, humanSkills)`), so
  the per-player simulation rule ("only a player that has the bonus picks it up") makes it a bonus for all. For a bot, a
  prerequisite that is a shared node counts as met (KillShield behind `shield-1` stays reachable).
- AUTOMATIC DIFFICULTY (rule v2.2, designer request): while the skill tree is on, the bot difficulty is not the page's
  percentage but follows the campaign: `SkillProgress.AutoDifficulty` = conquered countries / (countries - 1), so 0 % on
  the first country and 100 % on the last (about 2.2 % per conquest). `PowerSettings.BotDifficulty()` returns it
  (`-aidiff` still wins), and the page shows the difficulty row disabled with the automatic value. Tree off: the saved
  percentage, the same in every round, as before.
- BUDGET SHARE BY DIFFICULTY (bot difficulty rework, 2026-12-01, `docs/BOT_AI_V2.md` section 16): in a REAL round the
  share of the budget base (`SkillProgress.BotCredits`) a bot may spend is no longer 60 to 100 percent whatever the
  difficulty: it follows the round's bot difficulty d, from 25 to 45 percent at d = 0 up to 80 to 100 percent at d = 1
  (`AiDifficulty.SkillShareMin` / `SkillShareMax`, linear between the columns 0, 25, 50, 75 and 100 percent: 25-45,
  40-60, 55-80, 70-95, 80-100). Each bot keeps its own position inside that band (a draw from the round seed and its
  index, `BotSkillDraw.BudgetShare`), so the opponents of a round still differ; the share never exceeds 100 percent (a
  bot never owns more than the human could) and a bot still never buys the shared Boost and Shield nodes. The bot buys
  along a purchase order of its own that does not depend on the budget (`BotSkillDraw.PurchaseOrder`, favourite branch
  4 times more likely) and stops at the first node it cannot afford, so at the same seed a higher difficulty always
  owns a SUPERSET of the nodes of a lower one (what is left under the price of that node is not spent: about 86
  percent of the budget base is spent on average at d = 1, 32 percent at d = 0). The runtime calls
  `BotSkillDraw.Skills(seed, index, SkillProgress.BotCredits, humanSkills, difficulty)` from `GameSession.TreeSkills`
  with `GameSession.RoundDifficulty`; the attract match keeps the overload without a difficulty (60 to 100 percent, the
  budget spent to the last affordable node), so its look does not change.
- A new option "Biome mix" ("Mélange de biomes"), OFF by default, not a skill: each opponent shows the CHARACTER of a
  biome of its own (the portrait drawn by `PearlView`). The territory material, the decor, the sounds and the palette
  stay those of the round's biome.
- BORDER RIDE IS A SKILL (rule v2.3, designer request 2026-12-01): running along the border of the country speeds a
  participant up only when it owns the skill, in three steps up to x3 (`borderride-1` x1.5, `-2` x2, `-3` x3). In tree
  mode the rule `SimConfig.BorderRide` stays On (the mechanic) and each participant rides at its own
  `PlayerSkills.BorderRideFactor`; a participant without the skill never rides (it slides along the boundary as with
  the rule off, `Simulation.CanBorderRide`). The row of the skills page is disabled in tree mode. Bots draw the nodes
  like any other skill. With global rules (tree off) nothing changes: every player rides at the page's factor
  (`PlayerSkills.FromGlobal` copies `SimConfig.BorderRideFactor`), bit for bit as before. The nodes sit in the Clash
  branch because that quadrant is the one with room on a phone screen (the tree no longer fits 1080 x 1920 with them
  in Mobility); the screen also draws a tree that does not fit smaller, down to 0.8, before it scrolls
  (`SkillTreeScreen.FitTree`).
- Inertia is not in the tree and is off in tree mode. The base rules (spark speed, severed territory, bridge band,
  conquest goal) and the round rows stay page settings in both modes.

## 2. The tree (source of truth: `Assets/Scripts/Core/Skills/SkillTree.cs`)

28 nodes, 129 credits (the tree completes at the 43rd of the 46 countries). A node needs every node of `Requires`. Six nodes are purchasable from the start.

| Branch | Skill (`SkillIds`) | Nodes: effect (cost) | Requires |
|---|---|---|---|
| Mobility | Conduction | conduction-1 x1.15 (3), -2 x1.30 (4), -3 x1.50 (6) | start |
| Mobility | BoostBonus | boost-1 every 30 s for 3 s (3); boost-duration-2 5 s (3), -3 8 s (5); boost-rate-2 every 20 s (3) | conduction-1 |
| Expansion | Coalescence | coalescence-1 holes under 8 u2 (3) | start |
| Expansion | Propagation | propagation-1 1 ring / 10 s (5), -2 / 7 s (5), -3 / 5 s (6), propagation-rings-2 2 rings (9) | coalescence-1 |
| Expansion | SelfCross | selfcross-1 (3) | start |
| Expansion | Lasso | lasso-1 (7) | selfcross-1 |
| Clash | ArcReach | arc-1 x1.2 (3), -2 x1.5 (4), -3 x2.0 (6) | start |
| Clash | KillInheritance | inheritance-1 100 % (7) | arc-1 |
| Clash | KillSpeedBoost ("Élan") | killspeed-1 +10 % per kill, +30 % at most (4) | inheritance-1 |
| Clash | BorderRide | borderride-1 x1.5 along the border (3), -2 x2.0 (5), -3 x3.0 (8) | start |
| Protection | ShieldBonus | shield-1 every 30 s for 3 s (3); shield-duration-2 5 s (4), -3 7 s (5); shield-rate-2 every 20 s (3) | start |
| Protection | KillShield ("Sang-froid") | killshield-1 3 s (4), -2 5 s (5) | shield-1 and inheritance-1 |

Without `selfcross-1` a participant that crosses its own exposed trail is eliminated (the classic rule of the genre).

## 3. Core data (written, compiled)

- `Core/Skills/PlayerSkills.cs`: the skills of one participant (`None`, `FromGlobal(config)`, `Has*` helpers).
- `Core/Skills/SkillTree.cs`: `Nodes`, `Find`, `PrerequisitesMet`, `CostOf`, `Resolve(owned) -> PlayerSkills`, `LevelOf`,
  `CreditsPerWin`, `SkillNode.BotUsable`.
- `Core/Skills/BotSkillDraw.cs`: `Draw(roundSeed, playerIndex, humanCreditsEarned)`, `Skills(...)`, `FavouriteBranch(...)`;
  with a bot difficulty (real rounds): `BudgetShare(seed, index, d)`, `Budget(seed, index, botCredits, d)`,
  `PurchaseOrder(seed, index)`, `Draw(seed, index, botCredits, d)`, `Skills(seed, index, botCredits, human, d)`.
- `SimConfig.Skills` (`PlayerSkills[]`, null by default), `SkillsOf(i)`, `ContactRadiusOf(i)`, `HomeSpeedFactorOf(i)`;
  `Clone()` deep-copies it.

## 4. Simulation semantics (agent core-sim)

Rule: `SimConfig.Skills == null` must stay BIT-IDENTICAL to the simulation before this change (attract match, tests,
tree mode off, pinned hashes). Recommended shape: one code path. The Simulation constructor fills `Config.Skills` when it
is null with `PlayerSkills.FromGlobal(Config)` for every player (after `TraitRegistry.ApplyConfig` and the existing
"no self-cross, no lasso" line), throws when a supplied array has another length than the player count, and from then on
every skill reads `Config.Skills[player]`. With identical entries the result must equal the old global behaviour.

When the caller supplied `Skills`, the per-player values replace the global ones: the Conduction, Coalescence,
Propagation, ArcReach, KillInheritance, KillSpeedBoost and KillShield entries of `Config.Traits` and the fields
`ContactScale`, `SelfCrossAllowed`, `LassoEnabled`, `BoostBonus`, `ShieldBonus` are ignored (the behaviour traits to
attach are those at least one player needs). Inertia, SparkSpeed, ScorchedEarth, RingInterval stay global traits.

Per skill:

| Skill | Per-player meaning |
|---|---|
| Conduction | speed factor `HomeSpeedFactor` of THAT player on its own land. The HeadGrace check uses the largest factor of any player. |
| ArcReach | the contact distance when a head cuts an ENEMY trail is the ATTACKER's (`Config.ContactRadiusOf(attacker)`). It never changes how the attacker itself is cut. |
| Coalescence | only for players with `HasCoalescence`, with their own hole area. |
| Propagation | each player with `HasPropagation` grows at multiples of ITS interval with ITS rings; at equal instants in ascending player index (keep today's order when every player has the same values). |
| KillInheritance | the killer's `InheritanceShare` (0 = the victim's land stays neutral). The single-domain rule keeps its current trigger. |
| KillSpeedBoost, KillShield | the killer's values. |
| SelfCross | a player without it is eliminated when it crosses its own exposed trail (today's `SelfCrossAllowed == false` behaviour, per player). |
| Lasso | only for players with `HasLasso`; `LassoMode` stays a global field. |
| Boost / Shield bonus | the bonus of a type exists in the round when at least one player has it (`HasBoost` / `HasShield`); its spawn interval is the smallest positive interval asked by those players; ONLY a player that has it picks it up (another head passes over it and nothing happens); the effect lasts the PICKER's duration. |

`SimView` gets what the bots and the runtime need per player (for example `SkillsOf(index)`); keep the existing global
members compiling (`HomeSpeed` and the like may answer for the round's largest or the human's value, document which).

## 5. Bots (agent core-bots)

The V2 brain (`Core/Ai/*`) is the game's brain; `Core/Bots/BotController.cs` (legacy, "-bots legacy") only has to compile
and stay sane. Every bot reads ITS OWN skills from `view.Config.Skills[myIndex]` (never null in a Simulation) for its own
speed, reach, kill rewards, lasso, self-crossing and bonus pickups (never chase a bonus it cannot pick up), and each
ENEMY's own values when it estimates a threat (`Config.ContactRadiusOf(enemy)`, the enemy's home speed, its shield).
A bot without `SelfCross` must never cross its own exposed trail. The agent decides, by reading the AI, which nodes a bot
cannot exploit and marks them with `HumanOnly(...)` in `SkillTree.cs` (the only edit allowed outside its files).

## 6. Runtime (agent runtime-game)

- `Runtime/Game/SkillProgress.cs` (written): `TreeOn`, `BiomeMixOn`, `CreditsEarned`, `CreditsSpent`, `Credits`, `Owns`,
  `StateOf`, `CanBuy`, `Buy`, `Refund`, `LevelOf`, `HumanSkills()`, `OwnedIds`, `Changed`. Credits are derived from the
  campaign (3 x conquered countries), nothing to award.
- Tree mode on: `GameSession.RoundConfig` / `CreateRound` build `config.Skills` (human: `SkillProgress.HumanSkills()`;
  each bot: `BotSkillDraw.Skills(seed, index, SkillProgress.BotCredits, humanSkills)`, which also copies the human's
  shared bonus values; in the attract match every player is drawn this way), `config.Traits` carries no skill trait and
  no Inertia, `LassoMode.PerExit`. The attract match also plays drawn skills (every player a bot). Tree mode off:
  unchanged (`Skills` stays null).
- Runtime readers of the global values (trait FX, HUD, tutorial, toasts, `LassoOn`, contact radius visuals, bonus
  pickups) must read the per-player value of the player they show.
- Skills page: the two option rows, the disabled look of the ignored rows in tree mode, the rename to skills in French
  and English, name and description texts of `KillSpeedBoost` ("Élan" / "Momentum") and `KillShield` ("Sang-froid" /
  "Cold blood") under the keys `power.<Id>.name` and `power.<Id>.desc`.
- Biome mix: `GameSession` exposes the character biome of each player (the round's biome for the human and when the
  option is off; a seeded draw among the three biomes for each bot when on); `PearlView` uses it for the portrait, the
  face and the recolor rules.

## 7. Screen (agent ui-tree)

- A full screen `SkillTreeScreen`, opened from a new home screen button and after every counted victory (before going back
  to the country screen), responsive (portrait phones first, any aspect), built in code like the other screens (`UiKit`).
- The core emblem in the centre, four colored branches, one round node per `SkillNode` laid out from the tree structure
  (not from fixed pixel positions), connectors between a node and its prerequisites, the credits available always visible.
- Node states: owned (bright, branch color), available (normal; highlighted when affordable), locked (greyed). Every node
  can be tapped in every state.
- A tap opens a card: the skill name, its description in the current language, the level's values, the demo video of
  that skill when one exists (as the info button of the skills page does), a Buy button with the cost (enabled only when
  `SkillProgress.CanBuy(node)`) and a Close button. Buying updates credits, nodes and connectors at once.
- A refund button (with a confirmation) calls `SkillProgress.Refund()`.
- Art: copy what is used from `ArtHandoff/SkillTree/` into `Assets/Resources/SkillTree/`. A missing icon must fall back
  to a drawn placeholder, never to an exception: new icons will be delivered later.

## 8. Rules for every agent

- Code, comments and documentation in English. Never the long dash character in any text.
- Stay inside your files (listed in your brief). Do not run Unity, tests or builds. Core agents may compile with
  `dotnet build tools/CoreTests/PainterIO.Core.csproj --artifacts-path <your own scratch folder>`.
- No commit, no git fetch or pull.
