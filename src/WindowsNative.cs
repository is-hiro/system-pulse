using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace TrayVitals
{
    internal static class WindowsNative
    {
        private const uint NoActivate = 0x0010, NoZOrder = 0x0004, NoMove = 0x0002, NoSize = 0x0001;
        private const int NearestMonitor = 2;

        [StructLayout(LayoutKind.Sequential)]
        internal struct Point
        {
            internal int X, Y;
            internal Point(int x, int y) { X = x; Y = y; }
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect
        {
            internal int Left, Top, Right, Bottom;
            internal int Width { get { return Right - Left; } }
            internal int Height { get { return Bottom - Top; } }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            internal uint Size;
            internal Rect Monitor, Work;
            internal uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal sealed class MemoryStatus
        {
            internal uint Size = (uint)Marshal.SizeOf(typeof(MemoryStatus)), Load;
            internal ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile;
            internal ulong TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
        }

        internal static IntPtr Handle(Window window)
        {
            return new WindowInteropHelper(window).EnsureHandle();
        }

        internal static Point Cursor()
        {
            Point point;
            GetCursorPos(out point);
            return point;
        }

        internal static Rect Bounds(IntPtr window)
        {
            Rect rect;
            GetWindowRect(window, out rect);
            return rect;
        }

        internal static void Move(IntPtr window, int x, int y)
        {
            SetWindowPos(window, IntPtr.Zero, x, y, 0, 0, NoActivate | NoZOrder | NoSize);
        }

        internal static void RaiseTopmost(IntPtr window)
        {
            SetWindowPos(window, new IntPtr(-1), 0, 0, 0, 0, NoActivate | NoMove | NoSize);
        }

        internal static void PlacePopup(IntPtr window, Point anchor, double contentWidth)
        {
            MonitorInfo screen = ScreenAt(anchor);
            int margin = Scale(window, 10);
            Rect box = Bounds(window);
            int visibleWidth = Scale(window, (int)contentWidth);
            int left = Clamp(anchor.X - visibleWidth / 2, screen.Work.Left + margin,
                screen.Work.Right - visibleWidth - margin);
            int y = anchor.Y - box.Height - margin * 2;
            if (anchor.Y <= screen.Work.Top + margin)
                y = screen.Work.Top + margin;
            Move(window, left + visibleWidth - box.Width,
                Clamp(y, screen.Work.Top + margin, screen.Work.Bottom - box.Height - margin));
        }

        internal static void PlaceWidget(IntPtr window, Settings settings, int contentWidth)
        {
            Rect box = Bounds(window);
            int visibleWidth = Scale(window, contentWidth);
            int inset = box.Width - visibleWidth;
            if (settings.WidgetX.HasValue && settings.WidgetY.HasValue)
            {
                var location = new Point(settings.WidgetX.Value, settings.WidgetY.Value);
                Rect work = ScreenAt(new Point(location.X + inset + visibleWidth / 2, location.Y + box.Height / 2)).Work;
                if (location.X + box.Width > work.Left && location.X + inset < work.Right &&
                    location.Y + box.Height > work.Top && location.Y < work.Bottom)
                {
                    Move(window, Clamp(location.X + inset, work.Left, work.Right - visibleWidth) - inset,
                        Clamp(location.Y, work.Top, work.Bottom - box.Height));
                    return;
                }
            }
            Rect primary = Screen(MonitorFromPoint(new Point(0, 0), 1)).Work;
            int margin = Scale(window, 16);
            Move(window, primary.Right - box.Width - margin, primary.Bottom - box.Height - margin);
        }

        internal static void PositionBeforeShow(Window window, Point point)
        {
            // Move the HWND onto the destination monitor so WPF sizes it at that monitor's DPI.
            IntPtr handle = Handle(window);
            Rect work = ScreenAt(point).Work;
            Move(handle, work.Left, work.Top);
        }

        internal static void SetPassive(IntPtr window)
        {
            const int extendedStyle = -20;
            const int noActivate = 0x08000000;
            const int toolWindow = 0x00000080;
            SetWindowLong(window, extendedStyle, GetWindowLong(window, extendedStyle) | noActivate | toolWindow);
        }


        private static MonitorInfo ScreenAt(Point point)
        {
            return Screen(MonitorFromPoint(point, NearestMonitor));
        }

        private static MonitorInfo Screen(IntPtr monitor)
        {
            var info = new MonitorInfo { Size = (uint)Marshal.SizeOf(typeof(MonitorInfo)) };
            GetMonitorInfo(monitor, ref info);
            return info;
        }

        private static int Scale(IntPtr window, int units)
        {
            try
            {
                uint dpi = GetDpiForWindow(window);
                return dpi == 0 ? units : (int)Math.Round(units * dpi / 96d);
            }
            catch (EntryPointNotFoundException)
            {
                return units;
            }
        }

        private static int Clamp(int value, int minimum, int maximum)
        {
            return Math.Max(minimum, Math.Min(value, maximum));
        }

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GlobalMemoryStatusEx([In, Out] MemoryStatus status);
        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(Point point, int flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr window, int index, int value);
        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr window);
    }
}
