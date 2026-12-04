# Country size: play area by rank (rule v2.12, 2026-12-04)

Designer decision of 2026-12-04. It replaces the country size option of contract 34 (x1 / x2 / x3 / x5): the player no
longer chooses a size. Each country gets its own play area, derived from its real size, with the real differences
strongly compressed.

## 1. Why

- Real areas differ by a factor of more than 100 000 (Monaco against France). A level that followed them would be
  unplayable at both ends.
- Until now the game ignored the real size completely: every country was stretched so that its longest side filled the
  same box. The play area then depended only on the shape of the outline: 968 u2 for Norway (long and thin) against
  4 725 u2 for Poland (compact) at x2, and Monaco (2 093 u2) was bigger than the United Kingdom (1 772 u2).
- Wanted: small countries feel small, large countries feel large, but the largest is only a few times the smallest.

## 2. The rule

1. **Order.** The countries of the catalog are sorted by real area, smallest first. The real area is read from the
   catalog itself (`parts` of `Resources/Europe/countries.json`: sum of the outer rings minus the holes, close to km2).
   A tie is broken by country code (ordinal). Rank `r` goes from 0 (smallest) to `N - 1` (largest), `N` = 46 today.
2. **Play area.** The play area grows by the same percentage from one rank to the next (a geometric progression):

   `PlayArea(r) = largestArea x 4096 u2 x sizeRatio ^ (r / (N - 1) - 1)`

   The largest country gets `largestArea x 4096 u2`, the smallest gets that divided by `sizeRatio`.
3. **Scale of the outline.** The level outline of a country (`level`, normalised so that its longest side spans about
   -1..1) has a normalised area `LevelArea` (shoelace formula). It is scaled by `s = sqrt(PlayArea / LevelArea)` u, so
   that the outline really encloses `PlayArea`, whatever its shape.
4. **Arena.** `ArenaHalfSize = s + 1.2 u` (the 1.2 u inset `EuropeCatalog.Country.Configure` already removes), snapped
   to a whole number of cells. `Configure` is unchanged: it scales the outline to `ArenaHalfSize - 1.2`.

Why the rank and not a formula on the area itself: the result is an even spread of sizes over the 46 countries, it
needs no third parameter, and it does not depend on how exact the tiny outlines are (the Vatican is a 5 point polygon).
A logarithmic law gives the micro-states two thirds of the range and leaves 38 countries within 25 % of each other.

## 3. The two parameters

File `Assets/Resources/Config/country_size.json` (read once per session, code defaults when missing or broken):

| Key | Meaning | Default | Accepted range |
| --- | --- | --- | --- |
| `largestArea` | Play area of the largest country, in classic arenas (1.0 = the 64 x 64 u square arena = 4096 u2) | 1.1 | 0.25 to 4 |
| `sizeRatio` | Play area of the largest country divided by the play area of the smallest | 3 | 1 to 10 |

- `largestArea` moves every country together (the whole game bigger or smaller).
- `sizeRatio` sets how different the countries are: 1 = every country has the same play area, 3 = the largest is three
  times the smallest.
- Launch flags override the file, for a quick try without a rebuild: `-countryLargestArea <f>` and
  `-countrySizeRatio <f>` (same ranges).
- The old flag `-countryScale` and the saved option `SaveData.CountryScale` are removed.

The defaults keep the game close to what x2 gave on average (about 2 800 u2 against 3 000 u2).

## 4. Two technical guards (not design parameters)

- **Smallest play area: 480 u2.** Below it the four start discs no longer fit (Norway at the old x1 was 473 u2 and
  worked). A target under 480 u2 is raised to 480 u2. Never reached with the defaults (smallest: 1 502 u2).
- **Largest arena: half size 71.5 u (1144 cells).** This is the old x5, the largest grid the game has been run with
  (memory of the domain textures, contract 34). A thin country whose outline would need more is stopped there and gets
  less area than its rank asks for. With the defaults this happens to two countries: Norway (2 465 u2 instead of
  3 798) and Sweden (3 634 u2 instead of 4 086).

## 5. Scope

- Only `GameSession.CreateRound` with a country applies the rule. The classic square arena, the attract match, the
  bonus levels, the probe, DevShot and every Core default keep their sizes.
- The cell (0.125 u), the pawn, the trail, the start disc and the camera width do not change.
- The Options row "Taille des pays" / "Country size", its help text, its icon, its saved value and its power row
  (`PowerIds.CountryScale`) are deleted.
- `ArenaScale` (Core) stays: it is pure size math still used by Core tests.

## 6. Code map

| Piece | Where |
| --- | --- |
| Pure math (rank to play area, play area to half size, guards, parameter ranges) | `Assets/Scripts/Core/World/CountrySizing.cs` |
| Config file, launch flags, ranks from the catalog, `Apply(config, country)` | `Assets/Scripts/Runtime/Game/CountrySize.cs` (replaces `CountryScale.cs`) |
| Values | `Assets/Resources/Config/country_size.json` |
| Call site | `GameSession.CreateRound` |
| Tests | `Assets/Tests/EditMode/Core/CountrySizingTests.cs`, `EuropeLevelsTests.EveryCountryWorksAtEveryCountrySizeParameter` |

Names in the code:

- `CountrySizing` (Core, pure): `ReferenceArea` (4096), `DefaultLargestArea` (1.1), `MinLargestArea` / `MaxLargestArea`
  (0.25 / 4), `DefaultSizeRatio` (3), `MinSizeRatio` / `MaxSizeRatio` (1 / 10), `MinPlayArea` (480), `MaxHalfSize`
  (`ArenaScale.HalfSizeFor(5.0)` = 71.5), `OutlineInset` (1.2); `ClampLargestArea`, `ClampSizeRatio` (NaN, infinity or
  not > 0 gives the default, else clamped to the range); `TargetPlayArea(rank, count, largestArea, sizeRatio)` (the
  progression, before the guards); `HalfSizeFor(targetArea, levelArea, cellSize)` (snap and both guards);
  `PlayAreaFor(halfSize, levelArea)` (the area obtained); `PolygonArea(points)`; `Ranks(realAreas, codes)`.
- `CountrySize` (Runtime): `LargestArea`, `SizeRatio` (test value, else launch flag, else file, else code default),
  `FileLargestArea`, `FileSizeRatio`, `Parse(json, ...)`, `ReloadFile()`, `SetForTests(largestArea, sizeRatio)`,
  `ResetForTests()`, `CountryCount`, `RankOf(country)`, `TargetPlayArea(country)`, `HalfSizeOf(country)`,
  `PlayAreaOf(country)`, `Apply(config, country)`.
- `EuropeCatalog.Country.LevelArea` (shoelace on `level`) and `MapArea` (outer rings of `parts` minus holes), cached.
- `LaunchArgs.CountryLargestArea`, `LaunchArgs.CountrySizeRatio` (nullable, through the Core clamps).
- A broken or out of range value in `country_size.json` logs a `[CountrySize]` warning and falls back to the default (or
  the range bound); a missing file logs a warning and uses the code defaults. No exception.

## 7. Result with the defaults (largestArea 1.1, sizeRatio 3)

"Before" is the play area at the old default x2. Areas in u2, half size in u.

| Rank | Country | Before (x2) | Now | Half size | Grid |
| --- | --- | --- | --- | --- | --- |
| 0 | Vatican | 3 447 | 1 499 | 30.25 | 484 |
| 1 | Monaco | 2 093 | 1 541 | 39.0 | 624 |
| 2 | San Marino | 3 969 | 1 581 | 29.0 | 464 |
| 3 | Liechtenstein | 1 784 | 1 616 | 43.125 | 690 |
| 4 | Malta | 3 952 | 1 660 | 29.75 | 476 |
| 5 | Andorra | 3 959 | 1 692 | 30.0 | 480 |
| 6 | Luxembourg | 3 117 | 1 741 | 34.125 | 546 |
| 7 | Cyprus | 2 142 | 1 782 | 41.375 | 662 |
| 8 | Kosovo | 3 494 | 1 821 | 33.0 | 528 |
| 9 | Montenegro | 3 152 | 1 870 | 35.125 | 562 |
| 10 | Slovenia | 2 688 | 1 914 | 38.375 | 614 |
| 11 | North Macedonia | 4 521 | 1 966 | 30.25 | 484 |
| 12 | Albania | 2 073 | 2 014 | 44.625 | 714 |
| 13 | Belgium | 3 388 | 2 069 | 35.625 | 570 |
| 14 | Moldova | 2 560 | 2 116 | 41.25 | 660 |
| 15 | Netherlands | 3 153 | 2 171 | 37.75 | 604 |
| 16 | Switzerland | 2 641 | 2 224 | 41.625 | 666 |
| 17 | Denmark | 2 046 | 2 272 | 47.625 | 762 |
| 18 | Estonia | 4 084 | 2 334 | 34.5 | 552 |
| 19 | Slovakia | 2 263 | 2 393 | 46.5 | 744 |
| 20 | Bosnia and Herzegovina | 3 945 | 2 445 | 35.875 | 574 |
| 21 | Croatia | 1 841 | 2 509 | 52.625 | 842 |
| 22 | Latvia | 2 585 | 2 570 | 45.125 | 722 |
| 23 | Lithuania | 3 639 | 2 627 | 38.625 | 618 |
| 24 | Ireland | 3 397 | 2 704 | 40.5 | 648 |
| 25 | Serbia | 3 548 | 2 771 | 40.125 | 642 |
| 26 | Czechia | 2 595 | 2 836 | 47.25 | 756 |
| 27 | Austria | 2 064 | 2 909 | 53.5 | 856 |
| 28 | Portugal | 2 131 | 2 976 | 53.25 | 852 |
| 29 | Hungary | 2 991 | 3 042 | 45.625 | 730 |
| 30 | Iceland | 3 395 | 3 130 | 43.5 | 696 |
| 31 | Bulgaria | 3 476 | 3 206 | 43.5 | 696 |
| 32 | Greece | 2 016 | 3 278 | 57.375 | 918 |
| 33 | Belarus | 4 422 | 3 365 | 39.625 | 634 |
| 34 | Romania | 3 308 | 3 441 | 46.125 | 738 |
| 35 | United Kingdom | 1 772 | 3 531 | 63.375 | 1014 |
| 36 | Italy | 1 975 | 3 624 | 60.875 | 974 |
| 37 | Poland | 4 725 | 3 713 | 40.25 | 644 |
| 38 | Norway | 968 | 2 465 (guard) | 71.5 | 1144 |
| 39 | Finland | 1 860 | 3 886 | 64.875 | 1038 |
| 40 | Germany | 3 783 | 3 979 | 46.375 | 742 |
| 41 | Sweden | 1 427 | 3 634 (guard) | 71.5 | 1144 |
| 42 | Spain | 3 774 | 4 192 | 47.625 | 762 |
| 43 | France | 4 432 | 4 282 | 44.5 | 712 |
| 44 | Ukraine | 2 847 | 4 407 | 56.0 | 896 |
| 45 | Türkiye | 2 223 | 4 499 | 63.875 | 1022 |

Computed outside the game from the catalog (a Python sheet); the implementation must reproduce these half sizes.
Recomputed on 2026-12-04 from the same catalog with the points read as 32-bit floats (as `EuropeCatalog` stores them):
same ranks, same half sizes, same areas. The closest snap is 0.016 cell away from a rounding midpoint (Ukraine), so
float noise cannot move a half size.

## 8. Not checked

Nobody has played with these sizes. The values of the two parameters are first values. The cost of the larger grids
(United Kingdom, Finland, Türkiye, Norway, Sweden: 1014 to 1144 cells, against 724 for every country before) has not
been measured on a phone. At implementation time nothing was run in Unity: the Core math (`CountrySizingTests`) ran in
the dotnet loop (`tools/CoreTests`); the Runtime assembly and `EuropeLevelsTests` were only compiled outside Unity against
the editor's assemblies; the assertions of `EveryCountryWorksAtEveryCountrySizeParameter` were replayed in a throwaway
.NET console on the Core with a copy of `Configure` (all 46 countries pass for the three parameter pairs; fewest start
disc cells 489, Greece at (0.25, 10); smallest conquerable share 0.813). `CountrySize` itself (Resources loading, the
json file, the launch flags, the rank cache) has not run.
