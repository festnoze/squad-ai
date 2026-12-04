# Skill tree contract (rule v2.1, evolving skills since rule v2.13)

Audience: the agents that implement the skill tree. This file and the code it names are binding; where an older document
disagrees (docs/europe/skill-tree.json, ArtHandoff/SkillTree/HANDOFF.md, docs/powers_api.md), this one wins.

## 1. What the designer decided (2026-12-01)

Rule v2.13 (2026-12-04, [EVOLVING_SKILLS.md](EVOLVING_SKILLS.md)) replaced the one node per level lines with EVOLVING
nodes bought again and again: the node ids, costs and values quoted in this section and in sections 2.1 to 2.9 are those
of their time (the old ids convert on load, section 2). Sections 2, 3, 5 and 6 describe the model as it is now; section
2.10 the layout of the 19 node tree and section 7 the screen as it is now (the level badge, the crown of the evolving
nodes, the picture by level, the line "current -> next", the card's separate refund button). In this section, read
"node" as "level of a node" where it speaks of buying (a purchase buys one level) and "the refund button" as the card's
refund of one level.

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
  prerequisite that is a shared node counts as met (KillShield behind `shield-1` stayed reachable; since rule v2.10 no node outside the Bonus branch needs a shared node).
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

Rule v2.13 (evolving skills, the full specification is [EVOLVING_SKILLS.md](EVOLVING_SKILLS.md)): 19 nodes, seven
branches. 15 EVOLVING nodes have a level from 0 (not bought) upward: each purchase raises the level by one for the same
cost (the cost of its first level), and each value the node sets follows a law of the level. Designer decision
2026-12-04: no safety stop unless the simulation imposes one; six evolving nodes have a stop ("MAX"), the nine others
`SkillTree.NoStop` (999, a technical ceiling no campaign reaches; `SkillNode.HasStop` is false for them). 4 UNIQUE nodes
are bought once. A prerequisite is met when the required node has level 1 or more. There is no total cost of the tree
any more. The 46 countries give 138 credits (bonus credits: one per rewarded ad after a victory, and the credits bought
with the coins of the bonus levels). Eleven nodes are purchasable from the start (conduction, awayspeed, propagation,
spark, arc, borderride, bonus, killshield, coalescence, selfcross-1, bridge).

| Branch | Node id | Skill (`SkillIds`) | Law of level n (n = 1, 2, 3, 4) | Cost per level | Stop | Requires |
|---|---|---|---|---|---|---|
| Mobility | `conduction` | Conduction ("Vitesse interne") | x(1 + 0.2 n): x1.2, x1.4, x1.6, x1.8 | 3 | 10 (x3) | start |
| Mobility | `awayspeed` | AwaySpeed ("Vitesse externe") | x(1 + 0.2 n) outside one's domain | 3 | 10 (x3) | start |
| Expansion | `propagation` | Propagation | one wave every 10 / (1 + 0.4 (n - 1)) s: 10, 7.1, 5.6, 4.5 s; one ring | 5 | none | start |
| Expansion | `propagation-rings` | Propagation (same name and icon) | 1 + n rings per wave: 2, 3, 4, 5 | 9 | 20 (21 rings, technical) | propagation |
| Expansion | `spark` | Spark ("Étincelle") | the spark runs at x(1 + 3 / n) its owner's speed: x4, x2.5, x2, x1.75 | 2 | none | start |
| Clash | `arc` | ArcReach | x(1 + 0.25 n): x1.25, x1.5, x1.75, x2 | 3 | none | start |
| Clash | `inheritance-1` (unique) | KillInheritance | 100 % | 7 | 1 | arc |
| Clash | `killspeed` | KillSpeedBoost ("Élan") | +10 % per kill, ceiling +30 n %: +30, +60, +90, +120 % | 4 | 5 (+150 %) | inheritance-1 |
| Clash | `borderride` | BorderRide | x(1 + 0.5 n) along the border: x1.5, x2, x2.5, x3 | 3 | 8 (x5) | start |
| Bonus | `bonus` | FieldBonus ("Bonus") | level 1: the three bonuses appear (speed 3 s, shield 3 s, bomb radius 3 u); every bonus every 30 / (1 + 0.5 (n - 1)) s: 30, 20, 15, 12 s | 6 | none | start |
| Bonus | `boost-duration` | BoostBonus ("Bonus de vitesse") | 3 + 2 n s: 5, 7, 9, 11 s | 3 | none | bonus |
| Bonus | `shield-duration` | ShieldBonus ("Bonus bouclier") | 3 + 2 n s | 4 | none | bonus |
| Bonus | `bomb-power` | BombBonus ("Bonus bombe", section 9) | radius 3 + 1.5 n u: 4.5, 6, 7.5, 9 u | 4 | none | bonus |
| Protection | `killshield` | KillShield ("Sang-froid") | 1 + 2 n s: 3, 5, 7, 9 s | 4 | none | start |
| Consolidation | `coalescence` | Coalescence | holes under 8 n u2: 8, 16, 24, 32 u2 | 3 | none | start |
| Tactics | `selfcross-1` (unique) | SelfCross | on | 3 | 1 | start |
| Tactics | `lasso-1` (unique) | Lasso | on | 7 | 1 | selfcross-1 |
| Tactics | `bridge` | BridgeBand ("Pont élargi") | half width 0.5 + 0.5 n u: 1, 1.5, 2, 2.5 u | 4 | 20 (10.5 u, technical) | start |
| Tactics | `severed-1` (unique) | SeveredTerritory ("Conquête du terrain coupé"; constant `SkillIds.SeveredDomain`) | on | 7 | 1 | bridge |

The laws are a closed set, data of the table (`SkillLawKind`: Constant, Linear a + b n, Interval a / (1 + b (n - 1)),
Approach a + b / n). The stops that remain are the ones the simulation imposes (EVOLVING_SKILLS section 4): the speed
guard (conduction, awayspeed, killspeed: x3 x (1 + 1.5) x 1.3 (Boost) = 9.75 stays under `PowerSettings.MaxSpeedProduct`
(9.8) and the Simulation's HeadGrace check, one more level of any of them would not), the border ride (lowered per player
by `ResolvedPowers.CapSpeedFor` on top of that product, so a level beyond x5 would buy nothing), and two TECHNICAL stops
on the cost of one tick (`SkillTree.PropagationRingsStop` 20: the cost of a growth grows with the rings; `SkillTree
.BridgeStop` 20: the cost of a band grows with the square of its half width). The nine other evolving nodes have no stop
(`SkillTree.NoStop`): checked up to it, nothing loops, floods or fails validation.

- Buying (`SkillProgress.Buy`): prerequisites met, level under the stop, one level's cost within the credits; the level
  goes up by one. Credits spent = the sum over the nodes of level x cost (`SkillTree.CostOf`).
- Refund from a node (`SkillProgress.Refund(node)`): ONE level back, same cost back. Taking a node back to level 0 also
  refunds every owned node that needs it, all its levels (`RefundSet`, `RefundCredits`, `RefundValue`). The global refund
  (`SkillProgress.Refund()`) is unchanged.
- Save: PlayerPrefs key `pio.skills.owned` (unchanged), entries `nodeId:level` sorted and comma separated
  (`SkillProgress.Serialize`). A save of the old format (the owned node ids of rule v2.12) is converted on load by
  `SkillTree.ConvertOldIds` (EVOLVING_SKILLS section 5: each node gets the highest owned level of its old ids; the older
  ids `boost-1`, `shield-1`, `bomb-1`, `boost-rate-2`, `shield-rate-2`, `bomb-rate-2` map to `bonus-1` / `bonus-rate-2`
  first) and written back in the new format (under the player's key only while the game plays and
  `SaveData.MemoryOnly` is off; under a test key always). Every line spends less than before except the bonus: its old
  level 2 cost 4 and a level of `bonus` costs 6, so when a save that fitted the credits no longer fits, the bonus levels
  that cost more are lowered one at a time until it fits (`ConvertOldIds(ids, credits)`); a save that did not fit (the
  campaign was reset) is dropped by the sanitizing as before.

Branch colors (`SkillTreeArt.BranchColor`): Mobility blue #42C9FF, Expansion green #44E7AE, Clash gold #FFC64B,
Protection violet #7F8CFF, Consolidation red #FF5468, Tactics orchid #E879F9, Bonus lime #B8F23A. Placement: sections
2.4 and 2.5 (the order around the core is `SkillTreeLayout.Around`).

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
- Art (delivered on 2026-12-03): one picture per level in `Assets/Resources/SkillTree/Icons/`, spark-1 to spark-4,
  away-speed-1 to away-speed-3 and, for the inner speed (conduction-1 to -3), inner-speed-1 to inner-speed-3
  (`SkillTreeArt.NodeIconFile`). They are made from `ArtHandoff/SkillTree/Icons/` spark-level-N.png,
  external-speed-N.png and internal-speed-N.png: trimmed to the drawing (alpha above 40), centred in a square the
  drawing fills to 86 % (80 % for the spark) and resized to 512 px. `spark.png` and `away-speed.png` as skill icons
  stay optional. A missing file falls back to the drawing of the page's spark speed, to a drawn placeholder
  (`SkillTreeArt.AwaySpeedSprite`) or, for the inner speed, to conduction.png.
- Node cards: no demo clip exists for the two skills (`PowerDemos/Spark`, `PowerDemos/AwaySpeed`); the card shows none
  until one is captured.

### 2.3 Violet and red swapped, the drag fixed (designer requests 2026-12-03, after testing on Windows)

- Placement: Protection (violet) is now the side branch straight to the RIGHT of the core (shield-1 FirstRing from the
  core; its three children in a column at the second ring; beyond it the line above the horizontal line goes on upward,
  the one below downward, so the branch stays narrow), and Consolidation (red, Coalescence alone) takes the lower right
  corner. Colours, node ids, costs and requirements are unchanged. The core starts centred and moves right only when
  the crowded left side needs it (`SkillTreeLayout.LeftShares`: 0.5, then 0.58).
- Measured: on 1080 x 1920 the core sits at 0.58 of the width (0.647 before) and the default scale is 0.90 (0.93
  before); on 1080 x 2400 the core is centred (0.50) at 1.00 (unchanged); a 16:9 desktop window needs 0.78, so
  `SkillTreeScreen.MinFit` is 0.75. Root connectors that graze another node: 2 on both phones (bomb-1 brushes
  selfcross-1, arc-1 brushes borderride-1 on 1920; conduction-1 / awayspeed-1 and arc-1 / borderride-1 on 2400).
- Drag (bug: a drag moved nothing on Windows): the left AND the right mouse button drag the tree, at every zoom; the
  pan has a soft limit, the tree's bounds keep covering `SkillTreeView.KeepShare` (40 %) of the view on each axis, with no
  snap back; the default view is the whole tree, centred (`SkillTreeView.CoverPan`). A right drag or right click never
  selects; a left click (or a left press that moves less than the drag threshold) still opens the node's card. The
  mouse wheel is the UI scroll event (`IScrollHandler` on the tree area, reached over a node too).
- Cursors (Windows, `UiCursor`): the tree area carries a `UiCursorHint` (Pan on hover, PanGrab while pressed); a node is
  a Button (the pointing hand); the header, the card and the popups are outside the hint.

### 2.4 The tree is a tree (designer request 2026-12-03: much more spread out, rounded, inspired by nature)

This section replaces the placement and the fit-to-screen rules of 2.1 to 2.3 (`LeftDrop`, `LeftShares`, `MinFit`,
quadrants, "the whole tree on screen"). Node ids, costs, requirements, colours, the gestures and the cursors are
unchanged.

- Shape (`SkillTreeLayout`): the core emblem is the heart of a tree seen from the front. The branches (six then, seven
  since section 2.5) follow each other around it, counter-clockwise from the foot (`SkillTreeLayout.Around`):
  Consolidation (red) down right, Protection (violet) right, Expansion (green) up right, Mobility (blue) at the top,
  Tactics (orchid) left, Clash (yellow) down left. The foot of the tree, straight under the core, stays free (`FootClear`).
- Rings: a node's ring is its depth below the core in its branch; rings are `RingStep` (270) apart, the first one
  `FirstRing` (340) from the core; every other node that hangs from the core starts half a ring further out with its
  subtree (`Stagger`), so the first crown is two interleaved circles. (`Beside`, a node drawn next to its parent on
  the same ring, is empty since rule v2.10.)
- Angles: subtrees are packed side by side in polar coordinates, `Spacing` (235) apart at least between any two nodes,
  a parent in the middle of its children; a node linked to another branch sits on the side that faces it. The tree
  grows (every ring further out) until one turn holds it. Then the limbs bend upward (`Lift`), and every node sways
  and wobbles a little from a hash of its id (`Sway`, `Wobble`): the picture is organic and always the same.
- Measured outside Unity (the real `SkillTreeLayout` run in a console harness): content 2382 x 2365 units, growth
  1.15, closest pair of nodes 216 (`MinSpacing` 205 is guaranteed; it was 150), nearest node 381 from the core (it was
  215), first crown 560, no limb of the first crown through another node, 11 ms.
- Connectors (`SkillTreeLimbs`, painted by `SkillTreeLiquid`): a limb leans outward and upward, is wider near the core
  (`Width`: 1.45, 1.2, 1, 0.88 by ring) and thinner along its length (`SkillTreeCurve.Taper`); the limbs of one branch
  leave the ring of the emblem from one point. The only link between two branches (kill shield from inheritance) hangs
  around the core as a vine, through the foot of the tree (`Vine`). The trunk in pale wood this section first had
  was removed (section 2.7).
- View (`SkillTreeScreen.FitTree`, `OpeningScale`): the tree no longer depends on the screen and is larger than it.
  The screen opens centred on the core emblem, at full size when the first crown fits the width of the tree area, else
  smaller, never below `OpeningMin` (0.8): 0.84 on a 1080 wide phone. The player drags to the rest and zooms out to the
  whole tree (0.45 on 1080 x 1920) or in to the close-up (2).
- Cost to watch: the picture of the connectors is as large as the content (capped at 2048 pixels a side, about 4.2
  million pixels, twice the compact tree); it is painted on a worker thread (1.3 s in a debug build on a desktop PC).

### 2.5 The Bonus branch, inner and outer speed (rule v2.10, designer requests 2026-12-03)

Designer requests: every field bonus is called a bonus ("bonus de vitesse", "bonus bouclier", "bonus bombe"), the
bonuses have a sub-tree of their own, and their spawn rate is common. "The first milestone is the bonuses appearing;
then it splits." The bomb is in the same lineage as the two other bonuses (second request, the same day: it first had
an unlock node of its own, `bomb-1`).

- Names on screen. In the tree: Conduction is "Vitesse interne" (EN "Inner speed"), AwaySpeed "Vitesse externe"
  ("Outer speed") (`skilltree.skill.<Id>.name` in `SkillTreeTexts`; the skills page keeps "Conduction", the name of
  the biome power). Everywhere (the rows of the skills page, so the tree too): "Bonus de vitesse" / "Speed bonus",
  "Bonus bouclier" / "Shield bonus", "Bonus bombe" / "Bomb bonus"; the pickup toast says "Bonus de vitesse ! 3 s".
  The ids (`SkillIds`, `PowerIds`, node ids) do not change.
- A seventh branch, `SkillBranch.Bonus` (value 6, appended; `SkillTree.BranchCount` 7), lime #B8F23A. Its first node
  `bonus-1` (skill `SkillIds.FieldBonus`, 6 credits, no prerequisite) makes the three bonuses appear for everyone: the
  speed bonus and the shield bonus, 3 s each, the bomb bonus, radius 3 u, one of each every 30 s. Four lines of two
  nodes fork from it: `boost-duration-2`, `-3` (a longer speed bonus), `shield-duration-2`, `-3` (a longer shield
  bonus), `bomb-power-2`, `-3` (a wider explosion), `bonus-rate-2`, `-3` (every bonus every 20 s, then 15 s).
- The common rate: `SkillParam.BonusSpawnInterval` (appended, value 22) sets `BoostSpawnInterval`,
  `ShieldSpawnInterval` and `BombSpawnInterval` of `PlayerSkills` at once (no new field, the simulation is untouched).
  `BoostSpawnInterval`, `ShieldSpawnInterval` and `BombSpawnInterval` stay in `SkillParam` but no node sets them alone.
- Removed nodes: `boost-1`, `shield-1`, `bomb-1` (now `bonus-1`), `boost-rate-2`, `shield-rate-2`, `bomb-rate-2` (now
  `bonus-rate-2`). `SkillProgress` maps a saved purchase of them when it loads; its usual sanitizing then applies.
  Costs: the branch costs 43 (the three old lines cost 46), so the tree costs 191.
- Shared nodes: `SkillTree.IsShared` is true for the four skills of the branch, and for them only. A bot never buys
  them. The bots draw the same 29 nodes as before.
- The kill shield is apart from the bonuses (third request of the day: the Bonus branch holds what appears on the
  field, nothing else): `killshield-1` only needs `inheritance-1` (it needed the shield bonus too until then) and no
  node outside the Bonus branch needs a bonus. Its branch, Protection (violet), grows from the core like any other:
  the first node of a branch gets a limb from the core even when its only prerequisite is in another branch
  (`SkillTreeScreen.AddLinks`), and the vine to the inheritance shows what it needs.
- Mobility keeps the two speeds (29 credits), Protection the kill shield (9 credits).
- Layout: `SkillTreeLayout.Around` is Consolidation, Protection, Bonus, Expansion, Mobility, Tactics, Clash (the Bonus
  branch on the right, above Protection). Measured outside Unity: content
  2192 x 2536 units, growth 1.09, closest pair of nodes 218, nearest node 358 from the core, first crown 531, opening
  scale 0.88 on a 1080 wide phone, 42 curves.
- Art: no picture yet for the first node and the rate nodes ("bonus.png" is expected; a drawn placeholder shows,
  `SkillTreeArt.BonusSprite`). A rate node shows its picture twice once the file exists (`NodeIconCopies`). The bomb
  alone ("bomb.png") is no longer the picture of a node: the two radius nodes show the blasts.

### 2.6 Showing or hiding the locked nodes (designer request 2026-12-03)

A button in the first row of the header, right of the title (`SkillTreeScreen.LockedButton`), shows or hides the
locked nodes; its text says what a tap does ("Cacher les nœuds verrouillés" / "Montrer les nœuds verrouillés"). The
choice is saved (`SaveData.SkillTreeShowLocked`, default: shown). Hidden, a node is drawn only when it is owned or when
its prerequisites are owned (`SkillTreeScreen.NodeShown`): each line shows as far as its first node for sale, with its
connectors and rims; the layout does not change, so nothing moves when a node appears.

### 2.7 No trunk, only branches (designer request 2026-12-03)

The trunk and its two roots of section 2.4 are gone: on screen they read as a branch linked to nothing. The tree is the
core emblem and its branches. Nothing moves: the nodes keep their places and the foot of the tree stays free
(`SkillTreeLayout.FootClear`, the former `TrunkClear`), where the vine between two branches hangs.

### 2.8 Violet before red, a larger medallion (designer request 2026-12-03)

- Order: `SkillTreeLayout.Around` is now Protection, Consolidation, Bonus, Expansion, Mobility, Tactics, Clash. The
  violet branch (the kill shield) and the yellow one (Clash) sit on each side of the foot, so the vine from
  inheritance-1 to killshield-1 hangs under the core and crosses no branch (it crossed the red branch while that one
  sat between them). This replaces the order given in sections 2.4 and 2.5. Measured outside Unity: content
  2139 x 2417 units, growth 1.049, closest pair of nodes 219.5 (selfcross-1 / bridge-1), nearest node 342.5 from the
  core, first crown 512, opening scale 0.906 on a 1080 wide screen, no stem crossing.
- Medallion (2026-12-04): the picture of the core breathes between 1.15 and 1.4 times `SkillTreeScreen.CoreSize`
  (`CoreArtScaleMin`, `CoreArtScaleMax`: 258 to 314 units; its rectangle is the middle, `CoreArtScale` = 1.275; it was a
  fixed 1.5 on 2026-12-03). It overflows the ring of the core (radius 122) and covers the start of the limbs; the
  nodes are drawn over it. `CoreSize`, the ring and the layout are unchanged.
- The view opens centred on the core and does not show the whole tree: this is intended (the player pans and zooms).
  Superseded by rule v2.13 (section 2.10): the 19 node tree fits a portrait phone, the screen opens on all of it.
- Breath: the medallion picture zooms in and out like a breath (`SkillTreeScreen.Breath`, `CoreArtScaleAt`): from 1.15
  to 1.4 (`BreathAmount`, about 10 % each way around the middle; 5 % around 1.5 before 2026-12-04), one breath every
  4.2 s (`BreathSeconds`), a shorter inhale (42 %) than exhale, eased at both ends; the glow of the core swells with
  it. The ring and the connectors stay still.
- Hover (2026-12-04): the node under the pointer, or the one whose card is open, grows by 14 %
  (`SkillTreeNodeView.HoverZoom`), eased over 0.22 s both ways (`SkillTreeScreen.HighlightedNode`). The tooltip eases
  in over `TooltipFade` = 0.24 s (0.1 s and linear before): a smooth step on its opacity, while it grows from 88 % of
  its size and rises 12 units into place (`TooltipEase`, `TooltipStartScale`, `TooltipRise`); the 0.5 s delay is unchanged.
- Tooltip look (2026-12-04): a framed plaque instead of a pill: a soft shadow, a frame in the colour of the node's
  branch (grey for a locked node), a dark body with a thin inner line, and a pointer toward the node. Two lines: the
  name of the skill, then the node's state and, while it is not owned, its price (`SkillTreeScreen.TooltipDetail`:
  "Disponible · 4 crédits"). It sits above the node, below it when there is no room or when it would cover the branch
  being revealed.
- Locked nodes (2026-12-04): hidden by default (`SaveData.SkillTreeShowLocked` defaults to false; a value the player
  already saved is kept). The button reads "Montrer tous" / "Show all" and "Cacher verrouillés" / "Hide locked".
- Reveal (2026-12-04): while the locked nodes are hidden, resting the pointer 0.15 s on a node for sale (state
  Available), or opening its card (a tap on a phone), shows the locked nodes that follow it in its branch, with their
  connectors (`SkillTreeScreen.RevealAnchor`, `RevealedNodes`); they grow into place (`SkillTreeNodeView.Appear`). They
  stay while the pointer is on that node or on one of them (their tooltip and card work), and 0.45 s after it left
  (`RevealDelay`, `RevealLinger`). Links to another branch are not followed.

### 2.9 A portrait tree, a style per branch (2026-12-04, designer requests)

These points override the sections above where they disagree.

- No link between two branches: `killshield-1` needs nothing any more (it needed `inheritance-1`; the link was of no use
  to the rule: the kill shield does not depend on the inheritance). Eleven nodes can be bought from the start. No vine
  is drawn (`SkillTreeLimbs.Vine` stays for a future link).
- Shape: a portrait rectangle for a phone held upright. `SkillTreeLayout.Around` = Bonus, Protection, Consolidation,
  Expansion, Mobility, Tactics, Clash; the tree is turned so that the branches of `RightSide` (Protection,
  Consolidation) and of `LeftSide` (Tactics) face each other, level with the core. The bonuses hang down right, Clash
  down left, Expansion and Mobility grow up. The limbs bend toward the vertical in both halves (`Lift`) and a node is
  further from the core the nearer it is to the vertical (`Tall` = 0.1). Measured outside Unity: content 1847 x 2891
  units (2139 x 2417 before), growth 1.113, closest pair of nodes 220.4, nearest node 348 from the core, opening scale
  0.856 on a 1080 wide screen, no stem crossing. Rule v2.13 changed the order, the side groups, `Tall` and the opening
  view for the 19 node tree: section 2.10.
- No pearl on the limbs any more.
- A style per branch (`SkillTreeLimbStyle`, `SkillTreeLimbs.StyleOf`), drawn by `SkillTreeLiquid` along the middle of each
  limb (it fades into a plain tube where the limb meets a node): Mobility Sleek (thins to a point, a thin streak
  beside it), Expansion Vine (a winding stem with leaves), Clash Thorn (a zigzag blade with thorns), Tactics Braid (two
  twisted strands), Protection Plates (a tube cut by grooves), Bonus Rails (two rails joined by rungs), Consolidation
  Drop (thick in its middle). A locked limb keeps its style, in grey.
- Weight of a branch: the limb that leaves the core is `SkillTreeLimbs.TrunkScale(skills)` times the usual width, from
  0.8 for a single skill to 1.84 for the nine of the Bonus limb (`SkillTreeScreen.SkillsFrom`). Rule v2.13: a limb
  carries 1 to 4 nodes, `TrunkPerSkill` is 0.22 (it was 0.13): 0.8, 1.02, 1.24, 1.46.
- Order of appearance: a node that appears (a revealed branch, "Montrer tous", a node that becomes available) waits for
  the picture that holds its connector, then grows in: the limbs first, then the icons (`SkillTreeScreen.SetShown`,
  `AppearsAfterLinks`). Hiding is unchanged: the icons go at once, the limbs with the next picture. Painting the
  picture took about 0.8 to 1.3 s in the off-Unity harness: that is the delay before a revealed branch shows.
- Hover zoom: 30 % (`SkillTreeNodeView.HoverZoom`; 14 % for a few hours).
- Art of 2026-12-04: `bonus-1`, `bonus-rate-2`, `bonus-rate-3` (from bonus-apparition.png, bonus-frequence-1.png and
  bonus-frequence-2.png, trimmed and resized to 512 px like the others). The two rate nodes show one picture (they
  showed the bonus picture twice); the Bonus skill's own icon is `bonus-1`.

Without `selfcross-1` a participant that crosses its own exposed trail is eliminated (the classic rule of the genre).

### 2.10 The 19 node tree on screen (rule v2.13, 2026-12-04)

These points override sections 2.4 to 2.9 where they disagree. The portrait rules of 2.9 hold again on 19 nodes: taller
than wide, few branches sideways, the large branches up and down, the bonuses toward the bottom right, the coalescence
and the kill shield on the right side, a style per branch, the base limb thicker the more nodes it carries.

- Order and sides (`SkillTreeLayout.Around`, `RightSide`, `LeftSide`): Bonus, Protection, Consolidation, Expansion,
  Tactics, Mobility, Clash, counter-clockwise from the foot. Tactics has 4 nodes now (two lines of two) and grows up
  left; Mobility (its two speeds, two roots) is the small branch of the LEFT side (it was Tactics). So: Mobility on the
  left, Protection and Consolidation on the right, Expansion up right, Tactics up left, Clash down left, Bonus down
  right. `Direction`: Mobility (-1, 0) and a side branch, Tactics (-1, 1).
- Within a branch above or under the core, the larger trees go nearer the vertical (`SkillTreeLayout.Toward`: the arc
  line nearer than the border ride, the Propagation line nearer than the spark), so the deep lines grow up or down.
- `Tall` = 0.05 and it only stretches (a node straight above or under the core sits 1.05 times its ring's radius away,
  a node level with the core at its ring): a side node never comes nearer the core than its ring.
- Of the two ways of staggering the first crown, the one whose nodes fit the smaller box of `PortraitAspect` (0.65)
  wins (it was the smaller radius).
- Measured outside Unity (the real `SkillTreeLayout`, `SkillTreeLimbs` and `SkillTreeLiquid`): content 1264 x 1992 units
  (width over height 0.63; 1514 x 1485 on 19 nodes with the rules of 2.9), growth 1.094, closest pair of nodes 231
  (propagation / spark), nearest node 371 from the core, no stem crossing, no crossing limb, 37.6 units at the closest
  between two footprints (the crown lines of propagation and spark), 15.4 between two crown glows.
- Opening view (`SkillTreeScreen.OpeningScale(viewWidth, viewHeight, content, zoom)`): the scale at which the whole tree
  fits the tree area, never above 1, never below `OpeningMin` (0.8): 0.835 on 1080 x 1920 (tree area 1080 x 1664), 0.855
  on 1080 x 2400. The whole tree is in view and centred when the screen opens; the player zooms in (up to 2) and pans.
  The first crown rule (`CrownMargin`) is gone.

## 3. Core data (written, compiled)

- `Core/Skills/PlayerSkills.cs`: the skills of one participant (`None`, `FromGlobal(config)`, `Has*` helpers).
- `Core/Skills/SkillTree.cs` (rule v2.13): the state of a participant is a level per node id,
  `IReadOnlyDictionary<string, int>` (a missing id is level 0). `Nodes`, `Find`, `LevelOf(node | id, levels)` (clamped to
  0 .. `MaxLevel`), `PrerequisitesMet(node, levels)`, `CanRaise(node, levels)` (prerequisites met and under the stop),
  `CostOf(levels)`, `SharedCostOf(levels)`, `Resolve(levels) -> PlayerSkills`, `IsShared(skill)`, `CopyShared`,
  `TryMapOldId`, `OldCostOf`, `ConvertOldIds(oldIds[, credits])`, `CreditsPerWin`, `BranchCount` (7), `NoStop` (999: the
  `MaxLevel` of an evolving node without a safety stop, finite so `MaxLevel + n` and `MaxLevel x Cost` never overflow),
  `PropagationRingsStop` (20) and `BridgeStop` (20), the two technical stops.
  `SkillNode`: `Id`, `Branch`, `Skill`, `Kind` (`SkillNodeKind.Unique` / `Evolving`), `Cost` (per level), `MaxLevel` (the
  safety stop, 1 for a unique node, `NoStop` for an evolving node without a stop), `HasStop` (`MaxLevel < NoStop`),
  `Requires`, `Laws` (`SkillLawEffect`: a `SkillParam` and a `SkillLaw`), `BotUsable`,
  `EffectsAt(level)`, `ShownValueAt(level)` with `ShownKind` (`SkillValueKind`: Factor, Seconds, Interval, Count,
  Distance, Area, Percent, None), `ShownParam`, `ShownBase` (the value at level 0), `IsAtStop(level)`,
  `CostOfLevels(levels)`. `SkillBranch` and `SkillParam` values are never renumbered.
- `Core/Skills/BotSkillDraw.cs`: `Draw(roundSeed, playerIndex, humanCreditsEarned)` (levels), `Skills(...)`,
  `FavouriteBranch(...)`, `Weight(node, favourite)` (Consolidation and Tactics count as Expansion), `BotMayBuy(node)`;
  with a bot difficulty (real rounds): `BudgetShare(seed, index, d)`, `Budget(seed, index, botCredits, d)`,
  `PurchaseOrder(seed, index[, credits])` (one entry per purchase, an evolving node's id repeats once per level; it ends
  at the first purchase beyond `credits`, `PurchaseOrderCredits` = 184 by default),
  `Draw(seed, index, botCredits, d)` (levels), `Skills(seed, index, botCredits, human, d)`.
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
cannot exploit and marks them `BotUsable = false` in `SkillTree.cs` (the only edit allowed outside its files; every node
is bot usable today).

Rule v2.13 (EVOLVING_SKILLS section 6): the draw keeps its budget rule and its weights. It spends the budget ONE PURCHASE
at a time among what the bot can buy now: a unique node it does not own or the next level of an evolving node under its
safety stop (`BotMayBuy`: never a shared node; a shared prerequisite counts as met), the cost of one level within what is
left, a purchase of the favourite branch 4 times more likely. The result is a level per node id. `PurchaseOrder` is the
sequence of purchases; its draws do not depend on the budget, so a higher difficulty never gives a lower level of any
node. Deterministic for a seed and an index. Since 2026-12-04 (most stops removed) the whole sequence would hold about
5000 purchases, so it ends where its credits end (`PurchaseOrder(seed, index, credits)`; the real round's draw passes its
budget, the overload without credits covers `PurchaseOrderCredits` = 184, every campaign budget): the order for fewer
credits is a prefix of the order for more. Up to the first purchase that brings a node to a stop it had before, the order
is the one of before; after it the node stays a candidate, so the following draws differ (measured, 1200 bots of real
rounds: all own exactly the levels of before up to 15 conquests, 94 % at 30 conquests, 65 % and 62 % at 45 and 46).

## 6. Runtime (agent runtime-game)

- `Runtime/Game/SkillProgress.cs` (rule v2.13, levels): `TreeOn`, `BiomeMixOn`, `CreditsEarned`, `CreditsSpent` (sum of
  level x cost), `Credits`, `BotCredits`, `NodeLevels` (the levels, read only), `LevelOf(node | id)`, `Owns(id)` (level
  1 or more), `IsAtStop(node)`, `StateOf` (Locked: a prerequisite missing; Available: level 0; Owned: level 1 or more),
  `CanBuy` (prerequisites met, under the stop, one level affordable: an owned evolving node can be bought again), `Buy`
  (one level), `Refund()` (everything), `Refund(node)` (one level; at level 1 the dependents too), `RefundSet`,
  `RefundCredits(member, refunded)`, `RefundValue`, `HumanSkills()`, `Serialize`, `StorageKey` (tests), `Changed`.
  Credits are derived from the campaign (3 x conquered countries), nothing to award. Save format and conversion: section 2.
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
  option is off; a seeded draw among the five biomes for each bot when on; three until Air and Virus were
  added on 2026-12-03); `PearlView` uses it for the portrait, the
  face and the recolor rules.

## 7. Screen (agent ui-tree)

Rule v2.13 (evolving skills, EVOLVING_SKILLS section 7), as implemented on 2026-12-04. The layout: section 2.10.

- A full screen `SkillTreeScreen`, opened from the home screen button and after every counted victory (before going back
  to the country screen), responsive (portrait phones first, any aspect), built in code like the other screens (`UiKit`).
  Header: Back, the title, "Montrer tous" / "Cacher verrouillés", the credits and coins, CONVERTIR, "Tout rembourser"
  (with a confirmation, `SkillProgress.Refund()`).
- The core emblem (the breathing medallion) and the 19 nodes laid out from the tree structure (`SkillTreeLayout`, not
  from fixed pixel positions), the limbs painted in one picture (`SkillTreeLiquid`, a style per branch). The screen
  opens on the whole tree (0.835 on 1080 x 1920); pan and zoom: sections 2.1 and 2.3.
- Two looks of node (`SkillTreeNodeView`): a UNIQUE node (selfcross-1, lasso-1, severed-1, inheritance-1) is a ring of
  `BigSize` (132) in the branch colour; an EVOLVING node is `EvolvingScale` (1.12) times larger and wears a scalloped
  gold CROWN that is its level gauge (design B5, `SkillTreeCrown`): a closed wavy line at 1.22 x the node radius,
  undulation 0.055 x the radius, 15 scallops (the first starting at the top, clockwise), divided into 5 equal parts of 3
  scallops. Level 1 lights the first fifth, level 2 two fifths, ... level 5 the whole crown; beyond level 5 it stays full
  (the badge carries the exact level); at the node's safety stop it is full whatever the stop (a rule for a stop under
  level 5, which no node has since 2026-12-04). Unlit (designer request 2026-12-04: clearly visible on the dark tree): a
  pale champagne metal line (`UnlitColor` #CDC6B4, `UnlitWidth` 0.06 x the radius, about 3.7 px at the opening scale)
  over a thin dark under-stroke (`UnlitStroke` #16100A at 70 %, `UnlitStrokeWidth` 0.095 x the radius) so it also reads
  over a bright limb, no glow; it was a thin dim bronze line (#7E6234, 0.05). Lit: saturated gold (#FFC846, `GoldWidth`
  0.1 x the radius, it was 0.07) with a soft gold glow (an alpha gradient in the mesh, 0.11 + 0.13 x the radius) and a
  pale highlight (#FFF0AA, 0.03 x the radius) along its middle. Empty and filled differ by hue (pale metal against gold),
  width (0.06 against 0.1) and glow (none against a halo). The colours are the same on every branch. The crown is one
  mesh generated in code (no texture), rebuilt only when the lit share or the tint changes; it scales with the node
  (hover zoom, appear animation), hides with it, and is dimmed on a locked node. Footprint: the crown's line reaches
  1.325 x the node radius (98 units), its glow 1.46 (108).
- States: owned (bright ring, glow), available (normal; pulsing glow and saffron price when affordable), locked (grey
  ring, dimmed icon, padlock). An owned UNIQUE node shows a check mark at the lower right. An evolving node of level 1 or
  more shows a LEVEL BADGE in place of the check mark, on its crown at the lower right (`BadgeText`: the level, "MAX" at
  its safety stop; a navy edged pill in the lightened branch colour, font 34, about 28 px at the opening scale). An
  owned evolving node whose next level is affordable keeps its owned look and shows the affordable language too (the
  pulsing glow and the saffron price of a level, on the bottom of its crown, just under the badge). Every node can be
  tapped in every state; the badge and the crown never take a tap.
- Picture by level (`SkillTreeArt.NodeIconFile(node, level)`, `LevelPictures`): level 0 and 1 the first picture of its
  line, level 2 the second, the last one from its level on: conduction `inner-speed-1/2/3`, awayspeed
  `away-speed-1/2/3`, borderride `border-speed-1/2/3`, spark `spark-1/2/3/4`, bomb-power `bomb-blast-1/2/3`, bonus
  `bonus-1`, `bonus-rate-2`, `bonus-rate-3`; every other node its skill's single picture (SeveredTerritory
  `severed-capture`, BridgeBand `bridge-band`, ...). A level bought or refunded swaps the texture of the node's icon:
  nothing is rebuilt. A missing file falls back to the skill's picture, then to a drawn placeholder, never to an
  exception.
- Names: `SkillTreeFormat.NodeName` (`skilltree.node.<id>.name`, else the skill's name): the rings node is "Anneaux de
  propagation" / "Propagation rings", so the two Propagation nodes read apart. Never "boost" in a player text.
- Tooltip (0.5 s on a node, a framed plaque in the branch colour, section 2.8): the node's name, then
  (`SkillTreeFormat.Detail`) for an evolving node "Niveau 2 · ×1,4 › ×1,6 · 3 crédits" ("Disponible · ×1 › ×1,2 · 3
  crédits" at level 0, "Verrouillée · ..." when locked, "Niveau 10 · ×3 · MAX" at its stop), for a unique node its state
  and its price while not owned ("Disponible · 3 crédits", "Acquise"). The UI font (Nunito) has no arrow glyph: the
  texts use "›" (`skilltree.fmt.next`), the card draws an arrow (`SkillTreeArt.ArrowSprite`).
- Values by kind (`SkillTreeFormat.ShownValue`, from `SkillNode.ShownKind`): Factor "×1,4", Interval "20 s" (its label
  says "every"), Seconds "5 s", Count "3", Distance "4,5 u", Area "16 u²", Percent "+30 %"; French decimal comma. At
  level 0 a factor or an interval of 0 (no spark, no propagation, no field bonus yet) shows the next value alone ("×4").
  The high levels (no stop since 2026-12-04) keep two significant digits where the usual decimals would lose the value
  (`SkillTreeFormat.DecimalsFor`): an interval under a second ("0,27 s", "0,025 s", never "0 s"), a spark close to x1
  ("×1,033", never "×1"); every value of 0.1 or more (or a factor at least 0.1 away from x1) is written as before.
- Card of an EVOLVING node (`SkillTreeCard`): its picture (of its level, with its crown), its name, "Branche · Niveau n"
  (its state at level 0), the demo video when one exists, the description, a panel with the label of the shown value and
  the line "current -> next" (current in light ink, a drawn arrow, the next in the branch colour; at the safety stop the
  current value and a "MAX" pill), the node's other values in rows, the shared note of the bonuses, why it cannot be
  bought. Buttons: the main button "Acheter" at level 0, "Améliorer" afterwards (EN "Buy", "Upgrade"), with the price of
  one level and the credit token, the disabled look while it cannot be bought, hidden at the safety stop; under it
  "Fermer" and, from level 1, a SEPARATE "Rembourser" button with the credits it gives back
  (`SkillProgress.RefundValue`). The card stays open after a level bought or refunded at once.
- Card of a UNIQUE node: as before rule v2.13: the values in rows, "Fermer" and one action button, "Acheter" while not
  owned, "Rembourser" once owned; the card closes after either.
- Refund of one level (`SkillProgress.RefundSet`): when it takes nothing else with it, it is done at once; when it takes
  the node to level 0 and owned nodes need it, `SkillTreeRefundDialog` opens over the card, lists every node with the
  credits each gives back (one level of the node, every level of the others) and offers Cancel (back to the card) and
  Refund with the total (then the dialog and the card both close).
- Locked nodes hidden by default ("Montrer tous" / "Cacher verrouillés"), the reveal of a lineage on hover or on the open
  card, the limbs painted before the icons appear, the hover zoom (30 %): section 2.8 and 2.9, unchanged.
- Art: what is used is copied from `ArtHandoff/SkillTree/` into `Assets/Resources/SkillTree/` (icons trimmed to their
  drawing, 512 px squares). `ArtHandoff/SkillTree/skill-tree-layout.json` (schema 6) maps the 19 nodes: positions, kind,
  cost, safety stop, requirements, pictures; the game never reads it.

## 8. Rules for every agent

- Code, comments and documentation in English. Never the long dash character in any text.
- Stay inside your files (listed in your brief). Do not run Unity, tests or builds. Core agents may compile with
  `dotnet build tools/CoreTests/PainterIO.Core.csproj --artifacts-path <your own scratch folder>`.
- No commit, no git fetch or pull.

## 9. Bomb bonus (rule v2.5, designer request 2026-12-02)

A third field bonus, as in Paper.io 2: a bomb lies on the field; the head that reaches it sets it off. A circle grows
from the bomb, every rival inside it is eliminated and the disc joins the picker's domain.

### 9.1 Tree and data (written, compiled: do not change the names)

(Rule v2.13: the bomb radius is the evolving node `bomb-power`, section 2; the node ids below are history.)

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
  up; a bot never buys the nodes. `SkillParam.BombRadius`, `SkillParam.BombSpawnInterval` (no node sets the latter
  alone: the common `SkillParam.BonusSpawnInterval` does).
- In the tree now (rule v2.13, section 2): level 1 of the evolving node `bonus` (Bonus branch, 6 credits a level) makes
  the bomb appear with the two other field bonuses, radius 3 u, one every 30 s, and its next levels make every bonus
  appear more often (30 / (1 + 0.5 (n - 1)) s, no stop since 2026-12-04); the evolving node `bomb-power` behind it widens
  the radius, 3 + 1.5 n u (4.5, 6, 7.5, 9 u; 4 credits a level, no stop: the disc is clamped to the grid), and shows
  `bomb-blast-1/2/3` by level. History: the bomb
  first had an unlock node of its own in Mobility (`bomb-1`, `bomb-power-2`, `bomb-power-3`, `bomb-rate-2`, rule v2.5),
  moved into the Bonus branch by rule v2.10 (`bonus-1`, `bomb-power-2/-3`, `bonus-rate-2`); those ids convert on load.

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
