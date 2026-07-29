using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using SE_SyncLauncher.Models;

namespace SE_SyncLauncher.Services;

/// <summary>
/// Serviço de operações Git para o repositório local.
/// </summary>
public class GitService
{
    private readonly LauncherConfig _config;
    private readonly ILogger<GitService> _logger;
    private const int TimeoutSeconds = 60;

    public GitService(LauncherConfig config, ILogger<GitService> logger)
    {
        _config = config;
        _logger = logger;
    }

    /// <summary>
    /// Executa pull do branch especificado no repositório.
    /// </summary>
    /// <returns>True se o pull foi bem-sucedido, false caso contrário.</returns>
    public async Task<bool> PullAsync()
    {
        if (!await IsRepoConfiguredAsync())
        {
            _logger.LogError("Repositório não configurado. Não é possível executar pull.");
            return false;
        }

        var result = await RunGitCommandAsync($"pull origin {_config.GitBranch}");

        if (result.ExitCode == 0)
        {
            _logger.LogInformation("Pull executado com sucesso.");
        }
        else
        {
            _logger.LogError("Falha no pull: {Error}", result.Error);
        }

        return result.ExitCode == 0;
    }

    /// <summary>
    /// Adiciona, commita e push das alterações para o repositório remoto.
    /// </summary>
    /// <param name="commitMessage">Mensagem do commit.</param>
    /// <returns>True se todas as operações foram bem-sucedidas.</returns>
    public async Task<bool> PushChangesAsync(string commitMessage)
    {
        if (!await IsRepoConfiguredAsync())
        {
            _logger.LogError("Repositório não configurado. Não é possível push.");
            return false;
        }

        var addResult = await RunGitCommandAsync("add .");
        if (addResult.ExitCode != 0)
        {
            _logger.LogError("Falha ao executar git add: {Error}", addResult.Error);
            return false;
        }

        var commitResult = await RunGitCommandAsync($"commit -m \"{commitMessage}\"");
        if (commitResult.ExitCode != 0 && !string.IsNullOrEmpty(commitResult.Output) &&
            commitResult.Output.Contains("nothing to commit"))
        {
            _logger.LogWarning("Nada para commitar. Ignorando.");
            return true;
        }

        if (commitResult.ExitCode != 0)
        {
            _logger.LogError("Falha ao executar git commit: {Error}", commitResult.Error);
            return false;
        }

        _logger.LogInformation("Commit realizado com sucesso.");

        var pushResult = await RunGitCommandAsync($"push origin {_config.GitBranch}");
        if (pushResult.ExitCode == 0)
        {
            _logger.LogInformation("Push executado com sucesso.");
        }
        else
        {
            _logger.LogError("Falha no push: {Error}", pushResult.Error);
        }

        return pushResult.ExitCode == 0;
    }

    /// <summary>
    /// Obtém o hash do commit atual (HEAD).
    /// </summary>
    /// <returns>O hash do commit atual, ou string vazia em caso de erro.</returns>
    public async Task<string> GetCurrentHashAsync()
    {
        if (!await IsRepoConfiguredAsync())
        {
            _logger.LogError("Repositório não configurado. Não é possível obter hash.");
            return string.Empty;
        }

        var result = await RunGitCommandAsync("rev-parse HEAD");
        if (result.ExitCode == 0)
        {
            return result.Output.Trim();
        }

        _logger.LogError("Falha ao obter hash do HEAD: {Error}", result.Error);
        return string.Empty;
    }

    /// <summary>
    /// Verifica se o diretório do repositório está configurado corretamente.
    /// </summary>
    /// <returns>True se o diretório é um repositório Git válido.</returns>
    public async Task<bool> IsRepoConfiguredAsync()
    {
        if (string.IsNullOrWhiteSpace(_config.RepoPath) || !Directory.Exists(_config.RepoPath))
        {
            _logger.LogError("Diretório do repositório não existe: {Path}", _config.RepoPath);
            return false;
        }

        var result = await RunGitCommandAsync("rev-parse --git-dir");
        if (result.ExitCode != 0)
        {
            _logger.LogError("Diretório não é um repositório Git válido: {Path}", _config.RepoPath);
            return false;
        }

        return true;
    }

    private async Task<(int ExitCode, string Output, string Error)> RunGitCommandAsync(string arguments)
    {
        _logger.LogDebug("Executando comando Git: {Arguments} em {WorkingDir}",
            arguments, _config.RepoPath);

        var processStartInfo = new ProcessStartInfo
        {
            FileName = "git",
            Arguments = arguments,
            WorkingDirectory = _config.RepoPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        var timeout = TimeSpan.FromSeconds(TimeoutSeconds);

        try
        {
            using var process = Process.Start(processStartInfo);

            if (process == null)
            {
                _logger.LogError("Falha ao iniciar processo Git. Verifique se o Git está instalado.");
                return (1, string.Empty, "Falha ao iniciar processo Git.");
            }

            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();

            var completedTask = await Task.WhenAny(
                process.WaitForExitAsync().ContinueWith(_ => Task.CompletedTask),
                Task.Delay(timeout));

            if (completedTask == Task.Delay(timeout))
            {
                _logger.LogWarning("Timeout ao executar comando Git: {Arguments}", arguments);
                process.Kill(true);
                return (1, string.Empty, "Timeout ao executar comando Git.");
            }

            await process.WaitForExitAsync();

            var output = await outputTask;
            var error = await errorTask;

            _logger.LogDebug("Comando Git concluído. ExitCode: {ExitCode}", process.ExitCode);

            return (process.ExitCode, output, error);
        }
        catch (Win32Exception ex)
        {
            _logger.LogError(ex, "Erro ao executar Git. Verifique se o Git está no PATH.");
            return (1, string.Empty, $"Git não encontrado: {ex.Message}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro inesperado ao executar comando Git: {Arguments}", arguments);
            return (1, string.Empty, ex.Message);
        }
    }
}