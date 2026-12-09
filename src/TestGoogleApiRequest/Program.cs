using Microsoft.Playwright;

const string toolBazUrl = "https://toolbaz.com/writer/ai-writing-assistant";
const int generationTimeoutSeconds = 120;

var headless = args.Contains("--headless", StringComparer.OrdinalIgnoreCase);
var messageParts = args
    .Where(argument => !string.Equals(argument, "--headless", StringComparison.OrdinalIgnoreCase))
    .ToArray();

var message = messageParts.Length > 0
    ? string.Join(' ', messageParts).Trim()
    : ReadMessageFromConsole();

if (string.IsNullOrWhiteSpace(message))
{
    Console.Error.WriteLine("Le message ne peut pas être vide.");
    return 1;
}

try
{
    using var playwright = await Playwright.CreateAsync();
    await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
    {
        Channel = "msedge",
        Headless = headless
    });

    var page = await browser.NewPageAsync();
    page.SetDefaultTimeout(30_000);

    Console.WriteLine("Ouverture de ToolBaz...");
    await page.GotoAsync(toolBazUrl, new PageGotoOptions
    {
        WaitUntil = WaitUntilState.DOMContentLoaded
    });

    var input = page.Locator("#input");
    await input.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
    await input.FillAsync(message);

    var output = page.Locator("#output");
    var generateButton = page.Locator("#main_btn");
    await generateButton.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });

    Console.WriteLine("Lancement de la génération...");
    await generateButton.ClickAsync();
    Console.WriteLine("Attente de la réponse...");

    var deadline = DateTime.UtcNow.AddSeconds(generationTimeoutSeconds);
    string response = string.Empty;

    while (DateTime.UtcNow < deadline)
    {
        response = (await output.InnerTextAsync()).Trim();
        if (response.Length > 0)
        {
            break;
        }

        await page.WaitForTimeoutAsync(500);
    }

    if (string.IsNullOrWhiteSpace(response))
    {
        throw new TimeoutException(
            "Aucune réponse n’a été reçue. Si un CAPTCHA est affiché, complétez-le dans la fenêtre du navigateur puis relancez le client.");
    }

    Console.WriteLine();
    Console.WriteLine("===== Réponse ToolBaz =====");
    Console.WriteLine(response);
    Console.WriteLine("===========================");

    return 0;
}
catch (TimeoutException exception)
{
    Console.Error.WriteLine($"Délai dépassé : {exception.Message}");
    return 2;
}
catch (PlaywrightException exception)
{
    Console.Error.WriteLine($"Erreur Playwright : {exception.Message}");
    Console.Error.WriteLine("Vérifiez que Microsoft Edge est installé et accessible sur cette machine.");
    return 3;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"Erreur : {exception.Message}");
    return 4;
}

static string ReadMessageFromConsole()
{
    Console.Write("Message à envoyer à ToolBaz : ");
    return Console.ReadLine()?.Trim() ?? string.Empty;
}
