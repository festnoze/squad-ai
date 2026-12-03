# Bot AI v2: design and work plan

Status: design; a simplified build plus M2 and M3 are implemented (see section 15). Project: `games/painter_io` (code name PainterIO).
Audience: the agents that will implement the new enemy AI, and the orchestrator that splits the work between them.

This document replaces the bot behaviour of contract section 9 (`docs/CONTRACT.md`). It does not change any game rule.
Read sections 1 to 4 before any task. Sections 5 to 9 are the specification. Sections 10 to 14 are the work plan.

---

## 1. Goals

The designer asked for a new enemy AI, rebuilt from scratch, with these properties:

1. **360 degree perception, one screen wide.** A bot knows everything inside a disc around its head whose radius matches
   what a player sees on a phone screen, and nothing outside it.
2. **Always alive.** From the first tick of a level, every bot perceives and decides continuously, whether it is on
   screen or not. No level of detail, no sleeping bots.
3. **Predefined strategies.** Each bot has conquest strategies (how it grows) and security strategies (how it stays
   safe and protects its domain while staying inside it).
4. **A personality of its own.** Some bots are conquerors, some are guardians of their domain. The same situation gives
   different decisions depending on the personality.
5. **Adapted reactions to other players.** When a bot sees a competitor it reacts: it falls back when it is outside its
   domain and in danger, or it turns aggressive and tries to cut the competitor's line. It is more aggressive against the
   human player.
6. **Simple and fast.** Simple to implement, cheap to run on a phone, and deliverable in iterations: a first AI that
   works and is good enough quickly, then improvements milestone by milestone.

Non-goals: learning, path search on the grid, team play between bots, any change to the simulation rules.

---

## 2. What exists and what must not change

### 2.1 Game facts the AI relies on

| Fact | Value | Source |
|---|---|---|
| Arena | 64 x 64 u box, rounded square or a country polygon inside it | `Tuning.cs`, `ArenaPolygon.cs`, `EuropeCatalog.Configure` |
| Players | 4 (1 human + 3 bots), attract mode: 4 bots | `Tuning.PlayerCount` |
| Pawn speed | 6 u/s, turn rate 540 deg/s | `Tuning.PawnSpeed`, `TurnRateDeg` |
| Round | 90 s, one life | `Tuning.RoundDuration` |
| Cut contact | head within `SimConfig.ContactRadius` (0.63 u) of the exposed trail | R10 |
| Head grace | the last 1.0 u of a trail is not exposed | `Tuning.HeadGrace` |
| Spark | starts at the cut point, runs at 1.8 x the victim's speed along the trail | R11 to R13 |
| Rule v1.4 | an exit that was cut captures nothing, even if its owner gets home | contract 24 |
| Rule v1.5 | domain severed from its owner becomes neutral | contract 29 |
| Rule v1.6 | Fire biome: one single domain, kill inheritance bridge | contract 30 |
| Camera | portrait view 18 u wide, so 32 u high at 9:16 | `CameraRig.PortraitWidth` |

Consequences that drive the design:

- A bot standing on its own domain has no trail and cannot be hurt. Cutting an intruder from home is free.
- Any cut costs the victim its whole loop (v1.4). So a bot must come home before anyone can touch its trail, not only
  before the spark would kill it.
- A cut close to the victim's head is the dangerous one: the spark has little distance to cover.
- Crossing your own trail is harmless. The AI does not need to avoid it.

### 2.2 Interfaces that stay as they are

- `IController.DesiredHeading(SimView view, int playerIndex)` is called once per tick for every alive player, before
  motion. It returns a heading in radians, or null to keep the current one. This is the only entry point of a bot.
- `SimView` is the only thing a bot may read. It must never mutate anything reachable from it.
- `GameSession.BotSeed(roundSeed, playerIndex)` gives each bot its seed.
- The first round of a new player is gentle: `HumanAttackScale = 0.3` when `SaveData.TutExitDone` is false.

### 2.3 Legacy bot

`Assets/Scripts/Core/Bots/` (`BotController`, `BotPersonality`, `BotSenses`) is the legacy bot. Twelve test files use it
as traffic for rule tests. **Do not edit, move or delete it before milestone M4.** The new AI lives next to it in a new
folder and does not call it. Copying a helper function from it into the new code is allowed.

---

## 3. Hard constraints for every task

1. **Pure Core.** New code goes in `Assets/Scripts/Core/Ai/`, namespace `PainterIO.Core`, no `UnityEngine` reference
   (the assembly has `noEngineReferences`). It must compile in the dotnet loop (`tools/CoreTests`).
2. **Deterministic.** Same seed and same view give the same decisions. Random numbers come only from the bot's own
   `Rng`. No clock, no `System.Random`, no static mutable state, no dependence on the render frame rate.
3. **No allocation per decision.** Buffers are allocated once in the constructor. This matters on mobile.
4. **Read only.** Never call a method that mutates the grid, a trail or a player. Use public getters and read-only
   lists (`Trail.Points`, `Trail.Arc`, `OwnerGrid.OwnerAt`, `GridQueries.NearestOwned`, `GridRaster.FirstEntry`).
5. **Trait aware by construction.** Never use `Tuning` constants for speeds or radii. Read `view.EffectiveSpeed(i)`,
   `view.Config.ContactRadius`, `view.Config.SparkSpeedOf(...)`, `view.IsShielded(i)`. This is what makes the bots
   correct in the three biomes without special cases.
6. **Works on country arenas.** Never assume a square arena. Use `view.Arena.SignedDistance` and `ClampInside`.
7. **English** for code, comments and documents. Async methods, if any, are prefixed with `a` (none are expected).
8. **File ownership.** A task edits only the files listed for it in section 11. Shared types change only through the
   task that owns them.

Tooling reminders:

```powershell
# Core tests, no Unity lock needed (run from the project root, in PowerShell, never Git Bash)
dotnet test tools/CoreTests/PainterIO.CoreTests.csproj --artifacts-path tools/CoreTests/.art/<task> -v q --filter "FullyQualifiedName~Ai"

# Anything that starts Unity goes through the project lock
pwsh -NoProfile -File tools/unity.ps1 -Agent <task> -UnityArgs "..."

# Build and probe (only the gate tasks run this)
pwsh -NoProfile -File tools/verify.ps1 -Steps setup,buildwindows,probe -KeepGoing
```

New `.cs` files need their Unity `.meta` files. They are generated by the `setup` step; keep them.

---

## 4. Architecture overview

One bot is one `AiController`. Ten times per second of simulation time it runs a decision; every tick it outputs a
heading toward its current target.

```
                 every 0.1 s of sim time                          every tick
SimView --> [ Sense ] --> AiPercept --> [ Arbiter ] --> intent + target --> [ Steering ] --> heading
              360 degrees,                 |  priority rules
              screen radius                |
                          +----------------+----------------+----------------+
                          |                |                |                |
                     [ Safety ]       [ Attack ]       [ Expand ]        [ Home ]
                     must I go        whom can I       where and how     patrol and
                     home now?        cut, is it       do I grow?        guard inside
                                      worth it?                          my domain
```

Every box is a small static class with pure functions. All personality differences come from one data object,
`AiTraits`. The modules share two data types, `AiPercept` (what the bot sees now) and `AiPlan` (the current loop).
This split is what allows the modules to be written in parallel.

### 4.1 Intents

| Intent | Where | Meaning |
|---|---|---|
| `Roam` | home | walking inside its domain toward the exit point of the next loop |
| `Patrol` | home | staying inside its domain, walking along its border (resting, or no safe loop available) |
| `Expand` | trailing | drawing the planned loop |
| `Return` | trailing | going home by the fastest way; locked until home |
| `Attack` | home or trailing | going to cut a visible enemy trail |

### 4.2 Arbiter: the priority rules

At each decision, in this order. The first rule that applies wins.

1. **Own spark.** Trailing with a spark behind it (after `ReactionDelay`): `Return`.
2. **Safety.** Trailing and `AiSafety.MustReturn` is true (after `ReactionDelay` for a new threat): `Return`.
3. **Already returning.** Intent is `Return` and still trailing: keep `Return`, refresh the home point.
4. **Ongoing attack.** Intent is `Attack`: re-evaluate the strike on the same victim. Still valid and committed for less
   than `AttackCommitSeconds`: keep it. Otherwise `Return` when trailing, `Patrol` when home.
5. **New attack.** `AiAttack.Pick` finds a strike whose desire reaches `AttackThreshold`: `Attack`.
6. **Following a loop.** Intent is `Expand` with plan points left: keep going. Plan finished: `Return` (closes the loop).
7. **At home, resting.** Dwell time not elapsed: `Patrol`.
8. **At home, ready.** `AiExpand.Plan` gives a plan that passes `AiSafety.SafeToStart`: `Roam` to its exit point, then
   `Expand` as soon as the simulation says the bot is trailing. No acceptable plan: `Patrol`, retry in 0.5 s.

Two more transitions follow the simulation's `Home` flag, which is the only truth about safety:

- Trailing bot becomes home: intent `Patrol`, plan cleared, dwell timer started.
- Home bot becomes trailing without a plan (the domain under it was taken): `Return`.

### 4.3 Decision clock

Decisions are tied to simulation time, never to frames: a decision runs when `floor((view.Time + self * 0.025) * 10)`
changes. The `self * 0.025` term staggers the bots so that their decisions do not land on the same tick. A new round
(another `SimView`, or time going backwards) resets the controller and re-seeds its `Rng`, like the legacy bot does.

---

## 5. Frozen API

These signatures are binding. Task M0 creates them with neutral stub bodies; the M1 tasks fill them in. Changing a
signature requires the orchestrator's agreement and an update of this section. All classes are `public` so the tests
can reach them.

```csharp
namespace PainterIO.Core
{
    public enum AiArchetype { Conqueror, Guardian, Hunter, Opportunist }
    public enum AiIntent { Roam, Patrol, Expand, Return, Attack }

    /// Personality. Five knobs in 0..1 (HumanFocus is a multiplier); everything else is derived (section 6).
    public sealed class AiTraits
    {
        public AiArchetype Archetype;
        public double Ambition;        // size and length of excursions
        public double Caution;         // safety margins, how early it falls back, how compact it keeps its domain
        public double Aggression;      // willingness to cut trails and to steal rival domain
        public double Skill;           // reaction time and aim precision
        public double HumanFocus = 1;  // multiplies the attack desire when the victim is the human
        public double HumanAttackScale = 1;  // tutorial gentleness, set by the runtime (0.3 on the first round)
        public double SenseRadius = Tuning.BotSenseRadius;
        public static AiTraits Preset(AiArchetype archetype);
        // Derived values: read-only properties, formulas in section 6.2.
    }

    /// One visible enemy. Rebuilt at every decision.
    public struct AiEnemy
    {
        public int Index; public bool IsHuman;
        public Vec2d Pos; public double Heading; public double Speed;  // view.EffectiveSpeed
        public bool Trailing;
        public bool Cuttable;          // trailing, not shielded, exit not already cut
        public double TrailLength;
        public double DistHome;        // from its head to its nearest own cell (0 when home)
        public double DistToMyTrail;   // from its head to my exposed trail (+inf when I am home)
        public double TimeToMyTrail;   // seconds before it can touch my trail (+inf when I am home or shielded)
    }

    /// What the bot knows now. One instance per controller, refilled in place.
    public sealed class AiPercept
    {
        public double Time; public int Self; public byte MyId;
        public Vec2d Pos; public double Heading; public double Speed;
        public bool Trailing; public double TrailLength;
        public bool Chased; public double SparkEta;      // own spark, view.SparkCatchEta
        public double ShieldLeft;                        // seconds, 0 when not shielded
        public Vec2d HomePoint; public double DistHome; public double TimeHome;  // nearest own cell
        public readonly AiEnemy[] Enemies; public int EnemyCount;  // visible enemies only
        public double ThreatTime; public int ThreatIndex;          // min TimeToMyTrail, -1 when none
        public bool RingVisible; public Vec2d RingPos;
        public double TimeLeft;                          // RoundDuration - Time
    }

    /// The current loop: outbound waypoints. The loop is closed by Return (nearest own domain), not by a waypoint.
    public sealed class AiPlan
    {
        public const int MaxPoints = 8;
        public readonly Vec2d[] Points; public int Count; public int Index;
        public Vec2d Exit;          // edge point where the bot leaves its domain
        public Vec2d Normal;        // outward direction at Exit
        public double OutLength;    // trail length of the loop, from Exit back to own domain (estimate)
        public double Gain;         // estimated captured value
        public void Clear();
    }

    public struct AiStrike
    {
        public int Victim; public double S; public Vec2d Point;   // intercept point on the victim's trail, arc S
        public double TimeToCut; public bool Lethal; public bool ZeroExposure; public double Desire;
    }

    public static class AiSenses
    {
        public static void Sense(SimView view, int self, AiTraits traits, AiPercept into);
        public static double DistanceToExposedTrail(Trail trail, double headGrace, Vec2d p, out double arc);
        public static bool EdgePoint(OwnerGrid grid, byte me, Vec2d from, Vec2d dir, double reach, out Vec2d edge);
        public static double TurnTime(double heading, Vec2d from, Vec2d to, double turnRateRad);
    }

    public static class AiSafety
    {
        public static bool MustReturn(AiPercept p, AiTraits traits, SimConfig config);
        public static bool SafeToStart(AiPercept p, AiTraits traits, AiPlan plan, SimConfig config);
    }

    public static class AiExpand
    {
        public static bool Plan(SimView view, AiPercept p, AiTraits traits, Vec2d anchor, Rng rng, AiPlan into);
    }

    public static class AiAttack
    {
        /// exitBias: one random factor per enemy, redrawn by the controller when that enemy starts a new exit.
        public static bool Pick(SimView view, AiPercept p, AiTraits traits, double[] exitBias, int onlyVictim, out AiStrike strike);
    }

    public static class AiHome
    {
        /// Target of the Patrol intent: a point inside own domain, near the border. patrolSign is +1 or -1.
        public static Vec2d PatrolTarget(SimView view, AiPercept p, AiTraits traits, ref int patrolSign, Rng rng);
    }

    public static class AiSteering
    {
        /// Heading toward target with aim noise, bent away from the arena rim when needed.
        public static double Heading(SimView view, AiPercept p, Vec2d target, double noise);
    }

    public sealed class AiController : IController
    {
        public const int DecisionsPerSecond = 10;
        public AiController(AiTraits traits, ulong seed);
        public AiTraits Traits { get; }
        public AiIntent Intent { get; }
        public long Decisions { get; }
        public int VictimIndex { get; }                  // -1 unless Intent == Attack
        public bool TryGetTarget(out Vec2d point);
        public void CopyPlan(System.Collections.Generic.List<Vec2d> output);
        public AiPercept Percept { get; }                // last snapshot, for tests and the debug overlay
        public double? DesiredHeading(SimView view, int playerIndex);
    }

    public enum BotBrain { Legacy, V2 }

    /// The only place that builds bot controllers for the runtime and the probe.
    public static class BotFactory
    {
        public static BotBrain DefaultBrain = BotBrain.Legacy;   // M1 gate switches it to V2
        public static IController Create(BotBrain brain, int slot, ulong seed, bool gentle);
        public static AiArchetype ArchetypeOfSlot(int slot);     // slot = player index, see 6.3
    }
}
```

New constant: `Tuning.BotSenseRadius = 16.0` (section 7.1).

---

## 6. Personality

### 6.1 Archetypes

| Archetype | Ambition | Caution | Aggression | Skill | HumanFocus | In one sentence |
|---|---|---|---|---|---|---|
| Conqueror | 0.85 | 0.30 | 0.35 | 0.60 | 1.2 | Big loops, grows fast, accepts risk, attacks only sure kills |
| Guardian | 0.30 | 0.85 | 0.45 | 0.60 | 1.2 | Small safe loops, compact domain, long patrols, punishes intruders from home |
| Hunter | 0.45 | 0.35 | 0.90 | 0.70 | 1.6 | Medium loops, goes after exposed trails, the human first |
| Opportunist | 0.60 | 0.55 | 0.55 | 0.60 | 1.3 | Balanced, takes what is cheap |

These are starting values. The tuning task of each milestone may move them and must report the final table.

### 6.2 Derived values

`L(a, b, x) = a + (b - a) * x`.

| Property | Formula | Conqueror | Guardian | Hunter |
|---|---|---|---|---|
| `DepthMin` (u) | L(2.5, 5.5, Ambition) | 5.1 | 3.4 | 3.9 |
| `DepthMax` (u) | L(5, 14, Ambition) | 12.7 | 7.7 | 9.1 |
| `MaxTrailLength` (u) | L(16, 48, Ambition) | 43 | 26 | 30 |
| `SafetyMargin` (s) | L(0.3, 1.5, Caution) | 0.66 | 1.32 | 0.72 |
| `StartSafety` | L(0.25, 1.0, Caution) | 0.48 | 0.89 | 0.51 |
| `RiskWeight` | L(0.5, 2.5, Caution) | 1.1 | 2.2 | 1.2 |
| `CompactWeight` | 0.5 * Caution | 0.15 | 0.43 | 0.18 |
| `DwellExtra` (s) | 2.0 * Caution * (1 - Ambition) | 0.09 | 1.19 | 0.39 |
| `RivalDomainValue` | L(0.2, 1.5, Aggression) | 0.66 | 0.79 | 1.37 |
| `AttackRange` (u) | L(5, 14, Aggression) | 8.2 | 9.1 | 13.1 |
| `AttackDrive` | 0.4 + 1.2 * Aggression | 0.82 | 0.94 | 1.48 |
| `ReactionDelay` (s) | L(0.45, 0.15, Skill) | 0.27 | 0.27 | 0.24 |
| `AimNoise` (rad) | L(0.14, 0.04, Skill) | 0.08 | 0.08 | 0.07 |

Fixed constants (in `AiTraits` or the module that uses them): `AttackThreshold = 0.6`, `AttackCommitSeconds = 2.0`,
`DenialValue = 0.45`, `MinDepth = 1.5`, `PatrolInset = 1.5`, `EndOfRoundSlack = 2.0`.

### 6.3 Line-ups

- Real round (players 1 to 3): Conqueror, Guardian, Hunter.
- Attract mode and the probe's bot round (players 0 to 3): Opportunist, Conqueror, Guardian, Hunter.

---

## 7. Module specifications (milestone M1)

### 7.1 Perception: `AiSenses.Sense`

**Radius.** `Tuning.BotSenseRadius = 16 u`: half the height of the portrait view at 9:16 (18 u wide, 32 u high). A bot
sees as far as a player sees up and down on a phone. A Runtime EditMode test asserts
`Tuning.BotSenseRadius == CameraRig.PortraitWidth * 0.5 * 16 / 9` so the two cannot drift apart.

**Visibility.** An enemy is visible when it is alive and either its head is within the radius of the bot's head, or
some point of its exposed trail is. So a bot can cut a line whose owner is off its screen, like a human can.
The field of view is the full disc: no blind spot behind the bot.

**Own state.** Position, heading, speed, trailing or home, trail length, own spark and its ETA, shield time left.
`HomePoint` and `DistHome` come from `GridQueries.NearestOwned(grid, myId, pos, 100)`. A bot always knows where its own
domain is. `TimeHome = DistHome / Speed + TurnTime(heading, pos, HomePoint)`.

**Per visible enemy.** The `AiEnemy` fields. When the bot is trailing:

```
DistToMyTrail = distance from the enemy head to my trail restricted to arcs [0, Length - HeadGrace]
TimeToMyTrail = max(0, DistToMyTrail - ContactRadius) / enemy.Speed + TurnTime(enemy heading toward that point)
```

`TimeToMyTrail` is +inf when the bot is home or when `ShieldLeft > TimeHome + 0.5`.
`ThreatTime` is the minimum over the visible enemies (+inf when none).

**Domain.** No global scan of the grid. The modules probe the grid locally with rays and samples, inside the radius.

Cost target: one pass over each visible trail (a few hundred point-segment distances) and one `NearestOwned` per alive
player.

### 7.2 Safety: `AiSafety`

`MustReturn(p)` is true when the bot is trailing and any of these holds:

| Trigger | Condition |
|---|---|
| Trail too long | `TrailLength > MaxTrailLength` |
| Race lost soon | `ThreatTime < TimeHome + SafetyMargin` |
| End of round | `TimeLeft <= TimeHome + EndOfRoundSlack` |

The second line is the heart of the security behaviour: **the bot leaves while it can still be home before anyone can
touch its trail.** A guardian keeps a wide margin, a conqueror a thin one.

`SafeToStart(p, plan)` decides whether a loop may begin. For every visible enemy:

```
tReach = max(0, distance(enemy head, polyline Exit -> Points[0..Count-1]) - ContactRadius) / enemy.Speed
safe when tReach >= StartSafety * (plan.OutLength / p.Speed)
```

A guardian starts a loop only if it can nearly finish it before the nearest enemy arrives. A conqueror accepts half.

### 7.3 Conquest: `AiExpand.Plan`

Called when the bot is home and ready. M1 has one loop shape, the **Bite**: go out by `depth`, go sideways by `width`,
then close on the nearest own domain.

1. Cast 16 rays from the head (every 22.5 degrees, plus one random phase). For each ray, `EdgePoint` gives the first
   point that is not own domain, within `SenseRadius`. Skip rays with no edge, and edges closer than 1.5 u to the rim.
2. Draw `depth = rng.Range(DepthMin, DepthMax)` and `width = depth * rng.Range(0.7, 1.3)` once for the whole plan.
   Shrink both so that the loop ends `EndOfRoundSlack` seconds before the round does; give up under `MinDepth`.
3. For each candidate edge `E` with outward direction `n`, and for both sides `s` (left and right):
   - Sample the footprint on a 1 u lattice: points `E + n * a + s * b`, `a` in (0.5 .. depth), `b` in (0.5 .. width).
   - Value of a sample: neutral 1, enemy domain `RivalDomainValue`, own domain 0, outside the arena -0.5.
   - `gain` = sum of the values. `outLength = 2 * depth + width`. `efficiency = gain / outLength`.
   - `risk` = sum over visible enemies of `max(0, 1 - distance(enemy head, footprint centre) / SenseRadius)`.
   - `score = efficiency * rng.Range(0.85, 1.15) - RiskWeight * risk - CompactWeight * distance(footprint centre, anchor) / 10 - 0.02 * distance(head, E)`
4. Keep the best candidate with `gain > 0`. Waypoints: `P1 = E + n * depth`, `P2 = P1 + s * width`, both passed through
   `Arena.ClampInside` with 1 u of extra margin. If `P1` is own domain after clamping, try the next candidate.
5. Fill `AiPlan` (`Exit`, `Normal`, `Points`, `OutLength`, `Gain`). Return false when no candidate is left.

`anchor` is the bot's home anchor: its spawn point, moved by the controller to the head position each time the bot is
home and more than 2 u away from any edge found by the rays. The `CompactWeight` term is what makes a guardian keep a
compact, defensible domain while a conqueror spreads.

If `SafeToStart` rejects the plan, the controller retries once with `depth` and `width` multiplied by 0.6, then falls
back to `Patrol`.

Fallback when no ray finds an edge (the bot is deep inside a large domain): walk toward the last exit point until an
edge is visible.

### 7.4 Encounters: `AiAttack.Pick`

For every visible enemy `v` with `Cuttable == true` (or only `onlyVictim` when re-evaluating an ongoing attack):

1. Sample its exposed trail at arcs `s = L - HeadGrace - 0.3 - k` (k = 0, 1, 2, ...), keeping the points `P` within
   `AttackRange` and within `SenseRadius` of the bot's head.
2. For each sample:

```
tMe      = max(0, |P - head| - ContactRadius) / mySpeed + TurnTime(toward P)
tHomeV   = v.DistHome / v.Speed
feasible = tMe < tHomeV                       (the trail is still there when I arrive)
gap      = L + v.Speed * tMe - s
lethal   = feasible and gap / (SparkSpeedOf(v) - v.Speed) < tHomeV - tMe
```

3. Keep one sample per enemy: the lethal one with the smallest `tMe`, else the feasible one with the smallest `tMe`.
4. Exposure of the bot:
   - `ZeroExposure` when the bot is home and `P` plus three points of the segment head-to-`P` are own domain.
   - Otherwise `exposure = tMe + distance(P, my nearest own cell) / mySpeed`. Reject the strike when
     `TrailLength + |P - head| + distance(P, my domain) > MaxTrailLength`, or when another visible enemy has
     `TimeToMyTrail < exposure + SafetyMargin`.
5. Desire:

```
value  = lethal ? 1.0 : DenialValue * min(1, L / 16)
desire = value * AttackDrive * exitBias[v]
         * (v.IsHuman ? HumanFocus * HumanAttackScale : 1)
         * (ZeroExposure ? 1.3 : 1)
         - (ZeroExposure ? 0 : Caution * exposure / 4)
```

6. Return the strike with the highest desire. The arbiter attacks when `desire >= AttackThreshold`.

`exitBias[v]` is drawn in `rng.Range(0.8, 1.2)` by the controller each time enemy `v` starts a new exit, so the same
situation does not always give the same answer, and the answer does not flicker between two decisions.

What this gives, with the starting values:

| Situation | Conqueror | Guardian | Hunter |
|---|---|---|---|
| Sure kill, 2 s of exposure | attacks | holds back | attacks |
| Sure kill, intruder on its own domain | attacks | attacks | attacks |
| Denial cut on a long trail, 2 s of exposure | no | no | attacks |
| Denial cut on the human, from home | no | attacks | attacks |

The human bias the designer asked for is `HumanFocus` (1.2 to 1.6): the same opportunity is taken more often when the
line belongs to the human. Target selection reads `IsHuman` for nothing else.

### 7.5 Security at home: `AiHome.PatrolTarget`

The bot walks along its border from the inside, never leaving its domain:

```
dir    = heading rotated by patrolSign * 35 degrees
edge   = EdgePoint(grid, me, head, dir, SenseRadius)
target = edge pulled back PatrolInset (1.5 u) toward the head
```

If no edge is found within 2 u in that direction (the domain is tiny or the bot is in a corner), flip `patrolSign` and use
`target = head + direction(heading + patrolSign * 60 degrees) * 1.0` (a small orbit).

A bot patrols during its dwell time after each return (`rng.Range(0.2, 0.6) + DwellExtra` seconds) and whenever no
loop is safe to start. While it patrols, `AiAttack.Pick` still runs at every decision, so a patrolling guardian cuts
any line that comes through or close to its domain.

### 7.6 Steering: `AiSteering.Heading`

```
h = angle(target - pos) + noise                         (noise redrawn by the controller at each decision, +-AimNoise)
probe = pos + direction(h) * 1.5
if view.Arena.SignedDistance(probe) > -view.Arena.Margin:
    try h +- 20, 40, 60, 80 degrees, nearest to the target first; keep the first heading whose probe is inside
```

This is enough to follow concave country borders without pushing into the rim. The steering is not a path finder.

### 7.7 Controller: `AiController`

Owns the `Rng`, the `AiPercept`, the `AiPlan`, the anchor, the timers (dwell, reaction, attack commitment) and the
arbiter of section 4.2. It also:

- advances the plan index when the head is within 0.5 u of the current waypoint, and skips waypoints that became own
  domain;
- applies `ReactionDelay`: a threat or an own spark first seen at time t is acted on from `t + ReactionDelay`;
- re-aims an attack at every decision by calling `AiAttack.Pick` with `onlyVictim`;
- resets everything when the round changes.

---

## 8. Continuous update, on screen or not

Requirement 2 of section 1 is already how the simulation works: `Simulation.Step` calls `DesiredHeading` for every alive
player at every tick, and nothing in the Core knows about the camera. The new AI must keep it that way:

- No reference to the camera, the screen or the human's position to decide whether to think.
- No reduced decision rate for far bots.
- The perception radius is centred on the bot itself, not on the human.

The ready gate at the start of a level (`GameSession.AwaitingStart`) pauses the whole simulation, bots included. This
is intended: the level has not started yet.

Test `Ai_AllBotsActFromTheFirstSeconds` (M1): in a headless round with no runtime at all, every bot has left its domain
at least once before t = 4 s, and no bot stays in `Patrol` for more than 6 s in a row while no enemy is visible.

---

## 9. Verification

### 9.1 Bench harness

`Assets/Tests/EditMode/Core/Ai/AiBenchKit.cs` runs seeded rounds without Unity and returns statistics. It is adapted
from the harness in `BotTests.cs` (`RunRound`, `Summary`, `RunSeeds`), without editing that file.

```csharp
public static AiBenchResult Run(int seeds, Func<int, ulong, IController> makeController, AiBenchOptions options);
// options: human index (-1 = bots only), arena (square or a country polygon), traits (classic, liquid, fire, electric), lasso
```

Statistics per player: captures, cells at the end, alive at the end, placed first, share of alive time spent trailing,
cuts made, kills, deaths by spark, attacks started and against whom, ticks held against the rim, time per intent.
Per run: share of rounds with a cut, with a spark kill, reaching time up; mean coverage; decision cost (mean, p99, max);
bytes allocated per decision after warm-up.

### 9.2 Gate of milestone M1

Bot-only rounds, 50 seeds, classic rules, square arena, line-up of 6.3 (asserted in the dotnet loop; 10 seeds and only
the invariants inside Unity):

| Metric | Target |
|---|---|
| Exceptions, invariant failures | 0 |
| Mean captures per bot | Conqueror and Hunter >= 4, Guardian >= 3 |
| Share of alive time spent trailing | 25 % to 70 % for every bot |
| Rounds with at least one cut | >= 85 % |
| Rounds with at least one spark kill | 30 % to 80 % |
| Rounds reaching time up | >= 40 % |
| Mean coverage at the end | 30 % to 85 % |
| Ticks held against the rim | 0 |
| Mean decision cost | < 0.2 ms (dotnet Debug) |
| Allocation per decision after warm-up | 0 byte |
| Determinism | same seed twice gives the same `Simulation.StateHash` at the end |

Personality separation (same 50 seeds; this is what proves the personalities exist):

| Metric | Target |
|---|---|
| Mean cells captured per excursion | Conqueror > Opportunist > Guardian |
| Deaths by spark per round | Guardian < Conqueror |
| Cuts made per round | Hunter highest |
| Time in `Patrol` | Guardian highest |

Human proxy (player 0 = Opportunist with `Skill` 0.4 and `HumanFocus` 1, flagged `IsHuman`, against the real line-up):

| Metric | Target |
|---|---|
| Proxy alive at the end | 35 % to 75 % of rounds |
| Proxy placed first | 15 % to 45 % of rounds |
| Attacks started against the proxy | more than against any single bot |

Country arenas (10 seeds each on France, Italy and Norway, loaded from `Assets/Resources/Europe/countries.json`):
no exception, rim-held ticks under 0.5 % of bot ticks, every bot captures at least once in 80 % of rounds.

Biomes (10 seeds each with the liquid, fire and electric trait sets): no exception, invariants hold.

Then, in the built player: `verify.ps1 -Steps setup,buildwindows,probe`, the probe hash equal at 30 and 144 fps, and
`Build/Play` refreshed for the designer's playtest. The designer's eyes are the last gate.

---

## 10. Milestones

Each milestone ends with a playable build and can be the last one.

| Milestone | Outcome for the player | Content |
|---|---|---|
| **M0 Foundations** | nothing visible | frozen API as stubs, factory and launch flag, bench harness |
| **M1 First playable AI** | bots with four personalities that grow, fall back, patrol and cut lines, the human first | sections 7 and 8, gate 9.2, v2 becomes the default |
| **M2 Smarter encounters** | bots that read the situation, defend their domain, use the biome | section 12.1 |
| **M3 Life** | bots that feel alive and differ from round to round, difficulty that follows the progression | section 12.2 |
| **M4 Cleanup** | nothing visible | legacy removal, contract rewrite, device performance |

M0 and M1 are fully specified here. M2 and M3 are specified at the level of intent and acceptance; the planning agent
of each milestone writes the detailed tasks using the M1 as-built report.

---

## 11. Tasks of M0 and M1

Size: S = a few hours of agent work, M = about half a day, L = more. Every task ships its tests and a report
`docs/ai/<task-id>.json` (section 13).

### 11.1 Task list

| Id | Task | Size | Owns (creates or edits) | Depends on |
|---|---|---|---|---|
| M0-1 | API skeleton: all types and signatures of section 5 with neutral stubs (`Sense` fills the own state only, `MustReturn` false, `Plan` false, `Pick` false, `PatrolTarget` = head, `Heading` = straight to target). `AiTraits` presets and derived values with their tests. `Tuning.BotSenseRadius`. `AiController` that compiles and stays home. | S | `Core/Ai/*.cs` (all files, created), `Core/World/Tuning.cs` (one constant), `Tests/EditMode/Core/Ai/AiTraitsTests.cs` | none |
| M0-2 | Bench harness `AiBenchKit` and a smoke test that runs it on the legacy bot. Loader for country arenas in tests. | M | `Tests/EditMode/Core/Ai/AiBenchKit.cs`, `AiBenchSmokeTests.cs` | M0-1 |
| M0-3 | `BotFactory`, launch flag `-bots legacy|v2`, `GameSession.CreateRound`, `AttractControllers` and the probe's bot round built through the factory. Default stays Legacy. | S | `Core/Ai/BotFactory.cs`, `Runtime/Game/GameSession.cs`, `Runtime/Probe/PlayerProbe.cs` | M0-1 |
| M1-A | Perception (7.1) | M | `Core/Ai/AiSenses.cs`, `Tests/.../AiSensesTests.cs` | M0-1 |
| M1-B | Safety (7.2) | S | `Core/Ai/AiSafety.cs`, `Tests/.../AiSafetyTests.cs` | M0-1 |
| M1-C | Conquest (7.3) | M | `Core/Ai/AiExpand.cs`, `Tests/.../AiExpandTests.cs` | M0-1 |
| M1-D | Encounters (7.4) | M | `Core/Ai/AiAttack.cs`, `Tests/.../AiAttackTests.cs` | M0-1 |
| M1-E | Home and steering (7.5, 7.6) | S | `Core/Ai/AiHome.cs`, `Core/Ai/AiSteering.cs`, `Tests/.../AiHomeTests.cs`, `AiSteeringTests.cs` | M0-1 |
| M1-F | Debug overlay: with `-aidebug`, draw for each bot its intent, its target, its plan and its perception disc. Runtime EditMode test for the sense radius and the camera (7.1). | S | `Runtime/Debug/AiDebugOverlay.cs` (new), `Tests/EditMode/Runtime/AiSenseRadiusTests.cs` | M0-3 |
| M1-G | Controller and arbiter (4.2, 4.3, 7.7), scenario tests, test of section 8 | M | `Core/Ai/AiController.cs`, `Tests/.../AiControllerTests.cs` | M1-A to M1-E |
| M1-H | Tuning and gate 9.2: run the bench, tune `AiTraits` values and module constants, write the gate tests, switch `BotFactory.DefaultBrain` to V2, build, probe, refresh `Build/Play`, write the as-built section in `docs/CONTRACT.md` | L | `Tests/.../AiGateTests.cs`, constants in `Core/Ai/*`, `BotFactory.DefaultBrain`, `docs/CONTRACT.md` (new section), `docs/ai/M1_AS_BUILT.md` | M1-G, M0-2, M1-F |

Paths are relative to `Assets/Scripts/` for code and `Assets/` for tests.

### 11.2 Dependency graph and waves

```
Wave 0   M0-1
            |
Wave 1   M0-2   M0-3   M1-A   M1-B   M1-C   M1-D   M1-E        (7 tasks in parallel)
                  |      \      \      |      /      /
Wave 2          M1-F            M1-G                           (2 tasks in parallel)
                  \              /
Wave 3              M1-H                                       (1 task, then the designer's playtest)
```

Why wave 1 is safe in parallel: every task owns different files, and every module is a set of pure functions over the
types frozen by M0-1. The modules do not call each other, except through `AiPercept` fields:

- M1-B, M1-C, M1-D and M1-E read `AiPercept`. Their unit tests build an `AiPercept` by hand, so they do not need M1-A.
- Only M1-G calls all the modules.

Unity lock: wave 1 tasks need Unity only for a final compile check. They run the dotnet loop while iterating and take
the lock once at the end. M0-3 and M1-F are the only ones that need the Unity editor for real.

### 11.3 Lean variant (fewer agents)

When agent budget is short, the same work fits in three sequential agents with no parallelism:

1. **Agent 1:** M0-1, M1-A, M1-B, M1-E (types, perception, safety, home, steering).
2. **Agent 2:** M1-C, M1-D, M1-G (conquest, encounters, controller). A bot plays at the end of this step.
3. **Agent 3:** M0-2, M0-3, M1-H (bench, wiring, tuning, gate, build). M1-F is dropped or postponed.

### 11.4 Required unit tests per module

| Task | Tests (names start with `Ai_`) |
|---|---|
| M0-1 | presets match table 6.1; derived values match 6.2; `Preset` returns a new instance each time |
| M1-A | enemy head at 15.9 u is visible, at 16.1 u it is not; enemy whose head is out of range but whose trail is in range is visible; `DistToMyTrail` ignores the last `HeadGrace` of the trail; `TimeToMyTrail` is +inf when home; `Cuttable` is false for a shielded enemy and for an already cut exit; `Sense` does not allocate; `Sense` does not change `StateHash` |
| M1-B | each trigger of 7.2 alone makes `MustReturn` true; none of them gives false; higher `Caution` returns earlier in the same situation; a shield longer than the way home disables the race trigger; `SafeToStart` rejects a loop next to an enemy and accepts the same loop when the enemy is far |
| M1-C | on a start disc in empty space a plan is found and its waypoints are outside own domain and inside the arena; a loop toward an enemy head scores lower than the same loop away from it; no plan is returned when less than the minimum loop time is left; the guardian's mean distance from its anchor is smaller than the conqueror's over 200 draws; no allocation; on a country polygon no waypoint is outside the arena |
| M1-D | a sample that is lethal by hand computation is reported lethal, a non lethal one is not; no strike on an enemy that is home, shielded, or already cut; the same strike has a higher desire against the human; `ZeroExposure` is true only when the path stays on own domain; a strike beyond `MaxTrailLength` is rejected; table of 7.4 holds with `exitBias = 1` |
| M1-E | the patrol target is always own domain; `patrolSign` flips in a dead end; the steering heading equals the direct angle in open space; the probe point is never outside the arena near a rim, square and polygon |
| M1-G | intent sequence on an empty arena is `Roam`, `Expand`, `Return`, `Patrol`, and the bot captures; a threat inside the margin switches to `Return` after `ReactionDelay` and not before; an own spark switches to `Return`; an attack is dropped when the victim gets home; decisions happen 10 times per second at 30, 60 and 144 Hz; same seed twice gives the same headings; a new round resets the controller; test of section 8 |

---

## 12. Later milestones

### 12.1 M2 Smarter encounters

Each item is one task that touches one module, so they can run in parallel after a short planning step. The gate is the
M1 gate plus the acceptance line of each item.

| Id | Item | Module | Acceptance |
|---|---|---|---|
| M2-1 | **Loop shapes.** Add the Strip (shallow and long, hugging the border: the guardian's loop), the Lobe (deep and narrow: the conqueror's loop) and an arc variant with 4 to 6 waypoints. Shape weights come from the traits. | `AiExpand` | each archetype uses at least 2 shapes; the guardian's mean depth drops, its captures do not |
| M2-2 | **Threat direction.** `TimeToMyTrail` ignores enemies moving away (closing speed <= 0), and counts an enemy's turn time. Fewer useless retreats. | `AiSenses`, `AiSafety` | share of returns followed by no enemy approach within 2 s drops by half; deaths do not rise |
| M2-3 | **Guard behaviour.** At home, a guardian moves toward the border side where an enemy is visible, and intercepts intruders whose trail crosses its domain with priority. | `AiHome`, `AiAttack` | intruder trails crossing a guardian's domain are cut in more than 60 % of cases |
| M2-4 | **Counter attack and blocking.** When threatened by an enemy that is itself exposed, compare "run home" with "cut it first" and pick by `Aggression`. Add the blocking strike: aim between the victim and its home point. | `AiAttack`, arbiter | hunters win more races than they lose; no rise in hunter deaths above 20 % |
| M2-5 | **Short memory.** An enemy seen in the last 1.5 s is remembered at its last position and counted as a threat with growing uncertainty. | `AiSenses`, `AiPercept` (new fields) | bots are cut less often by an enemy that just left their disc |
| M2-6 | **Round phases.** Opening (first 15 s): no attacks below the lethal value, larger loops. End (last 20 s): the leader stops taking risks, the others raise `Ambition` and `Aggression`. | arbiter, `AiTraits` (phase modifiers) | the leader at t = 70 s wins more often than in M1; trailing bots capture more in the last 20 s |
| M2-7 | **Biome play.** Fire: a kill is worth more with a big victim, and a big bot keeps a wider margin. Electric: after a speed boost, chain a deeper loop or a second strike. Liquid: while shielded, go deep into enemy domain. | `AiAttack`, `AiExpand`, `AiSafety` | per biome bench: the bots' kill reward usage is above the M1 figure |
| M2-8 | **Ring and lasso.** Take the ring when it is safe and close, curl a pocket when charged. Only matters when the lasso option is on. | new `AiLasso` | with lasso on, pockets are made in more than 30 % of rounds |

### 12.2 M3 Life

| Id | Item | Acceptance |
|---|---|---|
| M3-1 | **Mood.** Two running values, confidence and fear, moved by events (near miss, kill, loop lost, domain stolen), which shift `Ambition`, `Caution` and `Aggression` for a few seconds. | the same bot behaves measurably differently in the 5 s after a near miss |
| M3-2 | **Grudge.** A bot remembers who cut it or stole its domain and multiplies its attack desire against that player for 20 s. | revenge strikes exist in the bench and are visible in the debug overlay |
| M3-3 | **Human-like steering.** Replace the per decision aim noise by gestures: hold a heading, correct in steps, overshoot a little. | trajectories pass a designer review on screenshots; gate metrics unchanged |
| M3-4 | **Mistakes.** Rare errors scaled by `1 - Skill`: staying out one beat too long, misjudging a race. | lower `Skill` gives measurably more deaths and fewer kills |
| M3-5 | **Generated personalities.** Each bot draws its five knobs around its archetype, with a matching name. | two bots of the same archetype differ in the bench statistics |
| M3-6 | **Difficulty.** One scalar per level maps to `Skill`, `HumanFocus` and the line-up. It follows the Europe progression: later countries are harder. | human proxy win rate goes down monotonically over 4 difficulty steps |
| M3-7 | **Leader focus.** Attack desire is raised against the current leader. | the leader at mid round is attacked more than the others |

### 12.3 M4 Cleanup

- Move the rule tests that use the legacy bot to `BotFactory` or to scripted controllers, then delete `Core/Bots/` and
  `BotTests.cs`. Needs the designer's agreement: some of those tests assert seeded outcomes.
- Rewrite contract sections 5.7 and 9 from the as-built reports.
- Measure the tick cost on a real Android device with the `perfslope` step.

---

## 13. Rules for the agents

1. Read sections 1 to 5 and the section of your task. Read the source files named in section 2 that your task touches.
2. Work in the dotnet loop. Take the Unity lock only when you need Unity.
3. Edit only the files your task owns. If you need a change elsewhere, write it in your report as a request.
4. Do not weaken a test to make it pass. If a target of this document looks wrong, say so in your report.
5. Never write to `Build/Windows`, `Build/Play` or `Build/Android` unless you are the gate task.
6. Finish with the full Core test run, not only your filter. Report the counts you read in the output.
7. Write your report to `docs/ai/<task-id>.json`:

```json
{
  "task": "M1-C",
  "status": "done | partial | blocked",
  "files": ["Assets/Scripts/Core/Ai/AiExpand.cs"],
  "tests": { "added": 6, "passed": 6, "failed": 0, "full_core_run": "passed 812, failed 1 (known: WaveC_Composites_KeepTheirFetchCount)" },
  "constants_changed": [{ "name": "RiskWeight", "from": "L(0.5, 2.5)", "to": "L(0.5, 2.0)", "why": "..." }],
  "deviations_from_spec": [],
  "requests_to_other_tasks": [],
  "not_verified": []
}
```

Known failing test before this work: `WaveC_Composites_KeepTheirFetchCount` (rendering, unrelated).

---

## 14. Open decisions for the designer

These have a default in this document. The work can start without an answer.

| Question | Default taken |
|---|---|
| Perception radius: half the screen height (16 u), half its width (9 u) or half its diagonal (18.4 u)? | 16 u |
| Should a bot also know its own domain outside its perception disc (where home is)? | yes, a player always knows where its colour is |
| Line-up of a real round: always Conqueror, Guardian, Hunter, or drawn per level? | fixed in M1, per level in M3-6 |
| How much harder against the human? | `HumanFocus` 1.2 to 1.6, tuned at the M1 gate with the human proxy |
| Delete the legacy bot at the end? | kept until M4, deleted only with agreement |

---

## 15. As built (2026-11-27): simplified build, then M2 and M3

Credits were short, so M0 and M1 were first folded into one compact implementation, and M2 and M3 were then built on top of
it in one pass (code only: nothing was run in Unity, no player build, no screenshot, only the dotnet loop of `tools/CoreTests`).
The frozen API of section 5 was NOT built as written; the behaviour of sections 4, 6, 7 and 12 was.

### 15.1 Files (all under `Assets/Scripts/Core/Ai/`)

| File | Content |
|---|---|
| `AiTraits.cs` | archetypes (6.1), derived values (6.2), shape weights, `Generate` (M3-5), `ApplyDifficulty` (M3-6), constants |
| `AiController.cs` | the only `IController`: fields, arbiter (`Decide`), steering with gestures, public test surface (a `partial` class) |
| `AiPerception.cs` | 360 degree disc, threat sources, memory (M2-5), threat time with direction and turn (M2-2) |
| `AiPlanner.cs` | loop shapes (M2-1), return, patrol and guard drift (M2-3), ring and lasso curl (M2-8) |
| `AiCombat.cs` | safety, strikes (cut, chase, block), counter attack (M2-4), biome value of a kill (M2-7), mistakes (M3-4) |
| `AiMood.cs` | mood and grudge from observed events (M3-1, M3-2), leader focus (M3-7), phases (M2-6), biome modifiers (M2-7) |
| `AiAdapt.cs` | iteration 3 (15.5): attention, reaction time, stalking, intruder interception, model of the human, hesitation, patrol variety |
| `AiSenses.cs` | internal geometric helpers copied from the legacy `BotSenses` (the legacy folder is no longer called) |
| `BotFactory.cs` | `BotBrain { Legacy, V2 }`, `Create(brain, slot, seed, gentle, attract, difficulty)`, line-ups, `SpeedFactors` |
| `AiDifficulty.cs` | the difficulty model of section 16: the lever table, the thresholds, the line-up, the skill budget share |

There are still no public `AiPercept`, `AiPlan` or static module classes; the percept and the plan are private members of the
partial class. `Tuning.BotSenseRadius` does not exist (`AiTraits.DefaultSenseRadius`, 16 u). Not built: debug overlay (M1-F),
the `AiBenchKit` of 9.1 in its full form (a smaller kit exists in `Tests/EditMode/Core/AiBenchKit.cs`), the full gate of 9.2,
country-arena and probe checks, M4.

Wiring: `GameSession.CreateRound` and `AttractControllers` build their bots through `BotFactory`. V2 is the default;
`-bots legacy` brings the old bots back. `CreateRound` passes `GameSession.RoundDifficulty(country)`: 0.5 without a country,
else `0.25 + 0.65 * min(1, EuropeProgress.Current.WonCount / 20)`; `-aidiff 0.8` on the command line forces it. `PlayerProbe` and
every test still build `BotController` directly. The legacy folder and the rules code are untouched.

### 15.2 What each item does

| Item | As built |
|---|---|
| M2-1 shapes | Bite (2 waypoints), Strip (3, shallow 0.4 x depth, 1.9 x depth long, border hugging by the compact weight), Lobe (2, 1.25 x depth deep, 0.35 x depth wide), Arc (5 points on a half disc of radius 0.75 x depth). Weights from the knobs (`AiTraits.ShapeWeight`). The plan holds up to 7 waypoints plus the closing point R (the last element, always). Plans are rejected when the first point is own domain, two points are under 0.6 u apart, less than a third of the sampled area is gain, or the start is unsafe. |
| M2-2 threat direction | A visible enemy more than 3 u from the trail whose closing speed is 0 or less is ignored; an approaching one adds its turn time. `timeHome` also counts the bot's own turn toward home. |
| M2-3 guard | Guardian (`Caution * (1 - Ambition) >= 0.3`) at home drifts to the border point toward the nearest visible enemy; a hunter (Aggression >= 0.7) stalks the nearest visible enemy that is out on a loop. A strike point on the bot's own domain (or an enemy head on it) is an intruder strike: desire x (1.25 + 0.8 x guard weight, at most 0.6) and a threshold x 0.75. |
| M2-4 counter and block | `TryCounter`: on a threat return from a visible, exposed, cuttable enemy that the bot reaches before it reaches the bot's trail, the strike desire + 0.7 x Aggression - 0.2 is compared to the threshold. Block: a point 3 to 7.5 u ahead of the victim's head, on the straight line home when it heads home (cos >= 0.6), else on its heading; the bot must reach it before it is exposed (+0.3 s) and the cut must be lethal. A chase of a victim 5 u or more from home aims ahead of its head (lead at most 1.5 s) and upgrades itself to a cut or a block as soon as one is feasible. |
| M2-5 memory | An enemy seen in the last 1.5 s but not now is a threat source at its last position, its uncertainty (0.5 x speed x age) taken off the distance; also used by `SafeToStart` and the risk of the plan. |
| M2-6 phases | Opening: `t < max(10 s, 4 % of the round)`: depth x 1.25, Ambition +0.1, no attack below a lethal one (a counter is allowed). End: the last `max(20 s, 10 %)` or the leader owns 75 % of the conquest goal (cells / (0.97 x arena cells x (share - 0.005))): the leader gets Caution +0.25, Ambition -0.2, Aggression -0.15; the others Ambition +0.2, Aggression +0.2 (+0.1 in the race). |
| M2-7 biomes | Fire (KillInheritance): lethal value 1 + Share x victim cells / own cells (cap 1.5); a bot owning more than 12 % of the arena adds up to 0.7 s to its safety margin. Electric (KillSpeedBoost): while `SpeedMultiplier > 1` or for 10 s after a kill, loops x 1.25 deeper and the attack threshold x 0.85. Liquid (KillShield): while shielded for more than 1 s, loops x 1.4 deeper and rival domain worth x 1.6 (the trail budget and the threat time already follow the shield). |
| M2-8 ring and lasso | Only with `LassoEnabled`. New intent `Ring`: taken when the ring is within 8 u, the trail budget allows it, the way does not cross the own trail and no visible enemy head is within 6 u of the bot or the ring. When charged and past the first waypoint, a 75 % draw per exit curls a b x w pocket (legacy geometry, plan replaced by 3 points + R). |
| M3-1 mood | Confidence and fear, decay time 4 s, moved by events seen between decisions: kill (+0.5 / -0.3), cut made (+0.25), exit cut (fear +0.5, confidence -0.3), domain lost (at least 60 cells and 4 %: fear +0.25), capture of 100 cells or more (+0.1), near miss (an enemy head within 1.5 u of the exposed trail, 3 s cooldown: fear +0.35). Effect: Ambition +0.25 (confidence - fear), Caution +0.35 fear - 0.15 confidence, Aggression +0.25 confidence - 0.1 fear (`AiController.Effective`). |
| M3-2 grudge | The attacker of a cut exit (`Spark.Attacker`) or the player whose domain grew when domain was lost gets x 1.6 attack desire for 20 s. |
| M3-3 steering | Roam, Expand and Patrol hold a heading and correct only past a dead band of `AimNoise` (2 to 8 degrees), with an overshoot (up to 0.8 x band) that fades in 0.3 s; the random part is drawn once per decision. Return, Attack and Ring steer exactly. Rim avoidance is unchanged. |
| M3-4 mistakes | At each new threat, with `slip = 1 - Skill`: probability 0.25 x slip of reacting 0.4 to 0.9 s late, 0.2 x slip of thinking the enemy is 0.4 to 0.8 s slower for that threat. |
| M3-5 personalities | `AiTraits.Generate(archetype, seed)`: Ambition, Caution, Aggression within +-0.10, Skill within +-0.08, HumanFocus x 0.9 to 1.1, a name from the archetype's pool. `BotFactory` uses it; `Preset` is still the exact table, and every test of the table uses `Preset`. |
| M3-6 difficulty | SUPERSEDED by section 16. As first built: `ApplyDifficulty(d)`: Skill +-0.25, Aggression +-0.10, HumanFocus x 0.75 to 1.25 around 0.5 (neutral). Line-up of a real round: d below 1/3: Conqueror, Guardian, Opportunist; 1/3 to 2/3: Conqueror, Guardian, Hunter (as before); 2/3 and above: Hunter, Conqueror, Hunter. The attract line-up is unchanged and ignores the difficulty. |
| M3-7 leader focus | Attack desire x (1.25 + 0.2 x Aggression) against the player with the most cells (the human included). |

### 15.3 Constants changed or added

`DenialValue` 0.45 to 0.7 (any cut costs the owner the whole loop); new `ChaseValue` 0.6 (was 0.5); the denial value scales
with `0.4 + L/20` instead of `L/16`; the chase starts at `L >= 8` (6 for a victim 5 u or more from home) and `tHomeV >= 0.8`;
`FeasibleSlack` 1.2 to 1.0 with a new `ReactionLatency` of 0.25 s; a victim not heading home keeps its trail 1.0 s longer
(`OutboundLife`); the attack threshold is x (1 - 0.25 Aggression) and the exposure penalty x (1 - 0.5 Aggression). The archetype
table of 6.1 is unchanged. New: memory 1.5 s, grudge 20 s x 1.6, mood decay 4 s, near miss 1.5 u, phases (see above).

### 15.4 Measured (dotnet Debug, classic rules unless stated, 4 archetypes, 240 s rounds)

6 seeds, line-up Opportunist, Conqueror, Guardian, Hunter: 36 cuts and 6 spark kills in 6 rounds (the simplified build made 7
cuts and 0 kills in 3 rounds); a cut in 6 of 6 rounds, a kill in 6 of 6. Over 14 seeds: 84 cuts (6 per round), 11 kills, a cut in
14 of 14 rounds and a kill in 9 to 10 of 14. Cells captured per excursion: Conqueror 963, Hunter 611, Opportunist 603,
Guardian 359 (Conqueror above Guardian: yes). Time in Patrol: Guardian 34 %, Opportunist 21 %, Hunter 19 %, Conqueror 13 %
(Guardian highest: yes). Cuts per 6 rounds: Opportunist 11, Guardian 10, Hunter 10, Conqueror 5 (Hunter highest: NO, the hunters
attack as often but lose more loops themselves: 11 loops lost against 1 for the guardian). Mean loop depth: Conqueror 9.1 u,
Opportunist 6.9, Hunter 6.1, Guardian 4.4; every archetype uses all four shapes. Human proxy (Opportunist, Skill 0.4, 6 seeds):
attacks started on the proxy 32, on the conqueror 51, the hunter 28, the guardian 13 (more than any single bot: NO; extra
HumanFocus up to 5 only raised it from 32 to 36, so the limit is the number of feasible cuts on its trail, not the desire);
proxy alive 4 of 6, first 1 of 6. Lasso on: 33 rings taken, 39 curls planned, 30 pockets, a pocket in 6 of 6 rounds. Intruders
(a trailing head on another living player's domain): 409 episodes, 15 cut (3.7 %), far from the 60 % of M2-3: most are shallow
incursions of a neighbour that are over before anyone can reach them. Biomes (3 seeds x 120 s): no exception in classic, Liquid,
Fire and Electric; the trait invariants hold every tick for 45 s in each (lasso on). Same seed, same `StateHash`, in every set.
Decision cost: 0.023 to 0.025 ms mean per decision (Debug, 9603 decisions), 0 bytes allocated per decision after warm-up.

Known weaknesses: a bot that is chased runs home (its safety rule fires), so chases mostly end with a victim at home; kills
need a victim more than about 7 u from home, which is rare at these loop sizes; counter attacks are almost never chosen (1 in 6
rounds); hunters lose loops; the proxy is not the most attacked player; M2-2 and M2-5 have no isolated scenario test (they
are exercised by the round statistics only). Not verified: Unity compile of `GameSession.cs` (the `RoundDifficulty` helper),
country arenas, the probe and any build, anything visual (gestures, shapes), the hash at 30 and 144 fps for a full round (only
the decision count was compared across rates).

Tests (all new files named `Ai*`, run with `--filter "FullyQualifiedName~Ai"`, about 47 s for 17 tests): `AiSmokeTests` (three, as
before), `AiAdvancedTests` (biomes and invariants, determinism, tick rate, personalities, difficulty, shapes, phases, mood and
grudge, human proxy, lasso, cost), `AiSeparationTests` (the separation of 9.2), kit `AiBenchKit`.

### 15.5 Iteration 3 (2026-11-27): naturalness and adaptability

One agent, code only, from the conclusions of 15.4. **Nothing of this iteration was run**: no test was written or run (designer's
instruction), no Unity, no build; only `dotnet build tools/CoreTests/PainterIO.CoreTests.csproj` (0 errors, 0 warnings, the existing
Ai tests compile unchanged). New code is in `AiAdapt.cs`, with small hooks in `AiController`, `AiCombat`, `AiPlanner` and `AiMood`.
No public signature changed; new read-only counters: `Stalks`, `Intercepts`, `Hesitations`, `FocusA`, `FocusB`.

| Item | Finding addressed | As built |
|---|---|---|
| I3-1 Stalking | bots are rarely in position when the human is out | At home, a bot with effective Aggression >= 0.5 (hunter, opportunist) outside the opening picks a focused, visible enemy out on a loop (trail >= 4 u, head >= 3 u from its domain, no spark, not shielded) and walks to the point of its own domain nearest to the midpoint between the victim's head (or 3 u ahead of it when it is outbound) and the victim's nearest domain, 1.5 u inside. It holds its next loop meanwhile, for 1.5 + 2.5 x Aggression s per excursion (x (1 + 0.6 humanStalk) against the human), then gives up until the victim's next exit. Replaces the old hunter border drift of M2-3 (the guardian drift is unchanged). TryAttack still runs every decision. Not against the human in the gentle first round. |
| I3-2 Self-preservation | hunters lose 11 loops against 1 | A non-lethal strike may cost at most `MaxTrailLength x (1.1 - 0.3 Caution - 0.2 fear)` of trail (was x 1.3; lethal stays 1.3), and no strike (counter attacks excepted) may cost more exposure than `(5 - 2.5 Caution) x (1 - 0.3 fear)` s (x 1.4 when lethal). While attacking (not a counter), the safety margin grows by `0.4 x (0.5 + Caution + fear)` s. A trailing chase ends when own trail + distance home exceeds `MaxTrailLength x (0.85 - 0.2 fear)`. |
| I3-3 Intruder interception | intruders are cut 3.7 % of the time | At home, when no cut of the existing trail is feasible and the enemy head is on the bot's domain, the bot aims at the earliest point ahead of the head (1 u steps up to 8 u, stopping where the head would leave the domain) that it reaches at most 0.6 s after the trail is drawn there. Kind `Block`, not lethal, valued as a denial cut, zero exposure when the way is own domain. Re-aimed every decision while the head stays on the domain, else it becomes a chase. |
| I3-4 Model of the human | raising HumanFocus barely helps; adaptability | Each bot keeps running stats of the human: mean loop length (EMA 0.3 of the longest trail of each exit), cuts per minute, its domain against the mean domain of the living bots. `humanStalk = clamp((meanLoop - 10) / 14)` lengthens stalks and raises the human's attention score; `humanAggro = clamp(cuts per minute / 2)` adds up to 0.5 s of safety margin when the human is the threat; a soft rubber band multiplies HumanFocus by `clamp(1 + 0.35 (ratio - 1), 0.75, 1.35)`. The stats use the whole view (like a scoreboard), not only the disc. |
| I3-5 Attention | naturalness | Every 4 to 7 decisions (at once when the focus leaves the disc or there is none), the bot focuses on the two visible enemies with the best score: danger (closeness, x 2 when the bot is out, x 0.5 at home) + temptation (trail length / 12 up to 1.5, x grudge and leader bias, x HumanFocus for the human, + 0.8 for an intruder) x (0.5 + Aggression); the current focus gets x 1.2. Strikes on an unfocused enemy have x 0.8 desire (not a counter attack); a threat from an unfocused enemy is seen 0.12 s later. |
| I3-6 Reaction time | naturalness | The reaction delay to a threat is x 0.7 when the threat is within 6 u and in front (cos > 0.5), x 1.3 from behind (cos < -0.5), + 0.05 s per extra visible enemy, + 0.12 s outside the focus. |
| I3-7 Hesitation and patrol variety | robotic patterns | Once per stay at home, when ready to leave with an enemy head within 0.6 x SenseRadius, a draw below `0.3 + 0.5 Caution` delays the plan by 0.25 to 0.8 s (the bot keeps walking its border). Each stay at home draws a patrol angle in 25 to 50 degrees (was 35) and a 30 % side flip; every 2 to 5 s while patrolling the side flips with 35 %. |

Considered and skipped: feints (risk of reading as a bug, little value without a visual review); making counter attacks more
frequent (needs measurement to tune, the exposure cap now interacts with it); a dedicated "time out" stat of the human (the loop
length already carries it); predicting the human's exit side from its history (more state, unclear gain).

Constants added (all private, `AiAdapt.cs` unless stated): `UnfocusedDesire` 0.8, `UnfocusedReaction` 0.12 s, `FocusStickiness`
1.2, `FrontReactionScale` 0.7, `BehindReactionScale` 1.3, `FrontReactionRange` 6 u, `BusyReaction` 0.05 s, `StalkMinAggression`
0.5, `StalkMinTrail` 4 u, `StalkMinHome` 3 u, `StalkInset` = `PatrolInset`, `InterceptStep` 1 u, `InterceptReach` 8 u,
`InterceptLate` 0.6 s, `HuntMargin` 0.4 s, `HumanWaryMargin` 0.5 s, `HumanBandSlope` 0.35, `HumanBandMin` 0.75, `HumanBandMax`
1.35, `HesitateRadiusFactor` 0.6, patrol angle 25 to 50 degrees. Changed: the strike trail cap (`AiCombat`, x 1.3 for every
strike, now only lethal ones). Determinism: every new draw comes from the bot's Rng inside a decision; the new arrays are
allocated in `Bind`; the decision adds one pass over the players (human stats) and at most two `NearestOwned` calls while stalking.

Not verified (no run at all): every behaviour above, the effect on the 15.4 figures (cuts, kills, loops lost by hunters, attacks on
the proxy, intruder cut rate), the decision cost, the determinism and tick rate tests, the Unity compile of the new file.



### 15.6 Rule v2.0 (2026-11-29): field bonuses, per-exit lasso, difficulty remap (contract 35)

Changes in `Assets/Scripts/Core/Ai/`:

- Ring intent generalized to the field bonuses (`AiPlanner.TryRing`, `AiController.ringKind`): every decision with the Patrol, Roam or
  Expand intent the bot considers the lasso ring (only when the ring exists and it is not charged), the Boost and the Shield on the
  field, and goes for the nearest acceptable one. A bonus is acceptable when it is within a range from the personality (6 to 12 u:
  Boost `0.5 Ambition + 0.5 Aggression`, Shield `0.6 Caution + 0.4 Aggression`, effective knobs), the trail budget allows it
  (`length + 2 d <= MaxTrailLength`), the way does not cross the own trail and no visible enemy is within 6 u of the bot or the
  bonus (the old `RingSafe` rules). A bot with more than 1 s of the same effect left ignores that bonus. The intent ends when the
  bonus is gone, wanted no more or unsafe. The lasso ring path is unchanged (in PerExit mode there is no ring).
- Boosted and shielded bots play bolder: a boost counts as the kill chain (`boostChain`: depth x 1.25, attack threshold x 0.85), a
  shield of more than 1 s already did (depth x 1.4, rival domain x 1.6, longer trail budget, no retreat while it covers the way home).
- Speed reads: the planner and the strike evaluation use `SimView.TotalSpeedMultiplier` (the Boost bonus included) instead of
  `PlayerState.SpeedMultiplier`; `SimView.EffectiveSpeed` already included the boost.
- Per-exit lasso: the existing curl logic (`TryCurl`, once per exit while charged, `LassoChance` draw, reset when home) is exactly the
  per-exit use; `lassoOn` (rings) is now `LassoEnabled && LassoMode == Rings`; `RingsTaken` counts ring pickups only.
- Difficulty: REPLACED by section 16 (2026-12-01). The remap of this rule (E = -0.5 + 1.4 d, `AiTraits.OldScale`, the
  `Danger*` overrides, `NoHunterBelow` 0.4, `TwoHuntersFrom` 0.8) no longer exists; `AiTraits.ApplyDifficulty(d)` and
  `BotFactory.Create(..., difficulty)` keep their signatures and now apply the model of section 16.
  `BonusTests.Bots_BothBrainsPlayWithBonusesAndPerExitLasso` plays both brains with both bonuses and the per-exit lasso for 120 s.

Not verified: the bonus intent frequency and its effect on the 15.4 figures, the legacy brain (it ignores the bonuses, so
it only meets them by chance).

Bomb (rule v2.5, SKILLS_CONTRACT section 9.3): `TryRing` loops over `BonusTypes.Count`; the Bomb is a candidate only when the
round has bombs on (`bombOn`: `UseBonuses && BombBonus.Enabled && CanPickBonus(self, Bomb)`), so a round without bombs is
bit-identical. A bomb is always wanted. Its range (`BombRange`) starts like a Boost (6 to 12 u by `0.5 Ambition + 0.5
Aggression`) and is multiplied by `1 + 0.6 (0.5 + Aggression) heads + 0.8 (0.5 + Ambition) domain`, capped at 24 u: heads =
unshielded visible rival heads within the bot's own `BombRadiusOf` of the bomb (at most 3), domain = share of rival domain among
13 cells sampled in that disc. In `RingSafe` a bomb weighs `1.5 d` on the trail budget (it closes the excursion) and a rival
head inside the blast is a victim, not a threat; `BombRaceWon` drops the bomb when a visible rival that can pick it up reaches
it no more than 0.3 s after the bot. Self-preservation (`TryLeaveBomb`, step 5b of the arbiter, only at home in Patrol or
Roam): when the head is within `BombRadiusOf(rival) + 0.25` of a bomb and that visible rival (one that can pick it up) reaches
it within the bot's way out + 2 s, the bot walks to an own-domain point 1.5 u outside the disc (a 7 ray fan away from the bomb,
1.2 u inside its border), drops a walk to a loop start, starts no loop, and holds outside (gate widened to radius + 3 u) while
the danger lasts; cornered, it does nothing. A bot out on a trail (Expand, Return, Attack, Ring) does not dodge. The weakest
bots (`UseBonuses` false) neither take nor fear bombs. Tests: `BombBotTests` (`V25_Bot_`).

## 16. Difficulty model (2026-12-01): one input, every lever

Designer request: "even at 0 % the bots are a bit too hard; rework from scratch how difficulty is handled so it is far more
progressive: at 0 % they must be really not very good, and at 100 % very good but still beatable". The percentage is driven
by the campaign (0 % on the first country, 100 % on the last of 46), so the whole range has to mean something.

This section REPLACES what M3-6 (15.2) and 15.6 say about difficulty. The model is one file, `Core/Ai/AiDifficulty.cs`:
one input d in 0..1, a table of levers with a value at 0, 25, 50, 75 and 100 percent (linear between two columns), a list of
thresholds that switch a behaviour on, the line-up, and the share of the skill budget. Its contract is MONOTONICITY: for
d1 <= d2 no lever is easier at d2 than at d1, a behaviour that is on stays on, the line-up never gets weaker
(`AiDifficultyTests.Difficulty_EveryLeverIsMonotonicOverTheWholeRange` checks it every half percent).

### 16.1 Where the one value goes

`GameSession.RoundDifficulty(country)` = `PowerSettings.BotDifficulty()`: `-aidiff x`, else the automatic value of the
campaign while the skill tree is on, else the percentage of the page. `GameSession.CreateRound` and `GameSession.TreeSkills`
apply it to the three places a bot is made of:

| Part of the bot | Call | Notes |
|---|---|---|
| Brain and line-up | `BotFactory.Create(brain, slot, seed, gentle, false, d)`: `AiDifficulty.Lineup(d)` picks the archetype, `AiTraits.Generate` draws the personality, `AiTraits.ApplyDifficulty(d)` copies `AiDifficulty.At(d)` into it | the personal character survives: Skill = the table's skill + the bot's own offset from 0.6 (a hunter + 0.1, a generated bot +- 0.08), Aggression + the table's offset, HumanFocus x the table's factor |
| Body | `config.PawnSpeedFactors = BotFactory.SpeedFactors(playerCount, humanIndex, d)` | per-player pawn speed factor of the simulation (16.4); null from 75 % on |
| Skills (skill tree mode) | `BotSkillDraw.Skills(seed, index, botCredits, humanSkills, d)` | the share of the budget the bot may spend (16.2, last row; `docs/skills/SKILLS_CONTRACT.md`) |

The attract match gets none of it (`BotFactory.Create(..., attract: true)` never calls `ApplyDifficulty`, no speed factor,
the plain 60 to 100 percent skill draw): its look is unchanged. A personality that never went through `ApplyDifficulty`
(every `Preset`, every test of the table) has every lever at its neutral value and plays bit for bit as before (checked on
16 state hashes of bot rounds, before and after). `ApplyDifficulty` must be called once, on a fresh personality.

### 16.2 The table

| Lever (`AiDifficultyProfile` field) | 0 % | 25 % | 50 % | 75 % | 100 % | What it changes |
|---|---|---|---|---|---|---|
| **Body** | | | | | | |
| Pawn speed factor (`SpeedFactor`) | 0.80 | 0.88 | 0.95 | 1.00 | 1.00 | the bot's pawn is slower than the human's below 75 %; never faster |
| **Perception and reaction** | | | | | | |
| Skill knob (`Skill`) | 0.15 | 0.35 | 0.55 | 0.72 | 0.85 | reaction and steering precision of the personality (6.2) |
| Reaction time added (`ReactionExtra`, s) | 0.75 | 0.40 | 0.11 | 0.04 | 0 | on top of the delay of the Skill knob |
| = typical reaction to a threat (s) | 1.16 | 0.75 | 0.40 | 0.27 | 0.22 | never under `MinReactionFloor` 0.22 s (the 10 Hz decision clock adds up to 0.1 s) |
| Steering dead band added (`AimExtra`, rad) | 0.10 | 0.06 | 0.03 | 0.01 | 0 | wobbly loops; total 0.23 / 0.17 / 0.12 / 0.08 / 0.06 rad |
| Strike aim error (`StrikeAimError`, rad) | 0.30 | 0.20 | 0.12 | 0.07 | 0.04 | heading error while attacking, redrawn every 0.4 to 0.8 s; never 0 |
| Sloppiness (`Sloppiness`) | 1.0 | 0.6 | 0.22 | 0.1 | 0 | share of the new threats it mishandles (late by 0.4 to 0.9 s, or misjudged): 69 / 43 / 24 / 14 / 7 % |
| Danger radius (`DangerSenseRadius`, u) | 7 | 10 | 14 | 16 | 16 | it notices a threat to its trail, and checks before leaving home, only this far (the view is 16 u) |
| Wary range (`WaryRange`, u) | 3 | 3 | 3.5 | 5 | 8 | an enemy that is not heading for the trail is ignored only beyond this distance from it |
| Memory (`MemorySeconds`, s) | 0.3 | 0.7 | 1.1 | 1.5 | 1.5 | how long an enemy that left the view is remembered |
| Attention lag (`UnfocusedReaction`, s) | 0.45 | 0.32 | 0.20 | 0.12 | 0.10 | extra reaction time to an enemy it was not watching |
| **Safety** | | | | | | |
| Safety margin offset (`SafetyMarginOffset`, s) | -0.55 | -0.35 | +0.05 | +0.30 | +0.60 | added to the margin of the personality (0.3 to 1.5 s): how early it runs home when threatened |
| Departure safety (`DepartureSafety`) | 0.5 | 0.7 | 1.0 | 1.1 | 1.5 | how much clearance from the enemies it wants before it starts a loop |
| Cut reaction (`CutReactionDelay`, s) | 1.0 | 0.6 | 0.22 | 0.1 | 0 | it keeps going straight this long after its trail was cut |
| Home leash (`HomeLeash`, u) | 60 | 40 | 19 | 16 | 11 | the farthest from its domain it goes (loops, strikes and pickups are kept inside it, and it turns back 2 u past it); the weak bots wander out of sight of their way home |
| **Conquest** | | | | | | |
| Loop depth and trail budget (`DepthFactor`) | 0.75 | 0.82 | 0.90 | 1.00 | 1.00 | size of the loops of the personality |
| Rest between loops added (`DwellExtra`, s) | 2.5 | 1.5 | 0.7 | 0.2 | 0 | time spent at home doing nothing |
| Hesitation (`HesitationBonus`) | +0.5 | +0.3 | +0.1 | 0 | 0 | added to the chance of hesitating at the border (and the pause lasts up to 2.5 times longer) |
| Shyness (`Shyness`) | 1.0 | 0.6 | 0.25 | 0 | 0 | loops planned away from the enemies (risk weight x 3 at 1); from 0.5 a guardian does not walk at the enemy it watches |
| Personal space (`PersonalSpace`, u) | 12 | 8 | 5 | 4 | 4 | at home, it backs away from an enemy head this close instead of walking its border |
| **Encounters** | | | | | | |
| Aggression offset (`AggressionOffset`) | -0.30 | -0.18 | -0.04 | +0.06 | +0.12 | how often it attacks |
| Human focus factor (`HumanFocusFactor`) | 0.2 | 0.6 | 1.0 | 1.3 | 1.5 | attack desire when the victim is the human (x the archetype's 1.2 to 1.6) |
| Attack delay (`AttackDelay`, s) | 1.5 | 0.8 | 0.25 | 0.1 | 0 | an opening must stay open this long before it commits |
| Attack range (`AttackRangeFactor`) | 0.5 | 0.7 | 0.9 | 1.0 | 1.0 | how far it goes for a trail |
| Leader focus (`LeaderFocus`) | 0 | 0.3 | 0.7 | 1 | 1 | share of the bias against the player with the largest domain (usually the human at low difficulty) |
| Learning (`Learning`) | 0 | 0.25 | 0.5 | 0.8 | 1 | how much it adapts to the human it observes (longer stalks, wider margins, more focus on a leading human) |
| **Skill tree** | | | | | | |
| Budget share (`SkillShareMin` to `SkillShareMax`) | 25 to 45 % | 40 to 60 % | 55 to 80 % | 70 to 95 % | 80 to 100 % | share of the budget base a bot may spend; each bot keeps its own place in the band |

Why some rows look "backwards": a careless bot is easy, not a deep one. At 0 % the loops are a little smaller (0.75) but
the leash is off, the margins are thin and the reactions slow, so the bot is caught far from home; at 100 % the loops have
their full size inside a tight leash (11 u, inside the 16 u view) with wide margins. Shyness and personal space make the
weak bots harmless at home: before them, the main killer of the reference player at 0 % was a guardian that walked over
its trail while "patrolling" (no attack was involved). The 4 u of personal space left at the top is not timidity: domain
taken under a bot's head leaves it outside next to the taker, and a cut 1 u behind the head is lethal.

### 16.3 Thresholds

| From | What switches on | Constant |
|---|---|---|
| 10 % | walks to the field bonuses (Boost, Shield, Bomb) and fears a rival's bomb | `BonusesFrom` |
| 15 % | line-up: Conqueror, Guardian, Opportunist (below: Guardian, Conqueror, Guardian) | `OpportunistFrom` |
| 20 % | uses the lasso (ring pickup, pocket curl) | `LassoFrom` |
| 25 % | chases a long trail it cannot cut yet (below: only cuts that are possible now) | `ChaseFrom` |
| 35 % | intercepts an intruder ahead of its head | `InterceptFrom` |
| 40 % | line-up: Conqueror, Guardian, Hunter | `HunterFrom` |
| 50 % | blocking strike (the lethal cut ahead of a victim running home); follows two enemies at a time instead of one | `BlockFrom`, `TwoFocusFrom` |
| 60 % | stalks: gets in position before a strike is possible | `StalkFrom` |
| 65 % | line-up: Conqueror, Opportunist, Hunter | `NoGuardianFrom` |
| 70 % | counter attacks an exposed enemy instead of running home | `CounterFrom` |
| 80 % | watches its way home: an enemy that can get onto it before the bot is home is a threat | `WatchWayHomeFrom` |
| 85 % | line-up: Hunter, Conqueror, Hunter | `TwoHuntersFrom` |

`BotFactory.NoHunterBelow` and `BotFactory.TwoHuntersFrom` still exist and now equal `HunterFrom` and `TwoHuntersFrom`.

### 16.4 The speed handicap and the spark

`SimConfig.PawnSpeedFactors` (double[], by player index, null by default): a factor of the tick speed product of that
player, like `SpeedMultiplier` and Conduction (`EventResolver`, step 1). Null is never read, so the simulation is bit
identical to the one before it existed; an array of ones gives the same state hash as null (tested); a shorter array
leaves the other players at 1; an entry that is not finite and above 0 makes the `Simulation` constructor throw; an
entry above 1 (the game gives none) counts in the HeadGrace check like any other speed bonus. The border ride and the
Boost bonus multiply the slowed step as they multiply any other.

DECISION: the spark ignores the handicap. A spark keeps `SparkSpeedOf(the victim's SpeedMultiplier and Boost)`, 10.8 u/s
in a classic round, whatever the pawn speed factor of its victim. On a pawn slowed to 0.80 the gap closes at 10.8 - 4.8
= 6.0 u/s instead of 4.8 u/s, and the pawn also needs 25 percent longer to get home: a cut on a slowed bot kills it
far more often. This is on purpose: at low difficulty the bots must be easy to eliminate, and the alternative (a spark
slowed with its victim) would have left the escape odds of a slowed bot exactly as they are at 100 %.

What reads what:

- `SimView.EffectiveSpeed(i)`, `HomeSpeedOf(i)` and the new `MoveSpeedMultiplier(i)` INCLUDE the factor: this is how fast
  the pawn really moves. The bot plans with them (its loops, its time home, the end of round budget, the steering guard
  of a bot without SelfCross), and reads the real speed of every enemy the same way.
- `SimView.TotalSpeedMultiplier(i)` does NOT include it (it is what the player earned: kill boosts and the Boost bonus;
  the HUD and the speed effects of the runtime read it, so a slowed bot shows no effect), and neither does the new
  `SimView.SparkSpeedFor(i)` (the speed of the spark a cut would spawn). A bot that weighs a strike on a slowed victim
  therefore uses the right closing speed, `SparkSpeedFor - EffectiveSpeed`.
- `SimView.SparkCatchEta(i)` uses the slowed pawn speed. `SimView.PawnSpeedFactorOf(i)` returns the factor.
- The legacy brain (`-bots legacy`) is slowed too (the handicap is the pawn's) but does not know it: it only has to
  stay sane.

### 16.5 What keeps 100 % beatable

No reaction under 0.22 s whatever the skill or the direction of the threat (`MinReactionFloor`, applied last in
`ReactionFor`; the personality table alone would allow 0.11 s). A mistake on about 7 percent of the threats. A strike aim
error of 0.04 rad and a steering dead band of 0.06 rad. The human's top speed, never more. At most 100 percent of the
budget base in skills, and never the shared Boost and Shield nodes, so never more skills than the human could own. The
gentle first round (`HumanAttackScale` 0.3) is unchanged and independent of the difficulty.

### 16.6 Measured

Probe (dotnet Release, compiled from the Core sources, outside the project): player 0 is a fixed REFERENCE that stands
for the human, a V2 brain that the difficulty never touches (an Opportunist drawn around its archetype, Skill pinned to
0.5, flagged as the human so that the human focus of the bots applies to it), against the three bots the game builds for
a real round at one difficulty (`BotFactory.Create`, `BotFactory.SpeedFactors`, `BotSkillDraw.Skills` with the
difficulty). 900 s rounds, border ride on, conquest goal 100 %. "Campaign" is the skill tree mode as the campaign plays
it: the difficulty d stands for 45 d conquered countries, so the reference has 3 credits per country and spends them all
on random purchases, and the bots draw their skills with the share of d. "Flat" is the mode without the skill tree (no
skill, crossing the own trail is safe). Countries: France, Germany, Italy, Sweden and Luxembourg at the default size. A
win is rank 1 at the end of the round (largest domain, sole survivor or conquest).

Campaign mode, the reference's win rate / survival rate / share of the conquerable land at the end:

| Difficulty | Default arena (120 rounds per point) | Countries (100 rounds per point) | Old model, default arena / countries (40 rounds, win rate) |
|---|---|---|---|
| 0 % | 85 % / 86 % / 57 % | 81 % / 81 % / 55 % | 75 % / 62 % |
| 25 % | 76 % / 78 % / 58 % | 74 % / 74 % / 51 % | 65 % / 60 % |
| 50 % | 48 % / 51 % / 39 % | 62 % / 63 % / 50 % | 62 % / 62 % |
| 75 % | 32 % / 39 % / 29 % | 40 % / 43 % / 41 % | 42 % / 42 % |
| 100 % | 20 % / 23 % / 17 % | 23 % / 27 % / 23 % | 12 % / 20 % |

Flat mode (60 rounds per point; the countries row of 50, 75 and 100 % with 150 rounds):

| Difficulty | Default arena | Countries |
|---|---|---|
| 0 % | 90 % / 95 % / 57 % | 87 % / 87 % / 59 % |
| 25 % | 78 % / 85 % / 41 % | 92 % / 92 % / 50 % |
| 50 % | 50 % / 82 % / 21 % | 49 % / 68 % / 25 % |
| 75 % | 38 % / 73 % / 12 % | 27 % / 57 % / 16 % |
| 100 % | 15 % / 63 % / 8 % | 23 % / 67 % / 14 % |

Other figures of the campaign runs on the default arena, from 0 to 100 %: cuts suffered by the reference per round 0.17,
0.62, 2.36, 2.62, 3.59 (none of them deliberate at 0 %: no bot starts an attack on the human there); attacks started on the
reference per round 0, 0.8, 6.1, 10.6, 15.6; bots killed by the reference per round 1.57, 1.78, 1.17, 0.72, 0.58; mean
domain of a bot at the end 5, 5, 11, 19, 27 %; bots alive at the end (of 3) 1.2, 0.8, 1.0, 1.0, 1.2.

Reading. The target shape holds in the four series: the reference wins four rounds in five or more at 0 %, about every
other round around 50 % (48 and 62 % in campaign mode, 50 and 49 % flat), and a clear minority that is not zero at
100 % (15 to 23 %). The win rate never goes up with the difficulty beyond the noise of the sample (one standard error is
4 to 6 points; the 87 then 92 % of the flat countries series at 0 and 25 % are the same value). The old model was flat
from 0 to 50 % (75, 65, 62 %, and 62, 60, 62 % on the countries) and then fell off a cliff; its rounds at 0 % were a
bloodbath that ended in 36 s on a country, with the reference dead in one round out of three.

Limits of this evidence. The reference is a bot, not a person: the scale is relative, and the absolute numbers will move
with real players (a beginner is weaker than the reference, so the low end is probably harder for him than 85 % says).
At 0 % the reference loses mostly by its own doing (in campaign mode it has no credit yet, so crossing its own trail is
lethal: 8 of its 17 deaths in 120 rounds). In flat mode the survival rate of the reference is not monotonic at the top
(57 % at 75 %, 67 % at 100 % on the countries) although its win rate still falls: the sharpest bots take fewer risks, so
they kill a little less and win on domain size instead. On the countries the 50 % point is easier than on the default arena.
Nobody played it: the feel of each step (speed handicap, shy bots) has to be judged in the game.

### 16.7 A defect found while measuring: the endless border ride

Not a difficulty lever, but found by the country probe and fixed in the same pass because it made rounds unusable. With
the border ride on, a V2 bot (whatever its difficulty: it happened to the reference) that returned home through a pocket
of a concave country boundary could shuttle there for ever: every heading at home pushed into the rim, each new input
reversed the ride, the head moved 18 u/s back and forth over 0.3 u and its trail grew without end (1300 u after 4
minutes in France, seed 2), which also made every tick of the simulation slower and slower. Now a returning bot that
rides the boundary and has not come 0.25 u closer to home for 1.5 s holds the tangent heading for 1 s (it follows the
boundary one way, `AiController.Steer`, `AiPlanner.UpdateReturnTarget`), then aims at home again, and so on until it gets
out. It never triggers while the way home gets shorter: the 16 reference state hashes are unchanged. No isolated test
(it needs a country polygon); the country probe ran it.

### 16.8 Tests

`AiDifficultyTests` (new, 10 tests): the monotonic contract over the whole range, the two ends of the scale and every
threshold, a personality that gets harder step by step and one that never met the difficulty stays neutral, the speed
factor (null and ones are the untouched simulation, the pawn is slowed and not its spark, bad values are rejected), the
budget share (grows with the difficulty, a higher difficulty owns a superset, never a shared node), and a small end to
end check (the reference owns a larger domain against 0 % than against 100 %). Updated in `AiAdvancedTests` because they pinned
the numbers of the old mapping: `Ai_DifficultyMovesSkillHumanFocusAndTheLineup`, `Ai_CutReactionFollowsDifficulty`,
`Ai_DifficultyControlsDangerAndExcursions`, `Ai_ThreatReturnWaitsForConfiguredReaction`. No test of the simulation and no
pinned hash was touched. Full Core suite: 687 passed (677 before, plus the 10 new ones), 10 minutes on an idle machine.

Not verified: the Unity compile of `GameSession.cs` (`CreateRound`, `TreeSkills`), anything in a running game (nobody
played a round at any difficulty), the legacy brain with the speed handicap, and the two new files have no `.meta` yet
(Unity writes them at the next import).

## 17. Spark skill and away speed (rule v2.8, docs/CONTRACT.md section 37)

In a round with per-player skills (tree mode) the spark is a skill (`PlayerSkills.SparkSpeedFactor`: 0 = a cut kills at
once, else the spark runs that many times the victim's current speed) and the away speed is a speed factor while the head
is outside its own domain (`PlayerSkills.AwaySpeedFactor`). In a round without per-player skills (page mode) every value
below is exactly the one of before: the brain is unchanged and deterministic there (the new terms are guarded by
`SimView.PerPlayerSkills` / `SimView.DiesOnCut`, and `SimView.SparkSpeedFor` returns the old
`SparkSpeedOf(TotalSpeedMultiplier)`).

### 17.1 What the bot knows

- Cutting a rival (`AiCombat.Closing`, used by `EvalVictim` and the block re-aim of `AttackStillValid`): the closing speed of
  the spark is the victim's own, `SimView.SparkSpeedFor(i) - vv`. A rival WITHOUT spark (`SimView.DiesOnCut`) gives
  +infinity: any cut made before it is home is lethal, so more samples and blocking strikes count as lethal; its lethal
  strike is also worth `InstantKillValue` (x1.2) more, a sure kill against a spark race the bot may lose. A rival with a
  SLOW spark (x1.5: it closes at half the pawn speed) is lethal only when the cut lands far from its home; otherwise the
  strike is a denial cut (and in the opening phase no strike at all).
- Its own exposure (`AiCombat.CutDanger`, read in `AiMood.UpdateEffective`): 1 without spark, 0.6 with x4, 0.3 with x3, 0
  with x2 or x1.5 (and always 0 in page mode). The danger lowers the ambition (-0.30 x danger: shorter loops, through
  `MaxTrailLength`), raises the caution (+0.25 x danger: exposure weighs more in every strike) and widens the safety margin
  against an approaching head (`marginExtra` +0.5 s x danger): the bot leaves for home earlier when a rival head closes in on
  its trail. With a fast spark (x4) a cut leaves it almost no time, so it plays almost as carefully as without one.
- Speeds: `SimView.EffectiveSpeed` counts the away speed of a trailing player (its current cell is not its own), so the
  bot's own speed and way-home time while trailing (`AiPerception.Sense`: `speed`, `timeHome`), the speed of every rival in
  the threat and strike estimates, and the victim speed in the spark race all include it. The planner's trailing speed
  (`AiPlanner`, loop timing) and the self-crossing guard's projection (`SelfCrossGuard.SafeTime` in `AiSenses.cs`) use
  `SimView.AwaySpeedOf` (PawnSpeed x MoveSpeedMultiplier x the away factor; the old expression when the factor is 1).

### 17.2 Tests

`AiSparkSkillV28Tests` (Core, deterministic scenarios read through reflection): a rival without spark is a lethal strike
where the same rival with a x1.5 spark escapes and a x4 spark is caught, and the sure kill has the higher desire; page mode
closing equals the old expression and the danger is 0; the danger per spark level; a bot without spark has a shorter
`MaxTrailLength`, a wider `SafetyMargin` and `marginExtra` 0.5 (x4: 0.3); a trailing bot times its way home at its away
speed and reads a trailing rival at its own away speed. Not measured: win rates and kill rates of bots with and without the
spark in real rounds (the bench of section 16 was not rerun).
