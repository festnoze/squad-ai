// Audio rework phase 1: EditMode checks of the MusicPlayer decisions, without playing any audio. Which track each game
// state wants (the attract match behind the menu is not a round, the results wait for the jingle), the target level of a
// track (off, ad, pause), the linear fade math and the track volumes. Bonus track (2026-12-03): chosen for a bonus level
// and its post-level screen, not for a normal round, replaced by the game track when bonus.ogg is missing, restarted at
// every bonus level, faded in quicker. No test writes PlayerPrefs or loads a clip.
using NUnit.Framework;
using PainterIO.Runtime;

namespace PainterIO.Tests
{
    public class MusicPlayerTests
    {
        [Test]
        public void TrackFor_RealRoundPlaysTheGameTrackAndEveryOtherStateTheMenuTrack()
        {
            Assert.AreEqual(MusicTrack.Game, MusicPlayer.TrackFor(GameState.Playing, true, 0f));
            Assert.AreEqual(MusicTrack.Game, MusicPlayer.TrackFor(GameState.Playing, true, 600f));
            Assert.AreEqual(MusicTrack.Menu, MusicPlayer.TrackFor(GameState.Menu, false, 0f));
            Assert.AreEqual(MusicTrack.Menu, MusicPlayer.TrackFor(GameState.Menu, true, 5f));
            Assert.AreEqual(MusicTrack.None, MusicPlayer.TrackFor(GameState.Boot, false, 10f));
        }

        [Test]
        public void TrackFor_TheAttractMatchIsNotARound()
        {
            Assert.AreEqual(MusicTrack.Menu, MusicPlayer.TrackFor(GameState.Playing, false, 0f));
        }

        [Test]
        public void TrackFor_ResultsWaitForTheJingleThenPlayTheMenuTrack()
        {
            Assert.AreEqual(MusicTrack.None, MusicPlayer.TrackFor(GameState.Results, true, 0f));
            Assert.AreEqual(MusicTrack.None, MusicPlayer.TrackFor(GameState.Results, true, MusicPlayer.ResultsGapSeconds * 0.5f));
            Assert.AreEqual(MusicTrack.Menu, MusicPlayer.TrackFor(GameState.Results, true, MusicPlayer.ResultsGapSeconds));
            Assert.AreEqual(MusicTrack.Menu, MusicPlayer.TrackFor(GameState.Results, false, 30f));
        }

        [Test]
        public void TargetLevel_OnlyTheWantedTrackSoundsAndOffOrAdSilenceIt()
        {
            Assert.AreEqual(1f, MusicPlayer.TargetLevel(MusicTrack.Menu, MusicTrack.Menu, true, false, false));
            Assert.AreEqual(0f, MusicPlayer.TargetLevel(MusicTrack.Game, MusicTrack.Menu, true, false, false));
            Assert.AreEqual(0f, MusicPlayer.TargetLevel(MusicTrack.Menu, MusicTrack.None, true, false, false));
            Assert.AreEqual(0f, MusicPlayer.TargetLevel(MusicTrack.None, MusicTrack.None, true, false, false));
            Assert.AreEqual(0f, MusicPlayer.TargetLevel(MusicTrack.Game, MusicTrack.Game, false, false, false), "music off");
            Assert.AreEqual(0f, MusicPlayer.TargetLevel(MusicTrack.Game, MusicTrack.Game, true, false, true), "ad showing");
            Assert.AreEqual(0f, MusicPlayer.TargetLevel(MusicTrack.Game, MusicTrack.Game, true, true, true), "ad over a pause");
        }

        [Test]
        public void TargetLevel_PauseLowersTheMusicWithoutSilencingIt()
        {
            float paused = MusicPlayer.TargetLevel(MusicTrack.Game, MusicTrack.Game, true, true, false);
            Assert.AreEqual(MusicPlayer.PausedFactor, paused, 1e-6f);
            Assert.That(paused, Is.GreaterThan(0f).And.LessThan(1f));
        }

        [Test]
        public void FadeToward_IsLinearOverTheFadeTimeAndNeverOvershoots()
        {
            const float fade = 0.8f;
            Assert.AreEqual(0.5f, MusicPlayer.FadeToward(0f, 1f, 0.4f, fade), 1e-5f);
            Assert.AreEqual(1f, MusicPlayer.FadeToward(0.9f, 1f, 0.4f, fade), 1e-6f);
            Assert.AreEqual(0.25f, MusicPlayer.FadeToward(0.5f, 0f, 0.2f, fade), 1e-5f);
            Assert.AreEqual(0f, MusicPlayer.FadeToward(0.1f, 0f, 1f, fade), 1e-6f);
            Assert.AreEqual(MusicPlayer.PausedFactor, MusicPlayer.FadeToward(1f, MusicPlayer.PausedFactor, 5f, fade), 1e-6f);

            // A full cross-fade takes the fade time: 60 frames of 1/60 s at 0.8 s reach the end, 40 frames do not.
            float up = 0f, down = 1f;
            for (int i = 0; i < 40; i++)
            {
                up = MusicPlayer.FadeToward(up, 1f, 1f / 60f, fade);
                down = MusicPlayer.FadeToward(down, 0f, 1f / 60f, fade);
            }
            Assert.That(up, Is.LessThan(1f));
            Assert.AreEqual(1f, up + down, 1e-4f, "the two levels of a cross-fade sum to 1");
            for (int i = 0; i < 20; i++)
            {
                up = MusicPlayer.FadeToward(up, 1f, 1f / 60f, fade);
                down = MusicPlayer.FadeToward(down, 0f, 1f / 60f, fade);
            }
            Assert.AreEqual(1f, up, 1e-4f);
            Assert.AreEqual(0f, down, 1e-4f);
        }

        [Test]
        public void FadeToward_BadDeltasAreNoTimeAndANonPositiveFadeJumps()
        {
            Assert.AreEqual(0.3f, MusicPlayer.FadeToward(0.3f, 1f, -1f, 0.8f), 1e-6f);
            Assert.AreEqual(0.3f, MusicPlayer.FadeToward(0.3f, 1f, float.NaN, 0.8f), 1e-6f);
            Assert.AreEqual(0.3f, MusicPlayer.FadeToward(0.3f, 1f, float.PositiveInfinity, 0.8f), 1e-6f);
            Assert.AreEqual(1f, MusicPlayer.FadeToward(0.3f, 1f, 0.01f, 0f), 1e-6f);
        }

        [Test]
        public void VolumeOf_TheGameTrackSitsUnderTheMenuTrack()
        {
            Assert.That(MusicPlayer.VolumeOf(MusicTrack.Menu), Is.InRange(0.01f, 1f));
            Assert.That(MusicPlayer.VolumeOf(MusicTrack.Game), Is.InRange(0.01f, 1f));
            Assert.That(MusicPlayer.VolumeOf(MusicTrack.Game), Is.LessThanOrEqualTo(MusicPlayer.VolumeOf(MusicTrack.Menu)));
            Assert.AreEqual(0f, MusicPlayer.VolumeOf(MusicTrack.None));
        }

        // ------------------------------------------------------------------------------------------------------------
        // Bonus level track.

        [Test]
        public void TrackFor_ABonusLevelPlaysTheBonusTrack()
        {
            Assert.AreEqual(MusicTrack.Bonus, MusicPlayer.TrackFor(GameState.Playing, true, true, 0f));
            Assert.AreEqual(MusicTrack.Bonus, MusicPlayer.TrackFor(GameState.Playing, true, true, 30f));
        }

        [Test]
        public void TrackFor_ThePostLevelScreenOfABonusLevelKeepsTheBonusTrackWithoutTheResultsGap()
        {
            Assert.AreEqual(MusicTrack.Bonus, MusicPlayer.TrackFor(GameState.Results, true, true, 0f));
            Assert.AreEqual(MusicTrack.Bonus, MusicPlayer.TrackFor(GameState.Results, true, true, MusicPlayer.ResultsGapSeconds * 0.5f));
            Assert.AreEqual(MusicTrack.Bonus, MusicPlayer.TrackFor(GameState.Results, false, true, 20f), "the shop screen, whatever the session flags");
        }

        [Test]
        public void TrackFor_ANormalRoundStillPlaysTheGameTrackAndTheMenuComesBackAfterTheBonus()
        {
            Assert.AreEqual(MusicTrack.Game, MusicPlayer.TrackFor(GameState.Playing, true, false, 0f));
            Assert.AreEqual(MusicTrack.None, MusicPlayer.TrackFor(GameState.Results, true, false, 0f));
            Assert.AreEqual(MusicTrack.Menu, MusicPlayer.TrackFor(GameState.Results, true, false, MusicPlayer.ResultsGapSeconds));
            Assert.AreEqual(MusicTrack.Menu, MusicPlayer.TrackFor(GameState.Menu, false, false, 0f), "after the post-level screen");
            Assert.AreEqual(MusicTrack.Menu, MusicPlayer.TrackFor(GameState.Menu, false, true, 0f), "the menu never plays the bonus track");
            Assert.AreEqual(MusicTrack.None, MusicPlayer.TrackFor(GameState.Boot, false, true, 0f));
            // The three-argument form is the same decision outside a bonus level.
            Assert.AreEqual(MusicPlayer.TrackFor(GameState.Playing, true, false, 3f), MusicPlayer.TrackFor(GameState.Playing, true, 3f));
            Assert.AreEqual(MusicPlayer.TrackFor(GameState.Results, true, false, 3f), MusicPlayer.TrackFor(GameState.Results, true, 3f));
        }

        [Test]
        public void TrackFor_TheAttractMatchIsNeverABonusLevel()
        {
            Assert.AreEqual(MusicTrack.Menu, MusicPlayer.TrackFor(GameState.Playing, false, true, 0f));
        }

        [Test]
        public void WithFallback_AMissingBonusClipPlaysTheGameTrackAndChangesNothingElse()
        {
            Assert.AreEqual(MusicTrack.Game, MusicPlayer.WithFallback(MusicTrack.Bonus, false));
            Assert.AreEqual(MusicTrack.Bonus, MusicPlayer.WithFallback(MusicTrack.Bonus, true));
            foreach (MusicTrack t in new[] { MusicTrack.None, MusicTrack.Menu, MusicTrack.Game })
            {
                Assert.AreEqual(t, MusicPlayer.WithFallback(t, false), t + " without the bonus clip");
                Assert.AreEqual(t, MusicPlayer.WithFallback(t, true), t + " with the bonus clip");
            }
        }

        [Test]
        public void StartsNewBonusLevel_RestartsTheTrackAtEachLevelAndOnlyOnce()
        {
            object first = new object(), second = new object();
            Assert.IsTrue(MusicPlayer.StartsNewBonusLevel(null, first, true), "the first frame of a bonus level");
            Assert.IsFalse(MusicPlayer.StartsNewBonusLevel(first, first, true), "the same level later on");
            Assert.IsTrue(MusicPlayer.StartsNewBonusLevel(first, second, true), "the next bonus level");
            Assert.IsFalse(MusicPlayer.StartsNewBonusLevel(null, first, false), "not in a bonus level");
            Assert.IsFalse(MusicPlayer.StartsNewBonusLevel(first, second, false), "a normal round after a bonus level");
            Assert.IsFalse(MusicPlayer.StartsNewBonusLevel(null, null, true), "no session");
        }

        [Test]
        public void FadeSecondsFor_TheBonusMusicFadesInQuickerThanTheCrossFade()
        {
            Assert.AreEqual(MusicPlayer.CrossFadeSeconds, MusicPlayer.FadeSecondsFor(false), 1e-6f);
            Assert.AreEqual(MusicPlayer.BonusFadeSeconds, MusicPlayer.FadeSecondsFor(true), 1e-6f);
            Assert.That(MusicPlayer.BonusFadeSeconds, Is.InRange(0.1f, 0.5f));
            Assert.That(MusicPlayer.BonusFadeSeconds, Is.LessThan(MusicPlayer.CrossFadeSeconds));

            // The bonus track is at full level well within the first half second of the level (30 frames of 1/60 s).
            float level = 0f;
            for (int i = 0; i < 30; i++) level = MusicPlayer.FadeToward(level, 1f, 1f / 60f, MusicPlayer.FadeSecondsFor(true));
            Assert.AreEqual(1f, level, 1e-4f);
        }

        [Test]
        public void TargetLevel_TheBonusTrackIsDuckedByThePauseAndCutByAnAdLikeTheOthers()
        {
            Assert.AreEqual(1f, MusicPlayer.TargetLevel(MusicTrack.Bonus, MusicTrack.Bonus, true, false, false));
            Assert.AreEqual(MusicPlayer.PausedFactor, MusicPlayer.TargetLevel(MusicTrack.Bonus, MusicTrack.Bonus, true, true, false), 1e-6f);
            Assert.AreEqual(0f, MusicPlayer.TargetLevel(MusicTrack.Bonus, MusicTrack.Bonus, true, false, true), "ad showing");
            Assert.AreEqual(0f, MusicPlayer.TargetLevel(MusicTrack.Bonus, MusicTrack.Bonus, false, false, false), "music off");
            Assert.AreEqual(0f, MusicPlayer.TargetLevel(MusicTrack.Game, MusicTrack.Bonus, true, false, false), "the game track is silent");
            Assert.AreEqual(0f, MusicPlayer.TargetLevel(MusicTrack.Menu, MusicTrack.Bonus, true, false, false), "the menu track is silent");
            Assert.AreEqual(0f, MusicPlayer.TargetLevel(MusicTrack.Bonus, MusicTrack.Game, true, false, false), "fallback: the bonus source stays silent");
        }

        [Test]
        public void VolumeOf_TheBonusTrackSitsUnderTheMenuTrack()
        {
            Assert.That(MusicPlayer.VolumeOf(MusicTrack.Bonus), Is.InRange(0.01f, 1f));
            Assert.That(MusicPlayer.VolumeOf(MusicTrack.Bonus), Is.LessThanOrEqualTo(MusicPlayer.VolumeOf(MusicTrack.Menu)));
        }
    }
}
