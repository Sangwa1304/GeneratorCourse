namespace GeneratorCourse.Core;
public sealed class ToolBazOptions { public string Url {get;set;}="https://toolbaz.com/"; public string InputSelector {get;set;}="#input"; public string OutputSelector {get;set;}="#output"; public string SubmitSelector {get;set;}="#main_btn"; public bool Headless {get;set;} public int TimeoutSeconds {get;set;}=240; public int StablePolls {get;set;}=5; public int PollIntervalMilliseconds {get;set;}=900; }
public sealed class GenerationOptions { public int MaxSegmentsPerChapter {get;set;}=30; public int MaxOutputCharacters {get;set;}=100000; public string CoursesDirectory {get;set;}="Courses"; public string PromptsDirectory {get;set;}="Prompts"; }
public sealed class PdfOptions { public string PandocPath {get;set;}="pandoc"; public bool Enabled {get;set;}=true; }
public sealed class AppOptions { public ToolBazOptions ToolBaz {get;set;}=new(); public GenerationOptions Generation {get;set;}=new(); public PdfOptions Pdf {get;set;}=new(); }
public sealed record CourseChapter(int Number,string Heading,string Outline);
public sealed record ParsedResponse(string Status,int Chapter,int Segment,string Title,string Content);
public sealed class CourseState { public string Id {get;set;}=""; public string Topic {get;set;}=""; public string Title {get;set;}=""; public string Status {get;set;}="PlanPending"; public bool PlanValidated {get;set;} public int CurrentChapter {get;set;}=1; public int NextSegment {get;set;}=1; public List<CourseChapter> Chapters {get;set;}=[]; public DateTimeOffset UpdatedAt {get;set;}=DateTimeOffset.UtcNow; }
