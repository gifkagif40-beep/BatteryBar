using System.Diagnostics;
using System.Management;
using System.Text;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace BatteryBar;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly string _toolbarFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BatteryBar", "Toolbar");
    private Forms.NotifyIcon? _trayIcon;
    private bool _closing;
    private bool _refreshing;

    public MainWindow()
    {
        InitializeComponent();
        _timer.Tick += async (_, _) => await RefreshDevices();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        Hide();
        ShowInTaskbar = false;
        Directory.CreateDirectory(_toolbarFolder);
        SetupTrayIcon();
        EnableAutoStart();
        ShowToolbarInstructionsOnce();
        await RefreshDevices();
        _timer.Start();
    }

    private void SetupTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Обновить сейчас", null, async (_, _) => await RefreshDevices());
        menu.Items.Add("Открыть папку панели", null, (_, _) => OpenToolbarFolder());
        menu.Items.Add("Как добавить на панель задач", null, (_, _) => ShowToolbarInstructions());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => ExitApplication());

        _trayIcon = new Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Information,
            Text = "BatteryBar — заряд устройств",
            ContextMenuStrip = menu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => ShowToolbarInstructions();
    }

    private void ShowToolbarInstructionsOnce()
    {
        var marker = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BatteryBar", "instructions-shown");
        if (File.Exists(marker)) return;
        File.WriteAllText(marker, DateTime.Now.ToString("O"));
        ShowToolbarInstructions();
    }

    private void ShowToolbarInstructions()
    {
        var message = "Чтобы вывести заряд прямо в серую область панели задач Windows:\n\n" +
            "1. Нажми правой кнопкой по панели задач.\n" +
            "2. Открой «Панели инструментов» → «Создать панель инструментов…».\n" +
            "3. Выбери и подтверди эту папку:\n\n" + _toolbarFolder + "\n\n" +
            "Появится панель BatteryBar с текущим зарядом. " +
            "Если нужно, разблокируй панель задач и перетащи BatteryBar рядом с «Ссылки».";
        System.Windows.MessageBox.Show(message, "BatteryBar — настройка панели задач",
            MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OpenToolbarFolder()
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", _toolbarFolder) { UseShellExecute = true }); }
        catch { }
    }

    private void ExitApplication()
    {
        _closing = true;
        _timer.Stop();
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
        System.Windows.Application.Current.Shutdown();
    }

    private static void EnableAutoStart()
    {
        try
        {
            var executablePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(executablePath)) return;
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true)
                ?? Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            key?.SetValue("BatteryBar", $"\\"{executablePath}\\"");
        }
        catch { }
    }

    private async Task RefreshDevices()
    {
        if (_refreshing || _closing) return;
        _refreshing = true;
        try
        {
            var devices = await Task.Run(FindDevices);
            var mouse = devices.FirstOrDefault(d => d.Kind == DeviceKind.Mouse);
            var headphones = devices.FirstOrDefault(d => d.Kind == DeviceKind.Headphones);
            var gamepad = devices.FirstOrDefault(d => d.Kind == DeviceKind.Gamepad);

            UpdateToolbarEntry("MOUSE", Format(mouse));
            UpdateToolbarEntry("HEADPHONES", Format(headphones));
            UpdateToolbarEntry("GAMEPAD", Format(gamepad));

            if (_trayIcon is not null)
                _trayIcon.Text = "BatteryBar — мышь: " + Format(mouse) + ", наушники: " + Format(headphones);
        }
        catch
        {
            UpdateToolbarEntry("STATUS", "Нет данных");
        }
        finally { _refreshing = false; }
    }

    private void UpdateToolbarEntry(string label, string value)
    {
        try
        {
            var prefix = label + " — ";
            foreach (var oldFile in Directory.EnumerateFiles(_toolbarFolder)
                         .Where(f => Path.GetFileName(f).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                File.Delete(oldFile);

            var safeValue = string.Join("", value.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            var filePath = Path.Combine(_toolbarFolder, prefix + safeValue);
            if (!File.Exists(filePath)) File.WriteAllText(filePath, "BatteryBar");
        }
        catch { }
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
            result.Add(new DeviceInfo(kind.Value, name, TryReadBatteryPercent(id)));
        }
        return result;
    }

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
            var encodedScript = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            process.StartInfo = new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encodedScript)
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
        if (!_closing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        _timer.Stop();
    }

    protected override void OnClosed(EventArgs e)
    {
        _closing = true;
        _timer.Stop();
        base.OnClosed(e);
    }

    private enum DeviceKind { Mouse, Headphones, Gamepad }
    private sealed record DeviceInfo(DeviceKind Kind, string Name, int? Percent);
}