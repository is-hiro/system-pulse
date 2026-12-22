using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using LibreHardwareMonitor.Hardware;

namespace TrayVitals
{
    internal sealed class Snapshot
    {
        internal static readonly Snapshot Empty = new Snapshot();
        internal double? Cpu, Gpu, Disk, Ram;
        internal string CpuDetail, GpuDetail, RamDetail;

        internal string[] Values()
        {
            return new[] { Format(Cpu, "°C"), Format(Gpu, "°C"), Format(Disk, "%"), Format(Ram, "%") };
        }

        private static string Format(double? value, string unit)
        {
            return value.HasValue ? Math.Round(value.Value).ToString("0") + unit : "—";
        }
    }

    internal sealed class SensorLoop : IDisposable
    {
        private readonly Thread worker;
        private readonly ManualResetEvent stopping = new ManualResetEvent(false);
        private Snapshot latest = Snapshot.Empty;

        internal Snapshot Latest { get { return Volatile.Read(ref latest); } }

        internal SensorLoop()
        {
            worker = new Thread(Run) { IsBackground = true, Name = "TrayVitals sensors" };
            worker.Start();
        }

        private void Run()
        {
            try
            {
                using (var reader = new SensorReader())
                {
                    do
                    {
                        Volatile.Write(ref latest, reader.Read());
                    } while (!stopping.WaitOne(TimeSpan.FromSeconds(1)));
                }
            }
            finally
            {
                stopping.Dispose();
            }
        }

        public void Dispose()
        {
            stopping.Set();
            worker.Join(650);
        }
    }

    internal sealed class SensorReader : IDisposable
    {
        private readonly DiskCounter disk = new DiskCounter();
        private readonly Computer computer;

        internal SensorReader()
        {
            try
            {
                computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = true };
                computer.Open();
            }
            catch (Exception ex)
            {
                Trace.WriteLine(ex);
                CloseComputer();
                computer = null;
            }
        }

        internal Snapshot Read()
        {
            var sample = new Snapshot { Disk = disk.Read() };
            var memory = new WindowsNative.MemoryStatus();
            if (WindowsNative.GlobalMemoryStatusEx(memory) && memory.TotalPhysical > 0)
            {
                const double GiB = 1024d * 1024d * 1024d;
                double used = memory.TotalPhysical - Math.Min(memory.AvailablePhysical, memory.TotalPhysical);
                sample.Ram = used * 100d / memory.TotalPhysical;
                sample.RamDetail = string.Format(CultureInfo.CurrentCulture,
                    "{0:0.0} / {1:0.0} GiB physical memory", used / GiB, memory.TotalPhysical / GiB);
            }

            if (computer == null)
                return sample;

            bool hasDiscreteGpu = false;
            foreach (IHardware device in computer.Hardware)
            {
                try
                {
                    ReadTemperature(device, sample, ref hasDiscreteGpu);
                }
                catch (Exception ex)
                {
                    Trace.WriteLine(ex);
                }
            }
            return sample;
        }

        private static void ReadTemperature(IHardware device, Snapshot sample, ref bool hasDiscreteGpu)
        {
            bool cpu = device.HardwareType == HardwareType.Cpu;
            bool discrete = device.HardwareType == HardwareType.GpuNvidia || device.HardwareType == HardwareType.GpuAmd;
            if (!cpu && !discrete && device.HardwareType != HardwareType.GpuIntel)
                return;

            device.Update();
            var temperatures = device.Sensors.Where(s => s.SensorType == SensorType.Temperature &&
                s.Value.HasValue && s.Value.Value > 0 && s.Value.Value <= 150);
            var sensor = temperatures
                .OrderBy(s => cpu ? CpuPriority(s.Name) : GpuPriority(s.Name))
                .ThenByDescending(s => s.Value.Value).FirstOrDefault();
            if (sensor == null)
                return;

            double value = sensor.Value.Value;
            string detail = device.Name + " · " + sensor.Name;
            if (cpu && (!sample.Cpu.HasValue || value > sample.Cpu.Value))
            {
                sample.Cpu = value;
                sample.CpuDetail = detail;
            }
            if (!cpu && (!sample.Gpu.HasValue || (discrete && !hasDiscreteGpu) ||
                (discrete == hasDiscreteGpu && value > sample.Gpu.Value)))
            {
                sample.Gpu = value;
                sample.GpuDetail = detail;
                hasDiscreteGpu = discrete;
            }
        }

        private static int CpuPriority(string name)
        {
            if (name.IndexOf("package", StringComparison.OrdinalIgnoreCase) >= 0) return 0;
            if (name.IndexOf("Tdie", StringComparison.OrdinalIgnoreCase) >= 0 &&
                name.IndexOf("Tctl", StringComparison.OrdinalIgnoreCase) < 0) return 1;
            if (name.IndexOf("Tctl", StringComparison.OrdinalIgnoreCase) >= 0) return 2;
            if (name.IndexOf("Core Max", StringComparison.OrdinalIgnoreCase) >= 0) return 3;
            if (name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0 &&
                name.IndexOf("Average", StringComparison.OrdinalIgnoreCase) < 0) return 4;
            return 5;
        }

        private static int GpuPriority(string name)
        {
            if (name.Equals("GPU Core", StringComparison.OrdinalIgnoreCase)) return 0;
            if (name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0) return 1;
            return 2;
        }

        private void CloseComputer()
        {
            try
            {
                if (computer != null)
                    computer.Close();
            }
            catch (Exception ex)
            {
                Trace.WriteLine(ex);
            }
        }

        public void Dispose()
        {
            CloseComputer();
            disk.Dispose();
        }
    }

    internal sealed class DiskCounter : IDisposable
    {
        private readonly IntPtr query;
        private readonly IntPtr counter;
        private bool hasBaseline;

        internal DiskCounter()
        {
            if (PdhOpenQuery(null, UIntPtr.Zero, out query) == 0 &&
                PdhAddEnglishCounter(query, @"\PhysicalDisk(_Total)\% Idle Time", UIntPtr.Zero, out counter) == 0)
                return;
            counter = IntPtr.Zero;
        }

        internal double? Read()
        {
            if (counter == IntPtr.Zero || PdhCollectQueryData(query) != 0)
            {
                hasBaseline = false;
                return null;
            }
            if (!hasBaseline)
            {
                hasBaseline = true;
                return null;
            }
            CounterValue value;
            if (PdhGetFormattedCounterValue(counter, 0x200, IntPtr.Zero, out value) != 0 || value.Status > 1)
                return null;
            return 100d - Math.Max(0d, Math.Min(100d, value.Number));
        }

        public void Dispose()
        {
            if (query != IntPtr.Zero)
                PdhCloseQuery(query);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CounterValue { internal uint Status; internal double Number; }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhOpenQuery(string source, UIntPtr userData, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhAddEnglishCounter(IntPtr query, string path, UIntPtr userData, out IntPtr counter);
        [DllImport("pdh.dll")]
        private static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")]
        private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out CounterValue value);
        [DllImport("pdh.dll")]
        private static extern uint PdhCloseQuery(IntPtr query);
    }
}
