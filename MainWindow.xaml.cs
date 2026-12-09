using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace BatteryBar;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private bool _closing;
    private bool _refreshing;

    public MainWindow()
    {
        InitializeComponent();
        _timer.Tick += async (_, _) => await RefreshDevices();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        PositionAtBottom();
        MakeClickThrough();
        EnableAutoStart();
        await RefreshDevices();
        _timer.Start();
    }

    private static void EnableAutoStart()
    {
        try
        {
            var executablePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(executablePath)) return;
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\\Microsoft\\Windows\\CurrentVersion\\Run", writable: true)
                ?? Registry.CurrentUser.CreateSubKey(@"Software\\Microsoft\\Windows\\CurrentVersion\\Run");
            key?.SetValue("BatteryBar", $"\"{executablePath}\"");
        }
        catch
        {
            // If startup registration is blocked, the overlay still works for this session.
        }
    }

    private void PositionAtBottom()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Bottom - Height - 12;
    }

    private void MakeClickThrough()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var ex = GetWindowLong(hwnd, GwlExStyle);
        SetWindowLong(hwnd, GwlExStyle, ex | WsExTransparent | WsExToolWindow | WsExNoActivate);
    }

    private async Task RefreshDevices()
    {
        if (_refreshing || _closing) return;
        _refreshing = true;
        try
        {
            var devices = await Task.Run(FindDevices);
            MouseValue.Text = Format(devices.FirstOrDefault(d => d.Kind == DeviceKind.Mouse));
            HeadphonesValue.Text = Format(devices.FirstOrDefault(d => d.Kind == DeviceKind.Headphones));
            GamepadValue.Text = Format(devices.FirstOrDefault(d => d.Kind == DeviceKind.Gamepad));
            StatusValue.Text = $"{devices.Count} устройств";
        }
        catch
        {
            StatusValue.Text = "Ожидание";
        }
        finally
        {
            _refreshing = false;
        }
    }

    private static string Format(DeviceInfo? d)
    {
        if (d is null) return "Не найдено";
        return d.Percent is >= 0 and <= 100 ? $"{d.Percent}%" : "Нет данных";
    }

    private static List<DeviceInfo> FindDevices()
    {
        var result = new List<DeviceInfo>();
        using var searcher = new ManagementObjectSearcher(
            "SELECT Name, PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID IS NOT NULL");
        foreach (ManagementObject item in searcher.Get())
        {
            var name = Convert.ToString(item["Name"]) ?? "";
            var id = Convert.ToString(item["PNPDeviceID"]) ?? "";
            if (string.IsNullOrWhiteSpace(name)) continue;
            var lower = (name + " " + id).ToLowerInvariant();
            DeviceKind? kind = null;
            if (lower.Contains("mouse") || lower.Contains("мыш") || lower.Contains("pointer")) kind = DeviceKind.Mouse;
            else if (lower.Contains("headphone") || lower.Contains("headset") || lower.Contains("earbud") ||
                     lower.Contains("audio") || lower.Contains("науш") || lower.Contains("гарнитур")) kind = DeviceKind.Headphones;
            else if (lower.Contains("gamepad") || lower.Contains("controller") || lower.Contains("xbox") ||
                     lower.Contains("playstation") || lower.Contains("джойст")) kind = DeviceKind.Gamepad;
            if (kind is null) continue;
            var percent = TryReadBatteryPercent(id);
            result.Add(new DeviceInfo(kind.Value, name, percent));
        }
        return result;
    }

    // Windows exposes battery percentages only for devices whose firmware/driver publishes them.
    // Probe the standard PnP battery-life property; unsupported devices remain "Нет данных".
    private static int? TryReadBatteryPercent(string instanceId)
    {
        try
        {
            var escaped = instanceId.Replace("'", "''");
            var script = "$ErrorActionPreference='Stop'; " +
                "$p=Get-PnpDeviceProperty -InstanceId '" + escaped + "' -KeyName 'DEVPKEY_Device_BatteryLife' -ErrorAction Stop; " +
                "$v=$p.Data; if($v -is [array]){$v=$v[0]}; " +
                "if($v -is [byte] -or $v -is [int]){[int]$v}";
            using var process = new Process();
            process.StartInfo = new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + script.Replace("\"", "\\\"") + "\"")
            {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
            };
            process.Start();
            var output = process.StandardOutput.ReadToEnd().Trim();
            if (!process.WaitForExit(1500)) { process.Kill(true); return null; }
            if (int.TryParse(output, out var value) && value is >= 0 and <= 100) return value;
        }
        catch { }
        return null;
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _closing = true;
        _timer.Stop();
    }

    protected override void OnClosed(EventArgs e)
    {
        _closing = true;
        base.OnClosed(e);
    }

    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x20;
    private const int WsExToolWindow = 0x80;
    private const int WsExNoActivate = 0x08000000;
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    private enum DeviceKind { Mouse, Headphones, Gamepad }
    private sealed record DeviceInfo(DeviceKind Kind, string Name, int? Percent);
}