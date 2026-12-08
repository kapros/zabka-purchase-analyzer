using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Playwright;
using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Errors;
using ZabkaPurchaseAnalyzer.Core.Parsing;
using ZabkaPurchaseAnalyzer.Core.Scraping;

namespace ZabkaPurchaseAnalyzer.Scraper;

public sealed class PlaywrightScraper : IScraper
{
    private readonly IScraperStateStore _stateStore;
    private readonly IReceiptParser _parser;
    private readonly ScraperOptions _options;

    public PlaywrightScraper(
        IScraperStateStore stateStore,
        IReceiptParser parser,
        ScraperOptions options)
    {
        _stateStore = stateStore ?? throw new ArgumentNullException(nameof(stateStore));
        _parser = parser ?? throw new ArgumentNullException(nameof(parser));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    public DateTimeOffset? GetLastPulledTimestamp()
    {
        var r = _stateStore.GetLastPulledTimestamp();
        return r.IsOk ? r.Ok : null;
    }

    public void SetLastPulledTimestamp(DateTimeOffset t) => _stateStore.SetLastPulledTimestamp(t);
    public async Task<Result<SyncResult, ScraperError>> SyncAsync()
    private async Task<(IBrowser? B, IContext? C, IPage? P)> EnsureAuthenticatedAsync(bool hf = false)
    {
        bool ae = Directory.Exists(_options.AuthDataFolder ?? "");
        bool lh = _options.Headless && ae && !hf;
        var lo = new BrowserTypeLaunchOptions { Headless = lh, Args = new[] { "--disable-web-security" } };
        if (!string.IsNullOrWhiteSpace(_options.BrowserExecutablePath)) lo.ExecutablePath = _options.BrowserExecutablePath;
        using var pw = await Playwright.CreateAsync();
        var bt = pw.Chromium;
        IStorageState? ss = null;
        if (ae && File.Exists(_options.StorageStatePath ?? "")) ss = new StorageState { Path = _options.StorageStatePath ?? "" };
        var br = await bt.LaunchAsync(lo);
        var ctx = await br.NewContextAsync(new() { UserDataDir = _options.BrowserUserDataDir ?? "", StorageState = ss });
        var pg = await ctx.NewPageAsync();
        return (br, ctx, pg);
    }

    private async Task<bool> IsAuthWallAsync(IPage pg)
    {
        var u = pg.Url();
        if (u.Contains("/login", StringComparison.OrdinalIgnoreCase)) return true;
        var t = await pg.TitleAsync();
        if (t.IndexOf("login", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        var el = await pg.QuerySelectorAsync(_options.LoggedInSelector ?? "");
        return el is null;
    }

    private static async Task CleanupBrowserAsync(IBrowser? b, IContext? c, IPage? pg)
    {
        try { if (pg is not null) await pg.CloseAsync(); } catch { }
        try { if (c is not null) await c.CloseAsync(); } catch { }
        try { if (b is not null) await b.CloseAsync(); } catch { }
}
    {
        var lp = (await _stateStore.GetLastPulledTimestamp()).IsOk ? (await _stateStore.GetLastPulledTimestamp()).Ok!.Value : null;
        IPage? p = null; IBrowser? b = null; IContext? c = null;
        try
        {
            (b, c, p) = await EnsureAuthenticatedAsync();
            if (p is null) return Result<SyncResult, ScraperError>.Fail(new ScraperError("No page"));
            var url = _options.ReceiptsUrl ?? "";
            if (string.IsNullOrWhiteSpace(url)) return Result<SyncResult, ScraperError>.Fail(new ScraperError("No URL"));
            await p.GotoAsync(url, new() { Timeout = _options.NavigationTimeoutSeconds * 1000 });
            if (await IsAuthWallAsync(p))
            {
                await CleanupBrowserAsync(b, c, p);
                (b, c, p) = await EnsureAuthenticatedAsync(headful: true);
                if (p is null) return Result<SyncResult, ScraperError>.Fail(new ScraperError("No page after restart"));
            }
            var links = await p.QuerySelectorAllAsync(_options.DownloadLinkSelector);
            var dp = new List<string>();
            int nrc = 0;
            DateTimeOffset? mz = lp;
            foreach (var lk in links)
            {
                try
                {
                    var dt = await p.WaitForDownloadAsync();
                    await lk.ClickAsync();
                    var dl = await dt;
                    var ad = _options.AuthDataFolder ?? "";
                    if (!Directory.Exists(ad)) Directory.CreateDirectory(ad);
                    var dd = Path.Combine(ad, "downloads");
                    if (!Directory.Exists(dd)) Directory.CreateDirectory(dd);
                    var sn = dl.SuggestedFilename ?? "ep-" + Guid.NewGuid() + ".json";
                    var sfn = WebUtility.UrlEncode(sn).Replace("+", "_");
                    var dpf = Path.Combine(dd, sfn);
                    await dl.SaveAsAsync(dpf);
                    dp.Add(dpf);
                    var json = await File.ReadAllTextAsync(dpf);
                    var pr = _parser.Parse(dpf);
                    if (!pr.IsOk) continue;
                    var rc = pr.Ok!;
                    var rzs = rc.SaleTimestamp;
                    if (lp.HasValue && rzs <= lp.Value) continue;
                    nrc++;
                    if (!mz.HasValue || rzs > mz.Value) mz = rzs;
                }
                catch { continue; }
            }
            if (mz.HasValue) await _stateStore.SetLastPulledTimestamp(mz.Value);
            return Result<SyncResult, ScraperError>.Success(new SyncResult(dp.ToArray(), nrc));
        }
        catch (PlaywrightException pwex) when (pwex.Message.Contains("chrome") || pwex.Message.Contains("browser"))
        {
            await CleanupBrowserAsync(b, c, p);
            return Result<SyncResult, ScraperError>.Fail(new ScraperError("PW error: " + pwex.Message));
        }
        catch (Exception ex)
        {
            await CleanupBrowserAsync(b, c, p);
            return Result<SyncResult, ScraperError>.Fail(new ScraperError("Err: " + ex.Message));
        }
    }