# Bonus levels, third version: rule v2.15

Written 2026-12-05 by the lead. Audience: the agents that rebuild the bonus levels, then anyone who maintains them.
This document OVERRIDES section 10 of docs/BONUS_LEVEL_PLAN.md (the three games of rule v2.11). Everything of section 9
of that plan that is not a game stays as it is: the trigger (one level every 2 first wins, played only right after the
victory), the wallet, the shop, the post-level screen, the coin look, the animated bonus ground.

## 1. Why

The designer played the three games of rule v2.11 on a phone and on Windows. Verdict, in the designer's words: the levels
are "not fun at all" while a bonus level is a REWARD and must be "extremely fun".

| What was wrong | Where |
|---|---|
| Everything is slow. The view is far away, which makes it look even slower. | all three games |
| The runner cannot be controlled on a phone: a small swipe sends the pawn sliding sideways for good, while the coins are in straight lines. | runner |
| A block sticking out of a wall holds the pawn for as long as it stays behind it. | runner |
| Not a real maze, no challenge, coins everywhere. | maze |
| "Just picking things up": nothing to remember. | loop |
| The only good thing: the animated grounds. Keep them. | all |

## 2. Principles (every game)

1. **Fast.** The pawn moves at 2 to 4 times its round speed (round speed: `Tuning.PawnSpeed` = 6 u/s). Never under x2.
2. **Close.** The camera stays near the pawn (see each game). A wide view is only allowed as a short opening shot.
3. **Never stuck, never dead.** Nothing may stop the pawn for more than an instant and nothing may eliminate the human.
4. **Controllable with one thumb.** Every game must be comfortable on a phone held in one hand, and with a keyboard or a
   mouse on Windows.
5. **It ends with a bang.** A level has a climax (a finish line, a chest that opens, the last piggy bank) and may end
   before its time is up (`GameDirector.EndBonusLevel`). Time up is only the fallback.
6. **Juice.** Coins fly to the counter, counters pop, the screen answers what the player does (existing effects and sounds
   first; a new sound only through the project's code-generated sounds, never a new audio file).
7. **The animated bonus ground stays** the floor of every bonus level (`BonusGround`, its colours, its walls).
8. **Zero binary asset.** Everything new is drawn by code or shader, like the coin and the ground.
9. **Readable.** At these speeds the pawn, the coins and the walls must stand out at a glance.

Numbers in this document are starting values. An agent may change them to make its game better and reports what it chose.

## 3. The games and their rotation

`BonusLevelRules.ModeOf(levelIndex)`: **Runner, Maze, Piggy**, Runner... Two consecutive levels never play the same game.

| Mode (enum value) | Name on the intro card (fr / en) | One line |
|---|---|---|
| `Runner` = 1 | SLALOM / SLALOM | A winding downhill track at full speed; the pawn follows the thumb. |
| `Maze` = 2 | LABYRINTHE AU TRÉSOR / TREASURE MAZE | A real maze seen from close; a big chest in the middle pays 50 coins at once. |
| `Piggy` = 4 (new) | CASSE-TIRELIRES / PIGGY SMASH | The real game in god mode: invincible and very fast, burst the piggy banks by cutting their trails. |

`Field` = 0 (open field of rule v2.7) and `Loop` = 3 (round-up) are RETIRED: their code and tests stay, they are out of the
rotation and out of the hidden list of the country screen. `-bonusmode` still accepts them.

Player texts never say "boost" (say "bonus de vitesse", "turbo").

### 3.1 Economy

Same wallet and prices as before (`CoinsPerCredit` 20). Target for every game: a good run pays 60 to 90 coins, a perfect one
at most about 110, a poor one still 15 to 25 (a bonus level never feels like a punishment).

## 4. SLALOM (rework of the runner). Agent BS

**Fantasy:** a giant slalom downhill. Speed, flow, coin ribbons, a finish line.

- **Track.** No more block. A corridor that WINDS (S-curves of varying width and rhythm, a few narrow chicanes, a few wide
  bowls). It has an end: a finish line. Every wall face the pawn can meet makes at most about 35 degrees with the forward
  axis (+y), so that sliding along a wall keeps most of the forward speed: the pawn can never be held (principle 3).
  A wall costs nothing but the racing line.
- **Control (the core of the rework).** The pawn runs forward by itself. The player only places it sideways, and the
  pawn's x FOLLOWS the control:
  - touch: relative drag. While a finger is down, moving it by d pixels moves the pawn's target x by the same distance
    on screen (1:1, maybe a little more). Lifting the finger keeps the target where it is, so the pawn runs straight.
    A new touch anywhere starts a new drag (no jump).
  - mouse: the same drag with the button held; keyboard: Left / Right (and A / D, Q / D) move the target at a fixed
    sideways speed while held.
  - the pawn reaches its target fast (the full track width in about 0.35 s at most) and then goes STRAIGHT. This is the
    answer to "a small swipe sends me sliding for good".
  - It stays a deterministic Core rule: the controller hands the simulation a target x; the heading of each tick derives
    from it (within the cone around the axis). No rule of a normal round changes (switchable, off by default).
- **Speed.** A ramp from about x2 to about x3.5 over the run (`SimConfig.SpeedRamp*`).
- **Coins.** About 120 on the track, in continuous ribbons that draw the ideal line through the curves (close spacing, so
  the pickup sound becomes a roll), alternative lines for the brave (a tight inside line with big gains).
- **Extras, in this order of priority** (build the first ones well before adding the next):
  1. Slalom gates: pairs of poles on alternating sides. Passing a gate pays a few coins and builds a streak shown on
     screen (x2, x3...); a missed gate resets the streak. The streak multiplies the gate coins only.
  2. Turbo strips on the floor: a short burst of extra speed and a visual rush.
  3. A finish line with a final payout that depends on the streak or on the gates passed.
- **Camera.** Follows the pawn sideways (softly), the pawn in the lower third, about 16 u across at the start and a
  little wider as the speed rises; a light look-ahead into the next curve is welcome.
- **End.** At the finish line (`GameDirector.EndBonusLevel` with a short beat), or at time up (about 30 s).

### 4.1 As built (agent BS, 2026-12-05)

**Control (Core, `SimConfig.Slalom`, `Core/Sim/SlalomSteer.cs`, null by default, not hashed).** Each tick the pawn moves
forward along +y by its full tick step (PawnSpeed x ramp x turbo) PLUS a sideways move toward the target x handed by its
controller (`ISlalomPilot`; `ExternalController.TargetX`): at most `LateralSpeed` 40 u/s, and at most the step x tan 75
degrees (the cone). Steering never costs forward speed; once the target is reached the pawn runs exactly straight. The
heading is the direction of that move (no turn rate). `ExternalController` clamps `TargetX` into the corridor's free span
over [y, y + 1.5 u] at every poll (`ISlalomCorridor`, `BonusTrack.SpanAt`, 0.9 u off each wall), so a drag past a wall is
absorbed and the next drag back moves the pawn at once; with that clamp a steered pawn never touches a wall. Runtime
(`Runtime/Input/SlalomSteering.cs`, run by `SteeringInput` instead of its stick): touch = relative drag, gain 1.15 (the
target moves 1.15 x the finger on screen, through the camera), dead zone 0.03 in, a new touch anywhere starts a new drag;
mouse = the same drag with the left button; keyboard = Left / Right, A / D, Q / D at 22 u/s. The first deliberate input
also sets `Desired` (straight ahead) only to open the ready gate.

**Never held.** Walls: every wall face within 30.1 degrees of +y by construction (`BonusTrack.MaxWallSlope` 0.58, a
piece is never shorter than pi (|dx| + |dw| / 2) / (2 x 0.58)); only the bottom wall (behind the start) and the top wall
(60 u after the finish) are flat. The move goes through `Arena.Step` in sub-steps of at most 0.4 u with no hold angle; a
sub-step that would lose half its forward progress (a push across a leaning wall) runs straight instead, and one stopped at
a bend of the outline finishes its forward part with `Arena.FollowBorder`. No block anywhere.

**Track** (`Core/Sim/BonusTrack.cs`, rewritten): start straight (22 u), then a gate piece, then 9 shuffled pieces with no
kind twice in a row (3 more gate pieces, 2 chicanes, 2 bowls, 1 turbo straight, 1 wave), then a turbo straight before the
finish, then a 60 u run-out. Widths: 12 (start, run-out), 11 (usual), 7 (chicanes, three quick bends of 3 to 4 u), 16
(bowls, one long bend of 6 to 9 u). Centre line kept within 15 u of x = 0. About 420 u from start to finish, nominal
finish time 25.6 to 26.1 s; the ramp ends exactly there.

**Numbers.** Speed ramp x2.0 at the start to x3.4 at the finish (`SpeedRampSeconds` = the nominal finish time), then
flat; turbo strips (5 u long, 60 % of the corridor width, 2 per track) give the Boost for 1.3 s at x1.4 (the level's
`BoostSpeedFactor`), with the usual Boost aura and SpeedUp sound. Duration 30 s (time up is the fallback; every pilot of
the tests finishes in 25 to 26 s). `HeadGrace` 3 u in the level (the sideways move counts in the HeadGrace check; the
pawn never trails). Ownership grid 1536 cells per side (cells about 0.33 u).

**Coins and gates.** 81 coins: a 4-coin warm-up line, 3 coins leading into each of the 8 gates (the ribbon weaves
through them), 7 dense coins on the centre line of each chicane, a brave apex-to-apex line of 9 dense coins near the
walls of each bowl with a sparse safe line of 4 in the middle, 4 coins leading onto each turbo strip, 5 across the wave.
8 slalom gates (4 gate pieces x 2) alternate sides; poles 4 u apart; passing = the head centre crosses the gate line
between the poles. A gate pays min(streak, 3) coins (x1, x2, x3, x3...), a missed gate resets the streak; the finish pays
2 + the gates passed (`Core/Sim/SlalomScore.cs`). Most a run can get from gates and finish: 31
(`GameSession.BonusExtraCoinsPossible`). Measured over 12 seeds: a perfect pilot 77 coins + 31 = 108, a pilot that skips
the brave lines 100, a pawn that never steers about 30 (21 to 26 coins + 2 to 14).

**Camera** (`Runtime/View/SlalomCamera.cs`, the Runner branch of `CameraRig.StepBonusView`): 16 u across in portrait at
x2, + 2.2 u per unit of speed factor up to 21 u (19 u at x3.4, 21 u during a turbo at the top speed), the pawn at about 29 %
of the screen height, x following the pawn and leaning 35 % toward the corridor centre 0.7 half heights ahead (at most 28 %
of the width). Landscape: 1.5 x the width tall.

**Runtime** (`Runtime/Game/SlalomLevel.cs`, `SlalomDriver.cs`, attached through `BonusLevelView.Attach`): gates drawn as
two poles and a banner (red and blue in turn, gold flash and sparkles when passed, grey when missed), turbo strips as rows
of rippling chevrons on a glow, the finish as a chequered band with two gold poles, all in one overlay `QuadBatch`;
its own canvas shows "SÉRIE x3" and "Portes 3/8" under the coin counter, "+2" or "RATÉ" at a gate, "TURBO !", then
"ARRIVÉE !" with "+10 pièces". Gate: haptic 12 ms and the toast tick; finish: haptic 40 ms; the level ends 1.8 s after
the finish line (`EndBonusLevel(1.8, freeze: false)`: the pawn glides on in the run-out).

**Small edits in shared files.** `SimConfig` (the `Slalom` field), `EventResolver` (polls the target, the slalom move and
turbo in step 1, only with `Slalom`), `Simulation` (validates `Slalom`, its term in the HeadGrace check, ends a turbo's
Boost), `ExternalController` (`TargetX`, `Corridor`, `ClampTarget`), `BonusLevelSession` (`CreateRunner`,
`RunnerGridCells`, the `BonusLevelView.WallDistance` field: the track's cheap signed distance), `BonusGround` (two lines:
the wall map reads `WallDistance` when set; with `Arena.SignedDistance` the ~400-vertex outline cost about 200 M segment
tests at the level start), `CameraRig` (the Runner branch calls `SlalomCamera`), `SteeringInput` (hands the frame to
`SlalomSteering` in a slalom), `BonusLevelTexts` (runner texts), `BonusLevelRules` (the doc of `Runner`).

**Tests.** Core `SlalomTests` (40 seeds: simple counter-clockwise polygon, every wall face within 35 degrees, coins, gates,
turbos inside; the fast distance and the span against the arena; the control: target reached at the lateral speed then
straight, forward speed untouched, same positions at 30 / 60 / 144 Hz within 1e-6 u without ramp and 0.4 u with ramp and
turbo; off by default with an identical StateHash; the turbo; a 35-degree wall pushed across at every rate; config
checks; the clamp; the score; a brave and a timid pilot on 12 tracks finish before 28 s, never held (each tick at least
half the forward step), pass 7 or 8 gates; a pawn that never steers and a still thumb reach the finish on 12 tracks; a
pilot at every tick rate). `BonusModesTests` (the old runner tests removed, the ramp test on the new factors). EditMode
`SlalomSessionTests` (the session, a run paid like the driver, camera math, input math, texts). PlayMode `SlalomShotTests`
(`TestResults/slalom_start.png`, `slalom_gate.png`, `slalom_turbo.png`, `slalom_finish.png`). `BonusModeShotTests` and
`BonusModeSessionTests` lost their runner parts.

**Not verified (needs a play session on a phone).** The feel of the drag gain and of 40 u/s sideways; whether x2 to x3.4
is fast and fun enough or too fast in the chicanes; the camera width and lean; the readability of the poles, banners and
chevrons over the animated ground (and in the other biomes, whose overlay shaders style the shapes); the HUD layout
(the streak chip under the coin counter); the wall map build time on a phone; whether a gate sound is missed (`Sfx` has
no public cue for a level's own sounds: only the toast tick and haptics are used).

## 5. LABYRINTHE AU TRÉSOR (rework of the maze). Agent BM

**Fantasy:** lost in a real maze, a compass needle pulling toward a huge chest; opening it is the jackpot.

- **Maze.** A real one: larger than today (about 13 x 13 to 15 x 15 cells), long winding corridors, real dead ends, one
  way to the room that is long enough to be a search (about 25 to 45 cells) but always doable in the time by a player who
  takes a few wrong turns. The start is on the rim, the treasure room in the middle. It stays one simple polygon
  (`ArenaPolygon` has no hole): a perfect maze.
- **Speed and view.** The pawn runs at about x2.2 and slides along the walls as today. The camera FOLLOWS the pawn from
  close (about 22 u across: four to five corridors). Opening shot: the whole maze for about 1.5 s during the ready gate,
  then a quick zoom onto the pawn (the player gets a glimpse of the way, not a map to study).
- **Finding the way.** A golden compass (an arrow at the edge of the screen, or around the pawn) points at the chest and
  shows how far it is. If the existing minimap can show the maze cheaply, add it; the compass is the required part.
- **Coins.** VERY FEW: at most about a dozen single coins, in some dead ends (a consolation for a wrong turn, never a
  trail that gives the way away).
- **The chest.** One big treasure chest in the room, drawn by code (a box, a lid, gold trims; it must read as a chest at a
  glance and look precious: glow, sparkles). Touching it: the level freezes, the lid opens, coins burst out and fly to
  the counter, "+50" pops big, a fanfare; then a time bonus counts up (+1 coin per second left, shown as "+N RAPIDITÉ").
  Then the results. The 50 coins and the time bonus are paid through `GameSession.AddBonusExtraCoins`
  (`BonusExtraCoinsPossible` = 50 + the whole duration).
- **Time.** About 45 s. At time up without the chest: the level ends as before, with the few coins picked.

### 5.1 As built (agent BM, 2026-12-05)

| Topic | Built |
|---|---|
| Maze | `BonusMaze`: 13 x 15 cells (66 x 76 u, pitch 5 u, corridors 4 u, walls 1 u), a 3 x 3 treasure room in the middle with ONE door. The cells outside the room are a perfect maze (growing tree, `Winding` 0.72: long winding corridors and about 30 dead ends). The door is picked among the room's 12 possible doors so the way from the start is 28 to 42 cells (median 33 over 120 levels); the seed is retried otherwise. Start: the bottom middle cell (on the rim), heading up. One simple polygon (checked: its area is exactly the open space). |
| Speed | x2.2 (13.2 u/s) as a flat `SimConfig` speed ramp (`BonusLevelRules.MazeSpeedFactor`), turn rate 720 deg/s (`MazeTurnRateDeg`, turning radius about 1 u in 4 u corridors). No new Core rule. |
| Time | 45 s (`BonusLevelRules.MazeDuration`). A perfect pilot reaches the chest in 10 to 15 s, so 30 s are left for wrong turns. |
| Camera | `BonusCamera.Maze` (value 5): the whole maze for 1.5 s at the first ready gate (shorter if the player starts at once), a 0.55 s zoom (log-scale), then a close follow 22 u across in portrait (22 u high in landscape), 2.2 u look-ahead along the heading, half-life 0.07 s, kept within the maze plus 3 u. During the chest's opening it leans toward the chest and closes in to 0.78 of the width. |
| Coins | At most 8 single coins, one per deepest dead end (at least 2 cells off the way, two coins at least 4 cells apart along the corridors), never on the way. |
| Chest | `TreasureChestPayout` (Core, pure, no simulation rule): touched when the head is within 2.6 u of the room centre. Pays 50 + 1 coin per second left (rounded up like the countdown), once. `BonusExtraCoinsPossible` = 95. Drawn by code (since the same day a 3D model, see 5.2; first version: `TreasureChestArt`, pure pixel code; `TreasureChestView`): wooden box with planks, gold bands, straps, corner plates, lock plate and keyhole, domed lid, a coin mound with three gems once open, a dark outline, a breathing gold glow, twinkling sparkles, a wiggle every 2.6 s; once open a fan of light rays. 10 lid frames of 256 px and the rays, all drawn on a worker thread (the closed frame first, on screen a few frames after the level start). About 5 u across. |
| Opening | `TreasureChestLogic` + `TreasureMazeDriver` (attached through `BonusLevelView.Attach`): the touch calls `GameDirector.EndBonusLevel(sequence, freeze)`; 0.22 s shake, lid over 0.42 s with the win jingle, 24 coins burst out and fly to the HUD counter (landing 1.33 to 2.02 s, the 50 coins paid as they land, a rising chime each), "TRÉSOR !" then "+50" pop big, from 2.15 s "+N RAPIDITÉ" counts up coin by coin (0.04 s each, 0.35 to 1.3 s), 0.85 s hold, results. Whole sequence 3.4 to 4.3 s. Everything is paid before the results (and flushed if the session goes away early). |
| Compass | A gold 3D needle circling the pawn at 175 px, pointing at the chest, with the straight distance ("34 m") under it; it beats faster when near, fades out in the room (7.5 u); hidden at the first ready gate (opening shot, then the intro card above the pawn), during the pause and the opening. No minimap: a map of the maze would turn the search into reading a map. |
| Economy | Perfect run about 50 + 33 + 0 to 3 coins = 85; a run with a few wrong turns (chest at about 25 s) 50 + 20 + 2 = 72; time up without the chest only the 0 to 8 coins picked. |
| Sounds | Existing code-generated clips only (`SfxSynth`): CoinChime, WinJingle. |

Tests: `TreasureMazeTests` (Core, 120 seeds: polygon, perfect maze, one door, every cell reachable, start on the rim, way length, coins in deep dead ends never on the way; the way walked in the simulation at x2.2 within half the time; the payout once; time up pays only the coins picked; the sequence pays everything progressively), `TreasureMazeSessionTests` (EditMode: session values, the chest logic without rendering, flush, time up, camera math), `TreasureMazeShotTests` (PlayMode, pictures `TestResults/treasure_maze_*.png`). The maze parts of `BonusModesTests`, `BonusModeSessionTests` and `BonusModeShotTests` were removed or adapted.

Level start (fixed 2026-12-05 after the lead's PlayMode failure: the gate opened before the opening shot). The ground's wall map (280 x 320 texels) read `Arena.SignedDistance`, about 270 polygon edges per texel: 100 to 450 ms in an optimized .NET 9 build (machine load dependent), 3.3 to 4.3 s in an unoptimized build (close to Unity's editor in Debug code mode), longer than the 3 s ready gate, whose timer counted the whole long frame. Fixes: `BonusMaze.WallDistance` (exact from the lattice, 5 x 5 squares at most, set as `BonusLevelView.WallDistance`): 9 ms optimized, 66 to 71 ms unoptimized; the chest frames left the main thread; the opening shot runs on the camera's own clock (frame time capped at `CameraRig.MaxDeltaTime`), cut only by a steer, no longer by the gate; `GameDirector.UpdateReadyGate` counts a frame as at most `CameraRig.MaxDeltaTime`.

Not checked without playing: the speed feel in 4 u corridors on a phone, the readability of the close view and of the compass over the walls, how lost a player gets in 45 s (the 28 to 42 cell range and the time may need tuning), the look of the chest at its real size and the pace of the opening sequence, the sounds (pitch and volume of the chimes over the jingle). Keyboard: the arrow keys up and down zoom in rounds (`SteeringInput`), they do not steer; in the maze only W / S steer vertically.

### 5.2 As built: the 3D chest (2026-12-05, after the designer's first play)

The designer liked the maze but the chest was a flat picture. It is now a 3D model built in code (still zero binary asset); the payout, the timing of the sequence (`TreasureChestPayout`), the compass, the flying coins, "TRÉSOR !", "+50" and "+N RAPIDITÉ" (`TreasureMazeFx`) are unchanged.

| Topic | Built |
|---|---|
| Model | `TreasureChestMesh` (Runtime/Actors), two shared meshes built once at the first use. Body: a box 1 x 0.5 x 0.64 object units on a rounded-rectangle footprint (vertical edges rounded, radius 0.07, 5 segments per corner); three planks per wall (seams, grain and tones drawn by the shader); a bottom gold band with a rounded section and a top gold band whose rounded top edge rolls over into the gold rim and a rounded inner lip; straps with a rounded section (two on the front, one on the right side); a bevelled rounded lock plate with four rivets and a keyhole (round hole and flared slot); rivets at the straps' ends; inside, dark inner walls and a heap of gold (a paraboloid under the rim, 12 x 8 cells) with 7 coins (thin cylinders) and 3 cut gems (ruby, sapphire, emerald). Lid: a gold trim then a half-ellipse dome of 18 segments (5 planks), both ends rounded (radius 0.08, 4 segments: the front corners are rounded in plan too, matching the box), two rounded gold bands following the dome with a rivet each, a bevelled hasp with a slot and a rivet over the lock plate, a flat dark underside. The lid overhangs the box and its bands by 0.022. About 1570 + 1140 = 2700 triangles (was 610). Smooth normals on every curved part, flat on the flat faces and the gem facets. |
| Camera and pose | The game cameras are orthographic and look straight down the table (+Z), every actor faces them (like the coins). The chest is turned 32 degrees toward the camera (its top shows) and 18 degrees about its own up axis (its right side shows, kept on the designer's request), `ChestScale` 3.15 world units per object unit (since the designer's second review: 70 % of the first 4.5): about 3.6 u across on screen. The touch reach (`TreasureChestPayout.Reach`, Core) stays 2.6 u. The effects scale with `TreasureChestView.SizeFactor` (0.7): glow 8 u closed and 12 u open (a little over 0.7 so the chest stays easy to spot), rays 8.5 u, flash 6.6 u, sparkles' spread and offsets, the sparkles 0.65 to 1 u, the contact shadow (from `ChestScale`), the bob and the shake. The flying coins and the texts (`TreasureMazeFx`, canvas pixels over the chest centre) are unchanged. |
| Shading | `ChestLit.shader` (Resources/Shaders, URP unlit pass, no texture, no scene light): the composites' key light (`PIO_LIGHT_DIR`), so each face gets its tone (top bright, front in half light, right side in shadow), plus a soft hemisphere fill. The mesh carries TEXCOORD1 = (plank u, plank v, ambient occlusion, plank seed): soft occlusion in the creases along the bands, under the lid's rim, at the base of the straps, plate, hasp and rivets, on the inner walls low down, at the heap's edges and the underside's edges. A subtle rim light (`_Rim`) on the edges turned away from the key (lower right on screen), so the shadowed right side reads as a volume. Wood: a tone per plank, soft wavy grain, a gentle gradient across each plank with a lit upper lip, dark seams, a faint lacquer highlight following the grain, a warm Fresnel rim. Gold as `CoinLit`'s polished metal (fake environment, a tight highlight plus a broader one) with a diagonal glint sweeping the chest every 2.6 s, the heap twinkling, gems with a hard highlight; a dark brown outline (reversed hulls 0.036 object units wide); `_InnerGlow` lights the inside, the heap and the lid's underside, warm. Fallback when the shader is missing: `Sprites/Default` (unlit vertex colours) with a warning. |
| Draw order | No depth buffer (ZWrite Off, ZTest Always like every actor), kept on purpose: a RenderTexture with depth would add a camera, a target and a pass on Android for one actor, and a ZWrite pass is not reliable without a depth attachment. The triangles are written in painter's order for this pose, by one rule: every part is a convex piece (Cull Back hides its far faces, so its own order does not matter) and is written after every part it can cover. Parts the box would hide for this pose are not built (drawn late they would show through): the left strap, the bottom band's ledge on the left and the back (`ViewDir` filter), the back half of the lid's bands (past the dome's crest). Body (sorting 27): outline, inside (under the rim), outer walls, bands with the rim, straps, plate and keyhole, rivets. Lid (sorting 28, always above the rim plane so nearer on every ray): outline, dome and trim, end caps, bands and rivets, hasp, underside last (culled while closed, the nearest face once open). Glow 23, rays 24, contact shadow 25, sparkles and flash 29, pawn 30 on top. |
| Idle | Closed: a gentle bob (`BobHeight`, 0.056 u), the gold glow breathing under it, a wiggle every 2.6 s, sparkles twinkling, the glint on the gold. |
| Opening | Driven by `TreasureChestLogic.SequenceTime` (unscaled, runs while `EndBonusLevel` freezes the level), `TreasureChestView.LidAngleAt` and `SquashAt`. 0 to 0.22 s (the freeze): anticipation, the chest squashes (1.06 wide, 0.9 high), jiggles 3.5 degrees, the lid rattles up to 6 degrees with a glimmer of light. 0.22 to 0.64 s: the lid swings open on its hinge to 110 degrees with an ease-out-back (peak about 118 degrees at 0.48 s, settled at 0.64 s), the chest pops up (about 1.07 high) and settles by 0.54 s, the light from inside comes up over 0.25 s and then pulses, a flash widens out of the opening from 0.3 s over 0.5 s, the rays rise, the sparkles burst out. 0.55 s on: the coins burst out and fly to the counter as before. |
| Cost | The meshes are built once (about 5500 vertices, a few milliseconds) and shared; two draw calls; per frame only transforms and one material float change, no allocation. The pixel chest and its 10 frames of 256 px are gone, so the worker thread only draws the rays (256 px). |

Tests: `TreasureChestMeshTests` (EditMode: the meshes are valid, 2000 to 3200 triangles, wound to face their normals, plank coordinates and occlusion on every vertex; the view about 3.6 u across, the touch reach still 2.6 u; the painter's order (the outline first, the inside under the rim and before the outer walls, the lid's underside last); the lid curve (closed, rattle only during the freeze, ease-out, overshoot under 12 %, settled at 110 degrees) and the squash back to rest; the view built without the game: ChestLit found, sorting orders, lid closed then open, rays uploaded). `TreasureMazeShotTests` now checks `LidAngle` (0 closed, 110 open) and `UsesShader` instead of the picture frames; its pictures are the same files.

Not checked without Unity: the look of the chest in `treasure_maze_chest_closed.png` and `treasure_maze_chest_open.png` (tones of the faces under the key light, the outline width, the readability of the heap through the opening; since the refinement: the grain and seam contrast at 3.6 u, the occlusion strength, the rim light on the right side, the thin dark seam under the lid's front, the highlight band across the dome), the overshoot feel on a phone, the fallback path.

## 6. CASSE-TIRELIRES (new, replaces the round-up). Agent BP

**Fantasy:** the real game, but the player is a god: invincible, very fast, and the arena is full of fat, slow piggy banks
that burst into coins when their trail is cut. It uses the best moment of the game (the cut) as the reward.

- **Arena.** A small classic arena (half size about 22 u), the usual start disc for the human.
- **Human.** About x2.2 speed, shielded for the whole level, safe on its own trail, cannot lose (if anything could still
  eliminate it, remove that case for this level). It trails and captures as in a round.
- **Piggy banks.** About 8 scripted rivals ("Tirelire 1"...), all gold, spread over the arena, each one endlessly drawing
  loops out of its own small disc (long exposed trails, slow: about x0.7), never aggressive, never able to take the
  human's land entirely. `HomeCirclerController` is a starting point; a controller of its own is fine (new file).
- **Burst.** Cutting a piggy bank's trail bursts it: its coins (about 8) fly to the counter with a big pop, its land
  vanishes or turns to gold dust. Paid through `GameSession.AddBonusExtraCoins`. A streak of bursts within a few seconds
  shows a combo text ("DOUBLE !", "TRIPLE !") and pays a small extra.
- **All burst.** A jackpot (about 16 coins) and the level ends at once with a celebration (`GameDirector.EndBonusLevel`).
- **Time.** About 25 s.
- **Look.** The animated bonus ground must stay the floor here too, with the domains and trails painted over it. If the
  composite cannot show it under the paint at a reasonable cost, keep the biome's ground and SAY SO in the report.
- **Also owned by BP:** the enum value, the rotation, the hidden list (`BonusLevelListDialog`: the three games, nothing
  else), the tests of the rotation and of the list.

### 6.1 As built (agent BP, 2026-12-05)

| Topic | Built |
|---|---|
| Round | `BonusPiggyField` (Core, pure): the layout of a seed and the config, setup and controllers of the round, so the session (`PiggyLevel.CreateSession`) and the Core tests build the same simulation. Rounded square of half size 22 u (corner 10 u), the human (player 0) on its usual 3.5 u start disc in the middle, 8 piggy banks (players 1 to 8, "Tirelire 1" to "Tirelire 8" / "Piggy 1"...). 25 s (`BonusLevelRules.PiggyDuration`). |
| Human | x2.4 (14.4 u/s, `SimConfig.PawnSpeedFactors`), shielded for the level + 5 s (`SimSetup.StartShieldSeconds`: no head can cut its trail), crossing its own trail safe, no lasso; its purchases without speed skill or field bonus as in every bonus level. It trails and captures as in a round. |
| Cannot lose | Every way out is closed: no cut of its trail (shield), no self cross, no bomb, and the piggy banks capture nothing (new switch `SimConfig.NonCapturingPlayers`, off by default, not hashed: their returns clear the trail and change no cell), so nothing can take its land. Checked over many seeds with a cutting pilot and with random steering for 60 s. |
| Piggy banks | `PiggyBankController` (new file): petals out of a 1.5 u nest: an arc of 5 waypoints at a reach of 3.7 to 4.4 u (0.72 of it at both ends), a span of 95 to 150 degrees, back into the nest, the next petal 10 to 40 degrees further round, always the same way. x0.7 (4.2 u/s). No spark (`PlayerSkills.SparkSpeedFactor` 0): a cut eliminates at once (`EliminationCause.TrailCut`), which is the burst; enclosing a nest also bursts it (`DomainLost`). Measured (24 seeds, idle human): out of the nest 89 % of the time, mean exposed trail 4.7 u, 5 returns or more each. Nests on a ring of radius 15.2 u (+-0.3, evenly spaced from a random phase): two piggy banks never reach each other's trail, every petal stays in the arena and clear of the human's disc. |
| Burst | `PiggyPayout`: 8 coins per piggy bank, once; a burst within 3 s (simulation time) of the previous one continues the streak and pays +1 per step (cap 7) with a banner "DOUBLE !", "TRIPLE !", "QUADRUPLE !", "COMBO x5 !"; the last one pays the jackpot of 16 and ends the level (`GameDirector.EndBonusLevel(2.6 s)`) with "JACKPOT ! +16", "Toutes les tirelires sont cassées !", a fountain of coins and the win jingle. Paid through `GameSession.AddBonusExtraCoins`; `BonusExtraCoinsPossible` = 108. |
| Juice | `PiggyLevelDriver` (attached by `BonusLevelView.Attach`): the coins fly from the burst to the HUD counter (out to the side, then curving in, 0.55 to 0.8 s, staggered), the counter steps and pops at each landing (`BonusLevelHud.ExtraCoinsInFlight` holds them back while they fly) with the coin chime climbing the scale; "+8" (or "+N" with the combo) pops at the burst; a short haptic. Existing sounds only: the cut snap and the splat of a kill (already played by `Sfx`), CoinChime, RingChime (combo), WinJingle, through the new `Sfx.PlayBonusCue`. |
| Finding them | Camera `BonusCamera.Wide` at 21 u across in portrait (the round's is 18 u). A gold arrow at the screen edge toward every piggy bank off screen, the nearest one bigger and pulsing; the name above each piggy bank on screen; "Tirelires : 6/8" under the coin counter. |
| Look | The animated bonus ground stays the floor, with the arena walls of its wall map. The composite is hidden under that ground in a bonus level, so it cannot show the paint: `PiggyPaint` (+ `Resources/Shaders/PiggyPaint.shader`) paints over the ground the human's domain (an ownership mask rebuilt only when the grid changes: a narrow blur, sigma about 0.25 u, whose 0.5 level is a smooth edge without grid steps, and a wide blur, sigma about 0.43 u, for the volume), the human's thread and neck (read from the actor field, channel of player 0) and the gold nests (a pattern of little coins), with a soft inner shade along the edge, a thin dark rim, a lit upper-left side, a shaded far side and a soft drop shadow (two mask reads and one actor field read per pixel, no loop; the blurs are box filters with running sums on the CPU, a few rebuilds per level). The actor field has four channels, so the piggy banks' trails are drawn by `PiggyMarkers` (+ `PiggyFx.shader`): a gold ribbon with a running glint; their bodies are a code-drawn fat gold piggy bank (ears, snout, eye, coin slot, legs, curly tail) over the bead, facing the way it runs and waddling; a burst pops the body and sends gold dust and little coins from the body, the nest and all along the trail. The piggy banks are gold for every actor view (`BonusLevelView.PlayerColor`), their character portrait is replaced by that body (`BonusLevelView.OwnPawn`); when the human's own colour is close to gold, the piggy banks take a pale gold. |
| Economy | Perfect pilot (scripted, omniscient): all 8 in about 7 s, 80 + combos, at most 108. A good run with a few chains: about 85 (8 x 8 + 16 + 5). A poor run of 2 bursts: 16 to 17. |
| Rotation, list | `BonusLevelMode.Piggy` = 4, `ModeOf`: Runner, Maze, Piggy. `-bonusmode piggy` plays it (`field` and `loop` still accepted). The hidden list shows the three games of the rotation and nothing else. `Field` and `Loop` stay in the code with their tests. |

Shared files touched (small local edits): `SimConfig` (`NonCapturingPlayers`, `CapturesNothing`, copied by `Clone`), `EventResolver` (one condition in the returns), `BonusLevelRules` (enum, `ModeOf`, `PiggyDuration`, `DurationOf`), `BonusLevelSession` (the `Create` case, `BonusLevelView.PlayerColor` and `OwnPawn`), `BonusLevelTexts` (piggy texts), `BonusLevelHud` (the mode name; the counter now adds `BonusExtraCoins` minus `ExtraCoinsInFlight`, so the chest and the slalom coins show too), `ActorViews` (`ActorContext.LinearColor` asks the level's `PlayerColor` first), `PearlView` (no character over an `OwnPawn`), `Sfx` (`PlayBonusCue`).

Tests: `BonusPiggyTests` (Core: the layout over 200 seeds; the round's values; 24 seeds of piggy banks alone: out 89 % of the time, long trails, nobody eliminated, the human's land untouched, nests never grow; a cutting pilot over 24 seeds bursts all 8 every time, each once, only by the human, the round ending at the last burst; 16 random-steering runs of 60 s never eliminate the human; same seed same hash every tick; 30, 60 and 144 Hz give the same picture; `NonCapturingPlayers` on and off), the rotation test of `BonusModesTests`, `PiggyLevelTests` (EditMode: the session, the haul, the payout once / combo / jackpot / maximum, a perfect pilot's haul, the rotation with the launch flag and the forced mode, the hidden list and the texts), `BonusLevelListTests` (PlayMode: three rows, the piggy level played from the list), `PiggyLevelShotTests` (PlayMode: `TestResults/piggy_start.png`, `piggy_burst.png`, `piggy_end.png`, and the jackpot, the early end and the haul in the real player loop). The three pinned-hash classes are unchanged.

Not checked without playing: the speed feel at x2.4 in a 21 u view, how fast a real player finds and cuts the piggy banks (the scripted pilot needs 7 s; 25 s may be long or short), whether the edge arrows are enough, the look of the paint layer and of the gold trails next to the liquid of a round (captures appear at once, without the composite's fill wave), the readability of the piggy body at phone size, the shield film and its timer ring around the pawn for the whole level, the sounds (eight chimes per burst over the snap and the splat).

## 7. Other ideas, not built (the designer may ask for one later)

| Idea | Mechanic |
|---|---|
| Chain reaction | Bombs and coin clusters; touching a bomb takes every coin in its blast and sets off the bombs it reaches: one good touch clears half the field. |
| Comet | A golden comet crosses the arena dropping coins; staying in its tail multiplies them. |
| Coin rain | Coins fall in timed waves that draw shapes; each wave fully taken raises a multiplier. |
| Gold rush | The human paints at x3; every cell painted for the first time pays, the richest veins are hidden under the ground and show through as glints. |
| Pinball | The pawn is launched and bounces on bumpers that pay; the player only nudges it. |

## 8. Shared code (already in place, written by the lead)

- `GameSession.BonusExtraCoins`, `BonusExtraCoinsPossible`, `AddBonusExtraCoins(int)`: coins that are not items of the
  field. `BonusLevelSession.HaulOf` adds them to the haul (`Coins` and `CoinsOnField`).
- `BonusLevelView.Attach` (`Action<GameSession, GameObject>`): the level's own runtime behaviour. `GameDirector` calls it
  once when the level starts, with a host object destroyed with the session (`GameDirector.BonusDriverHost`). Put the
  game's effects, its extra HUD parts and its logic there, in files of your own.
- `GameDirector.EndBonusLevel(float beatSeconds = 0f, bool freeze = true)`: ends the level now; the results come after the
  beat (unscaled time). Coins added during the beat still count.

### 8.1 Who owns what

| Agent | Owns (may rewrite) | May touch (small, local edits only) |
|---|---|---|
| BS (slalom) | `Core/Sim/BonusTrack.cs`; new files for the slalom (Core and Runtime); new test files for the slalom | `BonusLevelSession.cs` (`CreateRunner` only), `ExternalController`, `SimConfig` (additive), `SteeringInput.cs`, `CameraRig.cs` (runner part of the bonus view), `BonusLevelTexts.cs` (runner texts), `BonusLevelRules.cs` (runner constants), the runner parts of the existing bonus tests |
| BM (maze) | `Core/Sim/BonusMaze.cs`; new files for the maze, the chest, the compass; new test files for the maze | `BonusLevelSession.cs` (`CreateMaze` only), `CameraRig.cs` (maze part of the bonus view), `BonusLevelTexts.cs` (maze texts), `BonusLevelRules.cs` (maze constants), the maze parts of the existing bonus tests |
| BP (piggy) | new files for the piggy level (Core and Runtime), `BonusLevelListDialog.cs`; new test files for the piggy level | `BonusLevelRules.cs` (enum value, `ModeOf`, piggy constants), `BonusLevelSession.cs` (the `Create` switch), `BonusLevelTexts.cs` (piggy texts), the rotation and list tests, renderer files only if the bonus ground needs it |

Files nobody rewrites: `BonusLevelHud.cs`, `BonusGround.cs`, `BonusGround.shader`, `GameDirector.cs`, `GameSession.cs`,
`CollectibleField.cs`, `SimConfig.cs`. A small local edit is allowed when a game truly needs it; say it in the report.

### 8.2 Rules of the work

- Several agents edit the project at the same time. In a file you do not own: re-read it right before every edit, change
  only the lines of your game, never rewrite the file, never undo somebody else's lines.
- A Core rule that changes is switchable through a `SimConfig` field (not hashed), off by default: a normal round stays
  bit-identical and the pinned hashes of `TraitsClassicTests`, `InheritanceBridgeTests`, `SingleDomainTests` do not move.
- Never run Unity, never build, never commit, never fetch or pull. Compile outside Unity (see the prompt) and run only
  your own Core tests with `dotnet test --filter`.
- If `TestResults/.lead_unity_running` exists, the lead is running Unity: do not write under `Assets/` until it is gone.
- Do not write `.meta` files for new scripts (Unity makes them).
- Tests never touch the saved campaign: isolated storage keys, `SaveData.MemoryOnly = true`.
- Code, comments and docs in English. No em dash anywhere. Player texts in French and English (`Strings`,
  `BonusLevelTexts`).
- When your game is done, append an "As built" subsection to YOUR section of this document (numbers chosen, what the
  tests cover, what nobody could check without playing).

## 9. Verification (lead, after the agents)

Compile in Unity, the Core suite, EditMode and PlayMode, then the pictures of each game. Nothing replaces a play session
on a phone: speed feel, the thumb control of the slalom, the readability of the maze view, the pace of the piggy level.
