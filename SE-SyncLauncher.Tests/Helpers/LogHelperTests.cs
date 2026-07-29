using FluentAssertions;
using Microsoft.Extensions.Logging;
using SE_SyncLauncher.Helpers;

namespace SE_SyncLauncher.Tests.Helpers;

/// <summary>
/// Testes unitários para a classe LogHelper (versão Serilog).
/// </summary>
public class LogHelperTests : IDisposable
{
    private readonly List<string> _tempDirs = new();

    public void Dispose()
    {
        foreach (var dir in _tempDirs)
        {
            try
            {
                if (Directory.Exists(dir))
                {
                    foreach (var f in Directory.GetFiles(dir))
                    {
                        try { File.Delete(f); } catch { }
                    }
                    Directory.Delete(dir, true);
                }
            }
            catch { }
        }
    }

    /// <summary>
    /// Cria um LogHelper com diretório temporário único.
    /// </summary>
    private (LogHelper helper, string logDir) CreateLogHelper()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "LogHelperTests", Guid.NewGuid().ToString());
        Directory.CreateDirectory(tempDir);
        _tempDirs.Add(tempDir);

        var helper = new LogHelper(tempDir);
        return (helper, tempDir);
    }

    /// <summary>
    /// Encontra o arquivo de log mais recente no diretório.
    /// </summary>
    private static string FindLogFile(string logDir)
    {
        return Directory.GetFiles(logDir, "launcher*.log")
            .OrderByDescending(f => f)
            .FirstOrDefault() ?? Path.Combine(logDir, "launcher.log");
    }

    /// <summary>
    /// Faz flush do logger e lê o conteúdo do arquivo de log.
    /// </summary>
    private static string ReadLogAfterFlush(LogHelper helper, string logDir)
    {
        // Descarta o logger para forçar flush do Serilog
        helper.Dispose();
        Thread.Sleep(100); // Aguarda unlock do arquivo
        var logPath = FindLogFile(logDir);
        return File.ReadAllText(logPath);
    }

    // ============================================================
    // Log (Information)
    // ============================================================

    [Fact]
    public void Log_Information_CreatesLogFileWithMessage()
    {
        // Arrange
        var (helper, logDir) = CreateLogHelper();

        // Act
        helper.LogInformation("Test information message");

        // Assert
        var content = ReadLogAfterFlush(helper, logDir);
        content.Should().Contain("[INF]");
        content.Should().Contain("Test information message");
    }

    // ============================================================
    // Log (Warning)
    // ============================================================

    [Fact]
    public void Log_Warning_CreatesLogFileWithWarningLevel()
    {
        // Arrange
        var (helper, logDir) = CreateLogHelper();

        // Act
        helper.LogWarning("Test warning message");

        // Assert
        var content = ReadLogAfterFlush(helper, logDir);
        content.Should().Contain("[WRN]");
        content.Should().Contain("Test warning message");
    }

    // ============================================================
    // Log (Error with exception)
    // ============================================================

    [Fact]
    public void Log_ErrorWithException_IncludesExceptionInfoInLog()
    {
        // Arrange
        var (helper, logDir) = CreateLogHelper();
        var exception = new InvalidOperationException("Test error");

        // Act
        helper.LogError("An error occurred", exception);

        // Assert
        var content = ReadLogAfterFlush(helper, logDir);
        content.Should().Contain("[ERR]");
        content.Should().Contain("An error occurred");
        content.Should().Contain("Test error");
    }

    // ============================================================
    // Log (Debug — not in console, only in file)
    // ============================================================

    [Fact]
    public void Log_Debug_WritesOnlyToFile()
    {
        // Arrange
        var (helper, logDir) = CreateLogHelper();

        // Act
        helper.LogDebug("Debug message");

        // Assert
        var content = ReadLogAfterFlush(helper, logDir);
        content.Should().Contain("[DBG]");
        content.Should().Contain("Debug message");
    }

    // ============================================================
    // LogInformation with named template (CRITICAL — regression test)
    // ============================================================

    [Fact]
    public void LogInformation_WithNamedTemplate_DoesNotThrow()
    {
        // Arrange
        var (helper, logDir) = CreateLogHelper();

        // Act & Assert — Serilog lida com templates nomeados nativamente
        var exception = Record.Exception(() =>
            helper.LogInformation("Steam ID: {SteamId}", "76561198012345678"));
        Assert.Null(exception);

        ReadLogAfterFlush(helper, logDir); // flush & cleanup
    }

    // ============================================================
    // LogInformation with braces in message (CRITICAL — regression test)
    // ============================================================

    [Fact]
    public void LogInformation_WithBracesInMessage_DoesNotThrow()
    {
        // Arrange
        var (helper, logDir) = CreateLogHelper();

        // Act & Assert — {{ e }} são literais no Serilog
        var exception = Record.Exception(() =>
            helper.LogInformation("{{Debug}} braces in message"));
        Assert.Null(exception);

        ReadLogAfterFlush(helper, logDir); // flush & cleanup
    }

    // ============================================================
    // LogInformation with named template formats correctly
    // ============================================================

    [Fact]
    public void LogInformation_WithArgs_FormatsMessageCorrectly()
    {
        // Arrange
        var (helper, logDir) = CreateLogHelper();

        // Act
        helper.LogInformation("File {FileName} found in {Path}", "test.txt", "/tmp");

        // Assert
        var content = ReadLogAfterFlush(helper, logDir);
        content.Should().Contain("File test.txt found in /tmp");
    }

    // ============================================================
    // LogWarning with named template
    // ============================================================

    [Fact]
    public void LogWarning_WithArgs_FormatsMessageCorrectly()
    {
        // Arrange
        var (helper, logDir) = CreateLogHelper();

        // Act
        helper.LogWarning("Backup size: {Size} MB exceeds {Limit} MB", 500, 400);

        // Assert
        var content = ReadLogAfterFlush(helper, logDir);
        content.Should().Contain("Backup size: 500 MB exceeds 400 MB");
    }

    // ============================================================
    // LogError with named template
    // ============================================================

    [Fact]
    public void LogError_WithArgs_FormatsMessageCorrectly()
    {
        // Arrange
        var (helper, logDir) = CreateLogHelper();

        // Act
        helper.LogError("Failed to sync {Count} files", 5);

        // Assert
        var content = ReadLogAfterFlush(helper, logDir);
        content.Should().Contain("[ERR]");
        content.Should().Contain("Failed to sync 5 files");
    }

    // ============================================================
    // LogError without exception (no args overload)
    // ============================================================

    [Fact]
    public void LogError_WithoutException_WritesMessageOnly()
    {
        // Arrange
        var (helper, logDir) = CreateLogHelper();

        // Act
        helper.LogError("Simple error message");

        // Assert
        var content = ReadLogAfterFlush(helper, logDir);
        content.Should().Contain("[ERR]");
        content.Should().Contain("Simple error message");
        content.Should().NotContain("System.InvalidOperationException");
    }

    // ============================================================
    // CreateLogger<T>
    // ============================================================

    [Fact]
    public void CreateLogger_ReturnsNonNullInstance()
    {
        // Arrange
        var (helper, logDir) = CreateLogHelper();

        // Act
        var logger = helper.CreateLogger<FileHelper>();

        // Assert
        logger.Should().NotBeNull();

        helper.Dispose(); // flush
    }

    // ============================================================
    // Timestamp format
    // ============================================================

    [Fact]
    public void Log_HasCorrectTimestampFormat()
    {
        // Arrange
        var (helper, logDir) = CreateLogHelper();

        // Act
        helper.LogInformation("Timestamp test");

        // Assert
        var content = ReadLogAfterFlush(helper, logDir);
        // Formato Serilog: [yyyy-MM-dd HH:mm:ss]
        content.Should().MatchRegex(@"\[\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\]");
    }

    // ============================================================
    // Multiple logs append correctly
    // ============================================================

    [Fact]
    public void Log_MultipleMessages_AllAppended()
    {
        // Arrange
        var (helper, logDir) = CreateLogHelper();

        // Act
        helper.LogInformation("First message");
        helper.LogWarning("Second message");
        helper.LogError("Third message");

        // Assert
        var content = ReadLogAfterFlush(helper, logDir);
        content.Should().Contain("First message");
        content.Should().Contain("Second message");
        content.Should().Contain("Third message");
    }
}