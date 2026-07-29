namespace SE_SyncLauncher.Models;

/// <summary>
/// Modelo de configuração do Launcher do SE-Sync.
/// </summary>
public class LauncherConfig
{
    public const string SectionName = "Launcher";

    public string RepoPath { get; set; } = string.Empty;

    /// <summary>
    /// Lista de nomes de saves separados por ponto e vírgula (;).
    /// Exemplo: "NossoMundoCoop;OutroMundo"
    /// </summary>
    public string SaveWorldName { get; set; } = string.Empty;

    /// <summary>
    /// Lista de nomes de saves parseada a partir de SaveWorldName.
    /// </summary>
    public string[] SaveWorldNames => string.IsNullOrWhiteSpace(SaveWorldName)
        ? Array.Empty<string>()
        : SaveWorldName.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public string SteamId64 { get; set; } = string.Empty;
    public bool AutoDetectSteamId { get; set; } = true;
    public bool EnableBlueprints { get; set; } = false;
    public string GitBranch { get; set; } = "main";
    public bool BackupEnabled { get; set; } = true;

    /// <summary>
    /// Número máximo de backups a manter por save (default: 10).
    /// </summary>
    public int BackupRetention { get; set; } = 10;

    public bool CheckForUpdates { get; set; } = true;

    /// <summary>
    /// Valida a configuração do Launcher.
    /// </summary>
    /// <returns>Tupla contendo um bool indicando se é válido e um array de mensagens de erro.</returns>
    public (bool IsValid, string[] Errors) Validate()
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(RepoPath))
            errors.Add("RepoPath não pode ser vazio.");
        else if (!Path.IsPathRooted(RepoPath))
            errors.Add("RepoPath deve ser um caminho absoluto.");

        if (!string.IsNullOrWhiteSpace(SteamId64) && SteamId64.Length != 17)
            errors.Add("SteamId64 deve ter 17 dígitos (formato Steam ID 64).");

        if (string.IsNullOrWhiteSpace(GitBranch))
            errors.Add("GitBranch não pode ser vazio.");

        if (BackupRetention < 1)
            errors.Add("BackupRetention deve ser >= 1.");

        if (string.IsNullOrWhiteSpace(SaveWorldName))
            errors.Add("SaveWorldName não pode ser vazio.");

        return (errors.Count == 0, errors.ToArray());
    }
}