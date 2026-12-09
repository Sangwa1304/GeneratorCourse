namespace GeneratorCourse.Core;
public sealed class CourseGenerator(ToolBazClient tool,CourseRepository repo,PromptLoader prompts,CourseResponseParser parser,GenerationOptions options,PdfExporter pdf) {
 public async Task<string> CreatePlanAsync(string topic,string audience="Adult learners",string level="Beginner to intermediate",string depth="Detailed",CancellationToken ct=default) {
  var id=$"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}";
  var prompt=prompts.Build("GenerateCoursePlan.md",new Dictionary<string,string>{{"TOPIC",topic},{"AUDIENCE",audience},{"LEVEL",level},{"DEPTH",depth}});
  var response=parser.Parse(await tool.GenerateAsync(prompt,ct));if(response.Status!="PLAN_READY")throw new InvalidDataException("Expected PLAN_READY.");
  var chapters=CoursePlanner.Extract(response.Content);var state=new CourseState{Id=id,Topic=topic,Title=response.Title,Chapters=chapters,Status="AwaitingPlanValidation"};
  await repo.SavePlanAsync(id,response.Content,ct);await repo.SaveStateAsync(state,ct);return id;
 }
 public async Task ValidatePlanAsync(string id,CancellationToken ct=default){var s=await repo.LoadStateAsync(id,ct);if(s.Status!="AwaitingPlanValidation")throw new InvalidOperationException("Course is not awaiting plan validation.");var editedPlan=await File.ReadAllTextAsync(repo.PlanPath(id),ct);s.Chapters=CoursePlanner.Extract(editedPlan);s.PlanValidated=true;s.Status="Generating";await repo.SaveStateAsync(s,ct);}
 public async Task GenerateCourseAsync(string id,CancellationToken ct=default) {
  var state=await repo.LoadStateAsync(id,ct);if(!state.PlanValidated)throw new InvalidOperationException("Validate plan.md before generation.");if(state.Status=="Completed"){Console.WriteLine("Already completed.");return;}
  state.Status="Generating";await repo.SaveStateAsync(state,ct);
  foreach(var chapter in state.Chapters.OrderBy(c=>c.Number)) {
   if(chapter.Number<state.CurrentChapter)continue;
   if(repo.IsChapterComplete(id,chapter.Number)){state.CurrentChapter=chapter.Number+1;state.NextSegment=1;await repo.SaveStateAsync(state,ct);continue;}
   var previous=repo.LoadSegments(id,chapter.Number);var dir=repo.SegmentDir(id,chapter.Number);
   var segment=Directory.Exists(dir)?Directory.GetFiles(dir,"*.md").Length+1:1;
   if(chapter.Number==state.CurrentChapter)segment=Math.Max(segment,state.NextSegment);
   bool complete=false;
   while(!complete) {
    if(segment>options.MaxSegmentsPerChapter)throw new InvalidOperationException($"Chapter {chapter.Number} exceeded segment limit.");
    var plan=File.ReadAllText(repo.PlanPath(id));var context=previous.Length>options.MaxOutputCharacters?previous[^options.MaxOutputCharacters..]:previous;
    var values=new Dictionary<string,string>{{"PLAN",plan},{"CHAPTER_NUMBER",chapter.Number.ToString()},{"CHAPTER_HEADING",chapter.Heading},{"CHAPTER_OUTLINE",chapter.Outline},{"PREVIOUS_CONTENT",context},{"SEGMENT_NUMBER",segment.ToString()}};
    var prompt=prompts.Build(segment==1?"GenerateChapter.md":"ContinueChapter.md",values);
    var response=parser.Parse(await tool.GenerateAsync(prompt,ct));
    if(response.Chapter!=chapter.Number||response.Segment!=segment)throw new InvalidDataException($"Expected chapter/segment {chapter.Number}/{segment}, received {response.Chapter}/{response.Segment}.");
    if(response.Status=="PLAN_READY")throw new InvalidDataException("Unexpected PLAN_READY.");
    await repo.SaveSegmentAsync(id,chapter.Number,segment,response.Content,response.Status=="CHAPTER_COMPLETE",ct);
    previous=string.IsNullOrEmpty(previous)?response.Content:previous+Environment.NewLine+Environment.NewLine+response.Content;
    complete=response.Status=="CHAPTER_COMPLETE";segment++;state.CurrentChapter=chapter.Number;state.NextSegment=segment;await repo.SaveStateAsync(state,ct);
   }
   state.CurrentChapter=chapter.Number+1;state.NextSegment=1;await repo.SaveStateAsync(state,ct);
  }
  var markdown=repo.Assemble(state);var output=Path.Combine(repo.CoursePath(id),"Output");Directory.CreateDirectory(output);
  await File.WriteAllTextAsync(Path.Combine(output,"course.md"),markdown,ct);
  try{await pdf.ExportAsync(markdown,Path.Combine(output,"course.pdf"),ct);}
  catch(Exception ex){state.Status="MarkdownReadyPdfFailed";await repo.SaveStateAsync(state,ct);throw new InvalidOperationException("Markdown assembled; PDF export failed: "+ex.Message,ex);}
  state.Status="Completed";await repo.SaveStateAsync(state,ct);
 }
}
