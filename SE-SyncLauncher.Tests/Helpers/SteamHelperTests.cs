using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using SE_SyncLauncher.Helpers;

namespace SE_SyncLauncher.Tests.Helpers;

/// <summary>
/// Testes unitários para a classe SteamHelper.
/// </summary>
public class SteamHelperTests
{
    private readonly SteamHelper _steamHelper;

    public SteamHelperTests()
    {
        var logger = Substitute.For<ILogger<SteamHelper>>();
        _steamHelper = new SteamHelper(logger);
    }

    // ============================================================
    // IsValidSteamId64
    // ============================================================

    [Fact]
    public void IsValidSteamId64_WithValidId_ReturnsTrue()
    {
        // Arrange
        var validId = "76561198012345678";

        // Act
        var result = SteamHelper.IsValidSteamId64(validId);

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public void IsValidSteamId64_WithNull_ReturnsFalse()
    {
        // Act
        var result = SteamHelper.IsValidSteamId64(null);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void IsValidSteamId64_WithEmptyString_ReturnsFalse()
    {
        // Act
        var result = SteamHelper.IsValidSteamId64(string.Empty);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void IsValidSteamId64_WithTooShortId_ReturnsFalse()
    {
        // Arrange
        var shortId = "76561198012";

        // Act
        var result = SteamHelper.IsValidSteamId64(shortId);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void IsValidSteamId64_WithTooLongId_ReturnsFalse()
    {
        // Arrange
        var longId = "765611980123456789";

        // Act
        var result = SteamHelper.IsValidSteamId64(longId);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void IsValidSteamId64_WithCorrectLengthButWrongPrefix_ReturnsFalse()
    {
        // Arrange — 17 dígitos mas não começa com 7656
        var wrongPrefix = "12345678901234567";

        // Act
        var result = SteamHelper.IsValidSteamId64(wrongPrefix);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void IsValidSteamId64_WithLetters_ReturnsFalse()
    {
        // Arrange
        var withLetters = "7656abc12345678";

        // Act
        var result = SteamHelper.IsValidSteamId64(withLetters);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void IsValidSteamId64_WithNonNumericCharacters_ReturnsFalse()
    {
        // Arrange
        var nonNumeric = "7656119801234567A";

        // Act
        var result = SteamHelper.IsValidSteamId64(nonNumeric);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void IsValidSteamId64_WithAnotherValidId_ReturnsTrue()
    {
        // Arrange — outro Steam ID 64 válido conhecido
        var validId = "76561198000000000";

        // Act
        var result = SteamHelper.IsValidSteamId64(validId);

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public void IsValidSteamId64_WithMinPrefix_ReturnsTrue()
    {
        // Arrange — começa com 7656 mas tem valor mínimo
        var validId = "76560000000000000";

        // Act
        var result = SteamHelper.IsValidSteamId64(validId);

        // Assert
        result.Should().BeTrue();
    }

    // ============================================================
    // DetectSteamIdFromLoginUsersVdfAsync
    // ============================================================

    [Fact]
    public async Task DetectSteamIdFromLoginUsersVdfAsync_WhenFileDoesNotExist_ReturnsNull()
    {
        // Arrange — SteamHelper usa path hardcoded, mas o arquivo não existe no ambiente de teste
        // Act
        var result = await _steamHelper.DetectSteamIdFromLoginUsersVdfAsync();

        // Assert — retorna null pois o arquivo não existe
        result.Should().BeNull();
    }

    // ============================================================
    // DetectSteamId64Async (integração — tenta registro + VDF)
    // ============================================================

    [Fact]
    public async Task DetectSteamId64Async_WhenNoSteamInstalled_ReturnsNull()
    {
        // Arrange — no ambiente de teste, provavelmente não há Steam rodando
        // Act
        var result = await _steamHelper.DetectSteamId64Async();

        // Assert — retorna null quando não consegue detectar
        result.Should().BeNull();
    }
}