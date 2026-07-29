using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace SE_SyncLauncher.Helpers;

/// <summary>
/// Helper para detectar o Steam ID 64 do usuário a partir do registro do Windows e arquivos de configuração do Steam.
/// </summary>
public class SteamHelper
{
    private readonly ILogger<SteamHelper> _logger;

    /// <summary>
    /// Caminho para o arquivo loginusers.vdf do Steam.
    /// </summary>
    private static readonly string LoginUsersVdfPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        "Steam", "config", "loginusers.vdf");

    /// <summary>
    /// Inicializa uma nova instância de SteamHelper.
    /// </summary>
    /// <param name="logger">Logger para registro de eventos.</param>
    public SteamHelper(ILogger<SteamHelper> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Detecta o Steam ID 64 do jogador atual, tentando registro do Windows primeiro e depois o arquivo loginusers.vdf.
    /// </summary>
    /// <returns>O Steam ID 64 detectado, ou null se não for possível detectar.</returns>
    [SupportedOSPlatform("windows")]
    public async Task<string?> DetectSteamId64Async()
    {
        // 1. Tentar via registro do Windows (Steam ActiveProcess)
        var fromRegistry = await DetectSteamIdFromRegistryAsync();
        if (!string.IsNullOrEmpty(fromRegistry))
        {
            _logger.LogInformation("Steam ID detectado via registro do Windows: {MaskedId}", MaskSteamId(fromRegistry));
            return fromRegistry;
        }

        // 2. Tentar via arquivo loginusers.vdf
        var fromVdf = await DetectSteamIdFromLoginUsersVdfAsync();
        if (!string.IsNullOrEmpty(fromVdf))
        {
            _logger.LogInformation("Steam ID detectado via loginusers.vdf: {MaskedId}", MaskSteamId(fromVdf));
            return fromVdf;
        }

        // 3. Ambos falharam
        _logger.LogWarning("Não foi possível detectar Steam ID automaticamente. Configure manualmente em appsettings.json.");
        return null;
    }

    /// <summary>
    /// Detecta o Steam ID 64 a partir do registro do Windows.
    /// Lê HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess\SteamUser.
    /// </summary>
    /// <returns>O Steam ID 64 em formato string, ou null se não encontrado.</returns>
    [SupportedOSPlatform("windows")]
    public Task<string?> DetectSteamIdFromRegistryAsync()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess");
            if (key == null)
            {
                _logger.LogDebug("Chave de registro Steam ActiveProcess não encontrada.");
                return Task.FromResult<string?>(null);
            }

            // Tenta DWORD (32-bit) primeiro
            var value = key.GetValue("SteamUser");
            if (value == null)
            {
                _logger.LogDebug("Valor SteamUser não encontrado no registro.");
                return Task.FromResult<string?>(null);
            }

            string steamId;
            if (value is int intValue)
            {
                // DWORD — Steam ID antigo (32-bit) ou parte de um QWORD
                steamId = ((long)intValue).ToString();
            }
            else if (value is long longValue)
            {
                // QWORD — Steam ID 64
                steamId = longValue.ToString();
            }
            else
            {
                // String
                steamId = value.ToString()!;
            }

            if (IsValidSteamId64(steamId))
            {
                return Task.FromResult<string?>(steamId);
            }

            _logger.LogDebug("Valor SteamUser encontrado ({Value}) mas não é um Steam ID 64 válido.", steamId);
            return Task.FromResult<string?>(null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Erro ao ler Steam ID do registro do Windows.");
            return Task.FromResult<string?>(null);
        }
    }

    /// <summary>
    /// Detecta o Steam ID 64 a partir do arquivo loginusers.vdf do Steam.
    /// Procura a entrada com "MostRecent" "1" e extrai o Steam ID (chave da entrada).
    /// </summary>
    /// <returns>O Steam ID 64, ou null se não encontrado.</returns>
    public Task<string?> DetectSteamIdFromLoginUsersVdfAsync()
    {
        try
        {
            if (!File.Exists(LoginUsersVdfPath))
            {
                _logger.LogDebug("Arquivo loginusers.vdf não encontrado em: {Path}", LoginUsersVdfPath);
                return Task.FromResult<string?>(null);
            }

            var content = File.ReadAllText(LoginUsersVdfPath);
            var steamId = ParseVdfForMostRecentUser(content);

            if (!string.IsNullOrEmpty(steamId))
            {
                return Task.FromResult<string?>(steamId);
            }

            _logger.LogDebug("Nenhum usuário com MostRecent=1 encontrado no loginusers.vdf.");
            return Task.FromResult<string?>(null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Erro ao ler arquivo loginusers.vdf.");
            return Task.FromResult<string?>(null);
        }
    }

    /// <summary>
    /// Valida se uma string é um Steam ID 64 válido (17 dígitos, começando com 7656).
    /// </summary>
    /// <param name="steamId">String a ser validada.</param>
    /// <returns>True se for um Steam ID 64 válido.</returns>
    public static bool IsValidSteamId64(string? steamId)
    {
        if (string.IsNullOrEmpty(steamId))
            return false;

        if (steamId.Length != 17)
            return false;

        if (!steamId.StartsWith("7656"))
            return false;

        return long.TryParse(steamId, out _);
    }

    /// <summary>
    /// Mascara parcialmente o Steam ID para exibição nos logs por segurança.
    /// Exemplo: "76561198012345678" → "7656****5678"
    /// </summary>
    /// <param name="steamId">Steam ID completo.</param>
    /// <returns>Steam ID mascarado.</returns>
    private static string MaskSteamId(string steamId)
    {
        if (steamId.Length <= 8)
            return steamId;

        var prefix = steamId[..4];
        var suffix = steamId[^4..];
        var maskLength = steamId.Length - 8;
        return $"{prefix}{new string('*', maskLength)}{suffix}";
    }

    /// <summary>
    /// Faz o parse manual do arquivo loginusers.vdf para encontrar o usuário mais recente.
    /// Procura por entradas no formato:
    /// <code>
    /// "76561198012345678"
    /// {
    ///     "AccountName"  "username"
    ///     "MostRecent"   "1"
    ///     ...
    /// }
    /// </code>
    /// </summary>
    /// <param name="vdfContent">Conteúdo do arquivo VDF.</param>
    /// <returns>O Steam ID do usuário mais recente, ou null se não encontrado.</returns>
    private static string? ParseVdfForMostRecentUser(string vdfContent)
    {
        var lines = vdfContent.Split('\n');

        string? currentSteamId = null;
        var insideBlock = false;

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();

            if (string.IsNullOrEmpty(line) || line.StartsWith("//"))
                continue;

            // Detectar início de bloco: "76561198012345678"
            if (line.StartsWith("\"") && line.Contains('{'))
            {
                var id = ExtractQuotedValue(line);
                if (id != null && IsValidSteamId64(id))
                {
                    currentSteamId = id;
                    insideBlock = true;
                }
                continue;
            }

            // Detectar fim de bloco
            if (line == "}" && insideBlock)
            {
                currentSteamId = null;
                insideBlock = false;
                continue;
            }

            // Dentro de um bloco de usuário, procurar MostRecent
            if (insideBlock && currentSteamId != null)
            {
                if (line.Contains("MostRecent"))
                {
                    var value = ExtractLastQuotedValue(line);
                    if (value == "1")
                    {
                        return currentSteamId;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Extrai o valor entre aspas de uma linha no formato "chave" "valor".
    /// </summary>
    /// <param name="line">Linha do arquivo VDF.</param>
    /// <returns>O primeiro valor entre aspas encontrado, ou null.</returns>
    private static string? ExtractQuotedValue(string line)
    {
        var firstQuote = line.IndexOf('"');
        if (firstQuote < 0)
            return null;

        var secondQuote = line.IndexOf('"', firstQuote + 1);
        if (secondQuote < 0)
            return null;

        return line[(firstQuote + 1)..secondQuote];
    }

    /// <summary>
    /// Extrai o último valor entre aspas de uma linha (o valor, não a chave).
    /// Para uma linha como "MostRecent" "1", retorna "1".
    /// </summary>
    /// <param name="line">Linha do arquivo VDF.</param>
    /// <returns>O último valor entre aspas, ou null.</returns>
    private static string? ExtractLastQuotedValue(string line)
    {
        var lastQuote = line.LastIndexOf('"');
        if (lastQuote < 0)
            return null;

        var secondLastQuote = line.LastIndexOf('"', lastQuote - 1);
        if (secondLastQuote < 0)
            return null;

        return line[(secondLastQuote + 1)..lastQuote];
    }
}