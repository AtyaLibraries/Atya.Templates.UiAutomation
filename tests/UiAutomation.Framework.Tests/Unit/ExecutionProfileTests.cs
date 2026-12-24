using UiAutomation.Framework.Composition;
using UiAutomation.Framework.Configuration;
using UiAutomation.Framework.Reporting;
using Xunit;

namespace UiAutomation.Framework.Tests.Unit;

/// <summary>
/// ATYA-077: every execution-profile option is bound from configuration, validated, and applied;
/// anything unknown or invalid fails loudly instead of being silently ignored.
/// </summary>
public sealed class ExecutionProfileTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"uia-profile-{Guid.NewGuid():N}");

    public ExecutionProfileTests()
    {
        var source = FindContentRoot();
        CopyDirectory(Path.Combine(source, "config"), Path.Combine(_root, "config"));
        CopyDirectory(Path.Combine(source, "test-assets"), Path.Combine(_root, "test-assets"));
        Directory.CreateDirectory(Path.Combine(_root, "test-assets", "data"));
    }

    [Fact]
    public void Every_Profile_Field_Is_Bound_From_Json()
    {
        var profile = Load("""
            { "Profiles": { "full": {
                "Name": "full", "Browser": "Firefox", "Headless": false,
                "ViewportWidth": 800, "ViewportHeight": 600,
                "ActionTimeoutMs": 1500, "NavigationTimeoutMs": 2500, "AssertionTimeoutMs": 3500,
                "Locale": "de-DE", "TimeZoneId": "UTC",
                "MaxParallelTests": 2, "Trace": "Always", "Video": "RetainOnFailure" } } }
            """);

        Assert.Equal("full", profile.Name);
        Assert.Equal(BrowserKind.Firefox, profile.Browser);
        Assert.False(profile.Headless);
        Assert.Equal(800, profile.ViewportWidth);
        Assert.Equal(600, profile.ViewportHeight);
        Assert.Equal(TimeSpan.FromMilliseconds(1500), profile.ActionTimeout);
        Assert.Equal(TimeSpan.FromMilliseconds(2500), profile.NavigationTimeout);
        Assert.Equal(TimeSpan.FromMilliseconds(3500), profile.AssertionTimeout);
        Assert.Equal("de-DE", profile.Locale);
        Assert.Equal("UTC", profile.TimeZoneId);
        Assert.Equal(2, profile.MaxParallelTests);
        Assert.Equal(CapturePolicy.Always, profile.Trace);
        Assert.Equal(CapturePolicy.RetainOnFailure, profile.Video);
    }

    [Fact]
    public void Omitted_Fields_Keep_The_Documented_Defaults()
    {
        var profile = Load("""{ "Profiles": { "min": { } } }""", "min");
        var defaults = new ExecutionProfile { Name = "min" };

        Assert.Equal(defaults, profile);
    }

    [Theory]
    [InlineData("""{ "Profiles": { "p": { "Headles": false } } }""", "Headles")]
    [InlineData("""{ "Profiles": { "p": { "Browser": "Netscape" } } }""", "Browser")]
    [InlineData("""{ "Profiles": { "p": { "Trace": "Sometimes" } } }""", "Trace")]
    [InlineData("""{ "Profiles": { "p": { "Video": "7" } } }""", "Video")]
    [InlineData("""{ "Profiles": { "p": { "ViewportWidth": 0 } } }""", "viewport")]
    [InlineData("""{ "Profiles": { "p": { "ViewportHeight": 20000 } } }""", "viewport")]
    [InlineData("""{ "Profiles": { "p": { "ActionTimeoutMs": 0 } } }""", "ActionTimeout")]
    [InlineData("""{ "Profiles": { "p": { "NavigationTimeoutMs": -5 } } }""", "NavigationTimeout")]
    [InlineData("""{ "Profiles": { "p": { "AssertionTimeoutMs": 0 } } }""", "AssertionTimeout")]
    [InlineData("""{ "Profiles": { "p": { "Locale": "not a locale" } } }""", "Locale")]
    [InlineData("""{ "Profiles": { "p": { "TimeZoneId": "Mars/Olympus" } } }""", "TimeZoneId")]
    [InlineData("""{ "Profiles": { "p": { "MaxParallelTests": 0 } } }""", "MaxParallelTests")]
    [InlineData("""{ "Profiles": [ } """, "invalid")]
    public void Invalid_Or_Unknown_Options_Fail_Loudly(string json, string expectedFragment)
    {
        var exception = Assert.Throws<ConfigurationException>(() => Load(json, "p"));

        Assert.Contains(expectedFragment, exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_Shipped_Profiles_All_Load()
    {
        var shipped = File.ReadAllText(Path.Combine(FindContentRoot(), "config", "execution-profiles.json"));
        foreach (var name in new[] { "chromium-headless", "chromium-debug", "firefox-headless", "webkit-headless" })
        {
            _ = Load(shipped, name);
        }
    }

    [Theory]
    [InlineData(BrowserKind.Chromium, true, "chromium", null)]
    [InlineData(BrowserKind.Firefox, true, "firefox", null)]
    [InlineData(BrowserKind.WebKit, false, "webkit", "1")]
    public void The_Browser_And_Headless_Settings_Reach_The_Playwright_Environment(
        BrowserKind browser,
        bool headless,
        string expectedBrowser,
        string? expectedHeaded)
    {
        var browserBefore = Environment.GetEnvironmentVariable("BROWSER");
        var headedBefore = Environment.GetEnvironmentVariable("HEADED");
        try
        {
            Environment.SetEnvironmentVariable("HEADED", "stale");

            BrowserEnvironment.Apply(new ExecutionProfile { Name = "p", Browser = browser, Headless = headless });

            Assert.Equal(expectedBrowser, Environment.GetEnvironmentVariable("BROWSER"));
            Assert.Equal(expectedHeaded, Environment.GetEnvironmentVariable("HEADED"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("BROWSER", browserBefore);
            Environment.SetEnvironmentVariable("HEADED", headedBefore);
        }
    }

    [Fact]
    public void The_Context_Options_Carry_Viewport_Locale_Timezone_And_The_Video_Policy()
    {
        var paths = ArtifactPaths.For(_root, Identity());
        var configuration = Configuration(new ExecutionProfile
        {
            Name = "p",
            ViewportWidth = 800,
            ViewportHeight = 600,
            Locale = "fr-FR",
            TimeZoneId = "UTC",
            Video = CapturePolicy.Always,
        });

        var options = UiTestBase.BuildContextOptions(configuration, paths);

        Assert.Equal(800, options.ViewportSize!.Width);
        Assert.Equal(600, options.ViewportSize.Height);
        Assert.Equal("fr-FR", options.Locale);
        Assert.Equal("UTC", options.TimezoneId);
        Assert.Equal(paths.VideoDirectory, options.RecordVideoDir);
        Assert.Equal(800, options.RecordVideoSize!.Width);
    }

    [Fact]
    public void Without_A_Video_Policy_No_Video_Is_Recorded()
    {
        var options = UiTestBase.BuildContextOptions(
            Configuration(new ExecutionProfile { Name = "p", Video = CapturePolicy.Off }),
            ArtifactPaths.For(_root, Identity()));

        Assert.Null(options.RecordVideoDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    internal static TestIdentity Identity() => new()
    {
        CaseId = "case-1",
        ExecutionId = Guid.NewGuid().ToString("N")[..12],
        TestName = "case-1",
        Environment = "Local",
        Profile = "p",
        Browser = "Chromium",
    };

    internal static TestConfiguration Configuration(ExecutionProfile profile) => new()
    {
        Environment = new EnvironmentSettings
        {
            Name = EnvironmentName.Local,
            BaseUrl = new Uri("http://localhost:5000"),
            UserFile = "test-assets/users/users.json",
            TestDataRoot = "test-assets/data",
            Secrets = new SecretProviderSettings { Provider = "Environment" },
            Features = new Dictionary<string, bool>(),
            Capabilities = new HashSet<string>(),
        },
        Profile = profile,
        ContentRoot = Path.GetTempPath(),
    };

    private ExecutionProfile Load(string json, string profileName = "full")
    {
        File.WriteAllText(Path.Combine(_root, "config", "execution-profiles.json"), json);
        return ConfigurationLoader.Load(_root, "local", profileName).Profile;
    }

    private static string FindContentRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "config", "appsettings.json")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Content root not found.");
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        }

        foreach (var directory in Directory.GetDirectories(source))
        {
            CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }
}
