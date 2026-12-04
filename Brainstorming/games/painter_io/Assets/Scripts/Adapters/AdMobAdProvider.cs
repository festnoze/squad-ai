// Ads (docs/ADS.md): the Google AdMob adapter (Google Mobile Ads Unity plugin, package com.google.ads.mobile, with the
// UMP consent SDK it ships). This whole assembly only compiles with the symbol PIO_ADS_ADMOB: the assembly definition
// sets it by itself when the package is installed through the Package Manager (OpenUPM), and it can be added by hand in
// Player Settings > Scripting Define Symbols after a .unitypackage install. It is the provider of the "test" and "real"
// modes of Resources/Config/ads.json: the test mode uses Google's TEST ad units (AdConfig.GoogleTestIds), the real mode
// the ids of the admob block of that file.
//
// COMPILED, NEVER RUN: written from the official documentation read on 2026-12-01, then compiled on 2026-12-04 against
// the assemblies of the plugin 11.7.0 (the version of Packages/manifest.json), outside Unity. It has not been compiled
// by Unity itself nor run on a device yet. The API it uses: InterstitialAd.Load / RewardedAd.Load with an
// (ad, LoadAdError) callback, CanShowAd, Show, OnAdFullScreenContentClosed / OnAdFullScreenContentFailed, Destroy,
// ConsentInformation.Update (ConsentRequestParameters.TagForUnderAgeOfConsent),
// ConsentForm.LoadAndShowConsentFormIfRequired, ConsentInformation.CanRequestAds,
// ConsentInformation.PrivacyOptionsRequirementStatus, ConsentForm.ShowPrivacyOptionsForm, and
// RequestConfiguration.AgeRestrictedTreatment / MaxAdContentRating (AgeRestrictedTreatment replaces the deprecated
// TagForChildDirectedTreatment and TagForUnderAgeOfConsent; an older plugin does not have it).
//
// Order of operations, as Google requires: the request configuration (age, content rating), then the consent (the form
// shows when it is needed, in the EEA), and only then the SDK and the first ad requests. Without consent to request ads
// the provider stays not ready and the game simply shows no ad.
#if PIO_ADS_ADMOB
using System;
using System.Threading.Tasks;
using GoogleMobileAds.Api;
using GoogleMobileAds.Ump.Api;
using PainterIO.Runtime;
using UnityEngine;
// The plugin has its own GoogleMobileAds.Api.AdFormat: the game's one is meant everywhere in this file.
using AdFormat = PainterIO.Runtime.AdFormat;

namespace PainterIO.Adapters
{
    public sealed class AdMobAdProvider : IAdProvider
    {
        /// <summary>Seconds before a failed load is tried again.</summary>
        private const int RetrySeconds = 30;

        private AdConfig config = AdConfig.Defaults();
        /// <summary>The ids of the config's mode: Google's test ids, or the real ones.</summary>
        private AdNetworkIds ids = new AdNetworkIds();
        private InterstitialAd interstitial;
        private RewardedAd rewarded;
        private bool loadingInterstitial, loadingRewarded;
        private TaskCompletionSource<AdShowResult> showing;
        private bool rewardEarned;

        public string Name => AdConfig.ProviderAdMob;
        public bool Initialized { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            AdProviderRegistry.Register(AdConfig.ProviderAdMob, () => new AdMobAdProvider());
        }

        public async Task<bool> aInitialize(AdConfig adConfig)
        {
            config = adConfig ?? AdConfig.Defaults();
            ids = config.AdMobIds();
            if (string.IsNullOrEmpty(ids.interstitialAdUnitId) && string.IsNullOrEmpty(ids.rewardedAdUnitId))
            {
                // The real mode before the real ids are in ads.json: nothing to load, so no consent form either.
                Debug.LogWarning("[Ads] AdMob: mode '" + config.mode + "' has no ad unit id (the admob block of ads.json): no ad this session");
                return false;
            }
            Debug.Log("[Ads] AdMob: mode '" + config.mode + "'" + (config.mode == AdConfig.ModeReal ? string.Empty : ", Google's TEST ad units"));
            try
            {
                MobileAds.SetRequestConfiguration(new RequestConfiguration
                {
                    AgeRestrictedTreatment = AgeOf(config.ageTreatment),
                    MaxAdContentRating = RatingOf(config.maxAdContentRating),
                });

                // Consent first (UMP): update the status, show the form when it is required. A player treated as a child
                // is tagged under the age of consent: UMP then asks nothing and the ads are not personalised.
                var updated = new TaskCompletionSource<FormError>();
                var consentRequest = new ConsentRequestParameters { TagForUnderAgeOfConsent = config.ageTreatment == "child" };
                ConsentInformation.Update(consentRequest, error => updated.TrySetResult(error));
                FormError updateError = await updated.Task;
                if (updateError != null) Debug.LogWarning("[Ads] consent update failed: " + updateError.Message);
                var formShown = new TaskCompletionSource<FormError>();
                ConsentForm.LoadAndShowConsentFormIfRequired(error => formShown.TrySetResult(error));
                FormError formError = await formShown.Task;
                if (formError != null) Debug.LogWarning("[Ads] consent form failed: " + formError.Message);
                if (!ConsentInformation.CanRequestAds())
                {
                    Debug.Log("[Ads] AdMob: no consent to request ads yet, no ad this session");
                    return false;
                }

                var started = new TaskCompletionSource<bool>();
                MobileAds.Initialize((InitializationStatus status) => started.TrySetResult(true));
                await started.Task;
                Initialized = true;
                LoadInterstitial();
                LoadRewarded();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ads] AdMob failed to initialize: " + e.Message);
                return false;
            }
        }

        public bool IsReady(AdFormat format)
        {
            if (!Initialized || showing != null) return false;
            return format == AdFormat.Rewarded ? rewarded != null && rewarded.CanShowAd() : interstitial != null && interstitial.CanShowAd();
        }

        public Task<AdShowResult> aShow(AdFormat format, string placement)
        {
            if (!IsReady(format)) return Task.FromResult(AdShowResult.Of(AdOutcome.NotReady));
            var done = new TaskCompletionSource<AdShowResult>();
            showing = done;
            rewardEarned = false;
            try
            {
                if (format == AdFormat.Rewarded) rewarded.Show((Reward reward) => rewardEarned = true);
                else interstitial.Show();
            }
            catch (Exception e)
            {
                Finish(AdShowResult.Of(AdOutcome.Failed, e.Message), format);
            }
            return done.Task;
        }

        public bool SupportsPrivacyOptions
        {
            get
            {
                try
                {
                    return ConsentInformation.PrivacyOptionsRequirementStatus == PrivacyOptionsRequirementStatus.Required;
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        public async Task<bool> aShowPrivacyOptions()
        {
            try
            {
                var closed = new TaskCompletionSource<FormError>();
                ConsentForm.ShowPrivacyOptionsForm(error => closed.TrySetResult(error));
                FormError error = await closed.Task;
                if (error != null) Debug.LogWarning("[Ads] privacy options form failed: " + error.Message);
                // A consent given now lets the SDK start for the first time.
                if (!Initialized && ConsentInformation.CanRequestAds()) await aInitialize(config);
                return error == null;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ads] privacy options failed: " + e.Message);
                return false;
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Loading. An ad shows once: the next one is loaded as soon as one closed or failed.

        private void LoadInterstitial()
        {
            if (loadingInterstitial || string.IsNullOrEmpty(ids.interstitialAdUnitId)) return;
            loadingInterstitial = true;
            if (interstitial != null)
            {
                interstitial.Destroy();
                interstitial = null;
            }
            InterstitialAd.Load(ids.interstitialAdUnitId, new AdRequest(), (InterstitialAd ad, LoadAdError error) =>
            {
                loadingInterstitial = false;
                if (error != null || ad == null)
                {
                    Debug.Log("[Ads] AdMob interstitial not loaded: " + (error != null ? error.GetMessage() : "no ad"));
                    aRetry(AdFormat.Interstitial);
                    return;
                }
                interstitial = ad;
                ad.OnAdFullScreenContentClosed += () => Finish(AdShowResult.Of(AdOutcome.Completed), AdFormat.Interstitial);
                ad.OnAdFullScreenContentFailed += (AdError failure) =>
                    Finish(AdShowResult.Of(AdOutcome.Failed, failure != null ? failure.GetMessage() : null), AdFormat.Interstitial);
            });
        }

        private void LoadRewarded()
        {
            if (loadingRewarded || string.IsNullOrEmpty(ids.rewardedAdUnitId)) return;
            loadingRewarded = true;
            if (rewarded != null)
            {
                rewarded.Destroy();
                rewarded = null;
            }
            RewardedAd.Load(ids.rewardedAdUnitId, new AdRequest(), (RewardedAd ad, LoadAdError error) =>
            {
                loadingRewarded = false;
                if (error != null || ad == null)
                {
                    Debug.Log("[Ads] AdMob rewarded not loaded: " + (error != null ? error.GetMessage() : "no ad"));
                    aRetry(AdFormat.Rewarded);
                    return;
                }
                rewarded = ad;
                ad.OnAdFullScreenContentClosed += () => Finish(new AdShowResult
                {
                    // A rewarded ad closed before its reward counts as skipped: the player gets nothing.
                    Outcome = rewardEarned ? AdOutcome.Completed : AdOutcome.Skipped,
                    Rewarded = rewardEarned,
                }, AdFormat.Rewarded);
                ad.OnAdFullScreenContentFailed += (AdError failure) =>
                    Finish(AdShowResult.Of(AdOutcome.Failed, failure != null ? failure.GetMessage() : null), AdFormat.Rewarded);
            });
        }

        private async void aRetry(AdFormat format)
        {
            try
            {
                await Task.Delay(RetrySeconds * 1000);
                if (format == AdFormat.Rewarded) LoadRewarded();
                else LoadInterstitial();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ads] AdMob reload failed: " + e.Message);
            }
        }

        /// <summary>
        /// The ad on screen ended: completes the pending aShow (the await resumes on the main thread, whatever thread the
        /// SDK raised its event on) and loads the next ad of that format.
        /// </summary>
        private void Finish(AdShowResult result, AdFormat format)
        {
            TaskCompletionSource<AdShowResult> done = showing;
            showing = null;
            done?.TrySetResult(result);
            // The SDK may raise this off the main thread: the reload is posted to Unity's update.
            GoogleMobileAds.Common.MobileAdsEventExecutor.ExecuteInUpdate(() =>
            {
                if (format == AdFormat.Rewarded) LoadRewarded();
                else LoadInterstitial();
            });
        }

        private static AgeRestrictedTreatment AgeOf(string treatment)
        {
            switch (treatment)
            {
                case "child": return AgeRestrictedTreatment.Child;
                case "teen": return AgeRestrictedTreatment.Teen;
                default: return AgeRestrictedTreatment.Unspecified;
            }
        }

        private static MaxAdContentRating RatingOf(string rating)
        {
            switch (rating)
            {
                case "G": return MaxAdContentRating.G;
                case "T": return MaxAdContentRating.T;
                case "MA": return MaxAdContentRating.MA;
                default: return MaxAdContentRating.PG;
            }
        }
    }
}
#endif
