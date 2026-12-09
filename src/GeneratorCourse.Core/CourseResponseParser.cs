using System.Text.RegularExpressions;
namespace GeneratorCourse.Core;
public sealed class CourseResponseParser {
 private static readonly Regex Header=new(@"(?m)^#\\s*@0\\s+COURSE GENERATION RESPONSE\\s*:\\s*$",RegexOptions.IgnoreCase|RegexOptions.Compiled);
 private static readonly Regex Marker=new(@"(?im)^[ \\t]*(?:#+[ \\t]*)?(?<marker>@0\\.\\d+)(?:[ \\t]+|:)[^\\r\\n]*(?:\\r?\\n|$)",RegexOptions.Compiled);
 public ParsedResponse Parse(string markdown) {
  if(string.IsNullOrWhiteSpace(markdown)) throw new InvalidDataException("ToolBaz returned an empty response.");
  var text=markdown.Replace("\\r\\n","\\n").Trim(); var h=Header.Match(text);
  if(!h.Success||h.Index!=0) throw new InvalidDataException("Response must start with '# @0 COURSE GENERATION RESPONSE :'.");
  var matches=Marker.Matches(text); var sections=new Dictionary<string,string>();
  for(int i=0;i<matches.Count;i++){var m=matches[i];var end=i+1<matches.Count?matches[i+1].Index:text.Length;sections[m.Groups["marker"].Value]=text[(m.Index+m.Length)..end].Trim();}
  foreach(var key in new[]{"@0.1","@0.2","@0.3","@0.4","@0.5"}) if(!sections.ContainsKey(key)) throw new InvalidDataException("Missing required marker "+key);
  var status=sections["@0.1"].ToUpperInvariant();
  if(status is not ("PLAN_READY" or "CHAPTER_CONTINUES" or "CHAPTER_COMPLETE")) throw new InvalidDataException("Unsupported status: "+status);
  if(!int.TryParse(sections["@0.2"],out var chapter)||chapter<0) throw new InvalidDataException("Invalid chapter number.");
  if(!int.TryParse(sections["@0.3"],out var segment)||segment<0) throw new InvalidDataException("Invalid segment number.");
  var title=sections["@0.4"];var content=sections["@0.5"];
  if(string.IsNullOrWhiteSpace(title)||string.IsNullOrWhiteSpace(content)) throw new InvalidDataException("Title and Content cannot be empty.");
  if(status=="PLAN_READY"&&(chapter!=0||segment!=0)) throw new InvalidDataException("PLAN_READY requires chapter=0 and segment=0.");
  if(status!="PLAN_READY"&&(chapter<1||segment<1)) throw new InvalidDataException("Chapter responses require positive chapter and segment numbers.");
  return new(status,chapter,segment,title,content);
 }
}
