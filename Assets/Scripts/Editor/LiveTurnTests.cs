using NUnit.Framework;
using Platuva.Buildings;
using Platuva.Game;
using Platuva.Map;

namespace Platuva.Editor
{
    public class LiveTurnTests
    {
        [Test]
        public void HoverRoundTrip()
        {
            var live = LiveTurn.Hover(7, new Hex(-2, 3), 4);
            Assert.IsTrue(LiveTurn.TryParse(live.ToString(), out var parsed));
            Assert.AreEqual(7, parsed.Turn);
            Assert.IsFalse(parsed.Locked);
            Assert.AreEqual(new Hex(-2, 3), parsed.Origin);
            Assert.AreEqual(4, parsed.Rotation);
            Assert.IsFalse(parsed.HasBuild);
        }

        [Test]
        public void PlacedWithBuildRoundTrip()
        {
            var live = LiveTurn.Placed(3, new Hex(1, 0), 2, BuildMove.Expansion(new Hex(2, -1)));
            Assert.IsTrue(LiveTurn.TryParse(live.ToString(), out var parsed));
            Assert.IsTrue(parsed.Locked);
            Assert.IsTrue(parsed.HasBuild);
            Assert.IsTrue(parsed.Build.Expand);
            Assert.AreEqual(new Hex(2, -1), parsed.Build.Hex);
        }

        [Test]
        public void RejectsGarbage()
        {
            Assert.IsFalse(LiveTurn.TryParse(null, out _));
            Assert.IsFalse(LiveTurn.TryParse("-", out _));
            Assert.IsFalse(LiveTurn.TryParse("1/x/0,0,0/", out _));
            Assert.IsFalse(LiveTurn.TryParse("1/h/0,0,0/0,1,1", out _), "a hovered tile has no build");
        }
    }
}
