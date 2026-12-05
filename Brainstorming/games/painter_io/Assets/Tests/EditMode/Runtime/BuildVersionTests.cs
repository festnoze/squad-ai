// EditMode tests of the build version (Builder.BuildVersion): the local date and time of the build, "yy.MM.dd.HH.mm".
using System;
using NUnit.Framework;
using PainterIO.Editor;

namespace PainterIO.Tests
{
    public class BuildVersionTests
    {
        [Test]
        public void BuildVersion_IsTheDateAndTimeOfTheBuild()
        {
            Assert.That(Builder.BuildVersion(new DateTime(2026, 12, 5, 14, 35, 59)), Is.EqualTo("26.12.05.14.35"));
            Assert.That(Builder.BuildVersion(new DateTime(2027, 1, 9, 8, 4, 0)), Is.EqualTo("27.01.09.08.04"));
            Assert.That(Builder.BuildVersion(new DateTime(2026, 12, 31, 23, 59, 0)), Is.EqualTo("26.12.31.23.59"));
        }
    }
}
