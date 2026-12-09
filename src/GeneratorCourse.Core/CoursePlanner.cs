using System.Text.RegularExpressions;
namespace GeneratorCourse.Core;
public static class CoursePlanner {
 private static readonly Regex Heading=new(@"(?m)^##\\s+(?:Chapitre|Chapter)\\s+(\\d+)\\s*[—–:-]\\s*(.+?)\\s*$",RegexOptions.IgnoreCase);
 public static List<CourseChapter> Extract(string plan){var ms=Heading.Matches(plan);var list=new List<CourseChapter>();for(int i=0;i<ms.Count;i++){var m=ms[i];var end=i+1<ms.Count?ms[i+1].Index:plan.Length;list.Add(new(int.Parse(m.Groups[1].Value),m.Value.TrimStart('#',' '),plan[(m.Index+m.Length)..end].Trim()));}if(list.Count==0)throw new InvalidDataException("No chapters found. Use headings '## Chapitre N — Title'.");if(!list.Select(x=>x.Number).SequenceEqual(Enumerable.Range(1,list.Count)))throw new InvalidDataException("Chapter numbers must be consecutive from 1.");return list;}
}
