using System.Text.Json;
using GeneratorCourse.Core;
var options=new AppOptions();
if(File.Exists("appsettings.json"))options=JsonSerializer.Deserialize<AppOptions>(File.ReadAllText("appsettings.json"),new(){PropertyNameCaseInsensitive=true})??options;
string? Env(string key)=>Environment.GetEnvironmentVariable("COURSEGEN_"+key);
if(Env("TOOLBAZ_URL") is {} url)options.ToolBaz.Url=url;
if(Env("TOOLBAZ_HEADLESS") is {} head&&bool.TryParse(head,out var h))options.ToolBaz.Headless=h;
if(Env("TOOLBAZ_TIMEOUTSECONDS") is {} timeout&&int.TryParse(timeout,out var t))options.ToolBaz.TimeoutSeconds=t;
if(Env("GENERATION_COURSESDIRECTORY") is {} courses)options.Generation.CoursesDirectory=courses;
if(Env("PDF_PANDOCPATH") is {} pandoc)options.Pdf.PandocPath=pandoc;
string? Arg(string[] a,string k){var i=Array.IndexOf(a,k);return i>=0&&i+1<a.Length?a[i+1]:null;}
void Usage()=>Console.WriteLine("Commands:\n  plan --topic \"...\" [--audience \"...\"] [--level \"...\"] [--depth \"...\"]\n  validate --course <id>\n  generate --course <id>");
var repo=new CourseRepository(options.Generation.CoursesDirectory);
var prompts=new PromptLoader(options.Generation.PromptsDirectory);
await using var tool=new ToolBazClient(options.ToolBaz);
var engine=new CourseGenerator(tool,repo,prompts,new CourseResponseParser(),options.Generation,new PdfExporter(options.Pdf));
try {
 switch(args.FirstOrDefault()?.ToLowerInvariant()) {
  case "plan": {
   var topic=Arg(args,"--topic");if(string.IsNullOrWhiteSpace(topic)){Usage();return;}
   var id=await engine.CreatePlanAsync(topic,Arg(args,"--audience")??"Adult learners",Arg(args,"--level")??"Beginner to intermediate",Arg(args,"--depth")??"Detailed");
   Console.WriteLine($"Plan saved. Course id: {id}\nReview: {repo.PlanPath(id)}\nValidate: dotnet run --project src/GeneratorCourse.Cli -- validate --course {id}");break;
  }
  case "validate": {
   var id=Arg(args,"--course");if(string.IsNullOrWhiteSpace(id)){Usage();return;}
   Console.WriteLine(File.ReadAllText(repo.PlanPath(id)));Console.Write("Validate plan and start automatic generation? (yes/no): ");
   if(!string.Equals(Console.ReadLine(),"yes",StringComparison.OrdinalIgnoreCase)){Console.WriteLine("Not validated. Edit plan.md and retry.");return;}
   await engine.ValidatePlanAsync(id);await engine.GenerateCourseAsync(id);Console.WriteLine($"PDF: {Path.Combine(repo.CoursePath(id),"Output","course.pdf")}");break;
  }
  case "generate": {
   var id=Arg(args,"--course");if(string.IsNullOrWhiteSpace(id)){Usage();return;}await engine.GenerateCourseAsync(id);Console.WriteLine("Generation finished.");break;
  }
  default:Usage();break;
 }
} catch(Exception ex){Console.Error.WriteLine("ERROR: "+ex.Message);Environment.ExitCode=1;}
