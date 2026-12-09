namespace GeneratorCourse.Engine.Models;

public sealed class CourseGenerationResponse
{
    public string Status { get; set; } = "";
    public int Chapter { get; set; }
    public int Segment { get; set; }
    public string Title { get; set; } = "";
    public string Content { get; set; } = "";
}
