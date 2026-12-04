# Evolving skills (rule v2.13, designer request of 2026-12-04)

Status: the MODEL is implemented (2026-12-04): the 19 node table, the laws and safety stops, buying, refunding, the save
and the conversion of old saves, the bots (`SkillTree.cs`, `BotSkillDraw.cs`, `SkillProgress.cs`; Core tests pass
outside Unity, the Runtime and the test assemblies compile outside Unity). The SCREEN of section 7 is implemented too
(2026-12-04, section 7 "As implemented"): level badge, crown gauge (design B5), picture by level, the line "current ->
next" on the card and the tooltip, the card's separate refund button, the 19 node portrait layout. Not run in Unity by
their authors: the EditMode and PlayMode suites, the captures, the look and the play of the high levels (section 10).
It replaces the "one node per level" lines of the skill tree (`Assets/Scripts/Core/Skills/SkillTree.cs`,
docs/skills/SKILLS_CONTRACT.md).

Update 2026-12-04 (designer decision): no safety stop unless the simulation really imposes one (section 4). Four stops
stay (the speed guard and the border ride's cap), two technical stops were set after measuring the cost of a tick
(propagation-rings 21 rings, bridge 10.5 u), the nine other evolving nodes have no stop (`SkillTree.NoStop`). The bots'
purchase order is bounded by the budget (section 6). The empty part of the crown is a pale champagne line, easier to
see (section 7). Core tests of the tree and the bot draw pass outside Unity; the Runtime and test assemblies compile
outside Unity; not run in Unity by their author.

## 1. The request

Today a quantitative skill is a chain of nodes bought once each (internal speed: three nodes, x1.15, x1.30, x1.50, for
3, 4 and 6 credits). The chain ends, and the tree is large (38 nodes).

Wanted:

1. A quantitative skill is ONE node that the player buys again and again. Each purchase adds one increment.
2. Every increment of a skill costs the same price as its first purchase.
3. The node shows where the skill stands and where the next purchase takes it: "x1.4 -> x1.6".
4. No end to the improvement by design: the values are quantitative and keep growing.
5. The tree gets much smaller. The pictures that already exist in several strengths (border ride, speeds, spark,
   bomb, bonus rate) are kept: the node shows the picture that matches the level already bought.

## 2. Two kinds of nodes

- **Evolving node**: a level from 0 (not bought) upward. Buying it raises the level by one, for the same cost each
  time. Its value follows a law of the level (section 3).
- **Unique node**: bought once, as today. For on / off skills.

A prerequisite is met when the required node has level 1 or more.

## 3. The nodes (19 instead of 38)

Cost = credits per level (the cost of today's first level of that line). "Today" lists the values of the nodes it
replaces. Level 0 is the value without the skill.

### Evolving

| Node id | Branch | Shown as | Law (level n >= 1) | Values at n = 1, 2, 3, 4 | Today | Cost | Requires | Safety stop |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `conduction` | Mobility | Vitesse interne | 1 + 0.2 n | x1.2, x1.4, x1.6, x1.8 | x1.15, x1.30, x1.50 | 3 | | x3 (n = 10) |
| `awayspeed` | Mobility | Vitesse externe | 1 + 0.2 n | x1.2, x1.4, x1.6, x1.8 | x1.2, x1.5, x1.8 | 3 | | x3 (n = 10) |
| `propagation` | Expansion | Propagation, one wave every | 10 / (1 + 0.4 (n - 1)) s | 10, 7.1, 5.6, 4.5 s | 10, 7, 5 s | 5 | | none (was 2 s, n = 11) |
| `propagation-rings` | Expansion | Propagation, rings per wave | 1 + n | 2, 3, 4, 5 | 2 | 9 | `propagation` | 21 rings (n = 20), technical (was n = 4) |
| `spark` | Expansion | Spark speed against the pawn | 1 + 3 / n | x4, x2.5, x2, x1.75 | x4, x3, x2, x1.5 | 2 | | none (was n = 12) |
| `arc` | Clash | Arc reach | 1 + 0.25 n | x1.25, x1.5, x1.75, x2 | x1.2, x1.5, x2 | 3 | | none (was x4, n = 12) |
| `borderride` | Clash | Border ride | 1 + 0.5 n | x1.5, x2, x2.5, x3 | x1.5, x2, x3 | 3 | | x5 (n = 8) |
| `killspeed` | Clash | Speed per kill, ceiling | cap 0.3 n (0.10 per kill) | +30 %, +60 %, +90 %, +120 % | +30 % | 4 | `inheritance-1` | +150 % (n = 5) |
| `bonus` | Bonus | Field bonuses, one every | 30 / (1 + 0.5 (n - 1)) s | 30, 20, 15, 12 s | 30, 20, 15 s | 6 | | none (was 5 s, n = 11) |
| `boost-duration` | Bonus | Speed bonus duration | 3 + 2 n s | 5, 7, 9, 11 s | 5, 8 s | 3 | `bonus` | none (was 19 s, n = 8) |
| `shield-duration` | Bonus | Shield bonus duration | 3 + 2 n s | 5, 7, 9, 11 s | 5, 7 s | 4 | `bonus` | none (was 19 s, n = 8) |
| `bomb-power` | Bonus | Bomb radius | 3 + 1.5 n u | 4.5, 6, 7.5, 9 u | 4.5, 6 u | 4 | `bonus` | none (was 15 u, n = 8) |
| `killshield` | Protection | Kill shield duration | 1 + 2 n s | 3, 5, 7, 9 s | 3, 5 s | 4 | | none (was 15 s, n = 7) |
| `coalescence` | Consolidation | Coalescence, largest hole closed | 8 n u2 | 8, 16, 24, 32 u2 | 8 u2 | 3 | | none (was 80 u2, n = 10) |
| `bridge` | Tactics | Bridge band half width | 0.5 + 0.5 n u | 1, 1.5, 2, 2.5 u | 1 u | 4 | | 10.5 u (n = 20), technical (was 3 u, n = 5) |

"none": no safety stop, `MaxLevel` is `SkillTree.NoStop` (999), a technical ceiling no campaign reaches (section 4).

Notes:
- `bonus` level 1 makes the three field bonuses appear (speed bonus 3 s, shield bonus 3 s, bomb radius 3 u), as
  `bonus-1` does today; its next levels are the common spawn rate (`bonus-rate-2`, `bonus-rate-3` today). The three
  lines behind it start from those base values.
- `propagation` level 1 also gives one ring per wave, as today.
- The laws were chosen so that the levels that exist today keep their values or stay close to them. Where they
  differ (internal speed, spark level 2, speed bonus level 2), the new value is the law's.
- The designer named: propagation, every bonus line (spawn rate, durations), border ride, arc, internal and external
  speed, spark. Added by the lead because they are quantitative too: kill speed, kill shield, coalescence, bridge band,
  bomb radius, propagation rings. To be confirmed by the designer.

### Unique (unchanged ids, costs and effects)

| Node id | Branch | Cost | Requires |
| --- | --- | --- | --- |
| `inheritance-1` | Clash | 7 | `arc` |
| `selfcross-1` | Tactics | 3 | |
| `lasso-1` | Tactics | 7 | `selfcross-1` |
| `severed-1` | Tactics | 7 | `bridge` |

## 4. "No limit" and the safety stops

There is no design limit: a law has no last level. Designer decision of 2026-12-04: the MAX mechanism stays
(`SkillNode.MaxLevel`, `IsAtStop`, `SkillTree.CanRaise`, the "MAX" badge, card and tooltip, the crown full at the
stop), but a node gets a safety stop ONLY where the simulation really imposes one: a skill that cannot grow beyond a
ceiling, or a level the simulation cannot hold. In practice:

- **Credits.** A campaign gives 138 credits (3 per country) plus at most 46 bonus credits, 184 in all: 92 levels of the
  cheapest node (the spark, 2 credits), 61 of a 3-credit node.
- **No stop** for nine evolving nodes (`propagation`, `spark`, `arc`, `bonus`, `boost-duration`, `shield-duration`,
  `bomb-power`, `killshield`, `coalescence`): their `MaxLevel` is `SkillTree.NoStop` (999), and `SkillNode.HasStop` is
  false. 999 rather than int.MaxValue so every reader of `MaxLevel` stays safe (`MaxLevel + n`, `MaxLevel x Cost`, loops
  up to it, a three digit badge); no campaign reaches it (999 spark levels cost 1998 credits). The node shows "MAX"
  only there.
- **Kept stops**, on a real limit of the simulation:
  - `conduction` 10, `awayspeed` 10, `killspeed` 5 (the speed guard): the largest own factor is x3 (internal or external
    speed, never both at once) x (1 + 1.5) (kill speed ceiling) = 7.5; with the speed bonus x1.3, 9.75, under
    `PowerSettings.MaxSpeedProduct` (9.8) and the Simulation's HeadGrace check (PawnSpeed x factor x Dt < HeadGrace:
    under 10 at 60 Hz). One more level of any of the three gives 10.4 or 10.9: the Simulation would refuse a round where
    that player has the speed bonus.
  - `borderride` 8 (x5): it comes on top of that product; `ResolvedPowers.CapSpeedFor` (and
    `GameSession.CapSpeedForStartBoost` for a start boost) lower a player's border ride factor so its product stays within
    9.8, so beyond x5 a level would buy nothing (x3 internal speed and the speed bonus already leave it 9.8 / 3.9 = x2.5).
- **Technical stops**, set after measuring the cost of one tick (desktop .NET outside Unity, 4 bots, 60 s rounds, the
  x1 arena of 512 x 512 cells and the x8 arena of 1448 x 1448 cells, the largest `ArenaScale` accepts):
  - `propagation-rings` 20 (21 rings). Its only VALIDATION limit is the 64 rings `PlayerSkills.Validate` accepts (level
    63), but one growth scans the whole grid and filters the claimants' trail rasters once per ring. Worst tick (noisy):
    about 40 ms at 64 rings on the x1 arena; on the x8 arena 120 to 230 ms up to 5 rings (the old stop), 230 to 460 ms at
    13 to 25 rings, 920 ms at 64 rings (several seconds on a phone). The stop keeps the worst growth within about twice
    what the old stop already cost, and no campaign meets it (with Propagation bought once, 184 credits pay 19 levels, 20
    rings): every campaign still gains one ring per level.
  - `bridge` 20 (half width 10.5 u). A band (a return that would split the domain, the kill line, a bomb that closes an
    excursion; `InheritanceBridge.BandCells`) tests every cell of a square of side 2 x half width around EACH segment of
    the trail (one segment per tick), so its cost grows with the square of the half width until the square covers the
    grid. The band of a 20 s excursion: 16 to 19 ms at the old stop (3 u), 160 ms (x1) to 250 ms (x8) at level 20, 0.6
    to 1 s at level 46 (every credit of a campaign), 1.6 s (x1) to 18 s (x8) at 999. Level 20 keeps one band within about
    twice the worst tick the old stops already had on the x8 arena. A campaign CAN reach it (80 credits in the bridge).

Checked up to NoStop for every node without a stop (unit tests `NoStopNodes_AcceptLevelsFarAboveTheOldStops`,
`KeptStops_AreTheOnesTheSimulationImposes`, `PropagationRings_GrowOneRingPerLevel_UpToItsStop`; bench in play outside
Unity at 92 and 999):
- `PlayerSkills.Validate` and the trait checks: every value passes at every level (intervals stay above 0, the spark
  above x1, every value finite), alone and with every node at 92 or at its stop together; a Simulation accepts and plays
  such a round to its end.
- `propagation`: 0.27 s at 92, 0.025 s at 999 (1.5 ticks at 60 Hz). No loop: a wave never comes more than once per
  tick (PropagationTrait), so the cost is bounded by one grid scan per ring and per tick. Mean cost per tick on the x8
  arena: 0.4 ms at level 36 (the most a campaign pays), 0.8 ms at 92, 4.3 ms at 999 (0.2 ms without propagation); on
  the x1 arena 0.1 to 0.2 ms. Heavy at 999 on the largest arena (a phone may drop frames) but bounded; not stopped.
- `bonus`: 0.65 s at 92, 0.06 s at 999. At most one bonus of each type is on the field (BonusSpawner), so a short
  interval only refills the field at the next tick after a pickup or an expiry; no flood. No measurable cost.
- `boost-duration`, `shield-duration`, `killshield`: 187 s, 187 s, 185 s at 92, about 2000 s at 999, longer than a
  round: a bonus or a kill shield then lasts the rest of the round. No loop, no cost.
- `bomb-power`: 141 u at 92, 1501.5 u at 999: the disc is clamped to the grid (`OwnerGrid.GetDiscCellRange`), at most
  one pass over the grid per bomb (worst tick 9 ms on x1, 42 ms on x8). From about 90 u (x1 arena) the disc covers the
  whole arena wherever it explodes and eliminates every unshielded rival: a round with the bomb bonus can end at the
  first pickup (shared: what the human buys, every picker gets).
- `arc`: x24 at 92 (contact distance 15 u), x250.75 at 999 (158 u). The contact query covers a box of (2 x distance)
  squared over the trail buckets of 2 u, unclamped: about 25,000 bucket lookups per head and trail at 999, cheap in the
  measured rounds (worst tick 0.4 ms) because such a reach cuts every exposed enemy trail at once: the round ends in a
  few seconds.
- `coalescence`: 736 u2 at 92, 7992 u2 at 999. The floods stop at the domain's box and visit each cell once per return:
  no cost change measured (x1 and x8).
- `spark`: x1.033 at 92, x1.003 at 999: always faster than its owner (`AiCombat` and `BotController` guard a closing
  speed of 0 or less), so a chase can last very long; no loop.
- The screen: the badge shows the level (three digits at most), the line "current -> next" keeps two significant digits
  of an interval under a second or of a spark close to x1 ("0,27 s", "×1,033"), the crown is full from level 5 on.
- A save holding a level above a stop counts as the stop (`SkillTree.LevelOf` and `SkillProgress` clamp; a level above
  999 counts as 999).
- The propagation intervals of the law (7.14 s, 5.56 s, ...) are not multiples of 1/6 s, so the waves no longer fall on
  common tick times of 30, 60 and 144 Hz (a property only scripted cross-rate scenarios relied on; the game runs at
  60 Hz and stays deterministic).
- Not verified: the frame time in Unity and on a phone (the numbers above are desktop .NET), how the high levels play.

## 5. Buying, refunding, saving

- Buying an evolving node: allowed when its prerequisites are met, its level is under the safety stop and the credits
  cover its cost. The level goes up by one.
- Refund from the node's card: one level at a time, same cost back. Taking a node back to level 0 also refunds what
  requires it (today's `RefundSet` rule). The global refund is unchanged.
- Credits spent = sum over the nodes of level x cost.
- Saved data: the level of each node. A save of the old format (a list of node ids) is converted on load, without
  loss, with this table; the conversion is saved back in the new format.

| Old ids | New node | Level |
| --- | --- | --- |
| `conduction-1 / -2 / -3` | `conduction` | highest owned (1, 2, 3) |
| `awayspeed-1 / -2 / -3` | `awayspeed` | 1, 2, 3 |
| `propagation-1 / -2 / -3` | `propagation` | 1, 2, 3 |
| `propagation-rings-2` | `propagation-rings` | 1 |
| `spark-1 .. -4` | `spark` | 1 .. 4 |
| `arc-1 / -2 / -3` | `arc` | 1, 2, 3 |
| `borderride-1 / -2 / -3` | `borderride` | 1, 2, 3 |
| `killspeed-1` | `killspeed` | 1 |
| `bonus-1`, `bonus-rate-2`, `bonus-rate-3` | `bonus` | 1, 2, 3 |
| `boost-duration-2 / -3` | `boost-duration` | 1, 2 |
| `shield-duration-2 / -3` | `shield-duration` | 1, 2 |
| `bomb-power-2 / -3` | `bomb-power` | 1, 2 |
| `killshield-1 / -2` | `killshield` | 1, 2 |
| `coalescence-1` | `coalescence` | 1 |
| `bridge-1` | `bridge` | 1 |
| `inheritance-1`, `selfcross-1`, `lasso-1`, `severed-1` | same id | 1 |

  The older ids that `SkillProgress` already maps (`boost-1`, `shield-1`, `bomb-1`, `boost-rate-2`, ...) keep going
  through their existing mapping first. Since every level now costs the price of the first one, a converted save
  spends less than it did: the player gets the difference back as free credits (the whole old tree, 191 credits, is
  151 now).

  Correction (implementation, 2026-12-04): one line is the exception. The old `bonus-rate-2` cost 4 credits and a level
  of `bonus` costs 6, so bonus levels 2 and 3 cost 2 credits more than before (`bonus-1` + `bonus-rate-2`: 10 then, 12
  now). So that no save is lost: when a save that fitted the player's credits no longer fits after the conversion, the
  levels that cost more than their old ids are lowered one at a time (`SkillTree.ConvertOldIds(oldIds, credits)`; in
  practice one bonus level, its 6 credits given back). A save that did not fit before (the campaign was reset) is dropped
  by the sanitizing, as before.

  Save format (implementation): the same PlayerPrefs key `pio.skills.owned`, entries `nodeId:level`, sorted, comma
  separated (`conduction:3,selfcross-1:1`). An entry without `:` is an old id. The conversion is written back at once
  under a test key, and under the player's key only while the game plays with `SaveData.MemoryOnly` off (an EditMode test
  never rewrites the player's save; until then the old save converts again at each load).

## 6. Bots

`BotSkillDraw` keeps its budget rule. It spends the budget one purchase at a time among what it can buy: a unique node
it does not own, or the next level of an evolving node under its safety stop, with today's weights (favourite branch,
`BotUsable`). The shared skills (the field bonus nodes) are still never bought by a bot and still follow the human's.

Since the stops were removed (2026-12-04), the purchase order of a real round (`PurchaseOrder`) no longer lists every
purchase a bot could ever make (it was 98 entries; it would be about 5000): it ends at the first purchase beyond its
credits (`PurchaseOrder(seed, index, credits)`; the real round's draw passes its budget, the overload without credits
covers 184, every campaign budget). The draws themselves do not depend on the credits, so the order for fewer credits is
a prefix of the order for more (a higher difficulty still never takes a level away) and it stays deterministic for a
seed and an index. What changed for the bots: up to the purchase that brings a node to a stop it had before, the order
is exactly the one of before; after it that node stays a candidate (it left the draw before), so the following draws
differ. Measured over 1200 bots of real rounds: all own exactly the levels of before up to 15 conquests (45 credits), 94
% at 30 conquests (3.5 % own a level above an old stop), 65 % and 62 % at 45 and 46 conquests (26 and 28 % above an
old stop). A huge budget (10 million credits) ends in a few milliseconds per draw, every node a bot may buy at its stop.

## 7. Screen

- **Node.** One medallion per node. An evolving node with level 1 or more carries a small level badge (the number).
  At its safety stop the badge reads "MAX".
- **Picture by level.** A node with several pictures shows the one of its level: level 0 and 1 the first, level 2 the
  second, and the last one from its level onward.

| Node | Pictures (by level) |
| --- | --- |
| `conduction` | `inner-speed-1`, `-2`, `-3` |
| `awayspeed` | `away-speed-1`, `-2`, `-3` |
| `borderride` | `border-speed-1`, `-2`, `-3` |
| `spark` | `spark-1`, `-2`, `-3`, `-4` |
| `bomb-power` | `bomb-blast-1`, `-2`, `-3` |
| `bonus` | `bonus-1`, `bonus-rate-2`, `bonus-rate-3` |
| every other node | its single picture, as today |

- **Card** (opened by a tap on a node). For an evolving node: the name, "Niveau n", the line
  "current value -> next value" with the unit of the skill (x1.4 -> x1.6, 20 s -> 15 s, 2 -> 3), the cost, and the
  button "Acheter" at level 0, "Améliorer" afterwards. At the safety stop: the current value alone and "MAX". The
  refund button gives back one level.
- **Tooltip** (hover): second line "Niveau 2 · x1.4 -> x1.6 · 3 crédits".
- **States.** Locked (a prerequisite is missing), available (level 0), owned (level 1 or more). An owned evolving node
  whose next level is affordable is marked as buyable, so the player sees where credits can go.
- **Layout.** Same portrait rules and branch styles as today (SKILLS_CONTRACT 2.9), on 19 nodes: Mobility 2,
  Expansion 3, Clash 4, Bonus 4, Protection 1, Consolidation 1, Tactics 4. The base limb of a branch stays thicker
  the more nodes it carries. "Montrer tous" / "Cacher verrouillés" and the reveal of a lineage on hover keep working
  on the links that remain.
- **Texts.** French and English. Never the word "boost" in a player text: "bonus de vitesse". "Vitesse interne" and
  "Vitesse externe" keep their names.

### As implemented (2026-12-04)

Files: `SkillTreeNodeView.cs`, `SkillTreeCrown.cs` (new), `SkillTreeCard.cs`, `SkillTreeScreen.cs`, `SkillTreeLayout.cs`,
`SkillTreeArt.cs`, `SkillTreeFormat.cs`, `SkillTreeTexts.cs`. The contract's section 7 is the full description; in short:

- **Node.** A unique node keeps its look (ring of 132 units, check mark once owned). An evolving node is 1.12 times
  larger (`SkillTreeNodeView.EvolvingScale`) and wears a scalloped crown that is its level gauge (designer's design
  "B5", with the correction of the same day): a wavy line at 1.22 x the node radius, undulation 0.055 x the radius, 15
  scallops starting at the top, clockwise, in 5 equal parts (`SkillTreeCrown.Parts`, `Scallops`). Level n lights n fifths;
  from level 5 on, and at the safety stop whatever it is (a rule for a stop under level 5, which no node has since
  2026-12-04: the lowest is killspeed's, 5), the whole crown is gold. Designer request 2026-12-04, the EMPTY part clearly
  visible on the dark tree: a pale champagne metal line (`UnlitColor` RGB 205 198 180, `UnlitWidth` 0.06 x the radius,
  about 3.7 px at the opening scale of a phone) over a thin dark under-stroke (`UnlitStroke` RGB 22 16 10 at 70 %,
  `UnlitStrokeWidth` 0.095) so it also reads over a bright limb, no glow (it was a dim bronze line, 126 98 52, 0.05). The
  FILLED part: saturated gold (RGB 255 200 70, `GoldWidth` 0.1, it was 0.07) with a soft glow and a pale highlight (0.03).
  Empty and filled differ by hue, width and glow at once. Same colours on every branch. One mesh
  generated in code per crown (no texture), rebuilt only when its lit share or its tint changes; it follows the hover
  zoom, the appear animation, the hidden state, and is dimmed on a locked node. The level badge (the level, "MAX" at the
  stop) sits on the crown at the lower right, in place of the check mark; the price of a level sits on the bottom of the
  crown, just under it. An owned evolving node whose next level is affordable shows its price and the pulsing glow (the
  affordable language) while keeping its owned look.
- **Picture by level.** As the table above (`SkillTreeArt.NodeIconFile(node, level)`); a level bought or refunded swaps
  the icon's texture, nothing is rebuilt.
- **Card.** Evolving: "Branche · Niveau n", a panel with the label of the value and "×1,4 -> ×1,6" (a drawn arrow, the
  font has none), the other values in rows, "Acheter" at level 0 / "Améliorer" after (with the price of a level;
  disabled look when it cannot be bought; hidden at the stop, where the panel shows the value and "MAX"), "Fermer" and
  from level 1 a separate "Rembourser" (one level, through the existing confirmation when it takes other nodes). The card
  stays open after a level bought or refunded at once. Unique: as before.
- **Tooltip.** "Niveau 2 · ×1,4 › ×1,6 · 3 crédits"; "Disponible · ×1 › ×1,2 · 3 crédits" at level 0; "Verrouillée ·
  ..." when locked; "Niveau 10 · ×3 · MAX" at the stop. Values by kind: ×1,4 (factor), 20 s (interval), 5 s (seconds), 3
  (count), 4,5 u, 16 u², +30 %; at level 0 a factor or interval of 0 (no spark, no propagation, no bonus yet) shows the
  next value alone ("×4"). The high levels keep two significant digits of an interval under a second ("0,27 s",
  "0,025 s") and of a spark close to x1 ("×1,033"), `SkillTreeFormat.DecimalsFor`; every other value is written as before.
- **Names.** The rings node is "Anneaux de propagation" / "Propagation rings" (`skilltree.node.propagation-rings.*`).
  The buy button reads "Acheter" (it read "Acquérir" before) and "Améliorer".
- **Layout.** Mobility (2 nodes) became the small branch of the left side and Tactics (4 nodes) grows up left; the
  larger lines of a branch grow nearer the vertical; `Tall` 0.05, stretch only. Measured outside Unity: 1264 x 1992
  units (0.63), closest pair 231, nearest node 371 from the core, no crossing limb, 37.6 units between the two closest
  crown lines; the screen opens on the whole tree at 0.835 on a 1080 x 1920 phone (the opening scale is now the whole
  tree's, SKILLS_CONTRACT 2.10). Harness picture: see the presentation agent's report.

Not verified: everything in Unity (the suites, the four captures, the look of the crown and its glow at the opening
scale on a phone, the badge's readability, the card's layout with long texts and with a demo video, the drawn arrow),
the frame cost of 15 crown meshes (about 2000 vertices each when fully lit, rebuilt only on a level change).

## 8. Tests to write or update

- Core: each law at levels 0 to 4 and at its safety stop, cost of n levels, prerequisites by level, `Resolve` on a
  set of levels, the conversion table of section 5 (every old id), spending after conversion never above before.
- Bots: a draw never passes a safety stop, never buys a shared node, spends at most its budget, is deterministic.
- Progress: buy, buy again, refund one level, refund to 0 with dependants, global refund, load of an old save.
- Screen: 19 nodes, badge and picture by level, card line "current -> next", "MAX" at the stop, portrait layout checks.
- Every test on isolated storage keys, with `SaveData.MemoryOnly`: the player's save is never touched.

## 9. Open points for the designer

1. The steps and the costs of section 3 (first values).
2. The safety stops: decided on 2026-12-04, removed except where the simulation imposes one (section 4). Still open:
   the two technical stops (propagation-rings 21 rings, bridge 10.5 u; a campaign can reach the bridge's), and the high
   levels that make a round degenerate without breaking it (an arc reach or a bomb that covers the arena ends a round in
   seconds; bonus and shield durations longer than a round).
3. The six nodes added by the lead to the evolving list (kill speed, kill shield, coalescence, bridge band, bomb
   radius, propagation rings).
4. The border ride at high speeds (section 4): it is lowered so the speed product stays within 9.8, so x3 internal or
   external speed with the kill speed ceiling leaves it almost nothing.
5. The bonus line costs 2 credits more than before at levels 2 and 3 (section 5): keep the cost 6 per level or make it
   cheaper.

## 10. Implementation notes (model, 2026-12-04)

- Names as implemented: the node ids of section 3 exactly. `propagation-rings` keeps the skill `SkillIds.Propagation`
  (as `propagation-rings-2` did), so it shares the name, icon and demo of Propagation; the screen tells it apart by its
  value (`SkillTreeFormat.NodeLabel`: "Propagation (2 anneaux)").
- The value a node shows is its first law (`SkillNode.ShownValueAt(level)`, `ShownKind`): Factor (conduction, awayspeed,
  spark, arc, borderride), Interval (propagation, bonus), Count (propagation-rings), Percent as a share (killspeed: 0.3
  for +30 %; inheritance-1: 1.0), Seconds (boost-duration, shield-duration, killshield), Distance (bomb-power, bridge),
  Area (coalescence), None (selfcross-1, lasso-1, severed-1). Level 0 shows `ShownBase`: the value without the skill
  (x1, 0 for none) or what the node before it gives (3 s and 3 u for the bonus lines, 1 ring for the rings, the round's
  0.45 u band for the bridge).
- API, tests and the contract: docs/skills/SKILLS_CONTRACT.md sections 2, 3, 5 and 6; tests
  `Assets/Tests/EditMode/Core/SkillTreeTests.cs` (laws, costs, prerequisites, Resolve, conversion, bots) and
  `Assets/Tests/EditMode/Runtime/SkillProgressLevelsTests.cs` (buy, buy again, refunds, global refund, saves).
- Not verified: the EditMode and PlayMode suites in Unity, the play and frame time of the high levels (section 4). The
  screen (section 7) was done afterwards: the 1514 x 1485 layout measured here became a portrait tree of 1264 x 1992,
  and the screen tests were rewritten for the 19 node tree.
