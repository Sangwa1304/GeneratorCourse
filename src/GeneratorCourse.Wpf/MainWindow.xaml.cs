using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace GeneratorCourse.Wpf;

public partial class MainWindow : Window
{
    private readonly string _coursesRoot;
    private readonly ObservableCollection<CourseItem> _courses = [];
    private readonly ObservableCollection<ChapterItem> _chapters = [];
    private readonly DispatcherTimer _debounceTimer;
    private FileSystemWatcher? _watcher;

    public MainWindow()
    {
        InitializeComponent();

        _coursesRoot = FindCoursesRoot();
        Directory.CreateDirectory(_coursesRoot);

        CoursesList.ItemsSource = _courses;
        ChaptersList.ItemsSource = _chapters;

        _debounceTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _debounceTimer.Tick += (_, _) =>
        {
            _debounceTimer.Stop();
            RefreshAll();
        };

        StartWatching();
        RefreshAll();
    }

    private static string FindCoursesRoot()
    {
        var starts = new[] { Environment.CurrentDirectory, AppContext.BaseDirectory };
        foreach (var start in starts)
        {
            for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
            {
                var candidate = Path.Combine(directory.FullName, "data", "courses");
                if (Directory.Exists(candidate)
                    || File.Exists(Path.Combine(directory.FullName, "src", "GeneratorCourse.Engine", "GeneratorCourse.Engine.csproj"))
                    || File.Exists(Path.Combine(directory.FullName, "GeneratorCourse.Engine", "GeneratorCourse.Engine.csproj")))
                {
                    return candidate;
                }
            }
        }

        return Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "data", "courses"));
    }

    private void StartWatching()
    {
        _watcher?.Dispose();
        _watcher = new FileSystemWatcher(_coursesRoot)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.DirectoryName | NotifyFilters.Size,
            EnableRaisingEvents = true
        };

        _watcher.Changed += OnFilesChanged;
        _watcher.Created += OnFilesChanged;
        _watcher.Deleted += OnFilesChanged;
        _watcher.Renamed += OnFilesRenamed;
        _watcher.Error += OnWatcherError;
    }

    private void OnFilesChanged(object sender, FileSystemEventArgs e) => QueueRefresh();

    private void OnFilesRenamed(object sender, RenamedEventArgs e) => QueueRefresh();

    private void OnWatcherError(object sender, ErrorEventArgs e)
    {
        if (Dispatcher.HasShutdownStarted)
            return;

        Dispatcher.BeginInvoke(() =>
        {
            StartWatching();
            RefreshAll();
        });
    }

    private void QueueRefresh()
    {
        if (Dispatcher.HasShutdownStarted)
            return;

        Dispatcher.BeginInvoke(() =>
        {
            _debounceTimer.Stop();
            _debounceTimer.Start();
        }, DispatcherPriority.Background);
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e) => RefreshAll();

    private void RefreshAll()
    {
        RefreshCourses();
        RefreshSelectedCourse();
    }

    private void RefreshCourses()
    {
        var selectedPath = (CoursesList.SelectedItem as CourseItem)?.DirectoryPath;

        var found = Directory.Exists(_coursesRoot)
            ? Directory.GetDirectories(_coursesRoot)
                .Select(CreateCourseItem)
                .Where(item => item is not null)
                .Cast<CourseItem>()
                .OrderByDescending(item => item.LastWriteUtc)
                .ToArray()
            : [];

        _courses.Clear();
        foreach (var item in found)
            _courses.Add(item);

        CourseCountText.Text = _courses.Count.ToString();

        if (_courses.Count == 0)
        {
            _chapters.Clear();
            PlanText.Text = "Aucun plan disponible. Lance le moteur GeneratorCourse.Engine et génère un premier plan.";
            ContentText.Text = "Le contenu apparaîtra ici dès que les segments seront enregistrés.";
            ChapterText.Text = string.Empty;
            MetricsText.Text = string.Empty;
            OpenFolderButton.IsEnabled = false;
            StatusText.Text = $"Dossier surveillé : {_coursesRoot}";
            return;
        }

        OpenFolderButton.IsEnabled = true;
        var selection = _courses.FirstOrDefault(item => string.Equals(item.DirectoryPath, selectedPath, StringComparison.OrdinalIgnoreCase))
            ?? _courses[0];

        if (!ReferenceEquals(CoursesList.SelectedItem, selection))
            CoursesList.SelectedItem = selection;
    }

    private static CourseItem? CreateCourseItem(string directoryPath)
    {
        var planPath = Path.Combine(directoryPath, "plan.md");
        var coursePath = Path.Combine(directoryPath, "course.md");
        var chapterFiles = Directory.GetFiles(directoryPath, "chapter-*.md");

        var hasPlan = File.Exists(planPath);
        var hasCourse = File.Exists(coursePath);
        if (!hasPlan && !hasCourse && chapterFiles.Length == 0)
            return null;

        var slug = Path.GetFileName(directoryPath);
        var displayTitle = ExtractCourseTitle(coursePath) ?? slug;
        var statusLabel = hasCourse
            ? $"{chapterFiles.Length} chapitre(s)"
            : hasPlan
                ? "Plan prêt"
                : $"{chapterFiles.Length} chapitre(s)";

        var lastWriteUtc = GetLatestTimestampUtc(directoryPath, planPath, coursePath, chapterFiles);
        return new CourseItem(slug, displayTitle, statusLabel, directoryPath, lastWriteUtc);
    }

    private static string? ExtractCourseTitle(string coursePath)
    {
        var content = ReadFileShared(coursePath, string.Empty);
        if (string.IsNullOrWhiteSpace(content))
            return null;

        using var reader = new StringReader(content);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("# ", StringComparison.Ordinal))
            {
                var title = trimmed[2..].Trim();
                return string.IsNullOrWhiteSpace(title) ? null : title;
            }
        }

        return null;
    }

    private static DateTime GetLatestTimestampUtc(
        string directoryPath,
        string planPath,
        string coursePath,
        string[] chapterFiles)
    {
        var latest = Directory.GetLastWriteTimeUtc(directoryPath);

        if (File.Exists(planPath))
            latest = MaxUtc(latest, File.GetLastWriteTimeUtc(planPath));

        if (File.Exists(coursePath))
            latest = MaxUtc(latest, File.GetLastWriteTimeUtc(coursePath));

        foreach (var chapter in chapterFiles)
            latest = MaxUtc(latest, File.GetLastWriteTimeUtc(chapter));

        return latest;
    }

    private static DateTime MaxUtc(DateTime a, DateTime b) => a >= b ? a : b;

    private void CoursesList_SelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshSelectedCourse();

    private void RefreshSelectedCourse()
    {
        if (CoursesList.SelectedItem is not CourseItem selected)
            return;

        var planPath = Path.Combine(selected.DirectoryPath, "plan.md");
        var coursePath = Path.Combine(selected.DirectoryPath, "course.md");

        var newPlanText = ReadFileShared(planPath, "Plan non encore généré.");
        UpdateTextBoxPreservingScroll(PlanText, newPlanText, autoScroll: false);

        var newCourseText = ReadFileShared(coursePath, BuildChapterPreview(selected.DirectoryPath));
        UpdateTextBoxPreservingScroll(ContentText, newCourseText, AutoScrollCheckBox.IsChecked == true);

        RefreshChaptersList(selected.DirectoryPath);

        var wordCount = CountWords(newCourseText);
        MetricsText.Text = $"{wordCount:N0} mots • {newCourseText.Length:N0} caractères";
        StatusText.Text = $"Cours : {selected.DisplayTitle} — dernière mise à jour : {selected.LastWriteUtc.ToLocalTime():g}";
    }

    private void RefreshChaptersList(string courseDirectory)
    {
        var previousChapterPath = (ChaptersList.SelectedItem as ChapterItem)?.FilePath;
        var chapterFiles = Directory.Exists(courseDirectory)
            ? Directory.GetFiles(courseDirectory, "chapter-*.md").OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray()
            : [];

        _chapters.Clear();
        foreach (var file in chapterFiles)
        {
            var title = ExtractCourseTitle(file) ?? Path.GetFileNameWithoutExtension(file);
            _chapters.Add(new ChapterItem(title, file));
        }

        if (_chapters.Count == 0)
        {
            ChapterText.Text = "Aucun fichier chapter-*.md généré pour ce cours.";
            return;
        }

        var selectedChapter = _chapters.FirstOrDefault(c => string.Equals(c.FilePath, previousChapterPath, StringComparison.OrdinalIgnoreCase))
            ?? _chapters[^1];

        if (!ReferenceEquals(ChaptersList.SelectedItem, selectedChapter))
            ChaptersList.SelectedItem = selectedChapter;
        else
            RefreshSelectedChapter();
    }

    private void ChaptersList_SelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshSelectedChapter();

    private void RefreshSelectedChapter()
    {
        if (ChaptersList.SelectedItem is not ChapterItem chapter)
            return;

        var text = ReadFileShared(chapter.FilePath, "Impossible de lire le chapitre.");
        UpdateTextBoxPreservingScroll(ChapterText, text, AutoScrollCheckBox.IsChecked == true);
    }

    private static void UpdateTextBoxPreservingScroll(TextBox textBox, string newText, bool autoScroll)
    {
        if (string.Equals(textBox.Text, newText, StringComparison.Ordinal))
            return;

        var previousOffset = textBox.VerticalOffset;
        textBox.Text = newText;

        if (autoScroll)
            textBox.ScrollToEnd();
        else
            textBox.ScrollToVerticalOffset(previousOffset);
    }

    private static string BuildChapterPreview(string directory)
    {
        if (!Directory.Exists(directory))
            return "La génération des chapitres n'a pas encore commencé.";

        var files = Directory.GetFiles(directory, "chapter-*.md")
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return files.Length == 0
            ? "La génération des chapitres n'a pas encore commencé."
            : string.Join(Environment.NewLine + Environment.NewLine, files.Select(path => ReadFileShared(path, string.Empty)));
    }

    private static string ReadFileShared(string path, string fallback)
    {
        try
        {
            if (!File.Exists(path))
                return fallback;

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        catch (IOException)
        {
            return fallback;
        }
        catch (UnauthorizedAccessException)
        {
            return fallback;
        }
    }

    private static int CountWords(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return 0;

        var count = 0;
        var inWord = false;
        foreach (var ch in text)
        {
            if (char.IsLetterOrDigit(ch))
            {
                if (!inWord)
                {
                    count++;
                    inWord = true;
                }
            }
            else
            {
                inWord = false;
            }
        }

        return count;
    }

    private void WordWrapCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        var wrap = WordWrapCheckBox.IsChecked == true ? TextWrapping.Wrap : TextWrapping.NoWrap;
        if (PlanText is not null) PlanText.TextWrapping = wrap;
        if (ContentText is not null) ContentText.TextWrapping = wrap;
        if (ChapterText is not null) ChapterText.TextWrapping = wrap;
    }

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
    {
        if (CoursesList.SelectedItem is not CourseItem selected || !Directory.Exists(selected.DirectoryPath))
            return;

        Process.Start(new ProcessStartInfo
        {
            FileName = selected.DirectoryPath,
            UseShellExecute = true
        });
    }

    private void CopyMarkdownButton_Click(object sender, RoutedEventArgs e)
    {
        var activeText = MainTabs.SelectedIndex switch
        {
            0 => PlanText.Text,
            1 => ContentText.Text,
            2 => ChapterText.Text,
            _ => ContentText.Text
        };

        if (!string.IsNullOrWhiteSpace(activeText))
        {
            Clipboard.SetText(activeText);
            StatusText.Text = "Contenu Markdown copié dans le presse-papiers.";
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _debounceTimer.Stop();
        _watcher?.Dispose();
        base.OnClosed(e);
    }

    private sealed record CourseItem(
        string Slug,
        string DisplayTitle,
        string Subtitle,
        string DirectoryPath,
        DateTime LastWriteUtc);

    private sealed record ChapterItem(string Title, string FilePath);
}