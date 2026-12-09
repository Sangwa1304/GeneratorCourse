using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace GeneratorCourse.Wpf;

public partial class MainWindow : Window
{
    private readonly string _coursesRoot;
    private readonly ObservableCollection<CourseItem> _courses = [];
    private FileSystemWatcher? _watcher;
    private bool _refreshQueued;

    public MainWindow()
    {
        InitializeComponent();
        _coursesRoot = FindCoursesRoot();
        CoursesList.ItemsSource = _courses;
        Directory.CreateDirectory(_coursesRoot);
        StartWatching();
        RefreshCourses();
        StatusText.Text = $"Dossier surveillé : {_coursesRoot}";
    }

    private static string FindCoursesRoot()
    {
        var starts = new[] { Environment.CurrentDirectory, AppContext.BaseDirectory };
        foreach (var start in starts)
        {
            for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
            {
                var candidate = Path.Combine(directory.FullName, "data", "courses");
                if (Directory.Exists(candidate) || File.Exists(Path.Combine(directory.FullName, "src", "Jarvis.Host", "Jarvis.Host.csproj")))
                    return candidate;
            }
        }

        return Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "data", "courses"));
    }

    private void StartWatching()
    {
        _watcher = new FileSystemWatcher(_coursesRoot)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.DirectoryName,
            EnableRaisingEvents = true
        };
        _watcher.Changed += OnFilesChanged;
        _watcher.Created += OnFilesChanged;
        _watcher.Deleted += OnFilesChanged;
        _watcher.Renamed += OnFilesRenamed;
    }

    private void OnFilesChanged(object sender, FileSystemEventArgs e) => QueueRefresh();
    private void OnFilesRenamed(object sender, RenamedEventArgs e) => QueueRefresh();

    private void QueueRefresh()
    {
        if (_refreshQueued || Dispatcher.HasShutdownStarted)
            return;

        _refreshQueued = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _refreshQueued = false;
            RefreshCourses();
            RefreshSelectedCourse();
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        RefreshCourses();
        RefreshSelectedCourse();
    }

    private void RefreshCourses()
    {
        var selectedPath = (CoursesList.SelectedItem as CourseItem)?.DirectoryPath;
        var found = Directory.Exists(_coursesRoot)
            ? Directory.GetDirectories(_coursesRoot)
                .Where(path => File.Exists(Path.Combine(path, "plan.md")) ||
                               File.Exists(Path.Combine(path, "course.md")) ||
                               Directory.GetFiles(path, "chapter-*.md").Length > 0)
                .Select(path => new CourseItem(Path.GetFileName(path), path))
                .OrderByDescending(item => Directory.GetLastWriteTimeUtc(item.DirectoryPath))
                .ToArray()
            : [];

        _courses.Clear();
        foreach (var item in found)
            _courses.Add(item);

        if (_courses.Count == 0)
        {
            PlanText.Text = "Aucun plan disponible. Lance GeneratorCourse.Host et génère un premier plan.";
            ContentText.Text = "Le contenu apparaîtra ici dès que les segments seront enregistrés.";
            return;
        }

        var selection = _courses.FirstOrDefault(item => item.DirectoryPath == selectedPath) ?? _courses[0];
        CoursesList.SelectedItem = selection;
    }

    private void CoursesList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        RefreshSelectedCourse();

    private void RefreshSelectedCourse()
    {
        if (CoursesList.SelectedItem is not CourseItem selected)
            return;

        var planPath = Path.Combine(selected.DirectoryPath, "plan.md");
        var coursePath = Path.Combine(selected.DirectoryPath, "course.md");
        PlanText.Text = ReadFile(planPath, "Plan non encore généré.");
        ContentText.Text = ReadFile(coursePath, BuildChapterPreview(selected.DirectoryPath));
        StatusText.Text = $"Cours : {selected.Title} — dernière modification : {Directory.GetLastWriteTime(selected.DirectoryPath):g}";
    }

    private static string BuildChapterPreview(string directory)
    {
        var files = Directory.GetFiles(directory, "chapter-*.md").OrderBy(path => path).ToArray();
        return files.Length == 0
            ? "La génération des chapitres n'a pas encore commencé."
            : string.Join(Environment.NewLine + Environment.NewLine,
                files.Select(path => ReadFile(path, string.Empty)));
    }

    private static string ReadFile(string path, string fallback)
    {
        try { return File.Exists(path) ? File.ReadAllText(path) : fallback; }
        catch (IOException) { return fallback; }
    }

    protected override void OnClosed(EventArgs e)
    {
        _watcher?.Dispose();
        base.OnClosed(e);
    }

    private sealed record CourseItem(string Title, string DirectoryPath);
}
