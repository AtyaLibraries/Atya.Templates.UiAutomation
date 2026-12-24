using Microsoft.Playwright.Xunit.v3;
using UiAutomation.Framework.Composition;
using UiAutomation.Framework.Configuration;
using UiAutomation.Framework.Reporting;
using UiAutomation.Framework.Tests.Unit;
using Xunit;

namespace UiAutomation.Framework.Tests.Integration;

/// <summary>
/// ATYA-077 browser-level proof: the profile's viewport, locale, time zone and video policy reach a
/// real browser context, and the video retention semantics keep or discard the recording.
/// </summary>
[Trait("Category", "Mechanics")]
public sealed class ProfileBrowserTests : BrowserTest, IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"uia-video-{Guid.NewGuid():N}");

    [Fact]
    public async Task The_Profile_Viewport_Locale_And_Timezone_Reach_The_Browser()
    {
        var configuration = ExecutionProfileTests.Configuration(new ExecutionProfile
        {
            Name = "p",
            ViewportWidth = 777,
            ViewportHeight = 555,
            Locale = "de-DE",
            TimeZoneId = "Asia/Tokyo",
        });
        var context = await Browser.NewContextAsync(
            UiTestBase.BuildContextOptions(configuration, ArtifactPaths.For(_root, ExecutionProfileTests.Identity())));
        var page = await context.NewPageAsync();
        await page.GotoAsync("about:blank");

        Assert.Equal(777, await page.EvaluateAsync<int>("window.innerWidth"));
        Assert.Equal(555, await page.EvaluateAsync<int>("window.innerHeight"));
        Assert.StartsWith("de", await page.EvaluateAsync<string>("navigator.language"), StringComparison.Ordinal);
        Assert.Equal("Asia/Tokyo", await page.EvaluateAsync<string>("Intl.DateTimeFormat().resolvedOptions().timeZone"));
        await context.CloseAsync();
    }

    [Theory]
    [InlineData(CapturePolicy.Off, false, false)]
    [InlineData(CapturePolicy.Always, false, true)]
    [InlineData(CapturePolicy.RetainOnFailure, false, false)]
    [InlineData(CapturePolicy.RetainOnFailure, true, true)]
    public async Task The_Video_Policy_Decides_Whether_A_Recording_Is_Published(
        CapturePolicy policy,
        bool testFailed,
        bool expectPublished)
    {
        var profile = new ExecutionProfile { Name = "p", Video = policy, Trace = CapturePolicy.Off };
        var paths = ArtifactPaths.For(_root, ExecutionProfileTests.Identity());
        var context = await Browser.NewContextAsync(
            UiTestBase.BuildContextOptions(ExecutionProfileTests.Configuration(profile), paths));
        var page = await context.NewPageAsync();
        var capture = new PlaywrightCaptureController(context, page, profile, paths);
        await page.SetContentAsync("<h1>recorded</h1>");

        await capture.FinalizeAsync(testFailed, CancellationToken.None);
        await context.CloseAsync();
        await capture.FinalizeVideoAsync(testFailed, CancellationToken.None);

        var published = File.Exists(Path.Combine(paths.PublishDirectory, "video.webm"));
        Assert.Equal(expectPublished, published);
        var leftover = Directory.Exists(paths.VideoDirectory) ? Directory.GetFiles(paths.VideoDirectory) : [];
        Assert.Empty(leftover);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
