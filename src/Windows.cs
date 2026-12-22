using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace TrayVitals
{
    internal abstract class MonitorWindow : Window
    {
        protected readonly TextBlock[] Values = new TextBlock[4];
        protected readonly FrameworkElement[] Rows = new FrameworkElement[4];
        private readonly Path[] icons = new Path[4];

        protected MonitorWindow()
        {
            Title = "System Pulse";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            FontFamily = new FontFamily("Segoe UI");
            UseLayoutRounding = true;
        }

        protected StackPanel Metrics(bool shadow)
        {
            var list = new StackPanel();
            for (int i = 0; i < Values.Length; i++)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Height = 15,
                    Background = Brushes.Transparent };
                var icon = Appearance.Icon(i, 13, Appearance.Muted);
                icon.Margin = new Thickness(0, 0, 4, 0);
                var value = Appearance.Label("—", 12, Appearance.Text);
                value.FontWeight = FontWeights.Light;
                Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
                if (shadow)
                {
                    var effect = new DropShadowEffect { Color = Colors.Black, Opacity = 0.9, BlurRadius = 3, ShadowDepth = 0 };
                    effect.Freeze();
                    icon.Effect = effect;
                    value.Effect = effect;
                }
                icons[i] = icon;
                Values[i] = value;
                Rows[i] = row;
                row.Children.Add(icon);
                row.Children.Add(value);
                list.Children.Add(row);
            }
            return list;
        }

        internal void SetHue(int hue)
        {
            Brush brush = Appearance.Hue(hue);
            for (int i = 0; i < Values.Length; i++)
            {
                icons[i].Stroke = brush;
                Values[i].Foreground = brush;
            }
        }

        internal virtual void Update(Snapshot sample)
        {
            string[] values = sample.Values();
            for (int i = 0; i < Values.Length; i++)
                Values[i].Text = values[i];
        }
    }

    internal sealed class TrayPanel : MonitorWindow
    {
        private readonly ToggleButton overlay;
        private WindowsNative.Point anchor;

        internal TrayPanel(Settings settings, Action<bool> toggleWidget, Action<int> setOpacity,
            Action<int> setHue, Action moveWidget)
        {
            var body = new StackPanel { Width = 69 };
            var surface = new Border {
                HorizontalAlignment = HorizontalAlignment.Right, Width = 77,
                Background = Appearance.Surface, BorderBrush = Appearance.Outline,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
                Padding = new Thickness(3, 3, 3, 2), Child = body
            };
            Content = surface;
            var metrics = new Grid();
            metrics.Children.Add(Metrics(false));
            Button gear = Appearance.SettingsButton();
            gear.HorizontalAlignment = HorizontalAlignment.Right;
            gear.VerticalAlignment = VerticalAlignment.Top;
            metrics.Children.Add(gear);
            body.Children.Add(metrics);

            overlay = Appearance.OverlaySwitch();
            overlay.Width = 69;
            overlay.HorizontalAlignment = HorizontalAlignment.Left;
            overlay.IsChecked = settings.WidgetVisible;
            overlay.Click += delegate { toggleWidget(overlay.IsChecked == true); };
            body.Children.Add(overlay);

            var controls = new StackPanel { Margin = new Thickness(1, 4, 1, 1), Visibility = Visibility.Collapsed };
            var opacity = Appearance.TransparencySlider();
            var amount = Appearance.Label("", 10, Appearance.Muted);
            opacity.Value = 100 - settings.BackgroundOpacity;
            amount.Text = opacity.Value.ToString("0") + "%";
            opacity.ValueChanged += delegate
            {
                int transparency = (int)Math.Round(opacity.Value);
                amount.Text = transparency + "%";
                setOpacity(100 - transparency);
            };
            var opacityLabel = new DockPanel();
            DockPanel.SetDock(amount, Dock.Right);
            opacityLabel.Children.Add(amount);
            opacityLabel.Children.Add(Appearance.Label("Transparency", 10, Appearance.Muted));
            controls.Children.Add(opacityLabel);
            controls.Children.Add(opacity);

            var hue = Appearance.TransparencySlider();
            AutomationProperties.SetName(hue, "Hue");
            hue.Maximum = 359;
            hue.Value = settings.Hue;
            hue.Foreground = Appearance.Hue(settings.Hue);
            var spectrum = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            for (int i = 0; i <= 6; i++)
                spectrum.GradientStops.Add(new GradientStop(((SolidColorBrush)Appearance.Hue(Math.Min(359, i * 60))).Color, i / 6d));
            hue.Background = spectrum;
            hue.ValueChanged += delegate
            {
                int angle = (int)Math.Round(hue.Value);
                hue.Foreground = Appearance.Hue(angle);
                setHue(angle);
            };
            controls.Children.Add(Appearance.Label("Hue", 10, Appearance.Muted));
            controls.Children.Add(hue);

            var linkText = Appearance.Label("Move widget", 11, Appearance.Text);
            linkText.TextDecorations = TextDecorations.Underline;
            Button move = Appearance.LinkButton(linkText, "Move widget");
            move.HorizontalAlignment = HorizontalAlignment.Left;
            move.Click += delegate { Hide(); moveWidget(); };
            controls.Children.Add(move);
            body.Children.Add(controls);

            gear.Click += delegate
            {
                controls.Visibility = controls.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
                body.Width = controls.Visibility == Visibility.Visible ? 120 : 69;
                surface.Width = body.Width + 8;
                UpdateLayout();
                WindowsNative.PlacePopup(WindowsNative.Handle(this), anchor, surface.Width);
            };
            Deactivated += delegate { if (IsVisible) Hide(); };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { Hide(); e.Handled = true; }
            };
        }

        internal override void Update(Snapshot sample)
        {
            base.Update(sample);
            SetDetail(0, sample.CpuDetail ?? "Sensor unavailable");
            SetDetail(1, sample.GpuDetail ?? "Sensor unavailable");
            SetDetail(2, "Disk active time");
            SetDetail(3, sample.RamDetail ?? "Data unavailable");
        }

        private void SetDetail(int index, string detail)
        {
            string tooltip = Appearance.Labels[index] + " · " + detail;
            if (!Equals(Rows[index].ToolTip, tooltip))
                Rows[index].ToolTip = tooltip;
            AutomationProperties.SetName(Rows[index], Appearance.Labels[index] + " " + Values[index].Text);
        }

        internal void SyncWidget(bool isVisible) { overlay.IsChecked = isVisible; }

        internal void Open(WindowsNative.Point point)
        {
            anchor = point;
            if (!IsVisible)
            {
                WindowsNative.PositionBeforeShow(this, point);
                Show();
            }
            WindowsNative.PlacePopup(WindowsNative.Handle(this), point, ((Border)Content).Width);
            Activate();
        }
    }

    internal sealed class DesktopWidget : MonitorWindow
    {
        private readonly Border surface;
        private readonly StackPanel metrics;
        private readonly StackPanel toolbar;
        private readonly Action<bool, int, int> finishPosition;
        private WindowsNative.Point dragStart;
        private WindowsNative.Rect initialBounds;
        private bool moving;
        private int opacity;

        internal bool Editing { get { return toolbar.Visibility == Visibility.Visible; } }

        internal DesktopWidget(Action<bool, int, int> finishPosition)
        {
            this.finishPosition = finishPosition;
            Title = "System Pulse · Widget";
            ShowActivated = false;
            Focusable = false;
            metrics = Metrics(true);
            var body = new StackPanel { Width = 48 };
            body.Children.Add(metrics);
            toolbar = new StackPanel { Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Collapsed };
            Button check = Appearance.LinkButton("✓", "Save position");
            Button cancel = Appearance.LinkButton("×", "Cancel move");
            check.FontSize = cancel.FontSize = 14;
            check.Width = cancel.Width = 22;
            check.Click += delegate { EndEdit(true); };
            cancel.Click += delegate { EndEdit(false); };
            toolbar.Children.Add(check);
            toolbar.Children.Add(cancel);
            body.Children.Add(toolbar);
            surface = new Border { Child = body, Width = 58, HorizontalAlignment = HorizontalAlignment.Right,
                Padding = new Thickness(4, 3, 4, 3),
                CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1) };
            Content = surface;
            SourceInitialized += delegate { WindowsNative.SetPassive(WindowsNative.Handle(this)); };
            metrics.MouseLeftButtonDown += StartDrag;
            metrics.MouseMove += Drag;
            metrics.MouseLeftButtonUp += delegate { if (moving) metrics.ReleaseMouseCapture(); };
            metrics.LostMouseCapture += delegate { moving = false; };
        }

        internal void SetOpacity(int opacity)
        {
            this.opacity = opacity;
            int visibleOpacity = Editing ? Math.Max(78, opacity) : opacity;
            surface.Background = Appearance.Brush(39, 39, 39, (byte)Math.Round(visibleOpacity * 2.55));
            surface.BorderBrush = Appearance.Brush(125, 125, 125, (byte)Math.Round(visibleOpacity * 0.75));
        }

        internal void Edit(Settings settings)
        {
            if (Editing) return;
            toolbar.Visibility = Visibility.Visible;
            metrics.Cursor = Cursors.SizeAll;
            SetOpacity(opacity);
            UpdateLayout();
            Open(settings);
        }

        internal void EndEdit(bool confirm)
        {
            if (!Editing) return;
            if (moving) metrics.ReleaseMouseCapture();
            var location = WindowsNative.Bounds(WindowsNative.Handle(this));
            toolbar.Visibility = Visibility.Collapsed;
            metrics.Cursor = Cursors.Arrow;
            SetOpacity(opacity);
            UpdateLayout();
            finishPosition(confirm, location.Left, location.Top);
        }

        internal void Open(Settings settings)
        {
            if (!IsVisible)
            {
                var point = new WindowsNative.Point(settings.WidgetX ?? 0, settings.WidgetY ?? 0);
                WindowsNative.PositionBeforeShow(this, point);
                Show();
            }
            WindowsNative.PlaceWidget(WindowsNative.Handle(this), settings, (int)surface.Width);
        }

        private void StartDrag(object sender, MouseButtonEventArgs e)
        {
            if (!Editing) return;
            dragStart = WindowsNative.Cursor();
            initialBounds = WindowsNative.Bounds(WindowsNative.Handle(this));
            moving = metrics.CaptureMouse();
            e.Handled = moving;
        }

        private void Drag(object sender, MouseEventArgs e)
        {
            if (!moving) return;
            WindowsNative.Point cursor = WindowsNative.Cursor();
            WindowsNative.Move(WindowsNative.Handle(this),
                initialBounds.Left + cursor.X - dragStart.X,
                initialBounds.Top + cursor.Y - dragStart.Y);
        }
    }
}
