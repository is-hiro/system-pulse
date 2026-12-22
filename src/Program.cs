using System;
using System.ComponentModel;
using System.Drawing;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace TrayVitals
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            const string instanceName = @"Local\TrayVitals.Monitor";
            bool first;
            using (var activate = new EventWaitHandle(false, EventResetMode.AutoReset, instanceName + ".Activate"))
            using (var instance = new Mutex(true, instanceName, out first))
            {
                if (!first)
                {
                    activate.Set();
                    return;
                }

                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                using (var tray = new TrayController(app))
                {
                    RegisteredWaitHandle showAgain = ThreadPool.RegisterWaitForSingleObject(activate,
                        delegate { app.Dispatcher.BeginInvoke(new Action(tray.ShowPanel)); }, null, -1, false);
                    try
                    {
                        app.Run();
                    }
                    finally
                    {
                        showAgain.Unregister(null);
                    }
                }
            }
        }
    }

    internal sealed class TrayController : IDisposable
    {
        private readonly Settings settings = Settings.Load();
        private readonly SensorLoop sensors = new SensorLoop();
        private readonly TrayPanel panel;
        private readonly DesktopWidget widget;
        private readonly Forms.NotifyIcon icon;
        private readonly Icon artwork;
        private readonly Forms.ToolStripMenuItem widgetMenu;
        private readonly DispatcherTimer refresh, save;

        internal TrayController(Application app)
        {
            save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            save.Tick += delegate { save.Stop(); settings.Save(); };
            panel = new TrayPanel(settings, ToggleWidget, SetOpacity, SetHue, EditPosition);
            widget = new DesktopWidget(FinishPosition);
            SetHue(settings.Hue);
            widget.SetOpacity(settings.BackgroundOpacity);
            artwork = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            widgetMenu = new Forms.ToolStripMenuItem("On screen", null,
                delegate { ToggleWidget(!settings.WidgetVisible); });
            widgetMenu.Checked = settings.WidgetVisible;
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open panel", null, delegate { ShowPanel(); });
            menu.Items.Add(widgetMenu);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Quit", null, delegate { app.Shutdown(); });
            icon = new Forms.NotifyIcon {
                Icon = artwork ?? SystemIcons.Application, Text = "System Pulse",
                ContextMenuStrip = menu, Visible = true
            };
            icon.MouseClick += delegate(object sender, Forms.MouseEventArgs e)
            {
                if (e.Button == Forms.MouseButtons.Left) ShowPanel();
            };

            SystemEventsSubscribe();
            refresh = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            refresh.Tick += delegate { Refresh(); };
            refresh.Start();
            if (settings.WidgetVisible) widget.Open(settings);
            Refresh();
        }

        private void SystemEventsSubscribe()
        {
            try { Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged; }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
        }

        private void OnDisplayChanged(object sender, EventArgs e)
        {
            widget.Dispatcher.BeginInvoke(new Action(delegate
            {
                if (widget.IsVisible) widget.Open(settings);
            }));
        }

        internal void ShowPanel()
        {
            panel.Update(sensors.Latest);
            panel.Open(WindowsNative.Cursor());
        }

        private void Refresh()
        {
            Snapshot latest = sensors.Latest;
            if (panel.IsVisible) panel.Update(latest);
            if (widget.IsVisible) widget.Update(latest);
        }

        private void ToggleWidget(bool show)
        {
            if (widget.Editing) widget.EndEdit(false);
            settings.WidgetVisible = show;
            panel.SyncWidget(show);
            widgetMenu.Checked = show;
            if (show)
            {
                widget.Update(sensors.Latest);
                widget.Open(settings);
                if (panel.IsVisible)
                    WindowsNative.RaiseTopmost(WindowsNative.Handle(panel));
            }
            else
                widget.Hide();
            ScheduleSave();
        }

        private void SetOpacity(int opacity)
        {
            settings.BackgroundOpacity = opacity;
            widget.SetOpacity(opacity);
            ScheduleSave();
        }

        private void SetHue(int hue)
        {
            settings.Hue = hue;
            panel.SetHue(hue);
            widget.SetHue(hue);
            ScheduleSave();
        }

        private void EditPosition()
        {
            widget.Update(sensors.Latest);
            widget.Edit(settings);
        }

        private void FinishPosition(bool confirm, int x, int y)
        {
            if (confirm)
            {
                settings.WidgetX = x;
                settings.WidgetY = y;
                ToggleWidget(true);
            }
            else if (settings.WidgetVisible)
                widget.Open(settings);
            else
                widget.Hide();
        }

        private void ScheduleSave()
        {
            save.Stop();
            save.Start();
        }

        public void Dispose()
        {
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            refresh.Stop();
            if (save.IsEnabled)
            {
                save.Stop();
                settings.Save();
            }
            icon.Visible = false;
            var menu = icon.ContextMenuStrip;
            icon.Dispose();
            menu.Dispose();
            if (artwork != null) artwork.Dispose();
            sensors.Dispose();
        }
    }
}
