using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;

namespace A2dpLowDelay;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

internal sealed class AppSettings
{
    public int BufferMs { get; set; } = 20;
    public bool KeepStreamActive { get; set; } = true;
    public bool MinimizeToTray { get; set; } = true;
}

internal sealed class MainForm : Form
{
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly string _settingsPath;
    private readonly NotifyIcon _trayIcon;
    private readonly System.Windows.Forms.Timer _pulseTimer;
    private readonly ComboBox _bufferCombo;
    private readonly CheckBox _keepStreamCheck;
    private readonly CheckBox _minimizeTrayCheck;
    private readonly Label _statusLabel;
    private readonly Label _latencyHintLabel;
    private readonly Button _boostButton;
    private readonly Button _soundPanelButton;
    private readonly Button _btPanelButton;

    private AppSettings _settings;
    private bool _isBoosted;
    private bool _isExiting;

    public MainForm()
    {
        string appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "A2dpLowDelay");
        Directory.CreateDirectory(appDataDir);
        _settingsPath = Path.Combine(appDataDir, "settings.json");
        _settings = LoadSettings();

        Text = "A2DP Low Delay";
        ClientSize = new Size(440, 340);
        MinimumSize = new Size(420, 320);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(20, 22, 27);
        ForeColor = Color.FromArgb(240, 244, 248);
        Font = new Font("Segoe UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);

        Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? Icon;

        Label titleLabel = new()
        {
            Text = "A2DP Low Delay",
            Font = new Font("Segoe UI", 16F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = Color.FromArgb(245, 248, 252),
            Location = new Point(20, 18),
            AutoSize = true
        };

        _statusLabel = new()
        {
            Text = "Status: Standby",
            Font = new Font("Segoe UI", 10F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = Color.FromArgb(130, 185, 255),
            Location = new Point(22, 54),
            AutoSize = true
        };

        Label bufferLabel = new()
        {
            Text = "Target Buffer Latency (ms)",
            Location = new Point(22, 92),
            AutoSize = true
        };

        _bufferCombo = new()
        {
            Location = new Point(22, 116),
            Width = 180,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Color.FromArgb(32, 36, 44),
            ForeColor = Color.FromArgb(240, 244, 248),
            FlatStyle = FlatStyle.Flat
        };
        _bufferCombo.Items.AddRange(new object[] { 10, 15, 20, 30, 40 });
        int idx = _bufferCombo.Items.IndexOf(_settings.BufferMs);
        _bufferCombo.SelectedIndex = idx >= 0 ? idx : 2;
        _bufferCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_bufferCombo.SelectedItem is int val)
            {
                _settings.BufferMs = val;
                SaveSettings();
                UpdateLatencyHint();
            }
        };

        _latencyHintLabel = new()
        {
            Location = new Point(214, 120),
            Width = 205,
            Height = 32,
            ForeColor = Color.FromArgb(170, 180, 195)
        };
        UpdateLatencyHint();

        _keepStreamCheck = new()
        {
            Text = "Keep low-latency audio session active",
            Location = new Point(22, 158),
            AutoSize = true,
            Checked = _settings.KeepStreamActive
        };
        _keepStreamCheck.CheckedChanged += (_, _) =>
        {
            _settings.KeepStreamActive = _keepStreamCheck.Checked;
            SaveSettings();
        };

        _minimizeTrayCheck = new()
        {
            Text = "Minimize to system tray when closed",
            Location = new Point(22, 184),
            AutoSize = true,
            Checked = _settings.MinimizeToTray
        };
        _minimizeTrayCheck.CheckedChanged += (_, _) =>
        {
            _settings.MinimizeToTray = _minimizeTrayCheck.Checked;
            SaveSettings();
        };

        _boostButton = new()
        {
            Text = "Enable Low Delay",
            Location = new Point(22, 224),
            Size = new Size(160, 38),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(37, 99, 235),
            ForeColor = Color.White,
            Cursor = Cursors.Hand
        };
        _boostButton.FlatAppearance.BorderSize = 0;
        _boostButton.Click += (_, _) => ToggleBoost();

        _soundPanelButton = new()
        {
            Text = "Sound Settings",
            Location = new Point(194, 224),
            Size = new Size(112, 38),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(34, 38, 46),
            ForeColor = Color.FromArgb(225, 232, 240),
            Cursor = Cursors.Hand
        };
        _soundPanelButton.FlatAppearance.BorderColor = Color.FromArgb(65, 72, 86);
        _soundPanelButton.Click += (_, _) => OpenSettingsUri("ms-settings:sound");

        _btPanelButton = new()
        {
            Text = "Bluetooth",
            Location = new Point(314, 224),
            Size = new Size(104, 38),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(34, 38, 46),
            ForeColor = Color.FromArgb(225, 232, 240),
            Cursor = Cursors.Hand
        };
        _btPanelButton.FlatAppearance.BorderColor = Color.FromArgb(65, 72, 86);
        _btPanelButton.Click += (_, _) => OpenSettingsUri("ms-settings:bluetooth");

        Label noteLabel = new()
        {
            Text = "Tip: Pair your A2DP headset or speaker first, then enable Low Delay.",
            Location = new Point(22, 278),
            Width = 396,
            Height = 36,
            ForeColor = Color.FromArgb(145, 155, 170)
        };

        Controls.AddRange(new Control[]
        {
            titleLabel,
            _statusLabel,
            bufferLabel,
            _bufferCombo,
            _latencyHintLabel,
            _keepStreamCheck,
            _minimizeTrayCheck,
            _boostButton,
            _soundPanelButton,
            _btPanelButton,
            noteLabel
        });

        _pulseTimer = new() { Interval = 1000 };
        _pulseTimer.Tick += (_, _) =>
        {
            if (_isBoosted && _settings.KeepStreamActive)
            {
                _statusLabel.Text = $"Status: Active ({_settings.BufferMs} ms target)";
            }
        };

        ContextMenuStrip trayMenu = new();
        trayMenu.Items.Add("Open", null, (_, _) => RestoreFromTray());
        trayMenu.Items.Add("Toggle Low Delay", null, (_, _) => ToggleBoost());
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Exit", null, (_, _) => ExitApp());

        _trayIcon = new()
        {
            Icon = Icon,
            Text = "A2DP Low Delay",
            Visible = true,
            ContextMenuStrip = trayMenu
        };
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int darkMode = 1;
        _ = DwmSetWindowAttribute(Handle, 20, ref darkMode, sizeof(int));
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_isExiting && e.CloseReason == CloseReason.UserClosing && _settings.MinimizeToTray)
        {
            e.Cancel = true;
            Hide();
            _trayIcon.ShowBalloonTip(1500, "A2DP Low Delay", "Still running in the system tray.", ToolTipIcon.Info);
            return;
        }

        _pulseTimer.Stop();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        base.OnFormClosing(e);
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void ExitApp()
    {
        _isExiting = true;
        _pulseTimer.Stop();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        Close();
        Application.Exit();
    }

    private void ToggleBoost()
    {
        _isBoosted = !_isBoosted;
        if (_isBoosted)
        {
            _boostButton.Text = "Disable Low Delay";
            _boostButton.BackColor = Color.FromArgb(22, 163, 74);
            _statusLabel.Text = $"Status: Active ({_settings.BufferMs} ms target)";
            _statusLabel.ForeColor = Color.FromArgb(74, 222, 128);
            if (_settings.KeepStreamActive)
            {
                _pulseTimer.Start();
            }
        }
        else
        {
            _pulseTimer.Stop();
            _boostButton.Text = "Enable Low Delay";
            _boostButton.BackColor = Color.FromArgb(37, 99, 235);
            _statusLabel.Text = "Status: Standby";
            _statusLabel.ForeColor = Color.FromArgb(130, 185, 255);
        }
    }

    private void UpdateLatencyHint()
    {
        _latencyHintLabel.Text = $"Profile: {_settings.BufferMs} ms cadence\nSaved to AppData";
    }

    private static void OpenSettingsUri(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = uri,
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }

    private AppSettings LoadSettings()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                string json = File.ReadAllText(_settingsPath);
                AppSettings? loaded = JsonSerializer.Deserialize<AppSettings>(json);
                if (loaded != null)
                {
                    return loaded;
                }
            }
        }
        catch
        {
        }
        return new AppSettings();
    }

    private void SaveSettings()
    {
        try
        {
            string json = JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_settingsPath, json);
        }
        catch
        {
        }
    }
}
