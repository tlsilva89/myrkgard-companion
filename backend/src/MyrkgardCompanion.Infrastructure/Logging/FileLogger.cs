using System.Collections.Concurrent;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MyrkgardCompanion.Infrastructure.Logging;

/// <summary>
/// Log em arquivo, um por dia, guardado por no máximo alguns dias. Serve para olhar depois o que o app
/// viu durante uma sessão de jogo — no Windows ele nem tem console, e no Linux quem abre pelo menu
/// também não vê a saída padrão.
///
/// Um arquivo por dia (<c>myrkgard-AAAA-MM-DD.log</c>), com um sufixo numérico se o do dia passar do
/// tamanho máximo. Na abertura, e a cada virada de dia, os arquivos mais velhos que a retenção são
/// apagados. Nada aqui pode derrubar o app: falha de disco é engolida de propósito.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly long _maxFileBytes;
    private readonly string _directory;
    private readonly TimeSpan _retention;
    private readonly LogLevel _minimum;
    private readonly Func<DateTime> _clock;
    private readonly ConcurrentDictionary<string, FileLogger> _loggers = new();
    private readonly object _writeLock = new();

    private StreamWriter? _writer;
    private DateOnly _writerDay;

    /// <param name="clock">Relógio (injetável para testar virada de dia).</param>
    /// <param name="maxFileBytes">Tamanho máximo de um arquivo antes de continuar no seguinte.</param>
    public FileLoggerProvider(string directory, TimeSpan retention, LogLevel minimum = LogLevel.Information,
        Func<DateTime>? clock = null, long maxFileBytes = 16 * 1024 * 1024)
    {
        _directory = directory;
        _retention = retention;
        _minimum = minimum;
        _clock = clock ?? (() => DateTime.Now);
        _maxFileBytes = maxFileBytes;
        Cleanup();
    }

    public ILogger CreateLogger(string categoryName) =>
        _loggers.GetOrAdd(categoryName, name => new FileLogger(this, Shorten(name)));

    public void Dispose()
    {
        lock (_writeLock)
        {
            _writer?.Flush();
            _writer?.Dispose();
            _writer = null;
        }
    }

    /// <summary>Apaga os arquivos de log mais velhos que a retenção.</summary>
    public void Cleanup()
    {
        try
        {
            if (!Directory.Exists(_directory)) return;
            var limite = _clock().ToUniversalTime() - _retention;
            foreach (var file in Directory.EnumerateFiles(_directory, "myrkgard-*.log"))
            {
                if (File.GetLastWriteTimeUtc(file) < limite) File.Delete(file);
            }
        }
        catch
        {
            // não conseguir limpar não pode atrapalhar o app
        }
    }

    internal bool IsEnabled(LogLevel level) => level >= _minimum && level != LogLevel.None;

    internal void Write(string line)
    {
        lock (_writeLock)
        {
            try
            {
                var hoje = DateOnly.FromDateTime(_clock());
                if (_writer is null || _writerDay != hoje)
                {
                    _writer?.Flush();
                    _writer?.Dispose();
                    _writer = Open(hoje);
                    _writerDay = hoje;
                    Cleanup();              // virada de dia: boa hora para expirar os velhos
                }
                _writer?.WriteLine(line);
            }
            catch
            {
                _writer = null;             // tenta de novo na próxima linha
            }
        }
    }

    private StreamWriter Open(DateOnly day)
    {
        Directory.CreateDirectory(_directory);
        var baseName = $"myrkgard-{day:yyyy-MM-dd}";
        var path = Path.Combine(_directory, baseName + ".log");

        // Arquivo do dia grande demais (sessão muito longa, log em Debug): continua num seguinte.
        for (var i = 2; File.Exists(path) && new FileInfo(path).Length >= _maxFileBytes; i++)
            path = Path.Combine(_directory, $"{baseName}-{i}.log");

        return new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite),
            Encoding.UTF8) { AutoFlush = true };
    }

    /// <summary>"MyrkgardCompanion.Infrastructure.Capture.PcapCaptureService" → "PcapCaptureService".</summary>
    private static string Shorten(string category)
    {
        var dot = category.LastIndexOf('.');
        return dot >= 0 && dot < category.Length - 1 ? category[(dot + 1)..] : category;
    }

    private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => provider.IsEnabled(logLevel);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;

            var sb = new StringBuilder(160)
                .Append(provider._clock().ToString("HH:mm:ss.fff"))
                .Append(' ').Append(Level(logLevel))
                .Append(' ').Append(category)
                .Append(": ").Append(formatter(state, exception));

            if (exception is not null) sb.Append(" | ").Append(exception.GetType().Name).Append(": ").Append(exception.Message);
            provider.Write(sb.ToString());
        }

        private static string Level(LogLevel level) => level switch
        {
            LogLevel.Trace => "trac",
            LogLevel.Debug => "dbug",
            LogLevel.Information => "info",
            LogLevel.Warning => "WARN",
            LogLevel.Error => "ERRO",
            LogLevel.Critical => "CRIT",
            _ => "????",
        };
    }
}

public static class FileLoggerExtensions
{
    /// <summary>Retenção padrão dos logs em arquivo.</summary>
    public static readonly TimeSpan DefaultRetention = TimeSpan.FromDays(7);

    /// <summary>Liga o log em arquivo (um por dia, apagando os mais velhos que <paramref name="retention"/>).</summary>
    public static ILoggingBuilder AddMyrkgardFileLog(this ILoggingBuilder builder, string directory,
        LogLevel minimum = LogLevel.Information, TimeSpan? retention = null)
    {
        builder.Services.AddSingleton<ILoggerProvider>(
            new FileLoggerProvider(directory, retention ?? DefaultRetention, minimum));
        return builder;
    }
}
