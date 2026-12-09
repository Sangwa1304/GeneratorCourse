using System.Text.Json;
namespace GeneratorCourse.Core;
public sealed class CourseRepository(string root) {
 private readonly string _root=Path.GetFullPath(root); private static readonly JsonSerializerOptions JsonOptions=new(){WriteIndented=true};
 private static string Clean(string id){var s=new string(id.Where(c=>char.IsLetterOrDigit(c)||c is '-' or '_').ToArray());return string.IsNullOrWhiteSpace(s)?throw new ArgumentException("Invalid course id"):s;}
 public string CoursePath(string id)=>Path.Combine(_root,Clean(id)); public string PlanPath(string id)=>Path.Combine(CoursePath(id),"plan.md");
 public string SegmentDir(string id,int chapter)=>Path.Combine(CoursePath(id),"Segments",$"{chapter:00}");
 public string SegmentPath(string id,int chapter,int segment)=>Path.Combine(SegmentDir(id,chapter),$"{segment:000}.md");
 public string ChapterPath(string id,int chapter)=>Path.Combine(CoursePath(id),"Chapters",$"{chapter:00}.md");
 public async Task SaveStateAsync(CourseState state,CancellationToken ct=default){Directory.CreateDirectory(CoursePath(state.Id));state.UpdatedAt=DateTimeOffset.UtcNow;var p=Path.Combine(CoursePath(state.Id),"course.json");var tmp=p+".tmp";await File.WriteAllTextAsync(tmp,JsonSerializer.Serialize(state,JsonOptions),ct);File.Move(tmp,p,true);}
 public async Task<CourseState> LoadStateAsync(string id,CancellationToken ct=default){var p=Path.Combine(CoursePath(id),"course.json");if(!File.Exists(p))throw new FileNotFoundException("Course state not found",p);return JsonSerializer.Deserialize<CourseState>(await File.ReadAllTextAsync(p,ct),JsonOptions)??throw new InvalidDataException("Invalid state.");}
 public Task SavePlanAsync(string id,string text,CancellationToken ct=default){Directory.CreateDirectory(CoursePath(id));return File.WriteAllTextAsync(PlanPath(id),text+Environment.NewLine,ct);}
 public async Task SaveSegmentAsync(string id,int chapter,int segment,string text,CancellationToken ct=default){var p=SegmentPath(id,chapter,segment);Directory.CreateDirectory(Path.GetDirectoryName(p)!);await File.WriteAllTextAsync(p,text+Environment.NewLine,ct);var files=Directory.GetFiles(SegmentDir(id,chapter),"*.md").OrderBy(x=>x,StringComparer.Ordinal);var combined=string.Join(Environment.NewLine+Environment.NewLine,files.Select(File.ReadAllText));var cp=ChapterPath(id,chapter);Directory.CreateDirectory(Path.GetDirectoryName(cp)!);await File.WriteAllTextAsync(cp,combined+Environment.NewLine,ct);}
 public string LoadSegments(string id,int chapter){var d=SegmentDir(id,chapter);return !Directory.Exists(d)?"":string.Join(Environment.NewLine+Environment.NewLine,Directory.GetFiles(d,"*.md").OrderBy(x=>x,StringComparer.Ordinal).Select(File.ReadAllText));}
 public string Assemble(CourseState s){var parts=new List<string>{"# "+s.Title,File.ReadAllText(PlanPath(s.Id))};foreach(var c in s.Chapters.OrderBy(x=>x.Number)){var p=ChapterPath(s.Id,c.Number);if(!File.Exists(p))throw new FileNotFoundException("Missing chapter "+c.Number,p);parts.Add(File.ReadAllText(p));}return string.Join(Environment.NewLine+"\n---\n"+Environment.NewLine,parts);}
}
