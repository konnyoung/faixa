using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;

namespace Faixa;

/// <summary>Aparência comum: botões planos, abas sublinhadas e ícones próprios em grade de 20 x 20.</summary>
public static class Theme
{
    public const string UndoI = "M8,4 V1 L2,6 L8,11 V8 C13,8 15,10 16,15 C18,8 14,4 8,4 Z", RedoI = "M12,4 V1 L18,6 L12,11 V8 C7,8 5,10 4,15 C2,8 6,4 12,4 Z";
    public const string EyeI = "F0 M10,4 C5,4 2,8 1,10 C2,12 5,16 10,16 C15,16 18,12 19,10 C18,8 15,4 10,4 Z M10,6.5 A3.5,3.5 0 1 1 9.99,6.5 Z M10,8.5 A1.5,1.5 0 1 0 10.01,8.5 Z", EyeOffI = "M2,9 H18 V11 H2 Z";
    public const string LockI = "F0 M5,9 V6 A5,5 0 0 1 15,6 V9 H17 V18 H3 V9 Z M7,9 H13 V6 A3,3 0 0 0 7,6 Z", UnlockI = "F0 M5,9 V5 A4,4 0 0 1 13,5 H11 A2,2 0 0 0 7,5 V9 H17 V18 H3 V9 Z M5,11 V16 H15 V11 Z";
    public const string UpI = "M10,3 L17,11 H12 V17 H8 V11 H3 Z", DownI = "M10,17 L3,9 H8 V3 H12 V9 H17 Z", CopyI = "F0 M2,2 H13 V6 H18 V18 H7 V13 H2 Z M4,4 V11 H7 V6 H11 V4 Z M9,8 V16 H16 V8 Z", BinI = "F0 M7,2 H13 V4 H18 V6 H16.5 L15.5,18 H4.5 L3.5,6 H2 V4 H7 Z M5.6,6 L6.4,16 H13.6 L14.4,6 Z";
    public const string LeftI = "M2,3 H18 V5 H2 Z M2,7 H12 V9 H2 Z M2,11 H18 V13 H2 Z M2,15 H12 V17 H2 Z", CenterI = "M2,3 H18 V5 H2 Z M5,7 H15 V9 H5 Z M2,11 H18 V13 H2 Z M5,15 H15 V17 H5 Z", RightI = "M2,3 H18 V5 H2 Z M8,7 H18 V9 H8 Z M2,11 H18 V13 H2 Z M8,15 H18 V17 H8 Z", JustI = "M2,3 H18 V5 H2 Z M2,7 H18 V9 H2 Z M2,11 H18 V13 H2 Z M2,15 H18 V17 H2 Z";
    public const string TopI = "M2,2 H18 V4 H2 Z M6,6 H14 V12 H6 Z", MidI = "M2,9 H5 V11 H2 Z M15,9 H18 V11 H15 Z M6,6 H14 V14 H6 Z", BotI = "M2,16 H18 V18 H2 Z M6,8 H14 V14 H6 Z";

    public static FrameworkElement Icon(string data, Brush fill, double size = 16) =>
        new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 20, Height = 20, Children = { new System.Windows.Shapes.Path { Data = Geometry.Parse(data), Fill = fill } } } };

    public static Button IconButton(string data, string tip, Brush fill, Action act, double size = 16)
    {
        var b = new Button { Content = Icon(data, fill, size), ToolTip = tip, Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, Padding = new(5), Focusable = false };
        b.Click += (_, _) => act(); return b;
    }

    /// <summary>Tira os cantos arredondados: para o botão que encosta na borda da janela.</summary>
    public static void Square(Button b) => b.Template = (ControlTemplate)XamlReader.Parse("""
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
  <Grid Background='{TemplateBinding Background}'><Border x:Name='h' Background='White' Opacity='0'/><ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid>
  <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='h' Property='Opacity' Value='0.14'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='h' Property='Opacity' Value='0.26'/></Trigger></ControlTemplate.Triggers>
</ControlTemplate>
""");

    /// <summary>Botão que abre um menu. Os itens são montados na hora; um traço vira separador.</summary>
    public static Button MenuButton(string text, Func<IEnumerable<(string Label, string Key, Action Act)>> items)
    {
        var b = new Button { Content = text + "  ▾", Padding = new(10, 5, 10, 5), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent };
        b.Click += (_, _) =>
        {
            var m = new ContextMenu { PlacementTarget = b, Placement = PlacementMode.Bottom };
            foreach (var (l, k, a) in items())
                if (l == "-") m.Items.Add(new Separator()); else { var i = new MenuItem { Header = l, InputGestureText = k ?? "" }; i.Click += (_, _) => a(); m.Items.Add(i); }
            m.IsOpen = true;
        };
        return b;
    }

    /// <summary>Os mesmos botões e campos em duas versões: clara para o editor, escura para o ao vivo.</summary>
    public static ResourceDictionary Styles(bool dark = false) => (ResourceDictionary)XamlReader.Parse((dark ? Xaml.Replace("</ResourceDictionary>", Night + "</ResourceDictionary>") : Xaml)
        .Replace("@surface", dark ? "#3A4149" : "White").Replace("@field", dark ? "#1B1F23" : "White").Replace("@line", dark ? "#4A525B" : "#CDD2D8").Replace("@over", dark ? "#FFFFFF" : "#1F2A30").Replace("@hover", dark ? "#454D56" : "#E3E8EE")
        .Replace("@pick", dark ? "#24507A" : "#CFE2F5").Replace("@main", dark ? "#5AA7E8" : "#1D6FB5").Replace("@ink", dark ? "#E8EBEE" : "#1F2A30").Replace("@soft", dark ? "#98A3AD" : "#66757B"));
    const string Xaml = """
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style x:Key='Thin' TargetType='ScrollBar'>
    <Setter Property='Height' Value='7'/><Setter Property='MinHeight' Value='7'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Border Background='#E3E8EE' CornerRadius='3'><Track x:Name='PART_Track' Orientation='Horizontal'>
      <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='#A9B2B3' CornerRadius='3'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Border></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='Button'>
    <Setter Property='Background' Value='@surface'/><Setter Property='BorderBrush' Value='@line'/><Setter Property='BorderThickness' Value='1'/><Setter Property='Foreground' Value='@ink'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='4'>
        <Grid><Border x:Name='h' Background='@over' Opacity='0' CornerRadius='3'/>
        <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/></Grid>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='h' Property='Opacity' Value='0.08'/></Trigger>
        <Trigger Property='IsPressed' Value='True'><Setter TargetName='h' Property='Opacity' Value='0.18'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='@main'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='ToggleButton'>
    <Setter Property='Background' Value='Transparent'/><Setter Property='BorderBrush' Value='Transparent'/><Setter Property='BorderThickness' Value='1'/><Setter Property='Foreground' Value='@ink'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToggleButton'>
      <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='4'>
        <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='@hover'/></Trigger>
        <Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='@pick'/><Setter TargetName='b' Property='BorderBrush' Value='@main'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='TabHead' TargetType='ToggleButton'>
    <Setter Property='Foreground' Value='@ink'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToggleButton'><Border x:Name='b' Background='Transparent' BorderBrush='Transparent' BorderThickness='0,0,0,3' Padding='13,3,13,0' Cursor='Hand'><ContentPresenter VerticalAlignment='Center'/></Border>
      <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='@hover'/></Trigger><Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='@main'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='Foreground' Value='@main'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='TabItem'>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TabItem'>
      <Border x:Name='b' Background='Transparent' BorderBrush='Transparent' BorderThickness='0,0,0,3' Padding='16,6,16,5' Cursor='Hand'><ContentPresenter ContentSource='Header'/></Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='@hover'/></Trigger>
        <Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='@main'/><Setter Property='FontWeight' Value='SemiBold'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='TextBox'>
    <Setter Property='BorderBrush' Value='@line'/><Setter Property='Background' Value='@field'/><Setter Property='Foreground' Value='@ink'/><Setter Property='CaretBrush' Value='@ink'/><Setter Property='BorderThickness' Value='1'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'>
      <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='3'><ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/></Border>
      <ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='@main'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='ComboBox'>
    <Setter Property='Height' Value='25'/><Setter Property='Foreground' Value='@ink'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'><Grid>
      <ToggleButton Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
        <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border Background='@field' BorderBrush='@line' BorderThickness='1' CornerRadius='3'><Path HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,7,0' Fill='@soft' Data='M0,0 L8,0 L4,5 Z'/></Border></ControlTemplate></ToggleButton.Template></ToggleButton>
      <ContentPresenter x:Name='c' IsHitTestVisible='False' Margin='6,0,20,0' VerticalAlignment='Center' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'/>
      <TextBox x:Name='PART_EditableTextBox' Visibility='Collapsed' Margin='1,1,20,1' BorderThickness='0' Padding='3,0' VerticalContentAlignment='Center' IsReadOnly='{TemplateBinding IsReadOnly}'/>
      <Popup x:Name='PART_Popup' Placement='Bottom' AllowsTransparency='True' Focusable='False' IsOpen='{TemplateBinding IsDropDownOpen}'><Border Background='@field' BorderBrush='@line' BorderThickness='1' MinWidth='{TemplateBinding ActualWidth}' MaxHeight='320'><ScrollViewer CanContentScroll='True'><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer></Border></Popup></Grid>
      <ControlTemplate.Triggers><Trigger Property='IsEditable' Value='True'><Setter TargetName='c' Property='Visibility' Value='Hidden'/><Setter TargetName='PART_EditableTextBox' Property='Visibility' Value='Visible'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
    <Setter Property='ItemsPanel'><Setter.Value><ItemsPanelTemplate><VirtualizingStackPanel/></ItemsPanelTemplate></Setter.Value></Setter>
  </Style>
</ResourceDictionary>
""";
    const string Night = """
  <Style TargetType='ListBox'><Setter Property='Background' Value='@field'/><Setter Property='Foreground' Value='@ink'/><Setter Property='BorderBrush' Value='@line'/><Setter Property='Padding' Value='0'/></Style>
  <Style TargetType='ListBoxItem'>
    <Setter Property='Foreground' Value='@ink'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'><Border x:Name='b' Background='Transparent' Padding='7,4'><ContentPresenter/></Border>
      <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#2A3036'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Background' Value='@pick'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='CheckBox'><Setter Property='Foreground' Value='@ink'/></Style>
  <Style TargetType='ScrollBar'>
    <Setter Property='Width' Value='10'/><Setter Property='MinWidth' Value='10'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Border Background='Transparent'><Track x:Name='PART_Track' IsDirectionReversed='True'>
      <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='#565F69' CornerRadius='4' Margin='2'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Border></ControlTemplate></Setter.Value></Setter>
    <Style.Triggers><Trigger Property='Orientation' Value='Horizontal'><Setter Property='Width' Value='Auto'/><Setter Property='Height' Value='10'/><Setter Property='MinHeight' Value='10'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Border Background='Transparent'><Track x:Name='PART_Track'>
        <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='#565F69' CornerRadius='4' Margin='2'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Border></ControlTemplate></Setter.Value></Setter></Trigger></Style.Triggers>
  </Style>
""";
}
