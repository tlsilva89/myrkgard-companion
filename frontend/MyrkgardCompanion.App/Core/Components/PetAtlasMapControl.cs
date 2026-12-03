using System.Collections.Concurrent;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using MyrkgardCompanion.Domain.Entities;

namespace MyrkgardCompanion.App.Core.Components;

/// <summary>
/// Mapa interativo do Atlas de Pets (pan com arrastar, zoom com scroll, Kibelisks e pins dourados de spawn).
/// </summary>
public sealed class PetAtlasMapControl : Control
{
    public static readonly StyledProperty<PetMapDefinition?> MapProperty =
        AvaloniaProperty.Register<PetAtlasMapControl, PetMapDefinition?>(nameof(Map));

    public static readonly StyledProperty<int?> SelectedPetIdProperty =
        AvaloniaProperty.Register<PetAtlasMapControl, int?>(nameof(SelectedPetId));

    public static readonly StyledProperty<bool> ShowKibelisksProperty =
        AvaloniaProperty.Register<PetAtlasMapControl, bool>(nameof(ShowKibelisks), true);

    public static readonly StyledProperty<bool> ShowAllSpawnsProperty =
        AvaloniaProperty.Register<PetAtlasMapControl, bool>(nameof(ShowAllSpawns), false);

    public static readonly StyledProperty<double> ZoomProperty =
        AvaloniaProperty.Register<PetAtlasMapControl, double>(nameof(Zoom), 1.0);

    public static readonly StyledProperty<bool> ShowPlayerProperty =
        AvaloniaProperty.Register<PetAtlasMapControl, bool>(nameof(ShowPlayer));

    public static readonly StyledProperty<double> PlayerUProperty =
        AvaloniaProperty.Register<PetAtlasMapControl, double>(nameof(PlayerU), 0.5);

    public static readonly StyledProperty<double> PlayerVProperty =
        AvaloniaProperty.Register<PetAtlasMapControl, double>(nameof(PlayerV), 0.5);

    public static readonly StyledProperty<string?> PlayerLabelProperty =
        AvaloniaProperty.Register<PetAtlasMapControl, string?>(nameof(PlayerLabel));

    private static readonly ConcurrentDictionary<string, Bitmap?> ImageCache = new();

    private static readonly IBrush BgBrush = new SolidColorBrush(Color.Parse("#FF0A0E16")).ToImmutable();
    private static readonly IBrush DimSpawnBrush = new SolidColorBrush(Color.Parse("#66E3C98C")).ToImmutable();
    private static readonly IBrush SelectedHaloBrush = new SolidColorBrush(Color.Parse("#44E9C46A")).ToImmutable();
    private static readonly IBrush SelectedPinBrush = new SolidColorBrush(Color.Parse("#FFFFD45A")).ToImmutable();
    private static readonly IPen PinOutlinePen = new Pen(new SolidColorBrush(Color.Parse("#FF121822")).ToImmutable(), 1.4).ToImmutable();
    private static readonly IBrush LightKibeliskBrush = new SolidColorBrush(Color.Parse("#FF5CE1FF")).ToImmutable();
    private static readonly IBrush DarkKibeliskBrush = new SolidColorBrush(Color.Parse("#FFC87CFF")).ToImmutable();
    private static readonly IBrush TooltipBgBrush = new SolidColorBrush(Color.Parse("#EB0E1522")).ToImmutable();
    private static readonly IPen TooltipBorderPen = new Pen(new SolidColorBrush(Color.Parse("#99E9C46A")).ToImmutable(), 1).ToImmutable();
    private static readonly IBrush TooltipTextBrush = new SolidColorBrush(Color.Parse("#FFFFF6DA")).ToImmutable();
    private static readonly IBrush LabelTextBrush = new SolidColorBrush(Color.Parse("#DDE6F4FF")).ToImmutable();
    private static readonly IBrush PlayerHaloBrush = new SolidColorBrush(Color.Parse("#3355E6FF")).ToImmutable();
    private static readonly IBrush PlayerBrush = new SolidColorBrush(Color.Parse("#FF5CE1FF")).ToImmutable();
    private static readonly IPen PlayerOutlinePen = new Pen(new SolidColorBrush(Color.Parse("#FF081018")).ToImmutable(), 1.6).ToImmutable();
    private static readonly IPen PlayerRingPen = new Pen(new SolidColorBrush(Color.Parse("#AA5CE1FF")).ToImmutable(), 1.6).ToImmutable();
    private static readonly Typeface UiTypeface = new("Inter", FontStyle.Normal, FontWeight.SemiBold);

    private double _centerU = 0.5;
    private double _centerV = 0.5;
    private bool _dragging;
    private Point _dragStart;
    private double _dragStartU;
    private double _dragStartV;
    private string? _hoverLabel;
    private Point _hoverPos;

    static PetAtlasMapControl()
    {
        AffectsRender<PetAtlasMapControl>(MapProperty, SelectedPetIdProperty, ShowKibelisksProperty, ShowAllSpawnsProperty,
            ZoomProperty, ShowPlayerProperty, PlayerUProperty, PlayerVProperty, PlayerLabelProperty);
    }

    public PetAtlasMapControl()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public PetMapDefinition? Map
    {
        get => GetValue(MapProperty);
        set => SetValue(MapProperty, value);
    }

    public int? SelectedPetId
    {
        get => GetValue(SelectedPetIdProperty);
        set => SetValue(SelectedPetIdProperty, value);
    }

    public bool ShowKibelisks
    {
        get => GetValue(ShowKibelisksProperty);
        set => SetValue(ShowKibelisksProperty, value);
    }

    public bool ShowAllSpawns
    {
        get => GetValue(ShowAllSpawnsProperty);
        set => SetValue(ShowAllSpawnsProperty, value);
    }

    public double Zoom
    {
        get => GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, Math.Clamp(value, 1.0, 8.0));
    }

    /// <summary>Mostra o marcador "você está aqui" na posição do jogador.</summary>
    public bool ShowPlayer
    {
        get => GetValue(ShowPlayerProperty);
        set => SetValue(ShowPlayerProperty, value);
    }

    /// <summary>Posição do jogador na imagem do mapa, em [0..1].</summary>
    public double PlayerU
    {
        get => GetValue(PlayerUProperty);
        set => SetValue(PlayerUProperty, value);
    }

    public double PlayerV
    {
        get => GetValue(PlayerVProperty);
        set => SetValue(PlayerVProperty, value);
    }

    /// <summary>Texto do marcador do jogador (ex.: "Você está aqui").</summary>
    public string? PlayerLabel
    {
        get => GetValue(PlayerLabelProperty);
        set => SetValue(PlayerLabelProperty, value);
    }

    /// <summary>Centraliza a vista no jogador, com uma aproximação confortável para procurar spawns.</summary>
    public void FocusPlayer()
    {
        if (!ShowPlayer) return;
        _centerU = Math.Clamp(PlayerU, 0.05, 0.95);
        _centerV = Math.Clamp(PlayerV, 0.05, 0.95);
        if (Zoom < 2.0) Zoom = 2.0;
        InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == MapProperty)
        {
            _centerU = 0.5;
            _centerV = 0.5;
            _hoverLabel = null;
            FocusSelectedPet(autoZoom: false);
        }
        else if (change.Property == SelectedPetIdProperty)
        {
            FocusSelectedPet(autoZoom: true);
        }
        else if (change.Property == ZoomProperty && Zoom <= 1.01)
        {
            _centerU = 0.5;
            _centerV = 0.5;
        }
    }

    public void ResetView()
    {
        _centerU = 0.5;
        _centerV = 0.5;
        Zoom = 1.0;
        InvalidateVisual();
    }

    public void FocusSelectedPet(bool autoZoom)
    {
        if (Map is not { } map || SelectedPetId is not { } petId) return;

        var pts = map.Spawns
            .Where(g => g.PetIds.Contains(petId))
            .SelectMany(g => g.Points)
            .ToList();

        if (pts.Count == 0) return;

        var minU = pts.Min(p => p.U);
        var maxU = pts.Max(p => p.U);
        var minV = pts.Min(p => p.V);
        var maxV = pts.Max(p => p.V);

        _centerU = (minU + maxU) / 2.0;
        _centerV = (minV + maxV) / 2.0;

        if (autoZoom)
        {
            var span = Math.Max(0.08, Math.Max(maxU - minU, maxV - minV) * 2.2);
            Zoom = Math.Clamp(1.0 / span, 1.4, 4.2);
        }

        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Map is null) return;

        var pos = e.GetPosition(this);
        var (uBefore, vBefore) = ScreenToMap(pos);

        var factor = e.Delta.Y > 0 ? 1.25 : 0.8;
        var nextZoom = Math.Clamp(Zoom * factor, 1.0, 8.0);
        Zoom = nextZoom;

        if (nextZoom <= 1.01)
        {
            _centerU = 0.5;
            _centerV = 0.5;
        }
        else
        {
            var (uAfter, vAfter) = ScreenToMap(pos);
            _centerU = Math.Clamp(_centerU + (uBefore - uAfter), 0.05, 0.95);
            _centerV = Math.Clamp(_centerV + (vBefore - vAfter), 0.05, 0.95);
        }

        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _dragging = true;
        _dragStart = e.GetPosition(this);
        _dragStartU = _centerU;
        _dragStartV = _centerV;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);

        if (_dragging)
        {
            var mapSize = MapPixelSize();
            if (mapSize > 1)
            {
                var dx = (pos.X - _dragStart.X) / mapSize;
                var dy = (pos.Y - _dragStart.Y) / mapSize;
                _centerU = Math.Clamp(_dragStartU - dx, 0.05, 0.95);
                _centerV = Math.Clamp(_dragStartV - dy, 0.05, 0.95);
                InvalidateVisual();
            }
            return;
        }

        UpdateHover(pos);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging)
        {
            _dragging = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hoverLabel is not null)
        {
            _hoverLabel = null;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext ctx)
    {
        var bounds = new Rect(0, 0, Bounds.Width, Bounds.Height);
        ctx.FillRectangle(BgBrush, bounds);

        if (Map is not { } map)
        {
            DrawCenteredMessage(ctx, bounds, "Selecione um mapa ou pet para visualizar os pontos de spawn.");
            return;
        }

        var mapRect = ComputeMapRect();
        var bmp = LoadBitmap(map.ImagePath);
        if (bmp is not null)
            ctx.DrawImage(bmp, new Rect(0, 0, bmp.PixelSize.Width, bmp.PixelSize.Height), mapRect);

        var petId = SelectedPetId;

        // 1. Spawns de fundo (todos ou quando nenhum pet selecionado)
        if (ShowAllSpawns || petId is null)
        {
            foreach (var g in map.Spawns)
            {
                if (petId is not null && g.PetIds.Contains(petId.Value)) continue;
                foreach (var pt in g.Points)
                {
                    var sp = MapToScreen(pt.U, pt.V, mapRect);
                    if (!bounds.Contains(sp)) continue;
                    ctx.DrawEllipse(DimSpawnBrush, null, sp, 2.5, 2.5);
                }
            }
        }

        // 2. Kibelisks (pontos de teleporte)
        if (ShowKibelisks)
        {
            var showLabels = Zoom >= 2.2;
            foreach (var kb in map.Kibelisks)
            {
                var sp = MapToScreen(kb.U, kb.V, mapRect);
                if (!bounds.Contains(sp)) continue;
                var brush = kb.Race.Equals("Dark", StringComparison.OrdinalIgnoreCase)
                    ? DarkKibeliskBrush
                    : LightKibeliskBrush;
                DrawDiamond(ctx, sp, 4.5, brush);

                if (showLabels)
                {
                    var ft = new FormattedText(kb.Name, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                        UiTypeface, 9.5, LabelTextBrush);
                    ctx.DrawText(ft, new Point(sp.X + 7, sp.Y - ft.Height / 2));
                }
            }
        }

        // 3. Spawns do pet selecionado (destaque dourado brilhante)
        if (petId is { } activePet)
        {
            var pinRadius = Math.Clamp(3.8 + Zoom * 0.55, 4.0, 6.5);
            foreach (var g in map.Spawns)
            {
                if (!g.PetIds.Contains(activePet)) continue;
                foreach (var pt in g.Points)
                {
                    var sp = MapToScreen(pt.U, pt.V, mapRect);
                    if (!bounds.Contains(sp)) continue;
                    ctx.DrawEllipse(SelectedHaloBrush, null, sp, pinRadius * 2.1, pinRadius * 2.1);
                    ctx.DrawEllipse(SelectedPinBrush, PinOutlinePen, sp, pinRadius, pinRadius);
                }
            }
        }

        // 4. Marcador do jogador ("você está aqui"), por cima dos spawns
        if (ShowPlayer)
        {
            var me = MapToScreen(PlayerU, PlayerV, mapRect);
            if (bounds.Contains(me))
            {
                var r = Math.Clamp(4.5 + Zoom * 0.6, 5.0, 8.0);
                ctx.DrawEllipse(PlayerHaloBrush, null, me, r * 2.6, r * 2.6);
                ctx.DrawEllipse(null, PlayerRingPen, me, r * 1.8, r * 1.8);
                ctx.DrawEllipse(PlayerBrush, PlayerOutlinePen, me, r, r);

                if (!string.IsNullOrEmpty(PlayerLabel))
                {
                    var ft = new FormattedText(PlayerLabel, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                        UiTypeface, 10.5, LabelTextBrush);
                    ctx.DrawText(ft, new Point(me.X - ft.Width / 2, me.Y + r * 2.8));
                }
            }
        }

        // 5. Tooltip flutuante ao passar o mouse
        if (!string.IsNullOrEmpty(_hoverLabel))
        {
            var ft = new FormattedText(_hoverLabel, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                UiTypeface, 11, TooltipTextBrush);
            var w = ft.Width + 14;
            var h = ft.Height + 8;
            var x = Math.Clamp(_hoverPos.X + 12, 8, Math.Max(8, bounds.Width - w - 8));
            var y = Math.Clamp(_hoverPos.Y - h - 8, 8, Math.Max(8, bounds.Height - h - 8));
            ctx.DrawRectangle(TooltipBgBrush, TooltipBorderPen, new Rect(x, y, w, h), 5, 5);
            ctx.DrawText(ft, new Point(x + 7, y + 4));
        }
    }

    private void UpdateHover(Point pos)
    {
        if (Map is not { } map) return;
        var mapRect = ComputeMapRect();
        string? best = null;
        var bestDist = 14.0;

        if (SelectedPetId is { } activePet)
        {
            foreach (var g in map.Spawns)
            {
                if (!g.PetIds.Contains(activePet)) continue;
                foreach (var pt in g.Points)
                {
                    var sp = MapToScreen(pt.U, pt.V, mapRect);
                    var d = Distance(pos, sp);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = g.MonsterLevel > 0 ? $"{g.MonsterName} (Nv {g.MonsterLevel})" : g.MonsterName;
                    }
                }
            }
        }

        if (best is null && ShowKibelisks)
        {
            foreach (var kb in map.Kibelisks)
            {
                var sp = MapToScreen(kb.U, kb.V, mapRect);
                var d = Distance(pos, sp);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = $"Teleporte · {kb.Name}";
                }
            }
        }

        if (best != _hoverLabel || (best is not null && Distance(pos, _hoverPos) > 3))
        {
            _hoverLabel = best;
            _hoverPos = pos;
            InvalidateVisual();
        }
    }

    private double MapPixelSize() => Math.Min(Bounds.Width, Bounds.Height) * Zoom;

    private Rect ComputeMapRect()
    {
        var size = MapPixelSize();
        var left = Bounds.Width / 2.0 - _centerU * size;
        var top = Bounds.Height / 2.0 - _centerV * size;
        return new Rect(left, top, size, size);
    }

    private static Point MapToScreen(double u, double v, Rect mapRect) =>
        new(mapRect.X + u * mapRect.Width, mapRect.Y + v * mapRect.Height);

    private (double U, double V) ScreenToMap(Point p)
    {
        var r = ComputeMapRect();
        if (r.Width <= 1) return (0.5, 0.5);
        return ((p.X - r.X) / r.Width, (p.Y - r.Y) / r.Height);
    }

    private static double Distance(Point a, Point b) => double.Hypot(a.X - b.X, a.Y - b.Y);

    private static void DrawDiamond(DrawingContext ctx, Point c, double r, IBrush fill)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(new Point(c.X, c.Y - r), true);
            g.LineTo(new Point(c.X + r, c.Y));
            g.LineTo(new Point(c.X, c.Y + r));
            g.LineTo(new Point(c.X - r, c.Y));
            g.EndFigure(true);
        }
        ctx.DrawGeometry(fill, PinOutlinePen, geo);
    }

    private static void DrawCenteredMessage(DrawingContext ctx, Rect bounds, string text)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            UiTypeface, 12.5, TooltipTextBrush);
        ctx.DrawText(ft, new Point((bounds.Width - ft.Width) / 2, (bounds.Height - ft.Height) / 2));
    }

    private static Bitmap? LoadBitmap(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        return ImageCache.GetOrAdd(path, static p =>
        {
            try
            {
                if (!File.Exists(p)) return null;
                using var fs = File.OpenRead(p);
                // Decodifica em até 2048 px para manter memória baixa e zoom nítido
                return Bitmap.DecodeToWidth(fs, 2048, BitmapInterpolationMode.HighQuality);
            }
            catch
            {
                return null;
            }
        });
    }
}
