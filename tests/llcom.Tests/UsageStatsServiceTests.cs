using llcom.Model;
using llcom.Services;
using Xunit;

namespace llcom.Tests
{
    public class UsageStatsServiceTests
    {
        public UsageStatsServiceTests()
        {
            TestEnv.Init();
        }

        [Fact]
        public void StatsPageUrl_UsesProjectSubdomain()
        {
            Assert.Equal("https://llcom-stats.eurekax.space/", UsageStatsService.StatsPageUrl);
        }

        [Fact]
        public void BuildStatsUrl_AppendsVersionQuery()
        {
            var url = UsageStatsService.BuildStatsUrl(
                "https://llcom-stats.eurekax.space/",
                "2.0.0.7"
            );

            Assert.Equal("https://llcom-stats.eurekax.space/?v=2.0.0.7", url);
        }

        [Fact]
        public void BuildStatsUrl_TrimsAndEscapesVersion()
        {
            var url = UsageStatsService.BuildStatsUrl(
                "  https://llcom-stats.eurekax.space/  ",
                " 2.0.0.7 beta "
            );

            Assert.Equal(
                "https://llcom-stats.eurekax.space/?v=2.0.0.7%20beta",
                url
            );
        }

        [Fact]
        public void BuildStatsUrl_ExistingQuery_UsesAmpersand()
        {
            var url = UsageStatsService.BuildStatsUrl(
                "https://llcom-stats.eurekax.space/?from=app",
                "2.0.0.7"
            );

            Assert.Equal(
                "https://llcom-stats.eurekax.space/?from=app&v=2.0.0.7",
                url
            );
        }

        [Fact]
        public void BuildStatsUrl_EmptyBase_ReturnsEmpty()
        {
            Assert.Equal("", UsageStatsService.BuildStatsUrl("", "2.0.0.7"));
            Assert.Equal("", UsageStatsService.BuildStatsUrl("   ", "2.0.0.7"));
            Assert.Equal("", UsageStatsService.BuildStatsUrl(null, "2.0.0.7"));
        }

        [Fact]
        public void ShouldReport_RequiresEnabledAndRelease()
        {
            Assert.False(UsageStatsService.ShouldReport(false, false));
            Assert.False(UsageStatsService.ShouldReport(true, true));
            Assert.False(UsageStatsService.ShouldReport(false, true));
            Assert.True(UsageStatsService.ShouldReport(true, false));
        }

        [Fact]
        public void ShouldReport_RequiresNetworkAvailable()
        {
            Assert.False(UsageStatsService.ShouldReport(true, false, isNetworkAvailable: false));
            Assert.False(UsageStatsService.ShouldReport(false, false, isNetworkAvailable: true));
            Assert.False(UsageStatsService.ShouldReport(true, true, isNetworkAvailable: true));
            Assert.True(UsageStatsService.ShouldReport(true, false, isNetworkAvailable: true));
        }

        [Fact]
        public void ReportDelayAndTimeout_WithinDesignedRange()
        {
            Assert.InRange(UsageStatsService.ReportDelay.TotalSeconds, 3, 5);
            Assert.InRange(UsageStatsService.NavigationTimeout.TotalSeconds, 20, 30);
        }

        [Fact]
        public void Shutdown_WithoutActiveReport_IsSafe()
        {
            UsageStatsService.Shutdown();
            UsageStatsService.Shutdown();
        }

        [Fact]
        public void Settings_UsageStats_DefaultTrue_AndCanDisable()
        {
            var settings = new Settings();
            Assert.True(settings.usageStats);

            settings.usageStats = false;
            Assert.False(settings.usageStats);
        }
    }
}
