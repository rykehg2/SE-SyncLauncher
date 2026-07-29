using System.Diagnostics;
using Microsoft.Extensions.Logging;
using SE_SyncLauncher.Models;

namespace SE_SyncLauncher.Services;

/// <summary>
/// Serviço para iniciar e monitorar o processo do Space Engineers.
/// </summary>
public class GameLauncher
{
    private const string AppId = "244850";
    private static readonly string[] GameProcessNames = { "SpaceEngineers", "SpaceEngineers64", "SpaceEngineers_x64" };

    private readonly LauncherConfig _config;
    private readonly ILogger<GameLauncher> _logger;
    private const int MonitorTimeoutSeconds = 120;
    private const int MonitorPollIntervalMs = 3000;

    /// <summary>
    /// Inicializa uma nova instância de GameLauncher.
    /// </summary>
    /// <param name="config">Configuração do launcher.</param>
    /// <param name="logger">Logger para registro de eventos.</param>
    public GameLauncher(LauncherConfig config, ILogger<GameLauncher> logger)
    {
        _config = config;
        _logger = logger;
    }

    /// <summary>
    /// Inicia o jogo e monitora até que o jogador feche o Space Engineers.
    /// </summary>
    /// <param name="saveNameToAutoLoad">Nome do save para auto-carregar (opcional).</param>
    /// <returns>True se o jogo foi iniciado e fechado corretamente.</returns>
    public async Task<bool> LaunchAndMonitorAsync(string saveNameToAutoLoad = "")
    {
        if (await StartGameAsync(saveNameToAutoLoad))
        {
            _logger.LogInformation("Jogo iniciado com sucesso. Monitorando...");
            return await WaitForGameExitAsync();
        }

        return false;
    }

    /// <summary>
    /// Apenas inicia o jogo sem monitoramento.
    /// </summary>
    /// <param name="saveNameToAutoLoad">Nome do save para auto-carregar (opcional).</param>
    /// <returns>True se o processo foi iniciado.</returns>
    public async Task<bool> LaunchAsync(string saveNameToAutoLoad = "")
    {
        return await StartGameAsync(saveNameToAutoLoad);
    }

    private async Task<bool> StartGameAsync(string saveNameToAutoLoad)
    {
        var steamUrl = BuildSteamUrl(saveNameToAutoLoad);

        _logger.LogDebug("Abrindo Steam URL: {Url}", steamUrl);

        try
        {
            var processStartInfo = new ProcessStartInfo
            {
                FileName = steamUrl,
                UseShellExecute = true,
                CreateNoWindow = true,
            };

            Process.Start(processStartInfo);

            _logger.LogInformation("Processo do jogo iniciado via Steam.");
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Falha ao iniciar o jogo via Steam. Verifique se o Steam está instalado.");
            return false;
        }
    }

    private async Task<bool> WaitForGameExitAsync()
    {
        _logger.LogInformation("Aguardando processo do jogo aparecer (timeout: {Timeout}s)...", MonitorTimeoutSeconds);

        var stopWatch = new Stopwatch();
        stopWatch.Start();

        Process? gameProcess = null;
        DateTime processStartTime = DateTime.MinValue;

        while (stopWatch.Elapsed < TimeSpan.FromSeconds(MonitorTimeoutSeconds))
        {
            gameProcess = FindGameProcess();

            if (gameProcess != null && gameProcess.Id > 0)
            {
                processStartTime = DateTime.Now;
                _logger.LogInformation("Processo do jogo encontrado. PID: {ProcessId}", gameProcess.Id);
                break;
            }

            await Task.Delay(MonitorPollIntervalMs);
        }

        if (gameProcess == null)
        {
            _logger.LogError("O processo do jogo não apareceu dentro do timeout de {Timeout} segundos.", MonitorTimeoutSeconds);
            return false;
        }

        if (stopWatch.Elapsed < TimeSpan.FromSeconds(10))
        {
            _logger.LogWarning("O jogo iniciou muito rapidamente (PID: {ProcessId}). Pode ter havido um crash.", gameProcess.Id);
        }

        gameProcess.WaitForExit();

        _logger.LogInformation("O jogador fechou o jogo. Processo finalizado.");
        return true;
    }

    private Process? FindGameProcess()
    {
        foreach (var processName in GameProcessNames)
        {
            var processes = Process.GetProcessesByName(processName);
            if (processes.Length > 0)
            {
                _logger.LogDebug("Processo do jogo encontrado: {ProcessName} (PID: {ProcessId})",
                    processName, processes[0].Id);
                return processes[0];
            }
        }

        return null;
    }

    private string BuildSteamUrl(string saveNameToAutoLoad)
    {
        var url = $"steam://rungameid/{AppId}";

        if (!string.IsNullOrWhiteSpace(saveNameToAutoLoad))
        {
            url += $"?save={saveNameToAutoLoad}";
        }

        return url;
    }
}