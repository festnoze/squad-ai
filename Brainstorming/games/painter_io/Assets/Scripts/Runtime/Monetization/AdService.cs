// Ads (docs/ADS.md): the provider-agnostic ad layer. GameDirector boots it: it reads Resources/Config/ads.json over the
// code defaults (AdConfig), picks the provider from the mode of the config (AdConfig.ResolveProvider: simulated, test or
// real; never in batch mode nor under a probe, a real network on Android only), creates it from AdProviderRegistry and
// initializes it (its consent flow included).
// AdDirector asks EvaluateRoundEnd at every round end (AdPolicy), then aShowAd shows the ad with the sound cut for its
// length. A remote config can later call ApplyRemoteConfig.
using System;
using System.Threading.Tasks;
using UnityEngine;

namespace PainterIO.Runtime
{
    public static class AdService
    {
        /// <summary>The config's Resources path (Assets/Resources/Config/ads.json).</summary>
        public const string ConfigResource = "Config/ads";

        /// <summary>Launch flags of the probes and capture tools: ads never run under them.</summary>
        private static readonly string[] ToolFlags =
            { "-probe", "-devshot", "-powerdemocapture", "-europeshot", "-traitfxshots", "-skilltreeprobe", "-uidemo" };

        private static bool testOverride;
        private static float volumeBefore = 1f;

        public static AdConfig Config { get; private set; } = AdConfig.Defaults();
        public static IAdProvider Provider { get; private set; } = new NoAdProvider();
        public static AdPolicyState Policy { get; private set; } = new AdPolicyState();

        /// <summary>An ad (or the privacy form) is on screen.</summary>
        public static bool Showing { get; private set; }

        /// <summary>The last round end's decision (tests, logs).</summary>
        public static AdDecision LastDecision { get; private set; } = AdDecision.Disabled;

        /// <summary>Raised when an ad starts (true) and ends (false).</summary>
        public static event Action<bool> ShowingChanged;

        /// <summary>A provider that can show ads is in use (a real one or the simulated one).</summary>
        public static bool Active => Provider != null && Provider.Name != AdConfig.ProviderNone;

        public static bool Simulated => Provider != null && Provider.Name == AdConfig.ProviderSimulated;

        /// <summary>The ad clock: real seconds since the app started (the policy's "now").</summary>
        public static float Now => Time.realtimeSinceStartup;

        /// <summary>Ads may run in this process at all: not in batch mode (the test suites) nor under a probe or a capture tool.</summary>
        public static bool RuntimeAllowed
        {
            get
            {
                if (Application.isBatchMode) return false;
                for (int k = 0; k < ToolFlags.Length; k++)
                {
                    if (LaunchArgs.Has(ToolFlags[k])) return false;
                }
                return true;
            }
        }

        /// <summary>GameDirector, at boot: config, provider, policy session. Does nothing when already booted. Never throws.</summary>
        public static void Boot()
        {
            if (testOverride || booted) return;
            booted = true;
            try
            {
                Config = LoadConfig();
                // "-ads simulated", "-ads test" or "-ads real" on the command line replaces the mode of the file, and
                // "-ads none" (or a provider name) its provider (testing).
                string forced = AdConfig.NormalizeName(LaunchArgs.Value("-ads"));
                if (AdConfig.IsMode(forced)) Config.mode = forced;
                else if (forced != null) Config.provider = forced;
                Policy = new AdPolicyState { SessionStart = Now };
                LastDecision = AdDecision.Disabled;
                UseProvider(Config.ResolveProvider(Application.platform == RuntimePlatform.Android, RuntimeAllowed));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ads] boot failed, no ads this session: " + e.Message);
                Provider = new NoAdProvider();
            }
        }

        private static bool booted;

        /// <summary>Resources/Config/ads.json over the code defaults; the defaults alone when it is missing or broken.</summary>
        public static AdConfig LoadConfig()
        {
            TextAsset asset = Resources.Load<TextAsset>(ConfigResource);
            if (asset == null)
            {
                Debug.LogWarning("[Ads] Resources/" + ConfigResource + ".json is missing: code defaults");
                return AdConfig.Defaults().Clamped();
            }
            AdConfig config = AdConfig.Parse(asset.text, AdConfig.Defaults(), out string problem);
            if (problem != null) Debug.LogWarning("[Ads] Resources/" + ConfigResource + ".json: " + problem + "; code defaults kept");
            return config;
        }

        /// <summary>
        /// The remote config hook: overlays 'json' (the same keys as ads.json, any subset) on the current config, and
        /// switches provider when the resolved one changed. Never throws.
        /// </summary>
        public static void ApplyRemoteConfig(string json)
        {
            try
            {
                AdConfig next = AdConfig.Parse(json, Config, out string problem);
                if (problem != null)
                {
                    Debug.LogWarning("[Ads] remote config ignored: " + problem);
                    return;
                }
                Config = next;
                string name = Config.ResolveProvider(Application.platform == RuntimePlatform.Android, RuntimeAllowed);
                if (Provider == null || Provider.Name != name) UseProvider(name);
                Debug.Log("[Ads] remote config applied");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ads] remote config failed: " + e.Message);
            }
        }

        /// <summary>
        /// Tests only: this provider and this config, a fresh policy session, whatever the platform and batch mode
        /// (null provider: back to no ads and to the normal boot).
        /// </summary>
        public static void UseForTests(IAdProvider provider, AdConfig config)
        {
            testOverride = provider != null;
            booted = provider != null;
            Config = (config ?? AdConfig.Defaults()).Clamped();
            Provider = provider ?? new NoAdProvider();
            Policy = new AdPolicyState { SessionStart = Now };
            LastDecision = AdDecision.Disabled;
            Showing = false;
        }

        private static void UseProvider(string name)
        {
            IAdProvider provider = AdProviderRegistry.Create(name);
            if (provider == null)
            {
                Debug.LogWarning("[Ads] no adapter registered for '" + name + "' (SDK not installed, or its scripting define symbol "
                                 + "missing): no ads this session");
                provider = new NoAdProvider();
            }
            Provider = provider;
            Debug.Log("[Ads] provider " + provider.Name + " (mode '" + Config.mode + "', network '" + Config.provider + "', enabled " + Config.enabled
                      + ", platform " + Application.platform + ")");
            if (provider.Name != AdConfig.ProviderNone) aInitializeProvider(provider);
        }

        private static async void aInitializeProvider(IAdProvider provider)
        {
            try
            {
                bool ok = await provider.aInitialize(Config);
                Debug.Log("[Ads] " + provider.Name + " initialized: " + ok);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ads] " + provider.Name + " failed to initialize: " + e.Message);
            }
        }

        /// <summary>
        /// A round end (AdDirector): the policy's decision, which counts the end toward "every N" when it passes the
        /// round rules. "Disabled" when no provider is active. Never throws.
        /// </summary>
        public static AdDecision EvaluateRoundEnd(AdRoundEnd end)
        {
            try
            {
                LastDecision = Active ? AdPolicy.Decide(Config, Policy, end, Now) : AdDecision.Disabled;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ads] policy failed: " + e.Message);
                LastDecision = AdDecision.Disabled;
            }
            return LastDecision;
        }

        /// <summary>An ad of that format can show at once.</summary>
        public static bool IsReady(AdFormat format)
        {
            IAdProvider provider = Provider;
            try
            {
                return !Showing && provider != null && provider.Initialized && provider.IsReady(format);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Shows an ad now, the sound cut for its length. A shown ad is recorded in the policy (an interstitial starts the
        /// cooldown and the every-N count again, a rewarded one the cooldown only). NotReady when another ad shows or none
        /// is loaded. Never throws.
        /// </summary>
        public static async Task<AdShowResult> aShowAd(AdFormat format, string placement)
        {
            IAdProvider provider = Provider;
            if (!IsReady(format)) return AdShowResult.Of(AdOutcome.NotReady);
            AdShowResult result;
            Showing = true;
            BeginSilence();
            RaiseShowing(true);
            try
            {
                result = await provider.aShow(format, placement);
            }
            catch (Exception e)
            {
                result = AdShowResult.Of(AdOutcome.Failed, e.Message);
            }
            finally
            {
                EndSilence();
                Showing = false;
                RaiseShowing(false);
            }
            if (result.Shown)
            {
                if (format == AdFormat.Interstitial) Policy.RecordInterstitial(Now);
                else Policy.RecordRewarded(Now);
            }
            Debug.Log("[Ads] " + format + " at " + placement + ": " + result);
            return result;
        }

        /// <summary>An opt-in rewarded ad (a "watch an ad to..." button). True when the reward was earned.</summary>
        public static async Task<bool> aShowRewardedAd(string placement)
        {
            AdShowResult result = await aShowAd(AdFormat.Rewarded, placement);
            return result.Rewarded;
        }

        /// <summary>The provider wants a privacy options entry point (GDPR users must be able to change their consent).</summary>
        public static bool PrivacyOptionsAvailable
        {
            get
            {
                try
                {
                    return Provider != null && Provider.SupportsPrivacyOptions;
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        /// <summary>Opens the provider's privacy options form. True when it showed. Never throws.</summary>
        public static async Task<bool> aShowPrivacyOptions()
        {
            IAdProvider provider = Provider;
            if (Showing || provider == null || !PrivacyOptionsAvailable) return false;
            Showing = true;
            try
            {
                return await provider.aShowPrivacyOptions();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ads] privacy options failed: " + e.Message);
                return false;
            }
            finally
            {
                Showing = false;
            }
        }

        private static void RaiseShowing(bool showing)
        {
            try
            {
                ShowingChanged?.Invoke(showing);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        /// <summary>Every sound of the game is silenced under an ad (the ad brings its own), and comes back after.</summary>
        private static void BeginSilence()
        {
            volumeBefore = AudioListener.volume;
            AudioListener.volume = 0f;
        }

        private static void EndSilence()
        {
            AudioListener.volume = volumeBefore;
        }
    }
}
