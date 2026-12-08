namespace ZabkaPurchaseAnalyzer.Scraper;

/// <summary>
/// Configuration options for the Playwright-based Żappka scraper.
/// Binds to the "Scraper" section of appsettings.json, with environment variable
/// prefix ZABKA_ (following the existing DatabaseOptionsProvider pattern).
/// </summary>
public class ScraperOptions
{
    /// <summary>
    /// Folder path that, when it exists, causes the scraper to launch headless
    /// (persistent browser context with stored session). Create empty on first run
    /// and after a full session kill to force a headful login restart.
    /// Default: ".scraper-data" relative to the working directory.
    /// </summary>
    public string AuthDataFolder { get; set; } = ".scraper-data";

    /// <summary>
    /// Sub-folder inside AuthDataFolder used as the Playwright persistent browser
    /// user-data-dir. Keeps cookies, localStorage, and service worker state across runs.
    /// </summary>
    public string BrowserUserDataDir => Path.Combine(AuthDataFolder, "browser");

    /// <summary>
    /// Path to the storage-state JSON file that Playwright persists user auth state into.
    /// When this file exists and headless mode is on, the browser resumes the prior session.
    /// </summary>
    public string StorageStatePath { get; set; } = Path.Combine(".scraper-data", "storage-state.json");

    /// <summary>
    /// Base URL for the Żappka web site. Adjust if the URL changes.
    /// </summary>
    public string BaseUrl { get; set; } = "https://www.zabka.pl";

    /// <summary>
    /// URL of the login page. Used when an auth wall is detected and we need to relaunch headful.
    /// </summary>
    public string LoginUrl { get; set; } = "https://www.zabka.pl/login";

    /// <summary>
    /// URL of the page that lists the user's eParagon receipts, after successful login.
    /// </summary>
    public string ReceiptsUrl { get; set; } = "https://www.zabka.pl/paragony";

    /// <summary>
    /// If true, launch Playwright in headless mode when the auth folder exists.
    /// If false, always launch headful (useful for debugging).
    /// Default: true.
    /// </summary>
    public bool Headless { get; set; } = true;

    /// <summary>
    /// Timeout in seconds for navigating to the receipts page after login.
    /// </summary>
    public int NavigationTimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// Timeout in seconds waiting for the user to enter their password during a headful restart.
    /// </summary>
    public int LoginWaitTimeoutSeconds { get; set; } = 120;

    /// <summary>
    /// CSS selector (or text fragment) used to detect whether we are looking at the auth/login page
    /// vs the authenticated receipts page. Starts with '/' for CSS or 'xpath=' for XPath.
    /// Default checks for a known post-login element.
    /// </summary>
    public string LoggedInSelector { get; set; } = "text=Twoje paragony";

    /// <summary>
    /// CSS selector for the download/link button that triggers an eParagon JSON download.
    /// Selectors are highly Żappka-specific and will need updating for the real site.
    /// </summary>
    public string DownloadLinkSelector { get; set; } = "a[data-download]";

    /// <summary>
    /// Optional path to a custom chromedriver / playwright browser executable.
    /// Leave null to use the Playwright-included browser binaries.
    /// </summary>
    public string? BrowserExecutablePath { get; set; }
}