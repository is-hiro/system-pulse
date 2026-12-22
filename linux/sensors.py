"""Read Linux's hardware and resource counters without elevated privileges."""

import shutil
import subprocess
from pathlib import Path
from time import monotonic


CPU_DRIVERS = {"coretemp", "k10temp", "zenpower", "k8temp", "fam15h_power"}
CPU_ZONES = {"x86_pkg_temp", "cpu-thermal", "cpu_thermal", "cpu_therm",
             "soc_thermal", "bcm2835_thermal"}
GPU_DRIVERS = {"amdgpu", "radeon", "nouveau", "nvidia", "i915", "xe"}


def read(path):
    try:
        return path.read_text().strip()
    except (OSError, UnicodeError):
        return ""


def temperature(text, scale=1000):
    try:
        value = float(text) / scale
    except ValueError:
        return None
    return value if 0 < value <= 150 else None


def cpu_priority(label):
    if "package" in label or label in {"tdie", "tctl/tdie"}:
        return 0
    if label == "tctl":
        return 1
    if label.startswith("ccd"):
        return 2
    return 3


def hottest(candidates):
    return min(candidates, default=(0, 0, None, ""), key=lambda item: item[:2])[2:]


class Sensors:
    def __init__(self, sys=Path("/sys"), proc=Path("/proc")):
        self.sys = sys
        self.proc = proc
        self.disk_baseline = {}
        self.disk_time = None
        self.nvidia_smi = shutil.which("nvidia-smi")

    def temperatures(self):
        cpu = []
        gpu = []
        for node in (self.sys / "class/hwmon").glob("hwmon*"):
            name = read(node / "name").lower()
            if name not in CPU_DRIVERS and name not in GPU_DRIVERS:
                continue
            for path in node.glob("temp*_input"):
                value = temperature(read(path))
                if value is None:
                    continue
                label = read(path.with_name(path.name.replace("_input", "_label")))
                detail = f"{name} · {label}" if label else name
                if name in CPU_DRIVERS:
                    cpu.append((cpu_priority(label.lower()), -value, value, detail))
                else:
                    # Drivers with several temperature sensors normally expose the
                    # die edge or GPU core first. Hotspot and VRAM are fallbacks.
                    rank = 0 if label.lower() in {"edge", "gpu core", "gpu"} or path.name == "temp1_input" else 1
                    gpu.append((rank, -value, value, detail))

        if not cpu:
            for zone in (self.sys / "class/thermal").glob("thermal_zone*"):
                name = read(zone / "type")
                if name.lower() in CPU_ZONES:
                    value = temperature(read(zone / "temp"))
                    if value is not None:
                        cpu.append((0, -value, value, name))
        if not gpu and self.nvidia_smi:
            try:
                result = subprocess.run(
                    [self.nvidia_smi, "--query-gpu=temperature.gpu",
                     "--format=csv,noheader,nounits"],
                    capture_output=True, text=True, timeout=0.8, check=True,
                )
                for line in result.stdout.splitlines():
                    value = temperature(line.strip(), scale=1)
                    if value is not None:
                        gpu.append((0, -value, value, "NVIDIA"))
            except (OSError, UnicodeError, subprocess.SubprocessError):
                pass
        return hottest(cpu), hottest(gpu)

    def disk(self):
        now = monotonic()
        counters = {}
        for device in (self.sys / "block").glob("*"):
            if not (device / "device").exists():
                continue
            try:
                # The tenth field is cumulative milliseconds spent doing I/O.
                counters[device.name] = int(read(device / "stat").split()[9])
            except (IndexError, ValueError):
                continue
        previous, elapsed = self.disk_baseline, None
        if self.disk_time is not None:
            elapsed = (now - self.disk_time) * 1000
        self.disk_baseline, self.disk_time = counters, now
        usage = [
            min(100, 100 * (value - previous[name]) / elapsed)
            for name, value in counters.items()
            if elapsed and name in previous and value >= previous[name]
        ]
        return (sum(usage) / len(usage) if usage else None, "Disk active time")

    def memory(self):
        sizes = {}
        for line in read(self.proc / "meminfo").splitlines():
            key, _, rest = line.partition(":")
            if key not in {"MemTotal", "MemAvailable"}:
                continue
            try:
                sizes[key] = int(rest.split()[0])
            except (IndexError, ValueError):
                pass
        total, available = sizes.get("MemTotal", 0), sizes.get("MemAvailable")
        if total <= 0 or available is None or not 0 <= available <= total:
            return None, ""
        used = total - available
        return used / total * 100, f"{used / 2**20:.1f} / {total / 2**20:.1f} GiB"

    def sample(self):
        disk = self.disk()
        cpu, gpu = self.temperatures()
        return cpu, gpu, disk, self.memory()
