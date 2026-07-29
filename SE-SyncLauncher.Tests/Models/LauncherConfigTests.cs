using FluentAssertions;
using SE_SyncLauncher.Models;

namespace SE_SyncLauncher.Tests.Models;

/// <summary>
/// Testes unitários para a classe LauncherConfig.
/// </summary>
public class LauncherConfigTests
{
    // ============================================================
    // Helper
    // ============================================================

    private static LauncherConfig CreateValidConfig() => new()
    {
        RepoPath = @"C:\SE_Sync_Repo",
        SaveWorldName = "NossoMundoCoop",
        SteamId64 = "76561198012345678",
        GitBranch = "main",
        BackupEnabled = true,
        BackupRetention = 20
    };

    // ============================================================
    // Validate
    // ============================================================

    [Fact]
    public void Validate_ValidConfig_ReturnsIsValidTrue()
    {
        // Arrange
        var config = CreateValidConfig();

        // Act
        var (isValid, errors) = config.Validate();

        // Assert
        isValid.Should().BeTrue();
        errors.Should().BeEmpty();
    }

    [Fact]
    public void Validate_EmptyRepoPath_ReturnsError()
    {
        // Arrange
        var config = CreateValidConfig();
        config.RepoPath = string.Empty;

        // Act
        var (isValid, errors) = config.Validate();

        // Assert
        isValid.Should().BeFalse();
        errors.Should().Contain(e => e.Contains("RepoPath"));
    }

    [Fact]
    public void Validate_RelativeRepoPath_ReturnsError()
    {
        // Arrange
        var config = CreateValidConfig();
        config.RepoPath = @"relative\path";

        // Act
        var (isValid, errors) = config.Validate();

        // Assert
        isValid.Should().BeFalse();
        errors.Should().Contain(e => e.Contains("RepoPath") && e.Contains("absoluto"));
    }

    [Fact]
    public void Validate_InvalidSteamId64_ReturnsError()
    {
        // Arrange
        var config = CreateValidConfig();
        config.SteamId64 = "12345"; // menos de 17 dígitos

        // Act
        var (isValid, errors) = config.Validate();

        // Assert
        isValid.Should().BeFalse();
        errors.Should().Contain(e => e.Contains("SteamId64"));
    }

    [Fact]
    public void Validate_ValidSteamId64_ReturnsIsValidTrue()
    {
        // Arrange
        var config = CreateValidConfig();
        config.SteamId64 = "76561198012345678"; // 17 dígitos

        // Act
        var (isValid, errors) = config.Validate();

        // Assert
        isValid.Should().BeTrue();
        errors.Should().BeEmpty();
    }

    [Fact]
    public void Validate_EmptyGitBranch_ReturnsError()
    {
        // Arrange
        var config = CreateValidConfig();
        config.GitBranch = string.Empty;

        // Act
        var (isValid, errors) = config.Validate();

        // Assert
        isValid.Should().BeFalse();
        errors.Should().Contain(e => e.Contains("GitBranch"));
    }

    [Fact]
    public void Validate_BackupRetentionLessThanOne_ReturnsError()
    {
        // Arrange
        var config = CreateValidConfig();
        config.BackupRetention = 0;

        // Act
        var (isValid, errors) = config.Validate();

        // Assert
        isValid.Should().BeFalse();
        errors.Should().Contain(e => e.Contains("BackupRetention"));
    }

    [Fact]
    public void Validate_EmptySaveWorldNames_ReturnsError()
    {
        // Arrange
        var config = CreateValidConfig();
        config.SaveWorldName = "";

        // Act
        var (isValid, errors) = config.Validate();

        // Assert
        isValid.Should().BeFalse();
        errors.Should().Contain(e => e.Contains("SaveWorldName"));
    }

    [Fact]
    public void Validate_MultipleErrors_ReturnsAllErrors()
    {
        // Arrange
        var config = new LauncherConfig
        {
            RepoPath = "",
            SteamId64 = "123",
            GitBranch = "",
            BackupRetention = -1,
            SaveWorldName = ""
        };

        // Act
        var (isValid, errors) = config.Validate();

        // Assert
        isValid.Should().BeFalse();
        errors.Should().HaveCountGreaterOrEqualTo(4);
    }
}