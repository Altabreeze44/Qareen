using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Qareen.Core;

namespace Qareen.Pane;

public sealed class SheetEventArgs : RoutedEventArgs
{
    public SheetEventArgs(RoutedEvent routed, string key, Rect area) : base(routed) { Key = key; Area = area; }
    public string Key { get; }

    /// <summary>The sheet's caption in the wall's own coordinates, for placing a menu under it.</summary>
    public Rect Area { get; }
}

/// <summary>Every sheet in miniature, drawn from its real layout. Pressing one opens it; pressing its status, or the right button, asks to change it.</summary>
public class SheetWall : Drafted
{
    private const double Side = 16, Gap = 10, Caption = 31, HeadingHeight = 41, Between = 12;

    /// <summary>Width of the title panel as a share of the paper.</summary>
    private const double Panel = 0.12;
    private const FrameworkPropertyMetadataOptions Anew = FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender;

    public static readonly DependencyProperty SheetsProperty = DependencyProperty.Register(nameof(Sheets), typeof(IReadOnlyList<PlanSheet>), typeof(SheetWall), new FrameworkPropertyMetadata(Array.Empty<PlanSheet>(), Anew, (o, _) => ((SheetWall)o).Forget()));
    public static readonly DependencyProperty PicturesProperty = DependencyProperty.Register(nameof(Pictures), typeof(IReadOnlyDictionary<string, SheetPicture>), typeof(SheetWall), new FrameworkPropertyMetadata(null, Anew, (o, _) => ((SheetWall)o).Forget()));
    public static readonly DependencyProperty OpenKeyProperty = DependencyProperty.Register(nameof(OpenKey), typeof(string), typeof(SheetWall), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TitleSideProperty = DependencyProperty.Register(nameof(TitleSide), typeof(Dock), typeof(SheetWall), new FrameworkPropertyMetadata(Dock.Right, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly RoutedEvent SheetChosenEvent = EventManager.RegisterRoutedEvent(nameof(SheetChosen), RoutingStrategy.Bubble, typeof(EventHandler<SheetEventArgs>), typeof(SheetWall));
    public static readonly RoutedEvent StatusAskedEvent = EventManager.RegisterRoutedEvent(nameof(StatusAsked), RoutingStrategy.Bubble, typeof(EventHandler<SheetEventArgs>), typeof(SheetWall));

    private sealed class Item
    {
        public Item(PlanSheet sheet, SheetPicture? picture, int row, Rect paper) { Sheet = sheet; Picture = picture; Row = row; Paper = paper; }
        public PlanSheet Sheet { get; }
        public SheetPicture? Picture { get; }
        public int Row { get; }
        public Rect Paper { get; }
        public Rect Below => new(Paper.X, Paper.Bottom, Paper.Width, 26);
        public Rect Status => new(Paper.X, Paper.Bottom, Paper.Width * 0.6, 26);
        public Rect Cell => new(Paper.X - Gap / 2, Paper.Y - 4, Paper.Width + Gap, Paper.Height + Caption);
    }

    private sealed class Heading
    {
        public Heading(string title, int done, int total, double y) { Title = title; Done = done; Total = total; Y = y; }
        public string Title { get; }
        public int Done { get; }
        public int Total { get; }
        public double Y { get; }
    }

    private readonly DrawingVisual _mark = new();
    private readonly ToolTip _tip = new() { Placement = PlacementMode.Mouse, FlowDirection = FlowDirection.RightToLeft, FontSize = 13 };
    private readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private List<Item> _items = [];
    private List<Heading> _headings = [];
    private double _composed = double.NaN, _height;
    private string? _over, _at;
    private bool _overStatus, _byKeyboard;

    public IReadOnlyList<PlanSheet> Sheets { get => (IReadOnlyList<PlanSheet>)GetValue(SheetsProperty) ?? []; set => SetValue(SheetsProperty, value); }

    /// <summary>Layouts by sheet key. A sheet without one is drawn as a dashed outline.</summary>
    public IReadOnlyDictionary<string, SheetPicture>? Pictures { get => (IReadOnlyDictionary<string, SheetPicture>?)GetValue(PicturesProperty); set => SetValue(PicturesProperty, value); }
    public string? OpenKey { get => (string?)GetValue(OpenKeyProperty); set => SetValue(OpenKeyProperty, value); }

    /// <summary>The edge the template's title panel stands on: Left or Right.</summary>
    public Dock TitleSide { get => (Dock)GetValue(TitleSideProperty); set => SetValue(TitleSideProperty, value); }
    public event EventHandler<SheetEventArgs> SheetChosen { add => AddHandler(SheetChosenEvent, value); remove => RemoveHandler(SheetChosenEvent, value); }
    public event EventHandler<SheetEventArgs> StatusAsked { add => AddHandler(StatusAskedEvent, value); remove => RemoveHandler(StatusAskedEvent, value); }

    /// <summary>What the tooltip says about the sheet under the pointer.</summary>
    public string? Hint { get; private set; }

    public SheetWall()
    {
        AutomationProperties.SetName(this, "لوحات المشروع");
        AddVisualChild(_mark);
        _wait.Tick += (_, _) => { _wait.Stop(); if (Hint != null && IsMouseOver) { _tip.FontFamily = FontFamily; _tip.PlacementTarget = this; _tip.IsOpen = true; } };
        Unloaded += (_, _) => PointAt(null, false);
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _mark;

    // The arrangement

    private void Forget() => _composed = double.NaN;

    protected override Size MeasureOverride(Size room)
    {
        var width = double.IsInfinity(room.Width) ? 344 : room.Width;
        Compose(width);
        return new Size(width, _height);
    }

    protected override Size ArrangeOverride(Size size) { Compose(size.Width); return size; }

    private void Compose(double width)
    {
        if (Math.Abs(width - _composed) < 0.01) return;
        _composed = width;
        _items = [];
        _headings = [];
        SheetPicture? Real(PlanSheet s) => Pictures != null && Pictures.TryGetValue(s.Key, out var p) && p.Width > 0 && p.Height > 0 ? p : null;
        var pictures = Sheets.Select(Real).OfType<SheetPicture>().ToList();
        // An unknown sheet takes the size most of the others have.
        var usual = pictures.GroupBy(p => (p.Width, p.Height)).OrderByDescending(g => g.Count()).Select(g => g.Key).DefaultIfEmpty((420, 297)).First();
        double inner = Math.Max(60, width - 2 * Side), y = 0, scale = WallLayout.Scale(pictures.Select(p => p.Width).DefaultIfEmpty(usual.Item1), inner, Gap);
        var row = 0;

        void Hang(string title, int done, int total, IReadOnlyList<PlanSheet> sheets)
        {
            y += Between;
            _headings.Add(new Heading(title, done, total, y));
            y += HeadingHeight;
            var papers = sheets.Select(s => Real(s) is { } p ? (p.Width, p.Height) : usual).ToList();
            var places = WallLayout.Flow(papers, scale, inner, Gap, Caption, y, out y);
            for (var i = 0; i < places.Count; i++) _items.Add(new Item(sheets[i], Real(sheets[i]), row + places[i].Row, new Rect(Side + places[i].X, places[i].Y, places[i].Width, places[i].Height)));
            row += places[places.Count - 1].Row + 1;
        }

        // The plan sheet itself belongs to no stage and comes first, as it does in the set.
        var outside = Sheets.Where(s => s.Stage.IsNone).ToList();
        if (outside.Count > 0) Hang(outside.Count == Sheets.Count ? "كل اللوحات" : "خارج المراحل", 0, 0, outside);
        foreach (var stage in new WorkPlan(Sheets).Stages) Hang(stage.Stage.Title, stage.Done, stage.Sheets.Count, stage.Sheets);
        _height = Math.Ceiling(_items.Count == 0 ? 72 : y);
    }

    // The drawing

    protected override void Draw(DrawingContext ink)
    {
        Fill(ink, Brushes.Transparent, 0, 0, ActualWidth, ActualHeight);
        if (_items.Count == 0) Write(ink, Lettering("لا توجد لوحات في هذا المشروع", 13, Quiet), ActualWidth / 2, 26, 0.5);
        foreach (var heading in _headings) DrawHeading(ink, heading);
        foreach (var item in _items) DrawSheet(ink, item);
        DrawMark();
    }

    private void DrawHeading(DrawingContext ink, Heading heading)
    {
        double right = ActualWidth - Side, line = heading.Y + 29;
        var title = Lettering(heading.Title, 16, Text, max: right - Side - 60);
        Write(ink, title, right, heading.Y + 20 - title.Baseline, 1);
        Fill(ink, Rule, Side, line, right - Side, 2);
        if (heading.Total == 0) return;
        var count = Lettering($"{heading.Done} من {heading.Total}", 12, Quiet);
        Write(ink, count, Side, heading.Y + 20 - count.Baseline, 0);
        var share = (right - Side) * heading.Done / heading.Total;
        Fill(ink, Accent, right - share, line, share, 2);
    }

    private void DrawSheet(DrawingContext ink, Item item)
    {
        var paper = item.Paper;
        var open = item.Sheet.Key == OpenKey;
        if (item.Picture is { } picture)
        {
            Fill(ink, Paper, paper.X, paper.Y, paper.Width, paper.Height);
            var scale = paper.Width / picture.Width;
            Within(ink, paper, () => { foreach (var box in picture.Boxes) DrawBox(ink, box, new Rect(paper.X + box.X * scale, paper.Y + box.Y * scale, Math.Max(0, box.Width * scale), Math.Max(0, box.Height * scale))); });
            DrawPanel(ink, item);
            Frame(ink, RuleStrong, paper, 1);
        }
        else
        {
            var dashes = new Pen(RuleStrong, 1) { DashStyle = new DashStyle([3, 3], 0) };
            dashes.Freeze();
            ink.DrawRectangle(null, dashes, new Rect(Snap(paper.X) + 0.5, Snap(paper.Y) + 0.5, Math.Max(1, Snap(paper.Width) - 1), Math.Max(1, Snap(paper.Height) - 1)));
        }
        if (open) Frame(ink, Accent, new Rect(paper.X - 4, paper.Y - 4, paper.Width + 8, paper.Height + 8), 2);

        var number = Lettering(item.Sheet.Number, 13, Text, open, false, paper.Width);
        double baseline = paper.Bottom + 19;
        Write(ink, number, paper.Right, baseline - number.Baseline, 1);
        // An untouched sheet says nothing: its empty title panel is enough, and the words left are the ones that matter.
        if (item.Sheet.State == SheetState.NotStarted) return;
        var room = paper.Width - number.Width - 4;
        var state = Lettering(item.Sheet.StatusText, 11.5, item.Sheet.State is null ? Warn : Quiet);
        // A wording the plan does not know must not pass for an untouched sheet.
        if (state.Width > room && item.Sheet.State is null) state = Lettering("؟", 13, Warn, true);
        if (state.Width <= room + 0.5) Write(ink, state, paper.X, baseline - state.Baseline, 0);
    }

    /// <summary>The template's title panel. It fills up as the sheet advances, so a finished set reads as solid edges.</summary>
    private void DrawPanel(DrawingContext ink, Item item)
    {
        var paper = item.Paper;
        double wide = Math.Max(6, paper.Width * Panel), x = TitleSide == Dock.Left ? paper.X : paper.Right - wide;
        var share = item.Sheet.State switch { SheetState.InProgress => 1 / 3.0, SheetState.InReview => 2 / 3.0, SheetState.Done => 1, _ => 0 };
        Fill(ink, Paper, x, paper.Y, wide, paper.Height);
        Fill(ink, MainEdge, x, paper.Bottom - paper.Height * share, wide, paper.Height * share);
        Fill(ink, RuleStrong, TitleSide == Dock.Left ? x + wide - 1 : x, paper.Y, 1, paper.Height);
    }

    private void DrawBox(DrawingContext ink, SheetBox box, Rect at)
    {
        if (at.Width < 1 || at.Height < 1) return;
        switch (box.Kind)
        {
            // A drawing: a toned area.
            case SheetBoxKind.View: Fill(ink, Rule, at.X, at.Y, at.Width, at.Height); break;
            // A schedule: ruled rows under a heading line.
            case SheetBoxKind.Schedule:
                Fill(ink, Paper, at.X, at.Y, at.Width, at.Height);
                for (var y = at.Y + 3; y < at.Bottom - 1; y += 3) Fill(ink, RuleStrong, at.X, y, at.Width, 0.5);
                Fill(ink, RuleStrong, at.X, at.Y, at.Width, 1.5);
                break;
            // A picture: crossed corners, as image frames are drawn.
            default:
                Fill(ink, Paper, at.X, at.Y, at.Width, at.Height);
                Stroke(ink, RuleStrong, 0.75, at.TopLeft, at.BottomRight);
                Stroke(ink, RuleStrong, 0.75, at.TopRight, at.BottomLeft);
                Frame(ink, RuleStrong, at, 1);
                break;
        }
    }

    /// <summary>What follows the pointer or the arrow keys lives in its own visual, so the sheets are not drawn again.</summary>
    private void DrawMark()
    {
        using var context = _mark.RenderOpen();
        Upright(context, ink =>
        {
            if (Find(_over) is { } over)
            {
                if (!_overStatus) Frame(ink, Text, over.Paper, 1.5);
                else
                {
                    // The word appears underlined, as links do in the panel.
                    var word = Lettering(over.Sheet.StatusText, 11.5, Text, max: over.Paper.Width);
                    var y = over.Paper.Bottom + 19;
                    Fill(ink, Paper, over.Paper.X, over.Paper.Bottom + 5, word.Width + 2, 20);
                    Write(ink, word, over.Paper.X, y - word.Baseline, 0);
                    Fill(ink, Text, over.Paper.X, y + 3, word.Width, 1);
                }
            }
            if (_byKeyboard && IsKeyboardFocused && Find(_at) is { } at) Frame(ink, Text, new Rect(at.Paper.X - 5, at.Paper.Y - 5, at.Paper.Width + 10, at.Paper.Height + 33), 1.5);
        });
    }

    // The hand

    private Item? Find(string? key) => key is null ? null : _items.FirstOrDefault(i => i.Sheet.Key == key);
    private Item? Hit(Point at) => _items.FirstOrDefault(i => i.Cell.Contains(at));
    private void Raise(RoutedEvent routed, Item item) => RaiseEvent(new SheetEventArgs(routed, item.Sheet.Key, Own(item.Below)));

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { base.OnMouseLeftButtonDown(e); Press(e, false); }
    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e) { base.OnMouseRightButtonDown(e); Press(e, true); }

    // Acts on press: Revit may take the focus back before the button is released.
    private void Press(MouseButtonEventArgs e, bool right)
    {
        var at = Pointer(e);
        if (Hit(at) is not { } item) return;
        e.Handled = true;
        _at = item.Sheet.Key;
        _byKeyboard = false;
        HideTip();
        Focus();
        DrawMark();
        Raise(right || item.Status.Contains(at) ? StatusAskedEvent : SheetChosenEvent, item);
    }

    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); var at = Pointer(e); var item = Hit(at); PointAt(item, item?.Status.Contains(at) == true); }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); PointAt(null, false); }

    private void HideTip() { _wait.Stop(); _tip.IsOpen = false; }

    private void PointAt(Item? item, bool status)
    {
        if (_over == item?.Sheet.Key && _overStatus == status) return;
        if (_over != item?.Sheet.Key)
        {
            HideTip();
            _tip.Content = Hint = item is null ? null : $"{item.Sheet.Number}  {item.Sheet.Name}{(item.Sheet.State is null ? $"\nالحالة: {item.Sheet.StatusText}" : "")}{(item.Picture is null ? "\nلم يُقرأ تخطيطها بعد" : "")}";
            if (item != null) _wait.Start();
        }
        _over = item?.Sheet.Key;
        _overStatus = status;
        Cursor = item is null ? null : Cursors.Hand;
        DrawMark();
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); DrawMark(); }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); DrawMark(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_items.Count == 0 || e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.Enter or Key.Space or Key.Apps)) return;
        e.Handled = true;
        _byKeyboard = true;
        var now = Find(_at);
        if (now is null) { _at = (Find(OpenKey) ?? _items[0]).Sheet.Key; DrawMark(); Reveal(_at); return; }
        var i = _items.IndexOf(now);
        switch (e.Key)
        {
            case Key.Enter: Raise(SheetChosenEvent, now); return;
            case Key.Space or Key.Apps: Raise(StatusAskedEvent, now); return;
            case Key.Left: i = Math.Min(_items.Count - 1, i + 1); break;
            case Key.Right: i = Math.Max(0, i - 1); break;
            case Key.Home: i = 0; break;
            case Key.End: i = _items.Count - 1; break;
            default:
                double Off(Item other) => Math.Abs(other.Paper.X + other.Paper.Width / 2 - now.Paper.X - now.Paper.Width / 2);
                var next = _items.Where(o => o.Row == now.Row + (e.Key == Key.Down ? 1 : -1)).OrderBy(Off).FirstOrDefault();
                if (next != null) i = _items.IndexOf(next);
                break;
        }
        _at = _items[i].Sheet.Key;
        DrawMark();
        Reveal(_at);
    }

    // For screen readers and UI automation

    protected override IEnumerable<string> PartKeys => _items.Select(i => i.Sheet.Key);
    protected override string PartName(string key) => Find(key)?.Sheet is { } s ? $"{s.Number} {s.Name}" : "";
    protected override string PartStatus(string key) => Find(key)?.Sheet is { } s ? s.StatusText + (key == OpenKey ? "، مفتوحة" : "") : "";
    protected override Rect PartArea(string key) => Find(key)?.Cell ?? Rect.Empty;
    protected override void PartInvoke(string key) { if (Find(key) is { } item) Raise(SheetChosenEvent, item); }
}
