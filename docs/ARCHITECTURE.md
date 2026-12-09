# Architecture

- ToolBazClient: one Playwright browser/page; serializes requests.
- PromptLoader: loads prompt templates and injects the shared @0.x contract.
- CourseResponseParser: validates the header, required markers, status enum, and chapter/segment indices.
- CourseGenerator: plan creation, explicit user validation, automatic segment loop, checkpoints, and export.
- CourseRepository: state JSON, immutable per-segment Markdown files, and assembled chapter/course files.
- PdfExporter: invokes Pandoc via ProcessStartInfo.ArgumentList (no shell interpolation).

Each response segment is saved before the checkpoint advances. On restart, the engine counts saved segment files and resumes at the next segment. Only CHAPTER_COMPLETE ends a chapter; natural-language text is never used to infer completion.

ToolBaz is controlled through its browser UI, not an official API. Selectors and loading indicators may need maintenance when the site changes.
