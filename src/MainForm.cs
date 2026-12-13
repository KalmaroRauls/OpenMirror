using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace OpenMirror
{
    /// <summary>
    /// The OpenMirror window: device picker, mirror surface, key-mapping controls and
    /// an activity log. Plain WinForms so it runs on a stock Windows install.
    /// </summary>
    internal sealed class MainForm : Form
    {
        private readonly string _engineRoot;
        private Engine _engine;
        private Adb _adb;
        private KeyMapper _mapper;
        private KeyProfile _profile;
        private OverlayForm _overlay;

        private ComboBox _deviceBox;
        private Button _refreshButton;
        private Button _connectButton;
        private Button _stopButton;
        private Button _shotButton;
        private Button _probeButton;
        private CheckBox _embedCheck;
        private CheckBox _audioCheck;
        private CheckBox _awakeCheck;
        private CheckBox _screenOffCheck;
        private CheckBox _topmostCheck;
        private CheckBox _popMinCheck;
        private CheckBox _hideKbCheck;
        private ComboBox _sizeBox;
        private TextBox _bitrateBox;
        private Panel _videoPanel;
        private Label _statusLabel;
        private TextBox _logBox;
        private ComboBox _profileBox;
        private CheckBox _mapCheck;
        private CheckBox _overlayCheck;
        private ListBox _controlList;
        private Timer _deviceTimer;
        private Panel _topPanel;
        private Panel _sidePanel;
        private Button _popButton;
        private Button _compactButton;
        private Panel _compactBar;
        private AppSettings _settings;
        private List<CompactAction> _actions;
        private ToolTip _tips;
        private bool _compact;
        private Size _preCompactClient;
        private bool _fullscreen;
        private bool _reembedAfterRestore;
        private string _wirelessAddress = "";
        private DateTime _nextWirelessRetry = DateTime.MinValue;
        private bool _wirelessRetryRunning;
        // While we have the phone's keyboard turned off, we remember which phone it was and
        // what its old setting was. That way we can put it back when the mirror stops.
        private string _hideKbSerial = "";
        private string _showImeOriginal = null;

        public MainForm(string engineRoot)
        {
            _engineRoot = engineRoot;
            Text = "OpenMirror - vendor independent phone mirroring";
            Icon = AppIcon.Value;
            Width = 1220;
            Height = 780;
            MinimumSize = new Size(940, 620);
            StartPosition = FormStartPosition.CenterScreen;

            _tips = new ToolTip();
            _settings = SettingsStore.Load();
            BuildActions();
            BuildUi();
            KeyPreview = true;
            _videoPanel.SizeChanged += delegate { RepositionEmbedded(); };
            Resize += delegate(object s, EventArgs e)
            {
                if (WindowState == FormWindowState.Minimized) { MinimizedEmbedded(); }
                else { RestoreEmbed(); RepositionEmbedded(); }
            };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.M) { ToggleCompact(); e.Handled = true; }
                else if (e.KeyCode == Keys.F11) { ToggleFullscreen(); e.Handled = true; }
                else if (e.KeyCode == Keys.Escape && _fullscreen) { LeaveFullscreen(); e.Handled = true; }
            };

            _wirelessAddress = WirelessStore.LoadAddress();
            LoadEngine();
            RefreshDevices();
            LoadProfiles();

            _deviceTimer = new Timer();
            _deviceTimer.Interval = 4000;
            _deviceTimer.Tick += delegate(object s, EventArgs e)
            {
                if (_engine == null || !_engine.Running) { RefreshDevices(); }
            };
            _deviceTimer.Start();

            FormClosing += delegate(object s, FormClosingEventArgs e) { Shutdown(); };
        }

        private void BuildUi()
        {
            BuildTop();
            BuildStatus();
            BuildSide();
            BuildCompactBar();
            BuildVideo();
        }

        private void BuildTop()
        {
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = 128;
            Controls.Add(top);
            _topPanel = top;

            top.Controls.Add(Label("Device", 10, 2));
            _deviceBox = new ComboBox();
            _deviceBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _deviceBox.Location = new Point(10, 20);
            _deviceBox.Width = 330;
            top.Controls.Add(_deviceBox);

            _refreshButton = Button("Refresh", 348, 19, 70, top, delegate { RefreshDevices(); });
            _connectButton = Button("Connect", 422, 19, 84, top, delegate { Connect(); });
            _stopButton = Button("Stop", 510, 19, 60, top, delegate { Disconnect(); });
            _shotButton = Button("Screenshot", 574, 19, 90, top, delegate { TakeScreenshot(); });
            _probeButton = Button("Run checks", 668, 19, 90, top, delegate { RunChecks(); });

            top.Controls.Add(Label("Max size", 10, 48));
            _sizeBox = new ComboBox();
            _sizeBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _sizeBox.Items.AddRange(new object[] { "native", "1920", "1600", "1280", "1024", "800" });
            _sizeBox.SelectedIndex = 3;
            _sizeBox.Location = new Point(72, 45);
            _sizeBox.Width = 80;
            top.Controls.Add(_sizeBox);

            top.Controls.Add(Label("Bitrate", 164, 48));
            _bitrateBox = new TextBox();
            _bitrateBox.Text = "8M";
            _bitrateBox.Location = new Point(208, 45);
            _bitrateBox.Width = 60;
            top.Controls.Add(_bitrateBox);

            _audioCheck = Check("Audio", 286, 47, top, true);
            _awakeCheck = Check("Keep awake", 350, 47, top, true);
            _screenOffCheck = Check("Phone screen off", 456, 47, top, false);
            _embedCheck = Check("Embed", 590, 47, top, true);
            _topmostCheck = Check("Always on top", 664, 47, top, false);
            // Sit just after "Always on top" however wide that label renders, so the two never collide.
            int popMinX = Math.Max(772, _topmostCheck.Right + 10);
            _popMinCheck = Check("Pop out when minimised", popMinX, 47, top, _settings.PopOutOnMinimize);
            _tips.SetToolTip(_popMinCheck, "Move the mirror into its own window when OpenMirror is minimised, so the phone stays visible");

            // These two settings fight each other on the device, so wire them together.
            _awakeCheck.CheckedChanged += delegate { AwakeToggled(); };
            _screenOffCheck.CheckedChanged += delegate { ScreenOffToggled(); };
            _topmostCheck.CheckedChanged += delegate { ApplyTopmost(); };
            _popMinCheck.CheckedChanged += delegate { PopOutOnMinimizeToggled(); };

            top.Controls.Add(Label("Window, screen and wireless", 10, 80));
            _hideKbCheck = Check("Hide phone keyboard", 210, 78, top, _settings.HideKeyboard);
            _tips.SetToolTip(_hideKbCheck,
                "Keep the phone's on-screen keyboard hidden while you type from the PC " +
                "(sends the PC keyboard as a physical keyboard)");
            _hideKbCheck.CheckedChanged += delegate { HideKeyboardToggled(); };

            _popButton = Button("Pop out mirror", 10, 98, 110, top, delegate { PopOutMirror(); });
            _compactButton = Button("Compact view", 128, 98, 104, top, delegate { ToggleCompact(); });
            Button("Fullscreen (F11)", 240, 98, 116, top, delegate { ToggleFullscreen(); });
            Button("Wireless...", 364, 98, 90, top, delegate { OpenWireless(); });
            Button("Screen off", 462, 98, 84, top, delegate { SendScreenShortcut(false); });
            Button("Screen on", 554, 98, 84, top, delegate { SendScreenShortcut(true); });

            // Phone-style navigation, driven through the engine's own shortcuts so it works
            // whether the mirror is embedded or popped out into its own window.
            top.Controls.Add(Label("Navigation", 656, 80));
            Button back = Button("Back", 656, 98, 54, top, delegate { SendNavShortcut('B', "Back"); });
            _tips.SetToolTip(back, "Send Back to the device");
            Button home = Button("Home", 714, 98, 54, top, delegate { SendNavShortcut('H', "Home"); });
            _tips.SetToolTip(home, "Send Home to the device");
            Button recents = Button("Recents", 772, 98, 64, top, delegate { SendNavShortcut('S', "Recents"); });
            _tips.SetToolTip(recents, "Show recent apps on the device");

            Button chooser = Button("Buttons...", 846, 98, 92, top, delegate { OpenCompactChooser(); });
            _tips.SetToolTip(chooser, "Choose which buttons appear in compact view");
        }

        private void BuildStatus()
        {
            _statusLabel = new Label();
            _statusLabel.Dock = DockStyle.Bottom;
            _statusLabel.Height = 24;
            _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _statusLabel.Text = "ready";
            Controls.Add(_statusLabel);
        }

        private void BuildSide()
        {
            Panel side = new Panel();
            side.Dock = DockStyle.Right;
            side.Width = 306;
            Controls.Add(side);
            _sidePanel = side;

            side.Controls.Add(Label("Key mapping", 8, 4));

            _mapCheck = new CheckBox();
            _mapCheck.Text = "Map keyboard to touch";
            _mapCheck.Location = new Point(8, 22);
            _mapCheck.Width = 290;
            _mapCheck.CheckedChanged += delegate { ApplyMapping(); };
            side.Controls.Add(_mapCheck);

            _profileBox = new ComboBox();
            _profileBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _profileBox.Location = new Point(8, 46);
            _profileBox.Width = 290;
            _profileBox.SelectedIndexChanged += delegate { SelectProfile(); };
            side.Controls.Add(_profileBox);

            _overlayCheck = new CheckBox();
            _overlayCheck.Text = "Show mapping overlay";
            _overlayCheck.Location = new Point(8, 72);
            _overlayCheck.Width = 290;
            _overlayCheck.CheckedChanged += delegate { ApplyOverlay(); };
            side.Controls.Add(_overlayCheck);

            Button save = new Button();
            save.Text = "Save profile";
            save.Location = new Point(8, 96);
            save.Width = 140;
            save.Click += delegate { SaveProfile(); };
            side.Controls.Add(save);

            Button reset = new Button();
            reset.Text = "Reset default";
            reset.Location = new Point(156, 96);
            reset.Width = 142;
            reset.Click += delegate { ResetProfile(); };
            side.Controls.Add(reset);

            _controlList = new ListBox();
            _controlList.Location = new Point(8, 128);
            _controlList.Size = new Size(290, 190);
            side.Controls.Add(_controlList);

            Label hint = new Label();
            hint.Text = "F8 toggles mapping while the mirror window is focused." + Environment.NewLine +
                        "One touch pointer is driven at a time (see README limits).";
            hint.Location = new Point(8, 324);
            hint.Size = new Size(290, 44);
            side.Controls.Add(hint);

            _logBox = new TextBox();
            _logBox.Multiline = true;
            _logBox.ScrollBars = ScrollBars.Vertical;
            _logBox.ReadOnly = true;
            _logBox.Font = new Font("Consolas", 8.25f);
            _logBox.Location = new Point(8, 372);
            _logBox.Size = new Size(290, 330);
            _logBox.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            side.Controls.Add(_logBox);
        }

        private void BuildVideo()
        {
            _videoPanel = new Panel();
            _videoPanel.Dock = DockStyle.Fill;
            _videoPanel.BackColor = Color.Black;
            _videoPanel.Resize += delegate { RepositionEmbedded(); };
            Controls.Add(_videoPanel);
            _videoPanel.BringToFront();
        }

        // ---- compact toolbar ---------------------------------------------------

        /// <summary>
        /// The one table describing every toolbar action, so the full toolbar and the
        /// compact bar cannot drift apart. Actions flagged Always are not offered in the
        /// chooser, so the user can never lock themselves out of getting back.
        /// </summary>
        private void BuildActions()
        {
            _actions = new List<CompactAction>();
            AddAction("back", "Back", "back", "Send Back to the device", false, delegate { SendNavShortcut('B', "Back"); });
            AddAction("home", "Home", "home", "Send Home to the device", false, delegate { SendNavShortcut('H', "Home"); });
            AddAction("recents", "Recents", "recents", "Show recent apps on the device", false, delegate { SendNavShortcut('S', "Recents"); });
            AddAction("screenshot", "Shot", "screenshot", "Save a screenshot of the phone", false, delegate { TakeScreenshot(); });
            AddAction("popout", "Pop out", "popout", "Pop the mirror out into its own window, or dock it back", false, delegate { PopOutMirror(); });
            AddAction("fullscreen", "Full", "fullscreen", "Fullscreen (F11)", false, delegate { ToggleFullscreen(); });
            AddAction("wireless", "Wi-Fi", "wireless", "Wireless debugging...", false, delegate { OpenWireless(); });
            AddAction("screenoff", "Off", "screenoff", "Turn the phone panel off (mirroring continues)", false, delegate { SendScreenShortcut(false); });
            AddAction("screenon", "On", "screenon", "Turn the phone panel on", false, delegate { SendScreenShortcut(true); });
            AddAction("checks", "Checks", "checks", "Run environment and device checks", false, delegate { RunChecks(); });
            AddAction("fullview", "Full view", "fullview", "Leave compact view (Ctrl+M)", true, delegate { SetCompact(false); });
            AddAction("settings", "Buttons...", "gear", "Choose which buttons appear in compact view", true, delegate { OpenCompactChooser(); });
        }

        private void AddAction(string id, string label, string icon, string tip, bool always, EventHandler invoke)
        {
            CompactAction action = new CompactAction();
            action.Id = id;
            action.Label = label;
            action.IconId = icon;
            action.Tooltip = tip;
            action.Always = always;
            action.Invoke = invoke;
            _actions.Add(action);
        }

        /// <summary>A slim strip that replaces the whole control panel in compact view.</summary>
        private void BuildCompactBar()
        {
            Panel bar = new Panel();
            bar.Dock = DockStyle.Top;
            bar.Height = 36;
            bar.Visible = false;
            Controls.Add(bar);
            _compactBar = bar;
            RebuildCompactBar();
        }

        /// <summary>(Re)builds the compact strip from the current settings.</summary>
        private void RebuildCompactBar()
        {
            if (_compactBar == null || _actions == null || _settings == null) { return; }
            // The buttons are recreated whenever the set changes, so dispose the old ones.
            // Their Image is cleared first: the glyphs are shared, cached bitmaps and must
            // not be disposed with the button that happens to be showing them.
            List<Control> old = new List<Control>();
            foreach (Control c in _compactBar.Controls) { old.Add(c); }
            _compactBar.Controls.Clear();
            foreach (Control c in old)
            {
                Button ob = c as Button;
                if (ob != null) { ob.Image = null; }
                c.Dispose();
            }
            int x = 6;
            foreach (CompactAction action in _actions)
            {
                if (!action.Always && !_settings.Compact.Contains(action.Id)) { continue; }
                Button b = MakeToolbarButton(action);
                b.Location = new Point(x, 4);
                _compactBar.Controls.Add(b);
                x += b.Width + 4;
            }
        }

        private Button MakeToolbarButton(CompactAction action)
        {
            Button b = new Button();
            b.Height = 28;
            b.Click += action.Invoke;

            // The pop-out action doubles as dock-back, so its label, glyph and tooltip all
            // follow the current state: the button always says what pressing it will do.
            bool floating = action.Id == "popout" && _engine != null && _engine.Running && !_engine.Embedded;
            string icon = floating ? "dock" : action.IconId;
            string label = floating ? "Dock" : action.Label;
            string tip = floating ? "Dock the mirror back into this window" : action.Tooltip;

            if (_settings.Icons)
            {
                b.Text = "";
                b.Image = ToolbarIcons.Get(icon);
                b.ImageAlign = ContentAlignment.MiddleCenter;
                b.Width = 32;
            }
            else
            {
                b.Text = label;
                b.Width = Math.Max(52, 16 + label.Length * 7);
            }
            _tips.SetToolTip(b, tip.Length > 0 ? tip : label);
            return b;
        }

        private void OpenCompactChooser()
        {
            List<CompactAction> optional = new List<CompactAction>();
            foreach (CompactAction action in _actions) { if (!action.Always) { optional.Add(action); } }
            CompactButtonsForm dialog = new CompactButtonsForm(optional, _settings);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                SettingsStore.Save(_settings);
                RebuildCompactBar();
                Log("[ui] compact toolbar: " + _settings.Compact.Count + " button(s), " +
                    (_settings.Icons ? "icons" : "text"));
            }
        }

        private static Label Label(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.Location = new Point(x, y);
            l.AutoSize = true;
            return l;
        }

        private static Button Button(string text, int x, int y, int width, Control parent, EventHandler onClick)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Width = width;
            b.Click += onClick;
            parent.Controls.Add(b);
            return b;
        }

        private static CheckBox Check(string text, int x, int y, Control parent, bool value)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.Location = new Point(x, y);
            c.AutoSize = true;
            c.Checked = value;
            parent.Controls.Add(c);
            return c;
        }

        private string ResolveAdbPath()
        {
            if (_engine != null && _engine.AdbExe.Length > 0 && File.Exists(_engine.AdbExe)) { return _engine.AdbExe; }
            string sdk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Android\\Sdk\\platform-tools\\adb.exe");
            if (File.Exists(sdk)) { return sdk; }
            return "";
        }

        private void LoadEngine()
        {
            _engine = Engine.FromEngineRoot(_engineRoot, Log);
            _engine.Exited += delegate(object s, EventArgs e)
            {
                RestoreSoftKeyboard();
                SetStatus("disconnected");
                if (_overlay != null) { _overlay.Hide(); }
            };
            _adb = new Adb(ResolveAdbPath(), Log);

            Log("[ui] engine root : " + _engineRoot);
            Log("[ui] engine exe  : " + (_engine.ScrcpyExe.Length == 0 ? "(missing - run setup-engine.ps1)" : _engine.ScrcpyExe));
            Log("[ui] engine build: " + _engine.Version());
            Log("[ui] payload     : " + (_engine.ServerPayloadPresent() ? "scrcpy-server present" : "MISSING"));
            Log("[ui] adb         : " + (_adb.AdbPath.Length == 0 ? "(not found)" : _adb.AdbPath));
            if (_engine.ScrcpyExe.Length == 0) { SetStatus("engine not installed - run setup-engine.ps1"); }
        }

        private void RefreshDevices()
        {
            if (_adb == null) { return; }
            string previous = SelectedSerial();
            List<AdbDevice> devices = _adb.Devices();
            if (devices.Count == 0 && Adb.ActivePort > 0)
            {
                // Nothing on the private port usually means a server elsewhere owns the phone's USB
                // handle - and that server may have gone since. Try the default port again instead
                // of staying blind for the rest of the session.
                _adb.RecheckDefaultPort();
                List<AdbDevice> retry = _adb.Devices();
                if (retry.Count > 0)
                {
                    devices = retry;
                    Log("[adb] the default port has it again - back on 5037");
                }
            }
            if (OnlineCount(devices) == 0 && !_engine.Running) { devices = ReconnectWireless(devices); }
            _deviceBox.Items.Clear();
            foreach (AdbDevice d in devices) { _deviceBox.Items.Add(d); }
            int selectIndex = PreferredIndex(devices, previous);
            if (selectIndex >= 0) { _deviceBox.SelectedIndex = selectIndex; }
            if (devices.Count == 0 && !_engine.Running)
            {
                SetStatus("no devices - connect USB or use wireless debugging");
                if (Adb.ActivePort > 0)
                {
                    // The usual cause for an empty list on the private port is not the phone at all:
                    // a server somewhere else reached it first and owns its USB handle. Say so.
                    Log("[adb] port " + Adb.ActivePort + " sees no devices even though this app is talking to adb fine: " +
                        "another adb server may still hold the phone's USB handle. Close other phone tools (or reboot), " +
                        "then press Refresh.");
                }
            }
        }

        /// <summary>How many of these devices are actually usable.</summary>
        private static int OnlineCount(List<AdbDevice> devices)
        {
            int count = 0;
            foreach (AdbDevice d in devices) { if (d.State == "device") { count++; } }
            return count;
        }

        /// <summary>
        /// Which entry to select: the previous choice while it is still online, else the Wi-Fi
        /// transport this app connected to, else the first usable device. Preferring the remembered
        /// Wi-Fi serial is what keeps a wireless session wireless when the cable is also plugged in.
        /// </summary>
        private int PreferredIndex(List<AdbDevice> devices, string previous)
        {
            int firstOnline = -1;
            for (int i = 0; i < devices.Count; i++)
            {
                AdbDevice d = devices[i];
                if (d.State != "device") { continue; }
                if (d.Serial == previous) { return i; }
                if (_wirelessAddress.Length > 0 && string.Equals(d.Serial, _wirelessAddress, StringComparison.OrdinalIgnoreCase)) { return i; }
                if (firstOnline < 0) { firstOnline = i; }
            }
            return firstOnline;
        }

        /// <summary>
        /// A Wi-Fi transport is a connection adb was told to make, not something it discovers, and it
        /// only lives while some adb server holds it: another adb install on the machine killing that
        /// server, or a tcpip restart, drops it. So re-issue the connect that worked last time rather
        /// than asking for the address again. Throttled, so an absent phone is retried, not hammered.
        /// </summary>
        private List<AdbDevice> ReconnectWireless(List<AdbDevice> devices)
        {
            if (_wirelessAddress.Length == 0 || _wirelessRetryRunning || DateTime.UtcNow < _nextWirelessRetry) { return devices; }
            _nextWirelessRetry = DateTime.UtcNow.AddSeconds(15);
            _wirelessRetryRunning = true;
            string address = _wirelessAddress;
            // Off the UI thread: adb sits on an address that does not answer for about twenty seconds,
            // and the window must not stop repainting while it does.
            System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                Adb.Result result = _adb.Connect(address);
                bool connected = Adb.ConnectSucceeded(result);
                string text = Adb.Preview(result.All);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _wirelessRetryRunning = false;
                        if (connected)
                        {
                            Log("[wireless] reconnected to " + address);
                            RefreshDevices();
                        }
                        else
                        {
                            Log("[wireless] " + address + " is not answering: " + text);
                        }
                    });
                }
                catch { _wirelessRetryRunning = false; }
            });
            return devices;
        }

        private string SelectedSerial()
        {
            AdbDevice d = _deviceBox.SelectedItem as AdbDevice;
            return d == null ? "" : d.Serial;
        }

        private void ApplyOptions()
        {
            MirrorOptions o = _engine.Options;
            o.BitRate = _bitrateBox.Text.Trim();
            o.MaxSize = _sizeBox.SelectedIndex <= 0 ? 0 : int.Parse((string)_sizeBox.SelectedItem);
            o.Audio = _audioCheck.Checked;
            o.HideSoftKeyboard = _hideKbCheck.Checked;
            // A screen-off request is pointless together with keep-awake: the device's
            // stay_on_while_plugged_in flag forces the panel straight back on.
            o.TurnScreenOff = _screenOffCheck.Checked;
            o.StayAwake = _awakeCheck.Checked && !o.TurnScreenOff;
            o.AlwaysOnTop = _topmostCheck.Checked;
            o.WindowTitle = "OpenMirror " + SelectedSerial();
            o.Record = "";
            o.NoWindow = false;
            o.TimeLimitSeconds = 0;
        }

        private void Connect()
        {
            if (_engine.Running) { Log("[ui] already mirroring"); return; }
            string serial = SelectedSerial();
            if (serial.Length == 0) { SetStatus("select a device first"); return; }
            if (_adb.AdbPath.Length == 0) { SetStatus("adb not found"); return; }
            if (!_adb.IsOnline(serial)) { SetStatus("device " + serial + " is not in the device state"); return; }

            ApplyOptions();
            string error = _engine.Start(serial);
            if (error.Length > 0) { Log("[ui] " + error); SetStatus(error); return; }
            SetStatus("mirroring " + serial);
            if (_hideKbCheck.Checked) { ApplyHideKeyboard(serial); }
            if (_embedCheck.Checked) { StartEmbed(); }
            if (_compact) { FitCompactWindowToDevice(); }
        }

        private void StartEmbed()
        {
            IntPtr parent = _videoPanel.Handle;
            Rectangle area = VideoArea();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                bool ok = _engine.Embed(parent, area);
                BeginInvoke((MethodInvoker)delegate
                {
                    Log(ok ? "[ui] mirror window embedded" : "[ui] embed failed - using the engine's own window");
                    if (ok) { RepositionEmbedded(); }
                });
            });
        }

        private Rectangle VideoArea()
        {
            return new Rectangle(0, 0, Math.Max(1, _videoPanel.ClientSize.Width), Math.Max(1, _videoPanel.ClientSize.Height));
        }

        private void RepositionEmbedded()
        {
            if (_engine != null && _engine.Embedded) { _engine.ResizeEmbedded(VideoArea()); }
        }

        private void Disconnect()
        {
            RestoreSoftKeyboard();
            if (_engine != null) { _engine.Stop(); }
            SetStatus("stopped");
        }

        private void Shutdown()
        {
            if (_deviceTimer != null) { _deviceTimer.Stop(); }
            if (_mapper != null) { _mapper.Dispose(); }
            if (_overlay != null) { _overlay.Close(); }
            RestoreSoftKeyboard();
            if (_engine != null) { _engine.Stop(); }
        }

        private void SetStatus(string text)
        {
            if (InvokeRequired) { BeginInvoke((MethodInvoker)delegate { SetStatus(text); }); return; }
            _statusLabel.Text = text;
        }

        private void TakeScreenshot()
        {
            string serial = SelectedSerial();
            if (serial.Length == 0) { SetStatus("select a device first"); return; }
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "screenshots");
            if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); }
            string file = Path.Combine(dir, "shot-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png");
            SetStatus("taking screenshot...");
            System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                Adb.Result r = _adb.Screenshot(serial, file);
                BeginInvoke((MethodInvoker)delegate
                {
                    if (File.Exists(file) && new FileInfo(file).Length > 1000)
                    {
                        Log("[ui] screenshot -> " + file);
                        SetStatus("screenshot saved");
                    }
                    else
                    {
                        Log("[ui] screenshot failed: " + r.StdErr);
                        SetStatus("screenshot failed");
                    }
                });
            });
        }

        private void RunChecks()
        {
            string serial = SelectedSerial();
            SetStatus("running checks...");
            System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                List<string> lines = new List<string>();
                lines.Add("engine exe     : " + (_engine.ScrcpyExe.Length == 0 ? "MISSING" : _engine.ScrcpyExe));
                lines.Add("engine build   : " + _engine.Version());
                lines.Add("server payload : " + (_engine.ServerPayloadPresent() ? "present" : "MISSING"));
                lines.Add("adb            : " + (_adb.AdbPath.Length == 0 ? "MISSING" : _adb.Version()));
                List<AdbDevice> devices = _adb.Devices();
                lines.Add("devices        : " + devices.Count);
                foreach (AdbDevice d in devices) { lines.Add("   " + d.Label); }
                if (serial.Length > 0 && _adb.IsOnline(serial))
                {
                    lines.Add("model          : " + _adb.GetProp(serial, "ro.product.model"));
                    lines.Add("android        : " + _adb.GetProp(serial, "ro.build.version.release") +
                              "  sdk=" + _adb.GetProp(serial, "ro.build.version.sdk"));
                    lines.Add("screen         : " + _adb.Shell(serial, "wm size", 15000).All);
                    // Optional context only: some phones still have the old vendor client's app
                    // installed. OpenMirror neither needs nor uses it, but knowing it is there
                    // explains a stray daemon on the device when troubleshooting.
                    string legacy = _adb.Shell(serial, "pm path com.viper.wormhole", 15000).All;
                    lines.Add("legacy app     : " + (legacy.Length == 0 ? "not installed" : legacy));
                }
                else
                {
                    lines.Add("device not online; skipping device checks");
                }
                BeginInvoke((MethodInvoker)delegate
                {
                    foreach (string l in lines) { Log("[check] " + l); }
                    SetStatus("checks complete");
                });
            });
        }

        private void Log(string line)
        {
            if (InvokeRequired) { BeginInvoke((MethodInvoker)delegate { Log(line); }); return; }
            if (_logBox == null) { return; }
            _logBox.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + line + Environment.NewLine);
            if (_logBox.Lines.Length > 600)
            {
                List<string> keep = new List<string>(_logBox.Lines);
                keep.RemoveRange(0, 200);
                _logBox.Lines = keep.ToArray();
            }
        }

        private void LoadProfiles()
        {
            List<KeyProfile> profiles = KeyMapStore.LoadAll();
            _profileBox.Items.Clear();
            foreach (KeyProfile p in profiles) { _profileBox.Items.Add(p); }
            if (_profileBox.Items.Count > 0) { _profileBox.SelectedIndex = 0; }
        }

        private void SelectProfile()
        {
            KeyProfile p = _profileBox.SelectedItem as KeyProfile;
            if (p == null) { return; }
            _profile = p;
            RefreshControlList();
            if (_mapper != null) { _mapper.Profile = p; }
            Log("[mapper] profile " + p.Name + ": " + p.Targets.Count + " controls, toggle key " + VkNames.Name(p.ToggleHotkey));
        }

        private void RefreshControlList()
        {
            _controlList.Items.Clear();
            if (_profile == null) { return; }
            foreach (MapTarget t in _profile.Targets) { _controlList.Items.Add(t.Describe()); }
        }

        /// <summary>Panel the viewer is embedded into (diagnostics).</summary>
        public IntPtr VideoPanelHandle { get { return _videoPanel.Handle; } }

        /// <summary>Panel area the viewer should occupy (diagnostics).</summary>
        public Rectangle VideoBounds { get { return VideoArea(); } }

        /// <summary>Screen origin of the video panel's client area (diagnostics).</summary>
        public Point VideoOriginScreen() { return _videoPanel.PointToScreen(Point.Empty); }

        /// <summary>Diagnostic used by --layout: describes the laid-out regions.</summary>
        public string LayoutReport()
        {
            return "form client  : " + ClientSize.Width + " x " + ClientSize.Height + Environment.NewLine +
                   "video panel  : " + _videoPanel.Bounds.Width + " x " + _videoPanel.Bounds.Height +
                       " at " + _videoPanel.Bounds.X + "," + _videoPanel.Bounds.Y + Environment.NewLine +
                   "device box   : " + _deviceBox.Bounds + Environment.NewLine +
                   "profile box  : " + _profileBox.Bounds + Environment.NewLine +
                   "log box      : " + _logBox.Bounds + Environment.NewLine +
                   "control list : " + _controlList.Bounds + Environment.NewLine +
                   "status label : " + _statusLabel.Bounds + Environment.NewLine +
                   "compact bar  : " + (_compactBar == null ? "(none)" : _compactBar.Bounds.ToString()) + Environment.NewLine +
                   "profiles dir : " + KeyMapStore.ProfilesDirectory();
        }

        // ---- window modes, live screen control ---------------------------------

        /// <summary>Keep-awake and screen-off cannot coexist: the device wins the fight.</summary>
        private void AwakeToggled()
        {
            if (_awakeCheck.Checked && _screenOffCheck.Checked)
            {
                _screenOffCheck.Checked = false;
                Log("[ui] 'Phone screen off' cleared: keeping the device awake would force the panel back on");
            }
        }

        private void ScreenOffToggled()
        {
            if (_screenOffCheck.Checked && _awakeCheck.Checked)
            {
                _awakeCheck.Checked = false;
                Log("[ui] keep-awake cleared: stay-awake overrides a screen-off request on the device");
            }
            SetStatus(_screenOffCheck.Checked
                ? "panel will be switched off on Connect (use Screen off for now)"
                : "panel stays on");
        }

        /// <summary>
        /// Drives the engine's own screen-off/screen-on shortcut (MOD+o / MOD+Shift+o) by
        /// posting it into the viewer window, so the panel can be blanked while mirroring
        /// without reconnecting. The engine confirms it on stdout.
        /// </summary>
        private void SendScreenShortcut(bool turnOn)
        {
            IntPtr viewer = _engine == null ? IntPtr.Zero : _engine.WindowHandle();
            if (viewer == IntPtr.Zero) { SetStatus("connect first - screen shortcuts drive the running mirror"); return; }
            Native.PostShortcut(viewer, true, turnOn, (int)'O');
            Log(turnOn
                ? "[ui] asked the engine to turn the device panel ON"
                : "[ui] asked the engine to turn the device panel OFF (mirroring continues)");
            SetStatus(turnOn ? "turning the panel on" : "panel off - mirroring keeps working");
        }

        /// <summary>
        /// Phone-style Back / Home / Recents. Uses the engine's own shortcuts (MOD+b,
        /// MOD+h, MOD+s) posted straight into the viewer window, so it works whether the
        /// mirror is embedded or its own window, and does not depend on which window
        /// currently has focus. Focus is handed back to the mirror afterwards so the
        /// keyboard keeps reaching the device.
        /// </summary>
        private void SendNavShortcut(int vk, string label)
        {
            IntPtr viewer = _engine == null ? IntPtr.Zero : _engine.WindowHandle();
            if (viewer == IntPtr.Zero) { SetStatus("connect first - navigation drives the running mirror"); return; }
            Native.PostShortcut(viewer, true, false, vk);
            Native.ForceForeground(viewer);
            Log("[ui] sent " + label + " to the device");
            SetStatus(label + " sent");
        }

        private void ApplyTopmost()
        {
            if (_engine == null) { return; }
            _engine.Options.AlwaysOnTop = _topmostCheck.Checked;
            _engine.SetViewerTopmost(_topmostCheck.Checked);
            Log(_topmostCheck.Checked ? "[ui] mirror window is now always on top" : "[ui] always-on-top off");
        }

        /// <summary>
        /// Remembers whether minimising should pop the mirror into its own window. The choice
        /// lives in settings.json, so it survives a restart.
        /// </summary>
        private void PopOutOnMinimizeToggled()
        {
            _settings.PopOutOnMinimize = _popMinCheck.Checked;
            SettingsStore.Save(_settings);
            Log(_popMinCheck.Checked
                ? "[ui] minimising will pop the mirror out so the phone stays visible"
                : "[ui] minimising will keep the mirror with the window");
        }

        /// <summary>Saves the "hide keyboard" choice and tells the user when it will apply.</summary>
        private void HideKeyboardToggled()
        {
            _settings.HideKeyboard = _hideKbCheck.Checked;
            SettingsStore.Save(_settings);
            Log(_hideKbCheck.Checked
                ? "[ui] phone keyboard will stay hidden while typing (physical-keyboard mode)"
                : "[ui] phone keyboard may appear on the device while typing (applies on the next Connect)");
            if (_engine != null && _engine.Running && !_hideKbCheck.Checked) { RestoreSoftKeyboard(); }
        }

        /// <summary>
        /// Turns off the phone's own pop-up keyboard for this session. The engine already pretends
        /// the PC keyboard is a real keyboard; this also asks the phone to hide its pop-up keyboard
        /// for a real keyboard. We save the phone's old setting so we can put it back later.
        /// This runs in the background so the window does not freeze.
        /// </summary>
        private void ApplyHideKeyboard(string serial)
        {
            if (_adb == null || _adb.AdbPath.Length == 0 || serial.Length == 0) { return; }
            string target = serial;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                string original = _adb.GetShowImeWithHardKeyboard(target);
                _adb.ForceHideSoftKeyboard(target);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _hideKbSerial = target;
                        _showImeOriginal = original;
                        Log("[ui] phone on-screen keyboard hidden (physical-keyboard mode); it returns when the mirror stops");
                    });
                }
                catch { }
            });
        }

        /// <summary>Puts the phone's keyboard setting back to how we found it.</summary>
        private void RestoreSoftKeyboard()
        {
            string serial = _hideKbSerial;
            string original = _showImeOriginal;
            if (serial.Length == 0 || original == null || _adb == null) { return; }
            _hideKbSerial = "";
            _showImeOriginal = null;
            string target = serial;
            string value = original;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                _adb.RestoreShowImeWithHardKeyboard(target, value);
            });
        }

        private void ToggleCompact() { SetCompact(!_compact); }

        /// <summary>
        /// Compact view keeps only the mirror plus the toolbar buttons the user chose
        /// (Buttons...). The whole control panel and the side panel go away; Ctrl+M or
        /// the bar's Full view button brings them back.
        /// </summary>
        private void SetCompact(bool on)
        {
            if (on == _compact) { return; }
            _compact = on;

            if (on)
            {
                _preCompactClient = ClientSize;
                MinimumSize = new Size(220, 260);   // allow a narrow, phone-shaped window
            }
            if (_topPanel != null) { _topPanel.Visible = !on; }
            if (_sidePanel != null) { _sidePanel.Visible = !on; }
            if (_compactBar != null) { _compactBar.Visible = on; }
            if (_compactButton != null) { _compactButton.Text = on ? "Full view" : "Compact view"; }

            if (!on)
            {
                MinimumSize = new Size(940, 620);
                // The full toolbar needs its width back; widen only if compact view narrowed us.
                int restore = Math.Max(940, _preCompactClient.Width);
                if (ClientSize.Width < restore) { ClientSize = new Size(restore, ClientSize.Height); }
            }

            Log(on ? "[ui] compact view: only the chosen buttons remain (Ctrl+M brings the full view back)"
                   : "[ui] full view restored");
            RepositionEmbedded();
            if (on) { FitCompactWindowToDevice(); }
        }

        /// <summary>
        /// Compact view is about the phone and little else, so size the window to the
        /// device's own shape instead of leaving a wide letterbox around a portrait screen.
        /// The display size is read from the device on a worker thread (its live size can
        /// follow rotation, unlike the physical size), so the window never freezes on adb.
        /// </summary>
        private void FitCompactWindowToDevice()
        {
            if (!_compact || _engine == null || !_engine.Running || _adb == null) { return; }
            if (_adb.AdbPath.Length == 0) { return; }
            string serial = SelectedSerial();
            if (serial.Length == 0) { return; }
            System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                string size = _adb.DisplaySize(serial);
                try { BeginInvoke((MethodInvoker)delegate { ApplyDeviceFit(size); }); }
                catch { }
            });
        }

        /// <summary>Shapes the window to the device aspect (runs on the UI thread).</summary>
        private void ApplyDeviceFit(string size)
        {
            // Resizing from a callback must never be able to take the whole window down.
            try { ShapeWindowToDevice(size); }
            catch { }
        }

        private void ShapeWindowToDevice(string size)
        {
            if (!_compact) { return; }
            int sw = 0;
            int sh = 0;
            if (!ParseSize(size, out sw, out sh) || sw <= 0 || sh <= 0) { return; }

            if (WindowState == FormWindowState.Maximized) { WindowState = FormWindowState.Normal; }

            int barH = _compactBar != null && _compactBar.Visible ? _compactBar.Height : 0;
            int statusH = _statusLabel != null && _statusLabel.Visible ? _statusLabel.Height : 0;
            int chromeH = Height - ClientSize.Height;   // title bar + borders
            int chromeW = Width - ClientSize.Width;

            Rectangle work = Screen.FromControl(this).WorkingArea;

            int clientH = ClientSize.Height;
            int maxClientH = work.Height - chromeH - 8;
            if (clientH > maxClientH) { clientH = maxClientH; }

            int videoH = clientH - barH - statusH;
            if (videoH < 120) { videoH = 120; }
            int videoW = (int)Math.Round(videoH * ((double)sw / (double)sh));

            // Never narrower than the toolbar needs, and never wider than the screen allows.
            int clientW = Math.Max(videoW, CompactBarContentWidth() + 12);
            int maxClientW = work.Width - chromeW - 8;
            if (clientW > maxClientW) { clientW = maxClientW; }

            int x = Left;
            int y = Top;
            if (x + clientW + chromeW > work.Right) { x = Math.Max(work.Left, work.Right - clientW - chromeW); }
            if (y + clientH + chromeH > work.Bottom) { y = Math.Max(work.Top, work.Bottom - clientH - chromeH); }
            Location = new Point(x, y);
            ClientSize = new Size(clientW, clientH);
            Log("[ui] compact view shaped to the device screen (" + sw + "x" + sh + ")");
        }

        /// <summary>Right edge of the last compact-bar button (the strip's real width).</summary>
        private int CompactBarContentWidth()
        {
            if (_compactBar == null) { return 0; }
            int right = 0;
            foreach (Control c in _compactBar.Controls) { if (c.Right > right) { right = c.Right; } }
            return right;
        }

        private static bool ParseSize(string text, out int w, out int h)
        {
            w = 0;
            h = 0;
            if (string.IsNullOrEmpty(text)) { return false; }
            string[] parts = text.Split('x');
            if (parts.Length != 2) { return false; }
            return int.TryParse(parts[0], out w) && int.TryParse(parts[1], out h);
        }

        private void ToggleFullscreen()
        {
            if (_fullscreen) { LeaveFullscreen(); return; }
            _fullscreen = true;
            if (_topPanel != null) { _topPanel.Visible = false; }
            if (_sidePanel != null) { _sidePanel.Visible = false; }
            if (_compactBar != null) { _compactBar.Visible = false; }
            if (_statusLabel != null) { _statusLabel.Visible = false; }
            FormBorderStyle = FormBorderStyle.None;
            Bounds = Screen.FromControl(this).Bounds;
            Log("[ui] fullscreen - F11 or Esc comes back");
            RepositionEmbedded();
        }

        private void LeaveFullscreen()
        {
            if (!_fullscreen) { return; }
            _fullscreen = false;
            FormBorderStyle = FormBorderStyle.Sizable;
            if (_topPanel != null) { _topPanel.Visible = !_compact; }
            if (_sidePanel != null) { _sidePanel.Visible = !_compact; }
            if (_compactBar != null) { _compactBar.Visible = _compact; }
            if (_statusLabel != null) { _statusLabel.Visible = true; }
            Bounds = new Rectangle(Bounds.X + 40, Bounds.Y + 40, 1220, 780);
            Log("[ui] fullscreen left");
            RepositionEmbedded();
        }

        /// <summary>
        /// Moves the mirror between this window's panel and its own top-level window, so
        /// the phone screen can be watched while OpenMirror is minimised.
        /// </summary>
        private void PopOutMirror()
        {
            if (_engine == null || !_engine.Running) { SetStatus("connect first"); return; }
            if (_engine.Embedded)
            {
                _engine.Detach();
                if (_popButton != null) { _popButton.Text = "Dock mirror"; }
                SetStatus("mirror is its own window - OpenMirror can be minimised now");
            }
            else
            {
                StartEmbed();
                if (_popButton != null) { _popButton.Text = "Pop out mirror"; }
                SetStatus("mirror docked back into this window");
            }
            RebuildCompactBar();
        }

        /// <summary>
        /// An embedded mirror is a child window, so minimising would hide the phone too. When the
        /// "Pop out when minimised" option is on (default off), pop it out instead and dock it
        /// again when the window comes back.
        /// </summary>
        private void MinimizedEmbedded()
        {
            if (!_settings.PopOutOnMinimize) { return; }
            if (_engine == null || !_engine.Embedded) { return; }
            _engine.Detach();
            _reembedAfterRestore = true;
            Log("[ui] mirror popped out so it stays visible while this window is minimised");
            RebuildCompactBar();
        }

        private void RestoreEmbed()
        {
            if (!_reembedAfterRestore) { return; }
            _reembedAfterRestore = false;
            if (_engine != null && _engine.Running)
            {
                StartEmbed();
                Log("[ui] mirror docked back in");
            }
            RebuildCompactBar();
        }

        private void OpenWireless()
        {
            WirelessForm dialog = new WirelessForm(_adb,
                delegate { return SelectedSerial(); },
                Log,
                delegate
                {
                    // The dialog saves whichever wireless address worked; take it from there, because
                    // that is what the refresh loop reconnects to when the transport disappears.
                    _wirelessAddress = WirelessStore.LoadAddress();
                    RefreshDevices();
                });
            dialog.Show(this);
        }

        private void ApplyMapping()
        {
            if (_mapCheck.Checked)
            {
                if (_mapper == null)
                {
                    if (_profile == null) { Log("[mapper] no profile loaded"); return; }
                    _mapper = new KeyMapper(_profile, Log);
                    _mapper.WindowProvider = delegate { return _engine.WindowHandle(); };
                    _mapper.FocusProvider = delegate { return Handle; };
                    _mapper.Install();
                }
                _mapper.SetActive(true);
                SetStatus("key mapping on - F8 toggles");
            }
            else if (_mapper != null)
            {
                _mapper.SetActive(false);
                SetStatus("key mapping off");
            }
        }

        private void ApplyOverlay()
        {
            if (!_overlayCheck.Checked)
            {
                if (_overlay != null) { _overlay.Hide(); }
                return;
            }
            if (_overlay == null || _overlay.IsDisposed)
            {
                _overlay = new OverlayForm();
                _overlay.Owner = this;
                _overlay.Show();
            }
            _overlay.Attach(_engine, _profile);
            _overlay.Show();
            Log("[overlay] widgets shown over the mirror");
        }

        private void SaveProfile()
        {
            if (_profile == null) { return; }
            string safe = "";
            foreach (char c in _profile.Name) { safe += char.IsLetterOrDigit(c) ? c.ToString() : "-"; }
            if (safe.Length == 0) { safe = "profile"; }
            string path = Path.Combine(KeyMapStore.ProfilesDirectory(), safe + ".json");
            KeyMapStore.Save(_profile, path);
            Log("[mapper] saved " + path);
            SetStatus("profile saved");
        }

        private void ResetProfile()
        {
            _profile = KeyMapStore.DefaultProfile();
            bool present = false;
            foreach (object item in _profileBox.Items)
            {
                KeyProfile existing = item as KeyProfile;
                if (existing != null && existing.Name == _profile.Name) { present = true; }
            }
            if (!present) { _profileBox.Items.Add(_profile); }
            _profileBox.SelectedItem = _profile;
            if (_mapper != null) { _mapper.Profile = _profile; }
            RefreshControlList();
            Log("[mapper] default profile restored (use Save profile to persist)");
        }
    }
}
