// Colours, shapes and small things both windows are made of. Light or dark as Windows is, and it changes along.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Microsoft.Win32;

static class Look {
    public static bool Dark;
    static readonly string[] colours = {
        "Back #F3F3F3 #202020", "Page #FBFBFB #272727", "Card #FFFFFF #323232", "Text #1B1B1B #FFFFFF", "Dim #5C5C5C #B8B8B8", "Faint #8A8A8A #7E7E7E", "Line #E2E2E2 #3D3D3D", "Over #0F000000 #12FFFFFF",
        "Green #0E8A45 #45C26B", "Orange #C76A00 #F2A33A", "Red #C42B1C #FF7468", "Blue #0067C0 #60B4F5", "Grey #9A9A9A #8A8A8A" };
    public static void Colours() {
        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) { object v = k == null ? null : k.GetValue("AppsUseLightTheme"); Dark = v is int && (int)v == 0; }
        var r = Application.Current.Resources;
        foreach (string c in colours) { var w = c.Split(' '); r[w[0]] = Solid((Color)ColorConverter.ConvertFromString(w[Dark ? 2 : 1])); }
        Color a = SystemParameters.WindowGlassColor; a.A = 255; if (SystemParameters.HighContrast) { a = SystemColors.HighlightColor; r["Back"] = r["Page"] = r["Card"] = SystemColors.WindowBrush; r["Text"] = r["Dim"] = r["Faint"] = r["Line"] = SystemColors.WindowTextBrush; }
        r["Accent"] = Solid(a); r["OnAccent"] = Solid((a.R * 0.3 + a.G * 0.59 + a.B * 0.11) > 165 ? Colors.Black : Colors.White);
    }
    static Brush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    public static void Load() {
        Colours(); Application.Current.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Styles));
        SystemEvents.UserPreferenceChanged += (s, e) => Application.Current.Dispatcher.BeginInvoke((Action)(() => { Colours(); foreach (Window w in Application.Current.Windows) Title(w); }));
    }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int what, ref int value, int size);
    /// The title bar in the same colour as the rest.
    public static void Title(Window w) {
        IntPtr h = new WindowInteropHelper(w).Handle; if (h == IntPtr.Zero) return;
        int dark = Dark ? 1 : 0; DwmSetWindowAttribute(h, 20, ref dark, 4); var b = Application.Current.Resources["Back"] as SolidColorBrush; if (b == null) return; int c = b.Color.R | b.Color.G << 8 | b.Color.B << 16; DwmSetWindowAttribute(h, 35, ref c, 4);
    }
    public static Style Style(string name) { return (Style)Application.Current.FindResource(name); }
    public static T Paint<T>(T e, DependencyProperty p, string colour) where T : FrameworkElement { e.SetResourceReference(p, colour); return e; }

    // ---------- pieces ----------
    public static TextBlock Text(string s, double size = 13, string colour = "Text", bool bold = false) {
        return Paint(new TextBlock { Text = s, FontSize = size, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal }, TextBlock.ForegroundProperty, colour);
    }
    static readonly FontFamily icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
    static readonly Dictionary<string, string> glyphs = new Dictionary<string, string> {
        { "home", "\uE80F" }, { "terminal", "\uE756" }, { "globe", "\uE774" }, { "folder", "\uE8B7" }, { "add", "\uE710" }, { "newfolder", "\uE8F4" }, { "warning", "\uE7BA" }, { "close", "\uE8BB" }, { "window", "\uE737" }, { "desktop", "\uE7F4" },
        { "down", "\uE70D" }, { "up", "\uE70E" }, { "ok", "\uE73E" }, { "bad", "\uE711" }, { "info", "\uE946" }, { "lock", "\uE72E" }, { "unlock", "\uE785" }, { "question", "\uE9CE" }, { "edit", "\uE70F" }, { "delete", "\uE74D" }, { "pc", "\uE977" }, { "none", "" } };
    /// A small picture, in the colour of the words next to it unless another one is given.
    public static FrameworkElement Icon(string name, double size, string colour = null) {
        if (name == "sparkle") {
            var p = new Path { Data = Geometry.Parse("M12,1 C12.9,7.6 16.4,11.1 23,12 C16.4,12.9 12.9,16.4 12,23 C11.1,16.4 7.6,12.9 1,12 C7.6,11.1 11.1,7.6 12,1 Z"), Stretch = Stretch.Uniform, Width = size, Height = size };
            if (colour != null) p.SetResourceReference(Shape.FillProperty, colour); else p.SetBinding(Shape.FillProperty, new Binding { Path = new PropertyPath(TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self }); return p;
        }
        var t = new TextBlock { Text = glyphs[name], FontFamily = icons, FontSize = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }; return colour == null ? t : Paint(t, TextBlock.ForegroundProperty, colour);
    }
    /// The shield, with something on it.
    public static FrameworkElement Shield(string on, string colour, double size) {
        var g = new Grid { Width = 24, Height = 24 }; g.Children.Add(Paint(new Path { Data = Geometry.Parse("M12,1 C14.6,3.1 17.6,4.1 21,4.3 L21,11 C21,16.7 17.5,20.8 12,23 C6.5,20.8 3,16.7 3,11 L3,4.3 C6.4,4.1 9.4,3.1 12,1 Z") }, Shape.FillProperty, colour));
        if (on != "none") { var i = (TextBlock)Icon(on, 9.5); i.Foreground = Brushes.White; i.FontWeight = FontWeights.Bold; i.Margin = new Thickness(0, 0, 0, 1); g.Children.Add(i); } return new Viewbox { Width = size, Height = size, Child = g };
    }
    public static Button Press(object content, Action act, string style = null, string name = null) {
        var b = new Button { Content = content }; if (style != null) b.Style = Style(style); b.Click += (s, e) => act(); if (name != null) AutomationProperties.SetName(b, name); return b;
    }
    public static StackPanel Stack(bool across, double gap, params UIElement[] parts) {
        var s = new StackPanel { Orientation = across ? Orientation.Horizontal : Orientation.Vertical }; foreach (FrameworkElement e in parts.Where(x => x != null)) { if (s.Children.Count > 0) e.Margin = across ? new Thickness(gap, 0, 0, 0) : new Thickness(0, gap, 0, 0); s.Children.Add(e); } return s;
    }
    /// Turns for as long as it can be seen.
    public static FrameworkElement Spinner(double size) {
        var p = Paint(new Path { Data = Geometry.Parse("M12,2 A10,10 0 0 1 22,12"), StrokeThickness = 2.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransform = new RotateTransform(0, 12, 12) }, Shape.StrokeProperty, "Accent");
        p.IsVisibleChanged += (s, e) => ((RotateTransform)p.RenderTransform).BeginAnimation(RotateTransform.AngleProperty, p.IsVisible ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever } : null);
        return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 24, Height = 24, Children = { p } } };
    }

    /// A question or a message in front of the window. Gives the number of the button, or -1 for closing it.
    public static int Ask(Window over, string title, string info, params string[] buttons) {
        int answer = -1; var w = new Window { Title = "Claude Cage", SizeToContent = SizeToContent.Height, Width = 460, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, UseLayoutRounding = true }; Paint(w, Control.BackgroundProperty, "Page"); Paint(w, Control.ForegroundProperty, "Text"); w.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        if (over != null && over.IsVisible) { w.Owner = over; w.WindowStartupLocation = WindowStartupLocation.CenterOwner; } else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) }; if (buttons.Length == 0) buttons = new[] { "OK" };
        for (int i = 0; i < buttons.Length; i++) { int n = i; var b = Press(buttons[i], () => { answer = n; w.Close(); }, i == 0 ? "Main" : null); b.MinWidth = 88; b.Margin = new Thickness(8, 0, 0, 0); b.IsDefault = i == 0; b.IsCancel = i == buttons.Length - 1; row.Children.Add(b); }
        var all = Stack(false, 8, Text(title, 17, "Text", true), string.IsNullOrEmpty(info) ? null : Text(info, 13, "Dim"), row); all.Margin = new Thickness(24, 18, 24, 20); row.Margin = new Thickness(0, 20, 0, 0); w.Content = new ScrollViewer { Content = all, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 620 };
        w.SourceInitialized += (s, e) => Title(w); w.ShowDialog(); return answer;
    }

    const string Styles = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<Style x:Key='Focus'><Setter Property='Control.Template'><Setter.Value><ControlTemplate><Rectangle RadiusX='6' RadiusY='6' StrokeThickness='2' Stroke='{DynamicResource Text}' Margin='-2'/></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='Button'>
  <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Background' Value='{DynamicResource Card}'/><Setter Property='BorderBrush' Value='{DynamicResource Line}'/><Setter Property='BorderThickness' Value='1'/>
  <Setter Property='Padding' Value='14,6,14,7'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/><Setter Property='HorizontalContentAlignment' Value='Center'/><Setter Property='SnapsToDevicePixels' Value='True'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
    <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='6'><Grid>
      <Border x:Name='o' CornerRadius='5' Background='{DynamicResource Over}' Visibility='Hidden'/>
      <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/></Grid></Border>
    <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='o' Property='Visibility' Value='Visible'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.75'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='0.4'/></Trigger></ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
</Style>
<Style x:Key='Main' TargetType='Button' BasedOn='{StaticResource {x:Type Button}}'><Setter Property='Background' Value='{DynamicResource Accent}'/><Setter Property='Foreground' Value='{DynamicResource OnAccent}'/><Setter Property='BorderBrush' Value='{DynamicResource Accent}'/></Style>
<Style x:Key='Flat' TargetType='Button' BasedOn='{StaticResource {x:Type Button}}'><Setter Property='Background' Value='Transparent'/><Setter Property='BorderThickness' Value='0'/><Setter Property='Padding' Value='10,5'/></Style>
<Style x:Key='Small' TargetType='Button' BasedOn='{StaticResource {x:Type Button}}'><Setter Property='Padding' Value='10,3,10,4'/><Setter Property='FontSize' Value='12'/><Setter Property='Margin' Value='6,0,0,0'/></Style>
<Style x:Key='Row' TargetType='Button' BasedOn='{StaticResource Flat}'><Setter Property='HorizontalContentAlignment' Value='Stretch'/><Setter Property='Padding' Value='0'/><Setter Property='Height' Value='34'/><Setter Property='Margin' Value='6,1,6,1'/>
  <Style.Triggers><Trigger Property='Tag' Value='on'><Setter Property='Background' Value='{DynamicResource Over}'/></Trigger></Style.Triggers></Style>
<Style x:Key='Half' TargetType='RadioButton'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
    <Border x:Name='b' CornerRadius='5' Padding='12,5,12,6' Background='Transparent' BorderThickness='1' BorderBrush='Transparent'><ContentPresenter/></Border>
    <ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Card}'/><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Line}'/></Trigger></ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ScrollBar'><Setter Property='Width' Value='12'/><Setter Property='Background' Value='Transparent'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
    <Grid Background='Transparent'><Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb MinHeight='28'><Thumb.Template><ControlTemplate TargetType='Thumb'><Border CornerRadius='3' Margin='3,2' Background='{DynamicResource Faint}' Opacity='0.55'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Grid>
  </ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ToolTip'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Background' Value='{DynamicResource Card}'/><Setter Property='BorderBrush' Value='{DynamicResource Line}'/></Style>
<Style TargetType='Menu'><Setter Property='Background' Value='Transparent'/><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Menu'><StackPanel Orientation='Horizontal' IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/></ControlTemplate></Setter.Value></Setter></Style>
<ControlTemplate x:Key='Sheet' TargetType='ContextMenu'><Border Background='{DynamicResource Card}' BorderBrush='{DynamicResource Line}' BorderThickness='1' CornerRadius='8' Padding='4' Margin='0,0,14,14'><Border.Effect><DropShadowEffect BlurRadius='14' ShadowDepth='3' Direction='270' Opacity='0.22'/></Border.Effect><StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/></Border></ControlTemplate>
<Style TargetType='ContextMenu'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='HasDropShadow' Value='False'/><Setter Property='Template' Value='{StaticResource Sheet}'/></Style>
<Style TargetType='MenuItem'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'>
    <Border x:Name='b' CornerRadius='5' Padding='4,6,10,7' Background='Transparent'><Grid><Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
      <Border x:Name='t' Width='26'><TextBlock x:Name='tick' Text='&#xE73E;' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' FontSize='11' HorizontalAlignment='Center' VerticalAlignment='Center' Visibility='Hidden'/></Border>
      <ContentPresenter Grid.Column='1' ContentSource='Header' VerticalAlignment='Center'/>
      <TextBlock x:Name='g' Grid.Column='2' Text='{TemplateBinding InputGestureText}' Foreground='{DynamicResource Faint}' Margin='32,0,0,0' VerticalAlignment='Center'/>
      <Popup x:Name='PART_Popup' IsOpen='{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}' Placement='Bottom' VerticalOffset='6' HorizontalOffset='-4' AllowsTransparency='True' Focusable='False' PopupAnimation='Fade'>
        <Border Background='{DynamicResource Card}' BorderBrush='{DynamicResource Line}' BorderThickness='1' CornerRadius='8' Padding='4' Margin='0,0,14,14'><Border.Effect><DropShadowEffect BlurRadius='14' ShadowDepth='3' Direction='270' Opacity='0.22'/></Border.Effect><StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/></Border></Popup>
    </Grid></Border>
    <ControlTemplate.Triggers>
      <Trigger Property='Role' Value='TopLevelHeader'><Setter TargetName='t' Property='Visibility' Value='Collapsed'/><Setter TargetName='g' Property='Visibility' Value='Collapsed'/><Setter TargetName='b' Property='Padding' Value='10,5,10,6'/></Trigger>
      <Trigger Property='IsChecked' Value='True'><Setter TargetName='tick' Property='Visibility' Value='Visible'/></Trigger><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Over}'/></Trigger>
      <Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='0.4'/></Trigger></ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='{x:Static MenuItem.SeparatorStyleKey}' TargetType='Separator'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Separator'><Rectangle Height='1' Margin='8,4' Fill='{DynamicResource Line}'/></ControlTemplate></Setter.Value></Setter></Style>
<DataTemplate x:Key='Entry'><Grid Margin='14,7,12,7'><Grid.ColumnDefinitions><ColumnDefinition Width='34'/><ColumnDefinition/><ColumnDefinition Width='Auto'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
    <TextBlock Text='{Binding Icon}' Foreground='{Binding Tint}' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' FontSize='15' VerticalAlignment='Center'/>
    <StackPanel Grid.Column='1'><TextBlock Text='{Binding File}' ToolTip='{Binding File}' TextTrimming='CharacterEllipsis' Foreground='{DynamicResource Text}'/><TextBlock Text='{Binding Sub}' FontSize='11.5' TextTrimming='CharacterEllipsis' Foreground='{DynamicResource Dim}' Margin='0,1,0,0'/></StackPanel>
    <Button Grid.Column='2' Style='{StaticResource Small}' Content='{Binding One}' Tag='{Binding OneDoes}' Visibility='{Binding OneShows}'/><Button Grid.Column='3' Style='{StaticResource Small}' Content='{Binding Two}' Tag='{Binding TwoDoes}' Visibility='{Binding TwoShows}'/>
  </Grid></DataTemplate>
<Style x:Key='Entries' TargetType='ListBox'><Setter Property='Background' Value='{DynamicResource Card}'/><Setter Property='BorderBrush' Value='{DynamicResource Line}'/><Setter Property='BorderThickness' Value='1'/><Setter Property='ItemTemplate' Value='{StaticResource Entry}'/><Setter Property='ScrollViewer.HorizontalScrollBarVisibility' Value='Disabled'/><Setter Property='VirtualizingPanel.ScrollUnit' Value='Pixel'/><Setter Property='VirtualizingPanel.VirtualizationMode' Value='Recycling'/>
  <Setter Property='ItemContainerStyle'><Setter.Value><Style TargetType='ListBoxItem'><Setter Property='Focusable' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'><Border BorderBrush='{DynamicResource Line}' BorderThickness='0,0,0,1'><ContentPresenter/></Border></ControlTemplate></Setter.Value></Setter></Style></Setter.Value></Setter>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBox'><Border CornerRadius='8' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' Padding='0,1'><ScrollViewer Focusable='False' CanContentScroll='True'><ItemsPresenter/></ScrollViewer></Border></ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>";
}
