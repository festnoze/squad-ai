# Ads in Painter.io

Written 2026-12-01. The choice of network, the money side and the legal side are in the decision document
`games/docs/regies_publicitaires.md` (French); this file is how the game does it.

## State

- The whole ad layer is in the game and works end to end with a **simulated provider**: a full screen stand-in with a
  countdown, no SDK, no account, no real ad.
- One key of `ads.json`, **`mode`**, switches between the stand-in, Google's test ads and the real ads (see "The mode"
  below). The shipped config says **`test`** since 2026-12-04: the APK asks AdMob for test ads, the Windows build and the
  editor show the stand-in.
- The **Google Mobile Ads plugin 11.7.0** is declared in `Packages/manifest.json` since 2026-12-04 (OpenUPM registry),
  with Google's TEST app id in `Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset`.
- The **Google AdMob adapter** (`Assets/Scripts/Adapters/AdMobAdProvider.cs`) compiles against that plugin: Unity
  resolved the package and compiled the adapter on 2026-12-04 (`Library/ScriptAssemblies/PainterIO.Adapters.dll` holds
  it). **Not checked yet**: the Android dependency resolution of a build, an APK build with the plugin, and an ad on a
  device. Nothing of the AdMob path has run so far.
- Not done: a "remove ads" purchase (the game has no shop), revenue measurement, iOS.

## The mode

`"mode"` in `Assets/Resources/Config/ads.json` is the one switch. Nothing else has to change to go from one stage to
the next, except the real ids for the last one.

| `mode` | Android (the APK) | Windows build, editor | Needs |
|---|---|---|---|
| `simulated` | The stand-in | The stand-in | Nothing |
| `test` | AdMob with Google's TEST ad units: the real SDK and its consent flow, test ads, no revenue | The stand-in | The plugin (installed). No AdMob account |
| `real` | AdMob with the ids of the `admob` block of `ads.json` | The stand-in | The AdMob account, the real ids in `ads.json`, the real app id in Assets > Google Mobile Ads > Settings |

- An unknown or missing `mode` is read as `simulated`: a typo never shows a real ad.
- Google's test ids are in the code (`AdConfig.GoogleTestIds`), not in `ads.json`: the `admob` block holds the real ids
  only, and only the real mode reads it. In real mode with an empty block, the adapter logs a warning and no ad shows.
- `"provider"` names the network of the test and real modes (`admob`, the only one today; `none` switches every ad
  off). `"provider": "simulated"`, the spelling of before 2026-12-04, still means the stand-in.
- The desktop has no ad SDK. With `simulatedOnDesktop` true (shipped) it shows the stand-in in every mode; with false it
  shows no ad.
- The app id is not switched by `mode`: the plugin writes it into the Android manifest at build time, from
  `Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset`. It holds Google's TEST app id, which is right for
  `simulated` and `test`. **A `real` build needs the real app id there.**
- Test ads follow the same frequency rules as real ones: the first interstitial comes after the 4th round. The rewarded
  buttons (CONTINUER at a death, the two offers on the results) show a test ad at once.

## What the player sees

| Where | Format | Rule |
|---|---|---|
| Leaving the results of a round (Replay, Next country, Back to the map) | Interstitial | Decided by the frequency rules below. Shown before the button's action, which then runs. |
| Results after a **victory** on a country, button "Pub : +1 crédit" | Rewarded | One bonus skill credit, once per conquered country. Only in skill tree mode, on a counted win. |
| Results after a **defeat**, button "Pub : adversaires plus faciles" | Rewarded | The next round is played 25 points of bot difficulty lower. Offered only when the difficulty is at least 5 %. Hidden while CONTINUER is offered, back afterwards. |
| Defeat screen of a real round, button **CONTINUER** (an icon "watch an ad", a 10 s countdown) | Rewarded | Rule v2.9: watched to the end, the round resumes with the player revived in its domain as it was before the death (3 s of shield). At every death, no limit. Placement `reward_continue`. |
| Options, button "Confidentialité des pubs" | Consent form | Shown beside "Tout réinitialiser" when the provider asks for a privacy entry point. |
| During a round, on the menu, at launch | Nothing | Steering uses the whole screen: no banner, no ad at launch. |

A rewarded ad the player just watched replaces the interstitial of that results screen, and starts the cooldown again.
The sound of the game is cut while an ad is on screen.

### Frequency rules of the interstitial (`AdPolicy`)

Values of the shipped `Assets/Resources/Config/ads.json`:

- never before the player's 4th round ever played (`firstEligibleRound`);
- nothing after a round shorter than 20 s (`minSecondsInRound`), and such a round does not count;
- at most one every 2 eligible round ends (`everyNRoundEnds`);
- at least 150 s between two ads (`minSecondsBetweenAds`);
- nothing in the first 90 s of a session (`minSecondsAfterLaunch`);
- no cap per session (`maxAdsPerSession` 0);
- after a win and after a defeat (`placement` both).

### The three rewards

- **Bonus credit** (`rewardedCredit`, `rewardCredits` 1): `SkillProgress.GrantBonus(countryCode, credits)`, saved under the
  skills key + `.bonus`. It adds to the credits the player can spend, and is the player's alone: the budget of the
  opponents (`SkillProgress.BotCredits`) does not count it. 46 countries give at most 46 extra credits over the 138 of
  the campaign (the tree costs 129). Only countries still conquered count, so a campaign reset takes the bonus back.
- **Help** (`rewardedHelp`, `helpDifficultyPoints` 25, `helpMinDifficultyPercent` 5): `AdRewards.GrantHelp`, applied by
  `GameSession.RoundDifficulty` to the next real round and spent when that round ends. It is kept in memory only. The
  country screen shows the lowered difficulty.

- **Continue** (`rewardedContinue` true, `continueSeconds` 10, rule v2.9, `docs/CONTRACT.md` section 38): at the player's
  death in a real round, when the simulation can undo it and a rewarded ad is ready (`AdDirector.ContinueAvailable`), the
  round freezes and the defeat screen shows CONTINUER with its countdown. `AdDirector.aClaimContinue` shows the ad at the
  placement `reward_continue`; watched to the end, `GameDirector.Continue` revives the player in the same round. Closed
  early, failed, or at the end of the countdown: no revive, the button is gone for this death, and the defeat is recorded
  as usual. Not shown when no rewarded ad is loaded, never in a bonus level, the attract match, probes or captures.
  Policy: the ad is a rewarded one, so it starts the interstitial cooldown again (`AdPolicyState.RecordRewarded`); an earned
  continue drops any interstitial due, and since the defeat it undid is never recorded, no round end is evaluated for it
  (the round counts once, at its real end). An abandoned continue leaves the defeat recorded with its usual round end.

All three are design proposals to test with players: change or switch them off in `ads.json`.

## Code

All in `Assets/Scripts/Runtime/Monetization` (assembly `PainterIO.Runtime`):

| File | Role |
|---|---|
| `AdConfig.cs` | The config: code defaults overlaid by `Resources/Config/ads.json` (`JsonUtility`, the field names are the keys), value clamping, the choice of the provider for this process. |
| `AdPolicy.cs` | The frequency rules. Pure, covered by `AdPolicyTests`. |
| `IAdProvider.cs` | The interface of a network, the registry of providers, the "no ads" provider. |
| `AdService.cs` | Boot (config, provider, consent through the provider), the decision at a round end, showing an ad with the sound cut, the privacy form, the remote config hook, the test hook. |
| `AdDirector.cs` | The game side: `OnRoundEnded` (called by `GameDirector.ShowResults`, or by `GameDirector.DeclineContinue` for a defeat CONTINUER was offered for), `aLeaveResults` (the results buttons go through it), the rewarded offers (`OfferFor`, `aClaim`), CONTINUER (`ContinueAvailable`, `aClaimContinue`), and `AdRewards` (the one-round help). |
| `SimulatedAdProvider.cs` | The development stand-in and its overlay. |
| `AdTexts.cs` | The texts (`ads.*`), French and English, merged into `Strings`. |

Game hooks: `GameDirector.Awake` (boot), `GameDirector.StartRound` (the help is in use), `GameDirector.ShowResults`
(round end), `ResultsScreen` (offer button, both ways out), `SettingsPanel` (privacy button),
`GameSession.RoundDifficulty` (the help), `SkillProgress` (bonus credits).

Ads never run in batch mode (the test suites) nor under a probe or capture flag (`-probe`, `-devshot`,
`-powerdemocapture`, `-europeshot`, `-traitfxshots`, `-skilltreeprobe`, `-uidemo`).

## Trying it

- On Windows and in the editor the shipped config shows the stand-in (`simulatedOnDesktop` true); in the APK it shows
  AdMob test ads (`mode` test). Either way: play four rounds, then leave the results of every second eligible round to
  see the interstitial; lose a round past the first countries to see the help offer; win a country in skill tree mode
  to see the credit offer.
- On the command line (desktop only): `-ads none` switches every ad off for that run; `-ads simulated`, `-ads test` and
  `-ads real` replace the mode of the file.
- To see an interstitial sooner while testing, lower `firstEligibleRound`, `everyNRoundEnds`, `minSecondsBetweenAds` and
  `minSecondsAfterLaunch` in `ads.json`.
- Tests: `AdPolicyTests` (EditMode: rules, config overlay, provider choice, the help) and `AdFlowTests` (PlayMode: the
  two rewards and the interstitial around the results, with a provider that ends its ads at once), and `AdShotTests`
  (PlayMode: writes `TestResults/ads_results.png` and `TestResults/ads_overlay.png`, the two ad surfaces, without a build).
  Continue: `ContinueRulesV29Tests` (EditMode) and `ContinueFlowTests` (PlayMode, also writes
  `TestResults/results_continue.png`).
- To see CONTINUER: lose a round (die); the button shows on the defeat screen for 10 s when a rewarded ad is ready.
  The AdMob adapter maps formats, not placements: the continue ad uses the same rewarded ad unit as the other rewards
  (`admob.rewardedAdUnitId`). A separate AdMob unit for it would need a new id in `AdNetworkIds` and a placement switch in
  the adapter; nothing of the sort is needed to go live.

## Going live with AdMob

Steps 2 to 5 are done (2026-12-04), step 6 is the next one; the order matters.

1. AdMob account, the app registered, one interstitial unit and one rewarded unit, the GDPR message published
   (AdMob > Privacy and messaging), a privacy policy online, `app-ads.txt` on the site of the store listing. None of
   this is needed for the TEST ids.
2. Done: the plugin is in `Packages/manifest.json` (`com.google.ads.mobile` 11.7.0, scoped registry
   package.openupm.com; its dependency `com.unity.external-dependency-manager` comes from the Unity registry). Android
   needs minimum API 24 and target API 35 or higher. The AdMob **app id** is in
   `Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset` (also Assets > Google Mobile Ads > Settings): the
   plugin stops an Android build when it is empty. It holds Google's TEST app id for now.
3. Done: the adapter assembly `PainterIO.Adapters` sets its own symbol `PIO_ADS_ADMOB` when the package is installed
   through the Package Manager. The plugin ships precompiled assemblies (`GoogleMobileAds.dll`, `.Core`, `.Common`,
   `.Ump`), not assembly definitions: the Google names in the references of
   `Assets/Scripts/Adapters/PainterIO.Adapters.asmdef` resolve to nothing and the assemblies come in as auto-referenced
   plugins, which Unity accepted.
4. Done: the adapter compiles, outside Unity and by Unity (one fix, an alias for the game's `AdFormat`, which the
   plugin also defines).
5. Done: `"mode": "test"` in `ads.json` (see "The mode"). The audience is already set (see "Audience" below).
6. Build the APK and test on a device in test mode. This is the first time the Android dependencies of the plugin are
   resolved (External Dependency Manager) and the first time the adapter runs: expect fixes. The device log says which
   provider and which mode are in use (`[Ads] provider admob (mode 'test', ...)`). Never tap real ads on your own app.
7. For the release: the real unit ids in the `admob` block of `ads.json`, the real app id in Assets > Google Mobile
   Ads > Settings, then `"mode": "real"`.
8. Play Console: declare "Contains ads", fill Data safety, the target audience (all ages, children included) and the
   content rating, and accept the Families policy.

## Audience: all ages (decided 2026-12-02)

The game targets every age and has no age screen, so it cannot tell a child from an adult: every player is treated as a
child. The shipped `ads.json` says `"ageTreatment": "child"` and `"maxAdContentRating": "G"`. What follows from it:

- Google Play's Families policy applies. Only ad SDKs of the Families self-certified list may serve ads: AdMob is on
  it; AppLovin MAX, ironSource, Mintegral and Pangle are not, so they are excluded for this game.
- No personalised ads and no consent form: the AdMob adapter tags the consent request as under the age of consent.
  Expect a lower revenue per ad than with an adult audience (not measured).
- The Families policy also has rules on the ad formats themselves (an ad must be closable, must not look like game
  content, no more than one ad at a time). The interstitial and the opt-in rewarded ads of this game are the usual
  accepted formats, but this was not checked line by line against the policy text: read it before the release.
- To earn more from adults later, the way is a neutral age screen at first launch and `ageTreatment` set per player;
  nothing of the sort exists today.

Consent is the provider's job: the AdMob adapter updates the consent state, shows Google's form when it is required
(EEA), and starts the SDK only when ads may be requested. The privacy button of the options reopens the form.

## Adding another network

Write one class implementing `IAdProvider` in `Assets/Scripts/Adapters`, behind its own define symbol, register it with
`AdProviderRegistry.Register("name", ...)` from a `[RuntimeInitializeOnLoadMethod]`, and set `"provider": "name"` (the
network of the test and real modes). Nothing else in the game knows which network is in use.
