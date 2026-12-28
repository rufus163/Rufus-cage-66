// How the windows look: light or dark as Windows is, in the manner of Windows 11.
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

static class Look {
    static readonly string[] colours = { "Back #F3F3F3 #202020", "Page #F9F9F9 #272727", "Card #FFFFFF #2F2F2F", "Text #1B1B1B #FFFFFF", "Dim #5D5D5D #C0C0C0", "Line #E4E4E4 #3D3D3D", "Over #0B000000 #14FFFFFF", "Soft #F4F4F4 #383838",
        "Real #C42B1C #FF8076", "RealBack #FDE7E9 #4A2626", "Hint #A35200 #F5B25C", "HintBack #FFF1DC #453620", "Fine #0F7B3F #5CCB80", "FineBack #E3F5E9 #21402C", "Grey #737373 #A0A0A0", "GreyBack #EBEBEB #3A3A3A", "Blue #005FB8 #60CDFF", "OnBlue #FFFFFF #003E5C" };
    static bool dark;
    public static void Colours() {
        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) dark = k != null && Equals(k.GetValue("AppsUseLightTheme"), 0); if (Program.Option("--dark") != null) dark = true;
        var r = Application.Current.Resources; foreach (string c in colours) { var w = c.Split(' '); var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(w[dark ? 2 : 1])); b.Freeze(); r[w[0]] = b; }
        if (!SystemParameters.HighContrast) return;
        foreach (string n in new[] { "Back", "Page", "Card", "Soft", "RealBack", "HintBack", "FineBack", "GreyBack", "OnBlue" }) r[n] = SystemColors.WindowBrush; foreach (string n in new[] { "Text", "Dim", "Line", "Real", "Hint", "Fine", "Grey" }) r[n] = SystemColors.WindowTextBrush; r["Blue"] = SystemColors.HotTrackBrush;
    }
    public static void Load() {
        Colours(); Application.Current.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Styles));
        SystemEvents.UserPreferenceChanged += (s, e) => Application.Current.Dispatcher.BeginInvoke((Action)(() => { Colours(); foreach (Window w in Application.Current.Windows) Title(w); }));
    }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int what, ref int value, int size);
    /// The title bar in the colour of the rest
    public static void Title(Window w) {
        IntPtr h = new WindowInteropHelper(w).Handle; int on = dark ? 1 : 0; DwmSetWindowAttribute(h, 20, ref on, 4);
        var b = (SolidColorBrush)Application.Current.Resources["Back"]; int c = SystemParameters.HighContrast ? -1 : b.Color.R | b.Color.G << 8 | b.Color.B << 16; DwmSetWindowAttribute(h, 35, ref c, 4);
    }
    public static Style Style(string name) { return (Style)Application.Current.FindResource(name); }
    public static T Paint<T>(T e, DependencyProperty p, string colour) where T : FrameworkElement { e.SetResourceReference(p, colour); return e; }
    public static TextBlock Text(string s, double size = 14, string colour = "Text", bool bold = false) {
        return Paint(new TextBlock { Text = s, FontSize = size, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal }, TextBlock.ForegroundProperty, colour);
    }
    public static TextBlock Icon(string glyph, double size, string colour) {
        return Paint(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, TextBlock.ForegroundProperty, colour);
    }
    public static Border Tile(string glyph, string colour, double size = 34) {
        var b = Paint(new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 4.5), Child = Icon(glyph, size * 0.48, colour), VerticalAlignment = VerticalAlignment.Center }, Border.BackgroundProperty, colour + "Back"); return b;
    }
    public static string Glyph(Level l) { return l == Level.Real ? "\uEB90" : l == Level.Hint ? "\uE7B3" : "\uEC61"; }
    public static Border Panel(UIElement inside) { return Paint(Paint(new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(16, 14, 16, 14), Margin = new Thickness(0, 0, 0, 8), Child = inside }, Border.BackgroundProperty, "Card"), Border.BorderBrushProperty, "Line"); }
    public static Button Button(string text, string glyph, Action press, string style = "Plain") {
        var row = new StackPanel { Orientation = Orientation.Horizontal }; var b = new Button { Style = Style(style), Content = row };
        if (glyph != null) { var i = Icon(glyph, 14, "Text"); i.ClearValue(TextBlock.ForegroundProperty); i.Margin = new Thickness(0, 1, 8, 0); row.Children.Add(i); }
        row.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }); AutomationProperties.SetName(b, text); b.Click += (s, e) => press(); return b;
    }
    const string Styles = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<Style x:Key='Focus'><Setter Property='Control.Template'><Setter.Value><ControlTemplate><Rectangle Margin='-3' RadiusX='7' RadiusY='7' StrokeThickness='2' Stroke='{DynamicResource Text}'/></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Plain' TargetType='Button'>
 <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Background' Value='{DynamicResource Card}'/><Setter Property='BorderBrush' Value='{DynamicResource Line}'/><Setter Property='Padding' Value='12,6'/><Setter Property='FontSize' Value='14'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
 <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
  <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='4'><Border x:Name='o' CornerRadius='3' Padding='{TemplateBinding Padding}' Background='Transparent'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></Border>
  <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='o' Property='Background' Value='{DynamicResource Over}'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter Property='Opacity' Value='0.75'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger></ControlTemplate.Triggers>
 </ControlTemplate></Setter.Value></Setter>
</Style>
<Style x:Key='Strong' TargetType='Button' BasedOn='{StaticResource Plain}'><Setter Property='Background' Value='{DynamicResource Blue}'/><Setter Property='BorderBrush' Value='{DynamicResource Blue}'/><Setter Property='Foreground' Value='{DynamicResource OnBlue}'/></Style>
<Style x:Key='Link' TargetType='Button'><Setter Property='Foreground' Value='{DynamicResource Blue}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border Background='Transparent' Padding='6,3'><ContentPresenter/></Border></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Row' TargetType='Button'>
 <Setter Property='HorizontalContentAlignment' Value='Stretch'/><Setter Property='Margin' Value='0,0,0,8'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
 <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
  <Border Background='{DynamicResource Card}' BorderBrush='{DynamicResource Line}' BorderThickness='1' CornerRadius='8'><Border x:Name='o' CornerRadius='7' Padding='14,12' Background='Transparent'><ContentPresenter/></Border></Border>
  <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='o' Property='Background' Value='{DynamicResource Over}'/></Trigger></ControlTemplate.Triggers>
 </ControlTemplate></Setter.Value></Setter>
</Style>
<Style TargetType='ListBox'><Setter Property='Background' Value='Transparent'/><Setter Property='BorderThickness' Value='0'/><Setter Property='ScrollViewer.HorizontalScrollBarVisibility' Value='Disabled'/><Setter Property='ScrollViewer.CanContentScroll' Value='False'/></Style>
<Style TargetType='ListBoxItem'>
 <Setter Property='Margin' Value='0,1'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
 <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'>
  <Grid><Border x:Name='o' CornerRadius='5' Background='Transparent' Padding='11,7,8,7'><ContentPresenter/></Border><Border x:Name='m' Width='3' Height='18' CornerRadius='1.5' HorizontalAlignment='Left' Background='{DynamicResource Blue}' Visibility='Hidden'/></Grid>
  <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='o' Property='Background' Value='{DynamicResource Over}'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='o' Property='Background' Value='{DynamicResource Over}'/><Setter TargetName='m' Property='Visibility' Value='Visible'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='o' Property='Padding' Value='11,14,8,4'/></Trigger></ControlTemplate.Triggers>
 </ControlTemplate></Setter.Value></Setter>
</Style>
<Style TargetType='ScrollBar'><Setter Property='Width' Value='12'/><Setter Property='MinWidth' Value='12'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
 <Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='Transparent'><Border x:Name='t' Width='4' CornerRadius='2' Background='{DynamicResource Grey}' Opacity='0.6'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='t' Property='Width' Value='8'/><Setter TargetName='t' Property='CornerRadius' Value='4'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track>
</ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>";
}
