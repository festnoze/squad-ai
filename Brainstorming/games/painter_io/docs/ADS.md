# Ads in Painter.io

Written 2026-12-01. The choice of network, the money side and the legal side are in the decision document
`games/docs/regies_publicitaires.md` (French); this file is how the game does it.

## State

- The whole ad layer is in the game and works end to end with a **simulated provider**: a full screen stand-in with a
  countdown, no SDK, no account, no real ad. It is the provider of the shipped config, so the flow can be played today
  in the Windows build and in the APK.
- A **Google AdMob adapter** is written (`Assets/Scripts/Adapters/AdMobAdProvider.cs`) but has **never been compiled**:
  the Google Mobile Ads plugin is not installed. It compiles only once the plugin is there (see "Going live").
- Not done: a "remove ads" purchase (the game has no shop), revenue measurement, iOS.

## What the player sees

| Where | Format | Rule |
|---|---|---|
| Leaving the results of a round (Replay, Next country, Back to the map) | Interstitial | Decided by the frequency rules below. Shown before the button's action, which then runs. |
| Results after a **victory** on a country, button "Pub : +1 crédit" | Rewarded | One bonus skill credit, once per conquered country. Only in skill tree mode, on a counted win. |
| Results after a **defeat**, button "Pub : adversaires plus faciles" | Rewarded | The next round is played 25 points of bot difficulty lower. Offered only when the difficulty is at least 5 %. |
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

### The two rewards

- **Bonus credit** (`rewardedCredit`, `rewardCredits` 1): `SkillProgress.GrantBonus(countryCode, credits)`, saved under the
  skills key + `.bonus`. It adds to the credits the player can spend, and is the player's alone: the budget of the
  opponents (`SkillProgress.BotCredits`) does not count it. 46 countries give at most 46 extra credits over the 138 of
  the campaign (the tree costs 129). Only countries still conquered count, so a campaign reset takes the bonus back.
- **Help** (`rewardedHelp`, `helpDifficultyPoints` 25, `helpMinDifficultyPercent` 5): `AdRewards.GrantHelp`, applied by
  `GameSession.RoundDifficulty` to the next real round and spent when that round ends. It is kept in memory only. The
  country screen shows the lowered difficulty.

Both are design proposals to test with players: change or switch them off in `ads.json`.

## Code

All in `Assets/Scripts/Runtime/Monetization` (assembly `PainterIO.Runtime`):

| File | Role |
|---|---|
| `AdConfig.cs` | The config: code defaults overlaid by `Resources/Config/ads.json` (`JsonUtility`, the field names are the keys), value clamping, the choice of the provider for this process. |
| `AdPolicy.cs` | The frequency rules. Pure, covered by `AdPolicyTests`. |
| `IAdProvider.cs` | The interface of a network, the registry of providers, the "no ads" provider. |
| `AdService.cs` | Boot (config, provider, consent through the provider), the decision at a round end, showing an ad with the sound cut, the privacy form, the remote config hook, the test hook. |
| `AdDirector.cs` | The game side: `OnRoundEnded` (called by `GameDirector.ShowResults`), `aLeaveResults` (the results buttons go through it), the rewarded offers (`OfferFor`, `aClaim`), and `AdRewards` (the one-round help). |
| `SimulatedAdProvider.cs` | The development stand-in and its overlay. |
| `AdTexts.cs` | The texts (`ads.*`), French and English, merged into `Strings`. |

Game hooks: `GameDirector.Awake` (boot), `GameDirector.StartRound` (the help is in use), `GameDirector.ShowResults`
(round end), `ResultsScreen` (offer button, both ways out), `SettingsPanel` (privacy button),
`GameSession.RoundDifficulty` (the help), `SkillProgress` (bonus credits).

Ads never run in batch mode (the test suites) nor under a probe or capture flag (`-probe`, `-devshot`,
`-powerdemocapture`, `-europeshot`, `-traitfxshots`, `-skilltreeprobe`, `-uidemo`).

## Trying it

- The shipped config uses the simulated provider on every platform (`simulatedOnDesktop` true): play four rounds, then
  leave the results of every second eligible round to see the interstitial; lose a round past the first countries to
  see the help offer; win a country in skill tree mode to see the credit offer.
- `-ads none` on the command line switches every ad off for that run; `-ads simulated` forces the stand-in.
- To see an interstitial sooner while testing, lower `firstEligibleRound`, `everyNRoundEnds`, `minSecondsBetweenAds` and
  `minSecondsAfterLaunch` in `ads.json`.
- Tests: `AdPolicyTests` (EditMode: rules, config overlay, provider choice, the help) and `AdFlowTests` (PlayMode: the
  two rewards and the interstitial around the results, with a provider that ends its ads at once), and `AdShotTests`
  (PlayMode: writes `TestResults/ads_results.png` and `TestResults/ads_overlay.png`, the two ad surfaces, without a build).

## Going live with AdMob

Nothing below has been done; the order matters.

1. AdMob account, the app registered, one interstitial unit and one rewarded unit, the GDPR message published
   (AdMob > Privacy and messaging), a privacy policy online, `app-ads.txt` on the site of the store listing.
2. Install the plugin: `openupm add com.google.ads.mobile` (or the `.unitypackage` of the GitHub releases). Android needs
   minimum API 24 and target API 35 or higher. Enter the AdMob **app id** in Assets > Google Mobile Ads > Settings: an
   Android build without it crashes at launch.
3. The adapter assembly `PainterIO.Adapters` sets its own symbol `PIO_ADS_ADMOB` when the package is installed through
   the Package Manager. After a `.unitypackage` install, add `PIO_ADS_ADMOB` by hand in Player Settings > Scripting
   Define Symbols. If the plugin's assembly names differ from the references of
   `Assets/Scripts/Adapters/PainterIO.Adapters.asmdef`, fix them there.
4. Compile and fix the adapter: it was written from the documentation, never built (its header lists the API it uses).
5. In `ads.json`: `"provider": "admob"` and the real unit ids (the shipped ones are Google's TEST ids). The audience
   is already set (see "Audience" below).
6. Test on a device with the TEST ids first; never tap real ads on your own app.
7. Play Console: declare "Contains ads", fill Data safety, the target audience (all ages, children included) and the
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
`AdProviderRegistry.Register("name", ...)` from a `[RuntimeInitializeOnLoadMethod]`, and set `"provider": "name"`. Nothing
else in the game knows which network is in use.
