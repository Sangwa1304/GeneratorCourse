# Configuration

Copy appsettings.example.json to appsettings.json (the latter is ignored by Git).

ToolBaz options configure the page URL, input/output/submit selectors, visible or headless mode, timeout, polling interval, and stable-output count. Defaults use #input, #output, and #main_btn. The browser remains visible by default so a user can complete a CAPTCHA or session prompt. The UI may change; update selectors after inspecting the current page.

Environment overrides use the COURSEGEN_ prefix: TOOLBAZ_URL, TOOLBAZ_HEADLESS, TOOLBAZ_TIMEOUTSECONDS, GENERATION_COURSESDIRECTORY, PDF_PANDOCPATH.

Install Pandoc and a compatible PDF engine (for example TeX Live or MiKTeX). If PDF export fails, Output/course.md is retained and state is set to MarkdownReadyPdfFailed.
