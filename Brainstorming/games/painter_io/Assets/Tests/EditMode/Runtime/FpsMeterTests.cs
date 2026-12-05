// Admin option "Show frames per second" (SaveData.ShowFps, FpsCounter): the frame rate accumulator FpsMeter, fed with
// synthetic frame times (pure, no Unity time involved).
using NUnit.Framework;
using PainterIO.Runtime;

namespace PainterIO.Tests
{
    public class FpsMeterTests
    {
        [Test]
        public void SteadyFrames_GiveTheirRate_OncePerWindow()
        {
            var m = new FpsMeter();
            Assert.IsFalse(m.HasValue);
            int closed = 0;
            // 1/64 s is exact in binary, so every window holds exactly 32 frames.
            for (int i = 0; i < 128; i++) if (m.AddFrame(1.0 / 64.0)) closed++;
            Assert.AreEqual(4, closed, "one value per 0.5 s of real time");
            Assert.AreEqual(64, m.Fps);
            Assert.AreEqual(64, m.WorstFps);
        }

        [Test]
        public void OneSlowFrame_WeighsByItsDuration_AndShowsAsTheWorst()
        {
            var m = new FpsMeter();
            // 24 frames of 1/64 s (0.375 s) then one of 1/8 s: 25 frames in exactly 0.5 s.
            for (int i = 0; i < 24; i++) Assert.IsFalse(m.AddFrame(1.0 / 64.0));
            Assert.IsTrue(m.AddFrame(0.125));
            Assert.AreEqual(50, m.Fps, "frames / real time, not the mean of the per-frame rates (62)");
            Assert.AreEqual(8, m.WorstFps);
        }

        [Test]
        public void InvalidAndSuspendedFrames_AreIgnored()
        {
            var m = new FpsMeter();
            Assert.IsFalse(m.AddFrame(0.0));
            Assert.IsFalse(m.AddFrame(-1.0));
            Assert.IsFalse(m.AddFrame(double.NaN));
            Assert.IsFalse(m.AddFrame(double.PositiveInfinity));
            Assert.IsFalse(m.AddFrame(0.3));
            Assert.IsFalse(m.AddFrame(FpsMeter.SuspendSeconds), "a suspension restarts the window");
            Assert.IsFalse(m.AddFrame(0.3), "the 0.3 s before the suspension was dropped");
            Assert.IsTrue(m.AddFrame(0.3));
            Assert.AreEqual(3, m.Fps);   // 2 frames in 0.6 s
            m.Reset();
            Assert.IsFalse(m.HasValue);
            Assert.AreEqual(-1, m.WorstFps);
        }

        [Test]
        public void Rate_RoundsAndClamps()
        {
            Assert.AreEqual(0, FpsMeter.Rate(10, 0.0));
            Assert.AreEqual(0, FpsMeter.Rate(0, 0.5));
            Assert.AreEqual(59, FpsMeter.Rate(59, 1.0));
            Assert.AreEqual(FpsMeter.MaxShown, FpsMeter.Rate(5000, 0.5));
        }
    }
}
