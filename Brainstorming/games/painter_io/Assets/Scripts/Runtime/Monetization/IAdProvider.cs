// Ads (docs/ADS.md): one ad network behind AdService. To plug a network: write one class implementing IAdProvider (it
// loads its ads after initialization and raises nothing off the main thread), register it under a name with
// AdProviderRegistry.Register from a [RuntimeInitializeOnLoadMethod], and set "provider" in Resources/Config/ads.json to
// that name. An adapter that needs an SDK lives in Assets/Scripts/Adapters behind a scripting define symbol, so the
// project compiles without the SDK.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace PainterIO.Runtime
{
    /// <summary>How a shown (or refused) ad ended.</summary>
    public enum AdOutcome
    {
        /// <summary>Watched to the end (or closed once it allowed it).</summary>
        Completed,
        /// <summary>Skipped or closed early.</summary>
        Skipped,
        /// <summary>No ad loaded yet, or the provider is not initialized: nothing showed.</summary>
        NotReady,
        /// <summary>The network failed to show it.</summary>
        Failed,
    }

    public struct AdShowResult
    {
        public AdOutcome Outcome;
        /// <summary>A rewarded ad earned its reward.</summary>
        public bool Rewarded;
        public string Error;

        /// <summary>The ad took the screen (completed or skipped).</summary>
        public bool Shown => Outcome == AdOutcome.Completed || Outcome == AdOutcome.Skipped;

        public static AdShowResult Of(AdOutcome outcome, string error = null)
        {
            return new AdShowResult { Outcome = outcome, Error = error };
        }

        public override string ToString() => Outcome + (Rewarded ? " (rewarded)" : string.Empty) + (Error != null ? ": " + Error : string.Empty);
    }

    public interface IAdProvider
    {
        /// <summary>The registry name ("none", "simulated", "admob").</summary>
        string Name { get; }

        bool Initialized { get; }

        /// <summary>Starts the SDK (its consent flow included) and begins loading ads. True when ready to load.</summary>
        Task<bool> aInitialize(AdConfig config);

        /// <summary>An ad of that format is loaded and can show at once.</summary>
        bool IsReady(AdFormat format);

        /// <summary>Shows an ad full screen and completes when it closed. Never throws.</summary>
        Task<AdShowResult> aShow(AdFormat format, string placement);

        /// <summary>The player must be offered a way to change their consent (GDPR): the options show a privacy button.</summary>
        bool SupportsPrivacyOptions { get; }

        /// <summary>Opens the privacy options form; true when it showed. Never throws.</summary>
        Task<bool> aShowPrivacyOptions();
    }

    /// <summary>The provider names AdService can create. "none" and "simulated" are built in.</summary>
    public static class AdProviderRegistry
    {
        private static readonly Dictionary<string, Func<IAdProvider>> Factories = new Dictionary<string, Func<IAdProvider>>
        {
            { AdConfig.ProviderNone, () => new NoAdProvider() },
            { AdConfig.ProviderSimulated, () => new SimulatedAdProvider() },
        };

        /// <summary>Registers (or replaces) the factory of that name (an adapter calls it at load).</summary>
        public static void Register(string name, Func<IAdProvider> factory)
        {
            string key = AdConfig.NormalizeName(name);
            if (string.IsNullOrEmpty(key) || factory == null) return;
            Factories[key] = factory;
        }

        public static bool Has(string name)
        {
            string key = AdConfig.NormalizeName(name);
            return key != null && Factories.ContainsKey(key);
        }

        /// <summary>A new provider of that name, or null when none is registered (its SDK or its define symbol is missing).</summary>
        public static IAdProvider Create(string name)
        {
            string key = AdConfig.NormalizeName(name);
            if (key == null || !Factories.TryGetValue(key, out Func<IAdProvider> factory)) return null;
            try
            {
                return factory();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ads] cannot create the provider '" + key + "': " + e.Message);
                return null;
            }
        }
    }

    /// <summary>No ads at all (the master switch off, batch mode, an unknown provider, a real network off Android).</summary>
    public sealed class NoAdProvider : IAdProvider
    {
        public string Name => AdConfig.ProviderNone;
        public bool Initialized => true;
        public bool SupportsPrivacyOptions => false;
        public Task<bool> aInitialize(AdConfig config) => Task.FromResult(true);
        public bool IsReady(AdFormat format) => false;
        public Task<AdShowResult> aShow(AdFormat format, string placement) => Task.FromResult(AdShowResult.Of(AdOutcome.NotReady));
        public Task<bool> aShowPrivacyOptions() => Task.FromResult(false);
    }
}
