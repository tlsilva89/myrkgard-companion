using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;

namespace MyrkgardCompanion.App.Core.Services;

/// <summary>Serviço de cópia para a área de transferência via TopLevel do Avalonia.</summary>
public sealed class ClipboardService
{
    public async Task<bool> CopyTextAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        try
        {
            if (Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                var window = desktop.Windows.FirstOrDefault(w => w.IsActive) ?? desktop.MainWindow;
                var clipboard = window is not null ? TopLevel.GetTopLevel(window)?.Clipboard : null;
                if (clipboard is not null)
                {
                    await clipboard.SetTextAsync(text);
                    return true;
                }
            }
        }
        catch
        {
            // Headless / ambiente sem clipboard
        }
        return false;
    }
}
