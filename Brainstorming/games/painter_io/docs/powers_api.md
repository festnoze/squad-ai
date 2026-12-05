# Powers API (rule v2.0, contract 35)

Audience: the agent that builds the powers menu page. The page only reads and writes `PowerSettings`; it never touches `SaveData`
keys, `BiomeTraitTable` or `RuleTraits` directly.

## What changed

- A biome is only a visual and audio theme. It holds no power. `BiomeTraitTable.Resolve(biome)` is a shim that ignores its
  argument and returns `PowerSettings.Resolve().Traits`. `SaveData.TraitMatrix` and `SaveData.BiomeRulesOn` are retired from
  gameplay (still present, nothing in gameplay reads them; the old `TraitMatrixPanel`, `BiomeRulesView` and the "Regles des
  biomes" switch of `SettingsPanel` still compile but do nothing useful and should be removed by the new page).
- Every power is one row of the table `PowerSettings.All`. Saved in `SaveData` through `PowerSettings` (keys `pio.Pw.<Id>.On`,
  `pio.Pw.<Id>.<ValueId>`, `pio.Pw.<Id>.Choice`). Every write raises `SaveData.Changed` (once per preset or reset).
- `SaveData.LassoOn` and `SaveData.SparkFactor` are now proxies of the `Lasso` switch and of the `SparkSpeed.Factor` value.
  `SaveData.TuningModified` is always false: a power never marks a round as modified (stats and country wins always count).
  Only the command line does (`LaunchArgs.HasTuningOverride`).
- Removed as powers (Core traits still exist, only reachable from the command line): `KillSpeedBoost`, `KillShield`, `RingInterval`,
  `SparkSpeed` (now the base value "spark speed factor", not a switch). The lasso ring is never spawned in the game.
- `SaveData.SparkFactorMax` is now 3.0.

## The table

`PowerSettings.All` is an `IReadOnlyList<PowerDef>` in page order. `PowerSettings.InGroup(PowerGroup)` filters it.

`PowerDef`: `Id`, `Kind`, `Group`, `NameKey`, `DescKey` (Strings keys, French and English exist), `DefaultOn`, `Values`
(`IReadOnlyList<PowerValue>`), `Trait` (Core `TraitId?` for the seven biome powers), `ChoiceKeys` / `ChoiceNumbers` /
`DefaultChoice` (Choice rows), `HasSwitch`, `External`, `Value(valueId)`.

`PowerKind`:
- `Switch`: on/off only (Lasso).
- `SwitchWithValues`: a switch and one or two values.
- `ValueOnly`: one value, no switch.
- `Choice`: pick one option.

`PowerGroup`: `BiomePower`, `FieldBonus`, `Lasso`, `BaseRule`, `Round`, `Bots`. Group titles: Strings `power.group.biome`,
`power.group.bonus`, `power.group.lasso`, `power.group.base`, `power.group.round`, `power.group.bots`.

`PowerValue`: `Id`, `Min`, `Max`, `Step`, `Default`, `Unit` (`PowerUnit`), `Decimals`, `LabelKey`, `StepCount`, `Snap(v)`.

| Row id (`PowerIds`) | Kind | Group | Default | Values (id: min..max step, default) |
|---|---|---|---|---|
| `Inertia` | SwitchWithValues | BiomePower | on | `TurnRateDeg`: 200..540 step 20, 420 |
| `Coalescence` | SwitchWithValues | BiomePower | on | `MaxHoleArea`: 0.5..8 step 0.5, 2.0 |
| `Propagation` | SwitchWithValues | BiomePower | on | `Interval`: 2..10 step 1, 4 s; `Rings`: 1..3 step 1, 1 |
| `Conduction` | SwitchWithValues | BiomePower | on | `HomeSpeedFactor`: 1.1..1.5 step 0.05, 1.30 |
| `ArcReach` | SwitchWithValues | BiomePower | on | `ContactScale`: 1.1..2.0 step 0.1, 1.4 |
| `KillInheritance` | SwitchWithValues | BiomePower | on | `Share`: 0.1..1.0 step 0.1, 1.0 (a fraction, unit Percent) |
| `BoostBonus` | SwitchWithValues | FieldBonus | on | `SpawnInterval`: 10..60 step 5, 20 s; `Duration`: 2..15 step 1, 5 s |
| `ShieldBonus` | SwitchWithValues | FieldBonus | on | `SpawnInterval`: 10..60 step 5, 20 s; `Duration`: 2..15 step 1, 4 s |
| `Lasso` | Switch | Lasso | on | none |
| `SparkSpeed` | ValueOnly | BaseRule | always | `Factor`: 1.4..3.0 step 0.1, 1.8 |
| `BorderRide` | SwitchWithValues | BaseRule | ON | `Factor`: 1.5..5 step 0.5, 3.0; `Delay`: 0.5..3 step 0.5, 1.0 s |
| `SeveredTerritory` (constant `PowerIds.SeveredDomain`, id string kept for saved data) | Choice | BaseRule | Neutral | options 0 Neutral, 1 Capturer, 2 Off |
| `BridgeBand` | ValueOnly | BaseRule | always | `HalfWidth`: 0.2..1.0 step 0.05, 0.45 u |
| `ConquestGoal` | SwitchWithValues | BaseRule | ON | `Share`: 0.2..1.0 step 0.05, 1.0 (a fraction, unit Percent) |
| `RoundDuration` | Choice (external) | Round | 15 min | options 300 / 600 / 900 s (index 0..2), stored in `SaveData.RoundSeconds` |
| `BotDifficulty` | ValueOnly | Bots | always | `Percent`: 0..100 step 5, 15 (no Auto mode) |

Single domain is not an option (always on, no row). ScorchedEarth is no longer a power (row removed on 2026-12-01): the Core
trait stays and can still be forced with `-traits` / `-trait ScorchedEarth=1`, but no round enables it from the page. Powers do
not depend on the conquered countries (no campaign unlocks or upgrades). Boost speed factor (1.3), the bonus field lifetime (25 s) and the pickup
radius are Core constants (`TraitDefaults.BoostSpeedFactor`, `TraitDefaults.BonusLifetime`, `SimConfig.BonusRadius`), not in the page.

## Read and write

```csharp
bool on = PowerSettings.IsOn(PowerIds.Inertia);
PowerSettings.SetOn(PowerIds.Inertia, true);
double v = PowerSettings.GetValue(PowerIds.Inertia, PowerIds.TurnRateDeg);   // snapped to the step
PowerSettings.SetValue(PowerIds.Inertia, PowerIds.TurnRateDeg, 380);          // clamped and snapped
int k = PowerSettings.GetChoice(PowerIds.SeveredDomain);
PowerSettings.SetChoice(PowerIds.SeveredDomain, 1);
string text = PowerSettings.FormatValue(valueDef, v);            // "420°", "× 1,30", "5 s", "100 %" in the current language
```

Rows without a switch (`ValueOnly`, `Choice`) report `IsOn == true`. `SetOn` on them is a no-op. `GetChoice` / `SetChoice` throw for
a row that is not a Choice. Every setter raises `SaveData.Changed`; `GameDirector` restarts the attract match when the resolved
powers differ from its config (`GameSession.RefreshAttractTraits`), so the menu preview follows the page immediately.

Number display: `PowerValue.Unit` is `Seconds`, `Percent` (a fraction shown x 100), `PercentPoints` (already 0..100), `Degrees`,
`Factor`, `Area` (u squared), `Distance` (u) or `None`; `FormatValue` does the formatting.

## Presets

Data: `PowerSettings.Presets` (`PowerPreset`: `Id`, `NameKey`, `On`, `SparkFactor`).

| Id | Powers on | Spark factor |
|---|---|---|
| `Classic` | none | 1.8 |
| `Liquid` | Inertia, Coalescence, ShieldBonus | 1.8 |
| `Fire` | Propagation, KillInheritance, BombBonus | 2.1 |
| `Electric` | Conduction, ArcReach, BoostBonus | 1.5 |

`PowerSettings.ApplyPreset("Fire")` (case-insensitive, returns false for an unknown name) puts every BiomePower, FieldBonus and Lasso
row to its default values, switches on the preset's rows, switches off the others (the lasso is off in every preset) and sets the
spark factor, in ONE `SaveData.Changed`. It does not touch border ride, severed domain, bridge band, conquest goal, round time
or bot difficulty. `PowerSettings.MatchingPreset()` returns the id whose switches and spark factor equal the current
ones (value tweaks are ignored), else null: use it for the highlight of the preset buttons.

`PowerSettings.ResetToDefaults()` puts every non-external row back to its default (every biome power, both bonuses and the lasso on,
border ride and conquest goal on, bot difficulty 15 percent, spark 1.8, Neutral severed, band 0.45) in one event. Round time is the
only external row (it lives in `SaveData.RoundSeconds`) and is not touched. There is no country size row any more (removed on
2026-12-04): each country gets its own play area from a config rule (`docs/COUNTRY_SIZE.md`).

## Resolve

`PowerSettings.Resolve(bool commandLine = true)` returns a `ResolvedPowers`: `Traits` (the `RuleTraits` of the enabled biome powers
with their values), `LassoOn`, `Boost`, `Shield` (`BonusSpec`), `SparkSpeedFactor`, `BridgeBandHalfWidth`, `BorderRideOn` /
`BorderRideFactor` / `BorderRideDelay`, `Severed`, `ConquestShare` (0 when the goal is off) and `ApplyTo(SimConfig)`. It also has
`Key` (log text) and `Matches(SimConfig)`.

Command line, applied on top of the saved settings (Resolve with `commandLine` true): `-classic` (traits, lasso and bonuses off),
`-traits "<key>"` (the exact trait set; `default` keeps the saved one), `-trait Id=0|1` (repeatable, adds with `TraitDefaults`
parameters or removes), `-sparkFactor x`. Also read elsewhere: `-lasso 0|1` (GameDirector passes it to `CreateRound`),
`-aidiff x`, `-countryLargestArea f`, `-countrySizeRatio f` (the two parameters of the country size rule,
`docs/COUNTRY_SIZE.md`), `-bots legacy|v2`, `-roundDuration s`. `-ringInterval` is parsed but does nothing now (no ring).
The head's largest reachable speed (Conduction x border ride x Boost) is capped to what `HeadGrace` allows (border ride factor lowered
if needed; with the table ranges the cap never triggers).

`BotDifficulty()`: `-aidiff` wins, else the saved `Percent` of the row divided by 100 (default 15 percent). There is no Auto mode and no
dependence on the campaign. `GameSession.RoundDifficulty(country)` calls it.

## Strings

The texts of the whole table (names, descriptions, value labels, choice labels, group titles, units, presets) are defined next to
the table in `PowerSettings.cs` (`Text(...)` calls in `BuildTable`, French and English together) and merged into `Strings` by its
static constructor, so every key below exists in both languages and nothing needs adding for the table itself.

Keys the page can use:
- Row: `power.<Id>.name`, `power.<Id>.desc` (`PowerDef.NameKey` / `DescKey`).
- Value label: `power.<Id>.v.<ValueId>` (`PowerValue.LabelKey`).
- Choice option: `power.<Id>.c.<index>` (`PowerDef.ChoiceKeys[index]`).
- Groups: `power.group.biome|bonus|lasso|base|round|bots`.
- Presets: `power.presets` (title), `power.preset.Classic|Liquid|Fire|Electric` (`PowerPreset.NameKey`).
- Misc: `power.on`, `power.off`, `power.auto`, `power.manual`, `power.reset`, units `power.unit.deg|area|dist`.
- Added elsewhere in `Strings.cs`: `toast.boost` ("Boost ! {0} s"), `tut.lasso` (reworded: "À chaque sortie ...").
- Existing and reused: `options.seconds_value`, `options.factor_value`, `fmt.percent`, `hud.speed`, `hud.seconds`, `toast.shield`.

To add a power: add one `Row(...)` (or `ChoiceRow`) to `BuildTable`, a default in `ResetRow` needs nothing (it is generic), and, for a
Core trait, give the row its `TraitId` and `traitParam` 1 / 2 on its values; `Resolve` picks it up.

## Gameplay it drives (short)

- Biome powers: the Core traits (`RuleTraits`), same as before, whatever the biome.
- Bonuses: `SimConfig.BoostBonus` / `ShieldBonus` (`BonusSpec`: Enabled, SpawnInterval, Duration). Contract section 35.
- Lasso: `SimConfig.LassoEnabled` with `LassoMode.PerExit`: one charge at each exit, unused charge dropped at the return, no pocket when off.
- Border ride, severed domain, bridge band, conquest goal, spark factor: the matching `SimConfig` fields.
- Bot difficulty: `AiTraits.ApplyDifficulty` (see BOT_AI_V2.md section 15.6).

## Skill tree mode (rule v2.1, 2026-12-01)

Binding document: `docs/skills/SKILLS_CONTRACT.md`. The player reads "Compétences" / "Skills" everywhere (menu button, page
title, group title, reset warning); the code keeps its names (`PowerSettings`, `PowerIds`, `PowersPanel`, the `power.*` keys).

Two options sit at the top of the page (`OptionRowView`, not rows of `PowerSettings.All`):

| Option | Property | Default | Strings keys |
|---|---|---|---|
| Arbre de compétences / Skill tree | `SkillProgress.TreeOn` | on | `power.option.tree.name` / `.desc` |
| Mélange de biomes / Biome mix | `SkillProgress.BiomeMixOn` | off | `power.option.mix.name` / `.desc` |
| Affichage du nombre d’images par seconde / Show frames per second | `SaveData.ShowFps` | off | `power.option.fps.name` / `.desc` |

The first two are saved through `SaveData.GetPowerBool` / `SetPowerBool` (so they raise `SaveData.Changed`) and go back to their
defaults with `PowerSettings.ResetToDefaults()`. The third is a display preference (`FpsCounter`, docs/CONTRACT.md section 35):
its own key `pio.ShowFps`, untouched by the presets and by `ResetToDefaults()`.

`PowerSettings.TreeActive(commandLine = true)`: the option is on and no command line flag forces the skills of the round
(`-classic`, `-traits`, `-trait`, `-lasso`). With one of those flags every round keeps the global behaviour described above,
so probes and scripted runs are unchanged.

When the tree is active:

- `PowerSettings.Resolve()` returns `TreeMode == true`, `Traits` classic (no skill trait, no Inertia), lasso and bonuses off;
  the base rules (spark speed, border ride, severed domain, bridge band, conquest goal) are still the page's.
- `GameSession.RoundConfig(seed, lasso)`, `CreateRound` and the attract match set `SimConfig.Skills` with
  `GameSession.TreeSkills(seed, playerCount, humanIndex)`: the human gets `SkillProgress.HumanSkills()`, every other player
  `BotSkillDraw.Skills(seed, index, SkillProgress.BotCredits, humanSkills)` (its own draw, plus the human's field bonus
  values: the two bonuses are shared, on the field for everyone). In the attract match every player is a bot. The
  `lassoEnabled` argument is ignored. `LassoMode.PerExit` stays.
- `ResolvedPowers.CapSpeedFor(skills)` lowers the border ride factor when the fastest player of the round (Conduction x
  kill speed cap x Boost x border ride) would outrun what the Simulation's HeadGrace check allows; `GameSession` calls it
  before `ApplyTo` and before `Matches`.
- `GameSession.SkillsKey` is the text of every participant's skills (null for a round of the page's rules).
  `GameSession.RefreshAttractTraits` restarts the attract match when the mode, the skills its players would get or a base
  rule changed; `GameDirector` calls it on `SaveData.Changed` and on `SkillProgress.Changed` (purchase, refund, credits).
  `ResolvedPowers.Matches` compares only the base rules in tree mode.
- The page greys and locks what the tree overrides: the preset buttons and the rows of `PowerSettings.OverriddenByTree`
  (groups `BiomePower`, `FieldBonus`, `Lasso`: the biome powers, both bonuses, safe self-crossing and the lasso). Their
  description reads `power.tree_overrides`. The base rules, the round rows and the bot difficulty stay active.

Reading a skill for ONE player in the runtime: `GameSession.SkillsOf(player)` (or the static `SkillsOf(sim, player)`),
`SimConfig.ContactRadiusOf(i)` / `HomeSpeedFactorOf(i)`, `SimView.CanPickBonus(i, type)`. In a tree round the global fields
of `Simulation.Config` (`Traits`, `ContactScale`, `LassoEnabled`, `BoostBonus`, ...) are only a summary ("at least one player
has it, strongest value"): never show them for a given player. Always build a config from scratch (`RoundConfig`), never
from a running `Simulation.Config` (its `Skills` is always filled).

Texts of the two skills of the tree that have no row: `power.KillSpeedBoost.name` / `.desc` ("Élan" / "Momentum") and
`power.KillShield.name` / `.desc` ("Sang-froid" / "Cold blood"); `PowerHelpContent.Description` and `TraitIcons.ForPower`
answer for both ids.

Biome mix: `GameSession.CharacterBiome(playerIndex)` is the biome whose character a player shows (`PearlView`: portrait,
face texture, face geometry, recolor rules). The round's biome for the human and whenever the option is off; with the option
on, the bots share a shuffle of the five biomes seeded by the round seed (`GameSession.CharacterDraw`; it was a shuffle
of three until 2026-12-03, so the draw of a given seed changed when Air and Virus were added, view only).

Since 2026-12-02 the bot's DOMAIN follows the same biome (`BiomeMixRenderer`, created by `LiquidRenderer`). Just before the
main camera renders, each other biome present has its own composite drawn into a picture of the camera's view (one render
texture per biome, with that biome's palette, ground and parameters, and `_PIO_PlayerFade` zeroed for the players of the
other biomes); the round's composite then renders with `_PIO_PlayerFade` zeroed for those bots, and a quad right after it
(`Resources/Shaders/BiomeMixOverlay.shader`, queue 1901+) copies each picture where its players own the ground, fading out
about 0.3 u past their contour. The biome composites are not changed for the mix (the Air and Virus composites, added
on 2026-12-03, draw nothing for a player at fade 0 either, so they work as a guest picture and as the round). What stays the round's biome: the ground between the
domains, the frame of the arena, a bot's trail outside its domain, the effects (BiomeFx), the sounds, the HUD colors. Rim
effects wider than the fade band (the fire's flames) are cut short around a domain of another biome. Cost: one more
full-screen composite per other biome (at most three in a round and four in the attract match since there are five
biomes; it was at most two), only while the option is on and a bot's biome differs. The overlay of biome k sits at queue
1901 + k (1901 to 1905).

## Stale runtime tests (not run, not rewritten)

Since rule v2.1 the skill tree is on by default, so every runtime test that expects `CreateRound`, `RoundConfig(seed, lasso)`
or `CreateAttract` to carry the page's switches (or a row of the page to be active) must first set `SkillProgress.TreeOn = false`.


These EditMode tests describe the pre-v2.0 biome rules and need to be rewritten or deleted together with the old UI:
`WaveD_TraitsInfraTests` (per-biome `Resolve`, matrix, `BiomeRulesOn`, `CreateRound` / `CreateAttract` biome traits),
`WaveD_TraitsUiTests` (biome cards and matrix panel, `TuningModified` after a matrix change), the `RoundConfig` lines of
`RuntimeSkeletonTests` that assume the biome table. `FlowV17Tests` was updated (`TuningModified` is always false).
