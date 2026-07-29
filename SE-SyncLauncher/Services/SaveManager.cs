using System.IO.Compression;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using SE_SyncLauncher.Helpers;
using SE_SyncLauncher.Models;

namespace SE_SyncLauncher.Services;

/// <summary>
/// Serviço de gerenciamento de saves do Space Engineers.
/// </summary>
public class SaveManager
{
    private readonly LauncherConfig _config;
    private readonly FileHelper _fileHelper;
    private readonly ILogger<SaveManager> _logger;
    private readonly string _gameSavesPath;
    private readonly string _repoSavesPath;

    /// <summary>
    /// Inicializa uma nova instância de SaveManager.
    /// </summary>
    /// <param name="config">Configuração do launcher.</param>
    /// <param name="fileHelper">Helper de arquivos.</param>
    /// <param name="logger">Logger para registro de eventos.</param>
    public SaveManager(LauncherConfig config, FileHelper fileHelper, ILogger<SaveManager> logger)
    {
        _config = config;
        _fileHelper = fileHelper;
        _logger = logger;
        _gameSavesPath = GetGameSavesPath();
        _repoSavesPath = GetRepoDir();
    }

    /// <summary>
    /// Extrai saves do repositório local para o diretório de saves do jogo.
    /// </summary>
    /// <returns>True se pelo menos um save foi extraído com sucesso.</returns>
    public async Task<bool> ExtractSavesFromRepoAsync()
    {
        var extracted = false;

        foreach (var saveName in _config.SaveWorldNames)
        {
            var zipFile = Path.Combine(_repoSavesPath, saveName + ".zip");

            if (!File.Exists(zipFile))
            {
                _logger.LogWarning("ZIP do save não encontrado no repositório: {ZipFile}", zipFile);
                continue;
            }

            var destPath = Path.Combine(_gameSavesPath, saveName);

            try
            {
                // Backup ZIP do save atual (com timestamp no nome)
                if (_config.BackupEnabled)
                {
                    _logger.LogInformation("Criando backup ZIP antes de extrair: {SaveName}", saveName);
                    await _fileHelper.CreateBackupZipAsync(destPath);
                }

                var extractSuccess = await _fileHelper.ExtractZipAsync(zipFile, destPath);
                if (!extractSuccess)
                {
                    _logger.LogWarning("Falha ao extrair: {ZipFile}", zipFile);
                    continue;
                }

                _logger.LogInformation("Save extraído: {ZipName}", saveName);

                ConfigureSaveForMultiplayer(destPath);

                extracted = true;
            }
            catch (IOException ex)
            {
                _logger.LogWarning(ex, "Falha ao processar save: {ZipName}", saveName);
            }
            catch (UnauthorizedAccessException ex)
            {
                _logger.LogWarning(ex, "Acesso negado ao extrair: {ZipName}", saveName);
            }
            catch (InvalidDataException ex)
            {
                _logger.LogWarning(ex, "ZIP corrompido: {ZipName}", saveName);
            }
        }

        _logger.LogInformation("Extração concluída: {Count} save(s) processado(s).", _config.SaveWorldNames.Length);
        return extracted;
    }

    /// <summary>
    /// Configura um save para multiplayer, ajustando OnlineMode e MaxPlayers no XML.
    /// </summary>
    /// <param name="saveFolderPath">Caminho da pasta do save.</param>
    public void ConfigureSaveForMultiplayer(string saveFolderPath)
    {
        var sbcPath = Path.Combine(saveFolderPath, "Sandbox.sbc");

        if (!File.Exists(sbcPath))
        {
            _logger.LogWarning("Sandbox.sbc não encontrado em: {Path}", saveFolderPath);
            return;
        }

        try
        {
            var doc = XDocument.Load(sbcPath);
            var root = doc.Root!;

            var onlineMode = root.Element("OnlineMode");
            if (onlineMode != null)
            {
                onlineMode.Value = "FRIENDS";
            }
            else
            {
                onlineMode = new XElement("OnlineMode", "FRIENDS");
                root.Add(onlineMode);
            }

            var maxPlayers = root.Element("MaxPlayers");
            if (maxPlayers != null)
            {
                maxPlayers.Value = "2";
            }
            else
            {
                maxPlayers = new XElement("MaxPlayers", "2");
                root.Add(maxPlayers);
            }

            doc.Save(sbcPath);
            _logger.LogInformation("Save configurado para multiplayer: {Path}", saveFolderPath);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Falha ao configurar multiplayer em: {Path}", saveFolderPath);
        }
    }

    /// <summary>
    /// Compacta saves modificados do jogo para o repositório local.
    /// </summary>
    /// <param name="sessionStart">Data de início da sessão para verificar modificações.</param>
    /// <returns>True se houve pelo menos uma modificação compactada.</returns>
    public async Task<bool> CompressModifiedSavesAsync(DateTime sessionStart)
    {
        var hasModified = false;

        if (!Directory.Exists(_gameSavesPath))
        {
            return false;
        }

        // Compacta apenas saves da lista SaveWorldNames (e que existam no diretório do jogo)
        foreach (var saveName in _config.SaveWorldNames)
        {
            var saveFolder = Path.Combine(_gameSavesPath, saveName);

            if (!Directory.Exists(saveFolder))
            {
                continue;
            }

            var zipPath = Path.Combine(_repoSavesPath, saveName + ".zip");

            try
            {
                var modified = await _fileHelper.HasModifiedFilesAsync(saveFolder, sessionStart);
                if (modified)
                {
                    await _fileHelper.CompressDirectoryAsync(saveFolder, zipPath);
                    _logger.LogInformation("Save compactado: {SaveName}", saveName);
                    hasModified = true;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Falha ao compactar save: {SaveName}", saveName);
            }
        }

        return hasModified;
    }

    /// <summary>
    /// Verifica se há saves modificados após uma data específica.
    /// </summary>
    /// <param name="sessionStart">Data de início da sessão para comparação.</param>
    /// <returns>True se algum save foi modificado.</returns>
    public async Task<bool> HasModifiedSavesAsync(DateTime sessionStart)
    {
        if (!Directory.Exists(_gameSavesPath))
        {
            return false;
        }

        // Verifica apenas saves da lista SaveWorldNames
        foreach (var saveName in _config.SaveWorldNames)
        {
            var saveFolder = Path.Combine(_gameSavesPath, saveName);

            if (!Directory.Exists(saveFolder))
            {
                continue;
            }

            var modified = await _fileHelper.HasModifiedFilesAsync(saveFolder, sessionStart);
            if (modified)
            {
                return true;
            }
        }

        return false;
    }

    private string GetGameSavesPath()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "SpaceEngineers", "Saves", _config.SteamId64);
    }

    private string GetRepoDir()
    {
        return Path.Combine(_config.RepoPath, "Saves");
    }
}