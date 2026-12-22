using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TrayVitals
{
    internal static class Appearance
    {
        internal static readonly Brush Surface = Brush(39, 39, 39);
        internal static readonly Brush Outline = Brush(65, 65, 65);
        internal static readonly Brush Text = Brush(231, 231, 231);
        internal static readonly Brush Muted = Brush(178, 178, 178);

        internal static readonly string[] Labels = { "CPU", "GPU", "Disk", "Memory" };
        private static readonly string[] Metrics = {
            "M5,5 H15 V15 H5 Z M8,8 H12 V12 H8 Z M7,2 V5 M13,2 V5 M7,15 V18 M13,15 V18 M2,7 H5 M2,13 H5 M15,7 H18 M15,13 H18",
            "M3,5 H17 V15 H3 Z M1,3 V17 M17,9 H19 M17,12 H19 M13,15 V17 H7 V15 M13,10 A3,3 0 1 1 7,10 A3,3 0 1 1 13,10",
            "M3,4 H17 V16 H3 Z M3,11 H17 M6,13.5 H6.4 M9.5,13.5 H9.9",
            "M2,6 H18 V14 H2 Z M4,14 V16 M8,14 V16 M12,14 V16 M16,14 V16 M6,9 V11 M10,9 V11 M14,9 V11"
        };
        private const string Gear =
            "M8,2 H12 L12.5,4.4 14,5.3 16.4,4.6 18.4,8 16.6,9.7 V10.3 L18.4,12 16.4,15.4 14,14.7 12.5,15.6 12,18 H8 L7.5,15.6 6,14.7 3.6,15.4 1.6,12 3.4,10.3 V9.7 L1.6,8 3.6,4.6 6,5.3 7.5,4.4 Z M12.5,10 A2.5,2.5 0 1 1 7.5,10 A2.5,2.5 0 1 1 12.5,10";

        internal static SolidColorBrush Brush(byte r, byte g, byte b, byte opacity = 255)
        {
            var brush = new SolidColorBrush(Color.FromArgb(opacity, r, g, b));
            brush.Freeze();
            return brush;
        }

        internal static TextBlock Label(string text, double size, Brush color)
        {
            return new TextBlock {
                Text = text, FontSize = size, Foreground = color,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private static Path Glyph(string data, Brush color, int size)
        {
            return new Path {
                Data = Geometry.Parse(data), Stroke = color, StrokeThickness = 1.45,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round, Stretch = Stretch.Uniform,
                Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center
            };
        }

        internal static Path Icon(int metric, int size, Brush color)
        {
            return Glyph(Metrics[metric], color, size);
        }

        internal static Brush Hue(int hue)
        {
            double sector = hue / 60d;
            byte low = 92, high = 246;
            byte x = (byte)(low + (high - low) * (1 - System.Math.Abs(sector % 2 - 1)));
            if (sector < 1) return Brush(high, x, low);
            if (sector < 2) return Brush(x, high, low);
            if (sector < 3) return Brush(low, high, x);
            if (sector < 4) return Brush(low, x, high);
            if (sector < 5) return Brush(x, low, high);
            return Brush(high, low, x);
        }

        internal static Button SettingsButton()
        {
            var button = LinkButton(Glyph(Gear, Muted, 9), "Settings");
            button.Width = 16;
            button.Height = 15;
            return button;
        }

        internal static Button LinkButton(object content, string label)
        {
            var button = new Button { Content = content, FontSize = 11, Foreground = Muted,
                ToolTip = label, Cursor = System.Windows.Input.Cursors.Hand };
            button.Template = (ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
                    <Border Name='hover' Background='Transparent' CornerRadius='4' BorderThickness='1' BorderBrush='Transparent' Padding='3,1'>
                        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='hover' Property='Background' Value='#373737'/></Trigger>
                        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='hover' Property='BorderBrush' Value='#858585'/></Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>");
            AutomationProperties.SetName(button, label);
            return button;
        }

        internal static ToggleButton OverlaySwitch()
        {
            var button = new ToggleButton {
                Content = "On screen", Height = 17, Cursor = System.Windows.Input.Cursors.Hand,
                Foreground = Muted, FontSize = 10
            };
            AutomationProperties.SetName(button, "Show widget on screen");
            button.Template = (ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ToggleButton'>
                    <Border Name='hover' CornerRadius='4' Background='Transparent' Padding='2,0'
                            BorderThickness='1' BorderBrush='Transparent'>
                        <DockPanel>
                            <Border DockPanel.Dock='Right' Name='track' Width='17' Height='9'
                                    VerticalAlignment='Center' CornerRadius='6' Background='#555555'>
                                <Ellipse Name='thumb' Fill='#BDBDBD' Width='5' Height='5' Margin='2,0'
                                         HorizontalAlignment='Left' VerticalAlignment='Center'/>
                            </Border>
                            <ContentPresenter VerticalAlignment='Center'/>
                        </DockPanel>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='hover' Property='Background' Value='#343434'/></Trigger>
                        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='hover' Property='BorderBrush' Value='#858585'/></Trigger>
                        <Trigger Property='IsChecked' Value='True'>
                            <Setter TargetName='track' Property='Background' Value='#A0A0A0'/>
                            <Setter TargetName='thumb' Property='HorizontalAlignment' Value='Right'/>
                            <Setter TargetName='thumb' Property='Fill' Value='#282828'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>");
            return button;
        }

        internal static Slider TransparencySlider()
        {
            var slider = new Slider {
                Minimum = 0, Maximum = 100, SmallChange = 1, LargeChange = 10,
                Height = 16, IsMoveToPointEnabled = true, Cursor = System.Windows.Input.Cursors.Hand,
                Foreground = Muted, Background = Brush(83, 83, 83)
            };
            AutomationProperties.SetName(slider, "Widget background transparency");
            slider.Style = (Style)XamlReader.Parse(
                @"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>
                    <Setter Property='Template'>
                        <Setter.Value>
                            <ControlTemplate TargetType='Slider'>
                                <Border Background='Transparent' BorderThickness='1' Name='focus'
                                        BorderBrush='Transparent' CornerRadius='5'>
                                    <Grid>
                                        <Border Height='2' Margin='4,0' Background='{TemplateBinding Background}' CornerRadius='1'/>
                                        <Track Name='PART_Track' VerticalAlignment='Center'>
                                            <Track.Thumb>
                                                <Thumb Width='8' Height='8' Background='{TemplateBinding Foreground}'>
                                                    <Thumb.Template>
                                                        <ControlTemplate TargetType='Thumb'>
                                                            <Ellipse Fill='{TemplateBinding Background}'/>
                                                        </ControlTemplate>
                                                    </Thumb.Template>
                                                </Thumb>
                                            </Track.Thumb>
                                        </Track>
                                    </Grid>
                                </Border>
                                <ControlTemplate.Triggers>
                                    <Trigger Property='IsKeyboardFocused' Value='True'>
                                        <Setter TargetName='focus' Property='BorderBrush' Value='#858585'/>
                                    </Trigger>
                                </ControlTemplate.Triggers>
                            </ControlTemplate>
                        </Setter.Value>
                    </Setter>
                </Style>");
            return slider;
        }

    }
}
