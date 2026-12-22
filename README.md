# System Pulse

I had this little monitor made for my own use. The tools I came across felt bulky or crowded, and I didn't feel like spending much time looking for another one. I wanted four readings I could check at a glance from the system tray, with a tiny overlay when I needed it.

System Pulse shows CPU and GPU temperatures, disk activity, and physical RAM usage. The tray panel and overlay both use one icon and one value per line.

![Tray panel](docs/panel.png) ![Open settings](docs/settings.png) ![Desktop overlay](docs/widget.png)

*Windows previews with sample readings. The overlay uses a custom blue hue.*

## Run on Windows

Use Windows 10 or 11 (x64) with .NET Framework 4.7.2 or newer. Extract `TrayVitals-win-x64.zip` and run `TrayVitals.exe` from the extracted folder. If the icon is hidden, check the arrow beside the clock.

To build the ZIP locally, run this command in PowerShell from this directory.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

The script uses the Windows .NET Framework compiler, verifies the LibreHardwareMonitor download, and writes `dist\TrayVitals-win-x64.zip`.

## Run on Linux

Use Python 3 and PyQt5 in an X11 desktop session with a system tray. A compositor enables a transparent background. Wayland is unverified, and some compositors restrict where applications can position their windows.

```sh
# Debian / Ubuntu
sudo apt install python3 python3-pyqt5

# Fedora
sudo dnf install python3 python3-qt5

# Arch Linux
sudo pacman -S python python-pyqt5
```

After running the install command for your distribution, launch the app from this directory.

```sh
python3 linux/trayvitals.py
```

## Use

- Click the tray icon for the four readings. Hover over a row for details.
- Turn on **On screen** to display the always-on-top widget. It starts in the bottom-right corner.
- Open the gear menu to adjust the hue or the background transparency. At 100% transparency, only the icons and values are visible.
- Choose **Move widget**, drag the widget, and select **✓** to save or **×** to cancel.
- Right-click the tray icon to quit.

## Sensors

A dash means that the reading is unavailable. On Windows, temperatures come from [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/tag/v0.9.6). Some CPUs require the signed [PawnIO driver](https://pawnio.eu/) and an elevated launch of TrayVitals to expose their temperature.

On Linux, temperatures come from the kernel's hardware sensors. NVIDIA temperatures can also use `nvidia-smi` if it is available. The app runs as a regular user.
