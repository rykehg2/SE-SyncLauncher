using System.IO.Compression;
using Microsoft.Extensions.Logging;
using SE_SyncLauncher.Models;

namespace SE_SyncLauncher.Helpers;

/// <summary>
/// Helper para operações de arquivos e diretórios, incluindo backup em ZIP e compactação.
/// </summary>
public class FileHelper
{
    private readonly LauncherConfig _config;
    private readonly ILogger<FileHelper> _logger;

    /// <summary>
    /// Inicializa uma nova instância de FileHelper.
    /// </summary>
    /// <param name="config">Configuração do launcher.</param>
    /// <param name="logger">Logger para registro de eventos.</param>
    public FileHelper(LauncherConfig config, ILogger<FileHelper> logger)
    {
        _config = config;
        _logger = logger;
    }

    // ============================================================
    // BACKUP (ZIP com data/hora)
    // ============================================================

    /// <summary>
    /// Cria backup em ZIP de um diretório de save com timestamp no nome.
    /// Formato do arquivo: "yyyy-MM-dd-HH-mm-{saveName}.zip"
    /// </summary>
    /// <param name="saveDirPath">Caminho do diretório do save.</param>
    /// <returns>Caminho do arquivo ZIP criado, ou null se falhou.</returns>
    public async Task<string?> CreateBackupZipAsync(string saveDirPath)
    {
        if (!_config.BackupEnabled)
        {
            _logger.LogDebug("Backup desabilitado, pulando: {Path}", saveDirPath);
            return null;
        }

        if (!Directory.Exists(saveDirPath))
        {
            _logger.LogWarning("Diretório de save não existe para backup: {Path}", saveDirPath);
            return null;
        }

        try
        {
            var saveName = Path.GetFileName(saveDirPath);
            var timestamp = DateTime.Now.ToString("yyyy-MM-dd-HH-mm");
            var zipFileName = $"{timestamp}-{saveName}.zip";
            var zipPath = Path.Combine(Path.GetDirectoryName(saveDirPath)!, zipFileName);

            // Se já existir um zip com este timestamp + nome (colisão teórica), não recria
            if (File.Exists(zipPath))
            {
                _logger.LogWarning("Backup ZIP já existe (colisão de timestamp): {Path}", zipPath);
                return null;
            }

            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                foreach (var file in Directory.GetFiles(saveDirPath, "*", SearchOption.AllDirectories))
                {
                    var relativePath = Path.GetRelativePath(saveDirPath, file);
                    archive.CreateEntryFromFile(file, relativePath);
                }
            }

            _logger.LogInformation("Backup ZIP criado: {Path}", zipPath);

            // Aplica retenção: remove backups excedentes (mais antigos primeiro)
            await PruneBackupsByRetentionAsync(saveDirPath);

            return zipPath;
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogError(ex, "Sem permissão para criar backup ZIP em: {Path}", saveDirPath);
            return null;
        }
        catch (IOException ex)
        {
            _logger.LogError(ex, "Erro de E/S ao criar backup ZIP (disco cheio?): {Path}", saveDirPath);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Falha inesperada ao criar backup ZIP: {Path}", saveDirPath);
            return null;
        }
    }

    /// <summary>
    /// Remove backups ZIP excedentes mantendo no máximo BackupRetention por save.
    /// Mantém os mais recentes, remove os mais antigos.
    /// </summary>
    /// <param name="saveDirPath">Caminho do save para filtrar os backups.</param>
    private async Task PruneBackupsByRetentionAsync(string saveDirPath)
    {
        var saveName = Path.GetFileName(saveDirPath);
        var saveParent = Path.GetDirectoryName(saveDirPath)!;
        var zipSuffix = $"-{saveName}.zip";

        // Lista todos os ZIPs que terminam com "-{saveName}.zip" (backups deste save)
        var backupFiles = Directory.GetFiles(saveParent, $"*{zipSuffix}")
            .Select(f => new FileInfo(f))
            .OrderBy(f => f.CreationTime) // mais antigo primeiro
            .ToList();

        if (backupFiles.Count <= _config.BackupRetention)
            return;

        var toRemove = backupFiles.Count - _config.BackupRetention;
        for (var i = 0; i < toRemove && i < backupFiles.Count; i++)
        {
            try
            {
                backupFiles[i].Delete();
                _logger.LogDebug("Backup antigo removido: {Name}", backupFiles[i].Name);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Falha ao remover backup antigo: {Name}", backupFiles[i].Name);
            }
        }
    }

    // ============================================================
    // COMPACTAÇÃO / EXTRAÇÃO
    // ============================================================

    /// <summary>
    /// Compacta o conteúdo de uma pasta em um arquivo ZIP.
    /// </summary>
    /// <param name="sourceDirectory">Pasta a ser compactada.</param>
    /// <param name="zipPath">Caminho do arquivo ZIP de saída.</param>
    /// <returns>True se a compactação foi bem-sucedida.</returns>
    public async Task<bool> CompressDirectoryAsync(string sourceDirectory, string zipPath)
    {
        try
        {
            if (File.Exists(zipPath))
            {
                File.Delete(zipPath);
            }

            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                foreach (var file in Directory.GetFiles(sourceDirectory, "*", SearchOption.AllDirectories))
                {
                    var relativePath = Path.GetRelativePath(sourceDirectory, file);
                    archive.CreateEntryFromFile(file, relativePath);
                }
            }

            _logger.LogDebug("Compactação concluída: {ZipPath}", zipPath);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Falha ao compactar {Directory} em {Zip}", sourceDirectory, zipPath);
            return false;
        }
    }

    /// <summary>
    /// Extrai um arquivo ZIP para um diretório de destino.
    /// </summary>
    /// <param name="zipPath">Caminho do arquivo ZIP.</param>
    /// <param name="destinationPath">Diretório de destino.</param>
    /// <returns>True se a extração foi bem-sucedida.</returns>
    public async Task<bool> ExtractZipAsync(string zipPath, string destinationPath)
    {
        try
        {
            if (Directory.Exists(destinationPath))
            {
                Directory.Delete(destinationPath, true);
            }

            Directory.CreateDirectory(destinationPath);

            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Read))
            {
                archive.ExtractToDirectory(destinationPath);
            }

            _logger.LogDebug("Extração concluída: {Destination}", destinationPath);
            return true;
        }
        catch (InvalidDataException ex)
        {
            _logger.LogWarning(ex, "ZIP corrompido: {ZipPath}", zipPath);
            return false;
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "Acesso negado ao extrair para: {Path}", destinationPath);
            return false;
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Erro de E/S ao extrair: {Path}", destinationPath);
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Falha ao extrair ZIP {ZipPath}", zipPath);
            return false;
        }
    }

    /// <summary>
    /// Verifica se algum arquivo na pasta foi modificado após uma data.
    /// </summary>
    /// <param name="folderPath">Pasta a verificar.</param>
    /// <param name="cutoffDate">Data limite para comparação de LastWriteTime.</param>
    /// <returns>True se algum arquivo foi modificado após a data.</returns>
    public async Task<bool> HasModifiedFilesAsync(string folderPath, DateTime cutoffDate)
    {
        try
        {
            if (!Directory.Exists(folderPath))
            {
                return false;
            }

            var files = Directory.GetFiles(folderPath, "*", SearchOption.AllDirectories);
            return files.Any(f => File.GetLastWriteTimeUtc(f) > cutoffDate);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Falha ao verificar arquivos modificados em {Path}", folderPath);
            return false;
        }
    }

    /// <summary>
    /// Verifica se um diretório existe.
    /// </summary>
    /// <param name="path">Caminho do diretório.</param>
    /// <returns>True se o diretório existir.</returns>
    public Task<bool> DirectoryExistsAsync(string path)
    {
        return Task.FromResult(Directory.Exists(path));
    }

    /// <summary>
    /// Obtém arquivos de um diretório com um padrão de busca.
    /// </summary>
    /// <param name="path">Caminho do diretório.</param>
    /// <param name="pattern">Padrão de busca (ex: "*.zip").</param>
    /// <returns>Array de caminhos dos arquivos encontrados.</returns>
    public Task<string[]> GetFilesAsync(string path, string pattern)
    {
        try
        {
            return Task.FromResult(Directory.GetFiles(path, pattern));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Falha ao listar arquivos em {Path} com padrão {Pattern}", path, pattern);
            return Task.FromResult(Array.Empty<string>());
        }
    }

    // ============================================================
    // MÉTODOS PRIVADOS
    // ============================================================

    /// <summary>
    /// Copia um diretório recursivamente para um destino.
    /// </summary>
    /// <param name="sourceDir">Diretório de origem.</param>
    /// <param name="destDir">Diretório de destino.</param>
    private void CopyDirectoryRecursive(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);

        foreach (var file in Directory.GetFiles(sourceDir))
        {
            var destFile = Path.Combine(destDir, Path.GetFileName(file));
            File.Copy(file, destFile, true);
        }

        foreach (var subDir in Directory.GetDirectories(sourceDir))
        {
            var destSubDir = Path.Combine(destDir, Path.GetFileName(subDir));
            CopyDirectoryRecursive(subDir, destSubDir);
        }
    }
}