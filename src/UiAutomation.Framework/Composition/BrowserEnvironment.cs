using UiAutomation.Framework.Configuration;

namespace UiAutomation.Framework.Composition;

/// <summary>
/// Translates the execution profile's launch settings into the environment variables the Playwright
/// xUnit base reads when it launches a worker browser.
/// </summary>
internal static class BrowserEnvironment
{
    public static void Apply(ExecutionProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        // The base selects its worker browser from BROWSER.
        Environment.SetEnvironmentVariable("BROWSER", profile.Browser switch
        {
            BrowserKind.Firefox => "firefox",
            BrowserKind.WebKit => "webkit",
            _ => "chromium",
        });

        // The base launches headed only when HEADED is "1". The profile owns this setting, so a
        // stale value in the environment can never contradict it.
        Environment.SetEnvironmentVariable("HEADED", profile.Headless ? null : "1");
    }
}
