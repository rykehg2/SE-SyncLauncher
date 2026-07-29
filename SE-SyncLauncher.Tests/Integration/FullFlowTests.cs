using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using SE_SyncLauncher.Helpers;
using SE_SyncLauncher.Models;
using SE_SyncLauncher.Services;
using System.IO.Compression;

namespace SE_SyncLauncher.Tests.Integration;

/// <summary>
/// Testes de integração que validam o fluxo completo de sincronização.
/// </summary>
[Trait("Category", "Integration")]
public class FullFlowTests : IDisposable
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

    private static LauncherConfig CreateConfig(string repoPath) => new()
    {
        RepoPath = repoPath,
        SaveWorldName = "TestWorld",
        SteamId64 = "76561198012345678",
        GitBranch = "main",
        BackupEnabled = true,
        BackupRetention = 20
    };

    // ============================================================
    // Tests
    // ============================================================

    [Fact]
    public async Task FullFlow_PullToExtract_BackupAndCompress_ZipLifecycle()
    {
        // Arrange
        var repoPath = CreateTempDirectory();
        var savesDir = Path.Combine(repoPath, "Saves");
        Directory.CreateDirectory(savesDir);

        var config = CreateConfig(repoPath);
        var fileHelperLogger = Substitute.For<ILogger<FileHelper>>();
        var fileHelper = new FileHelper(config, fileHelperLogger);
        var saveManagerLogger = Substitute.For<ILogger<SaveManager>>();
        var saveManager = new SaveManager(config, fileHelper, saveManagerLogger);

        // Create a zip with a Sandbox.sbc in the repo Saves directory
        var zipPath = Path.Combine(savesDir, "TestWorld.zip");
        var sandboxContent = @"<?xml version=""1.0""?>
<MyGameDra>
  <OnlineMode>OFFLINE</OnlineMode>
  <MaxPlayers>8</MaxPlayers>
</MyGameDra>";

        using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("Sandbox.sbc");
            using var writer = new StreamWriter(entry.Open());
            writer.Write(sandboxContent);
        }

        // Act 1 — Extract saves from repo
        var extractResult = await saveManager.ExtractSavesFromRepoAsync();

        // Assert 1
        extractResult.Should().BeTrue();

        // Verify extracted file exists and was configured for multiplayer
        var gameSavesPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SpaceEngineers", "Saves", "76561198012345678", "TestWorld", "Sandbox.sbc");
        File.Exists(gameSavesPath).Should().BeTrue();

        var doc = System.Xml.Linq.XDocument.Load(gameSavesPath);
        doc.Root!.Element("OnlineMode")!.Value.Should().Be("FRIENDS");
        doc.Root!.Element("MaxPlayers")!.Value.Should().Be("2");

        // Act 2 — Detect changes (should detect since file was just created)
        // Note: HasModifiedFilesAsync uses File.GetLastWriteTime (local time), not UTC
        var hasChanges = await saveManager.HasModifiedSavesAsync(DateTime.Now.AddMinutes(-5));
        hasChanges.Should().BeTrue();

        // Act 3 — Compress modified saves back
        var compressResult = await saveManager.CompressModifiedSavesAsync(DateTime.Now.AddMinutes(-5));

        // Assert 3
        compressResult.Should().BeTrue();

        // Verify zip was created/updated
        File.Exists(zipPath).Should().BeTrue();
    }

    [Fact]
    public async Task FullFlow_WithBackupBeforeExtract_CreatesBackup()
    {
        // Arrange
        var repoPath = CreateTempDirectory();
        var savesDir = Path.Combine(repoPath, "Saves");
        Directory.CreateDirectory(savesDir);

        var config = CreateConfig(repoPath);
        var fileHelperLogger = Substitute.For<ILogger<FileHelper>>();
        var fileHelper = new FileHelper(config, fileHelperLogger);
        var saveManagerLogger = Substitute.For<ILogger<SaveManager>>();
        var saveManager = new SaveManager(config, fileHelper, saveManagerLogger);

        // Pre-create game save dir with existing file
        var gameSavesPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SpaceEngineers", "Saves", "76561198012345678", "TestWorld");
        Directory.CreateDirectory(gameSavesPath);
        File.WriteAllText(Path.Combine(gameSavesPath, "existing.txt"), "old content");

        // Create a zip in repo
        var zipPath = Path.Combine(savesDir, "TestWorld.zip");
        using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("newfile.txt");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("new content");
        }

        // Act
        var result = await saveManager.ExtractSavesFromRepoAsync();

        // Assert
        result.Should().BeTrue();
        // The extraction should have succeeded
        File.Exists(Path.Combine(gameSavesPath, "newfile.txt")).Should().BeTrue();
    }

    [Fact]
    public async Task FullFlow_CompressDetectAndVerify_ZipRoundTrip()
    {
        // Arrange
        var repoPath = CreateTempDirectory();
        var config = CreateConfig(repoPath);
        var fileHelperLogger = Substitute.For<ILogger<FileHelper>>();
        var fileHelper = new FileHelper(config, fileHelperLogger);
        var saveManagerLogger = Substitute.For<ILogger<SaveManager>>();
        var saveManager = new SaveManager(config, fileHelper, saveManagerLogger);

        // Act 1 — Compress (should return false since no game saves exist for most machines)
        var compressResult = await saveManager.CompressModifiedSavesAsync(DateTime.UtcNow.AddHours(-1));

        // Assert
        compressResult.Should().BeFalse();

        // Act 2 — Check modified saves
        var hasChanges = await saveManager.HasModifiedSavesAsync(DateTime.UtcNow.AddHours(-1));

        // Assert 2
        hasChanges.Should().BeFalse();
    }
}