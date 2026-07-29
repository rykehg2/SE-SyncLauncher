using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using SE_SyncLauncher.Helpers;
using SE_SyncLauncher.Models;
using SE_SyncLauncher.Services;

namespace SE_SyncLauncher;

/// <summary>
/// Orquestrador principal do Space Engineers Sync Launcher.
/// Executa o fluxo completo: configuração, validação, sincronização, lançamento e push.
/// </summary>
public static class Program
{
    // ============================================================
    // CONFIGURAÇÕES — carregadas de appsettings.json
    // ============================================================
    private static readonly IConfiguration Configuration = new ConfigurationBuilder()
        .SetBasePath(AppDomain.CurrentDomain.BaseDirectory)
        .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
        .Build();

    /// <summary>
    /// Ponto de entrada principal do launcher.
    /// </summary>
    /// <param name="args">Argumentos de linha de comando (ex: --silent).</param>
    /// <returns>Código de saída (0 = sucesso, 1 = erro).</returns>
    public static async Task<int> Main(string[] args)
    {
        var silentMode = IsSilentMode(args);
        Console.Title = "Space Engineers - Sync Companion Launcher";

        var log = new LogHelper();

        log.LogInformation("=============================================");
        log.LogInformation("  SPACE ENGINEERS - SYNC LAUNCHER C#        ");
        log.LogInformation("=============================================");

        if (silentMode)
        {
            log.LogInformation("[Silent Mode] Executando sem prompts interativos...");
        }

        try
        {
            // 1. Carregar configuração de appsettings.json
            var config = new LauncherConfig();
            Configuration.GetSection(LauncherConfig.SectionName).Bind(config);

            // 2. Detectar ou usar Steam ID
            var steamHelper = new SteamHelper(log.CreateLogger<SteamHelper>());
            var steamId = !string.IsNullOrWhiteSpace(config.SteamId64)
                ? config.SteamId64
                : await steamHelper.DetectSteamId64Async();

            if (string.IsNullOrWhiteSpace(steamId))
            {
                log.LogError(
                    "Steam ID não encontrado. Configure manualmente em appsettings.json ou certifique-se de que o Steam está em execução.");
                return 1;
            }

            config.SteamId64 = steamId;
            log.LogInformation("Steam ID: {SteamId}", steamId);

            var (isValid, errors) = config.Validate();
            if (!isValid)
            {
                LogValidationErrors(errors, log);
                return 1;
            }

            // 3. Validar ambiente
            if (!await ValidateEnvironmentAsync(config, log))
            {
                log.LogError("Validação de ambiente falhou. Corrija os erros e tente novamente.");
                return 1;
            }

            // 4. Setup serviços
            var fileHelper = new FileHelper(config, log.CreateLogger<FileHelper>());
            var gitService = new GitService(config, log.CreateLogger<GitService>());
            var saveManager = new SaveManager(config, fileHelper, log.CreateLogger<SaveManager>());
            var gameLauncher = new GameLauncher(config, log.CreateLogger<GameLauncher>());

            // 5. Backup dos saves locais (apenas os saves da lista)
            log.LogInformation("Criando backup dos saves atuais...");
            var gameSavesDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SpaceEngineers", "Saves", steamId);

            if (Directory.Exists(gameSavesDir))
            {
                foreach (var saveName in config.SaveWorldNames)
                {
                    var saveDir = Path.Combine(gameSavesDir, saveName);
                    if (Directory.Exists(saveDir))
                    {
                        await fileHelper.CreateBackupZipAsync(saveDir);
                    }
                }
            }

            // 6. Sincronizar com GitHub
            log.LogInformation("Verificando atualizações no GitHub...");
            if (!await gitService.PullAsync())
            {
                log.LogError("Falha ao sincronizar com GitHub. Abortando.");
                // Não restaura backup — apenas avisa (P9: rollback via aviso)
                return 1;
            }

            // 7. Extrair Saves
            log.LogInformation("Extraindo saves do repositório...");
            await saveManager.ExtractSavesFromRepoAsync();

            // 8. Registrar horário de início
            var sessionStart = DateTime.UtcNow;

            // 9. Iniciar Jogo
            log.LogInformation("Iniciando Space Engineers...");
            // Usa o primeiro save da lista para o parâmetro --load na Steam URL
            var firstSave = config.SaveWorldNames.Length > 0
                ? config.SaveWorldNames[0]
                : string.Empty;
            var gameResult = await gameLauncher.LaunchAndMonitorAsync(firstSave);

            if (!gameResult)
            {
                log.LogWarning("Jogo pode não ter iniciado corretamente.");
            }

            // 10. Verificar mudanças
            log.LogInformation("Verificando saves modificados...");
            var hasChanges = await saveManager.HasModifiedSavesAsync(sessionStart);

            if (hasChanges)
            {
                log.LogInformation("Compactando saves modificados...");
                await saveManager.CompressModifiedSavesAsync(sessionStart);

                var commitMsg = $"Auto-sync por {Environment.UserName} em {DateTime.Now:dd/MM/yyyy HH:mm}";
                log.LogInformation("Enviando alterações para o GitHub...");

                if (await gitService.PushChangesAsync(commitMsg))
                {
                    log.LogInformation("Saves sincronizados com sucesso!");
                }
                else
                {
                    log.LogError("Falha ao enviar alterações para o GitHub. Seus saves estão seguros no backup.");
                    // P9: Apenas avisa o usuário, sem rollback automático
                }
            }
            else
            {
                log.LogInformation("Nenhuma alteração detectada.");
            }

            return 0;
        }
        catch (Exception ex)
        {
            log.LogError("Erro fatal", ex);
            return 1;
        }
        finally
        {
            if (!silentMode)
            {
                Console.WriteLine("\nPressione qualquer tecla para encerrar...");
                Console.ReadKey();
            }
        }
    }

    /// <summary>
    /// Verifica se o modo silencioso foi ativado via argumento de linha de comando.
    /// No modo silencioso, o launcher executa sem prompts interativos, ideal para
    /// integração com scripts ou Steam launch options.
    /// </summary>
    /// <param name="args">Argumentos de linha de comando recebidos pelo programa.</param>
    /// <returns>True se o argumento --silent foi passado (case-insensitive); false caso contrário.</returns>
    private static bool IsSilentMode(string[] args)
    {
        return args.Contains("--silent", StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Valida o ambiente de execução (Git instalado, diretórios existentes, etc).
    /// </summary>
    /// <param name="config">Configuração do launcher.</param>
    /// <param name="log">Logger para registro de eventos.</param>
    /// <returns>True se todas as validações passaram.</returns>
    private static async Task<bool> ValidateEnvironmentAsync(LauncherConfig config, LogHelper log)
    {
        var valid = true;

        // Verificar se RepoPath existe
        if (!Directory.Exists(config.RepoPath))
        {
            log.LogError("Repositório não encontrado: {Path}", config.RepoPath);
            valid = false;
        }

        // Verificar se Git está instalado
        var gitCheck = await RunCommandAsync("git", "--version");
        if (gitCheck.ExitCode != 0)
        {
            log.LogError("Git não encontrado ou não está no PATH. Instale o Git e adicione ao PATH.");
            valid = false;
        }
        else
        {
            log.LogInformation("Git instalado: {Version}", gitCheck.Output.Trim());
        }

        // Verificar/criar diretório de saves do jogo
        var gameSavesDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SpaceEngineers", "Saves", config.SteamId64);

        if (!Directory.Exists(gameSavesDir))
        {
            log.LogWarning("Diretório de saves do jogo não existe (será criado na primeira execução): {Path}", gameSavesDir);
        }

        // Verificar/criar diretório de saves no repositório
        var repoSavesDir = Path.Combine(config.RepoPath, "Saves");
        if (!Directory.Exists(repoSavesDir))
        {
            log.LogInformation("Criando diretório de saves no repositório: {Path}", repoSavesDir);
            Directory.CreateDirectory(repoSavesDir);
        }

        return valid;
    }

    /// <summary>
    /// Exibe os erros de validação formatados com caixa decorativa no log.
    /// As mensagens são claras e acionáveis para guiar o usuário na correção.
    /// </summary>
    /// <param name="errors">Lista de erros de validação.</param>
    /// <param name="log">Logger para registro de eventos.</param>
    private static void LogValidationErrors(string[] errors, LogHelper log)
    {
        log.LogError("╔══════════════════════════════════════════════════════╗");
        log.LogError("║          ERROS DE CONFIGURAÇÃO                      ║");
        log.LogError("╚══════════════════════════════════════════════════════╝");

        foreach (var error in errors)
        {
            log.LogError("  ❌ {Error}", error);
        }

        Console.WriteLine();
        log.LogError("Corrija o arquivo appsettings.json e tente novamente.");
    }

    /// <summary>
    /// Executa um comando externo e retorna o resultado.
    /// </summary>
    /// <param name="fileName">Nome do executável.</param>
    /// <param name="arguments">Argumentos do comando.</param>
    /// <returns>Tupla contendo exit code, output e error.</returns>
    private static async Task<(int ExitCode, string Output, string Error)> RunCommandAsync(
        string fileName,
        string arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        try
        {
            using var process = Process.Start(startInfo);
            if (process == null)
            {
                return (1, string.Empty, string.Empty);
            }

            await process.WaitForExitAsync();
            var output = await process.StandardOutput.ReadToEndAsync();
            var error = await process.StandardError.ReadToEndAsync();

            return (process.ExitCode, output, error);
        }
        catch (Exception)
        {
            return (1, string.Empty, string.Empty);
        }
    }
}
