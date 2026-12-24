using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Qareen.Core;

namespace Qareen.Pane;

public sealed class LevelMovedEventArgs : RoutedEventArgs
{
    public LevelMovedEventArgs(RoutedEvent routed, string key, double metres) : base(routed) { Key = key; Metres = metres; }
    public string Key { get; }
    public double Metres { get; }
}

public sealed class LevelChosenEventArgs : RoutedEventArgs
{
    public LevelChosenEventArgs(RoutedEvent routed, string key) : base(routed) => Key = key;
    public string Key { get; }
}

/// <summary>
/// The building's levels as a section. Dragging a level changes its height; pressing it without moving chooses it.
/// Nothing is kept here: the owner answers <see cref="LevelMoved"/> by putting the new height in <see cref="Edited"/>.
/// </summary>
public class LevelSection : Drafted
{
    private const double Side = 16, Pitch = 21, Head = 44, Foot = 22, Lead = 16, Size = 13, Small = 12;

    public static readonly DependencyProperty LevelsProperty = DependencyProperty.Register(nameof(Levels), typeof(IReadOnlyList<LevelInfo>), typeof(LevelSection), new FrameworkPropertyMetadata(Array.Empty<LevelInfo>(), FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender, (o, _) => ((LevelSection)o).OnLevels()));
    public static readonly DependencyProperty EditedProperty = DependencyProperty.Register(nameof(Edited), typeof(IReadOnlyDictionary<string, double>), typeof(LevelSection), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty SelectedKeyProperty = DependencyProperty.Register(nameof(SelectedKey), typeof(string), typeof(LevelSection), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly RoutedEvent LevelMovedEvent = EventManager.RegisterRoutedEvent(nameof(LevelMoved), RoutingStrategy.Bubble, typeof(EventHandler<LevelMovedEventArgs>), typeof(LevelSection));
    public static readonly RoutedEvent LevelChosenEvent = EventManager.RegisterRoutedEvent(nameof(LevelChosen), RoutingStrategy.Bubble, typeof(EventHandler<LevelChosenEventArgs>), typeof(LevelSection));

    private sealed class Hold
    {
        public Hold(string key, double metres, double y) { Key = key; From = Metres = Raw = metres; LastY = y; }
        public string Key { get; }
        public double From { get; }
        public double Metres { get; set; }
        /// <summary>Where the pointer asks the level to be, before snapping.</summary>
        public double Raw { get; set; }
        public double LastY { get; set; }
        public bool Moved { get; set; }
        public bool Told { get; set; }
    }

    private Hold? _hold, _stolen;
    private string? _over;

    public IReadOnlyList<LevelInfo> Levels { get => (IReadOnlyList<LevelInfo>)GetValue(LevelsProperty) ?? []; set => SetValue(LevelsProperty, value); }

    /// <summary>Heights changed but not saved yet, by level key. Assign a new dictionary for each change.</summary>
    public IReadOnlyDictionary<string, double>? Edited { get => (IReadOnlyDictionary<string, double>?)GetValue(EditedProperty); set => SetValue(EditedProperty, value); }
    public string? SelectedKey { get => (string?)GetValue(SelectedKeyProperty); set => SetValue(SelectedKeyProperty, value); }

    /// <summary>A level was dropped at a new height, or moved by an arrow key.</summary>
    public event EventHandler<LevelMovedEventArgs> LevelMoved { add => AddHandler(LevelMovedEvent, value); remove => RemoveHandler(LevelMovedEvent, value); }

    /// <summary>A level was pressed without being moved.</summary>
    public event EventHandler<LevelChosenEventArgs> LevelChosen { add => AddHandler(LevelChosenEvent, value); remove => RemoveHandler(LevelChosenEvent, value); }

    public LevelSection()
    {
        AutomationProperties.SetName(this, "مناسيب المبنى");
        Unloaded += (_, _) => Finish(false);
    }

    protected override Size MeasureOverride(Size room)
    {
        var least = (Levels.Count + 1) * Pitch + 8;
        var wanted = Levels.Count == 0 ? 72 : SectionLayout.Preferred(Levels, 26, Pitch, Head, Foot);
        return new Size(double.IsInfinity(room.Width) ? 344 : room.Width, Math.Max(least, Math.Min(wanted, room.Height)));
    }

    private SectionLayout Compose() => new(Levels, Edited, ActualHeight, Pitch, Head, Foot, _hold is { Moved: true } ? _hold.Key : null, _hold?.Metres ?? 0);

    private void OnLevels()
    {
        if (_hold != null && Levels.All(l => l.Key != _hold.Key)) Finish(false);
        _stolen = null;
    }

    // The drawing

    /// <summary>The vertical bands of the drawing, from the left: heights, leader, building, leader, names.</summary>
    private readonly struct Bands
    {
        public Bands(double width, double number, double name)
        {
            NumberEnd = Side + number; LineStart = NumberEnd + 14 + Lead;
            NameStart = width - Side - name; LineEnd = NameStart - Lead;
            // The building stands on ground that shows on both sides, more on the right where the steps climb to it.
            var ground = LineEnd - LineStart > 100 ? 1 : 0.6;
            WallLeft = LineStart + 14 * ground; WallRight = LineEnd - 30 * ground;
        }
        public double NumberEnd { get; }
        public double LineStart { get; }
        public double LineEnd { get; }
        public double NameStart { get; }
        public double WallLeft { get; }
        public double WallRight { get; }
    }

    private Bands Measure(SectionLayout drawing)
    {
        var number = drawing.Lines.Max(l => Lettering(Elevation(l.Metres), Size, Text, true, false).Width);
        var name = drawing.Lines.Max(l => Lettering(l.Level.Name, Size, Text, true).Width);
        return new Bands(ActualWidth, Math.Ceiling(number), Math.Ceiling(Math.Min(name + 4, ActualWidth * 0.34)));
    }

    protected override void Draw(DrawingContext ink)
    {
        Fill(ink, Brushes.Transparent, 0, 0, ActualWidth, ActualHeight);
        if (Levels.Count == 0) { Write(ink, Lettering("لا توجد مناسيب في هذا المشروع", Size, Quiet), ActualWidth / 2, 26, 0.5); return; }

        var drawing = Compose();
        var bands = Measure(drawing);
        DrawBuilding(ink, drawing, bands);
        foreach (var line in drawing.Lines.OrderBy(Weight)) DrawLevel(ink, drawing, bands, line);
        DrawDimensions(ink, drawing, bands);
    }

    // Lines that say more are drawn over the others.
    private int Weight(SectionLine line) => line.Level.Key == _hold?.Key ? 4 : line.IsMoved ? 3 : line.Level.Key == SelectedKey ? 2 : line.Level.Key == _over ? 1 : 0;

    private void DrawBuilding(DrawingContext ink, SectionLayout drawing, Bands at)
    {
        var floors = drawing.Lines.Where(l => l.IsFloor).ToList();
        var ground = drawing.Y(0);
        var scale = drawing.PerMetre;

        // Natural ground at zero, hatched as earth.
        Within(ink, new Rect(at.LineStart, ground, at.LineEnd - at.LineStart, 7), () =>
        {
            for (var x = at.LineStart - 4; x < at.LineEnd + 8; x += 5) Stroke(ink, RuleStrong, 1, new Point(x, ground), new Point(x - 7, ground + 7));
        });
        if (floors.Count > 1)
        {
            double wall = Math.Max(3, 0.2 * scale), slab = Math.Max(3, 0.25 * scale), left = at.WallLeft, right = at.WallRight;
            var top = floors[0].Y;
            var foot = Math.Max(floors[floors.Count - 1].Y + slab, ground);
            Fill(ink, Paper, left, top, right - left, foot - top);
            foreach (var floor in floors) Fill(ink, MainEdge, left, floor.Y, right - left, slab);
            foreach (var x in new[] { left, right - wall }) Fill(ink, MainEdge, x, top - 0.9 * scale, wall, foot - top + 0.9 * scale);

            // Levels between the ground and the ground floor are the steps and yard outside.
            if (floors.LastOrDefault(f => f.Metres >= 0) is { } entry)
            {
                var steps = drawing.Lines.Where(l => !l.IsFloor && l.Metres > 0 && l.Metres < entry.Metres).ToList();
                for (var i = 0; i < steps.Count; i++)
                {
                    var reach = i == steps.Count - 1 ? at.LineEnd : right + (at.LineEnd - right) * (i + 1) / (steps.Count + 1);
                    Fill(ink, MainEdge, right, steps[i].Y, reach - right, ground - steps[i].Y);
                }
            }
        }
        Fill(ink, MainEdge, at.LineStart, ground, at.LineEnd - at.LineStart, 2);
    }

    private void DrawLevel(DrawingContext ink, SectionLayout drawing, Bands at, SectionLine line)
    {
        var weight = Weight(line);
        var tone = line.IsMoved ? Accent : weight > 0 ? Text : RuleStrong;
        var thick = weight > 1 ? 2.0 : 1;
        var shelf = Snap(line.LabelY);

        // Where a moved level was.
        if (line.IsMoved && drawing.Y(line.Level.Metres) is var was)
            for (var x = at.LineStart; x < at.LineEnd; x += 7) Fill(ink, Accent, x, was, Math.Min(4, at.LineEnd - x), 1);

        Fill(ink, tone, Side, shelf, at.LineStart - Lead - Side, thick);
        Lean(ink, tone, thick, at.LineStart - Lead, shelf, at.LineStart, Snap(line.Y));
        Fill(ink, tone, at.LineStart, line.Y, at.LineEnd - at.LineStart, thick);
        Lean(ink, tone, thick, at.LineEnd, Snap(line.Y), at.NameStart, shelf);
        Fill(ink, tone, at.NameStart, shelf, ActualWidth - Side - at.NameStart, thick);

        // The level marker stands on the shelf; it is filled where the eye should stop.
        var tip = at.NumberEnd + 8;
        var marker = new StreamGeometry();
        using (var pen = marker.Open()) { pen.BeginFigure(new Point(tip, shelf), true, true); pen.LineTo(new Point(tip - 4.5, shelf - 7), true, false); pen.LineTo(new Point(tip + 4.5, shelf - 7), true, false); }
        marker.Freeze();
        ink.DrawGeometry(line.IsMoved ? Accent : weight > 1 ? Text : Paper, Pencil(line.IsMoved ? Accent : Text, 1), marker);

        // Names stand a little higher than numbers: Arabic letters reach below their baseline and must not touch the line.
        var number = Lettering(Elevation(line.Metres), Size, Text, weight > 1, false);
        var name = Lettering(line.Level.Name, Size, Text, weight > 1, max: ActualWidth - Side - at.NameStart);
        Write(ink, number, at.NumberEnd, shelf - number.Baseline - 4, 1);
        Write(ink, name, ActualWidth - Side, shelf - name.Baseline - 6, 1);
    }

    /// <summary>Storey heights between slabs. While a level moves, the gaps on both its sides take their place.</summary>
    private void DrawDimensions(DrawingContext ink, SectionLayout drawing, Bands at)
    {
        var lines = drawing.Lines;
        var held = _hold is { Moved: true } ? lines.Select((l, n) => (l, n)).First(p => p.l.Level.Key == _hold.Key).n : -1;
        var floors = lines.Where(l => l.IsFloor).ToList();
        for (var i = 1; i < floors.Count; i++)
            if (held < 0 || floors[i - 1].Metres < lines[held].Metres || floors[i].Metres > lines[held].Metres) DrawDimension(ink, at, floors[i - 1], floors[i], 0);
        if (held > 0) DrawDimension(ink, at, lines[held - 1], lines[held], -1);
        if (held >= 0 && held + 1 < lines.Count) DrawDimension(ink, at, lines[held], lines[held + 1], 1);
    }

    /// <param name="ink">The drawing.</param>
    /// <param name="at">Its bands.</param>
    /// <param name="upper">The line above.</param>
    /// <param name="lower">The line below.</param>
    /// <param name="live">0 at rest; -1 or 1 when the gap is changing above or below the level in hand.</param>
    private void DrawDimension(DrawingContext ink, Bands at, SectionLine upper, SectionLine lower, int live)
    {
        var x = Snap((at.WallLeft + at.WallRight) / 2);
        var text = Lettering(LevelRules.WriteMetres(Math.Round(upper.Metres - lower.Metres, 3)), live == 0 ? Small : Size, live == 0 ? Quiet : Text, live != 0, false);
        double room = lower.Y - upper.Y, middle = (upper.Y + lower.Y) / 2, half = text.Height / 2 - 1;
        if (room >= 36)
        {
            var tone = live == 0 ? RuleStrong : Text;
            Fill(ink, tone, x, upper.Y, 1, middle - half - upper.Y);
            Fill(ink, tone, x, middle + half, 1, lower.Y - middle - half);
            foreach (var y in new[] { upper.Y, lower.Y }) Stroke(ink, Text, 1.25, new Point(x - 3, y + 3.5), new Point(x + 4, y - 3.5));
        }
        else if (live == 0 && room < 2 * half) return;
        // A gap too small to hold its number shows it on the far side of the neighbour.
        else if (room < 2 * half + 4) middle = live > 0 ? lower.Y + half + 5 : upper.Y - half - 3;
        Fill(ink, Paper, x - text.Width / 2 - 3, middle - half, text.Width + 6, 2 * half);
        Write(ink, text, x + 0.5, middle - text.Height / 2, 0.5);
    }

    /// <summary>Signed, as levels are written on drawings; the sign is what tells above from below.</summary>
    private static string Elevation(double metres) => Math.Abs(metres) < 0.0005 ? "±0.00" : (metres > 0 ? "+" : "\u2212") + LevelRules.WriteMetres(Math.Abs(metres));

    // The hand

    private SectionLine? Hit(Point at)
    {
        if (Levels.Count == 0) return null;
        var drawing = Compose();
        var bands = Measure(drawing);
        double Path(SectionLine l)
        {
            double Between(double from, double to, double a, double b) => a + (b - a) * (at.X - from) / (to - from);
            if (at.X < bands.LineStart - Lead || at.X > bands.NameStart) return l.LabelY - 8;
            if (at.X < bands.LineStart) return Between(bands.LineStart - Lead, bands.LineStart, l.LabelY, l.Y);
            return at.X > bands.LineEnd ? Between(bands.LineEnd, bands.NameStart, l.Y, l.LabelY) : l.Y;
        }
        // On a crowd of lines the selected one wins a tie.
        var near = drawing.Lines.OrderBy(l => Math.Abs(Path(l) - at.Y) - (l.Level.Key == SelectedKey ? 1 : 0)).First();
        return Math.Abs(Path(near) - at.Y) <= 11 ? near : null;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var at = Pointer(e);
        _stolen = null;
        if (Hit(at) is not { } line) return;
        e.Handled = true;
        SelectedKey = line.Level.Key;
        Focus();
        _hold = new Hold(line.Level.Key, line.Metres, at.Y);
        CaptureMouse();
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var at = Pointer(e);
        if (_stolen != null)
        {
            // Revit took the capture before the pointer moved, but the button is still down: the drag goes on.
            if (IsHeld(e) && _hold is null) { _hold = _stolen; CaptureMouse(); }
            _stolen = null;
        }
        if (_hold is null) { PointAt(Hit(at)?.Level.Key); return; }
        if (!IsHeld(e)) { Finish(true); return; }
        if (Keyboard.IsKeyDown(Key.Escape)) { Finish(false); return; }
        Pull(at.Y);
    }

    private void Pull(double y)
    {
        var hold = _hold!;
        if (!hold.Moved && Math.Abs(y - hold.LastY) < 3) return;
        hold.Moved = true;
        // A centimetre is less than a pixel, so the fine step also slows the hand.
        var fine = IsFine;
        var drawing = Compose();
        hold.Raw -= (y - hold.LastY) / drawing.PerMetre * (fine ? 0.2 : 1);
        hold.LastY = y;
        hold.Metres = Place(hold.Key, Math.Max(drawing.Metres(ActualHeight - 8), Math.Min(drawing.Metres(Pitch), hold.Raw)), fine ? 0.01 : 0.05);
        InvalidateVisual();
    }

    private double Place(string key, double wanted, double step)
    {
        var lines = Compose().Lines;
        var i = Enumerable.Range(0, lines.Count).First(n => lines[n].Level.Key == key);
        return SectionLayout.Snap(wanted, lines[i].Metres, i + 1 < lines.Count ? lines[i + 1].Metres : null, i > 0 ? lines[i - 1].Metres : null, step);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        _stolen = null;
        if (_hold is null) return;
        e.Handled = true;
        Finish(true);
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        // A way out of a drag that needs no keyboard focus.
        if (_hold is null) return;
        e.Handled = true;
        Finish(false);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_hold is not { } hold) return;
        Finish(true);
        if (!hold.Moved) _stolen = hold;
    }

    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); if (_hold is null) PointAt(null); }

    private void Finish(bool keep)
    {
        if (_hold is not { } hold) return;
        _hold = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
        InvalidateVisual();
        if (!keep) return;
        if (hold.Moved) { if (Math.Abs(hold.Metres - hold.From) > 1e-6) RaiseEvent(new LevelMovedEventArgs(LevelMovedEvent, hold.Key, hold.Metres)); }
        else if (!hold.Told) { hold.Told = true; RaiseEvent(new LevelChosenEventArgs(LevelChosenEvent, hold.Key)); }
    }

    private void PointAt(string? key)
    {
        if (_over == key) return;
        _over = key;
        Cursor = key is null ? null : Cursors.SizeNS;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_hold != null) { if (e.Key == Key.Escape) { Finish(false); e.Handled = true; } return; }
        if (Levels.Count == 0 || e.Key is not (Key.Up or Key.Down or Key.PageUp or Key.PageDown or Key.Enter)) return;
        e.Handled = true;
        var lines = Compose().Lines;
        var i = lines.TakeWhile(l => l.Level.Key != SelectedKey).Count();
        if (i == lines.Count) { SelectedKey = lines[0].Level.Key; return; }
        var step = IsFine ? 0.01 : 0.05;
        switch (e.Key)
        {
            case Key.Enter: RaiseEvent(new LevelChosenEventArgs(LevelChosenEvent, lines[i].Level.Key)); break;
            case Key.PageUp: SelectedKey = lines[Math.Max(0, i - 1)].Level.Key; break;
            case Key.PageDown: SelectedKey = lines[Math.Min(lines.Count - 1, i + 1)].Level.Key; break;
            default:
                var metres = Place(lines[i].Level.Key, lines[i].Metres + (e.Key == Key.Up ? step : -step), step);
                if (Math.Abs(metres - lines[i].Metres) > 1e-6) RaiseEvent(new LevelMovedEventArgs(LevelMovedEvent, lines[i].Level.Key, metres));
                break;
        }
        Reveal(SelectedKey);
    }

    // For screen readers and UI automation

    protected override IEnumerable<string> PartKeys => Levels.Count == 0 ? [] : Compose().Lines.Select(l => l.Level.Key);
    private SectionLine? Line(string key) => Levels.Count == 0 ? null : Compose().Lines.FirstOrDefault(l => l.Level.Key == key);
    protected override string PartName(string key) => Line(key) is { } l ? $"{l.Level.Name}، {LevelRules.WriteMetres(l.Metres)} متر" : "";
    protected override string PartStatus(string key) => Line(key) is { IsMoved: true } l ? $"كان {LevelRules.WriteMetres(l.Level.Metres)}، لم يُحفظ" : "";
    protected override Rect PartArea(string key) => Line(key) is { } l ? new Rect(0, l.LabelY - Pitch + 2, ActualWidth, Pitch) : Rect.Empty;
    protected override void PartInvoke(string key) { SelectedKey = key; RaiseEvent(new LevelChosenEventArgs(LevelChosenEvent, key)); }
}

/// <summary>
/// Base of the panel's drawings. Everything is drawn and hit in plain left-to-right coordinates, so an element in the
/// right-to-left panel is not mirrored. Colours come from the panel's resources and repaint when they change.
/// </summary>
public abstract class Drafted : FrameworkElement
{
    private static readonly Dictionary<string, DependencyProperty> Inks = [];
    public static readonly DependencyProperty MainProperty = Ink(nameof(Main), 0x12, 0x12, 0x12);
    public static readonly DependencyProperty MainEdgeProperty = Ink(nameof(MainEdge), 0x12, 0x12, 0x12);
    public static readonly DependencyProperty AccentProperty = Ink(nameof(Accent), 0xB0, 0x8D, 0x57);
    public static readonly DependencyProperty PaperProperty = Ink(nameof(Paper), 0xFF, 0xFF, 0xFF);
    public static readonly DependencyProperty TextProperty = Ink(nameof(Text), 0x16, 0x16, 0x16);
    public static readonly DependencyProperty QuietProperty = Ink(nameof(Quiet), 0x66, 0x66, 0x66);
    public static readonly DependencyProperty RuleProperty = Ink(nameof(Rule), 0xDD, 0xDD, 0xDD);
    public static readonly DependencyProperty RuleStrongProperty = Ink(nameof(RuleStrong), 0x9A, 0x9A, 0x9A);
    public static readonly DependencyProperty WashProperty = Ink(nameof(Wash), 0xF3, 0xF4, 0xF4);
    public static readonly DependencyProperty WarnProperty = Ink(nameof(Warn), 0xA8, 0x36, 0x1C);
    public static readonly DependencyProperty FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner(typeof(Drafted), new FrameworkPropertyMetadata(SystemFonts.MessageFontFamily, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    private static DependencyProperty Ink(string name, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return Inks[name] = DependencyProperty.Register(name, typeof(Brush), typeof(Drafted), new FrameworkPropertyMetadata(brush, FrameworkPropertyMetadataOptions.AffectsRender));
    }

    public Brush Main { get => (Brush)GetValue(MainProperty); set => SetValue(MainProperty, value); }
    public Brush MainEdge { get => (Brush)GetValue(MainEdgeProperty); set => SetValue(MainEdgeProperty, value); }
    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public Brush Paper { get => (Brush)GetValue(PaperProperty); set => SetValue(PaperProperty, value); }
    public Brush Text { get => (Brush)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public Brush Quiet { get => (Brush)GetValue(QuietProperty); set => SetValue(QuietProperty, value); }
    public Brush Rule { get => (Brush)GetValue(RuleProperty); set => SetValue(RuleProperty, value); }
    public Brush RuleStrong { get => (Brush)GetValue(RuleStrongProperty); set => SetValue(RuleStrongProperty, value); }
    public Brush Wash { get => (Brush)GetValue(WashProperty); set => SetValue(WashProperty, value); }
    public Brush Warn { get => (Brush)GetValue(WarnProperty); set => SetValue(WarnProperty, value); }
    public FontFamily FontFamily { get => (FontFamily)GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }

    protected Drafted()
    {
        Focusable = true;
        UseLayoutRounding = true;
        foreach (var ink in Inks) SetResourceReference(ink.Value, ink.Key);
        SetResourceReference(FocusVisualStyleProperty, "Focus");
        // Taking the focus must not make the scroller jump to the top of a tall drawing.
        RequestBringIntoView += (_, e) => e.Handled = ReferenceEquals(e.TargetObject, this) && e.TargetRect.IsEmpty;
    }

    protected abstract void Draw(DrawingContext ink);

    protected sealed override void OnRender(DrawingContext ink) => Upright(ink, Draw);

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e) { base.OnPropertyChanged(e); if (e.Property == FlowDirectionProperty) InvalidateVisual(); }
    protected override void OnDpiChanged(DpiScale old, DpiScale now) { base.OnDpiChanged(old, now); InvalidateVisual(); }

    protected void Upright(DrawingContext ink, Action<DrawingContext> draw)
    {
        var flipped = FlowDirection == FlowDirection.RightToLeft;
        if (flipped) ink.PushTransform(new MatrixTransform(-1, 0, 0, 1, ActualWidth, 0));
        draw(ink);
        if (flipped) ink.Pop();
    }

    // Input. The two questions about the mouse can be answered by a test instead.

    protected virtual Point Position(MouseEventArgs e) => e.GetPosition(this);
    protected virtual bool IsHeld(MouseEventArgs e) => e.LeftButton == MouseButtonState.Pressed;
    protected virtual bool IsFine => (Keyboard.Modifiers & ModifierKeys.Control) != 0;
    protected Point Pointer(MouseEventArgs e) { var at = Position(e); return new Point(Flip(at.X), at.Y); }
    private double Flip(double x) => FlowDirection == FlowDirection.RightToLeft ? ActualWidth - x : x;

    /// <summary>From drawing coordinates to this element's own, which run from the right in the panel.</summary>
    protected Rect Own(Rect r) => r.IsEmpty ? r : FlowDirection == FlowDirection.RightToLeft ? new Rect(ActualWidth - r.Right, r.Y, r.Width, r.Height) : r;
    protected void Reveal(string? key) { if (key != null && PartArea(key) is { IsEmpty: false } area) BringIntoView(Own(area)); }

    // Drafting. Horizontal and vertical lines are filled strips on whole device pixels, so they stay crisp at any scaling.

    private double Dots => VisualTreeHelper.GetDpi(this).PixelsPerDip;
    protected double Snap(double v) => Math.Round(v * Dots, MidpointRounding.AwayFromZero) / Dots;

    protected void Fill(DrawingContext ink, Brush brush, double x, double y, double width, double height)
    {
        if (width <= 0 || height <= 0) return;
        double left = Snap(x), top = Snap(y), dot = 1 / Dots;
        // Thin strips keep their own thickness; larger areas end where their neighbours begin.
        var wide = width <= 2 ? Math.Max(dot, Snap(width)) : Math.Max(dot, Snap(x + width) - left);
        var tall = height <= 2 ? Math.Max(dot, Snap(height)) : Math.Max(dot, Snap(y + height) - top);
        ink.DrawRectangle(brush, null, new Rect(left, top, wide, tall));
    }

    protected void Frame(DrawingContext ink, Brush brush, Rect r, double thick)
    {
        double left = Snap(r.X), top = Snap(r.Y), right = Snap(r.Right), bottom = Snap(r.Bottom), line = Math.Max(1 / Dots, Snap(thick));
        Fill(ink, brush, left, top, right - left, line);
        Fill(ink, brush, left, bottom - line, right - left, line);
        Fill(ink, brush, left, top, line, bottom - top);
        Fill(ink, brush, right - line, top, line, bottom - top);
    }

    protected static Pen Pencil(Brush brush, double thick) { var pen = new Pen(brush, thick); if (pen.CanFreeze) pen.Freeze(); return pen; }
    protected static void Stroke(DrawingContext ink, Brush brush, double thick, Point from, Point to) => ink.DrawLine(Pencil(brush, thick), from, to);

    /// <summary>The slanted part of a leader, joining two strips of the same thickness.</summary>
    protected void Lean(DrawingContext ink, Brush brush, double thick, double x1, double y1, double x2, double y2)
    {
        if (Math.Abs(y1 - y2) < 0.5 / Dots) Fill(ink, brush, x1, y1, x2 - x1, thick);
        else Stroke(ink, brush, thick, new Point(Snap(x1), y1 + thick / 2), new Point(Snap(x2), y2 + thick / 2));
    }

    protected static void Within(DrawingContext ink, Rect area, Action draw) { ink.PushClip(new RectangleGeometry(area)); draw(); ink.Pop(); }

    protected FormattedText Lettering(string text, double size, Brush brush, bool strong = false, bool arabic = true, double max = 0)
    {
        // The invariant culture keeps Western digits whatever Windows is set to.
        var face = new Typeface(FontFamily, FontStyles.Normal, strong ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        var letters = new FormattedText(text, CultureInfo.InvariantCulture, arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, face, size, brush, Dots);
        if (max > 0 && letters.Width > max) { letters.MaxTextWidth = max; letters.MaxLineCount = 1; letters.Trimming = TextTrimming.CharacterEllipsis; }
        return letters;
    }

    /// <param name="ink">The drawing.</param>
    /// <param name="text">What to write.</param>
    /// <param name="x">The point the text is held at.</param>
    /// <param name="y">Top of the text.</param>
    /// <param name="hold">0 holds the text by its left edge, 1 by its right, 0.5 by its middle.</param>
    protected void Write(DrawingContext ink, FormattedText text, double x, double y, double hold)
    {
        var left = x - text.Width * hold;
        // Unbounded right-to-left text starts at its right edge; bounded text fills its box.
        var start = text.FlowDirection == FlowDirection.LeftToRight ? left : text.MaxTextWidth > 0 ? left + text.Width - text.MaxTextWidth : left + text.Width;
        ink.DrawText(text, new Point(Snap(start), Snap(y)));
    }

    // Automation: each drawn part is offered as an item that can be read and invoked.

    protected abstract IEnumerable<string> PartKeys { get; }
    protected abstract string PartName(string key);
    protected abstract string PartStatus(string key);

    /// <summary>In drawing coordinates.</summary>
    protected abstract Rect PartArea(string key);
    protected abstract void PartInvoke(string key);
    protected override AutomationPeer OnCreateAutomationPeer() => new WholePeer(this);

    private Rect OnScreen(string key)
    {
        if (!IsVisible || PresentationSource.FromVisual(this) is null || Own(PartArea(key)) is not { IsEmpty: false } area) return Rect.Empty;
        return new Rect(PointToScreen(area.TopLeft), PointToScreen(area.BottomRight));
    }

    private sealed class WholePeer : FrameworkElementAutomationPeer
    {
        private readonly Dictionary<string, PartPeer> _parts = [];
        public WholePeer(Drafted owner) : base(owner) { }
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;
        protected override string GetClassNameCore() => Owner.GetType().Name;
        protected override List<AutomationPeer> GetChildrenCore()
        {
            var drawn = (Drafted)Owner;
            return drawn.PartKeys.Select(key => _parts.TryGetValue(key, out var part) ? part : _parts[key] = new PartPeer(drawn, key)).ToList<AutomationPeer>();
        }
    }

    private sealed class PartPeer : AutomationPeer, IInvokeProvider
    {
        private readonly Drafted _owner;
        private readonly string _key;
        public PartPeer(Drafted owner, string key) { _owner = owner; _key = key; }
        public void Invoke() => _owner.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => _owner.PartInvoke(_key)));
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.Invoke ? this : null;
        protected override string GetNameCore() => _owner.PartName(_key);
        protected override string GetItemStatusCore() => _owner.PartStatus(_key);
        protected override string GetAutomationIdCore() => _key;
        protected override Rect GetBoundingRectangleCore() => _owner.OnScreen(_key);
        protected override Point GetClickablePointCore() => _owner.OnScreen(_key) is { IsEmpty: false } r ? new Point(r.X + r.Width / 2, r.Y + r.Height / 2) : new Point(double.NaN, double.NaN);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;
        protected override string GetClassNameCore() => "Part";
        protected override List<AutomationPeer>? GetChildrenCore() => null;
        protected override AutomationPeer? GetLabeledByCore() => null;
        protected override AutomationOrientation GetOrientationCore() => AutomationOrientation.None;
        protected override string GetAcceleratorKeyCore() => "";
        protected override string GetAccessKeyCore() => "";
        protected override string GetHelpTextCore() => "";
        protected override string GetItemTypeCore() => "";
        protected override bool HasKeyboardFocusCore() => false;
        protected override bool IsKeyboardFocusableCore() => false;
        protected override bool IsContentElementCore() => true;
        protected override bool IsControlElementCore() => true;
        protected override bool IsEnabledCore() => _owner.IsEnabled;
        protected override bool IsOffscreenCore() => !_owner.IsVisible;
        protected override bool IsPasswordCore() => false;
        protected override bool IsRequiredForFormCore() => false;
        protected override void SetFocusCore() => _owner.Focus();
    }
}
