Painter.io sound previews (audio rework, phase 2, 2026-12-02)

Every sound of the game is still synthesized by code at startup. These WAV files (44.1 kHz, mono, 16 bit) are renders of
that same code, made outside Unity so the sounds can be judged without building the game. Each clip is normalized to
the same peak here; in the game each one plays at its own volume. Loops (SparkLoop, FuseHiss, TensionLoop, Crackle,
Ambient) are repeated to about 8 s. Files named _v1, _v2, _v3 are the extra versions of a sound: the game picks one at
random each time, never the same twice in a row, with a small random pitch and level change.

ambience/   40 s of in-game ambience as the game mixes it: the soft bed plus the rare accents (4 in 40 s here).
            fire_ambience_40s, electric_ambience_40s. Compare with before/*_ambience_40s_before.
before/     the old sounds that were too repetitive, for comparison: the old fire crackle ambience (30 crackles every
            4 s), the old electric hum with crackles, and the three old chase loops (0.5 s loops, 50 to 76 crackles
            per second).

liquid/     the Liquid biome
  ExitPlop (4 versions)       the blob leaves its territory
  ReturnGloop (3)             the blob is back home
  FillSwell                   capture, medium size; _v1 small capture, _v2 large capture
  CutSnap (3)                 a trail is cut
  SparkLoop                   chase tension loop (2 s; in the game its pitch and speed rise as the spark gets close)
  CaughtSplat (3)             caught by the spark / eliminated
  LoopLost (2)                saved by returning home, but the loop is lost
  GrowCreep (3)               your territory grows by itself (soft, at most every 5 s)

fire/       the Fire biome
  Pop (4)                     exit
  Fwump (3)                   return
  Whoosh                      capture, medium; _v1 small, _v2 large
  Ignite (3)                  cut
  FuseHiss                    chase tension loop (2 s)
  Burst (3)                   caught / eliminated
  Fizzle (2)                  loop lost
  Crackle                     ambience bed (no crackle any more, it is only a soft roar)
  AmbientAccent_0 to _5       the rare crackles over the bed, one every 5 to 11 s during a round
  Spread (3)                  territory growth

electric/   the Electric biome
  Exit (4), Return (3), Fill (+ _v1 small, _v2 large), Cut (3), TensionLoop (2 s), Caught (3), LoopLost (2),
  Ambient (the soft hum bed), AmbientAccent_0 to _5 (the rare zaps, one every 6 to 13 s during a round), Creep (3)

shared/     the same in every biome
  UiClick, ToastTick          menu buttons, notifications
  CountdownTick               the last 10 s of a round
  WinJingle, LoseJingle       results
  RingChime                   bonus spawn and pickup
  LassoZip (2)                lasso pocket
  KillInherit, SpeedUp (2), ShieldShimmer   kill rewards and bonus effects (shield end plays ShieldShimmer lower)
  BombBoom (3)                bomb explosion

The ambience and its accents never play in the menu (the music plays there), and never while the game is paused.
