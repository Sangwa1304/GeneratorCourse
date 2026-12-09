using System.Diagnostics;
namespace GeneratorCourse.Core;
public sealed class PdfExporter(PdfOptions options) {
 public async Task<string> ExportAsync(string markdown,string outputPath,CancellationToken ct=default) {
  if(!options.Enabled)throw new InvalidOperationException("PDF export is disabled.");
  var full=Path.GetFullPath(outputPath);Directory.CreateDirectory(Path.GetDirectoryName(full)!);
  var md=Path.ChangeExtension(full,".md");await File.WriteAllTextAsync(md,markdown,ct);
  var psi=new ProcessStartInfo{FileName=options.PandocPath,UseShellExecute=false,RedirectStandardError=true,RedirectStandardOutput=true,CreateNoWindow=true};
  foreach(var arg in new[]{md,"-o",full})psi.ArgumentList.Add(arg);
  using var p=Process.Start(psi)??throw new InvalidOperationException("Could not start Pandoc.");
  var err=p.StandardError.ReadToEndAsync(ct);var output=p.StandardOutput.ReadToEndAsync(ct);await p.WaitForExitAsync(ct);
  var e=await err;var o=await output;if(p.ExitCode!=0)throw new InvalidOperationException($"Pandoc exited {p.ExitCode}: {e} {o}".Trim());return full;
 }
}
