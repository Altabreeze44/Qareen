using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace Qareen.Pane;

/// <summary>The look shared by Qareen's windows and its installer: an ink title block, a gold rule, ruled white paper.</summary>
internal static class Brand
{
    public static readonly Brush Ink = Solid(0x12, 0x12, 0x12), Gold = Solid(0xB0, 0x8D, 0x57), GoldText = Solid(0x7A, 0x5C, 0x2E), Paper = Brushes.White, Wash = Solid(0xF6, 0xF4, 0xF0),
        Rule = Solid(0xE2, 0xDF, 0xD8), Quiet = Solid(0x66, 0x66, 0x66), OnInk = Solid(0xF2, 0xEF, 0xE8), Faint = Solid(0xB9, 0xB4, 0xAA), Good = Solid(0x1E, 0x6B, 0x3A), Bad = Solid(0xA8, 0x36, 0x1C);
    public static readonly FontFamily Font = new("Dubai, Segoe UI");

    private const string Styles = """
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Style x:Key="Focus" TargetType="Control"><Setter Property="Template"><Setter.Value><ControlTemplate><Rectangle Margin="-3" Stroke="#B08D57" StrokeThickness="1.5" /></ControlTemplate></Setter.Value></Setter></Style>
          <Style x:Key="Act" TargetType="Button">
            <Setter Property="Foreground" Value="White" /><Setter Property="Background" Value="#121212" /><Setter Property="Padding" Value="26,9" /><Setter Property="Cursor" Value="Hand" /><Setter Property="FontSize" Value="15" /><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}" />
            <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
              <Border x:Name="B" Background="{TemplateBinding Background}" BorderBrush="#121212" BorderThickness="1" Padding="{TemplateBinding Padding}"><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" /></Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="B" Property="Background" Value="#2A2723" /><Setter TargetName="B" Property="BorderBrush" Value="#B08D57" /></Trigger>
                <Trigger Property="IsPressed" Value="True"><Setter TargetName="B" Property="Background" Value="#B08D57" /></Trigger>
                <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.35" /></Trigger>
              </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
          </Style>
          <Style x:Key="Line" TargetType="Button">
            <Setter Property="Foreground" Value="#161616" /><Setter Property="Background" Value="Transparent" /><Setter Property="Padding" Value="16,8" /><Setter Property="BorderThickness" Value="1" /><Setter Property="Cursor" Value="Hand" /><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}" />
            <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
              <Border x:Name="B" Background="{TemplateBinding Background}" BorderBrush="#9A958A" BorderThickness="{TemplateBinding BorderThickness}" Padding="{TemplateBinding Padding}"><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" /></Border>
              <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="B" Property="BorderBrush" Value="#B08D57" /><Setter TargetName="B" Property="Background" Value="#22B08D57" /></Trigger><Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.35" /></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
          </Style>
          <Style x:Key="Chip" TargetType="ToggleButton">
            <Setter Property="Foreground" Value="#161616" /><Setter Property="Padding" Value="14,7" /><Setter Property="Margin" Value="0,0,8,8" /><Setter Property="Cursor" Value="Hand" /><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}" />
            <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ToggleButton">
              <Border x:Name="B" Background="White" BorderBrush="#CFCABF" BorderThickness="1" Padding="{TemplateBinding Padding}"><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" /></Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="B" Property="BorderBrush" Value="#B08D57" /></Trigger>
                <Trigger Property="IsChecked" Value="True"><Setter TargetName="B" Property="Background" Value="#121212" /><Setter TargetName="B" Property="BorderBrush" Value="#121212" /><Setter Property="Foreground" Value="White" /></Trigger>
                <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.4" /></Trigger>
              </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
          </Style>
          <Style x:Key="Tick" TargetType="CheckBox">
            <Setter Property="Foreground" Value="#161616" /><Setter Property="Cursor" Value="Hand" /><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}" />
            <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="CheckBox">
              <Border x:Name="R" Background="Transparent" Padding="4,5"><DockPanel>
                <Border x:Name="B" DockPanel.Dock="Left" Width="17" Height="17" BorderBrush="#9A958A" BorderThickness="1.2" Background="White" VerticalAlignment="Center" Margin="0,0,10,0"><Path x:Name="M" Data="M3,7 L6.2,10.4 L12,3.8" Stroke="White" StrokeThickness="2" FlowDirection="LeftToRight" Visibility="Hidden" /></Border>
                <ContentPresenter VerticalAlignment="Center" /></DockPanel></Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="R" Property="Background" Value="#F6F4F0" /><Setter TargetName="B" Property="BorderBrush" Value="#B08D57" /></Trigger>
                <Trigger Property="IsChecked" Value="True"><Setter TargetName="B" Property="Background" Value="#B08D57" /><Setter TargetName="B" Property="BorderBrush" Value="#B08D57" /><Setter TargetName="M" Property="Visibility" Value="Visible" /></Trigger>
                <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.4" /></Trigger>
              </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
          </Style>
        </ResourceDictionary>
        """;

    public static ResourceDictionary Load() => (ResourceDictionary)XamlReader.Parse(Styles);

    public static TextBlock Text(string text, double size, Brush brush, bool strong = false) => new() { Text = text, FontSize = size, Foreground = brush, FontWeight = strong ? FontWeights.Medium : FontWeights.Normal, TextWrapping = TextWrapping.Wrap };

    public static Button Button(FrameworkElement owner, string style, string text, Action act)
    {
        var button = new Button { Content = text, Style = (Style)owner.Resources[style] };
        button.Click += (_, _) => act();
        return button;
    }

    /// <summary>The mark: a sheet and its twin.</summary>
    public static FrameworkElement Mark(double size)
    {
        var canvas = new Canvas { Width = 16, Height = 16, FlowDirection = FlowDirection.LeftToRight };
        void Box(double x, double y, double w, double h, Brush fill, Brush? edge, double thick) { var r = new System.Windows.Shapes.Rectangle { Width = w, Height = h, Fill = fill, Stroke = edge, StrokeThickness = thick }; Canvas.SetLeft(r, x); Canvas.SetTop(r, y); canvas.Children.Add(r); }
        Box(1, 1, 9.4, 12, Brushes.Transparent, Gold, 1.2);
        Box(5.4, 3.2, 9.6, 12, Ink, OnInk, 0.8);
        Box(7.2, 11.4, 6, 1.5, Gold, null, 0);
        return new Viewbox { Width = size, Height = size, Child = canvas };
    }

    /// <summary>Opens a page in the user's own browser. Only addresses written in this program are ever passed.</summary>
    public static void Browse(string address)
    {
        try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose(); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { MessageBox.Show("لم يُفتح المتصفح. العنوان:\n" + address, "القرين"); }
    }

    /// <summary>Comes into view softly; skipped when Windows is set to show no animations.</summary>
    public static void Enter(UIElement element, double delay, double from = 14, double seconds = 0.5)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        var shift = new TranslateTransform(0, from);
        element.RenderTransform = shift;
        element.Opacity = 0;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(seconds)) { BeginTime = TimeSpan.FromSeconds(delay), EasingFunction = ease });
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(from, 0, TimeSpan.FromSeconds(seconds)) { BeginTime = TimeSpan.FromSeconds(delay), EasingFunction = ease });
    }

    private static Brush Solid(byte r, byte g, byte b) { var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush; }
}

/// <summary>One choice out of a few, all visible at once.</summary>
internal sealed class Choice<T> : WrapPanel
{
    private readonly Dictionary<ToggleButton, T> _chips = [];
    public Choice(FrameworkElement owner, string name, IEnumerable<(string Title, T Value)> options, T now)
    {
        AutomationProperties.SetName(this, name);
        foreach (var (title, value) in options)
        {
            var chip = new RadioChip { Content = title, Style = (Style)owner.Resources["Chip"], IsChecked = EqualityComparer<T>.Default.Equals(value, now) };
            AutomationProperties.SetName(chip, $"{name}: {title}");
            chip.Checked += (_, _) => { foreach (var other in _chips.Keys.Where(c => c != chip)) other.IsChecked = false; Changed?.Invoke(); };
            _chips.Add(chip, value);
            Children.Add(chip);
        }
    }
    public event Action? Changed;
    public string Title => (string)_chips.First(c => c.Key.IsChecked == true).Key.Content;
    public T Value => _chips.First(c => c.Key.IsChecked == true).Value;

    private sealed class RadioChip : ToggleButton { protected override void OnToggle() => IsChecked = true; }
}

/// <summary>A window drawn like the template's title block. It opens over Revit and closes with Esc.</summary>
internal abstract class BrandWindow : Window
{
    protected readonly StackPanel Body = new() { Margin = new Thickness(30, 22, 30, 10) };
    protected readonly DockPanel Foot = new() { Margin = new Thickness(30, 14, 30, 20), LastChildFill = true };
    private readonly Border _frame;

    protected BrandWindow(string title, string line, double width, double height)
    {
        Title = title;
        foreach (var key in Brand.Load() is var styles ? styles.Keys.Cast<object>().ToList() : []) Resources[key] = styles[key];
        FlowDirection = FlowDirection.RightToLeft;
        FontFamily = Brand.Font;
        FontSize = 14;
        Foreground = Brand.Ink;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        UseLayoutRounding = true;
        Width = width + 40;
        Height = Math.Min(height + 40, SystemParameters.WorkArea.Height);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var close = new Button { Content = "✕", Style = (Style)Resources["Line"], Foreground = Brand.Faint, BorderThickness = new Thickness(0), Padding = new Thickness(9, 4, 9, 4), VerticalAlignment = VerticalAlignment.Top, ToolTip = "إغلاق", IsCancel = true };
        AutomationProperties.SetName(close, "إغلاق");
        close.Click += (_, _) => Close();
        var words = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Brand.Text(title, 23, Brand.OnInk, true));
        words.Children.Add(Brand.Text(line, 13.5, Brand.Faint));
        var head = new DockPanel { Margin = new Thickness(28, 20, 18, 18) };
        DockPanel.SetDock(close, Dock.Right);
        var mark = Brand.Mark(46);
        DockPanel.SetDock(mark, Dock.Left);
        head.Children.Add(close); head.Children.Add(mark); head.Children.Add(words);
        var block = new Border { Background = Brand.Ink, BorderBrush = Brand.Gold, BorderThickness = new Thickness(0, 0, 0, 3), Child = head };
        block.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };

        var page = new DockPanel();
        DockPanel.SetDock(block, Dock.Top);
        var foot = new Border { BorderBrush = Brand.Rule, BorderThickness = new Thickness(0, 1, 0, 0), Child = Foot };
        DockPanel.SetDock(foot, Dock.Bottom);
        page.Children.Add(block); page.Children.Add(foot);
        page.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = Body, Focusable = false });
        _frame = new Border { Background = Brand.Paper, Margin = new Thickness(20), Child = page, Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.35 } };
        Content = _frame;
        Loaded += (_, _) => { Brand.Enter(_frame, 0, 18, 0.35); First(); };
    }

    /// <summary>Where typing or Enter goes when a page opens.</summary>
    protected virtual void First() => Foot.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));

    /// <summary>Room for the steps below a list on a small screen.</summary>
    protected static double ListHeight(double wanted) => SystemParameters.WorkArea.Height < 880 ? Math.Min(wanted, 116) : wanted;

    /// <summary>A line at the foot that tells what will happen, and is read aloud when it changes.</summary>
    protected static TextBlock Live(string text = "")
    {
        var line = Brand.Text(text, 13, Brand.Quiet);
        line.VerticalAlignment = VerticalAlignment.Center;
        line.Margin = new Thickness(0, 0, 14, 0);
        AutomationProperties.SetLiveSetting(line, AutomationLiveSetting.Polite);
        return line;
    }
    protected static void Tell(TextBlock line, string text)
    {
        line.Text = text;
        System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(line)?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
    }

    /// <summary>A numbered step, as the user reads down the page.</summary>
    protected void Step(int number, string title, string? note, UIElement content)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        var badge = new Border { Width = 27, Height = 27, BorderBrush = Brand.Gold, BorderThickness = new Thickness(1.3), CornerRadius = new CornerRadius(14), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 14, 0), Child = new TextBlock { Text = number.ToString(System.Globalization.CultureInfo.InvariantCulture), Foreground = Brand.GoldText, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        DockPanel.SetDock(badge, Dock.Left);
        var column = new StackPanel();
        column.Children.Add(Brand.Text(title, 16.5, Brand.Ink, true));
        if (note != null) column.Children.Add(Brand.Text(note, 12.5, Brand.Quiet));
        column.Children.Add(new Border { Margin = new Thickness(0, 9, 0, 0), Child = content });
        row.Children.Add(badge); row.Children.Add(column);
        Body.Children.Add(row);
    }

    /// <summary>Over the program that opened it.</summary>
    public void Present()
    {
        new WindowInteropHelper(this).Owner = Process.GetCurrentProcess().MainWindowHandle;
        ShowDialog();
    }
}

/// <summary>Rows to tick, with their count.</summary>
internal sealed class TickList : StackPanel
{
    private readonly List<(CheckBox Box, string Key)> _rows = [];
    public TickList(FrameworkElement owner, IEnumerable<(string Key, string Title, bool IsOn)> rows, double height)
    {
        var list = new StackPanel();
        foreach (var (key, title, isOn) in rows)
        {
            var box = new CheckBox { Content = new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis }, IsChecked = isOn, Style = (Style)owner.Resources["Tick"] };
            AutomationProperties.SetName(box, title);
            box.Checked += (_, _) => Changed?.Invoke(); box.Unchecked += (_, _) => Changed?.Invoke();
            _rows.Add((box, key));
            list.Children.Add(box);
        }
        var scroll = new ScrollViewer { MaxHeight = height, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list, Padding = new Thickness(8, 5, 8, 5), Focusable = false };
        // At its ends the list hands the wheel to the page.
        scroll.PreviewMouseWheel += (_, e) =>
        {
            if (e.Delta > 0 ? scroll.VerticalOffset > 0 : scroll.VerticalOffset < scroll.ScrollableHeight) return;
            e.Handled = true;
            RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = this });
        };
        Children.Add(new Border { BorderBrush = Brand.Rule, BorderThickness = new Thickness(1), Child = scroll });
    }
    public event Action? Changed;
    public IReadOnlyList<string> Chosen => _rows.Where(r => r.Box.IsChecked == true).Select(r => r.Key).ToList();
    public void Choose(ICollection<string> keys)
    {
        var changed = Changed;
        Changed = null;
        foreach (var (box, key) in _rows) box.IsChecked = keys.Contains(key);
        Changed = changed;
        Changed?.Invoke();
    }
}
