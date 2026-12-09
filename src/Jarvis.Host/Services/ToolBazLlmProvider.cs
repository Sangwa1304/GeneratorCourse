using Jarvis.Host.Models;
using Microsoft.Playwright;

namespace Jarvis.Host.Services;

/// <summary>
/// Keeps one Edge browser and one ToolBaz page alive for the lifetime of Jarvis.
/// Requests reuse the same page and are serialized because the website has one input/output pair.
/// </summary>
public sealed class ToolBazLlmProvider(
    string url,
    bool headless,
    int generationTimeoutSeconds) : ILlmProvider, IAsyncDisposable
{
    private readonly SemaphoreSlim _requestGate = new(1, 1);
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private IPage? _page;
    private bool _disposed;

    public string Name => "ToolBaz";

    public async Task<string> RepairAsync(string prompt, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _requestGate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            await EnsurePageReadyAsync(cancellationToken);
            var input = _page!.Locator("#input");
            var output = _page.Locator("#output");
            await input.FillAsync(prompt);
            await output.EvaluateAsync("(element) => { element.textContent = ''; }");
            await _page.Locator("#main_btn").ClickAsync();

            var deadline = DateTime.UtcNow.AddSeconds(generationTimeoutSeconds);
            var previous = string.Empty;
            var stable = 0;
            while (DateTime.UtcNow < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var current = (await output.InnerTextAsync()).Trim();
                if (!string.IsNullOrWhiteSpace(current) && current == previous)
                {
                    stable++;
                    if (stable >= 3)
                        return current;
                }
                else
                {
                    previous = current;
                    stable = 0;
                }

                await _page.WaitForTimeoutAsync(700);
            }

            throw new TimeoutException("ToolBaz n’a retourné aucune correction.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (LlmProviderException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new LlmProviderException(Name, $"Correction via ToolBaz impossible : {exception.Message}", null, exception);
        }
        finally
        {
            _requestGate.Release();
        }
    }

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

    public async Task<LlmPlanResult> CreatePlanAsync(
        string command,
        IReadOnlyCollection<string> installedCapabilities,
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
                N'utilise pas d'enveloppe JSON et ne réintroduis aucune intention ou règle métier de Jarvis.
                CONTRAT DE GÉNÉRATION À SUIVRE :
                {command}
                """;

            // Clear the previous answer before submitting the next prompt on the persistent page.
            await input.FillAsync(prompt);
            await output.EvaluateAsync("(element) => { element.textContent = ''; }");
            await generateButton.ClickAsync();

            var deadline = DateTime.UtcNow.AddSeconds(generationTimeoutSeconds);
            string response = string.Empty;
            string previousResponse = string.Empty;
            var stableReadCount = 0;

            while (DateTime.UtcNow < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var currentResponse = (await output.InnerTextAsync()).Trim();

                if (!string.IsNullOrWhiteSpace(currentResponse) &&
                    string.Equals(currentResponse, previousResponse, StringComparison.Ordinal))
                {
                    stableReadCount++;
                    if (stableReadCount >= 3)
                    {
                        response = currentResponse;
                        break;
                    }
                }
                else
                {
                    previousResponse = currentResponse;
                    stableReadCount = 0;
                }

                await page.WaitForTimeoutAsync(700);
            }

            if (string.IsNullOrWhiteSpace(response))
                throw new TimeoutException(
                    "ToolBaz n’a retourné aucune réponse. Un CAPTCHA peut nécessiter une validation manuelle dans Edge.");

            var plan = NormalizeResponse(response);
            return new LlmPlanResult(plan, Name, "ToolBaz", null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (LlmProviderException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new LlmProviderException(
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

    private async Task EnsurePageReadyAsync(CancellationToken cancellationToken)
    {
        if (_page is { IsClosed: false })
            return;

        await InitializeBrowserCoreAsync(cancellationToken);
    }

    private async Task InitializeBrowserCoreAsync(CancellationToken cancellationToken)
    {
        if (_page is { IsClosed: false })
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

            _page = await _browser.NewPageAsync();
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

    private static EvolutionPlan NormalizeResponse(string response) =>
        JarvisResponseParser.Parse(response.Trim());
}
