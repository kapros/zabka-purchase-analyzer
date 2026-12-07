namespace ZabkaPurchaseAnalyzer.Core.Tests.Archiving;

using System.Globalization;
using System.Text;
using ZabkaPurchaseAnalyzer.Core.Archiving;
using ZabkaPurchaseAnalyzer.Core.Errors;
using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;

/// <summary>
/// Unit and property tests for <see cref="ReceiptArchiver"/> covering Requirements 1.1 - 1.5.
/// </summary>
public class ReceiptArchiverTests : IDisposable
{
    private readonly List<string> _tempDirectories = new();

    public void Dispose()
    {
        foreach (var directory in _tempDirectories)
        {
            DeleteDirectory(directory);
        }

        _tempDirectories.Clear();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void Archive_WhenSourceFileExists_ShouldCopyFileIntoArchiveFolder()
    {
        // Arrange
        var root = CreateTempDirectory();
        var sourcePath = WriteSourceFile(root, "receipt contents");
        var archiver = new ReceiptArchiver(Path.Combine(root, "archive"));
        var timestamp = new DateTimeOffset(2026, 12, 6, 11, 2, 21, TimeSpan.Zero);

        // Act
        var result = archiver.Archive(sourcePath, timestamp);

        // Assert
        result.IsOk.Should().BeTrue($"archive should succeed, but got: {result.Error?.Description}");
        var archived = result.Ok!;
        archived.OriginalPath.Should().Be(sourcePath);
        archived.ArchivedPath.Should().Be(archiver.GetArchivePath(timestamp));
        File.Exists(archived.ArchivedPath).Should().BeTrue();
    }

    [Fact]
    public void Archive_WhenArchiveFolderDoesNotExist_ShouldCreateIt()
    {
        // Arrange
        var root = CreateTempDirectory();
        var archiveFolder = Path.Combine(root, "nested", "archive");
        var sourcePath = WriteSourceFile(root, "receipt contents");
        var timestamp = new DateTimeOffset(2026, 12, 6, 11, 2, 21, TimeSpan.Zero);

        Directory.Exists(archiveFolder).Should().BeFalse();

        // Act
        var archiver = new ReceiptArchiver(archiveFolder);
        var result = archiver.Archive(sourcePath, timestamp);

        // Assert
        Directory.Exists(archiveFolder).Should().BeTrue();
        result.IsOk.Should().BeTrue();
    }

    [Fact]
    public void Archive_WhenAlreadyArchived_ShouldSkipCopyAndReuseExistingFile()
    {
        // Arrange
        var root = CreateTempDirectory();
        var sourcePath = WriteSourceFile(root, "original contents");
        var archiveFolder = Path.Combine(root, "archive");
        var archiver = new ReceiptArchiver(archiveFolder);
        var timestamp = new DateTimeOffset(2026, 12, 6, 11, 2, 21, TimeSpan.Zero);

        var first = archiver.Archive(sourcePath, timestamp);
        first.IsOk.Should().BeTrue();

        // Overwrite the archived file to prove a second archive does not copy over it.
        File.WriteAllText(first.Ok!.ArchivedPath, "already archived contents");

        // Act
        var second = archiver.Archive(sourcePath, timestamp);

        // Assert
        second.IsOk.Should().BeTrue();
        second.Ok!.ArchivedPath.Should().Be(first.Ok!.ArchivedPath);
        File.ReadAllText(second.Ok!.ArchivedPath).Should().Be("already archived contents");
    }

    [Fact]
    public void Archive_ShouldPreserveExactByteContent()
    {
        // Arrange
        var root = CreateTempDirectory();
        var sourcePath = WriteSourceFileBytes(root, [0x00, 0xFF, 0x10, 0x7F, 0x80, 0x01]);
        var archiver = new ReceiptArchiver(Path.Combine(root, "archive"));
        var timestamp = new DateTimeOffset(2026, 12, 6, 11, 2, 21, TimeSpan.Zero);

        // Act
        var result = archiver.Archive(sourcePath, timestamp);

        // Assert
        result.IsOk.Should().BeTrue();
        File.ReadAllBytes(result.Ok!.ArchivedPath).Should().Equal(0x00, 0xFF, 0x10, 0x7F, 0x80, 0x01);
    }

    [Fact]
    public void Archive_WithMissingSourceFile_ShouldReturnArchiveError()
    {
        // Arrange
        var root = CreateTempDirectory();
        var archiver = new ReceiptArchiver(Path.Combine(root, "archive"));
        var missingPath = Path.Combine(root, "does-not-exist.json");

        // Act
        var result = archiver.Archive(missingPath, new DateTimeOffset(2026, 12, 6, 11, 2, 21, TimeSpan.Zero));

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ArchiveError>();
        result.Error!.Description.Should().Contain("not found");
    }

    [Fact]
    public void Archive_WithEmptySourcePath_ShouldReturnArchiveError()
    {
        // Arrange
        var root = CreateTempDirectory();
        var archiver = new ReceiptArchiver(Path.Combine(root, "archive"));

        // Act
        var result = archiver.Archive(string.Empty, new DateTimeOffset(2026, 12, 6, 11, 2, 21, TimeSpan.Zero));

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ArchiveError>();
    }

    [Fact]
    public void Constructor_WithEmptyFolderPath_ShouldThrow()
    {
        // Act
        var act = () => new ReceiptArchiver(string.Empty);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Exists_WhenReceiptArchived_ShouldReturnTrue()
    {
        // Arrange
        var root = CreateTempDirectory();
        var sourcePath = WriteSourceFile(root, "receipt contents");
        var archiver = new ReceiptArchiver(Path.Combine(root, "archive"));
        var timestamp = new DateTimeOffset(2026, 12, 6, 11, 2, 21, TimeSpan.Zero);

        archiver.Exists(timestamp).Should().BeFalse();

        // Act
        archiver.Archive(sourcePath, timestamp);

        // Assert
        archiver.Exists(timestamp).Should().BeTrue();
    }

    [Fact]
    public void GetArchivePath_ShouldEncodeWarsawLocalTimeAsUnixTimestamp()
    {
        // Arrange
        var root = CreateTempDirectory();
        var archiver = new ReceiptArchiver(Path.Combine(root, "archive"));

        // 2026-12-06T11:02:21Z is 12:02:21 in Warsaw (CET, UTC+1).
        var timestamp = new DateTimeOffset(2026, 12, 6, 11, 2, 21, TimeSpan.Zero);

        // Act
        var archivePath = archiver.GetArchivePath(timestamp);

        // Assert
        Path.GetFileName(archivePath).Should().Be("1796558541.json");
    }

    [Fact]
    public void GetArchivePath_WithSameInstantInDifferentOffsets_ShouldBeIdentical()
    {
        // Arrange
        var root = CreateTempDirectory();
        var archiver = new ReceiptArchiver(Path.Combine(root, "archive"));
        var utc = new DateTimeOffset(2026, 12, 6, 11, 2, 21, TimeSpan.Zero);
        var sameInstantElsewhere = utc.ToOffset(TimeSpan.FromHours(8));

        // Act
        var utcPath = archiver.GetArchivePath(utc);
        var shiftedPath = archiver.GetArchivePath(sameInstantElsewhere);

        // Assert
        shiftedPath.Should().Be(utcPath);
    }

    [Theory]
    [InlineData("2026-03-29T00:59:59Z")] // Just before the spring-forward transition.
    [InlineData("2026-03-29T01:00:00Z")] // First instant of CEST.
    [InlineData("2026-10-25T00:59:59Z")] // Just before the fall-back transition.
    [InlineData("2026-10-25T01:00:00Z")] // First instant of CET again.
    [InlineData("2026-06-15T12:00:00Z")] // Summer (CEST).
    [InlineData("2026-01-15T12:00:00Z")] // Winter (CET).
    public void Property1_TimestampRoundTrip_ShouldBeConsistentAcrossDstTransitions(string iso)
    {
        // Arrange
        var timestamp = DateTimeOffset.Parse(iso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

        // Act
        var unix = WarsawTime.ToUnixTimestamp(timestamp);
        var reconstructed = WarsawTime.FromUnixTimestamp(unix);

        // Assert
        WarsawWallClock(reconstructed).Should().Be(WarsawWallClock(timestamp));
    }

    [Fact]
    public void Property1_TimestampFilename_ShouldBeConsistentForArbitraryTimestamps()
    {
        var property = Prop.ForAll<int, int>((daySeed, secondSeed) =>
        {
            var timestamp = new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero)
                .AddDays(Modulo(daySeed, 40000))
                .AddSeconds(Modulo(secondSeed, 86400));

            var unix = WarsawTime.ToUnixTimestamp(timestamp);
            var reconstructed = WarsawTime.FromUnixTimestamp(unix);

            return WarsawWallClock(reconstructed) == WarsawWallClock(timestamp);
        });

        property.QuickCheckThrowOnFailure();
    }

    [Fact]
    public void Property2_Archive_ShouldPreserveFileContentForArbitraryBytes()
    {
        var property = Prop.ForAll<byte[]>(content =>
        {
            var root = CreateTempDirectory();
            try
            {
                var sourcePath = Path.Combine(root, "source.bin");
                File.WriteAllBytes(sourcePath, content);

                var archiver = new ReceiptArchiver(Path.Combine(root, "archive"));
                var result = archiver.Archive(sourcePath, new DateTimeOffset(2026, 12, 6, 11, 2, 21, TimeSpan.Zero));
                if (!result.IsOk)
                {
                    return false;
                }

                var archivedBytes = File.ReadAllBytes(result.Ok!.ArchivedPath);
                return archivedBytes.AsSpan().SequenceEqual(content);
            }
            finally
            {
                DeleteDirectory(root);
            }
        });

        property.QuickCheckThrowOnFailure();
    }

    private static DateTime WarsawWallClock(DateTimeOffset value) =>
        TimeZoneInfo.ConvertTime(value, WarsawTime.TimeZone).DateTime;

    private static int Modulo(int value, int modulus)
    {
        var remainder = value % modulus;
        return remainder < 0 ? remainder + modulus : remainder;
    }

    private string CreateTempDirectory()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"zabka-archive-{Guid.NewGuid()}");
        Directory.CreateDirectory(directory);
        _tempDirectories.Add(directory);
        return directory;
    }

    private static string WriteSourceFile(string directory, string contents) =>
        WriteSourceFileBytes(directory, Encoding.UTF8.GetBytes(contents));

    private static string WriteSourceFileBytes(string directory, byte[] contents)
    {
        var path = Path.Combine(directory, $"source-{Guid.NewGuid()}.json");
        File.WriteAllBytes(path, contents);
        return path;
    }

    private static void DeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup; the OS will reclaim leftover temp files.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup; the OS will reclaim leftover temp files.
        }
    }
}
