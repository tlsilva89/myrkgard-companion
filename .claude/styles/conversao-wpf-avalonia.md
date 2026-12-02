# Conversão WPF → Avalonia 12 (regras do projeto)

| WPF | Avalonia |
|---|---|
| `xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"` | `xmlns="https://github.com/avaloniaui"` |
| `Visibility="{Binding X, Converter=BoolToVis}"` | `IsVisible="{Binding X}"` |
| `<Style.Triggers><Trigger Property="IsMouseOver">` | Seletor `:pointerover` em `<Style Selector="Border.row:pointerover">` |
| `<DataTrigger Binding="{Binding RoleTag}" Value="[S]">` | `Classes.support="{Binding IsSupport}"` + style `TextBlock.support` (ou conversor) |
| `FrameworkElement.Style` inline | `Styles` / `Classes` |
| `ToolTip` (elemento) | `ToolTip.Tip` |
| `RenderOptions.BitmapScalingMode="HighQuality"` | `RenderOptions.BitmapInterpolationMode="HighQuality"` |
| `TextTrimming="CharacterEllipsis"` | Igual |
| `DataTemplate DataType="{x:Type vm:X}"` | `DataTemplate x:DataType="vm:X"` (+ `x:CompileBindings="True"`) |
| `Window AllowsTransparency + WindowStyle=None` | `TransparencyLevelHint="Transparent"`, **`WindowDecorations="None"`** (no Avalonia 12, `SystemDecorations` está obsoleto), `Background="Transparent"` |
| `DragMove()` | `BeginMoveDrag(e)` no `PointerPressed` |
| `ResizeMode` + grip | `BeginResizeDrag(WindowEdge.SouthEast, e)` |
| `Topmost="True"` | `Topmost="True"` (X11/XWayland) |
| `Dispatcher.Invoke/BeginInvoke` | `IUiDispatcher.Post` (`src/MyrkgardCompanion.App/Services/UiDispatcher.cs`), implementado com `Dispatcher.UIThread.Post` |
| `BitmapImage(new Uri(path))` | `new Bitmap(path)` (via `IImageLoader`) |
| `MessageBox.Show` | `IDialogService` |
| `Clipboard.SetText` | `TopLevel.Clipboard.SetTextAsync` (via `IClipboardService`) |
| `SolidColorBrush`/`Color` em VM | `uint` ARGB no VM e conversão na view (VM sem dependência de UI) |

## Padrões de código

* C# 14, `nullable enable`, `ImplicitUsings`. Namespaces `MyrkgardCompanion.*` (nunca reutilizar os namespaces do fabricante em código próprio).
* Código portado de um arquivo descompilado leva no topo: `// Portado de: AionFlex/<caminho>.cs (v2.221.2)`.
* VMs não referenciam Avalonia. Só as views e os serviços de UI.
* Logs em português no código próprio. Mensagens ao usuário final passam por localização.
