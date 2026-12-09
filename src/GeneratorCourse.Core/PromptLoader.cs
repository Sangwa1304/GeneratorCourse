namespace GeneratorCourse.Core;
public sealed class PromptLoader(string directory) {
 private readonly string _directory=Path.GetFullPath(directory);
 public string Build(string file,IReadOnlyDictionary<string,string> values) {
  var path=Path.Combine(_directory,file); if(!File.Exists(path)) throw new FileNotFoundException("Prompt file not found",path);
  var prompt=File.ReadAllText(path); var contract=File.ReadAllText(Path.Combine(_directory,"CourseResponseContract.md"));
  prompt=prompt.Replace("{{CONTRACT}}",contract,StringComparison.Ordinal);
  foreach(var pair in values) prompt=prompt.Replace("{{"+pair.Key+"}}",pair.Value,StringComparison.Ordinal);
  return prompt;
 }
}
