using System.IO.Compression;
using System.Text;

namespace CSLittleHelper.Tests;

public class CaseFileBundleTests
{
    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [InlineData("line1\nline2", "\"line1\nline2\"")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void CsvEscape_QuotesOnlyWhenNeeded(string? input, string expected)
    {
        CaseFileCsv.Escape(input).Should().Be(expected);
    }

    [Fact]
    public void CsvBuild_WritesHeaderAndEscapedRows()
    {
        var csv = CaseFileCsv.Build(
            ["Name", "CommandLine"],
            [
                ["App One", "\"C:\\Program Files\\App\\app.exe\" /quiet"],
                ["App, Two", "line1\nline2"],
            ]);

        var lines = csv.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        lines.Should().HaveCount(3);
        lines[0].Should().Be("Name,CommandLine");
        lines[1].Should().Be("App One,\"\"\"C:\\Program Files\\App\\app.exe\"\" /quiet\"");
        lines[2].Should().Be("\"App, Two\",\"line1\nline2\"");
    }

    [Fact]
    public void WriteZip_PreservesFolderLayoutAndContent()
    {
        var directory = Path.Combine(Path.GetTempPath(), "cslh-casefile-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var zipPath = Path.Combine(directory, "bundle.zip");
            var files = new List<CaseFileFile>
            {
                new("Summary", "summary.txt", 0, "hello summary"),
                new("Client logs", "logs/CcmExec.log", 2, "line one\nline two"),
                new("Device snapshot", "device-info.csv", 1, "Field,Value\nOS,Windows"),
            };

            CaseFileArchive.WriteZip(zipPath, "pc01-casefile-20261217-130000", files);

            File.Exists(zipPath).Should().BeTrue();
            using var archive = ZipFile.OpenRead(zipPath);
            archive.Entries.Select(entry => entry.FullName).Should().BeEquivalentTo(
            [
                "pc01-casefile-20261217-130000/summary.txt",
                "pc01-casefile-20261217-130000/logs/CcmExec.log",
                "pc01-casefile-20261217-130000/device-info.csv",
            ]);

            var logEntry = archive.GetEntry("pc01-casefile-20261217-130000/logs/CcmExec.log")!;
            using var reader = new StreamReader(logEntry.Open(), Encoding.UTF8);
            reader.ReadToEnd().Should().Be("line one\nline two");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void KeyLogs_AreUniqueValidLogNames()
    {
        CaseFileBundleService.KeyLogs.Should().OnlyHaveUniqueItems();
        var allValid = CaseFileBundleService.KeyLogs.All(name =>
            name.EndsWith(".log", StringComparison.OrdinalIgnoreCase) &&
            name.All(character => char.IsLetterOrDigit(character) || character is '.' or '_' or '-'));
        allValid.Should().BeTrue();
    }
}
