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
  biome of its own (the portrait drawn by `PearlView`). Since 2026-12-02 its DOMAIN takes the look and the palette of
  that biome too (`BiomeMixRenderer`, docs/powers_api.md); the ground around, the frame of the arena, the trails outside
  a domain, the effects and the sounds stay those of the round's biome.
- BORDER RIDE IS A SKILL (rule v2.3, designer request 2026-12-01): running along the border of the country speeds a
  participant up only when it owns the skill, in three steps up to x3 (`borderride-1` x1.5, `-2` x2, `-3` x3). In tree
  mode the rule `SimConfig.BorderRide` stays On (the mechanic) and each participant rides at its own
  `PlayerSkills.BorderRideFactor`; a participant without the skill never rides (it slides along the boundary as with
  the rule off, `Simulation.CanBorderRide`). The row of the skills page is disabled in tree mode. Bots draw the nodes
  like any other skill. With global rules (tree off) nothing changes: every player rides at the page's factor
  (`PlayerSkills.FromGlobal` copies `SimConfig.BorderRideFactor`), bit for bit as before. The nodes sit in the Clash
  branch because that quadrant is the one with room on a phone screen (the tree no longer fits 1080 x 1920 with them
  in Mobility); the screen also draws a tree that does not fit smaller, down to `SkillTreeScreen.MinFit` (0.8: a 16:9
  desktop window needs it; portrait phones show the compact tree of 2026-12-03 at 1, section 2.1), before it gets larger
  than the screen (`SkillTreeScreen.FitTree`).
- CREDITS BOUGHT WITH COINS (rule v2.7, 2026-12-03, `docs/CONTRACT.md` section 36): the coins collected in bonus levels (a separate currency, `BonusLevelProgress.Coins`) buy skill credits, 20 coins each (`BonusLevelProgress.Buy(BonusOffer.Credit)`, `BoughtCredits`), after a bonus level or with the CONVERTIR button of the tree. Like the ad credits they add to `SkillProgress.Credits` only, never to `CreditsEarned` or to the opponents' budget (`BotCredits`).
- BONUS CREDITS FROM ADS (2026-12-01, `docs/ADS.md`): a rewarded ad watched after a victory gives one bonus credit, once
  per conquered country (`SkillProgress.GrantBonus`, `BonusCredits`, saved under the skills key + `.bonus`). They add to
  `SkillProgress.Credits` only: `CreditsEarned` and the opponents' budget base `BotCredits` do not count them. Only
  countries still conquered count. A rewarded ad after a defeat lowers the bot difficulty of the next round
  (`AdRewards`, applied in `GameSession.RoundDifficulty`).
- SEVERED CAPTURE AND BRIDGE ARE SKILLS (rule v2.4, designer request 2026-12-02): `bridge-1` (4 credits) widens the bands
  its owner builds to a half width of 1 u (`PlayerSkills.BridgeHalfWidth`, read by `SimConfig.BandHalfWidthOf`: the band
  of its trail that keeps its domain whole and the band of its kill line; the others keep the round's 0.45 u), and
  `severed-1` (7 credits, needs `bridge-1`) gives its owner the pieces its capture cuts off a rival's domain
  (`PlayerSkills.SeveredCapture`, read by `SimConfig.SeveredToCutter`; without it the pieces turn neutral). In tree mode
  the round is played with `SeveredDomain = Neutral` and the default band whatever the page says, and both rows of
  the skills page are disabled (`PowerSettings.OverriddenByTree`). With global rules (tree off) nothing changes: the
  two fields keep their defaults, which mean "the round's rule". Bots draw both nodes like any other skill. In the
  runtime a piece severed to its cutter blinks 3 times over 0.9 s before the cutter's color sweeps over it
  (`DomainField.SeverBlinkSeconds`), in both modes. The tree names them "Conquête du terrain coupé" and "Pont élargi"
  (keys `skilltree.skill.<Id>.name` / `.desc`, read before the page's `power.<Id>` keys).
- Inertia is not in the tree and is off in tree mode. The base rules spark speed and conquest goal stay page settings
  in both modes. The round settings (round time, country size) left the skills page on 2026-12-02: they are rows of the
  Options panel (`PowerSettings.OnPage` is false for them; the country size is x2 by default).

## 2. The tree (source of truth: `Assets/Scripts/Core/Skills/SkillTree.cs`)

41 nodes, 194 credits, six branches (rule v2.8; 34 nodes, 157 credits before). The 46 countries give 138 credits, so the tree cannot be completed with the wins alone (bonus credits: one per rewarded ad after a victory; the bonus levels of docs/BONUS_LEVEL_PLAN.md are meant to add more). A node needs every node of `Requires`. Eleven nodes are purchasable from the start (the roots: conduction-1, bomb-1, awayspeed-1, propagation-1, spark-1, arc-1, borderride-1, shield-1, coalescence-1, selfcross-1, bridge-1).

| Branch | Skill (`SkillIds`) | Nodes: effect (cost) | Requires |
|---|---|---|---|
| Mobility | Conduction | conduction-1 x1.15 (3), -2 x1.30 (4), -3 x1.50 (6) | start |
| Mobility | BoostBonus | boost-1 every 30 s for 3 s (3); boost-duration-2 5 s (3), -3 8 s (5); boost-rate-2 every 20 s (3) | conduction-1 |
| Mobility | BombBonus (section 9) | bomb-1 every 30 s, radius 3 u (4); bomb-power-2 4.5 u (4), -3 6 u (6); bomb-rate-2 every 20 s (3) | start |
| Mobility | AwaySpeed ("Vitesse hors domaine", rule v2.8) | awayspeed-1 x1.2 outside one's domain (3), -2 x1.5 (5), -3 x1.8 (8) | start |
| Expansion | Propagation | propagation-1 1 ring / 10 s (5), -2 / 7 s (5), -3 / 5 s (6), propagation-rings-2 2 rings (9) | start (since 2026-12-03; it was coalescence-1) |
| Expansion | Spark ("Étincelle", rule v2.8) | spark-1 the spark runs at x4 its owner's speed (2), -2 x3 (4), -3 x2 (6), -4 x1.5 (9) | start |
| Clash | ArcReach | arc-1 x1.2 (3), -2 x1.5 (4), -3 x2.0 (6) | start |
| Clash | KillInheritance | inheritance-1 100 % (7) | arc-1 |
| Clash | KillSpeedBoost ("Élan") | killspeed-1 +10 % per kill, +30 % at most (4) | inheritance-1 |
| Clash | BorderRide | borderride-1 x1.5 along the border (3), -2 x2.0 (5), -3 x3.0 (8) | start |
| Protection | ShieldBonus | shield-1 every 30 s for 3 s (3); shield-duration-2 5 s (4), -3 7 s (5); shield-rate-2 every 20 s (3) | start |
| Protection | KillShield ("Sang-froid") | killshield-1 3 s (4), -2 5 s (5) | shield-1 and inheritance-1 |
| Consolidation | Coalescence | coalescence-1 holes under 8 u2 (3) | start |
| Tactics | SelfCross | selfcross-1 (3) | start |
| Tactics | Lasso | lasso-1 (7) | selfcross-1 |
| Tactics | BridgeBand ("Pont élargi") | bridge-1 half width 1 u (4) | start |
| Tactics | SeveredTerritory ("Conquête du terrain coupé"; constant `SkillIds.SeveredDomain`, id string kept for saved data) | severed-1 (7) | bridge-1 |

Credits per branch: Mobility 60, Expansion 46, Clash 40, Protection 24, Consolidation 3, Tactics 21.

Branch colors (`SkillTreeArt.BranchColor`): Mobility blue #42C9FF, Expansion green #44E7AE, Clash gold #FFC64B,
Protection violet #7F8CFF, Consolidation red #FF5468, Tactics orchid #E879F9.

### 2.1 The compact tree (designer request 2026-12-03)

- Coalescence left the Propagation chain for a branch of its own, `SkillBranch.Consolidation` (value 4, appended: the
  values of `SkillBranch` are never renumbered; a branch is not saved or hashed, only node ids are saved), red
  (#FF5468), drawn straight to the RIGHT of the core (`SkillTreeLayout.IsSideBranch`), name "Consolidation" in French
  and English (`skilltree.branch.Consolidation`). No node was deleted, no cost changed, same node ids: a saved purchase
  stays valid (the requirements only got looser, so `SkillProgress` sanitizing drops nothing; Coalescence is now
  refunded alone, Propagation no longer goes with it).
- Bots (`BotSkillDraw`): the favourite branch is still drawn among the four corner branches (`NextInt(4)`, same random
  stream), and the Consolidation node weighs like an Expansion node (`BotSkillDraw.Weight`: 4 for a bot that favours
  Expansion, as before). What changed in the odds: propagation-1 is a candidate from the first purchase (it needed
  coalescence-1), so purchase orders differ from before for most seeds; Coalescence stays drawable by every bot.
- Layout (`SkillTreeLayout`): the third Boost level (boost-duration-3) is drawn beside the second, to its right
  (`SkillTreeLayout.Beside`, turned up at most 40 degrees when the level spot is taken), not one ring above; each
  branch tries every direction, sideways slide and root order, every root takes the shortest stem its quadrant allows
  and the layout with the shortest longest stem wins, so the upper branches start close to the core like the lower ones
  (Mobility: bomb-1 215 units, conduction-1 425, was 499 for both); the right branches keep MinSpacing from the
  horizontal line, the corridor of Consolidation; the core height is retried 2 and 4 % higher or lower before the
  content grows. Default scale on a 1080 x 1920 phone: 0.81 before, 1.0 now (1080 x 2400: 0.83, now 1.0).
- Pan and zoom (`SkillTreeGestures`, `SkillTreeView`): one finger or the left mouse button drags the tree, a pinch or
  the wheel zooms (toward the fingers' middle or the cursor) between the scale where the whole tree fits and
  `SkillTreeView.CloseUpScale` (2); the pan keeps the tree on screen; a press that moves less than about 1.5 mm
  (`SkillTreeView.DragThreshold`) is a tap and opens the node's card, a pinch never does. The view is reset each time
  the screen opens. The header, the card, the tooltip and the popups never pan or zoom; no gesture acts while the card
  or a popup is open.

### 2.2 Spark, away speed and the Tactics branch (rule v2.8, designer request 2026-12-03)

- SPARK becomes a skill (`SkillIds.Spark`, `SkillParam.SparkSpeedFactor` -> `PlayerSkills.SparkSpeedFactor`): by default
  a participant has no spark at all and, in tree mode, the first cut of its exposed trail eliminates it at once. spark-1
  lights a powder trail: a spark runs up the cut trail at 4 times its owner's speed, then x3, x2 and x1.5 with the next
  levels. Prices 2, 4, 6, 9 (the first level is nearly indispensable, so cheap). The simulation rule, the bots'
  behaviour and the result texts belong to the Rules agent (contract section 37).
- AWAY SPEED (`SkillIds.AwaySpeed`, `SkillParam.AwaySpeedFactor` -> `PlayerSkills.AwaySpeedFactor`): the speed outside
  one's domain, the counterpart of Conduction (x1.15, x1.30, x1.50 at home for 3, 4, 6): x1.2, x1.5, x1.8 for 3, 5, 8,
  dearer because speed away from home shortens every exposed trip. The two never multiply (home or away).
- TACTICS (`SkillBranch.Tactics` = 5, appended; `SkillTree.BranchCount` = 6), "Tactique" / "Tactics", orchid #E879F9
  (hue 292: halfway between the violet of Protection, 235, and the red of Consolidation, 350, in the widest free gap of
  the wheel; as light as the other branch colors, so it reads on the dark background; the magenta of the paint
  palettes): the two short Expansion lines (selfcross-1 -> lasso-1, bridge-1 -> severed-1) moved to the LEFT of the
  core. Same ids, costs, requirements and skills: a saved purchase stays valid. Expansion keeps Propagation and gets the
  Spark; Mobility gets the Away speed.
- Bots: no node has a weight of its own (the human and the bots buy by the same rules); the Tactics nodes, like
  Coalescence, count as Expansion for a bot's favourite branch (`BotSkillDraw.Weight`), so bots keep the preferences
  they had. Share of bots that own the spark in a real round (budget base 3 credits per conquest, automatic difficulty,
  1200 draws): 18 % after 5 conquests, 50 % after 15, 85 % after 30 (`SkillTreeTests.Bots_GetTheSparkMoreOftenAsTheCampaignGoesOn`).
- Layout: the side branches are placed first (Consolidation at the right, Tactics at the left, centred
  `SkillTreeLayout.LeftDrop` below the horizontal line), the corner branches are laid out clear of them, the core moves
  toward the side with fewer nodes (`CoreShift`; the left holds 26 nodes, the right 15) and its height is retried up to
  8 % higher or lower. Default scale on 1080 x 1920: 0.93 (1.0 before rule v2.8); 1080 x 2400: 1.0. The search result
  is cached per tree area for the session (`SkillTreeScreen.FitTree`).
- Art: none yet for the seven new nodes. Expected files in `ArtHandoff/SkillTree/Icons/` then
  `Assets/Resources/SkillTree/Icons/`: spark-1 to spark-4, away-speed-1 to away-speed-3 (`SkillTreeArt.NodeIconFile`;
  `spark.png` and `away-speed.png` as skill icons are optional). Meanwhile the spark shows the drawing of the page's
  spark speed and the away speed a drawn placeholder (`SkillTreeArt.AwaySpeedSprite`).
- Node cards: no demo clip exists for the two skills (`PowerDemos/Spark`, `PowerDemos/AwaySpeed`); the card shows none
  until one is captured.

Without `selfcross-1` a participant that crosses its own exposed trail is eliminated (the classic rule of the genre).

## 3. Core data (written, compiled)

- `Core/Skills/PlayerSkills.cs`: the skills of one participant (`None`, `FromGlobal(config)`, `Has*` helpers).
- `Core/Skills/SkillTree.cs`: `Nodes`, `Find`, `PrerequisitesMet`, `CostOf`, `Resolve(owned) -> PlayerSkills`, `LevelOf`,
  `CreditsPerWin`, `BranchCount` (6), `SkillNode.BotUsable`.
- `Core/Skills/BotSkillDraw.cs`: `Draw(roundSeed, playerIndex, humanCreditsEarned)`, `Skills(...)`, `FavouriteBranch(...)`,
  `Weight(node, favourite)` (Consolidation and Tactics count as Expansion);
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
| Conduction | speed factor `HomeSpeedFactor` of THAT player on its own domain. The HeadGrace check uses the largest factor of any player. |
| ArcReach | the contact distance when a head cuts an ENEMY trail is the ATTACKER's (`Config.ContactRadiusOf(attacker)`). It never changes how the attacker itself is cut. |
| Coalescence | only for players with `HasCoalescence`, with their own hole area. |
| Propagation | each player with `HasPropagation` grows at multiples of ITS interval with ITS rings; at equal instants in ascending player index (keep today's order when every player has the same values). |
| KillInheritance | the killer's `InheritanceShare` (0 = the victim's domain stays neutral). The single-domain rule keeps its current trigger. |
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
- The core emblem in the centre, six colored branches (four toward the corners, Consolidation to the right, Tactics to the left), one round
  node per `SkillNode` laid out from the tree structure (not from fixed pixel positions), connectors between a node and
  its prerequisites, the credits available always visible. Pan and zoom: section 2.1.
- Node states: owned (bright, branch color), available (normal; highlighted when affordable), locked (greyed). Every node
  can be tapped in every state.
- A tap opens a card: the skill name, its description in the current language, the level's values, the demo video of
  that skill when one exists (as the info button of the skills page does), a Buy button with the cost (enabled only when
  `SkillProgress.CanBuy(node)`) and a Close button. Buying updates credits, nodes and connectors at once.
- The "Refund all" button ("Tout rembourser", with a confirmation) calls `SkillProgress.Refund()`.
- Tooltip (2026-12-02): when the pointer stays 0.5 s on a node (a mouse hovering it, or a finger held on it; `UiHover`
  on the node's tap area), a pill above the node shows the name of its skill only (`SkillTreeFormat.SkillName`, the same
  name for every level of a skill). It goes below the node when there is no room above, stays inside the safe area,
  leaves with the pointer, and never shows while the card or a confirmation is open.
- Refund of ONE node (2026-12-02): on the card of an owned node the Buy button is a Refund button showing the node's
  cost. `SkillProgress.RefundSet(node)` is the node plus every owned node that needs it, directly or through other
  owned nodes (prerequisites of another branch included). When the set is the node alone it is refunded at once and the
  card closes; otherwise `SkillTreeRefundDialog` opens over the card, lists the set with each cost, and offers Cancel
  (back to the card) and Refund with the total (`SkillProgress.Refund(node)`, then the dialog and the card both close).
- Art: copy what is used from `ArtHandoff/SkillTree/` into `Assets/Resources/SkillTree/` (icons trimmed to their drawing
  and resized to 512 px squares, imported with the settings of the other icons' `.meta`). A missing icon must fall back
  to a drawn placeholder, never to an exception. A node may show a picture of its own instead of its skill's
  (`SkillTreeArt.NodeIconFile`, 2026-12-03): borderride-1/2/3 `border-speed-1/2/3`; bomb-1 `bomb`; bomb-power-2
  `bomb-blast-2`; bomb-power-3 `bomb-blast-3`; bomb-rate-2 `bomb` drawn twice ("more bombs", `NodeIconCopies`).
  Skill icons: SeveredTerritory `severed-capture` (severed-1), BridgeBand `bridge-band` (bridge-1). `bomb-blast-1` is
  shipped but not used by a node yet.

## 8. Rules for every agent

- Code, comments and documentation in English. Never the long dash character in any text.
- Stay inside your files (listed in your brief). Do not run Unity, tests or builds. Core agents may compile with
  `dotnet build tools/CoreTests/PainterIO.Core.csproj --artifacts-path <your own scratch folder>`.
- No commit, no git fetch or pull.

## 9. Bomb bonus (rule v2.5, designer request 2026-12-02)

A third field bonus, as in Paper.io 2: a bomb lies on the field; the head that reaches it sets it off. A circle grows
from the bomb, every rival inside it is eliminated and the disc joins the picker's domain.

### 9.1 Tree and data (written, compiled: do not change the names)

- `BonusType.Bomb = 2`, `BonusTypes.Count = 3`. `SimConfig.BombBonus` (`BonusSpec`: `Enabled`, `SpawnInterval`; `Duration`
  unused), `SimConfig.BombRadius` (default `TraitDefaults.BombRadius` = 3 u), `SimConfig.BonusOf(Bomb)`,
  `BonusesEnabled` counts it. Disabled by default: every earlier simulation is bit-identical (the Bomb slot is hashed
  only when it is enabled).
- `PlayerSkills.BombRadius` (0 = cannot pick a bomb up), `BombSpawnInterval`, `HasBomb`; `FromGlobal` reads the config.
  `TraitRegistry.ApplySkills` summarises them into `cfg.BombBonus` and `cfg.BombRadius` (the largest).
- `Simulation.CanPickBonus(i, Bomb)`, `Simulation.BombRadiusOf(i)`, `SimView.BombBonus`, `SimView.BombRadiusOf(i)`,
  `SimView.BonusOnField(Bomb)`, `SimView.CanPickBonus(i, Bomb)`. The per-type arrays of the Simulation have 3 slots.
- `SimEventType.BombExploded` (after the `BonusPicked` of the bomb, `Other = 2`): `Player` = the picker, `Point` = the
  bomb position, `Value` = the radius, `Cells` = the cells that became the picker's (ascending, may be empty).
  `EliminationCause.Bomb` (`Other` = the picker).
- Tree: skill `SkillIds.BombBonus` ("BombBonus"), a SHARED skill like Boost and Shield (`SkillTree.IsShared`,
  `CopyShared`): what the human owns puts bombs on the field for everyone, with the same radius for whoever picks one
  up; a bot never buys the nodes. Mobility branch, a root of its own beside the Boost (the quadrant where the tree still fits a phone screen with it; drawn at 1.0 since the compact tree of section 2.1): `bomb-1` (4 credits: one bomb every 30 s, radius 3 u),
  `bomb-power-2` (4: radius 4.5 u), `bomb-power-3` (6: radius 6 u), `bomb-rate-2` (3: every 20 s). The tree is now
  34 nodes, 157 credits. `SkillParam.BombRadius`, `SkillParam.BombSpawnInterval`.

### 9.2 Simulation (agent core-sim)

- Spawn, expiry, pickup test: exactly as Boost and Shield (`BonusSpawner`, `EventResolver` `Kind.BonusPickup`), for the
  three types (a new bonus keeps `MinBonusSeparation` from every other bonus on the field). First spawn at
  `BombBonus.SpawnInterval`, then that long after a pickup or an expiry. Only a player that can pick it up does
  (`CanPickBonus`); with global rules every player.
- The explosion, at the pickup instant t, centre C = the bomb position, radius R = `BombRadiusOf(picker)`:
  1. `BonusPicked` (Other = 2) is raised, the bomb leaves the field, its spawn timer restarts.
  2. Victims: every OTHER alive player whose head is within R of C at that instant, in ascending index. A player whose
     shield is active (the trail invincibility of KillShield or of the Shield bonus) survives. Each victim is
     eliminated with `EliminationCause.Bomb`, `Other` = the picker, through the engine's normal elimination path (the
     picker counts the kill; whatever kill rewards that path gives for a kill without a spark are kept; no bridge band).
  3. Capture: every cell of the arena whose centre is within R of C (not Void, and rim safe like a band cell,
     `RimSafe`) that is not the picker's becomes the picker's, whoever owned it. It is a capture of the picker: the
     living players that lose cells are judged by the severed domain rule (the anchors read before the write), a
     home player whose cell was taken exits (`DomainStolen` + `Exit`, Other = the picker), a player left without
     any cell is eliminated (`DomainLost`, Other = the picker), as `ApplyBand` does for a band.
  4. The picker's domain stays whole. Bonuses spawn on neutral ground, so the picker is nearly always out on a trail.
     When it is out and its exit was not cut (`ExitWasCut` false): the band of its trail from its exit point to its
     head (`InheritanceBridge.BandCells`, half width `SimConfig.BandHalfWidthOf(picker)`, rim safe) is part of the
     capture, its trail is cleared, any pocket is dropped, and it is home again (the bomb closed its excursion; an
     unused per-exit lasso charge is discarded as at a return). When its exit was cut: no band, the trail and the
     chase go on. Then, with `SingleDomain` on, the picker keeps one domain as after a return: the piece of its anchor
     (the rule v1.5 anchor read before the write) and the rest is severed (neutral).
  5. `BombExploded` is raised right after `BonusPicked`, with every cell that became the picker's (disc and band).
     Events of steps 2 to 4 follow it.
- Determinism: same seed, same result at 30, 60 and 144 Hz for a scripted pickup; no effect on a round without bombs.
- Tests in `Assets/Tests/EditMode/Core/BombBonusTests.cs` (names start with `V25_`), run with the dotnet fast loop.

### 9.3 Bots (agent core-bots)

A bot picks a bomb up when it can (`CanPickBonus`), like the other bonuses, and wants it more the more rival heads or
rival domain lie within its radius of the bomb. A bot that stands within the radius of a bomb a rival can reach before it
moves away when that costs little. Difficulty: the weakest bots ignore pickups as today (`traits.UseBonuses`).

### 9.4 Runtime rules and texts (agent runtime-rules)

- Skills page: a row `PowerIds.BombBonus` ("BombBonus") in the field bonuses group, with a switch (on by default, like
  Boost and Shield) and two values: the spawn interval (as the other bonuses) and the radius (2 to 8 u, step 0.5,
  default 3). `ResolvedPowers` carries it into the config; in tree mode it is off in the config (each participant has
  the human's values through `SkillTree.CopyShared`) and the row is disabled like its group.
- Texts in French and English: the name "Bombe" / "Bomb", a description, the help text of the page, the labels and
  formats of the two tree values, the elimination by a bomb where the game names the cause of an elimination.
- Icons: a drawn icon for the page (`TraitIcons`) and the tree falls back to it (no art delivered yet).
- `GameSession.Describe` names the bomb values of a participant.

### 9.5 Runtime effects (agent runtime-fx)

- The bomb on the field: a look of its own, readable at a glance as a bomb, blinking before it vanishes like the others.
- The explosion on `BombExploded`: concentric circles that grow from the bomb to the radius in about half a second,
  a flash, a sound made by the synthesizer, a haptic pulse when the human is the picker or a victim.
- The domain: the captured cells take the picker's color as the circle passes over them (a wave from the centre in
  `DomainField`, lasting as long as the circle grows), not at once.
