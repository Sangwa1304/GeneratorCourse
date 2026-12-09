using Microsoft.Playwright;
namespace GeneratorCourse.Core;
public sealed class ToolBazClient(ToolBazOptions options):IAsyncDisposable {
 private readonly SemaphoreSlim _gate=new(1,1); private IPlaywright? _playwright; private IBrowser? _browser; private IPage? _page;
 public async Task InitializeAsync() {
  if(_page!=null)return; _playwright=await Playwright.CreateAsync();
  _browser=await _playwright.Chromium.LaunchAsync(new(){Headless=options.Headless,Channel="msedge",Args=["--start-maximized"]});
  _page=await _browser.NewPageAsync(new(){ViewportSize=null});
  await _page.GotoAsync(options.Url,new(){WaitUntil=WaitUntilState.DOMContentLoaded,Timeout=options.TimeoutSeconds*1000});
  await _page.Locator(options.InputSelector).WaitForAsync(new(){State=WaitForSelectorState.Visible,Timeout=options.TimeoutSeconds*1000});
 }
 public async Task<string> GenerateAsync(string prompt,CancellationToken ct=default) {
  await _gate.WaitAsync(ct);
  try {
   await InitializeAsync(); var page=_page!;var input=page.Locator(options.InputSelector);var output=page.Locator(options.OutputSelector);var submit=page.Locator(options.SubmitSelector);
   await input.FillAsync(prompt); await output.EvaluateAsync("el => { el.textContent = ''; }"); await submit.ClickAsync();
   var deadline=DateTimeOffset.UtcNow.AddSeconds(options.TimeoutSeconds);string last="";int stable=0;bool seen=false;
   while(DateTimeOffset.UtcNow<deadline) {
    ct.ThrowIfCancellationRequested();string current="";try{current=(await output.InnerTextAsync()).Trim();}catch{}
    if(current.Length>0){seen=true;if(current==last)stable++;else{last=current;stable=0;}
     bool busy=false;try{busy=await submit.IsDisabledAsync()||await page.Locator("[aria-busy='true'],.loading,.loader,.spinner,[role='progressbar']").CountAsync()>0;}catch{}
     if(!busy&&stable>=options.StablePolls)return current;
    }
    await page.WaitForTimeoutAsync(options.PollIntervalMilliseconds);
   }
   throw new TimeoutException(seen?"ToolBaz response did not stabilize. Inspect the visible browser.":"No ToolBaz response appeared. Check selectors, session, and CAPTCHA.");
  } finally {_gate.Release();}
 }
 public async ValueTask DisposeAsync(){if(_browser!=null)await _browser.CloseAsync();_playwright?.Dispose();_gate.Dispose();}
}
