using System.Diagnostics;
using GeneratorCourse.Engine.Models;
using Microsoft.Playwright;

namespace GeneratorCourse.Engine.Services;

/// <summary>
/// Keeps one Edge browser and one ToolBaz page alive for the lifetime of GeneratorCourse.
/// Requests reuse the same page and are serialized because the website has one input/output pair.
/// </summary>
public sealed class ToolBazContentProvider(
    string url,
    bool headless,
    int generationTimeoutSeconds) : IContentProvider, IAsyncDisposable
{
    private const int RequiredStableReads = 3;
    private const int PollIntervalMilliseconds = 700;

    private readonly SemaphoreSlim _requestGate = new(1, 1);
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private IBrowserContext? _context;
    private IPage? _page;
    private bool _disposed;

    public string Name => "ToolBaz";

    /// <summary>Starts Edge and loads ToolBaz once. Safe to call repeatedly.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _requestGate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            await InitializeBrowserCoreAsync(cancellationToken);
        }
        finally
        {
            _requestGate.Release();
        }
    }

    public async Task<ContentGenerationResult> GenerateAsync(
        string command,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _requestGate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            await EnsurePageReadyAsync(cancellationToken);

            var page = _page!;
            var input = page.Locator("#input");
            var output = page.Locator("#output");
            var generateButton = page.Locator("#main_btn");

            var prompt = $"""
                Tu es le moteur de génération de cours GeneratorCourse.
                Respecte exclusivement le contrat de génération contenu dans le message ci-dessous.
                Retourne exactement un document Markdown brut structuré par les marqueurs @0
                définis dans ce contrat. Respecte l'ordre des sections, les statuts autorisés,
                les numéros de chapitre et de segment. N'ajoute aucun texte avant l'en-tête
                ni après la dernière section. Ne transforme jamais un statut explicite en phrase libre.
                N'utilise pas d'enveloppe JSON et ne réintroduis aucune intention ou règle métier étrangère à la génération de cours.
                CONTRAT DE GÉNÉRATION À SUIVRE :
                {command}
                """;

            await input.FillAsync(prompt);
            await output.EvaluateAsync("(element) => { element.textContent = ''; }");
            await generateButton.ClickAsync();

            var stopwatch = Stopwatch.StartNew();
            var timeout = TimeSpan.FromSeconds(generationTimeoutSeconds);
            string response = string.Empty;
            string previousResponse = string.Empty;
            var stableReadCount = 0;

            while (stopwatch.Elapsed < timeout)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var currentResponse = (await output.InnerTextAsync()).Trim();

                if (!string.IsNullOrWhiteSpace(currentResponse))
                {
                    if (string.Equals(currentResponse, previousResponse, StringComparison.Ordinal))
                    {
                        stableReadCount++;
                        if (stableReadCount >= RequiredStableReads)
                        {
                            response = currentResponse;
                            break;
                        }
                    }
                    else
                    {
                        previousResponse = currentResponse;
                        stableReadCount = 1;
                    }
                }
                else
                {
                    previousResponse = string.Empty;
                    stableReadCount = 0;
                }

                await page.WaitForTimeoutAsync(PollIntervalMilliseconds);
            }

            if (string.IsNullOrWhiteSpace(response))
                throw new TimeoutException(
                    "ToolBaz n’a retourné aucune réponse. Un CAPTCHA peut nécessiter une validation manuelle dans Edge.");

            var parsed = NormalizeResponse(response);
            return new ContentGenerationResult(parsed, Name, "ToolBaz", null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (ContentProviderException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new ContentProviderException(
                Name,
                $"ToolBaz est indisponible : {exception.Message}",
                null,
                exception);
        }
        finally
        {
            _requestGate.Release();
        }
    }

    private bool IsPageHealthy() =>
        _browser is { IsConnected: true } && _page is { IsClosed: false };

    private async Task EnsurePageReadyAsync(CancellationToken cancellationToken)
    {
        if (IsPageHealthy())
            return;

        await InitializeBrowserCoreAsync(cancellationToken);
    }

    private async Task InitializeBrowserCoreAsync(CancellationToken cancellationToken)
    {
        if (IsPageHealthy())
            return;

        await DisposeBrowserResourcesAsync();
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            _playwright = await Playwright.CreateAsync();
            _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Channel = "msedge",
                Headless = headless
            });

            // Chaque BrowserContext Playwright est isolé : aucune session, cookie,
            // cache ou stockage local du profil Edge utilisateur n'est réutilisé.
            _context = await _browser.NewContextAsync();
            _page = await _context.NewPageAsync();
            _page.SetDefaultTimeout(30_000);
            await _page.GotoAsync(url, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded
            });

            await _page.Locator("#input").WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible
            });
            await _page.Locator("#output").WaitForAsync(new LocatorWaitForOptions
            {
                // ToolBaz keeps the empty output container hidden until a response exists.
                // It is still usable through InnerTextAsync/EvaluateAsync once attached.
                State = WaitForSelectorState.Attached
            });
            await _page.Locator("#main_btn").WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible
            });
        }
        catch
        {
            await DisposeBrowserResourcesAsync();
            throw;
        }
    }

    private async Task DisposeBrowserResourcesAsync()
    {
        if (_context is not null)
        {
            try { await _context.CloseAsync(); }
            catch { /* Best-effort cleanup during browser recovery. */ }
            _context = null;
        }

        if (_browser is not null)
        {
            try { await _browser.CloseAsync(); }
            catch { /* Best-effort cleanup during browser recovery. */ }
            _browser = null;
        }

        _page = null;
        _playwright?.Dispose();
        _playwright = null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        await _requestGate.WaitAsync();
        try
        {
            if (_disposed)
                return;

            _disposed = true;
            await DisposeBrowserResourcesAsync();
        }
        finally
        {
            _requestGate.Release();
            _requestGate.Dispose();
        }
    }

    private static CourseGenerationResponse NormalizeResponse(string response) =>
        CourseResponseParser.Parse(response.Trim());
}