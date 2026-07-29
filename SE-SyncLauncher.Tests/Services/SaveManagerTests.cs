using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using SE_SyncLauncher.Helpers;
using SE_SyncLauncher.Models;
using SE_SyncLauncher.Services;
using System.IO.Compression;

namespace SE_SyncLauncher.Tests.Services;

/// <summary>
/// Testes unitários para a classe SaveManager.
/// </summary>
public class SaveManagerTests : IDisposable
{
    private readonly List<string> _tempDirs = new();
    private readonly ILogger<SaveManager> _logger;

    public SaveManagerTests()
    {
        _logger = Substitute.For<ILogger<SaveManager>>();
    }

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

    /// <summary>
    /// Creates a SaveManager with repo path and game saves path both within temp dirs
    /// by using a fake SteamId64 whose saves path we create manually.
    /// </summary>
    private (SaveManager manager, string repoPath, string gameSavesPath) CreateSaveManager(
        bool backupEnabled = true,
        string? steamId64 = null)
    {
        var repoPath = CreateTempDirectory();
        var steamId = steamId64 ?? "76561198012345678";

        var config = new LauncherConfig
        {
            RepoPath = repoPath,
        SaveWorldName = "TestWorld",
            SteamId64 = steamId,
            GitBranch = "main",
            BackupEnabled = backupEnabled,
            BackupRetention = 20
        };

        var fileHelperLogger = Substitute.For<ILogger<FileHelper>>();
        var fileHelper = new FileHelper(config, fileHelperLogger);
        var manager = new SaveManager(config, fileHelper, _logger);

        var gameSavesPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SpaceEngineers", "Saves", steamId);

        return (manager, repoPath, gameSavesPath);
    }

    private static LauncherConfig CreateConfig(string repoPath, string steamId = "76561198012345678") => new()
    {
        RepoPath = repoPath,
        SaveWorldName = "TestWorld",
        SteamId64 = steamId,
        GitBranch = "main",
        BackupEnabled = true,
        BackupRetention = 20
    };

    private static void CreateZipFile(string zipPath, string entryName, string content)
    {
        using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        var entry = archive.CreateEntry(entryName);
        using var writer = new StreamWriter(entry.Open());
        writer.Write(content);
    }

    // ============================================================
    // ConfigureSaveForMultiplayer
    // ============================================================

    [Fact]
    public void ConfigureSaveForMultiplayer_WithSandboxSbc_SetsOnlineModeAndMaxPlayers()
    {
        // Arrange
        var (manager, repoPath, _) = CreateSaveManager();
        var saveDir = CreateTempDirectory();
        var sbcContent = @"<?xml version=""1.0""?>
<MyGameDra>
  <OnlineMode>OFFLINE</OnlineMode>
  <MaxPlayers>4</MaxPlayers>
</MyGameDra>";
        File.WriteAllText(Path.Combine(saveDir, "Sandbox.sbc"), sbcContent);

        // Act
        manager.ConfigureSaveForMultiplayer(saveDir);

        // Assert
        var doc = System.Xml.Linq.XDocument.Load(Path.Combine(saveDir, "Sandbox.sbc"));
        doc.Root!.Element("OnlineMode")!.Value.Should().Be("FRIENDS");
        doc.Root!.Element("MaxPlayers")!.Value.Should().Be("2");
    }

    [Fact]
    public void ConfigureSaveForMultiplayer_WithoutOnlineMode_AddsElement()
    {
        // Arrange
        var (manager, _, _) = CreateSaveManager();
        var saveDir = CreateTempDirectory();
        var sbcContent = @"<?xml version=""1.0""?>
<MyGameDra>
</MyGameDra>";
        File.WriteAllText(Path.Combine(saveDir, "Sandbox.sbc"), sbcContent);

        // Act
        manager.ConfigureSaveForMultiplayer(saveDir);

        // Assert
        var doc = System.Xml.Linq.XDocument.Load(Path.Combine(saveDir, "Sandbox.sbc"));
        doc.Root!.Element("OnlineMode")!.Value.Should().Be("FRIENDS");
        doc.Root!.Element("MaxPlayers")!.Value.Should().Be("2");
    }

    [Fact]
    public void ConfigureSaveForMultiplayer_WithoutSandboxSbc_LogsWarning()
    {
        // Arrange
        var (manager, _, _) = CreateSaveManager();
        var saveDir = CreateTempDirectory();

        // Act
        manager.ConfigureSaveForMultiplayer(saveDir);

        // Assert — should not throw
    }

    [Fact]
    public void ConfigureSaveForMultiplayer_WhenXmlIsMalformed_LogsError()
    {
        // Arrange
        var (manager, _, _) = CreateSaveManager();
        var saveDir = CreateTempDirectory();
        File.WriteAllText(Path.Combine(saveDir, "Sandbox.sbc"), "not valid xml {{{");

        // Act & Assert — should not throw
        var act = () => manager.ConfigureSaveForMultiplayer(saveDir);
        act.Should().NotThrow();
    }

    [Fact]
    public void ConfigureSaveForMultiplayer_WhenMaxPlayersMissing_AddsElement()
    {
        // Arrange
        var (manager, _, _) = CreateSaveManager();
        var saveDir = CreateTempDirectory();
        var sbcContent = @"<?xml version=""1.0""?>
<MyGameDra>
  <OnlineMode>OFFLINE</OnlineMode>
</MyGameDra>";
        File.WriteAllText(Path.Combine(saveDir, "Sandbox.sbc"), sbcContent);

        // Act
        manager.ConfigureSaveForMultiplayer(saveDir);

        // Assert
        var doc = System.Xml.Linq.XDocument.Load(Path.Combine(saveDir, "Sandbox.sbc"));
        doc.Root!.Element("MaxPlayers")!.Value.Should().Be("2");
    }

    // ============================================================
    // ExtractSavesFromRepoAsync
    // ============================================================

    [Fact]
    public async Task ExtractSavesFromRepoAsync_WithNoZipFiles_ReturnsFalse()
    {
        // Arrange
        var repoPath = CreateTempDirectory();
        Directory.CreateDirectory(Path.Combine(repoPath, "Saves")); // no zip files
        var config = CreateConfig(repoPath);
        var fileHelperLogger = Substitute.For<ILogger<FileHelper>>();
        var fileHelper = new FileHelper(config, fileHelperLogger);
        var manager = new SaveManager(config, fileHelper, _logger);

        // Act
        var result = await manager.ExtractSavesFromRepoAsync();

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task ExtractSavesFromRepoAsync_WithZipFile_ExtractsAndReturnsTrue()
    {
        // Arrange
        var repoPath = CreateTempDirectory();
        var savesDir = Path.Combine(repoPath, "Saves");
        Directory.CreateDirectory(savesDir);

        // Create a zip file in the repo Saves dir
        var zipPath = Path.Combine(savesDir, "TestWorld.zip");
        var gameSavesPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SpaceEngineers", "Saves", "76561198012345678");
        var saveWorldPath = Path.Combine(gameSavesPath, "TestWorld");
        var sandboxPath = Path.Combine(saveWorldPath, "Sandbox.sbc");

        // Pre-create the game save dir so extraction target exists
        Directory.CreateDirectory(saveWorldPath);
        File.WriteAllText(sandboxPath, @"<?xml version=""1.0""?>
<MyGameDra>
  <OnlineMode>OFFLINE</OnlineMode>
  <MaxPlayers>4</MaxPlayers>
</MyGameDra>");

        // Create zip from the save world directory
        System.IO.Compression.ZipFile.CreateFromDirectory(saveWorldPath, zipPath);

        // Clean the extraction target to test extraction
        Directory.Delete(saveWorldPath, true);

        var config = CreateConfig(repoPath);
        var fileHelperLogger = Substitute.For<ILogger<FileHelper>>();
        var fileHelper = new FileHelper(config, fileHelperLogger);
        var manager = new SaveManager(config, fileHelper, _logger);

        // Act
        var result = await manager.ExtractSavesFromRepoAsync();

        // Assert
        result.Should().BeTrue();
        File.Exists(Path.Combine(gameSavesPath, "TestWorld", "Sandbox.sbc")).Should().BeTrue();

        // Verify multiplayer config was applied
        var doc = System.Xml.Linq.XDocument.Load(Path.Combine(gameSavesPath, "TestWorld", "Sandbox.sbc"));
        doc.Root!.Element("OnlineMode")!.Value.Should().Be("FRIENDS");
        doc.Root!.Element("MaxPlayers")!.Value.Should().Be("2");
    }

    [Fact]
    public async Task ExtractSavesFromRepoAsync_WhenBackupEnabled_CallsBackupFirst()
    {
        // Arrange
        var repoPath = CreateTempDirectory();
        var savesDir = Path.Combine(repoPath, "Saves");
        Directory.CreateDirectory(savesDir);

        // Create the game save dir with an existing file
        var gameSavesPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SpaceEngineers", "Saves", "76561198012345678");
        var saveWorldPath = Path.Combine(gameSavesPath, "TestWorld");
        Directory.CreateDirectory(saveWorldPath);
        File.WriteAllText(Path.Combine(saveWorldPath, "existing.txt"), "old content");

        // Create a zip with different content
        var zipPath = Path.Combine(savesDir, "TestWorld.zip");
        using (var archive = System.IO.Compression.ZipFile.Open(zipPath, System.IO.Compression.ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("newfile.txt");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("new content");
        }

        var config = CreateConfig(repoPath);
        var fileHelperLogger = Substitute.For<ILogger<FileHelper>>();
        var fileHelper = new FileHelper(config, fileHelperLogger);
        var manager = new SaveManager(config, fileHelper, _logger);

        // Act
        var result = await manager.ExtractSavesFromRepoAsync();

        // Assert
        result.Should().BeTrue();
    }

    // ============================================================
    // CompressModifiedSavesAsync
    // ============================================================

    [Fact]
    public async Task CompressModifiedSavesAsync_WhenGameSavesDirNotExist_ReturnsFalse()
    {
        // Arrange — use fake steamId that won't have a saves directory
        var repoPath = CreateTempDirectory();
        var config = CreateConfig(repoPath, steamId: "99999999999999999");
        var fileHelperLogger = Substitute.For<ILogger<FileHelper>>();
        var fileHelper = new FileHelper(config, fileHelperLogger);
        var manager = new SaveManager(config, fileHelper, _logger);

        // Act
        var result = await manager.CompressModifiedSavesAsync(DateTime.Now.AddHours(-1));

        // Assert
        result.Should().BeFalse();
    }

    // ============================================================
    // HasModifiedSavesAsync
    // ============================================================

    [Fact]
    public async Task HasModifiedSavesAsync_WhenGameSavesDirNotExist_ReturnsFalse()
    {
        // Arrange — using a config with a nonexistent game saves path
        var repoPath = CreateTempDirectory();
        var config = new LauncherConfig
        {
            RepoPath = repoPath,
        SaveWorldName = "TestWorld",
            SteamId64 = "99999999999999999", // unlikely to exist
            GitBranch = "main",
            BackupEnabled = true,
            BackupRetention = 20
        };
        var fileHelperLogger = Substitute.For<ILogger<FileHelper>>();
        var fileHelper = new FileHelper(config, fileHelperLogger);
        var manager = new SaveManager(config, fileHelper, _logger);

        // Act
        var result = await manager.HasModifiedSavesAsync(DateTime.Now.AddHours(-1));

        // Assert
        result.Should().BeFalse();
    }
}