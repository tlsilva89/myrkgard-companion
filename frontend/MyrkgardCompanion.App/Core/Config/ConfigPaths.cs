namespace MyrkgardCompanion.App.Core.Config;

/// <summary>
/// Pasta de configuração (overlay.json com posição/tamanho/trava/opções, events.json com a agenda).
///
/// Modo portátil: a configuração mora em <c>config/</c> ao lado do executável, para o app abrir
/// sempre do jeito que o usuário deixou, inclusive se a pasta for copiada para outro lugar.
/// Ordem de escolha:
///  1. <c>MYRKGARD_CONFIG_DIR</c> (testes, ui-snapshot, instalações especiais);
///  2. <c>&lt;pasta do executável&gt;/config</c>, se der para escrever nela;
///  3. pasta do usuário: Windows <c>%APPDATA%\myrkgard</c>; Linux <c>$XDG_CONFIG_HOME/myrkgard</c> ou
///     <c>~/.config/myrkgard</c> (caso o executável esteja num lugar só de leitura, ex.: Program Files).
///
/// Ao entrar no modo portátil pela primeira vez, os arquivos que existirem na pasta do usuário são
/// copiados (sem sobrescrever), então ninguém perde posição e opções já ajustadas.
/// </summary>
public static class ConfigPaths
{
    public const string EnvVar = "MYRKGARD_CONFIG_DIR";
    public const string FolderName = "myrkgard";
    public const string PortableFolderName = "config";

    private static readonly Lazy<string> Resolved = new(Resolve);

    /// <summary>Pasta efetiva (resolvida uma vez por execução).</summary>
    public static string Directory => Resolved.Value;

    /// <summary>Verdadeiro quando a configuração está ao lado do executável.</summary>
    public static bool IsPortable =>
        string.Equals(Directory, PortableDirectory, StringComparison.OrdinalIgnoreCase);

    public static string File(string name) => Path.Combine(Directory, name);

    public static string PortableDirectory => Path.Combine(AppContext.BaseDirectory, PortableFolderName);

    /// <summary>Pasta do usuário conforme o sistema (local anterior ao modo portátil).</summary>
    public static string UserDirectory
    {
        get
        {
            if (OperatingSystem.IsWindows())
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), FolderName);
            var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            var root = !string.IsNullOrWhiteSpace(xdg)
                ? xdg
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
            return Path.Combine(root, FolderName);
        }
    }

    private static string Resolve()
    {
        var env = Environment.GetEnvironmentVariable(EnvVar);
        if (!string.IsNullOrWhiteSpace(env)) return env;

        var portable = PortableDirectory;
        if (IsWritable(portable))
        {
            MigrateFrom(UserDirectory, portable);
            return portable;
        }
        return UserDirectory;
    }

    private static bool IsWritable(string dir)
    {
        try
        {
            System.IO.Directory.CreateDirectory(dir);
            var probe = Path.Combine(dir, $".write-test-{Environment.ProcessId}");
            System.IO.File.WriteAllText(probe, string.Empty);
            System.IO.File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void MigrateFrom(string oldDir, string newDir)
    {
        try
        {
            if (!System.IO.Directory.Exists(oldDir)) return;
            foreach (var src in System.IO.Directory.EnumerateFiles(oldDir, "*.json"))
            {
                var dst = Path.Combine(newDir, Path.GetFileName(src));
                if (!System.IO.File.Exists(dst)) System.IO.File.Copy(src, dst);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // best-effort: sem migração o app só abre com as opções padrão
        }
    }
}
