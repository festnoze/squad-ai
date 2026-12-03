// Face perspective (2026-12-02): the sideways turn of the character faces (PearlView.TurnSideways). With the Liquid face
// numbers (face size 0.6 texture widths, eyes at u = +-0.176, ball radius 0.2196) and a full sideways heading, the near
// (trailing) eye faces the camera at full size, the far eye is only moderately narrower, the front view is untouched and
// the face fades out past the ball's rim. Pure math, nothing rendered.
using NUnit.Framework;
using PainterIO.Runtime;
using UnityEngine;

namespace PainterIO.Tests
{
    public class FacePerspectiveTests
    {
        private const float Size = 0.6f, EyeU = 0.176f, Limb = 0.2196f;

        /// <summary>Local horizontal scale of the turn at a flat x (finite difference), heading right.</summary>
        private static float WidthScale(float flatX, float sphere, float yaw)
        {
            const float h = 0.002f;
            Vector2 a = PearlView.TurnSideways(new Vector2(flatX - h, 0.05f), Vector2.zero, 0.05f, sphere, yaw, 1f);
            Vector2 b = PearlView.TurnSideways(new Vector2(flatX + h, 0.05f), Vector2.zero, 0.05f, sphere, yaw, 1f);
            return (b.x - a.x) / (2f * h);
        }

        [Test]
        public void Sideways_NearEyeKeepsItsSizeAndFarEyeIsModeratelyNarrower()
        {
            float sphere = PearlView.FaceSphereFactor * Limb;
            float yaw = PearlView.FullYaw(Size, EyeU, sphere);
            Assert.Greater(yaw, 0.2f, "a full sideways heading turns the face");
            float near = WidthScale(-Size * EyeU, sphere, yaw);   // heading right: the left eye is the near one
            float far = WidthScale(Size * EyeU, sphere, yaw);
            Assert.AreEqual(1f, near, 0.03f, "the near eye at full size");
            Assert.That(far, Is.InRange(0.6f, 0.9f), "the far eye only moderately narrower, not shrunk to a dot");
            // The near eye ends up in front of the ball centre: the face slid toward the heading.
            Vector2 nearEye = PearlView.TurnSideways(new Vector2(-Size * EyeU, 0f), Vector2.zero, 0f, sphere, yaw, 1f);
            Assert.AreEqual(0f, nearEye.x, 0.01f);
        }

        [Test]
        public void Sideways_TheTurnIsMonotonicAcrossTheFace()
        {
            float sphere = PearlView.FaceSphereFactor * Limb;
            float yaw = PearlView.FullYaw(Size, EyeU, sphere);
            float previous = float.NegativeInfinity;
            for (int i = 0; i <= 40; i++)
            {
                float flatX = Size * (i / 40f - 0.5f);
                float x = PearlView.TurnSideways(new Vector2(flatX, 0f), Vector2.zero, 0f, sphere, yaw, 1f).x;
                Assert.GreaterOrEqual(x, previous, "no fold at column " + i);
                previous = x;
            }
        }

        [Test]
        public void FrontView_IsUntouched()
        {
            var p = new Vector2(0.123f, -0.045f);
            Assert.AreEqual(p, PearlView.TurnSideways(p, new Vector2(0.002f, 0.01f), 0.09f, 0.27f, 0f, 0f));
            Assert.AreEqual(p, PearlView.TurnSideways(p, new Vector2(0.002f, 0.01f), 0.09f, 0.27f, 0.3f, 0f));
        }

        [Test]
        public void LimbFade_HidesWhatGoesPastTheRim()
        {
            Assert.AreEqual(1f, PearlView.LimbFade(0f, Limb));
            Assert.AreEqual(1f, PearlView.LimbFade(Limb * (PearlView.LimbFadeFrom - 0.01f), Limb));
            Assert.AreEqual(0f, PearlView.LimbFade(Limb * 1.01f, Limb));
            float mid = PearlView.LimbFade(Limb * (1f + PearlView.LimbFadeFrom) * 0.5f, Limb);
            Assert.That(mid, Is.InRange(0.2f, 0.8f));
        }
    }
}
