using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;

namespace SE_SyncLauncher.Helpers;

/// <summary>
/// Helper de logging que escreve simultaneamente no console (com cores) e em arquivo persistente.
/// Usa Serilog como backend para formatação estruturada, rotação de arquivo e cores no console.
/// </summary>
public class LogHelper : IDisposable
{
    // ============================================================
    // CONSTANTES
    // ============================================================

    /// <summary>Nome do arquivo de log.</summary>
    private const string LogFileName = "launcher.log";

    /// <summary>Tamanho máximo do arquivo de log antes da rotação (5 MB).</summary>
    private const long MaxLogSizeBytes = 5 * 1024 * 1024;

    /// <summary>Número máximo de arquivos de log mantidos durante a rotação.</summary>
    private const int MaxLogFiles = 3;

    // ============================================================
    // CAMPOS
    // ============================================================

    /// <summary>Logger Serilog que gerencia console + arquivo.</summary>
    private readonly Serilog.ILogger _logger;

    /// <summary>Fábrica de loggers para integração com ILogger<T>.</summary>
    private readonly ILoggerFactory _factory;

    // ============================================================
    // CONSTRUTOR
    // ============================================================

    /// <summary>
    /// Inicializa uma nova instância de <see cref="LogHelper"/>.
    /// Configura Serilog com sinks de console (cores) e arquivo (rotação automática).
    /// </summary>
    /// <param name="logDirectory">Diretório onde os arquivos de log serão escritos. Se null, usa o diretório do executável.</param>
    public LogHelper(string? logDirectory = null)
    {
        var logDir = logDirectory ?? AppDomain.CurrentDomain.BaseDirectory;
        var logPath = Path.Combine(logDir, LogFileName);

        _logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.Console(
                restrictedToMinimumLevel: Serilog.Events.LogEventLevel.Information,
                theme: Serilog.Sinks.SystemConsole.Themes.AnsiConsoleTheme.Code)
            .WriteTo.File(
                path: logPath,
                rollingInterval: RollingInterval.Day,
                fileSizeLimitBytes: MaxLogSizeBytes,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: MaxLogFiles,
                shared: true,
                outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss}] [{Level:u3}] {Message:lj}{NewLine}{Exception}")
            .CreateLogger();

        _factory = new LoggerFactory()
            .AddSerilog(_logger, dispose: false);
    }

    // ============================================================
    // MÉTODOS PÚBLICOS
    // ============================================================

    /// <summary>
    /// Registra uma mensagem no nível especificado.
    /// </summary>
    /// <param name="level">Nível do log (Debug, Information, Warning, Error).</param>
    /// <param name="message">Mensagem a ser registrada (pode conter templates nomeados como {Nome}).</param>
    /// <param name="exception">Exceção opcional a ser incluída no log.</param>
    public void Log(LogLevel level, string message, Exception? exception = null)
    {
        switch (level)
        {
            case LogLevel.Debug:
                _logger.Debug(message);
                break;
            case LogLevel.Information:
                _logger.Information(message);
                break;
            case LogLevel.Warning:
                _logger.Warning(message);
                break;
            case LogLevel.Error:
                if (exception != null)
                    _logger.Error(exception, message);
                else
                    _logger.Error(message);
                break;
            default:
                _logger.Information(message);
                break;
        }
    }

    /// <summary>
    /// Registra uma mensagem de informação.
    /// </summary>
    /// <param name="message">Mensagem a ser registrada.</param>
    public void LogInformation(string message)
    {
        _logger.Information(message);
    }

    /// <summary>
    /// Registra uma mensagem de informação com argumentos de formatação.
    /// Usa templates nomeados do Serilog (ex: "Steam ID: {SteamId}").
    /// </summary>
    /// <param name="message">Mensagem com placeholders nomeados (ex: "Arquivo {Path} encontrado").</param>
    /// <param name="args">Argumentos para formatação da mensagem.</param>
    public void LogInformation(string message, params object[] args)
    {
        _logger.Information(message, args);
    }

    /// <summary>
    /// Registra uma mensagem de aviso.
    /// </summary>
    /// <param name="message">Mensagem a ser registrada.</param>
    public void LogWarning(string message)
    {
        _logger.Warning(message);
    }

    /// <summary>
    /// Registra uma mensagem de aviso com argumentos de formatação.
    /// </summary>
    /// <param name="message">Mensagem com placeholders nomeados.</param>
    /// <param name="args">Argumentos para formatação da mensagem.</param>
    public void LogWarning(string message, params object[] args)
    {
        _logger.Warning(message, args);
    }

    /// <summary>
    /// Registra uma mensagem de erro.
    /// </summary>
    /// <param name="message">Mensagem a ser registrada.</param>
    /// <param name="exception">Exceção opcional a ser incluída no log.</param>
    public void LogError(string message, Exception? exception = null)
    {
        if (exception != null)
            _logger.Error(exception, message);
        else
            _logger.Error(message);
    }

    /// <summary>
    /// Registra uma mensagem de erro com argumentos de formatação.
    /// </summary>
    /// <param name="message">Mensagem com placeholders nomeados.</param>
    /// <param name="args">Argumentos para formatação da mensagem.</param>
    public void LogError(string message, params object[] args)
    {
        _logger.Error(message, args);
    }

    /// <summary>
    /// Registra uma mensagem de debug.
    /// </summary>
    /// <param name="message">Mensagem a ser registrada.</param>
    public void LogDebug(string message)
    {
        _logger.Debug(message);
    }

    /// <summary>
    /// Cria um logger genérico do Microsoft.Extensions.Logging para integração com DI.
    /// </summary>
    /// <typeparam name="T">Tipo para o qual o logger é criado.</typeparam>
    /// <returns>Instância de <see cref="ILogger{T}"/>.</returns>
    public ILogger<T> CreateLogger<T>()
    {
        return _factory.CreateLogger<T>();
    }

    /// <summary>
    /// Descarta recursos do Serilog, fazendo flush de todas as mensagens pendentes.
    /// </summary>
    public void Dispose()
    {
        (_logger as IDisposable)?.Dispose();
        _factory?.Dispose();
    }
}
