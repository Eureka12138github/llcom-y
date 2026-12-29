using llcom.Services.Tooling;
using Xunit;

namespace llcom.Tests
{
    public class ToolFloatLayoutTests
    {
        [Fact]
        public void GetDefaultBounds_AnchorsToMainWindowRightSide()
        {
            var bounds = ToolFloatLayout.GetDefaultBounds(
                0,
                0,
                1920,
                1040,
                100,
                100,
                900,
                500,
                0
            );

            Assert.Equal(512, bounds.Left);
            Assert.Equal(172, bounds.Top);
            Assert.Equal(440, bounds.Width);
            Assert.Equal(660, bounds.Height);
        }

        [Fact]
        public void GetDefaultBounds_WithoutMainWindowUsesWorkAreaRightEdge()
        {
            var bounds = ToolFloatLayout.GetDefaultBounds(0, 0, 1920, 1040, 0, 0, 0, 0, 0);

            Assert.Equal(1424, bounds.Left);
            Assert.Equal(72, bounds.Top);
            Assert.Equal(440, bounds.Width);
            Assert.Equal(660, bounds.Height);
        }

        [Fact]
        public void GetDefaultBounds_CascadesAndStaysInsideWorkArea()
        {
            var first = ToolFloatLayout.GetDefaultBounds(
                0,
                0,
                1920,
                1040,
                100,
                100,
                900,
                500,
                0
            );
            var second = ToolFloatLayout.GetDefaultBounds(
                0,
                0,
                1920,
                1040,
                100,
                100,
                900,
                500,
                2
            );
            var clamped = ToolFloatLayout.GetDefaultBounds(
                0,
                0,
                1920,
                1040,
                1000,
                300,
                900,
                500,
                5
            );

            Assert.Equal(first.Left + 48, second.Left);
            Assert.Equal(first.Top + 48, second.Top);
            Assert.Equal(1472, clamped.Left);
            Assert.Equal(372, clamped.Top);
        }

        [Fact]
        public void Clamp_KeepsOffscreenAndMinimumSizesInRange()
        {
            var negative = ToolFloatLayout.Clamp(-500, -100, 100, 100, 0, 0, 1920, 1040);
            var offscreen = ToolFloatLayout.Clamp(5000, 5000, 440, 660, 0, 0, 1920, 1040);
            var tooLarge = ToolFloatLayout.Clamp(200, 100, 5000, 5000, 0, 0, 1920, 1040);

            Assert.Equal(8, negative.Left);
            Assert.Equal(8, negative.Top);
            Assert.Equal(320, negative.Width);
            Assert.Equal(320, negative.Height);

            Assert.Equal(1472, offscreen.Left);
            Assert.Equal(372, offscreen.Top);
            Assert.Equal(440, offscreen.Width);
            Assert.Equal(660, offscreen.Height);

            Assert.Equal(8, tooLarge.Left);
            Assert.Equal(8, tooLarge.Top);
            Assert.Equal(1904, tooLarge.Width);
            Assert.Equal(1024, tooLarge.Height);
        }

        [Fact]
        public void Clamp_ClampsBigWindowIntoWorkArea()
        {
            var bounds = ToolFloatLayout.Clamp(200, 100, 5000, 1000, 0, 0, 1920, 1040);

            Assert.Equal(8, bounds.Left);
            Assert.Equal(32, bounds.Top);
            Assert.Equal(1904, bounds.Width);
            Assert.Equal(1000, bounds.Height);
        }

        [Fact]
        public void Clamp_TinyWorkAreaNeverProducesNonPositiveSize()
        {
            var bounds = ToolFloatLayout.Clamp(50, 50, 440, 660, 0, 0, 200, 150);

            Assert.Equal(8, bounds.Left);
            Assert.Equal(8, bounds.Top);
            Assert.Equal(184, bounds.Width);
            Assert.Equal(134, bounds.Height);
        }
    }
}
