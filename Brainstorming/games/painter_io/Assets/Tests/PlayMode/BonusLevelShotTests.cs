// Bonus level, rule v2.7 (docs/BONUS_LEVEL_PLAN.md section 9): starts a real bonus level through
// GameDirector.StartBonusLevel(force: true) and renders its screens to TestResults, in French, at 1080 x 1920 (the field drawn
// by the main camera, the screen's canvas drawn by a UI camera over black and over white and composited on the field, so
// the shot does not depend on how URP sorts a camera canvas against the field's overlays):
//   bonus_intro.png        the intro card at the ready gate, with the festive frame (level 0 and its kind)
//   bonus_intro_level1.png, bonus_intro_level2.png   the intro cards of levels 1 and 2 (the other kinds of level)
//   bonus_hud.png          the HUD (countdown, ONE coin counter, pause) after a few coins were picked up
//   bonus_summary.png      the post-level screen: coins won, wallet, shop with affordable offers and one that cannot be bought
//   bonus_summary_en.png   the same in English
//   skilltree_wallet.png   the skill tree header with the credits, the coin wallet and CONVERTIR
//   skilltree_convert.png  the same with the shop popup open
// with real assertions: texts, the counter equal to the session's coins, the frame's flash settling back, prices equal to
// BonusLevelProgress.PriceOf, a buy moving the wallet and the credits (post-level screen and tree popup), disabled states
// and their reasons, the guard on CONTINUER, every bonus.* key in both languages.
// Runs on test storage keys only (set BEFORE any campaign change, restored in teardown): the player's save is never touched.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class BonusLevelShotTests
{
    private const string CampaignKey = "pio.europe.progress.bonus-shot";
    private const string SkillsKey = "pio.skills.owned.bonus-shot";
    private const string BonusKey = "pio.bonuslevel.bonus-shot";
    private const int Width = 1080, Height = 1920;

    [Test]
    public void EveryBonusKeyHasBothLanguages()
    {
        var keys = new HashSet<string>();
        foreach (string k in Strings.Keys(Strings.French)) if (k.StartsWith("bonus.", System.StringComparison.Ordinal)) keys.Add(k);
        foreach (string k in Strings.Keys(Strings.English)) if (k.StartsWith("bonus.", System.StringComparison.Ordinal)) keys.Add(k);
        Assert.That(keys.Count, Is.EqualTo(BonusLevelTexts.Texts(Strings.French).Count), "every bonus.* key comes from BonusLevelTexts");
        Assert.That(BonusLevelTexts.Texts(Strings.English).Count, Is.EqualTo(BonusLevelTexts.Texts(Strings.French).Count));
        foreach (string k in keys)
        {
            Assert.That(Strings.Has(k, Strings.French), Is.True, k + " in French");
            Assert.That(Strings.Has(k, Strings.English), Is.True, k + " in English");
            foreach (int language in new[] { Strings.French, Strings.English })
            {
                string text = Strings.Get(k, language);
                Assert.That(string.IsNullOrWhiteSpace(text), Is.False, k);
                Assert.That(text.IndexOf((char)0x2014), Is.LessThan(0), k + ": no em dash in a UI text");
                // Prices and sizes come from BonusLevelRules / BonusLevelProgress, never from a text.
                if (k.StartsWith("bonus.shop.", System.StringComparison.Ordinal) || k.StartsWith("bonus.intro.", System.StringComparison.Ordinal))
                    Assert.That(Regex.IsMatch(Regex.Replace(text, @"\{\d+\}", string.Empty), @"\d"), Is.False, k + " carries no number of its own: " + text);
            }
        }
        // Keys of v2.6 that no longer exist (the country screen button is gone, the level holds only coins).
        foreach (string k in new[] { "bonus.europe.button", "bonus.europe.button_many", "bonus.intro.tutorial", "bonus.intro.count",
                                     "bonus.hud.seconds", "bonus.summary.credits.one", "bonus.summary.paid.other", "bonus.summary.boost",
                                     "bonus.summary.subtitle", "bonus.hud.start_badge" })
            Assert.That(keys, Does.Not.Contain(k), "removed key " + k);
        foreach (string k in new[] { "bonus.europe.stock", "bonus.europe.stock_boost", "bonus.europe.stock_shield" })
            Assert.That(keys, Does.Contain(k), "the country screen key " + k);
        Assert.That(Strings.FormatIn(Strings.French, "bonus.europe.stock", 40, 20), Is.EqualTo("Bonus de départ : vitesse 40 s · bouclier 20 s"));
        // The currency is the "pièce" / "coin".
        Assert.That(Strings.Count("bonus.coins", 1, Strings.French), Is.EqualTo("1 pièce"));
        Assert.That(Strings.Count("bonus.coins", 0, Strings.French), Is.EqualTo("0 pièce"));
        Assert.That(Strings.Count("bonus.coins", 12, Strings.French), Is.EqualTo("12 pièces"));
        Assert.That(Strings.Count("bonus.coins", 1, Strings.English), Is.EqualTo("1 coin"));
        Assert.That(Strings.Count("bonus.coins", 12, Strings.English), Is.EqualTo("12 coins"));
        Assert.That(Strings.Count("bonus.summary.gain", 37, Strings.French), Is.EqualTo("+37 pièces"));
        Assert.That(Strings.Count("bonus.summary.gain", 1, Strings.English), Is.EqualTo("+1 coin"));
        Assert.That(Strings.Get("bonus.summary.next", Strings.French), Is.EqualTo("CONTINUER"));
        Assert.That(Strings.Get("bonus.summary.next", Strings.English), Is.EqualTo("CONTINUE"));
        Assert.That(Strings.Get("bonus.tree.convert", Strings.French), Is.EqualTo("CONVERTIR"));
        Assert.That(Strings.Get("bonus.tree.convert", Strings.English), Is.EqualTo("CONVERT"));
        Assert.That(BonusShopPanel.StockLine(60, 30, Strings.French), Is.EqualTo("Au départ : vitesse 60 s · immunité 30 s"));
        Assert.That(BonusShopPanel.StockLine(60, 0, Strings.French), Is.EqualTo("Au départ : vitesse 60 s"));
        Assert.That(BonusShopPanel.StockLine(0, 30, Strings.English), Is.EqualTo("At the start: immunity 30 s"));
        Assert.That(BonusShopPanel.StockLine(0, 0, Strings.French), Is.Null);
        // The three kinds of level, their names and tips.
        Assert.That(Strings.Get(BonusLevelHud.KindNameKey(BonusLevelKind.Race), Strings.French), Is.EqualTo("COURSE"));
        Assert.That(Strings.Get(BonusLevelHud.KindTipKey(BonusLevelKind.Race), Strings.French), Is.EqualTo("Suis les lignes de pièces sans en sortir."));
        Assert.That(Strings.Get(BonusLevelHud.KindNameKey(BonusLevelKind.Hunt), Strings.French), Is.EqualTo("CHASSE AU TRÉSOR"));
        Assert.That(Strings.Get(BonusLevelHud.KindTipKey(BonusLevelKind.Hunt), Strings.French), Is.EqualTo("Trouve les cachettes : les petites pistes y mènent."));
        Assert.That(Strings.Get(BonusLevelHud.KindNameKey(BonusLevelKind.Mixed), Strings.French), Is.EqualTo("COURSE AU TRÉSOR"));
        Assert.That(Strings.Get(BonusLevelHud.KindTipKey(BonusLevelKind.Mixed), Strings.French), Is.EqualTo("Suis les lignes : elles mènent aux cachettes."));
        Assert.That(Strings.Get(BonusLevelHud.KindNameKey(BonusLevelKind.Race), Strings.English), Is.EqualTo("RACE"));
        Assert.That(Strings.Get(BonusLevelHud.KindNameKey(BonusLevelKind.Hunt), Strings.English), Is.EqualTo("TREASURE HUNT"));
        Assert.That(Strings.Get(BonusLevelHud.KindTipKey(BonusLevelKind.Hunt), Strings.English), Is.EqualTo("Find the caches: the thin trails lead to them."));
        Assert.That(Strings.Get(BonusLevelHud.KindNameKey(BonusLevelKind.Mixed), Strings.English), Is.EqualTo("TREASURE RACE"));
        Assert.That(Strings.Get(BonusLevelHud.KindTipKey(BonusLevelKind.Mixed), Strings.English), Is.EqualTo("Follow the lines: they lead to the caches."));
    }

    [Test]
    public void SkillTreeHeader_FitsItsHeight()
    {
        // Rule v2.7: the counters block (credits over coins) ends within the header, so the tree area keeps its size, and
        // CONVERTIR sits between it and Refund on the narrowest canvas (1080 wide).
        Assert.That(SkillTreeScreen.CountersY + SkillTreeScreen.CountersSize.y * 0.5f, Is.LessThanOrEqualTo(SkillTreeScreen.HeaderHeight + 0.5f));
        Assert.That(SkillTreeScreen.HeaderHeight, Is.EqualTo(240f), "the tree area is not made smaller");
        float convertRight = 24f + SkillTreeScreen.CountersSize.x + 18f + SkillTreeScreen.ConvertSize.x;
        float refundLeft = 1080f - 24f - 330f;
        Assert.That(convertRight, Is.LessThan(refundLeft - 10f), "CONVERTIR never touches Refund");
        float zoom = 1f;
        SkillTreeLayoutResult layout = SkillTreeScreen.FitTree(1080f, 1920f - SkillTreeScreen.HeaderHeight - SkillTreeScreen.BottomMargin, ref zoom);
        Assert.That(layout.Positions.Count, Is.EqualTo(SkillTree.Nodes.Count));
        Assert.That(zoom, Is.GreaterThanOrEqualTo(SkillTreeScreen.OpeningMin - 1e-4f), "the tree opens zoomed on its core emblem, nearly at its full size (about 0.84 on the reference portrait screen)");
    }

    [UnityTest]
    public IEnumerator BonusLevelShots_IntroHudSummaryAndTree()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        // Storage isolation first, before any campaign change.
        PlayerPrefs.DeleteKey(BonusKey);
        BonusLevelProgress.StorageKey = BonusKey;
        EuropeProgress.StorageKey = CampaignKey;
        EuropeProgress.ResetProgress();
        PlayerPrefs.DeleteKey(SkillsKey);
        SkillProgress.StorageKey = SkillsKey;
        SaveData.MemoryOnly = true;
        SaveData.ResetTestSettings();
        BonusLevelProgress.Reset();
        Strings.Language = Strings.French;   // memory only (SaveData.MemoryOnly)

        var root = new GameObject("Bonus level shot test");
        var uiCameraObject = new GameObject("Bonus level shot UI camera");
        RenderTexture worldTarget = null, uiTarget = null;
        Texture2D scratch = null;
        Camera worldCamera = null;
        try
        {
            BonusLevelSession.ForcedMode = BonusLevelMode.Field;   // the open field of rule v2.7 (v2.11 added other games)
            GameDirector director = root.AddComponent<GameDirector>();
            director.SuppressAutoPause = true;
            UiRoot ui = UiRoot.Instance;
            yield return null;
            BonusLevelHud hud = BonusLevelHud.Current;
            BonusSummaryScreen summary = BonusSummaryScreen.Current;
            Assert.That(hud, Is.Not.Null, "UiRoot builds the bonus level HUD");
            Assert.That(summary, Is.Not.Null, "UiRoot builds the post-level screen");
            Assert.That(hud.Visible, Is.False, "no bonus HUD in the menu");

            // 1. A normal country round shows the usual HUD: no bonus HUD, so no festive frame.
            EuropeCatalog.Country france = System.Array.Find(EuropeCatalog.Load().countries, c => c.code == "FR");
            Assert.That(france, Is.Not.Null);
            director.StartCountry(france);
            for (int k = 0; k < 3; k++) yield return null;
            Assert.That(director.State, Is.EqualTo(GameState.Playing));
            Assert.That(director.Session.IsBonusLevel, Is.False);
            Assert.That(hud.Visible, Is.False, "a country round never shows the bonus HUD");
            Assert.That(hud.Canvas.enabled, Is.False, "nor draws its frame");
            Assert.That(ui.Hud.Visible, Is.True);
            director.ToMenu();
            yield return null;

            // 2. A forced bonus level (no victory needed).
            Assert.That(director.StartBonusLevel(true), Is.True, "a forced level starts from the menu");
            GameSession session = director.Session;
            Assert.That(session.IsBonusLevel, Is.True);
            Assert.That(director.InBonusLevel, Is.True);
            Assert.That(session.AwaitingStart, Is.True, "the level waits at its ready gate");
            Simulation sim = session.Sim;
            int h = session.HumanIndex;
            Assert.That(h, Is.GreaterThanOrEqualTo(0));
            Assert.That(sim.View.Collectibles.Count, Is.GreaterThan(20), "a lot of coins");
            foreach (Collectible c in sim.View.Collectibles)
                Assert.That(c.Kind, Is.EqualTo(CollectibleKind.Credit), "the v2.7 level holds only coins");

            worldCamera = CameraRig.Current.Camera;
            worldTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            scratch = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            worldCamera.targetTexture = worldTarget;
            Camera uiCamera = MakeUiCamera(uiCameraObject, uiTarget);
            Attach(hud.Canvas, uiCamera);
            yield return null;
            hud.SetVisible(true, true);   // already shown by UiRoot; snaps the fade so the shot is not taken mid-fade
            yield return null;
            yield return null;

            // 3. The intro card at the ready gate (taken quickly: the gate opens on its own after a few seconds).
            Assert.That(session.AwaitingStart, Is.True, "the intro shot must be taken at the ready gate");
            Assert.That(hud.Visible, Is.True, "the bonus HUD replaces the Hud in a bonus level");
            Assert.That(ui.Hud.Visible, Is.False, "the usual HUD is hidden in a bonus level");
            Assert.That(hud.IntroShown, Is.True, "the intro card shows at the ready gate");
            Assert.That(hud.IntroTitleText, Is.EqualTo("NIVEAU BONUS"));
            BonusLevelKind kind0 = BonusLevelRules.KindOf(session.BonusLevelIndex);
            Assert.That(hud.IntroKindText, Is.EqualTo(Strings.Get(BonusLevelHud.KindNameKey(kind0))), "the card names the kind of the level");
            Assert.That(hud.IntroTipText, Is.EqualTo(Strings.Get(BonusLevelHud.KindTipKey(kind0))));
            Assert.That(hud.IntroSentenceText, Is.EqualTo("Ramasse un maximum de pièces en 30 s !"));
            Assert.That(hud.IntroUseText, Is.EqualTo("Échange-les ensuite contre des crédits ou des bonus."));
            Assert.That(hud.SwipeText, Is.EqualTo("Glisse pour commencer"));
            Assert.That(hud.TimerText, Is.EqualTo("0:30"));
            Assert.That(hud.CoinText, Is.EqualTo("0"));
            Assert.That(hud.CoinsOnField, Is.EqualTo(sim.View.Collectibles.Count));
            foreach (Transform t in hud.Canvas.GetComponentsInChildren<Transform>(true))
                Assert.That(t.name, Is.Not.EqualTo("Boost").And.Not.EqualTo("Shield").And.Not.EqualTo("Kinds"), "no Boost / Shield counter, no x3 / x6 row");
            Assert.That(hud.Frame.Shown, Is.True);
            Assert.That(hud.Frame.Root.gameObject.activeInHierarchy, Is.True, "the glow and the sparkles are live");
            Assert.That(hud.Frame.BulbRoot.gameObject.activeInHierarchy, Is.True, "the bulbs are live");
            Assert.That(hud.Frame.BulbCount, Is.GreaterThan(40), "a row of bulbs along the four safe edges");
            Color32[] intro = Compose(worldCamera, worldTarget, uiCamera, uiTarget, scratch);
            hud.Frame.Shown = false;
            Color32[] introBare = Compose(worldCamera, worldTarget, uiCamera, uiTarget, scratch);
            hud.Frame.Shown = true;
            float edgeChange = EdgeDifference(intro, introBare, Width, Height);
            Assert.That(edgeChange, Is.GreaterThan(8f), "the frame changes the screen edges (mean difference " + edgeChange + ")");
            Assert.That(CentreDifference(intro, introBare, Width, Height), Is.LessThan(1f), "the frame leaves the centre of the screen clear");
            Save(intro, Width, Height, "bonus_intro.png");

            // 4. Steering toward the nearest coin opens the gate and picks a few up.
            int total = sim.View.Collectibles.Count;
            float until = Time.realtimeSinceStartup + 20f;
            while (total - sim.CollectiblesLeft < 4 && !sim.Ended && Time.realtimeSinceStartup < until)
            {
                Collectible target = Nearest(sim, h);
                if (target != null) session.HumanController.Desired = (target.Pos - sim.Players[h].Pos).Angle();
                yield return null;
            }
            Assert.That(sim.CollectiblesLeft, Is.LessThan(total), "driving the pawn toward a coin picks it up");
            Assert.That(session.AwaitingStart, Is.False, "the first steering input opened the gate");
            session.Runner.Paused = true;   // freeze the level so the HUD and the session agree for the checks
            yield return new WaitForSecondsRealtime(0.6f);   // the intro fades out, the pops and the flashes settle
            Assert.That(hud.IntroShown, Is.False, "the intro card is gone once the level runs");
            int taken = CoinsTaken(sim);
            Assert.That(taken, Is.EqualTo(total - sim.CollectiblesLeft));
            Assert.That(hud.CoinsTaken, Is.EqualTo(taken));
            Assert.That(hud.CoinText, Is.EqualTo(taken.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            Assert.That(hud.Frame.FlashLevel, Is.LessThan(0.01f), "the pickup flash settles back: no permanent burst");
            Assert.That(hud.CounterRect.localScale.x, Is.EqualTo(1f).Within(0.01f), "the counter pop settles back");
            StringAssert.IsMatch(@"^0:[0-2]\d$|^0:30$", hud.TimerText, "the countdown reads m:ss");
            Save(Compose(worldCamera, worldTarget, uiCamera, uiTarget, scratch), Width, Height, "bonus_hud.png");

            // The flash of a pickup is short and capped, even for a fast run of coins.
            hud.Frame.Flash(10);
            Assert.That(hud.Frame.FlashLevel, Is.EqualTo(1f).Within(1e-4f), "the flash level is capped");
            yield return new WaitForSecondsRealtime(BonusFrame.FlashSeconds + 0.15f);
            Assert.That(hud.Frame.FlashLevel, Is.LessThan(0.01f), "a flash lasts about a quarter of a second");

            // 5. The level ends: the post-level screen replaces the results.
            director.ShowResults();
            yield return null;
            yield return null;
            Assert.That(director.State, Is.EqualTo(GameState.Results));
            Assert.That(summary.Visible, Is.True, "the post-level screen shows at the end of a bonus level");
            Assert.That(ui.Results.Visible, Is.False, "never together with the results");
            Assert.That(hud.Visible, Is.False);
            Attach(summary.Canvas, uiCamera);

            // A known wallet: enough for a credit and an immunity pack, and a speed stock too full for another pack.
            int priceCredit = BonusLevelProgress.PriceOf(BonusOffer.Credit);
            int priceSpeed = BonusLevelProgress.PriceOf(BonusOffer.SpeedPack);
            int priceShield = BonusLevelProgress.PriceOf(BonusOffer.ShieldPack);
            int wallet = priceCredit + priceShield + 5;
            int boostStock = BonusLevelRules.BoostStockCap - BonusLevelRules.SpeedPackSeconds / 2;
            BonusLevelProgress.SetCoins(wallet);
            BonusLevelProgress.SetStock(boostStock, 0);
            int nextCalls = 0;
            var haul = new BonusHaul { LevelIndex = 0, Coins = 37, CoinsOnField = 180 };
            summary.ShowHaul(haul, () => nextCalls++);
            Assert.That(summary.BoughtCreditSinceShown, Is.False);
            Assert.That(summary.PrimaryAction(), Is.True, "Enter is taken by the post-level screen");
            Assert.That(summary.PressNext(), Is.False, "nothing during the input guard");
            yield return null;
            Assert.That(nextCalls, Is.EqualTo(0), "Enter does nothing during the 0.5 s input guard");
            Assert.That(summary.NextButton.IsInteractable(), Is.False, "CONTINUER is guarded");
            yield return new WaitForSecondsRealtime(BonusSummaryScreen.InputGuardSeconds + 0.2f);

            BonusShopPanel shop = summary.Shop;
            Assert.That(summary.TitleText, Is.EqualTo("Niveau bonus terminé !"));
            Assert.That(summary.GainText, Is.EqualTo("+37 pièces"));
            Assert.That(summary.KeptText, Is.EqualTo("Les pièces non dépensées sont conservées."));
            Assert.That(summary.NextText, Is.EqualTo("CONTINUER"));
            Assert.That(summary.Frame.Shown, Is.True, "the calm frame behind the post-level screen");
            Assert.That(summary.BackdropAlpha, Is.GreaterThanOrEqualTo(0.95f), "the field never competes with the texts");
            Assert.That(CountButtons(summary.Canvas), Is.EqualTo(1 + BonusShopPanel.Offers.Length), "ONE closing button and the three buy buttons");
            Assert.That(shop.WalletText, Is.EqualTo("Tu as " + wallet + " pièces"));
            foreach (BonusOffer offer in BonusShopPanel.Offers)
                Assert.That(shop.PriceText(offer), Is.EqualTo(Strings.Count("bonus.coins", BonusLevelProgress.PriceOf(offer))), "the price of " + offer + " is PriceOf");
            Assert.That(shop.PriceText(BonusOffer.Credit), Does.StartWith(priceCredit + " pi"));
            Assert.That(shop.TitleText(BonusOffer.Credit), Is.EqualTo("1 crédit"));
            Assert.That(shop.TitleText(BonusOffer.SpeedPack), Is.EqualTo("Vitesse : " + BonusLevelRules.SpeedPackSeconds + " s"));
            Assert.That(shop.TitleText(BonusOffer.ShieldPack), Is.EqualTo("Immunité : " + BonusLevelRules.ShieldPackSeconds + " s"));
            Assert.That(shop.DetailText(BonusOffer.SpeedPack), Is.EqualTo("au début de la prochaine manche"));
            Assert.That(shop.DetailText(BonusOffer.ShieldPack), Is.EqualTo("au début de la prochaine manche"));
            Assert.That(shop.Buyable(BonusOffer.Credit), Is.True);
            Assert.That(shop.ReasonText(BonusOffer.Credit), Is.Null);
            Assert.That(shop.Buyable(BonusOffer.ShieldPack), Is.True);
            Assert.That(shop.Buyable(BonusOffer.SpeedPack), Is.False, "a pack that would pass its cap cannot be bought");
            Assert.That(shop.BuyButton(BonusOffer.SpeedPack).interactable, Is.False);
            Assert.That(shop.ReasonText(BonusOffer.SpeedPack), Is.EqualTo("Stock plein (" + BonusLevelRules.BoostStockCap + " s max)"));
            Assert.That(shop.StockText, Is.EqualTo("Au départ : vitesse " + boostStock + " s"));
            Save(Compose(worldCamera, worldTarget, uiCamera, uiTarget, scratch), Width, Height, "bonus_summary.png");

            // A disabled offer cannot be bought.
            Assert.That(shop.PressBuy(BonusOffer.SpeedPack), Is.False);
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(wallet));
            Assert.That(BonusLevelProgress.BoostStock, Is.EqualTo(boostStock));

            // An immunity pack: the wallet pays, the stock grows, no credit bought yet.
            Assert.That(shop.PressBuy(BonusOffer.ShieldPack), Is.True);
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(wallet - priceShield));
            Assert.That(BonusLevelProgress.ShieldStock, Is.EqualTo(BonusLevelRules.ShieldPackSeconds));
            Assert.That(summary.BoughtCreditSinceShown, Is.False);
            Assert.That(shop.StockText, Is.EqualTo(BonusShopPanel.StockLine(boostStock, BonusLevelRules.ShieldPackSeconds, Strings.French)));

            // A credit: the wallet pays, the skill credits grow by one at once, the wallet pops.
            int creditsBefore = SkillProgress.Credits;
            Assert.That(shop.PressBuy(BonusOffer.Credit), Is.True);
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(5));
            Assert.That(BonusLevelProgress.BoughtCredits, Is.EqualTo(1));
            Assert.That(SkillProgress.Credits, Is.EqualTo(creditsBefore + 1), "a bought credit is spendable at once");
            Assert.That(summary.BoughtCreditSinceShown, Is.True);
            Assert.That(shop.WalletText, Is.EqualTo("Tu as 5 pièces"));
            Assert.That(shop.WalletPopping, Is.True, "the wallet number pops after a buy");
            Assert.That(shop.Buyable(BonusOffer.Credit), Is.False);
            Assert.That(shop.BuyButton(BonusOffer.Credit).interactable, Is.False);
            Assert.That(shop.ReasonText(BonusOffer.Credit), Is.EqualTo("Il te manque " + (priceCredit - 5) + " pièces"));
            Assert.That(shop.ReasonText(BonusOffer.ShieldPack), Is.EqualTo(Strings.Count("bonus.shop.missing", priceShield - 5)));

            // A new ShowHaul clears the flag; CONTINUER after the guard, once.
            summary.ShowHaul(haul, () => nextCalls++);
            Assert.That(summary.BoughtCreditSinceShown, Is.False, "ShowHaul clears the bought-credit flag");
            yield return new WaitForSecondsRealtime(BonusSummaryScreen.InputGuardSeconds + 0.2f);
            Assert.That(ui.HandleConfirm(), Is.True, "Enter reaches the post-level screen");
            Assert.That(nextCalls, Is.EqualTo(1), "Enter presses CONTINUER after the guard");
            summary.PrimaryAction();
            Assert.That(summary.PressNext(), Is.False);
            Assert.That(nextCalls, Is.EqualTo(1), "CONTINUER acts once per screen");

            // An empty haul.
            summary.ShowHaul(new BonusHaul { LevelIndex = 0, CoinsOnField = 180 }, null);
            Assert.That(summary.GainText, Is.EqualTo("Aucune pièce cette fois"));

            // English (a wallet that pays everything, no stock).
            BonusLevelProgress.SetCoins(3 * (priceCredit + priceSpeed + priceShield));
            BonusLevelProgress.SetStock(0, 0);
            Strings.Language = Strings.English;
            summary.ShowHaul(haul, null);   // fills its texts in the current language
            yield return new WaitForSecondsRealtime(0.45f);
            Assert.That(summary.TitleText, Is.EqualTo("Bonus level complete!"));
            Assert.That(summary.GainText, Is.EqualTo("+37 coins"));
            Assert.That(summary.KeptText, Is.EqualTo("Unspent coins are kept."));
            Assert.That(summary.NextText, Is.EqualTo("CONTINUE"));
            Assert.That(shop.WalletText, Is.EqualTo("You have " + BonusLevelProgress.Coins + " coins"));
            Assert.That(shop.TitleText(BonusOffer.Credit), Is.EqualTo("1 credit"));
            Assert.That(shop.TitleText(BonusOffer.SpeedPack), Is.EqualTo("Speed: " + BonusLevelRules.SpeedPackSeconds + " s"));
            Assert.That(shop.TitleText(BonusOffer.ShieldPack), Is.EqualTo("Immunity: " + BonusLevelRules.ShieldPackSeconds + " s"));
            Assert.That(shop.StockText, Is.Null, "no stock waits");
            foreach (BonusOffer offer in BonusShopPanel.Offers) Assert.That(shop.Buyable(offer), Is.True, offer + " is affordable");
            Save(Compose(worldCamera, worldTarget, uiCamera, uiTarget, scratch), Width, Height, "bonus_summary_en.png");
            Strings.Language = Strings.French;

            // The intro cards of levels 1 and 2 (the other kinds): a forced level plays the index of the last level earned
            // by the campaign, so two more first wins give the next index.
            string[] wins = { "FR", "BE", "LU", "DE", "CH", "NL" };
            for (int level = 1; level <= 2; level++)
            {
                director.ToMenu();
                yield return null;
                for (int w = 0; w < 2 * (level + 1); w++) EuropeProgress.RecordWin(wins[w]);
                Assert.That(director.StartBonusLevel(true), Is.True);
                GameSession next = director.Session;
                Assert.That(next.BonusLevelIndex, Is.EqualTo(level), "level index after " + 2 * (level + 1) + " wins");
                worldCamera = CameraRig.Current.Camera;
                worldCamera.targetTexture = worldTarget;
                yield return null;
                hud.SetVisible(true, true);
                yield return null;
                yield return null;
                Assert.That(next.AwaitingStart, Is.True);
                Assert.That(hud.IntroShown, Is.True);
                BonusLevelKind kind = BonusLevelRules.KindOf(level);
                Assert.That(hud.IntroKindText, Is.EqualTo(Strings.Get(BonusLevelHud.KindNameKey(kind))), "the card of level " + level);
                Assert.That(hud.IntroTipText, Is.EqualTo(Strings.Get(BonusLevelHud.KindTipKey(kind))));
                Assert.That(hud.CoinText, Is.EqualTo("0"), "the counter starts again at 0");
                Save(Compose(worldCamera, worldTarget, uiCamera, uiTarget, scratch), Width, Height, "bonus_intro_level" + level + ".png");
            }

            // 6. The skill tree: the wallet under the credits, CONVERTIR and its shop popup.
            director.ToMenu();
            yield return null;
            BonusLevelProgress.SetCoins(45);
            BonusLevelProgress.SetStock(0, 0);
            Assert.That(ui.OpenSkillTree(), Is.True);
            yield return null;
            SkillTreeScreen tree = ui.Tree;
            Assert.That(tree, Is.Not.Null);
            Attach(tree.Canvas, uiCamera);
            for (int k = 0; k < 6; k++) yield return null;   // the scaler and the layout settle
            float waited = Time.realtimeSinceStartup;
            while (!tree.LinksPainted && Time.realtimeSinceStartup - waited < 20f) yield return null;
            Assert.That(tree.WalletText, Is.EqualTo("45 pièces"));
            Assert.That(tree.CreditsText, Is.EqualTo(SkillTreeFormat.Credits(SkillProgress.Credits)));
            Assert.That(tree.ConvertText, Is.EqualTo("CONVERTIR"));
            Assert.That(tree.ConvertButton.IsInteractable(), Is.True);
            Assert.That(tree.ShopOpen, Is.False);
            Save(Compose(worldCamera, worldTarget, uiCamera, uiTarget, scratch), Width, Height, "skilltree_wallet.png");

            tree.ConvertButton.onClick.Invoke();
            for (int k = 0; k < 3; k++) yield return null;
            Assert.That(tree.ShopOpen, Is.True, "CONVERTIR opens the shop popup");
            Assert.That(tree.Shop.WalletText, Is.EqualTo("Tu as 45 pièces"));
            foreach (BonusOffer offer in BonusShopPanel.Offers)
                Assert.That(tree.Shop.PriceText(offer), Is.EqualTo(Strings.Count("bonus.coins", BonusLevelProgress.PriceOf(offer))));
            // The popup takes every touch: a full-screen raycast backdrop (a Selectable) on top of the tree.
            UnityEngine.UI.Image backdrop = System.Array.Find(tree.Canvas.GetComponentsInChildren<UnityEngine.UI.Image>(false), x => x.name == "Shop backdrop");
            Assert.That(backdrop, Is.Not.Null);
            Assert.That(backdrop.raycastTarget, Is.True);
            Assert.That(backdrop.GetComponent<UnityEngine.UI.Button>(), Is.Not.Null);
            Assert.That(backdrop.transform.GetSiblingIndex(), Is.EqualTo(backdrop.transform.parent.childCount - 1), "the popup is over everything of the tree");
            tree.OpenCard(SkillTree.Nodes[0]);
            Assert.That(tree.CardOpen, Is.False, "no node card opens under the popup");
            Save(Compose(worldCamera, worldTarget, uiCamera, uiTarget, scratch), Width, Height, "skilltree_convert.png");

            // A credit bought in the popup shows in the tree's counter at once; a pack goes to the stock.
            int treeCredits = SkillProgress.Credits;
            Assert.That(tree.Shop.PressBuy(BonusOffer.Credit), Is.True);
            Assert.That(tree.CreditsText, Is.EqualTo(SkillTreeFormat.Credits(treeCredits + 1)), "the credits counter moves at once");
            Assert.That(tree.WalletText, Is.EqualTo(Strings.Count("bonus.coins", 45 - priceCredit)));
            Assert.That(tree.Shop.PressBuy(BonusOffer.SpeedPack), Is.True);
            Assert.That(BonusLevelProgress.BoostStock, Is.EqualTo(BonusLevelRules.SpeedPackSeconds), "the pack waits for the next country round");
            Assert.That(tree.Shop.StockText, Is.EqualTo("Au départ : vitesse " + BonusLevelRules.SpeedPackSeconds + " s"));

            // Escape / back closes the popup first (the tree stays), Enter closes it too, the close button too.
            Assert.That(tree.HandleBack(), Is.True);
            Assert.That(tree.ShopOpen, Is.False);
            Assert.That(ui.IsSkillTreeOpen, Is.True, "the tree stays open");
            tree.OpenShop();
            Assert.That(tree.PrimaryAction(), Is.True);
            Assert.That(tree.ShopOpen, Is.False);
            tree.OpenShop();
            tree.ShopCloseButton.onClick.Invoke();
            Assert.That(tree.ShopOpen, Is.False);
            ui.CloseSkillTree();
            yield return null;
        }
        finally
        {
            BonusLevelSession.ForcedMode = null;
            Strings.Language = Strings.French;
            if (worldCamera != null && worldCamera.targetTexture == worldTarget) worldCamera.targetTexture = null;
            if (scratch != null) Object.Destroy(scratch);
            Object.Destroy(uiCameraObject);
            Object.Destroy(root);
            if (worldTarget != null) worldTarget.Release();
            if (uiTarget != null) uiTarget.Release();
            BonusLevelProgress.Reset();          // still on the test key
            EuropeProgress.ResetProgress();
            PlayerPrefs.DeleteKey(BonusKey);
            PlayerPrefs.DeleteKey(CampaignKey);
            PlayerPrefs.DeleteKey(SkillsKey);
            BonusLevelProgress.StorageKey = null;
            EuropeProgress.StorageKey = null;
            SkillProgress.StorageKey = null;
            SaveData.MemoryOnly = false;
        }
        yield return null;
    }

    // ----------------------------------------------------------------------------------------------------------------

    private static Camera MakeUiCamera(GameObject go, RenderTexture target)
    {
        go.transform.position = new Vector3(20000f, 20000f, 0f);   // far from the field; it only sees the UI layer anyway
        var camera = go.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.orthographic = true;
        camera.cullingMask = 1 << 5;
        camera.allowHDR = false;
        camera.allowMSAA = false;
        camera.targetTexture = target;
        return camera;
    }

    private static void Attach(Canvas canvas, Camera camera)
    {
        canvas.gameObject.layer = 5;   // a camera canvas is culled by the layer of its root
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = camera;
        canvas.planeDistance = 5f;
    }

    /// <summary>
    /// The field with the UI over it: the UI rendered over black (its premultiplied colour) and over white gives, per channel,
    /// composite = overBlack + field x (overWhite - overBlack), exact for black and white fields.
    /// </summary>
    private static Color32[] Compose(Camera world, RenderTexture worldRt, Camera ui, RenderTexture uiRt, Texture2D scratch)
    {
        Canvas.ForceUpdateCanvases();
        world.Render();
        Color32[] field = Read(worldRt, scratch);
        ui.backgroundColor = new Color(0f, 0f, 0f, 1f);
        ui.Render();
        Color32[] black = Read(uiRt, scratch);
        ui.backgroundColor = new Color(1f, 1f, 1f, 1f);
        ui.Render();
        Color32[] white = Read(uiRt, scratch);
        var result = new Color32[field.Length];
        for (int i = 0; i < field.Length; i++)
        {
            Color32 f = field[i], k = black[i], w = white[i];
            result[i] = new Color32(Mix(f.r, k.r, w.r), Mix(f.g, k.g, w.g), Mix(f.b, k.b, w.b), 255);
        }
        return result;
    }

    private static byte Mix(byte field, byte overBlack, byte overWhite)
    {
        int through = Mathf.Max(0, overWhite - overBlack);
        return (byte)Mathf.Clamp(overBlack + field * through / 255, 0, 255);
    }

    private static Color32[] Read(RenderTexture rt, Texture2D scratch)
    {
        RenderTexture previous = RenderTexture.active;
        try
        {
            RenderTexture.active = rt;
            scratch.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            scratch.Apply();
        }
        finally
        {
            RenderTexture.active = previous;
        }
        return scratch.GetPixels32();
    }

    private static void Save(Color32[] pixels, int width, int height, string file)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        tex.SetPixels32(pixels);
        tex.Apply();
        string dir = Path.Combine(Directory.GetCurrentDirectory(), "TestResults");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG());
        Object.Destroy(tex);
    }

    /// <summary>Mean absolute difference of the two renders over the outer 40 pixels of the four screen edges (0..255).</summary>
    private static float EdgeDifference(Color32[] a, Color32[] b, int width, int height)
    {
        const int band = 40;
        double sum = 0.0;
        int n = 0;
        for (int y = 0; y < height; y++)
        {
            bool rowInBand = y < band || y >= height - band;
            for (int x = 0; x < width; x++)
            {
                if (!rowInBand && x >= band && x < width - band) continue;
                Color32 p = a[y * width + x], q = b[y * width + x];
                sum += (System.Math.Abs(p.r - q.r) + System.Math.Abs(p.g - q.g) + System.Math.Abs(p.b - q.b)) / 3.0;
                n++;
            }
        }
        return n > 0 ? (float)(sum / n) : 0f;
    }

    /// <summary>Mean absolute difference of the two renders over the central third of the screen (0..255).</summary>
    private static float CentreDifference(Color32[] a, Color32[] b, int width, int height)
    {
        double sum = 0.0;
        int n = 0;
        for (int y = height / 3; y < 2 * height / 3; y++)
        {
            for (int x = width / 3; x < 2 * width / 3; x++)
            {
                Color32 p = a[y * width + x], q = b[y * width + x];
                sum += (Mathf.Abs(p.r - q.r) + Mathf.Abs(p.g - q.g) + Mathf.Abs(p.b - q.b)) / 3.0;
                n++;
            }
        }
        return n > 0 ? (float)(sum / n) : 0f;
    }

    private static int CountButtons(Canvas canvas)
    {
        int n = 0;
        foreach (UnityEngine.UI.Button b in canvas.GetComponentsInChildren<UnityEngine.UI.Button>(false))
            if (b.isActiveAndEnabled) n++;
        return n;
    }

    private static Collectible Nearest(Simulation sim, int h)
    {
        Collectible best = null;
        double bestDistance = double.MaxValue;
        Vec2d head = sim.Players[h].Pos;
        foreach (Collectible c in sim.View.Collectibles)
        {
            if (c.Taken) continue;
            double d = Vec2d.Distance(c.Pos, head);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = c;
            }
        }
        return best;
    }

    private static int CoinsTaken(Simulation sim)
    {
        int n = 0;
        foreach (Collectible c in sim.View.Collectibles)
            if (c.Kind == CollectibleKind.Credit && c.Taken) n++;
        return n;
    }
}
