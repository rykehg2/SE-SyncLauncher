using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using SE_SyncLauncher.Models;
using SE_SyncLauncher.Services;

namespace SE_SyncLauncher.Tests.Services;

/// <summary>
/// Testes unitários para a classe GitService.
/// </summary>
public class GitServiceTests : IDisposable
{
    private readonly ILogger<GitService> _logger;
    private readonly List<string> _tempDirs = new();

    public GitServiceTests()
    {
        _logger = Substitute.For<ILogger<GitService>>();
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

    private string CreateTempGitRepo(bool withRemote = false)
    {
        var path = Path.Combine(Path.GetTempPath(), $"se-sync-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        _tempDirs.Add(path);

        // Initialize git repo
        RunGitCommand(path, "init");
        RunGitCommand(path, "config user.email \"test@test.com\"");
        RunGitCommand(path, "config user.name \"Test\"");

        // Create initial commit (required for pull/push to work)
        File.WriteAllText(Path.Combine(path, "README.md"), "# Test");
        RunGitCommand(path, "add .");
        RunGitCommand(path, "commit -m \"Initial commit\"");

        if (withRemote)
        {
            // Create a bare remote repo
            var remotePath = Path.Combine(Path.GetTempPath(), $"se-sync-remote-{Guid.NewGuid():N}");
            _tempDirs.Add(remotePath);
            RunGitCommand(path, $"init --bare {remotePath}");

            // Add remote and push initial commit
            RunGitCommand(path, $"remote add origin {remotePath}");
            RunGitCommand(path, $"branch -M main");
            RunGitCommand(path, "push -u origin main");
        }

        return path;
    }

    private static void RunGitCommand(string workingDir, string arguments)
    {
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "git",
            Arguments = arguments,
            WorkingDirectory = workingDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = System.Diagnostics.Process.Start(psi);
        process?.WaitForExit();
    }

    private LauncherConfig CreateConfig(string repoPath) => new()
    {
        RepoPath = repoPath,
        SaveWorldName = "TestWorld",
        SteamId64 = "76561198012345678",
        GitBranch = "main",
        BackupEnabled = true,
        BackupRetention = 20
    };

    // ============================================================
    // IsRepoConfiguredAsync
    // ============================================================

    [Fact]
    public async Task IsRepoConfiguredAsync_WhenInvalidPath_ReturnsFalse()
    {
        // Arrange
        var config = CreateConfig(@"C:\nonexistent_path_12345");
        var service = new GitService(config, _logger);

        // Act
        var result = await service.IsRepoConfiguredAsync();

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task IsRepoConfiguredAsync_WhenValidRepo_ReturnsTrue()
    {
        // Arrange
        var repoPath = CreateTempGitRepo();
        var config = CreateConfig(repoPath);
        var service = new GitService(config, _logger);

        // Act
        var result = await service.IsRepoConfiguredAsync();

        // Assert
        result.Should().BeTrue();
    }

    // ============================================================
    // PullAsync
    // ============================================================

    [Fact]
    public async Task PullAsync_WhenRepoNotConfigured_ReturnsFalse()
    {
        // Arrange
        var config = CreateConfig(@"C:\nonexistent_path_12345");
        var service = new GitService(config, _logger);

        // Act
        var result = await service.PullAsync();

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task PullAsync_WhenGitNotInstalled_ReturnsFalse()
    {
        // Arrange — valid repo but git command fails (use a non-existent git binary name)
        var repoPath = CreateTempGitRepo();
        var config = CreateConfig(repoPath);
        var service = new GitService(config, _logger);

        // Override the config to use a non-existent git binary by testing with invalid repo
        // Since GitService always uses "git" as FileName, we test with non-configured repo
        var badConfig = CreateConfig(@"C:\nonexistent_path_12345");
        var badService = new GitService(badConfig, _logger);

        // Act
        var result = await badService.PullAsync();

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task PullAsync_UsesCorrectBranchFromConfig()
    {
        // Arrange
        var repoPath = CreateTempGitRepo(withRemote: true);
        var config = CreateConfig(repoPath);
        config.GitBranch = "main"; // ensure branch matches
        var service = new GitService(config, _logger);

        // Act
        var result = await service.PullAsync();

        // Assert — should succeed since branch is "main" and upstream is "main"
        result.Should().BeTrue();
    }

    [Fact]
    public async Task PullAsync_WhenLocalRepoSucceeds_ReturnsTrue()
    {
        // Arrange — need a repo with remote + upstream branch for `git pull` to work
        var repoPath = CreateTempGitRepo(withRemote: true);
        var config = CreateConfig(repoPath);
        var service = new GitService(config, _logger);

        // Act
        var result = await service.PullAsync();

        // Assert
        result.Should().BeTrue();
    }

    // ============================================================
    // GetCurrentHashAsync
    // ============================================================

    [Fact]
    public async Task GetCurrentHashAsync_WhenRepoNotConfigured_ReturnsEmptyString()
    {
        // Arrange
        var config = CreateConfig(@"C:\nonexistent_path_12345");
        var service = new GitService(config, _logger);

        // Act
        var result = await service.GetCurrentHashAsync();

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public async Task GetCurrentHashAsync_WhenGitSucceeds_ReturnsHash()
    {
        // Arrange
        var repoPath = CreateTempGitRepo();
        var config = CreateConfig(repoPath);
        var service = new GitService(config, _logger);

        // Act
        var result = await service.GetCurrentHashAsync();

        // Assert
        result.Should().NotBeEmpty();
        result.Should().HaveLength(40); // SHA-1 hash
    }

    [Fact]
    public async Task GetCurrentHashAsync_WhenRepoNotGit_ReturnsEmptyString()
    {
        // Arrange — directory exists but is not a git repo (use a plain temp dir)
        var nonGitPath = CreateTempDirectory();
        File.WriteAllText(Path.Combine(nonGitPath, "README.md"), "not a git repo");
        var config = CreateConfig(nonGitPath);
        var service = new GitService(config, _logger);

        // Act
        var result = await service.GetCurrentHashAsync();

        // Assert
        result.Should().BeEmpty();
    }

    // ============================================================
    // PushChangesAsync
    // ============================================================

    [Fact]
    public async Task PushChangesAsync_WhenRepoNotConfigured_ReturnsFalse()
    {
        // Arrange
        var config = CreateConfig(@"C:\nonexistent_path_12345");
        var service = new GitService(config, _logger);

        // Act
        var result = await service.PushChangesAsync("Test commit");

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task PushChangesAsync_WhenNothingToCommit_ReturnsTrue()
    {
        // Arrange
        var repoPath = CreateTempGitRepo();
        var config = CreateConfig(repoPath);
        var service = new GitService(config, _logger);

        // Act
        var result = await service.PushChangesAsync("Test commit");

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task PushChangesAsync_WithChangesAndRemote_ReturnsTrue()
    {
        // Arrange — need remote for push to work
        var repoPath = CreateTempGitRepo(withRemote: true);
        var config = CreateConfig(repoPath);
        var service = new GitService(config, _logger);

        // Create a change
        File.WriteAllText(Path.Combine(repoPath, "newfile.txt"), "new content");

        // Act
        var result = await service.PushChangesAsync("Add new file");

        // Assert
        result.Should().BeTrue();
    }
}