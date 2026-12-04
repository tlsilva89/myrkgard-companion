namespace MyrkgardCompanion.App.Core.Shared;

/// <summary>Abstrai o despacho para a thread de UI (substitui Dispatcher do WPF nos VMs portados).</summary>
public interface IUiDispatcher
{
    void Post(Action action);
}

public sealed class AvaloniaUiDispatcher : IUiDispatcher
{
    public void Post(Action action) => Avalonia.Threading.Dispatcher.UIThread.Post(action);
}
