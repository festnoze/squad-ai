# Painter IO - Two new biomes: Air and Virus (work brief)

Status: implemented on 2026-12-03, NOT yet verified in Unity (nothing was compiled by Unity, imported, run, listened to
or seen in the game). Deviations and open points: section 10 "As built". The normative summary is contract section 39.
This brief lists every task needed to take the game from three biomes (Liquid, Fire, Electric) to five. Code sites were located by a search of the repository on that date; line
numbers will drift, the file and symbol names are what to trust.

Paths are relative to `games/painter_io/`.

## 1. Goal

Add two biomes that the player can pick in the main menu exactly like the three existing ones:

| Biome | Id (proposed) | Command name | Character | Base color of the body image |
|---|---|---|---|---|
| Air | `BiomeId.Air = 3` | `air` | a soap bubble | blue (dominant hue 215°) |
| Virus | `BiomeId.Virus = 4` | `virus` | a virus with knobbed spikes | violet / magenta (dominant hue 315°) |

A biome stays what contract section 25.1 says it is: a complete visual and audio theme. The rules and the whole
`PainterIO.Core` are identical in every biome, and since rule v2.0 (contract section 35) a biome holds no power. Adding a
biome therefore touches the runtime, the shaders, the audio, the menu, the art and the tools, never the simulation.

Selecting a biome in the menu must change, at once and together: the biome card highlight, the title wordmark, the
attract match running behind the menu (ground, domains, characters, effects), the color swatches and the sounds.

## 2. Art delivered and where it is

| Asset | File | State |
|---|---|---|
| Air body (no face, transparent) | [ArtHandoff/NouveauxBiomes/Air/Body.png](../ArtHandoff/NouveauxBiomes/Air/Body.png) | 1254 x 1254, retained until 2026-12-05; replaced in the game by `Body-translucide.png` of the same folder (same bubble, translucent heart, copied as is) |
| Virus body (no face, transparent) | [ArtHandoff/NouveauxBiomes/Virus/Body.png](../ArtHandoff/NouveauxBiomes/Virus/Body.png) | 1254 x 1254, retained |
| Air face | [ArtHandoff/NouveauxBiomes/Air/Face.png](../ArtHandoff/NouveauxBiomes/Air/Face.png) | 1536 x 1024, byte-identical to `Assets/Resources/BiomeCharacters/Electric/Face.png` |
| Virus face | [ArtHandoff/NouveauxBiomes/Virus/Face.png](../ArtHandoff/NouveauxBiomes/Virus/Face.png) | same file as the Air face |
| Recolor board (reference for acceptance) | [ArtHandoff/NouveauxBiomes/planche-rotation-couleurs.png](../ArtHandoff/NouveauxBiomes/planche-rotation-couleurs.png) | the look to reproduce in game |
| Full illustrations with face and glow | `Assets/Resources/BiomeCharacters/Air.png`, `Assets/Resources/BiomeCharacters/Cells.png` | already in the project, loaded by no script (reference only) |
| Concept of a five-biome round | [docs/concepts/Partie-Cinq-Biomes.png](concepts/Partie-Cinq-Biomes.png) | mood reference for domains and threads |

Rejected: the red-base variants `Body-red.png` of both folders and their board `planche-rotation-base-rouge.png`. The
designer compared both boards on 2026-12-03 and chose the blue and violet bases. Do not use the red files.

Still to produce: see section 5 (cleaned bodies, two wordmarks, one ground tile for Virus).

## 3. Recolor of the character bodies (the part already studied)

The body of a character is recolored toward the player's color by `Assets/Resources/Shaders/CharacterRecolor.shader`,
with parameters computed by `Assets/Scripts/Runtime/Actors/CharacterRecolor.cs` (`ParamsFor`). The image keeps its
shading; only hues inside a window around the image's dominant hue rotate toward the player's hue. The board linked above
was computed with an exact port of that shader, so the values below are the ones to put in the code.

| | Air | Virus |
|---|---|---|
| Source hue (`SourceHueDeg`) | 215° | 315° |
| Hue window half width (`WindowDeg`) | 50° | 180° |
| Palette index that keeps the original image (`KeepsOriginal`) | 1 (teal, "Lagon") | 3 (violet, "Lilas") |
| Bright side of the image, as a sign of the hue offset | -1 (toward cyan) | +1 (toward pink) |

Why these values:

- **Air, window 50°.** Only the blue heart of the bubble rotates. The pink and yellow iridescent reflections lie outside
  the window and stay identical on the four colors, which keeps the "soap bubble" identity (same principle as the blue
  halo of the Electric character). With a 180° window the reflections turned green on the coral player.
- **Virus, source 315°, window 180°.** The whole image rotates. With a source hue of 305° the coral version turned brown.
- **Bright side.** `ParamsFor` picks the rotation direction so that the bright side of the image lands on the bright side
  of the target hue, and it assumes the bright side of the image is the positive one (true for the three red or yellow
  images of today). The bubble's bright side is the negative one. This needs a small extension, described in task C3.

Expected `_Hues.w` (direction) per target with the Liquid palette, usable as test values:

| Target | Air | Virus |
|---|---|---|
| Coral #F2674F (hue 9°) | -1 | +1 |
| Teal #22C4B6 (hue 175°) | original image | -1 |
| Saffron #F5B731 (hue 41°) | -1 | +1 |
| Lilac #8E6CEF (hue 256°) | -1 | original image |

Known weak cells, accepted on the board and visible on it:

- Air on saffron: the heart of the bubble turns mustard brown (a dark blue stays dark once rotated to yellow, and the
  yellow rule never brightens).
- Virus on teal: a very dark green-blue body on a light domain (the "darken toward the original brightness" rule; the
  Liquid and Fire characters behave the same today).

Both come from the brightness rules, not from the choice of base color. Improving them is optional (task C5).

## 4. Decisions taken by the designer (2026-12-03)

| # | Question | Decision |
|---|---|---|
| D1 | Ids and names | `BiomeId.Air = 3`, `BiomeId.Virus = 4`, command names `air` and `virus`, display names "Air" and "Virus" in French and English. The existing illustration `Cells.png` is renamed `Virus.png` (with its `.meta`) |
| D2 | Layout of five biome cards in the menu (today three cards of 290 units fill a 962 unit row on a 1080 unit canvas) | Two rows of three slots, same card size. Row 1: Liquid, Fire, Electricity. Row 2: Air, Virus, and the skill tree button (the round `SkillTree` button that sits beside the play button today) in the third slot |
| D3 | Player palettes of the two biomes | The Liquid palette unchanged (`Palette.Colors`: coral, teal, saffron, lilac), which is what the board shows |
| D4 | Visual direction of each biome | The two directions of section 6.2 are validated |
| D5 | Ground picture of the "Auto" choice | Air takes `clouds-tile`, Liquid moves to `water-ripples-tile`, a new dark tile is created for Virus. Fire and Electricity keep theirs |
| D6 | Biome mix | Bots draw among the five biomes |
| D7 | Delivery | Everything at once: the two biomes appear in the menu only when their shaders, effects and sounds are finished. No intermediate release with the Liquid look |

Open point on D2, to confirm with the designer: the skill tree button is hidden when the skill tree mode is off
(`RefreshTreeButton`). This brief assumes that the two cards of row 2 are then centered.

## 5. Art tasks

- [x] **A1. Clean the two bodies.** Both `Body.png` carry a thin light contour detached from the silhouette (a remnant of
  the cut-out halo) and the virus has stray specks around its spikes. They show on a colored domain. Remove them, keep
  the alpha near-binary as it is now.
- [x] **A2. Import the bodies and faces** as `Assets/Resources/BiomeCharacters/Air/Body.png`, `Air/Face.png`,
  `Virus/Body.png`, `Virus/Face.png`, with `.meta` files copied from the Liquid ones (new GUIDs). `PearlView` loads
  exactly `BiomeCharacters/<Name>/Body` and `/Face`. The `Up`, `Down`, `Left`, `Right` images that exist for the three
  current biomes are loaded by no script: none is needed.
- [x] **A3. Two title wordmarks**: `Assets/Resources/UI/logo_air.png` and `logo_virus.png`, 1600 x 640, made by
  `tools/logo/make_logo.py` (add `render_air` and `render_virus` beside `render_fire` and `render_electric` in
  `tools/logo/effects.py`, and two entries in `VARIANTS`). Suggested looks: soap-film letters with a blue heart and
  iridescent rims for Air; glossy magenta letters with knobs and a membrane glow for Virus. The shine mask
  `logo_mask.png` is shared and unchanged.
- [x] **A4. One ground tile for Virus** (1024 x 1024, seamless, dark, dropped in `Assets/Resources/Backgrounds/`, see
  task G1): culture dish, tissue or cells. The existing `ArtHandoff/Backgrounds/crystal-violet-tile.png` is a saturated
  violet that would swallow the violet player: it needs a dark, desaturated version or a replacement. Air reuses the
  existing `clouds-tile.png` (decision D5), so no tile is needed for it.
- [x] **A6. Rename** `Assets/Resources/BiomeCharacters/Cells.png` to `Virus.png` together with its `.meta` (decision D1).
- [x] **A5. Card previews** are procedural (task M3), no image to draw.

## 6. Code tasks

### 6.1 Biome registry

- [x] **B1.** `Assets/Scripts/Runtime/View/BiomeTheme.cs`: add `Air = 3, Virus = 4` to `BiomeId`; `Count = 5`; new cases
  in `Get`, `CommandNameOf` and `Parse` (accept `air`, `bulle`, `bubble`, `3` and `virus`, `4`); update the comments that
  say "three biomes" or list `liquid|fire|electric`.
- [x] **B2.** `Assets/Scripts/Runtime/Game/Strings.cs`: keys `biome.air` and `biome.virus` in both languages.
- [x] **B3.** `SaveData.Biome` (`Assets/Scripts/Runtime/Game/SaveData.cs`) is ranged on `BiomeTheme.Count - 1`: nothing
  to change, check that a saved value of 3 or 4 survives a restart.
- [x] **B4.** Sweep for arrays and switches sized for three biomes. Known sites (search of 2026-12-03):

| File | What is per biome |
|---|---|
| `Runtime/Actors/CharacterRecolor.cs` | `SourceHueDeg`, `WindowDeg`, `KeepsOriginal`, `HasOutline` |
| `Runtime/Actors/PearlView.cs` | `portraits`, `faces` (arrays of 3), `portraitNames`, `faceCenterY`, `faceBubble`, `faceHull`, `faceEye`, `faceLimb`, the `fire` special case of `UpdateFace` |
| `Runtime/Actors/RetractionView.cs` | two `theme.Id == BiomeId.Liquid` tests (liquid neck, glint shape) |
| `Runtime/Audio/Sfx.cs` | clip set factory, `BedVolume`, arrays sized on `Count` |
| `Runtime/Biomes/BiomeFx.cs` | `ComponentTypeOf` |
| `Runtime/Biomes/BiomeTraitTable.cs` | `Table` (3 lines), `Letters` |
| `Runtime/UI/BiomePreview.cs` | `Paint` switch |
| `Runtime/UI/MenuScreen.cs` | `cards`, `logoSprites`, card row constants |
| `Runtime/View/GroundPictures.cs` | `BiomePicture` (3 names) |
| `Runtime/Game/GameSession.cs` | `CharacterDraw` (shuffle of `Count` biomes) |
| `Runtime/Render/BiomeMixRenderer.cs` | one slot per biome |
| `Runtime/Probe/PlayerProbe.cs`, `DevShot.cs`, `EuropeShot.cs` | `-biome` help and error texts |

### 6.2 Themes (the definition of each biome)

- [x] **T1.** `Assets/Scripts/Runtime/Biomes/AirTheme.cs` and `VirusTheme.cs`, on the model of `FireTheme.cs`: `Id`,
  `NameKey`, the three shader names, `PlayerColors` (a clone of `Palette.Colors`, decision D3), `SecondaryColors` (4),
  `Ground`, `OutsideArena` (`Palette.OutsideArena`, shared by every biome), `UiAccent`, `FillDuration`, `BloomOnHigh`
  and its settings, `ShaderParams`.
- [x] **T2.** Write the visual specification of each biome in the contract, in the format of sections 25.3 (Fire) and
  25.4 (Electricity): ground, player colors, domain interior and edge, thread, pearl, fill, cut, elimination, pocket
  stripes, sounds. The directions below were validated by the designer (decision D4); the fill durations and the exact
  ground colors remain to tune on screenshots:

| Element | Air | Virus |
|---|---|---|
| Ground | deep dusk sky, dark and desaturated so the four colors read | dark culture medium, near black with a plum tint |
| Domain interior | a foam of soap bubbles in the player's color, slow drift (2026-12-04; first a bank of mist) | living tissue: packed cells with membranes, slow pulse |
| Domain edge | loose small bubbles that leave the foam, a thin iridescent rim | budding cells that swell and divide along the border |
| Thread | a ribbon of air current, a string of small bubbles | a filament of linked cells |
| Pearl (bead shader) | a small soap bubble with a moving iridescent film | a small spiked cell |
| Fill | mist rolls in from the return point, about 0.45 s | cells multiply across the area, about 0.50 s |
| Cut | a gust runs along the ribbon, the bubbles pop one by one behind it | an antibody pulse runs along the filament, the cells behind it burst |
| Elimination | the bubble pops, the mist thins out | the tissue dries and flakes |
| Bloom on High | off (soft, not emissive) | on (glowing membranes) |
| Sounds | airy whoosh, bubble pops, soft wind bed | wet organic squelch, bubbling bed, low throb |

  Constraints inherited from sections 25.2 and 25.5: one color per player, the four colors clearly distinct, home,
  pending pocket and rival domain identifiable, the retraction front the brightest moving thing during a chase.

### 6.3 Shaders

- [x] **S1.** Three shaders per biome in `Assets/Resources/Shaders/`: `AirComposite`, `AirBead`, `AirOverlay`,
  `VirusComposite`, `VirusBead`, `VirusOverlay`. Each is a thin `.shadergraph` with a fixed-GUID `.meta` plus an `.hlsl`
  that includes `LiquidCommon.hlsl`, cloned as described in [SHADERGRAPH_TEMPLATE.md](SHADERGRAPH_TEMPLATE.md).
- [x] **S2.** Each composite must keep what every composite keeps (contract 25.2): the same `_PIO_*` globals, the fetch
  budget of 12.2 item 4, the fill front driven by `_PIO_RevealTime`, the ground picture (`PIO_GroundPicture`) and the
  arena frame (`PIO_ArenaFrame`) of `CountryDistance.hlsl`, the pending pocket stripes.
- [x] **S3.** Shader policy of contract 12.1 and 26.1 (forward pass at target 2.0, no screen-space derivative inside a
  branch: the `WaveC_*` tests parse every branch body of the biome shaders).
- [ ] **S4.** Biome mix: `BiomeMixRenderer` draws a bot's domain with the composite and the palette of the bot's biome.
  Check both new composites in that path, in both directions (a new biome as the round, and as a guest in another round).

### 6.4 Characters

- [x] **C1.** `PearlView.cs`: extend the per-biome tables. The two new faces are the Electric face file, so `faceHull`
  and `faceEye` reuse the Electric values. `faceBubble`, `faceLimb` and `faceCenterY` must be measured on the new bodies
  (largest disc inscribed in the round part of `Body.png`, in sprite units where one unit is the texture width).
- [x] **C2.** Body scale. The new bodies are square (1254 x 1254) and their ball fills a larger share of the image than
  the current ones (1536 x 1024 for Liquid). Size the sprite so the ball has the same on-screen radius as the others;
  the virus spikes and the bubble's three drops extend beyond that radius.
- [x] **C3.** `CharacterRecolor.cs`: add the values of section 3 to `SourceHueDeg` and `WindowDeg`, the two cases of
  `KeepsOriginal`, and a per-biome sign for the bright side of the image (`+1, +1, +1, -1, +1`) multiplied into the
  direction `hues.w`. Do not derive that sign from the source hue: a derivation from luminance gives the wrong sign for
  the virus at 315°. The shader itself needs no change.
- [x] **C4.** Outline: `HasOutline` is true for Liquid only. Both new bodies carry their own bright rim; check them on a
  domain of their own color before deciding on an outline.
- [ ] **C5 (optional).** Brighten dark hearts for a yellow target (the mustard bubble) by lifting the value for yellow
  targets, per biome so the three existing characters do not change.

### 6.5 Effects and audio

- [x] **F1.** `Assets/Scripts/Runtime/Biomes/AirFx.cs` and `VirusFx.cs` (base class in `BiomeFx.cs`, new cases in
  `ComponentTypeOf`). Particles capped at 200 per biome, materials from the biome's overlay shader (contract 25.5).
- [x] **F2.** `RetractionView.cs`: decide for each new biome whether it draws the liquid neck and which glint shape.
- [x] **U1.** `Assets/Scripts/Runtime/Audio/AirSfx.cs` and `VirusSfx.cs` implementing `ISfxClipSet` (and the variant
  interface used by `FireSfx` and `ElectricSfx`), synthesized, no audio asset. New cases in the factory and in
  `BedVolume` of `Sfx.cs`; ambience accents as for Fire and Electric (contract 16).
- [x] **U2.** Music: `MusicPlayer` plays `Music/menu` and `Music/game` whatever the biome. Nothing to do unless a track
  per biome is wanted, which would be a new feature.

### 6.6 Main menu

- [x] **M1.** `MenuScreen.cs`: five cards on two rows of three slots (decision D2). The arrays follow
  `BiomeTheme.Count`; the layout does not (`CardWidth`, `CardSpacing`, `CardRowWidth = 962`, `CardsY`, the scrim
  extents, `FitCardRow` and `CardRowScale`). Row 1 holds Liquid, Fire and Electricity; row 2 holds Air, Virus and, in
  the third slot, the skill tree button (`treeButton`, today placed at `TreeButtonX` beside the play button, with its
  glow, badge and label). Move the swatches, the play button, the side buttons and the scrim to make room for the
  second row. When the skill tree button is hidden, center the two cards of row 2 (open point of section 4). Check
  narrow safe areas (the robust-08 scaling must now cover both rows).
- [x] **M2.** Title: the wordmark is loaded from `UI/logo_` + command name for every biome, and the crossfade on a biome
  change already exists. Once `logo_air.png` and `logo_virus.png` exist (task A3) the title follows the selection. The
  import settings of `logo_*` are applied by `Builder.cs` from the file name prefix.
- [x] **M3.** `BiomePreview.cs`: `PaintAir` and `PaintVirus`, 128 x 80 procedural tiles in the theme's colors (drifting
  mist with a bobbing bubble; pulsing cells with a spiked cell).
- [ ] **M4.** Background of the menu: there is no menu picture, the attract match runs behind in the selected biome
  (`GameDirector.SelectBiome`). It follows the selection as soon as the theme and the shaders exist. Check the legibility
  of the title and the cards over the two new looks (the navy scrims are fixed colors).

### 6.7 Ground pictures

- [x] **G1.** `GroundPictures.cs`: `BiomePicture` becomes, in `BiomeId` order, `water-ripples-tile`, `embers-tile`,
  `electronics-tile`, `clouds-tile`, and the new Virus tile (decision D5; the Liquid entry changes from `clouds-tile`).
  Add a `Known` entry for the Virus tile (name key, tile size in world units, brightness) and its `ground.*` name key
  to `Strings.cs` in both languages.
  The default choice is Random, so every tile of the folder can appear under any biome: check the new tiles under the
  five biomes, and the old tiles under the two new ones.

### 6.8 Powers, traits, biome mix

- [x] **P1.** `BiomeTraitTable.cs`: `Table` and `Letters` have three entries and several masks use
  `(1 << BiomeTheme.Count) - 1`. Add two lines (empty: the new biomes hold no power) and two letters (`A`, `V`). The
  canonical text of the trait matrix changes: check that a saved matrix from before still parses.
- [x] **P2.** `PowerSettings` presets (Classic, Liquid, Fire, Electric) are data and independent of the biome list: no
  new preset is required.
- [x] **P3.** `GameSession.CharacterDraw` shuffles `Count` biomes: with five, the draw of a given seed changes (view
  only, the simulation hash is not concerned). Update the comments and any test that pins a draw.

### 6.9 Tools, probe, tests

- [x] **V1.** `tools/verify.ps1`: steps `probe-air`, `probe-virus`, `traits-air`, `traits-virus`, the `$PerfBiomes` list
  and a cost ratio limit for each new composite. Default biome lists of `tools/europe_shots.ps1` and
  `tools/logo/menu_shots.ps1`.
- [ ] **V2.** Tests that name the biomes and will need new cases or new expected counts: `BiomeTests`, `FireBiomeTests`
  (as a model), `WaveC_BiomeElectricLiquidTests`, `WaveC_BiomeFireTests`, `WaveC_ActorsTests`, `WaveC_AudioTests`,
  `WaveC_UiTests`, `WaveD_TraitsInfraTests`, `AudioReworkTests`, `SfxTests`, `DemoScenarioTests` (EditMode) and
  `BiomeMixShotTests`, `BootTests`, `CharacterShotTests`, `CoinShotTests`, `GroundPictureShotTests` (PlayMode).
- [ ] **V3.** New test values worth adding: the recolor parameters of section 3 for the two biomes, five cards and five
  wordmarks in the menu, `Parse` and `CommandNameOf` round trip for the two ids.

### 6.10 Documentation

- [x] **K1.** `docs/CONTRACT.md`: sections 25.1 and 25.2 (five biomes, enum, command names), two new subsections for the
  looks (task T2), 15.2 (menu cards), 15.9 (ground pictures), 16 (audio).
- [x] **K2.** `docs/BIOME_TRAITS.md` (assignment table), `docs/GAME_OVERVIEW.md`, `docs/skills/SKILLS_CONTRACT.md` and
  `docs/powers_api.md` (the biome mix says "the three biomes").

## 7. What follows the biome selection (acceptance of the menu)

| Element | Mechanism | Work needed |
|---|---|---|
| Card highlight | `MenuScreen.TickCards` | M1 |
| Title wordmark | `logo_<command name>.png`, crossfade | A3, M2 |
| Attract match behind the menu | `GameDirector.SelectBiome` then `BiomeTheme.SetCurrent` | T1, S1 |
| Ground under the match | `GroundPictures` (Random by default, per biome with Auto) | A4, G1 |
| Color swatches and the play button | `Palette.ColorAt` reads the theme | T1 |
| Characters | `PearlView` and `CharacterRecolor` | A1, A2, C1 to C4 |
| Sounds | `Sfx` and the biome's clip set | U1 |

## 8. Checks before calling it done

- The five biomes can be picked, saved and restored; `-biome air` and `-biome virus` work on the command line.
- Each new character on its four colors matches the board of section 2, on its own domain and on a rival's.
- The four player colors stay distinct in both biomes; pocket stripes and the chase front read clearly.
- Biome mix on: a bot of each new biome inside a round of each old biome, and the reverse.
- Low, Medium and High quality tiers; a narrow phone safe area for the five cards.
- A built player, not only the editor (shaders loaded from `Resources`, the two new wordmarks, the new tiles).

## 9. Order of work

Decision D7: one delivery. The two biomes become selectable in the menu only when everything below is done; there is
no release where they are drawn with the Liquid look. The fallback of `BiomeTheme.LoadShader` to the Liquid shaders
stays a safety net, not a milestone.

The steps below are a working order inside that single delivery:

1. **Registry and data.** B1 to B4, T1, T2, P1, P3, G1, A6.
2. **Characters.** A1, A2, C1 to C4.
3. **Look.** S1 to S4, F1, F2.
4. **Sound.** U1.
5. **Menu.** A3, M1 to M4.
6. **Closing.** V1 to V3, K1, K2, the checks of section 8.

## 10. As built (2026-12-03)

Seven packages wrote the code, shaders, art and tools on 2026-12-03 (menu, characters, plumbing, audio, logos, air look,
virus look), then the documentation. A ticked task above is written, not verified: no Unity compile, import, test run,
build or screenshot was made, and none of the checks of section 8 has been done. Tasks still open: S4 and M4 (checks in
the game), C5 (optional, not done), V2 and V3 (tests, being updated separately at the time of writing).

### 10.1 Deviations from this brief

- **A4.** The Virus tile is `cells-tile.png`, generated by a script (toroidal Voronoi cells with a periodic warp, plum
  and violet, mean sRGB about (21, 12, 26)), not drawn; the generator is not kept in the repository. Its `Known` entry:
  key `ground.cells` ("Cellules" / "Cells"), 18 units per tile, brightness 1.
- **A1.** Besides the detached contour and the specks, the soft edge pixels were recolored from their opaque neighbours
  and the transparent pixels filled with the nearest kept color (up to 8 px), so bilinear sampling pulls in no halo
  color. The opaque art is unchanged.
- **C1, C2.** The measured ball radii were scaled by 0.9838 (the ratio the same measure gives on the three older bodies)
  so they sit on the same scale. Body scale is a new per-biome table, `PearlView.BodyScale` = ReferenceBall / ball,
  where ReferenceBall is the mean of the Liquid and Electric balls (Air about 0.682, Virus about 0.723).
- **M1.** `CardRow` became one 962 x 540 block holding both card rows and the skill tree button, so the robust-08
  scaling covers all of it. Everything under the title moved (title 340 to 270, `CardsY` 1150 to 1250, swatches 745 to
  632, JOUER 480 to 415, Options / Powers 285 to 222, best line 150 to 95); the title to 'Biome' label gap fell from 103
  to 73 units (tests ask for 60). `TreeButtonX` and `TreeButtonRise` were removed. Open point of D2 settled as assumed:
  with the skill tree button hidden, Air and Virus are centered (x -160 and +160).
- **U1.** The DSP blocks of the two new clip sets live in one shared file, `Runtime/Audio/SfxBiomeSynth.cs`, instead of
  two more private copies; Fire and Electric are untouched. Bed volumes: Air 0.09, Virus 0.11.
- **F2.** Air and Virus behave like Fire and Electricity in `RetractionView` (no liquid neck, `GlintShape`); only
  comments changed there.
- **V1.** `traits-air` and `traits-virus` run with `-emptyLine`: since their trait line is empty, `-traits default`
  must give the classic set and the classic hash. The `perfslope` ratio limits for Air and Virus (1.6) are provisional.
  `tools/europe_shots.ps1` keeps its single default biome (`liquid`); only its usage text lists five.
- **Shader graphs.** `AirBead` clones the `ElectricBead` graph (it has the world position input); the other new graphs
  clone the Fire graphs.

### 10.2 Open points

- **Bud size of Virus (fixed on 2026-12-03).** `VirusComposite` reads `_PIO_BiomeParams.z` as a bud size factor (1 = the
  designed buds, capped at 1.1) while `VirusTheme` sent 0.42, an earlier field amplitude. The theme constant is now
  `BudSize` = 1. Lower it if the buds look too large once seen in the game.
- **Not compiled by Unity.** The six graphs were not imported by the editor, and neither ShaderCheck nor the GLES3
  compile of their forward passes has run (the `.hlsl` were only checked with the Windows SDK `fxc`, Direct3D). An
  earlier ShaderCheck run deleted the first Air graph `.meta` files as orphans; they were rewritten with the same GUIDs.
  Run ShaderCheck again.
- **Air look to tune on screen:** the foam of the domain (2026-12-04, never seen in the game: bubble sizes and density,
  how much a bubble veils the ones behind it, line and glint strength, how readable the player's color stays, the cost
  of the two or three layers of bubbles against the 1.6 limit of the perf step), the loose bubbles past the edge (they
  may read as noise or be too faint), film line and sheen strength, fill paleness and crest, thread strands, bubble size and
  density, ground #1A2036 against the lilac player, star brightness, bank shadow, gust size and AirFx rates, the
  droplet wisps once their bubbles have popped.
- **Virus look to tune on screen:** bud size, density and behavior on tight curves and corners; the thread reads as a
  scaly chain more than a string of beads in the offline preview; membrane brightness and bloom on High; fill pace of
  the swelling cells against the 0.50 s wave; the pink halo of the antibody pulse next to the lilac player and the
  luminance caps (0.62 composite, 0.68 bead) against the "front is the brightest moving thing" rule.
- **Characters:** the import of the four new textures, the look in game and the turned (sideways) face on the new
  bodies are unverified (the face containment was simulated for the front view only). C5 (the mustard bubble on
  saffron) is not done.
- **Menu:** the two-row layout is arithmetic only; the previews were not rendered; legibility of the title and cards
  over the Air and Virus attract matches (M4) and a narrow phone safe area are unchecked.
- **Ground:** `cells-tile` against the four colors (especially lilac #8E6CEF) is unchecked; `Brightness` in `Known` can
  tune it. The new tiles under the five biomes and the old tiles under the two new ones are unchecked.
- **Audio:** measured by an offline probe only, never listened to.
- **Biome mix (S4):** both new composites draw nothing for a player at fade 0, but neither direction (a new biome as
  the round, as a guest) has been seen. The mix now costs up to three extra full-screen composites in a round and four
  in the attract match; the cost ratios of the new composites are not measured.
- **Tests (V2, V3):** existing tests assume three biomes (for example `BiomeTests` asserts `Count == 3`,
  `GroundPictureShotTests` expects `clouds-tile` for Liquid, `BiomeMixShotTests` expects two other biomes) and were
  being updated separately; `verify.ps1` and the shot scripts were not run.
- **Save:** a saved biome 3 or 4 surviving a restart (B3) holds by code reading only.
