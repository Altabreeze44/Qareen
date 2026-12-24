using System;
using System.Collections.Generic;
using System.Windows.Input;
using System.Windows.Media;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using Qareen.Pane;
using Panel = Qareen.Pane.Panel;
using Color = System.Windows.Media.Color;

namespace Qareen.Revit;

/// <summary>Registers the panel, shows it beside projects made from the template, and keeps the two in step.</summary>
public sealed class App : IExternalApplication, IDockablePaneProvider
{
    public static readonly DockablePaneId PaneId = new(new Guid("6E0C5B62-55C1-4E0B-9A2D-0B7C2B3F4D91"));
    private readonly PanelModel _model = new();
    private readonly HashSet<string> _greeted = [];
    private Companion? _companion;
    private Panel? _panel;
    internal static Panel? Shown { get; private set; }
    internal static News? Fresh { get; private set; }
    internal static string Number => typeof(App).Assembly.GetName().Version?.ToString(3) ?? "";
    internal static Companion? Working { get; private set; }

    /// <summary>The panel carries every message, so it is in view before its tools start.</summary>
    internal static void Bring(UIApplication app)
    {
        if (DockablePane.PaneExists(PaneId) && app.GetDockablePane(PaneId) is { } pane && !pane.IsShown()) pane.Show();
        Working?.Load(app, false);
    }

    public Result OnStartup(UIControlledApplication app)
    {
        _companion = new Companion(_model);
        Working = _companion;
        Fresh = new News(Companion.NewsFile, Number);
        _panel = new Panel(_model, _companion, Fresh);
        app.RegisterDockablePane(PaneId, "القرين", this);

        var ribbon = app.CreateRibbonPanel("القرين");
        var button = (PushButton)ribbon.AddItem(new PushButtonData("QareenToggle", "القرين", typeof(App).Assembly.Location, typeof(ToggleCommand).FullName));
        button.ToolTip = "يُظهر لوحة القرين أو يخفيها: بيانات العميل واللوحات والمناسيب والعائلات والإخراج والهوية.";
        button.LargeImage = Mark(32);
        button.Image = Mark(16);

        foreach (var (id, title, tip, command) in new[] { ("QareenCad", "أوتوكاد", "كل اللوحات التي تختارها في ملف DWG واحد.", typeof(CadCommand)), ("QareenShots", "لقطات", "صور كاملة من أماكن محددة، جاهزة للرندر.", typeof(ShotsCommand)), ("QareenReport", "أبلغ عن خطأ", "اكتب المشكلة وانسخها. لا يُرسل شيء تلقائيًا.", typeof(ReportCommand)), ("QareenAbout", "عن القرين", "من طوّره ولماذا، وصفحاته.", typeof(AboutCommand)) })
        {
            var more = (PushButton)ribbon.AddItem(new PushButtonData(id, title, typeof(App).Assembly.Location, command.FullName));
            more.ToolTip = tip;
            // Reporting a problem matters most when no file opens.
            if (typeof(IExternalCommandAvailability).IsAssignableFrom(command)) more.AvailabilityClassName = command.FullName;
            more.LargeImage = Mark(32);
            more.Image = Mark(16);
        }
        Shown = _panel;

        Fresh.Start();
        app.Idling += OnIdling;
        app.ControlledApplication.DocumentChanged += (_, e) => _companion.Watch(e);
        app.ViewActivated += (_, _) => _companion.MarkStale();
        app.ControlledApplication.DocumentClosed += (_, _) => _companion.MarkStale();
        app.ControlledApplication.DocumentSavedAs += (_, _) => _companion.MarkStale();
#if REVIT2024_UP
        _panel.Night = UIThemeManager.CurrentTheme == UITheme.Dark;
        app.ThemeChanged += (_, _) => _panel.Night = UIThemeManager.CurrentTheme == UITheme.Dark;
#endif
        return Result.Succeeded;
    }

    public Result OnShutdown(UIControlledApplication app)
    {
        app.Idling -= OnIdling;
        return Result.Succeeded;
    }

    public void SetupDockablePane(DockablePaneProviderData data)
    {
        data.FrameworkElement = _panel;
        data.VisibleByDefault = false;
        data.InitialState = new DockablePaneState { DockPosition = DockPosition.Right, MinimumWidth = 320 };
        // A press on the panel ends an open drawing command; otherwise Revit would keep every request waiting for it.
        data.EditorInteraction = new EditorInteraction(EditorInteractionType.Dismiss);
    }

    /// <summary>Reading waits for idle time, so drawing is never slowed down.</summary>
    private void OnIdling(object? sender, IdlingEventArgs e)
    {
        if (sender is not UIApplication app || _companion is null || !_companion.IsStale) return;
        // Replacing rows under a pressed button would lose the press.
        if (Mouse.LeftButton == MouseButtonState.Pressed || !DockablePane.PaneExists(PaneId)) return;
        var pane = app.GetDockablePane(PaneId);
        // A hidden panel reads each project once, to know whether to open.
        if (!pane.IsShown() && (app.ActiveUIDocument is not { } ui || _companion.Knows(ui.Document))) return;
        _companion.Load(app, false);
        // Opens by itself once per project, unless the user closed it with its button.
        if (app.ActiveUIDocument != null && _model.IsFromTemplate && _greeted.Add(_model.State.ProjectKey) && !Companion.StaysClosed && !pane.IsShown()) pane.Show();
    }

    /// <summary>The mark: a sheet and its twin.</summary>
    private static DrawingImage Mark(double size)
    {
        var ink = new SolidColorBrush(Color.FromRgb(0x12, 0x12, 0x12));
        var gold = new SolidColorBrush(Color.FromRgb(0xB0, 0x8D, 0x57));
        var u = size / 16;
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new System.Windows.Rect(0, 0, size, size))));
        drawing.Children.Add(new GeometryDrawing(Brushes.White, new Pen(gold, 1.4 * u), new RectangleGeometry(new System.Windows.Rect(1.7 * u, 1.7 * u, 8 * u, 10.6 * u))));
        drawing.Children.Add(new GeometryDrawing(ink, new Pen(Brushes.White, 0.6 * u), new RectangleGeometry(new System.Windows.Rect(6 * u, 3.8 * u, 8.6 * u, 11 * u))));
        drawing.Children.Add(new GeometryDrawing(gold, null, new RectangleGeometry(new System.Windows.Rect(7.6 * u, 11.6 * u, 5.4 * u, 1.4 * u))));
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }
}

[Transaction(TransactionMode.Manual)]
public sealed class ToggleCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
    {
        // Revit creates panels only while it starts. An add-in loaded into a running session is registered but has none yet.
        if (!DockablePane.PaneExists(App.PaneId))
        {
            TaskDialog.Show("القرين", "تظهر لوحة القرين بعد إعادة تشغيل Revit.\nاحفظ عملك، ثم أغلق Revit وافتحه من جديد.");
            return Result.Cancelled;
        }
        var pane = data.Application.GetDockablePane(App.PaneId);
        Companion.StaysClosed = pane.IsShown();
        if (pane.IsShown()) pane.Hide(); else pane.Show();
        return Result.Succeeded;
    }
}

[Transaction(TransactionMode.Manual)]
public sealed class CadCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements) { App.Bring(data.Application); App.Shown?.OpenCad(); return Result.Succeeded; }
}

[Transaction(TransactionMode.Manual)]
public sealed class ShotsCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements) { App.Bring(data.Application); App.Shown?.OpenShots(); return Result.Succeeded; }
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class AboutCommand : IExternalCommand, IExternalCommandAvailability
{
    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements) { AboutWindow.Present(App.Number, App.Fresh); return Result.Succeeded; }
    public bool IsCommandAvailable(UIApplication app, CategorySet selected) => true;
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class ReportCommand : IExternalCommand, IExternalCommandAvailability
{
    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements) { App.Shown?.OpenReport(App.Number, data.Application.Application.VersionNumber); return Result.Succeeded; }
    public bool IsCommandAvailable(UIApplication app, CategorySet selected) => true;
}
