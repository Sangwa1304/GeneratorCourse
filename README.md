# GeneratorCourse

A resumable course-generation engine that drives ToolBaz through Playwright, validates a strict Markdown response protocol, saves every generated segment, and exports the completed course to PDF.

## Requirements

- .NET 8 SDK
- Microsoft Edge (the Playwright adapter defaults to the installed Edge channel)
- ToolBaz account/session accessible in the browser
- Pandoc and a PDF engine (for example, MiKTeX or TeX Live) for PDF export

## Quick start

```bash
dotnet restore
dotnet build
dotnet run --project src/GeneratorCourse.Cli -- plan --topic "Your course topic"
```

The first run opens ToolBaz in a visible browser. Review and validate the generated `plan.md`; then run:

```bash
dotnet run --project src/GeneratorCourse.Cli -- generate --course <course-id>
```

Generation state and chapter segments are saved under `Courses/<course-id>/`. If the process stops, rerun the same command to resume.

## Configuration

Copy `appsettings.example.json` to `appsettings.json`, or use environment variables prefixed with `COURSEGEN_`. See [docs/CONFIGURATION.md](docs/CONFIGURATION.md).

## Response contract

ToolBaz must return one Markdown document beginning with `# @0 COURSE GENERATION RESPONSE :`. The parser uses the explicit `@0.1 Status` marker; it never infers completion from natural-language prose. See [Prompts/CourseResponseContract.md](Prompts/CourseResponseContract.md).

## Workflow

1. Generate and save a proposed course plan.
2. The user reviews and validates `plan.md`.
3. Generate each chapter in ordered segments; continue only when the response status is `CHAPTER_CONTINUES`.
4. Persist every segment and checkpoint immediately.
5. Assemble the course Markdown and invoke Pandoc for PDF export.

## Limitations

ToolBaz is automated through its web UI, not an official API. UI selectors can change and CAPTCHA challenges may require manual interaction in the visible browser.