# BatteryBar

A small always-on-top Windows 10 overlay for mouse, headphones and gamepad battery status.

## Build
GitHub Actions builds a self-contained Windows x64 single-file executable on every push to `main`.

Open **Actions → Build BatteryBar → latest successful run → Artifacts** to download `BatteryBar-Windows-x64`.

## Important limitations
Windows cannot guarantee battery percentages for every wireless peripheral. A USB 2.4 GHz receiver may expose only a vendor-specific protocol, or no battery data at all. BatteryBar detects matching Plug-and-Play device names and probes the standard Windows PnP battery-life property; devices whose driver does not publish a readable percentage show **Нет данных**. It does not invent percentages.

The overlay is topmost and click-through. It sits near the bottom of the Windows work area. Exclusive-fullscreen games may hide desktop overlays; borderless/windowed fullscreen is the compatible mode.