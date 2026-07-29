using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using SE_SyncLauncher.Helpers;
using SE_SyncLauncher.Models;

namespace SE_SyncLauncher.Tests.Helpers;

/// <summary>
/// Testes unitários para a classe FileHelper.
/// </summary>
public class FileHelperTests : IDisposable
{
    private readonly List<string> _tempDirs = new();

    public void Dispose()
    {
        foreach (var dir in _tempDirs)
        {
            try
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
            catch { /* ignore cleanup errors */ }
        }
    }

    // ============================================================
    // Helpers
    // ============================================================

    private string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"se-sync-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        _tempDirs.Add(path);
        return path;
    }

    private static LauncherConfig CreateConfig(string repoPath, bool backupEnabled = true, int backupRetention = 3, string saveWorldName = "TestWorld") => new()
    {
        RepoPath = repoPath,
        SaveWorldName = saveWorldName,
        SteamId64 = "76561198012345678",
        GitBranch = "main",
        BackupEnabled = backupEnabled,
        BackupRetention = backupRetention
    };

    private FileHelper CreateFileHelper(LauncherConfig? config = null)
    {
        config ??= CreateConfig(CreateTempDirectory());
        var logger = Substitute.For<ILogger<FileHelper>>();
        return new FileHelper(config, logger);
    }

    // ============================================================
    // CreateBackupZipAsync
    // ============================================================

    [Fact]
    public async Task CreateBackupZipAsync_WhenBackupEnabled_CreatesZip()
    {
        // Arrange
        var repoPath = CreateTempDirectory();
        var config = CreateConfig(repoPath);
        var fileHelper = CreateFileHelper(config);
        var saveDir = Path.Combine(CreateTempDirectory(), "TestWorld");
        Directory.CreateDirectory(saveDir);
        File.WriteAllText(Path.Combine(saveDir, "Sandbox.sbc"), "xml content");

        // Act
        var result = await fileHelper.CreateBackupZipAsync(saveDir);

        // Assert
        result.Should().NotBeNull();
        File.Exists(result!).Should().BeTrue();
        var zipInfo = new FileInfo(result!);
        zipInfo.Length.Should().BeGreaterThan(0);
        result.Should().Contain("TestWorld");
    }

    [Fact]
    public async Task CreateBackupZipAsync_WhenBackupDisabled_ReturnsNull()
    {
        // Arrange
        var repoPath = CreateTempDirectory();
        var config = CreateConfig(repoPath, backupEnabled: false);
        var fileHelper = CreateFileHelper(config);
        var saveDir = Path.Combine(CreateTempDirectory(), "TestWorld");
        Directory.CreateDirectory(saveDir);
        File.WriteAllText(Path.Combine(saveDir, "file.txt"), "content");

        // Act
        var result = await fileHelper.CreateBackupZipAsync(saveDir);

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task CreateBackupZipAsync_WhenSourceDoesNotExist_ReturnsNull()
    {
        // Arrange
        var fileHelper = CreateFileHelper();
        var saveDir = Path.Combine(Path.GetTempPath(), $"nonexistent-{Guid.NewGuid():N}");

        // Act
        var result = await fileHelper.CreateBackupZipAsync(saveDir);

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task CreateBackupZipAsync_CreatesZipWithTimestampAndSaveName()
    {
        // Arrange
        var repoPath = CreateTempDirectory();
        var config = CreateConfig(repoPath, saveWorldName: "MeuMundoCoop");
        var fileHelper = CreateFileHelper(config);
        var saveDir = Path.Combine(CreateTempDirectory(), "MeuMundoCoop");
        Directory.CreateDirectory(saveDir);
        File.WriteAllText(Path.Combine(saveDir, "Sandbox.sbc"), "xml content");
        File.WriteAllText(Path.Combine(saveDir, "OtherFile.dat"), "data");

        // Act
        var result = await fileHelper.CreateBackupZipAsync(saveDir);

        // Assert
        result.Should().NotBeNull();
        var fileName = Path.GetFileName(result!);
        fileName.Should().MatchRegex(@"^\d{4}-\d{2}-\d{2}-\d{2}-\d{2}-MeuMundoCoop\.zip$");
    }

    [Fact]
    public async Task CreateBackupZipAsync_PruneByRetention_RemovesOldest()
    {
        // Arrange
        var repoPath = CreateTempDirectory();
        var config = CreateConfig(repoPath, backupRetention: 2);
        var fileHelper = CreateFileHelper(config);
        var parentDir = Path.Combine(CreateTempDirectory(), "TestWorld");
        Directory.CreateDirectory(parentDir);
        File.WriteAllText(Path.Combine(parentDir, "Sandbox.sbc"), "xml content");

        // Create 2 existing backup ZIPs to fill retention
        var existingZip1 = Path.Combine(Path.GetDirectoryName(parentDir)!, "2025-01-01-12-00-TestWorld.zip");
        var existingZip2 = Path.Combine(Path.GetDirectoryName(parentDir)!, "2025-06-15-14-30-TestWorld.zip");
        File.WriteAllBytes(existingZip1, [0x50, 0x4B, 0x03, 0x04]);
        File.WriteAllBytes(existingZip2, [0x50, 0x4B, 0x03, 0x04]);

        // Act — creating a 3rd backup should prune the oldest
        var result = await fileHelper.CreateBackupZipAsync(parentDir);

        // Assert — only 2 should remain (retention = 2)
        result.Should().NotBeNull();
        var parentDirPath = Path.GetDirectoryName(parentDir)!;
        var remaining = Directory.GetFiles(parentDirPath, "*.zip");
        remaining.Should().HaveCount(2);
        remaining.Any(f => Path.GetFileName(f).Contains("2025-01-01")).Should().BeFalse(); // oldest removed
    }

    // ============================================================
    // PruneBackupsByRetentionAsync (tested via CreateBackupZipAsync)
    // ============================================================

    [Fact]
    public async Task PruneBackupsByRetention_WhenWithinRetention_KeepsAll()
    {
        // Arrange
        var repoPath = CreateTempDirectory();
        var config = CreateConfig(repoPath, backupRetention: 5);
        var fileHelper = CreateFileHelper(config);
        var parentDir = Path.Combine(CreateTempDirectory(), "TestWorld");
        Directory.CreateDirectory(parentDir);
        File.WriteAllText(Path.Combine(parentDir, "Sandbox.sbc"), "xml content");

        // Create 2 existing backup ZIPs (under retention of 5)
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(parentDir)!, "2025-01-01-12-00-TestWorld.zip"), [0x50, 0x4B, 0x03, 0x04]);
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(parentDir)!, "2025-06-15-14-30-TestWorld.zip"), [0x50, 0x4B, 0x03, 0x04]);

        // Act
        var result = await fileHelper.CreateBackupZipAsync(parentDir);

        // Assert — all 3 should remain (under retention)
        result.Should().NotBeNull();
        var remaining = Directory.GetFiles(Path.GetDirectoryName(parentDir)!, "*.zip");
        remaining.Should().HaveCount(3);
    }

    // ============================================================
    // CompressDirectoryAsync
    // ============================================================

    [Fact]
    public async Task CompressDirectoryAsync_WithFiles_CreatesZip()
    {
        // Arrange
        var fileHelper = CreateFileHelper();
        var sourceDir = CreateTempDirectory();
        var zipPath = Path.Combine(CreateTempDirectory(), "test.zip");
        File.WriteAllText(Path.Combine(sourceDir, "file1.txt"), "content1");
        File.WriteAllText(Path.Combine(sourceDir, "file2.txt"), "content2");

        // Act
        var result = await fileHelper.CompressDirectoryAsync(sourceDir, zipPath);

        // Assert
        result.Should().BeTrue();
        File.Exists(zipPath).Should().BeTrue();
    }

    // ============================================================
    // ExtractZipAsync
    // ============================================================

    [Fact]
    public async Task ExtractZipAsync_WithValidZip_ExtractsFiles()
    {
        // Arrange
        var fileHelper = CreateFileHelper();
        var sourceDir = CreateTempDirectory();
        var destDir = Path.Combine(CreateTempDirectory(), "extracted");
        File.WriteAllText(Path.Combine(sourceDir, "file1.txt"), "content1");
        var zipPath = Path.Combine(CreateTempDirectory(), "test.zip");
        await fileHelper.CompressDirectoryAsync(sourceDir, zipPath);

        // Act
        var result = await fileHelper.ExtractZipAsync(zipPath, destDir);

        // Assert
        result.Should().BeTrue();
        File.Exists(Path.Combine(destDir, "file1.txt")).Should().BeTrue();
    }

    [Fact]
    public async Task ExtractZipAsync_WithCorruptZip_ReturnsFalse()
    {
        // Arrange
        var fileHelper = CreateFileHelper();
        var destDir = Path.Combine(CreateTempDirectory(), "extracted");
        var zipPath = Path.Combine(CreateTempDirectory(), "corrupt.zip");
        File.WriteAllBytes(zipPath, [0x00, 0x01, 0x02, 0x03]); // not a valid ZIP

        // Act
        var result = await fileHelper.ExtractZipAsync(zipPath, destDir);

        // Assert
        result.Should().BeFalse();
    }

    // ============================================================
    // HasModifiedFilesAsync
    // ============================================================

    [Fact]
    public async Task HasModifiedFilesAsync_WithModifiedFiles_ReturnsTrue()
    {
        // Arrange
        var fileHelper = CreateFileHelper();
        var folderPath = CreateTempDirectory();
        File.WriteAllText(Path.Combine(folderPath, "file.txt"), "content");
        var cutoffDate = DateTime.Now.AddHours(-1);

        // Act
        var result = await fileHelper.HasModifiedFilesAsync(folderPath, cutoffDate);

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task HasModifiedFilesAsync_WithoutModifiedFiles_ReturnsFalse()
    {
        // Arrange
        var fileHelper = CreateFileHelper();
        var folderPath = CreateTempDirectory();
        File.WriteAllText(Path.Combine(folderPath, "file.txt"), "content");
        var cutoffDate = DateTime.Now.AddHours(1); // future date

        // Act
        var result = await fileHelper.HasModifiedFilesAsync(folderPath, cutoffDate);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task HasModifiedFilesAsync_WhenFolderDoesNotExist_ReturnsFalse()
    {
        // Arrange
        var fileHelper = CreateFileHelper();
        var folderPath = Path.Combine(Path.GetTempPath(), $"nonexistent-{Guid.NewGuid():N}");

        // Act
        var result = await fileHelper.HasModifiedFilesAsync(folderPath, DateTime.Now);

        // Assert
        result.Should().BeFalse();
    }

    // ============================================================
    // DirectoryExistsAsync
    // ============================================================

    [Fact]
    public async Task DirectoryExistsAsync_WhenExists_ReturnsTrue()
    {
        var fileHelper = CreateFileHelper();
        var dir = CreateTempDirectory();
        (await fileHelper.DirectoryExistsAsync(dir)).Should().BeTrue();
    }

    [Fact]
    public async Task DirectoryExistsAsync_WhenNotExists_ReturnsFalse()
    {
        var fileHelper = CreateFileHelper();
        (await fileHelper.DirectoryExistsAsync(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()))).Should().BeFalse();
    }

    // ============================================================
    // GetFilesAsync
    // ============================================================

    [Fact]
    public async Task GetFilesAsync_WhenFilesExist_ReturnsFiles()
    {
        var fileHelper = CreateFileHelper();
        var dir = CreateTempDirectory();
        File.WriteAllText(Path.Combine(dir, "a.txt"), "a");
        File.WriteAllText(Path.Combine(dir, "b.txt"), "b");
        (await fileHelper.GetFilesAsync(dir, "*.txt")).Should().HaveCount(2);
    }

    [Fact]
    public async Task GetFilesAsync_WhenNoFiles_ReturnsEmpty()
    {
        var fileHelper = CreateFileHelper();
        var dir = CreateTempDirectory();
        (await fileHelper.GetFilesAsync(dir, "*.txt")).Should().BeEmpty();
    }

    [Fact]
    public async Task GetFilesAsync_WithPattern_FiltersCorrectly()
    {
        var fileHelper = CreateFileHelper();
        var dir = CreateTempDirectory();
        File.WriteAllText(Path.Combine(dir, "a.txt"), "a");
        File.WriteAllText(Path.Combine(dir, "b.log"), "b");
        (await fileHelper.GetFilesAsync(dir, "*.txt")).Should().HaveCount(1);
    }
}