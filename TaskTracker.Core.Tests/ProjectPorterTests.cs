using System.Text;
using TaskTracker.Core.Models;
using TaskTracker.Core.Services;

namespace TaskTracker.Core.Tests;

public class ProjectPorterTests : IDisposable
{
    private readonly string _dir;

    public ProjectPorterTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "tasktracker-porter-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static ProjectModel SampleProject()
    {
        var project = new ProjectModel { Name = "Alpha", Description = "d" };
        foreach (var c in BoardColumnDefaults.NewProjectColumns())
            project.Columns.Add(c);
        var task = new TaskModel { Title = "T, with \"quotes\"", Priority = TaskPriority.High, DueDate = new DateTime(2026, 8, 1) };
        task.Labels.Add("a");
        task.Labels.Add("b");
        task.SubTasks.Add(new SubTaskModel { Title = "s1" });
        project.MoveTaskToColumn(task, project.Columns[1]);
        project.Tasks.Add(task);
        return project;
    }

    [Fact]
    public void JsonExportImport_RoundTrips_WithFreshIdsAndRemappedColumns()
    {
        var original = SampleProject();
        var path = Path.Combine(_dir, "export.json");
        ProjectPorter.ExportJson(new[] { original }, path);

        var imported = ProjectPorter.ImportJson(path, new[] { original });

        var copy = Assert.Single(imported);
        Assert.Equal("Alpha (2)", copy.Name);                 // deduped against existing
        Assert.NotEqual(original.Id, copy.Id);
        Assert.NotEqual(original.Tasks[0].Id, copy.Tasks[0].Id);
        Assert.NotEqual(original.Columns[1].Id, copy.Columns[1].Id);
        // The task still points at the copy's "In Progress" column.
        Assert.Equal(copy.Columns[1].Id, copy.Tasks[0].ColumnId);
        Assert.Equal("T, with \"quotes\"", copy.Tasks[0].Title);
        Assert.Single(copy.Tasks[0].SubTasks);
        Assert.NotEqual(original.Tasks[0].SubTasks[0].Id, copy.Tasks[0].SubTasks[0].Id);
    }

    [Fact]
    public void ImportIntoEmptyStore_KeepsName()
    {
        var path = Path.Combine(_dir, "export.json");
        ProjectPorter.ExportJson(new[] { SampleProject() }, path);

        var imported = ProjectPorter.ImportJson(path, Array.Empty<ProjectModel>());

        Assert.Equal("Alpha", imported[0].Name);
    }

    [Fact]
    public void CsvExport_QuotesSpecialCharacters()
    {
        var path = Path.Combine(_dir, "export.csv");
        ProjectPorter.ExportCsv(new[] { SampleProject() }, path);

        var lines = File.ReadAllLines(path);
        Assert.StartsWith("Project,Title,", lines[0]);
        Assert.Contains("\"T, with \"\"quotes\"\"\"", lines[1]);
        Assert.Contains("In Progress", lines[1]);
        Assert.Contains("a;b", lines[1]);
        Assert.Contains("High", lines[1]);
        Assert.Contains("2026-08-01", lines[1]);
    }

    [Fact]
    public void Import_NeverReusesAName_FromTheStoreOrFromTheSameFile()
    {
        var path = Path.Combine(_dir, "export.json");
        ProjectPorter.ExportJson(new[] { SampleProject(), SampleProject() }, path);
        var existing = new[] { new ProjectModel { Name = "Alpha" }, new ProjectModel { Name = "Alpha (2)" } };

        var imported = ProjectPorter.ImportJson(path, existing);

        Assert.Equal(new[] { "Alpha (3)", "Alpha (4)" }, imported.Select(p => p.Name));
    }

    [Fact]
    public void CsvExport_PutsEachTasksStateUnderItsHeader()
    {
        // Read by header name, as a spreadsheet would, so adding a column is not a failure
        // but a value landing empty, wrong or in the wrong cell is.
        var project = new ProjectModel { Name = "Alpha" };
        foreach (var c in BoardColumnDefaults.NewProjectColumns())
            project.Columns.Add(c);
        var done = new TaskModel
        {
            Title = "shipped",
            Description = "one, two", // a lone comma still has to be quoted
            IsDone = true,
            CreatedAtUtc = new DateTime(2026, 3, 1, 9, 30, 0, DateTimeKind.Utc),
            CompletedAtUtc = new DateTime(2026, 3, 2, 17, 0, 0, DateTimeKind.Utc),
            TrackedSeconds = 1200,
            SortOrder = 2.5,
            GitHubIssueNumber = 42,
        };
        done.SubTasks.Add(new SubTaskModel { Title = "s1", IsDone = true });
        done.SubTasks.Add(new SubTaskModel { Title = "s2" });
        project.Tasks.Add(done);
        project.Tasks.Add(new TaskModel { Title = "pending" });
        var path = Path.Combine(_dir, "export.csv");

        ProjectPorter.ExportCsv(new[] { project }, path);

        var lines = File.ReadAllLines(path);
        var header = SplitCsvLine(lines[0]);
        string Cell(int row, string name)
        {
            var index = header.IndexOf(name);
            Assert.True(index >= 0, $"{name} column is missing from the CSV header.");
            var fields = SplitCsvLine(lines[row]);
            Assert.Equal(header.Count, fields.Count);
            return fields[index];
        }

        Assert.Equal("one, two", Cell(1, "Description"));
        Assert.Equal("true", Cell(1, "Done"));
        Assert.Equal("2026-03-01T09:30:00.0000000Z", Cell(1, "CreatedAtUtc"));
        Assert.Equal("2026-03-02T17:00:00.0000000Z", Cell(1, "CompletedAtUtc"));
        Assert.Equal("0.33", Cell(1, "TrackedHours"));
        Assert.Equal("[x] s1;[ ] s2", Cell(1, "SubTasks"));
        Assert.Equal("2.5", Cell(1, "SortOrder"));
        Assert.Equal("42", Cell(1, "GitHubIssue"));

        Assert.Equal("false", Cell(2, "Done"));
        Assert.Equal("", Cell(2, "DueDate"));
        Assert.Equal("", Cell(2, "CompletedAtUtc"));
        Assert.Equal("", Cell(2, "SortOrder"));
        Assert.Equal("", Cell(2, "GitHubIssue"));
    }

    private static List<string> SplitCsvLine(string line)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted && c == '"' && i + 1 < line.Length && line[i + 1] == '"')
            {
                field.Append('"');
                i++;
            }
            else if (c == '"')
                quoted = !quoted;
            else if (c == ',' && !quoted)
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else
                field.Append(c);
        }
        fields.Add(field.ToString());
        return fields;
    }
}
