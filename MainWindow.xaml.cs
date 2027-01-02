using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using FromCam.Core;
using FromCam.Input;
using FromCam.Memory;
using FromCam.Services;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using MessageBox = System.Windows.MessageBox;
using TextBox = System.Windows.Controls.TextBox;

namespace FromCam;

public partial class MainWindow : Window
{
    private static readonly SolidColorBrush StatusGreen = Freeze(Color.FromRgb(61, 190, 90));
    private static readonly SolidColorBrush StatusYellow = Freeze(Color.FromRgb(230, 179, 51));
    private static readonly SolidColorBrush StatusRed = Freeze(Color.FromRgb(217, 83, 79));
    private static readonly SolidColorBrush TabActiveBg = Freeze(Color.FromRgb(18, 22, 30));
    private static readonly SolidColorBrush TabInactiveBg = Freeze(Color.FromRgb(12, 14, 19));
    private static readonly SolidColorBrush BindCardBg = Freeze(Color.FromRgb(14, 17, 24));
    private static readonly SolidColorBrush PillInactiveBg = Freeze(Color.FromRgb(13, 16, 22));
    private static readonly SolidColorBrush PillActiveBg = Freeze(Color.FromRgb(21, 26, 37));

    private enum SectionTab { Camera, Enemy, Player, Visuals, Hotkeys }

    private static SolidColorBrush Freeze(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    private readonly CameraEngine _engine = new();
    private readonly GlobalHotkeyManager _hotkeys = new();
    private readonly DispatcherTimer _pollTimer;
    private readonly DispatcherTimer _configSaveTimer;
    private bool _isUpdatingSliders = true;
    private SectionTab _activeSection = SectionTab.Camera;
    private string _activeHotkeyCategory = "CAMERA";
    private double _hotkeysScrollOffset;
    private bool _isDraggingHotkeysThumb;
    private double _thumbDragStartY;
    private double _thumbDragStartOffset;
    private string? _tempStatusText;
    private long _tempStatusUntilTicks;

    private void ShowTempStatus(string msg, int durationMs = 3000)
    {
        _tempStatusText = msg;
        _tempStatusUntilTicks = Environment.TickCount + durationMs;
        SetText(StatusText, msg);
    }
    private readonly Dictionary<string, TextBox> _hotkeyBoxes = new();
    private readonly List<(string Group, string Id, string Label, Action? Callback, Func<GameSettings, int> GetVk, Action<GameSettings, int> SetVk, Func<bool>? IsSupported)> _hotkeyDefs = new();

    [DllImport("user32.dll")] private static extern bool ClipCursor(IntPtr lpRect);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

    public MainWindow()
    {
        InitializeComponent();
        App.ActiveEngine = _engine;
        TryRollLogoEasterEgg();

        var cfg = AppConfig.Current;
        if (!double.IsNaN(cfg.WindowLeft) && !double.IsNaN(cfg.WindowTop) &&
            !double.IsInfinity(cfg.WindowLeft) && !double.IsInfinity(cfg.WindowTop))
        {
            double vl = SystemParameters.VirtualScreenLeft;
            double vt = SystemParameters.VirtualScreenTop;
            double vw = SystemParameters.VirtualScreenWidth;
            double vh = SystemParameters.VirtualScreenHeight;
            if (cfg.WindowLeft >= vl - 100 && cfg.WindowLeft <= vl + vw - 80 &&
                cfg.WindowTop >= vt && cfg.WindowTop <= vt + vh - 60)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = cfg.WindowLeft;
                Top = cfg.WindowTop;
            }
        }
        Topmost = cfg.AlwaysOnTop;
        AlwaysOnTopCheck.IsChecked = cfg.AlwaysOnTop;
        SkipIntroCheck.IsChecked = cfg.SkipIntroLogos;
        AutoUpdateCheck.IsChecked = cfg.AutoCheckUpdates;
        HotkeysRequireFocusCheck.IsChecked = cfg.HotkeysRequireGameFocus;
        BlockGameHotkeyInputsCheck.IsChecked = cfg.BlockGameHotkeyInputs;
        VersionText.Text = UpdateService.CurrentVersionDisplay;
        Loaded += (_, _) => _ = CheckForUpdatesIfEnabledAsync();

        InitHotkeyDefinitionsAndUi();
        SyncSlidersFromConfig();
        RefreshHotkeyBoxes();

        var initialProfile = GameProfile.All.FirstOrDefault(p => p.Id == cfg.SelectedGameId)
            ?? GameProfile.EldenRing;
        ApplyGameSelection(initialProfile);

        _engine.StateChanged += () => Dispatcher.BeginInvoke(RefreshUiState);

        foreach (var (_, id, _, cb, getVk, _, _) in _hotkeyDefs)
        {
            if (cb == null) continue;
            var getter = getVk;
            Action action = cb;
            _hotkeys.Register(id, () => getter(AppConfig.Current.ActiveGame), action);
        }
        _hotkeys.RegisterCtrlChord(0x76, ToggleSearchOverlay); // Ctrl + F7
        _hotkeys.CanTriggerHotkey = () => !AppConfig.Current.HotkeysRequireGameFocus || _engine.IsGameForeground();
        _hotkeys.ShouldSwallowKey = _ =>
            (AppConfig.Current.BlockGameHotkeyInputs || _engine.ActiveProfile.IsDesPortEngine) &&
            _engine.IsGameForeground();
        _hotkeys.Start();

        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _pollTimer.Tick += PollTimer_Tick;
        _pollTimer.Start();

        _configSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _configSaveTimer.Tick += (_, _) =>
        {
            _configSaveTimer.Stop();
            AppConfig.Current.Save();
        };

        LocationChanged += (_, _) =>
        {
            if (!IsLoaded || WindowState != WindowState.Normal) return;
            if (double.IsNaN(Left) || double.IsNaN(Top) || double.IsInfinity(Left) || double.IsInfinity(Top)) return;
            AppConfig.Current.WindowLeft = Left;
            AppConfig.Current.WindowTop = Top;
            _configSaveTimer.Stop();
            _configSaveTimer.Start();
        };

        Closing += (_, _) =>
        {
            _pollTimer.Stop();
            var b = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            if (!double.IsNaN(b.Left) && !double.IsNaN(b.Top) && !double.IsInfinity(b.Left) && !double.IsInfinity(b.Top))
            {
                AppConfig.Current.WindowLeft = b.Left;
                AppConfig.Current.WindowTop = b.Top;
            }
            if (_configSaveTimer.IsEnabled)
                _configSaveTimer.Stop();
            AppConfig.Current.Save();
            _hotkeys.Dispose();
            _engine.Dispose();
        };

        Activated += (_, _) => ClipCursor(IntPtr.Zero);
        PreviewMouseDown += MainWindow_PreviewMouseDown;

        _isUpdatingSliders = false;
        Loaded += (_, _) => ApplyLanguage();
        SekiroTabBtn.SizeChanged += (_, _) => RefreshUiState();
        RefreshUiState();
    }

    private int _langPopupClosedTick;
    private bool _nonSteamExpanded;

    private void NonSteamToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        _nonSteamExpanded = !_nonSteamExpanded;
        UpdateNonSteamDrawer();
    }

    private void UpdateNonSteamDrawer()
    {
        NonSteamGamesRow.Visibility = _nonSteamExpanded ? Visibility.Visible : Visibility.Collapsed;
        if (NonSteamChevronRotate != null)
            NonSteamChevronRotate.Angle = _nonSteamExpanded ? 180 : 0;
    }

    private void LangMenuBtn_Click(object sender, RoutedEventArgs e)
    {
        if (LangPopup.IsOpen)
        {
            LangPopup.IsOpen = false;
            return;
        }
        if (unchecked(Environment.TickCount - _langPopupClosedTick) < 160)
            return;
        LangPopup.IsOpen = true;
    }

    private void LangPopup_Opened(object? sender, EventArgs e)
    {
        if (LangChevronRotate != null) LangChevronRotate.Angle = 180;
    }

    private void LangPopup_Closed(object? sender, EventArgs e)
    {
        _langPopupClosedTick = Environment.TickCount;
        if (LangChevronRotate != null) LangChevronRotate.Angle = 0;
    }

    private void SelectLangEn_Click(object sender, RoutedEventArgs e)
    {
        LangPopup.IsOpen = false;
        if (AppConfig.Current.Language == "en") return;
        AppConfig.Current.Language = "en";
        AppConfig.Current.Save();
        ApplyLanguage();
    }

    private void SelectLangRu_Click(object sender, RoutedEventArgs e)
    {
        LangPopup.IsOpen = false;
        if (AppConfig.Current.Language == "ru") return;
        AppConfig.Current.Language = "ru";
        AppConfig.Current.Save();
        ApplyLanguage();
    }

    private void SelectLangUk_Click(object sender, RoutedEventArgs e)
    {
        LangPopup.IsOpen = false;
        if (AppConfig.Current.Language == "uk") return;
        AppConfig.Current.Language = "uk";
        AppConfig.Current.Save();
        ApplyLanguage();
    }

    private void ApplyLanguage()
    {
        UpdateLanguageButtonStyling();
        Loc.ApplyToTree(this);
        RebuildResistGrid();
        RebuildHotkeysList();
        RefreshUiState();
    }

    private void UpdateLanguageButtonStyling()
    {
        if (LangEnBtn == null || LangRuBtn == null || LangUkBtn == null) return;
        var accentBrush = (Brush)System.Windows.Application.Current.Resources["AccentBrush"];
        var textBrush = (Brush)FindResource("TextBrush");
        var mutedBrush = (Brush)FindResource("MutedBrush");

        void StyleLang(System.Windows.Controls.Button btn, bool active)
        {
            btn.BorderThickness = new Thickness(active ? 1 : 0);
            btn.BorderBrush = active ? accentBrush : System.Windows.Media.Brushes.Transparent;
            btn.Background = active ? PillActiveBg : System.Windows.Media.Brushes.Transparent;
            btn.Foreground = active ? textBrush : mutedBrush;
        }

        bool isRu = Loc.IsRu;
        bool isUk = Loc.IsUk;
        if (LangCurrentText != null)
            LangCurrentText.Text = isRu ? "RU" : isUk ? "UA" : "EN";
        StyleLang(LangEnBtn, !isRu && !isUk);
        StyleLang(LangRuBtn, isRu);
        StyleLang(LangUkBtn, isUk);
    }

    private void MainWindow_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        ReleaseGameCursorAndFocus();

        // Clicking anywhere outside an active TextBox validates, clamps and commits its value immediately
        if (Keyboard.FocusedElement is TextBox focusedTb && !focusedTb.IsMouseOver)
        {
            if (focusedTb.Tag is "FreeCamSpeed" or "NoclipSpeed" or "LookSens" or "GameSpeed" or "Fov" or "TargetSpeed" or "PlayerDamage")
                NumericBox_Commit(focusedTb, new RoutedEventArgs());

            Keyboard.ClearFocus();
            FocusManager.SetFocusedElement(this, null);
        }
    }

    private void ReleaseGameCursorAndFocus()
    {
        ClipCursor(IntPtr.Zero);
        if (IsActive) return;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        var fg = GetForegroundWindow();
        if (fg != IntPtr.Zero && fg != hwnd)
        {
            uint fgThread = GetWindowThreadProcessId(fg, out _);
            uint curThread = GetCurrentThreadId();
            if (fgThread != curThread)
            {
                AttachThreadInput(curThread, fgThread, true);
                SetForegroundWindow(hwnd);
                AttachThreadInput(curThread, fgThread, false);
            }
            else
            {
                SetForegroundWindow(hwnd);
            }
        }
        Activate();
    }

    private void PollTimer_Tick(object? sender, EventArgs e)
    {
        if (!_engine.IsAttached)
            _engine.TryAttachAndScan();

        _engine.TickSafetyCheck();
        RefreshUiState();
    }

    private void ApplyGameSelection(GameProfile profile)
    {
        _engine.SelectProfile(profile);
        AppConfig.Current.SelectedGameId = profile.Id;
        AppConfig.Current.Save();

        var accentColor = (Color)ColorConverter.ConvertFromString(profile.AccentHex);
        var accentBrush = Freeze(accentColor);
        var borderBrush = (Brush)FindResource("BorderBrush");
        System.Windows.Application.Current.Resources["AccentBrush"] = accentBrush;

        var textBrush = (Brush)FindResource("TextBrush");
        var mutedBrush = (Brush)FindResource("MutedBrush");

        void StyleTab(System.Windows.Controls.Button btn, bool active)
        {
            btn.BorderBrush = active ? accentBrush : borderBrush;
            btn.Background = active ? TabActiveBg : TabInactiveBg;
            btn.Foreground = active ? textBrush : mutedBrush;
        }

        StyleTab(EldenRingTabBtn, profile.Id == GameProfile.EldenRing.Id);
        StyleTab(NightreignTabBtn, profile.Id == GameProfile.Nightreign.Id);
        StyleTab(DsrTabBtn, profile.Id == GameProfile.DarkSoulsRemastered.Id);
        StyleTab(Ds2TabBtn, profile.Id == GameProfile.DarkSouls2Sotfs.Id);
        StyleTab(Ds3TabBtn, profile.Id == GameProfile.DarkSouls3.Id);
        StyleTab(SekiroTabBtn, profile.Id == GameProfile.Sekiro.Id);
        bool isNonSteam = profile.Id == GameProfile.Bloodborne.Id || profile.Id == GameProfile.DemonsSouls.Id;
        var nonSteamBrush = isNonSteam ? (Brush)FindResource("AccentBrush") : (Brush)FindResource("MutedBrush");
        NonSteamToggleText.Foreground = nonSteamBrush;
        NonSteamChevron.Stroke = nonSteamBrush;
        StyleTab(BloodborneTabBtn, profile.Id == GameProfile.Bloodborne.Id);
        StyleTab(DemonsSoulsTabBtn, profile.Id == GameProfile.DemonsSouls.Id);
        UpdateSectionTabStyling();
        UpdateCamSubTabStyling();
        UpdateEnemySubTabStyling();
        UpdateLanguageButtonStyling();
        UpdateHotkeyScopeAndCategoryStyling();

        SyncSlidersFromConfig();
        RebuildHotkeysList();
        RebuildResistGrid();
        RefreshUiState();
    }

    private void RefreshUiState()
    {
        bool loaded = _engine.IsGameLoaded;
        bool attached = _engine.IsAttached;

        StatusDot.Fill = loaded ? StatusGreen : attached ? StatusYellow : StatusRed;

        bool isBb = _engine.ActiveProfile.IsBbPortEngine;
        bool isDes = _engine.ActiveProfile.IsDesPortEngine;
        bool isNonSteam = isBb || isDes;
        string waitName = isBb ? "Bloodborne" : isDes ? "Demon's Souls" : _engine.ActiveProfile.DisplayName;
        string defaultStatus = loaded
            ? Loc.T("Attached — In-Game")
            : attached
                ? Loc.T("Attached — Menu / Loading")
                : _engine.IsUnsupportedVersion
                    ? Loc.T("This game version is not supported")
                    : _engine.IsAttachAccessDenied
                        ? Loc.T("Access denied — run MeoTool as Administrator")
                        : (Loc.IsRu
                            ? $"Ожидание {waitName}..."
                            : Loc.IsUk
                                ? $"Очікування {waitName}..."
                                : $"Waiting for {waitName}...");
        if (_tempStatusText != null && (Environment.TickCount - _tempStatusUntilTicks) < 0)
            SetText(StatusText, _tempStatusText);
        else
        {
            _tempStatusText = null;
            SetText(StatusText, defaultStatus);
        }

        SetText(GamepadText, _engine.IsGamepadConnected
            ? Loc.T("KB + Mouse + Gamepad")
            : Loc.T("KB + Mouse (Controller Ready)"));

        LaunchGameBtn.IsEnabled = !attached;
        bool isOfflineLaunch = !isNonSteam && _engine.ActiveProfile.Id != GameProfile.Sekiro.Id;
        string launchLabel = Loc.T(isOfflineLaunch ? "Launch Game (Offline)" : "Launch Game");
        if (!Equals(LaunchGameBtn.Content, launchLabel)) LaunchGameBtn.Content = launchLabel;
        if (isOfflineLaunch && SekiroTabBtn.ActualWidth > 0)
        {
            if (double.IsNaN(LaunchGameBtn.Width) || Math.Abs(LaunchGameBtn.Width - SekiroTabBtn.ActualWidth) > 0.5)
                LaunchGameBtn.Width = SekiroTabBtn.ActualWidth;
            if (double.IsNaN(LaunchGameBtn.Height) || Math.Abs(LaunchGameBtn.Height - SekiroTabBtn.ActualHeight) > 0.5)
                LaunchGameBtn.Height = SekiroTabBtn.ActualHeight;
            var wantPad = new Thickness(2, 0, 2, 0);
            if (LaunchGameBtn.Padding != wantPad) LaunchGameBtn.Padding = wantPad;
        }
        else if (!isOfflineLaunch)
        {
            if (!double.IsNaN(LaunchGameBtn.Width)) LaunchGameBtn.Width = double.NaN;
            if (!double.IsNaN(LaunchGameBtn.Height)) LaunchGameBtn.Height = double.NaN;
            var wantPad = new Thickness(10, 5, 10, 5);
            if (LaunchGameBtn.Padding != wantPad) LaunchGameBtn.Padding = wantPad;
        }
        BbInfoBadge.Visibility = isNonSteam ? Visibility.Visible : Visibility.Collapsed;
        BbBrowseFolderBtn.Visibility = isNonSteam ? Visibility.Visible : Visibility.Collapsed;
        BbLauncherBtn.Visibility = isNonSteam ? Visibility.Visible : Visibility.Collapsed;
        if (isNonSteam)
        {
            string infoTip = Loc.T(isDes
                ? "Demon's Souls (Regaliant) runs via regaliant.exe (not Steam). Click 'Folder' to select the folder with regaliant.exe / regaliant-launcher.exe. 'Launch Game' starts the game directly; 'Launcher' opens Regaliant settings. MeoTool automatically attaches to regaliant.exe even if the game was launched before MeoTool."
                : "Bloodborne (Supermedo) runs via bbport-windows (not Steam). Click the folder button to select the folder with Bloodborne.exe / Play Bloodborne.exe. 'Launch Game' starts Play Bloodborne.exe directly; 'Launcher' opens SuperMedo settings. MeoTool automatically attaches to bb-probe.exe even if the game was launched before MeoTool.");
            if (!Equals(BbInfoBadge.ToolTip, infoTip)) BbInfoBadge.ToolTip = infoTip;
            string folderTip = Loc.T(isDes
                ? "Select the Regaliant folder (regaliant.exe)."
                : "Select the SuperMedo launcher folder (bbport-windows).");
            if (!Equals(BbBrowseFolderBtn.ToolTip, folderTip)) BbBrowseFolderBtn.ToolTip = folderTip;
            string launcherTip = Loc.T(isDes
                ? "Open Regaliant Launcher (regaliant-launcher.exe) to configure graphics, patches, or updates."
                : "Open SuperMedo Launcher (Bloodborne.exe) to configure graphics, DLSS/FSR, or mods.");
            if (!Equals(BbLauncherBtn.ToolTip, launcherTip)) BbLauncherBtn.ToolTip = launcherTip;
        }

        EnemyTabBtn.Visibility = _engine.SupportsEnemyTab ? Visibility.Visible : Visibility.Collapsed;
        var wantEnemyCol = _engine.SupportsEnemyTab ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        if (EnemyTabCol.Width != wantEnemyCol) EnemyTabCol.Width = wantEnemyCol;
        VisualsTabBtn.Visibility = _engine.SupportsVisualsTab ? Visibility.Visible : Visibility.Collapsed;
        var wantVisCol = _engine.SupportsVisualsTab ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        if (VisualsTabCol.Width != wantVisCol) VisualsTabCol.Width = wantVisCol;
        if ((_activeSection == SectionTab.Enemy && !_engine.SupportsEnemyTab) ||
            (_activeSection == SectionTab.Visuals && !_engine.SupportsVisualsTab))
        {
            _activeSection = SectionTab.Camera;
            UpdateSectionTabStyling();
        }

        FreeCamCheck.IsEnabled = loaded;
        AllowMoveCheck.IsEnabled = loaded;
        CamFollowPlayerCheck.IsEnabled = loaded;
        CamLockAngleCheck.IsEnabled = loaded;
        CamLookAtTargetCheck.Visibility = _engine.SupportsFreeCamTargetLock ? Visibility.Visible : Visibility.Collapsed;
        CamLookAtTargetCheck.IsEnabled = loaded && _engine.SupportsFreeCamTargetLock;
        NoclipCheck.IsEnabled = loaded;
        FreezeWorldCheck.IsEnabled = loaded;
        GameSpeedCheck.IsEnabled = loaded;
        GodModeCheck.IsEnabled = loaded;
        NoHitCheck.IsEnabled = loaded;
        OneHitKillCheck.Visibility = _engine.SupportsOneHitKill ? Visibility.Visible : Visibility.Collapsed;
        OneHitKillCheck.IsEnabled = loaded && _engine.SupportsOneHitKill;
        PlayerCombatStatsSection.Visibility = (_engine.SupportsPlayerDamageMult || _engine.SupportsPlayerStats)
            ? Visibility.Visible : Visibility.Collapsed;
        var dmgVis = _engine.SupportsPlayerDamageMult ? Visibility.Visible : Visibility.Collapsed;
        PlayerDamageLabel.Visibility = dmgVis;
        PlayerDamageSlider.Visibility = dmgVis;
        PlayerDamageBox.Visibility = dmgVis;
        ResetPlayerDamageBtn.Visibility = dmgVis;
        PlayerDamageSlider.IsEnabled = loaded && _engine.SupportsPlayerDamageMult;
        PlayerDamageBox.IsEnabled = loaded && _engine.SupportsPlayerDamageMult;
        ResetPlayerDamageBtn.IsEnabled = loaded && _engine.SupportsPlayerDamageMult;
        var hpVis = _engine.SupportsPlayerStats ? Visibility.Visible : Visibility.Collapsed;
        PlayerHpLabel.Visibility = hpVis;
        PlayerHpSlider.Visibility = hpVis;
        PlayerHpBox.Visibility = hpVis;
        ResetPlayerHpBtn.Visibility = hpVis;
        PlayerHpSlider.IsEnabled = loaded && _engine.SupportsPlayerStats;
        PlayerHpBox.IsEnabled = loaded && _engine.SupportsPlayerStats;
        ResetPlayerHpBtn.IsEnabled = loaded && _engine.SupportsPlayerStats;
        if (loaded && _engine.SupportsPlayerStats && !PlayerHpBox.IsFocused && !PlayerHpSlider.IsMouseCaptureWithin)
        {
            var hpInfo = _engine.GetPlayerHpInfo();
            if (hpInfo != null)
            {
                int pct = Math.Max(1, Math.Min(100, (int)Math.Round(hpInfo.Value.Hp * 100.0 / hpInfo.Value.MaxHp)));
                _isUpdatingPlayerHp = true;
                try
                {
                    PlayerHpSlider.Value = pct;
                    PlayerHpBox.Text = $"{pct}%";
                }
                finally { _isUpdatingPlayerHp = false; }
            }
        }
        InvisibleCheck.Visibility = _engine.SupportsInvisible ? Visibility.Visible : Visibility.Collapsed;
        InvisibleCheck.IsEnabled = loaded && _engine.SupportsInvisible;
        WarpAnywhereCheck.Visibility = _engine.SupportsWarpAnywhere ? Visibility.Visible : Visibility.Collapsed;
        WarpAnywhereCheck.IsEnabled = loaded && _engine.SupportsWarpAnywhere;
        UnlockBonfiresCheck.Visibility = _engine.SupportsUnlockBonfires ? Visibility.Visible : Visibility.Collapsed;
        UnlockBonfiresCheck.IsEnabled = loaded && _engine.SupportsUnlockBonfires;
        bool isEr = _engine.ActiveProfile.Id == GameProfile.EldenRing.Id;
        bool isSekiro = _engine.ActiveProfile.Id == GameProfile.Sekiro.Id;
        string unlockLabel = Loc.T(isEr ? "Unlock All Graces" : (isSekiro ? "Unlock All Idols" : (isBb ? "Unlock All Lamps" : "Unlock All Bonfires")));
        if (!Equals(UnlockBonfiresCheck.Content, unlockLabel))
            UnlockBonfiresCheck.Content = unlockLabel;
        string unlockTip = Loc.T(isEr
            ? "Temporarily unlocks all Sites of Grace (including Shadow of the Erdtree DLC) for fast travel; uncheck to restore."
            : (isSekiro
                ? "Temporarily unlocks all Sculptor's Idols for fast travel; uncheck to restore your original idol states."
                : (isBb
                    ? "Temporarily unlocks all Lamps (including The Old Hunters DLC) at the Hunter's Dream headstones; uncheck to restore."
                    : "Temporarily unlocks Lordvessel warp and all warpable bonfires; uncheck to restore your original bonfire states.")));
        if (!Equals(UnlockBonfiresCheck.ToolTip, unlockTip))
            UnlockBonfiresCheck.ToolTip = unlockTip;
        InstantBossFightCheck.Visibility = _engine.SupportsInstantBossFight ? Visibility.Visible : Visibility.Collapsed;
        InstantBossFightCheck.IsEnabled = loaded && _engine.SupportsInstantBossFight;
        UnlockEverdarksCheck.Visibility = _engine.SupportsUnlockEverdarks ? Visibility.Visible : Visibility.Collapsed;
        UnlockEverdarksCheck.IsEnabled = loaded && _engine.SupportsUnlockEverdarks;
        UnlimitedAbilitiesCheck.Visibility = _engine.SupportsUnlimitedAbilities ? Visibility.Visible : Visibility.Collapsed;
        UnlimitedAbilitiesCheck.IsEnabled = loaded && _engine.SupportsUnlimitedAbilities;
        ReturnRoundtableBtn.Visibility = _engine.SupportsInstantBossFight ? Visibility.Visible : Visibility.Collapsed;
        ReturnRoundtableBtn.IsEnabled = loaded && _engine.SupportsInstantBossFight;
        WarpLastBonfireBtn.Visibility = _engine.SupportsBonfireWarp ? Visibility.Visible : Visibility.Collapsed;
        WarpLastBonfireBtn.IsEnabled = loaded && _engine.SupportsBonfireWarp;
        RestoreHumanFormBtn.Visibility = _engine.SupportsRestoreHumanForm ? Visibility.Visible : Visibility.Collapsed;
        RestoreHumanFormBtn.IsEnabled = loaded && _engine.SupportsRestoreHumanForm;
        string warpLabel = Loc.T(isEr ? "Warp to Last Grace" : (isSekiro ? "Warp to Last Idol" : (isBb ? "Warp to Last Lamp" : "Warp to Last Bonfire")));
        if (!Equals(WarpLastBonfireBtn.Content, warpLabel))
            WarpLastBonfireBtn.Content = warpLabel;
        IncludeStatsCheck.Visibility = _engine.SupportsPlayerStats ? Visibility.Visible : Visibility.Collapsed;
        IncludeStatsCheck.IsEnabled = loaded && _engine.SupportsPlayerStats;
        SavePos1Btn.IsEnabled = loaded;
        SavePos2Btn.IsEnabled = loaded;
        var pos1 = _engine.GetSavedPosition(0);
        var pos2 = _engine.GetSavedPosition(1);
        RestorePos1Btn.IsEnabled = loaded && pos1 != null;
        RestorePos2Btn.IsEnabled = loaded && pos2 != null;
        string pos1Tip = pos1 == null
            ? Loc.T("No position saved in Slot 1 yet.")
            : (pos1.Hp.HasValue
                ? $"X: {pos1.Position.X:0.0}  Y: {pos1.Position.Y:0.0}  Z: {pos1.Position.Z:0.0}  |  HP: {pos1.Hp.Value}"
                : $"X: {pos1.Position.X:0.0}  Y: {pos1.Position.Y:0.0}  Z: {pos1.Position.Z:0.0}");
        if (!Equals(RestorePos1Btn.ToolTip, pos1Tip)) RestorePos1Btn.ToolTip = pos1Tip;
        string pos2Tip = pos2 == null
            ? Loc.T("No position saved in Slot 2 yet.")
            : (pos2.Hp.HasValue
                ? $"X: {pos2.Position.X:0.0}  Y: {pos2.Position.Y:0.0}  Z: {pos2.Position.Z:0.0}  |  HP: {pos2.Hp.Value}"
                : $"X: {pos2.Position.X:0.0}  Y: {pos2.Position.Y:0.0}  Z: {pos2.Position.Z:0.0}");
        if (!Equals(RestorePos2Btn.ToolTip, pos2Tip)) RestorePos2Btn.ToolTip = pos2Tip;
        string warpTip = Loc.T(isEr
            ? "Teleports to the last rested Site of Grace and reloads the area."
            : (isSekiro
                ? "Teleports to the last rested Sculptor's Idol and reloads the area."
                : (isBb
                    ? "Teleports to the last rested lamp and reloads the area."
                    : "Teleports to the last rested bonfire and reloads the area.")));
        if (!Equals(WarpLastBonfireBtn.ToolTip, warpTip))
            WarpLastBonfireBtn.ToolTip = warpTip;
        DisableDoubleClickCheck.Visibility = _engine.SupportsDisableDoubleClick ? Visibility.Visible : Visibility.Collapsed;
        DisableDoubleClickCheck.IsEnabled = _engine.SupportsDisableDoubleClick;
        DisableDoubleClickCheck.IsChecked = _engine.IsDisableDoubleClickEnabled;
        SkipIntroCheck.Visibility = (_engine.SupportsFasterMenu || _engine.ActiveProfile.IsBbPortEngine || _engine.ActiveProfile.IsDesPortEngine) ? Visibility.Collapsed : Visibility.Visible;
        FasterMenuCheck.Visibility = _engine.SupportsFasterMenu ? Visibility.Visible : Visibility.Collapsed;
        FasterMenuCheck.IsChecked = _engine.IsFasterMenuEnabled;
        BorderlessWindowCheck.Visibility = _engine.SupportsBorderlessWindow ? Visibility.Visible : Visibility.Collapsed;
        BorderlessWindowCheck.IsChecked = _engine.IsBorderlessWindowEnabled;
        DisableCamAutoRotateCheck.Visibility = _engine.SupportsDisableCamAutoRotate ? Visibility.Visible : Visibility.Collapsed;
        DisableCamAutoRotateCheck.IsEnabled = _engine.SupportsDisableCamAutoRotate;
        DisableCamAutoRotateCheck.IsChecked = _engine.IsDisableCamAutoRotateEnabled;
        bool swapAutoRot = _engine.SupportsDisableCamAutoRotate && !isDes;
        var slot1 = swapAutoRot ? DisableCamAutoRotateCheck : UnlimitedRotCheck;
        var slot3 = swapAutoRot ? UnlimitedRotCheck : DisableCamAutoRotateCheck;
        if (CameraModesPanel.Children[1] != slot1)
        {
            CameraModesPanel.Children.Remove(UnlimitedRotCheck);
            CameraModesPanel.Children.Remove(DisableCamAutoRotateCheck);
            CameraModesPanel.Children.Insert(1, slot1);
            CameraModesPanel.Children.Add(slot3);
        }
        bool hasDebugOverlays = _engine.SupportsHitboxes || _engine.SupportsRagdoll || _engine.SupportsCollision || _engine.SupportsGeometry;
        DebugOverlaysSection.Visibility = hasDebugOverlays ? Visibility.Visible : Visibility.Collapsed;
        var wantHideWorldBrush = hasDebugOverlays
            ? (Brush)FindResource("MutedBrush")
            : (Brush)System.Windows.Application.Current.Resources["AccentBrush"];
        if (!ReferenceEquals(HideWorldHeader.Foreground, wantHideWorldBrush))
            HideWorldHeader.Foreground = wantHideWorldBrush;
        double wantHideWorldSize = hasDebugOverlays ? 10 : 11;
        if (HideWorldHeader.FontSize != wantHideWorldSize)
            HideWorldHeader.FontSize = wantHideWorldSize;
        var wantHideWorldMargin = new Thickness(0, 0, 0, hasDebugOverlays ? 6 : 10);
        if (HideWorldHeader.Margin != wantHideWorldMargin)
            HideWorldHeader.Margin = wantHideWorldMargin;
        DrawHitboxesCheck.Visibility = _engine.SupportsHitboxes ? Visibility.Visible : Visibility.Collapsed;
        DrawHitboxesCheck.IsEnabled = loaded && _engine.SupportsHitboxes;
        DrawRagdollCheck.IsEnabled = loaded && _engine.SupportsRagdoll;
        DrawCollisionCheck.Visibility = _engine.SupportsCollision ? Visibility.Visible : Visibility.Collapsed;
        DrawCollisionCheck.IsEnabled = loaded && _engine.SupportsCollision;
        DrawGeometryCheck.Visibility = _engine.SupportsGeometry ? Visibility.Visible : Visibility.Collapsed;
        DrawGeometryCheck.IsEnabled = loaded && _engine.SupportsGeometry;
        bool isDsr = _engine.ActiveProfile.Id == GameProfile.DarkSoulsRemastered.Id;
        string ragdollLabel = Loc.T(isBb ? "Show Capsules" : (isDsr ? "Player Capsule" : "Show Ragdoll"));
        if (!Equals(DrawRagdollCheck.Content, ragdollLabel))
            DrawRagdollCheck.Content = ragdollLabel;
        string ragdollTip = Loc.T(isBb
            ? "Renders approximate 3D collision capsules for the player and nearby enemies via an overlay."
            : (isDsr
                ? "Renders the player's collision capsule in DS: Remastered."
                : "Renders character and enemy ragdoll / hurtbox capsules."));
        if (!Equals(DrawRagdollCheck.ToolTip, ragdollTip))
            DrawRagdollCheck.ToolTip = ragdollTip;
        HideMapCheck.Visibility = _engine.SupportsHideMap ? Visibility.Visible : Visibility.Collapsed;
        HideMapCheck.IsEnabled = loaded && _engine.SupportsHideMap;
        HideCharactersCheck.IsEnabled = loaded && _engine.SupportsGroupMask;
        HideSfxCheck.IsEnabled = loaded && _engine.SupportsHideSfx;
        HideObjectsCheck.Visibility = _engine.SupportsHideObjects ? Visibility.Visible : Visibility.Collapsed;
        HideObjectsCheck.IsEnabled = loaded && _engine.SupportsHideObjects;
        HideGrassCheck.Visibility = _engine.SupportsHideGrass ? Visibility.Visible : Visibility.Collapsed;
        HideGrassCheck.IsEnabled = loaded && _engine.SupportsHideGrass;
        HideExtraObjectsCheck.Visibility = _engine.SupportsHideExtraObjects ? Visibility.Visible : Visibility.Collapsed;
        HideExtraObjectsCheck.IsEnabled = loaded && _engine.SupportsHideExtraObjects;
        MoveCamBtn.IsEnabled = loaded;
        MovePlayerBtn.IsEnabled = loaded;
        FrameStepBtn.IsEnabled = loaded;

        bool fc = loaded && _engine.IsFreeCamEnabled;
        var pathEng = _engine.PathEngine;
        CamSave1Btn.IsEnabled = fc;
        CamSave2Btn.IsEnabled = fc;
        CamSave3Btn.IsEnabled = fc;
        CamLoad1Btn.IsEnabled = fc && pathEng.HasSlot(0);
        CamLoad2Btn.IsEnabled = fc && pathEng.HasSlot(1);
        CamLoad3Btn.IsEnabled = fc && pathEng.HasSlot(2);
        DollyAddNodeBtn.IsEnabled = fc;
        DollyRemoveLastBtn.IsEnabled = pathEng.NodeCount > 0;
        DollyClearBtn.IsEnabled = pathEng.NodeCount > 0;
        DollyPlayBtn.IsEnabled = fc && pathEng.NodeCount >= 2;
        string playLabel = pathEng.IsPlaying ? Loc.T("■ Stop") : Loc.T("▶ Play");
        if (!Equals(DollyPlayBtn.Content, playLabel)) DollyPlayBtn.Content = playLabel;
        DollyPauseBtn.IsEnabled = pathEng.IsPlaying;
        DollyRestartBtn.IsEnabled = pathEng.IsPlaying;
        string pauseLabel = pathEng.IsPaused ? Loc.T("▶ Resume") : Loc.T("⏸ Pause");
        if (!Equals(DollyPauseBtn.Content, pauseLabel)) DollyPauseBtn.Content = pauseLabel;
        SetText(DollyStatusText, pathEng.IsPlaying
            ? (pathEng.IsPaused
                ? (Loc.IsRu
                    ? $"Пауза ({(int)(pathEng.Progress * 100)}%) · {pathEng.NodeCount} точ."
                    : Loc.IsUk
                        ? $"Пауза ({(int)(pathEng.Progress * 100)}%) · {pathEng.NodeCount} точ."
                        : $"Paused ({(int)(pathEng.Progress * 100)}%) · {pathEng.NodeCount} nodes")
                : (Loc.IsRu
                    ? $"Пролёт ({(int)(pathEng.Progress * 100)}%) · {pathEng.NodeCount} точ."
                    : Loc.IsUk
                        ? $"Проліт ({(int)(pathEng.Progress * 100)}%) · {pathEng.NodeCount} точ."
                        : $"Playing ({(int)(pathEng.Progress * 100)}%) · {pathEng.NodeCount} nodes"))
            : (Loc.IsRu
                ? $"Точек: {pathEng.NodeCount}"
                : Loc.IsUk
                    ? $"Точок: {pathEng.NodeCount}"
                    : $"Nodes: {pathEng.NodeCount}"));

        Ds2LeWarnBadge.Visibility = _engine.ActiveProfile.IsDs2Engine ? Visibility.Visible : Visibility.Collapsed;
        BbOverlayWarnBadge.Visibility = _engine.ActiveProfile.IsBbPortEngine ? Visibility.Visible : Visibility.Collapsed;
        Ds2FreezeWarnBadge.Visibility = _engine.ActiveProfile.IsDs2Engine ? Visibility.Visible : Visibility.Collapsed;

        BossRespawnSection.Visibility = _engine.SupportsBossRespawn ? Visibility.Visible : Visibility.Collapsed;
        BossSelectBtn.IsEnabled = loaded && _engine.SupportsBossRespawn;
        RespawnBossBtn.IsEnabled = loaded && _engine.SupportsBossRespawn && _selectedBoss != null;
        RespawnAllBossesBtn.IsEnabled = loaded && _engine.SupportsBossRespawn;
        if (_selectedBoss == null || !_engine.GetAvailableBosses().Contains(_selectedBoss))
        {
            _selectedBoss = null;
            string placeholder = Loc.T("Select Boss...");
            if (!Equals(BossSelectText.Text, placeholder))
                BossSelectText.Text = placeholder;
        }
        if (_confirmRespawnAllUntil > 0 && Environment.TickCount > _confirmRespawnAllUntil)
        {
            _confirmRespawnAllUntil = 0;
            RespawnAllBossesBtn.Content = Loc.T("Respawn All Bosses");
        }
        if (_bossStatusHideAt > 0 && Environment.TickCount > _bossStatusHideAt)
        {
            _bossStatusHideAt = 0;
            BossReloadAreaBtn.Visibility = Visibility.Collapsed;
        }
        if (BossReloadAreaBtn.Visibility == Visibility.Visible)
            BossReloadAreaBtn.IsEnabled = loaded && _engine.SupportsBonfireWarp;
        string godTip = _engine.ActiveProfile.IsBbPortEngine
            ? Loc.T("No Death — you cannot die, though you still take damage and react to enemy hits.")
            : Loc.T("No Death & No Damage — you stay immortal while still reacting to enemy hits.");
        if (!Equals(GodModeCheck.ToolTip, godTip)) GodModeCheck.ToolTip = godTip;
        bool hasPost = _engine.SupportsHideHud || _engine.SupportsVignette || _engine.SupportsChromaticAberration || _engine.SupportsNoBlackBars || _engine.SupportsHigherLods || _engine.SupportsBlockModHotkeys || _engine.SupportsUnlockFps;
        PostProcessSection.Visibility = hasPost ? Visibility.Visible : Visibility.Collapsed;
        HideHudPanel.Visibility = _engine.SupportsHideHud ? Visibility.Visible : Visibility.Collapsed;
        HideHudCheck.IsEnabled = loaded && _engine.SupportsHideHud;
        HideHudCheck.IsChecked = _engine.IsHideHudEnabled;
        NoVignetteCheck.Visibility = _engine.SupportsVignette ? Visibility.Visible : Visibility.Collapsed;
        NoVignetteCheck.IsEnabled = _engine.SupportsVignette;
        NoVignetteCheck.IsChecked = _engine.IsNoVignetteEnabled;
        NoBlurCheck.Visibility = _engine.SupportsNoBlur ? Visibility.Visible : Visibility.Collapsed;
        NoBlurCheck.IsEnabled = _engine.SupportsNoBlur;
        NoBlurCheck.IsChecked = _engine.IsNoBlurEnabled;
        NoCaPanel.Visibility = _engine.SupportsChromaticAberration ? Visibility.Visible : Visibility.Collapsed;
        NoCaCheck.IsEnabled = _engine.SupportsChromaticAberration;
        NoCaCheck.IsChecked = _engine.IsNoChromaticAberrationEnabled;
        NoCaWarnBadge.Visibility = _engine.ActiveProfile.Id == GameProfile.Nightreign.Id ? Visibility.Visible : Visibility.Collapsed;
        NoBlackBarsCheck.Visibility = _engine.SupportsNoBlackBars ? Visibility.Visible : Visibility.Collapsed;
        NoBlackBarsCheck.IsEnabled = _engine.SupportsNoBlackBars;
        NoBlackBarsCheck.IsChecked = _engine.IsNoBlackBarsEnabled;
        HigherLodsCheck.Visibility = _engine.SupportsHigherLods ? Visibility.Visible : Visibility.Collapsed;
        HigherLodsCheck.IsEnabled = _engine.SupportsHigherLods;
        HigherLodsCheck.IsChecked = _engine.IsHigherLodsEnabled;
        BlockModHotkeysCheck.Visibility = _engine.SupportsBlockModHotkeys ? Visibility.Visible : Visibility.Collapsed;
        BlockModHotkeysCheck.IsEnabled = _engine.SupportsBlockModHotkeys;
        BlockModHotkeysCheck.IsChecked = _engine.IsBlockModHotkeysEnabled;
        UnlockFpsPanel.Visibility = _engine.SupportsUnlockFps ? Visibility.Visible : Visibility.Collapsed;
        UnlockFpsCheck.IsEnabled = _engine.SupportsUnlockFps;
        UnlockFpsCheck.IsChecked = _engine.IsUnlockFpsEnabled;

        TimeOfDaySection.Visibility = _engine.SupportsTimeOfDay ? Visibility.Visible : Visibility.Collapsed;
        TimeOfDaySlider.IsEnabled = loaded && _engine.SupportsTimeOfDay;
        FreezeTimeCheck.IsEnabled = loaded && _engine.SupportsTimeOfDay;
        FreezeTimeCheck.IsChecked = _engine.IsFreezeTimeEnabled;
        TimeDawnBtn.IsEnabled = loaded && _engine.SupportsTimeOfDay;
        TimeNoonBtn.IsEnabled = loaded && _engine.SupportsTimeOfDay;
        TimeSunsetBtn.IsEnabled = loaded && _engine.SupportsTimeOfDay;
        TimeNightBtn.IsEnabled = loaded && _engine.SupportsTimeOfDay;
        WeatherRow.Visibility = _engine.SupportsWeather ? Visibility.Visible : Visibility.Collapsed;
        WeatherMenuBtn.IsEnabled = loaded && _engine.SupportsWeather;
        WeatherResetBtn.IsEnabled = loaded && _engine.SupportsWeather;
        string curWeatherLabel = Loc.T(GetWeatherName(_engine.CurrentWeatherType));
        if (!Equals(WeatherCurrentText.Text, curWeatherLabel)) WeatherCurrentText.Text = curWeatherLabel;

        var activeCfg = AppConfig.Current.ActiveGame;
        UnlimitedRotCheck.IsChecked = activeCfg.CamUnlimitedRotation;
        RememberFreeCamPosCheck.IsChecked = _engine.IsRememberFreeCamPosEnabled;
        CamShakeCheck.IsChecked = activeCfg.CamShakeEnabled;
        DollyLoopCheck.IsChecked = activeCfg.CamPathLoop;
        DollyEasingCheck.IsChecked = activeCfg.CamPathEasing;

        FreeCamCheck.IsChecked = _engine.IsFreeCamEnabled;
        AllowMoveCheck.IsChecked = _engine.IsAllowPlayerMovementEnabled;
        CamFollowPlayerCheck.IsChecked = _engine.IsCamFollowPlayerEnabled;
        CamLockAngleCheck.IsChecked = _engine.IsCamLockAngleEnabled;
        CamLookAtTargetCheck.IsChecked = _engine.IsCamLookAtTargetEnabled;
        NoclipCheck.IsChecked = _engine.IsNoclipEnabled;
        FreezeWorldCheck.IsChecked = _engine.IsFreezeWorldEnabled;
        GameSpeedCheck.IsChecked = _engine.IsGameSpeedEnabled;
        GodModeCheck.IsChecked = _engine.IsGodModeEnabled;
        NoHitCheck.IsChecked = _engine.IsNoHitEnabled;
        OneHitKillCheck.IsChecked = _engine.IsOneHitKillEnabled;
        InvisibleCheck.IsChecked = _engine.IsInvisibleEnabled;
        WarpAnywhereCheck.IsChecked = _engine.IsWarpAnywhereEnabled;
        UnlockBonfiresCheck.IsChecked = _engine.IsUnlockBonfiresEnabled;
        IncludeStatsCheck.IsChecked = _engine.IsIncludeStatsEnabled;
        InstantBossFightCheck.IsChecked = _engine.IsInstantBossFightEnabled;
        UnlockEverdarksCheck.IsChecked = _engine.IsUnlockEverdarksEnabled;
        UnlimitedAbilitiesCheck.IsChecked = _engine.IsUnlimitedAbilitiesEnabled;
        DrawHitboxesCheck.IsChecked = _engine.IsDrawHitboxesEnabled;
        DrawRagdollCheck.IsChecked = _engine.IsDrawRagdollEnabled;
        DrawCollisionCheck.IsChecked = _engine.IsDrawCollisionEnabled;
        DrawGeometryCheck.IsChecked = _engine.IsDrawGeometryEnabled;
        HideMapCheck.IsChecked = _engine.IsHideMapEnabled;
        HideCharactersCheck.IsChecked = _engine.IsHideCharactersEnabled;
        HideSfxCheck.IsChecked = _engine.IsHideSfxEnabled;
        HideObjectsCheck.IsChecked = _engine.IsHideObjectsEnabled;
        HideGrassCheck.IsChecked = _engine.IsHideGrassEnabled;
        HideExtraObjectsCheck.IsChecked = _engine.IsHideExtraObjectsEnabled;

        RefreshEnemyTelemetry(loaded);
    }

    private readonly List<(System.Windows.Controls.TextBlock ValueText, System.Windows.Controls.Border FillBar)> _resistRows = [];
    private bool _isUpdatingTargetSpeed;
    private bool _isUpdatingTargetRotation;
    private bool _isUpdatingPlayerHp;

    private void RebuildResistGrid()
    {
        TargetResistGrid.Children.Clear();
        _resistRows.Clear();
        var spec = _engine.ActiveProfile.Target;
        if (spec == null) return;

        int resistIdx = 0;
        foreach (var r in spec.Resists)
        {
            var color = (Color)ColorConverter.ConvertFromString(r.ColorHex);
            var brush = Freeze(color);

            bool isRightCol = (resistIdx++ % 2) == 1;
            var panel = new System.Windows.Controls.StackPanel
            {
                Margin = isRightCol ? new Thickness(7, 2, 0, 4) : new Thickness(0, 2, 7, 4)
            };
            var header = new System.Windows.Controls.Grid { Margin = new Thickness(0, 0, 0, 2) };
            header.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = Loc.T(r.Name),
                FontSize = 10.5,
                Foreground = (Brush)FindResource("MutedBrush")
            });
            var valText = new System.Windows.Controls.TextBlock
            {
                Text = "— / —",
                FontSize = 10.5,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                Foreground = (Brush)FindResource("TextBrush")
            };
            header.Children.Add(valText);

            var track = new System.Windows.Controls.Border
            {
                Height = 4,
                Background = Freeze(Color.FromRgb(28, 32, 41)),
                CornerRadius = new CornerRadius(2)
            };
            var fill = new System.Windows.Controls.Border
            {
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Width = 0,
                Background = brush,
                CornerRadius = new CornerRadius(2)
            };
            track.Child = fill;

            panel.Children.Add(header);
            panel.Children.Add(track);
            TargetResistGrid.Children.Add(panel);
            _resistRows.Add((valText, fill));
        }
    }

    private void RefreshEnemyTelemetry(bool loaded)
    {
        var tgt = _engine.Target;
        TargetHookCheck.IsEnabled = tgt.SupportsTargetHook || !_engine.IsAttached;
        TargetHookCheck.IsChecked = loaded ? tgt.IsTargetHookEnabled : _engine.IsTargetHookDesired;

        if (_activeSection != SectionTab.Enemy && !tgt.IsTargetHookEnabled) return;

        var data = tgt.ReadTelemetry();
        bool has = loaded && data.HasTarget;

        TargetDot.Fill = has ? StatusGreen : (tgt.IsTargetHookEnabled ? StatusYellow : StatusRed);
        TargetStatusText.Text = has ? Loc.T("LOCKED") : (tgt.IsTargetHookEnabled ? Loc.T("LOCK ON ENEMY") : Loc.T("HOOK OFF"));
        TargetPoiseLabelText.Text = Loc.T(data.PoiseLabel);

        double mainBarMaxWidth = TargetHpBar.Parent is FrameworkElement hpTrack && hpTrack.ActualWidth > 10
            ? hpTrack.ActualWidth
            : 450.0;
        if (has)
        {
            double hpPct = data.MaxHp > 0 ? Compat.Clamp((double)data.Hp / data.MaxHp, 0, 1) : 0;
            TargetHpValueText.Text = $"{data.Hp:N0} / {data.MaxHp:N0} ({hpPct * 100:0}%)";
            TargetHpBar.Width = hpPct * mainBarMaxWidth;

            bool validPoise = !float.IsNaN(data.MaxPoise) && !float.IsInfinity(data.MaxPoise)
                && data.MaxPoise > 0f && data.MaxPoise <= 100_000f
                && !float.IsNaN(data.Poise) && !float.IsInfinity(data.Poise)
                && data.Poise >= -1000f && data.Poise <= 100_000f;
            double poisePct = validPoise ? Compat.Clamp(data.Poise / data.MaxPoise, 0, 1) : 0;
            bool validTimer = data.HasPoiseTimer && !float.IsNaN(data.PoiseTimer) && !float.IsInfinity(data.PoiseTimer)
                && data.PoiseTimer > 0.01f && data.PoiseTimer <= 600f;
            string timerSuffix = validTimer ? $" · {data.PoiseTimer:0.0}s" : "";
            TargetPoiseValueText.Text = validPoise
                ? $"{data.Poise:0.#} / {data.MaxPoise:0.#}{timerSuffix}"
                : "—";
            TargetPoiseBar.Width = poisePct * mainBarMaxWidth;

            var mutedBrush = (Brush)FindResource("MutedBrush");
            var textBrush = (Brush)FindResource("TextBrush");
            for (int i = 0; i < _resistRows.Count && i < data.Resists.Length; i++)
            {
                var r = data.Resists[i];
                var (vt, bar) = _resistRows[i];
                if (r.IsImmune)
                {
                    vt.Text = Loc.T("IMMUNE");
                    vt.Foreground = mutedBrush;
                    bar.Width = 0;
                }
                else
                {
                    double pct = Compat.Clamp(r.Current / r.Max, 0, 1);
                    vt.Text = r.IsFloat ? $"{r.Current:0.#} / {r.Max:0.#}" : $"{(int)r.Current} / {(int)r.Max}";
                    vt.Foreground = textBrush;
                    double trackWidth = bar.Parent is FrameworkElement parent && parent.ActualWidth > 0 ? parent.ActualWidth : 227.0;
                    bar.Width = pct * trackWidth;
                }
            }

            TargetLastActText.Text = data.ForceAct > 0 ? $"Last: {data.LastAct} · Loop: {data.ForceAct}" : $"Last Act: {data.LastAct}";
            if (!TargetSpeedBox.IsFocused && !TargetSpeedSlider.IsMouseCaptureWithin)
            {
                _isUpdatingTargetSpeed = true;
                TargetSpeedSlider.Value = Compat.Clamp(data.Speed, TargetSpeedSlider.Minimum, TargetSpeedSlider.Maximum);
                TargetSpeedBox.Text = data.Speed.ToString("0.##", CultureInfo.InvariantCulture);
                _isUpdatingTargetSpeed = false;
            }
            if (tgt.SupportsTransform && !TargetRotationBox.IsFocused && !TargetRotationSlider.IsMouseCaptureWithin)
            {
                float? yaw = tgt.GetTargetYawDegrees();
                if (yaw.HasValue)
                {
                    _isUpdatingTargetRotation = true;
                    TargetRotationSlider.Value = Compat.Clamp(yaw.Value, 0f, 360f);
                    TargetRotationBox.Text = $"{Math.Round(yaw.Value):0}°";
                    _isUpdatingTargetRotation = false;
                }
            }
        }
        else
        {
            TargetHpValueText.Text = "— / —";
            TargetHpBar.Width = 0;
            TargetPoiseValueText.Text = "— / —";
            TargetPoiseBar.Width = 0;
            foreach (var (vt, bar) in _resistRows) { vt.Text = "— / —"; bar.Width = 0; }
            TargetLastActText.Text = "Last Act: —";
        }

        TargetHpBox.IsEnabled = has;
        TargetSetHpBtn.IsEnabled = has;
        TargetHp1Btn.IsEnabled = has;
        TargetHp25Btn.IsEnabled = has;
        TargetHp50Btn.IsEnabled = has;
        TargetHp75Btn.IsEnabled = has;
        TargetHpFullBtn.IsEnabled = has;
        TargetKillBtn.IsEnabled = has;
        TargetFreezeHpCheck.IsEnabled = has;
        TargetFreezeHpCheck.IsChecked = tgt.IsFreezeHpEnabled;
        TargetDisableAiCheck.IsEnabled = has && tgt.SupportsAiControl;
        TargetDisableAiCheck.IsChecked = has && data.IsAiDisabled;
        TargetNoAttackCheck.IsEnabled = has && tgt.SupportsNoAttack;
        TargetNoAttackCheck.IsChecked = has && data.IsNoAttack;
        TargetDisableLookAtCheck.Visibility = tgt.SupportsDisableLookAt ? Visibility.Visible : Visibility.Collapsed;
        TargetDisableLookAtCheck.IsEnabled = has && tgt.SupportsDisableLookAt;
        TargetDisableLookAtCheck.IsChecked = has && data.IsLookAtDisabled;
        TargetCamCheck.IsEnabled = has || _engine.IsTargetCamEnabled;
        TargetCamCheck.IsChecked = _engine.IsTargetCamEnabled;
        TargetCamDynamicCheck.IsEnabled = loaded;
        TargetCamDynamicCheck.IsChecked = _engine.IsTargetCamDynamicEnabled;
        TargetLoopActRow.Visibility = tgt.SupportsActionControl ? Visibility.Visible : Visibility.Collapsed;
        TargetLoopActBox.IsEnabled = has && tgt.SupportsActionControl;
        TargetLoopActBtn.IsEnabled = has && tgt.SupportsActionControl;
        TargetLoopLastActBtn.IsEnabled = has && tgt.SupportsActionControl;
        TargetClearActBtn.IsEnabled = has && tgt.SupportsActionControl;
        bool showTargetFreeze = tgt.SupportsSpeed;
        TargetFreezeBtn.Visibility = showTargetFreeze ? Visibility.Visible : Visibility.Collapsed;
        TargetFreezeBtn.IsEnabled = has && showTargetFreeze;
        TargetFrameStepBtn.Visibility = showTargetFreeze ? Visibility.Visible : Visibility.Collapsed;
        TargetFrameStepBtn.IsEnabled = has && showTargetFreeze;
        bool isTargetFrozen = has && tgt.SupportsSpeed && (tgt.IsCurrentTargetFrozen || data.Speed <= 0.001f);
        TargetFreezeBtn.BorderBrush = isTargetFrozen
            ? (Brush)System.Windows.Application.Current.Resources["AccentBrush"]
            : (Brush)FindResource("BorderBrush");
        TargetSpeedSlider.IsEnabled = has && tgt.SupportsSpeed;
        TargetSpeedBox.IsEnabled = has && tgt.SupportsSpeed;
        TargetSpeedResetBtn.IsEnabled = has && tgt.SupportsSpeed;
        var tfVis = tgt.SupportsTransform ? Visibility.Visible : Visibility.Collapsed;
        TargetTransformRowDef.Height = tgt.SupportsTransform ? new GridLength(30) : new GridLength(0);
        TargetRotationLabel.Visibility = tfVis;
        TargetRotationSlider.Visibility = tfVis;
        TargetRotationBox.Visibility = tfVis;
        TargetFlipAngleBtn.Visibility = tfVis;
        TargetToPlayerBtn.Visibility = tfVis;
        TargetQuickActionsGrid.Columns = (showTargetFreeze ? 2 : 0) + (tgt.SupportsTransform ? 1 : 0);
        TargetRotationSlider.IsEnabled = has && tgt.SupportsTransform;
        TargetRotationBox.IsEnabled = has && tgt.SupportsTransform;
        TargetFlipAngleBtn.IsEnabled = has && tgt.SupportsTransform;
        TargetToPlayerBtn.IsEnabled = has && tgt.SupportsTransform;
    }

    private void UpdateSectionTabStyling()
    {
        var accentBrush = (Brush)System.Windows.Application.Current.Resources["AccentBrush"];
        var textBrush = (Brush)FindResource("TextBrush");
        var mutedBrush = (Brush)FindResource("MutedBrush");

        void StyleNav(System.Windows.Controls.Button btn, System.Windows.Controls.Border panel, SectionTab tab)
        {
            bool active = _activeSection == tab;
            btn.BorderBrush = active ? accentBrush : System.Windows.Media.Brushes.Transparent;
            btn.Background = active ? TabActiveBg : System.Windows.Media.Brushes.Transparent;
            btn.Foreground = active ? textBrush : mutedBrush;
            panel.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        }

        StyleNav(CameraTabBtn, CameraTabPanel, SectionTab.Camera);
        StyleNav(EnemyTabBtn, EnemyTabPanel, SectionTab.Enemy);
        StyleNav(PlayerTabBtn, PlayerTabPanel, SectionTab.Player);
        StyleNav(VisualsTabBtn, VisualsTabPanel, SectionTab.Visuals);
        StyleNav(HotkeysTabBtn, HotkeysTabPanel, SectionTab.Hotkeys);
    }

    private bool _camSubCinema;
    private bool _enemySubActions;

    private void UpdateCamSubTabStyling()
    {
        if (CamSubControlsBtn == null || CamSubCinemaBtn == null) return;
        var accentBrush = (Brush)System.Windows.Application.Current.Resources["AccentBrush"];
        var textBrush = (Brush)FindResource("TextBrush");
        var mutedBrush = (Brush)FindResource("MutedBrush");

        void StyleSub(System.Windows.Controls.Button btn, bool active)
        {
            btn.BorderBrush = active ? accentBrush : System.Windows.Media.Brushes.Transparent;
            btn.Background = System.Windows.Media.Brushes.Transparent;
            btn.Foreground = active ? textBrush : mutedBrush;
        }

        StyleSub(CamSubControlsBtn, !_camSubCinema);
        StyleSub(CamSubCinemaBtn, _camSubCinema);
        CamControlsSubPanel.Visibility = _camSubCinema ? Visibility.Collapsed : Visibility.Visible;
        CamCinemaSubPanel.Visibility = _camSubCinema ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateEnemySubTabStyling()
    {
        if (EnemySubTargetBtn == null || EnemySubActionsBtn == null) return;
        var accentBrush = (Brush)System.Windows.Application.Current.Resources["AccentBrush"];
        var textBrush = (Brush)FindResource("TextBrush");
        var mutedBrush = (Brush)FindResource("MutedBrush");

        void StyleSub(System.Windows.Controls.Button btn, bool active)
        {
            btn.BorderBrush = active ? accentBrush : System.Windows.Media.Brushes.Transparent;
            btn.Background = System.Windows.Media.Brushes.Transparent;
            btn.Foreground = active ? textBrush : mutedBrush;
        }

        StyleSub(EnemySubTargetBtn, !_enemySubActions);
        StyleSub(EnemySubActionsBtn, _enemySubActions);
        EnemyTargetSubPanel.Visibility = _enemySubActions ? Visibility.Collapsed : Visibility.Visible;
        EnemyActionsSubPanel.Visibility = _enemySubActions ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SelectCamSubControls_Click(object sender, RoutedEventArgs e) { _camSubCinema = false; UpdateCamSubTabStyling(); }
    private void SelectCamSubCinema_Click(object sender, RoutedEventArgs e) { _camSubCinema = true; UpdateCamSubTabStyling(); }
    private void SelectEnemySubTarget_Click(object sender, RoutedEventArgs e) { _enemySubActions = false; UpdateEnemySubTabStyling(); }
    private void SelectEnemySubActions_Click(object sender, RoutedEventArgs e) { _enemySubActions = true; UpdateEnemySubTabStyling(); }

    private void SelectCameraTab_Click(object sender, RoutedEventArgs e) { _activeSection = SectionTab.Camera; UpdateSectionTabStyling(); }
    private void SelectEnemyTab_Click(object sender, RoutedEventArgs e) { _activeSection = SectionTab.Enemy; UpdateSectionTabStyling(); RefreshUiState(); }
    private void SelectPlayerTab_Click(object sender, RoutedEventArgs e) { _activeSection = SectionTab.Player; UpdateSectionTabStyling(); }
    private void SelectVisualsTab_Click(object sender, RoutedEventArgs e) { _activeSection = SectionTab.Visuals; UpdateSectionTabStyling(); }
    private void SelectHotkeysTab_Click(object sender, RoutedEventArgs e) { _activeSection = SectionTab.Hotkeys; UpdateSectionTabStyling(); Dispatcher.BeginInvoke(UpdateHotkeysScrollBar, DispatcherPriority.Render); }

    private void SelectEldenRing_Click(object sender, RoutedEventArgs e) => ApplyGameSelection(GameProfile.EldenRing);
    private void SelectNightreign_Click(object sender, RoutedEventArgs e) => ApplyGameSelection(GameProfile.Nightreign);
    private void SelectDsr_Click(object sender, RoutedEventArgs e) => ApplyGameSelection(GameProfile.DarkSoulsRemastered);
    private void SelectDs2_Click(object sender, RoutedEventArgs e) => ApplyGameSelection(GameProfile.DarkSouls2Sotfs);
    private void SelectDs3_Click(object sender, RoutedEventArgs e) => ApplyGameSelection(GameProfile.DarkSouls3);
    private void SelectSekiro_Click(object sender, RoutedEventArgs e) => ApplyGameSelection(GameProfile.Sekiro);
    private void SelectBloodborne_Click(object sender, RoutedEventArgs e) => ApplyGameSelection(GameProfile.Bloodborne);
    private void SelectDemonsSouls_Click(object sender, RoutedEventArgs e) => ApplyGameSelection(GameProfile.DemonsSouls);

    private void BbBrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_engine.ActiveProfile.IsDesPortEngine)
        {
            var desDlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = Loc.IsRu ? "Выберите regaliant.exe или regaliant-launcher.exe в папке Regaliant"
                      : Loc.IsUk ? "Виберіть regaliant.exe або regaliant-launcher.exe у папці Regaliant"
                      : "Select regaliant.exe or regaliant-launcher.exe inside your Regaliant folder",
                Filter = "Regaliant (regaliant.exe;regaliant-launcher.exe)|regaliant.exe;regaliant-launcher.exe|Executable (*.exe)|*.exe",
                CheckFileExists = true
            };
            string? desCur = GameLauncher.ResolveDemonsSoulsDir();
            if (!string.IsNullOrEmpty(desCur) && System.IO.Directory.Exists(desCur))
                desDlg.InitialDirectory = desCur;
            if (desDlg.ShowDialog(this) == true)
            {
                string? dir = System.IO.Path.GetDirectoryName(desDlg.FileName);
                if (!string.IsNullOrEmpty(dir))
                {
                    AppConfig.Current.DemonsSoulsLauncherDir = dir;
                    AppConfig.Current.Save();
                    SetText(StatusText, Loc.IsRu ? "Папка Regaliant сохранена" : Loc.IsUk ? "Папку Regaliant збережено" : "Regaliant folder saved");
                }
            }
            return;
        }

        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.IsRu ? "Выберите Bloodborne.exe или Play Bloodborne.exe в папке SuperMedo"
                  : Loc.IsUk ? "Виберіть Bloodborne.exe або Play Bloodborne.exe у папці SuperMedo"
                  : "Select Bloodborne.exe or Play Bloodborne.exe inside your SuperMedo folder",
            Filter = "SuperMedo Launcher (Bloodborne.exe;Play Bloodborne.exe)|Bloodborne.exe;Play Bloodborne.exe|Executable (*.exe)|*.exe",
            CheckFileExists = true
        };
        string? cur = GameLauncher.ResolveBloodborneDir();
        if (!string.IsNullOrEmpty(cur) && System.IO.Directory.Exists(cur))
            dlg.InitialDirectory = cur;
        if (dlg.ShowDialog(this) == true)
        {
            string? dir = System.IO.Path.GetDirectoryName(dlg.FileName);
            if (!string.IsNullOrEmpty(dir))
            {
                AppConfig.Current.BloodborneLauncherDir = dir;
                AppConfig.Current.Save();
                SetText(StatusText, Loc.IsRu ? $"Папка SuperMedo сохранена" : Loc.IsUk ? $"Папку SuperMedo збережено" : "SuperMedo folder saved");
            }
        }
    }

    private void BbLauncher_Click(object sender, RoutedEventArgs e)
    {
        var (ok, msg) = _engine.ActiveProfile.IsDesPortEngine
            ? GameLauncher.LaunchDemonsSouls(openLauncherOnly: true)
            : GameLauncher.LaunchBloodborne(openLauncherOnly: true);
        if (!ok)
            MessageBox.Show(this, msg, "MeoTool", MessageBoxButton.OK, MessageBoxImage.Warning);
        else
            ShowTempStatus(msg);
    }

    private void LaunchGame_Click(object sender, RoutedEventArgs e)
    {
        var (ok, msg) = GameLauncher.LaunchOffline(_engine.ActiveProfile);
        if (!ok)
            MessageBox.Show(this, msg, "MeoTool", MessageBoxButton.OK, MessageBoxImage.Warning);
        else
            ShowTempStatus(msg);
    }

    private void FreeCamCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleFreeCam(FreeCamCheck.IsChecked == true);

    private void AllowMoveCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleAllowPlayerMovement(AllowMoveCheck.IsChecked == true);

    private void NoclipCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleNoclip(NoclipCheck.IsChecked == true);

    private void FreezeWorldCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleFreezeWorld(FreezeWorldCheck.IsChecked == true);

    private void GameSpeedCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleGameSpeed(GameSpeedCheck.IsChecked == true);

    private void DisableCamAutoRotateCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleDisableCamAutoRotate(DisableCamAutoRotateCheck.IsChecked == true);

    private void ResetNoclipSpeed_Click(object sender, RoutedEventArgs e)
    {
        AppConfig.Current.ActiveGame.NoclipSpeed = 10.0f;
        AppConfig.Current.Save();
        SyncSlidersFromConfig();
    }

    private void ResetFov_Click(object sender, RoutedEventArgs e)
    {
        AppConfig.Current.ActiveGame.FovValue = 0f;
        AppConfig.Current.Save();
        _engine.UpdateFov(0f);
        SyncSlidersFromConfig();
    }

    private void ResetPlayerDamage_Click(object sender, RoutedEventArgs e)
    {
        AppConfig.Current.ActiveGame.PlayerDamageMultiplier = 1.0f;
        AppConfig.Current.Save();
        _engine.UpdatePlayerDamageMultiplier(1.0f);
        SyncSlidersFromConfig();
    }

    private void PlayerHpSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isUpdatingPlayerHp || !_engine.IsGameLoaded || !_engine.SupportsPlayerStats) return;
        int pct = Math.Max(1, Math.Min(100, (int)Math.Round(PlayerHpSlider.Value)));
        _engine.SetPlayerHpPercent(pct);
        PlayerHpBox.Text = $"{pct}%";
    }

    private void ResetPlayerHp_Click(object sender, RoutedEventArgs e)
    {
        if (!_engine.IsGameLoaded || !_engine.SupportsPlayerStats) return;
        _engine.SetPlayerHpPercent(100f);
        _isUpdatingPlayerHp = true;
        try
        {
            PlayerHpSlider.Value = 100;
            PlayerHpBox.Text = "100%";
        }
        finally { _isUpdatingPlayerHp = false; }
    }

    private void TargetHookCheck_Click(object sender, RoutedEventArgs e)
    {
        _engine.ToggleTargetHook(TargetHookCheck.IsChecked == true);
        RefreshUiState();
    }

    private void TargetSetHp_Click(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(TargetHpBox.Text.Trim(), out int hp))
            _engine.Target.SetHp(hp);
    }

    private void TargetHpBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { TargetSetHp_Click(sender, e); Keyboard.ClearFocus(); }
    }

    private void TargetHp1_Click(object sender, RoutedEventArgs e) => _engine.Target.SetHp(1);
    private void TargetHp25_Click(object sender, RoutedEventArgs e) => _engine.Target.SetHpPercent(0.25f);
    private void TargetHp50_Click(object sender, RoutedEventArgs e) => _engine.Target.SetHpPercent(0.5f);
    private void TargetHp75_Click(object sender, RoutedEventArgs e) => _engine.Target.SetHpPercent(0.75f);
    private void TargetHpFull_Click(object sender, RoutedEventArgs e) => _engine.Target.SetHpPercent(1.0f);
    private void TargetKill_Click(object sender, RoutedEventArgs e) => _engine.Target.KillTarget();
    private void TargetFreezeHpCheck_Click(object sender, RoutedEventArgs e) => _engine.Target.ToggleFreezeHp(TargetFreezeHpCheck.IsChecked == true);
    private void TargetDisableAiCheck_Click(object sender, RoutedEventArgs e) => _engine.Target.ToggleDisableAi(TargetDisableAiCheck.IsChecked == true);
    private void TargetNoAttackCheck_Click(object sender, RoutedEventArgs e) => _engine.Target.ToggleNoAttack(TargetNoAttackCheck.IsChecked == true);
    private void TargetDisableLookAtCheck_Click(object sender, RoutedEventArgs e) => _engine.Target.ToggleDisableLookAt(TargetDisableLookAtCheck.IsChecked == true);
    private void TargetCamCheck_Click(object sender, RoutedEventArgs e) => _engine.ToggleTargetCam(TargetCamCheck.IsChecked == true);
    private void TargetCamDynamicCheck_Click(object sender, RoutedEventArgs e) => _engine.ToggleTargetCamDynamic(TargetCamDynamicCheck.IsChecked == true);

    private void TargetLoopAct_Click(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(TargetLoopActBox.Text.Trim(), out int actId) && actId > 0)
        {
            _engine.Target.SetLoopAction(actId);
            RefreshUiState();
        }
    }

    private void TargetLoopLastAct_Click(object sender, RoutedEventArgs e)
    {
        int lastAct = _engine.Target.ReadTelemetry().LastAct;
        if (lastAct > 0)
        {
            TargetLoopActBox.Text = lastAct.ToString(CultureInfo.InvariantCulture);
            _engine.Target.SetLoopAction(lastAct);
            RefreshUiState();
        }
    }

    private void TargetLoopActBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { TargetLoopAct_Click(sender, e); Keyboard.ClearFocus(); }
    }

    private void TargetClearAct_Click(object sender, RoutedEventArgs e)
    {
        _engine.Target.ClearActionOverrides();
        TargetLoopActBox.Text = "";
    }

    private void TargetFreeze_Click(object sender, RoutedEventArgs e)
    {
        bool frozen = _engine.Target.ToggleFreezeTarget();
        float nextSpeed = frozen ? 0.0f : 1.0f;
        _isUpdatingTargetSpeed = true;
        TargetSpeedSlider.Value = nextSpeed;
        TargetSpeedBox.Text = nextSpeed.ToString("0.##", CultureInfo.InvariantCulture);
        _isUpdatingTargetSpeed = false;
    }

    private void TargetFrameStep_Click(object sender, RoutedEventArgs e)
    {
        _engine.Target.StepFrozenTargetFrame();
        _isUpdatingTargetSpeed = true;
        TargetSpeedSlider.Value = 0.0;
        TargetSpeedBox.Text = "0";
        _isUpdatingTargetSpeed = false;
    }

    private void TargetSpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isUpdatingSliders || _isUpdatingTargetSpeed || TargetSpeedBox == null) return;
        float speed = (float)Math.Round(TargetSpeedSlider.Value, 2);
        TargetSpeedBox.Text = speed.ToString("0.##", CultureInfo.InvariantCulture);
        _engine.Target.SetTargetSpeed(speed);
    }

    private void TargetSpeedReset_Click(object sender, RoutedEventArgs e)
    {
        _engine.Target.SetTargetSpeed(1.0f);
        _isUpdatingTargetSpeed = true;
        TargetSpeedSlider.Value = 1.0;
        TargetSpeedBox.Text = "1";
        _isUpdatingTargetSpeed = false;
    }

    private void TargetRotationSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isUpdatingSliders || _isUpdatingTargetRotation || TargetRotationBox == null) return;
        float deg = (float)Math.Round(TargetRotationSlider.Value, 0);
        TargetRotationBox.Text = $"{deg:0}°";
        _engine.Target.SetTargetYawDegrees(deg);
    }

    private void TargetToPlayer_Click(object sender, RoutedEventArgs e) =>
        _engine.MoveTargetToPlayer();

    private void TargetFlipAngle_Click(object sender, RoutedEventArgs e)
    {
        float next = (float)((Math.Round(TargetRotationSlider.Value) + 180.0) % 360.0);
        _engine.Target.SetTargetYawDegrees(next);
        _isUpdatingTargetRotation = true;
        TargetRotationSlider.Value = next;
        TargetRotationBox.Text = $"{next:0}°";
        _isUpdatingTargetRotation = false;
    }

    private void GodModeCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleGodMode(GodModeCheck.IsChecked == true);

    private void NoHitCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleNoHit(NoHitCheck.IsChecked == true);

    private void OneHitKillCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleOneHitKill(OneHitKillCheck.IsChecked == true);

    private void InvisibleCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleInvisible(InvisibleCheck.IsChecked == true);

    private void WarpAnywhereCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleWarpAnywhere(WarpAnywhereCheck.IsChecked == true);

    private void UnlockBonfiresCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleUnlockBonfires(UnlockBonfiresCheck.IsChecked == true);

    private void IncludeStatsCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleIncludeStats(IncludeStatsCheck.IsChecked == true);

    private void SavePos1_Click(object sender, RoutedEventArgs e) =>
        _engine.SavePlayerPosition(0);

    private void RestorePos1_Click(object sender, RoutedEventArgs e) =>
        _engine.RestorePlayerPosition(0);

    private void SavePos2_Click(object sender, RoutedEventArgs e) =>
        _engine.SavePlayerPosition(1);

    private void RestorePos2_Click(object sender, RoutedEventArgs e) =>
        _engine.RestorePlayerPosition(1);

    private void InstantBossFightCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleInstantBossFight(InstantBossFightCheck.IsChecked == true);

    private void UnlockEverdarksCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleUnlockEverdarks(UnlockEverdarksCheck.IsChecked == true);

    private void UnlimitedAbilitiesCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleUnlimitedAbilities(UnlimitedAbilitiesCheck.IsChecked == true);

    private void ReturnRoundtable_Click(object sender, RoutedEventArgs e) =>
        _engine.WarpToRoundtableHold();

    private void WarpLastBonfire_Click(object sender, RoutedEventArgs e) =>
        _engine.WarpToLastBonfire();

    private void RestoreHumanForm_Click(object sender, RoutedEventArgs e) =>
        _engine.RestoreDesHumanForm();

    private void DrawHitboxesCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleDrawHitboxes(DrawHitboxesCheck.IsChecked == true);

    private void DrawRagdollCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleDrawRagdoll(DrawRagdollCheck.IsChecked == true);

    private void DrawCollisionCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleDrawCollision(DrawCollisionCheck.IsChecked == true);

    private void DrawGeometryCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleDrawGeometry(DrawGeometryCheck.IsChecked == true);

    private void HideMapCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleHideMap(HideMapCheck.IsChecked == true);

    private void HideCharactersCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleHideCharacters(HideCharactersCheck.IsChecked == true);

    private void HideSfxCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleHideSfx(HideSfxCheck.IsChecked == true);

    private void HideObjectsCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleHideObjects(HideObjectsCheck.IsChecked == true);

    private void HideGrassCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleHideGrass(HideGrassCheck.IsChecked == true);

    private void HideExtraObjectsCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleHideExtraObjects(HideExtraObjectsCheck.IsChecked == true);

    private void MoveCamToPlayer_Click(object sender, RoutedEventArgs e) => _engine.MoveCamToPlayer();
    private void MovePlayerToCam_Click(object sender, RoutedEventArgs e) => _engine.MovePlayerToCam();
    private void FrameStep_Click(object sender, RoutedEventArgs e) => _engine.StepSingleFrame();

    private void UnlimitedRotCheck_Click(object sender, RoutedEventArgs e)
    {
        AppConfig.Current.ActiveGame.CamUnlimitedRotation = UnlimitedRotCheck.IsChecked == true;
        AppConfig.Current.Save();
    }

    private void RememberFreeCamPosCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleRememberFreeCamPos(RememberFreeCamPosCheck.IsChecked == true);

    private static System.Windows.Media.Imaging.BitmapImage? _tryaskaImg;
    private System.Windows.Media.Imaging.BitmapImage? _rareLogoImg;
    private static readonly Random _easterRng = new();
    private static readonly string[] RareLogoUris =
    [
        "pack://application:,,,/Assets/cat_logo_1.jpg",
        "pack://application:,,,/Assets/cat_logo_2.jpg",
        "pack://application:,,,/Assets/cat_logo_3.jpg"
    ];

    private void TryRollLogoEasterEgg()
    {
        if (_easterRng.Next(100) != 0) return;
        try
        {
            var bmp = new System.Windows.Media.Imaging.BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(RareLogoUris[_easterRng.Next(RareLogoUris.Length)], UriKind.Absolute);
            bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            _rareLogoImg = bmp;
            AppLogoImage.Source = bmp;
            AppLogoBorder.Cursor = System.Windows.Input.Cursors.Hand;
        }
        catch { }
    }

    private void AppLogo_Click(object sender, MouseButtonEventArgs e)
    {
        if (_rareLogoImg == null || EasterOverlayCanvas == null) return;
        try
        {
            var pt = e.GetPosition(EasterOverlayCanvas);
            const double imgW = 108;
            const double imgH = 108;

            var brush = new ImageBrush(_rareLogoImg)
            {
                Stretch = Stretch.UniformToFill,
                Opacity = 0
            };
            var rect = new System.Windows.Shapes.Rectangle
            {
                Width = imgW,
                Height = imgH,
                RadiusX = 8,
                RadiusY = 8,
                Fill = brush,
                IsHitTestVisible = false,
                RenderTransformOrigin = new System.Windows.Point(0.5, 0.5)
            };
            RenderOptions.SetBitmapScalingMode(rect, BitmapScalingMode.HighQuality);

            double left = Compat.Clamp(pt.X - 10, 8, Math.Max(8, EasterOverlayCanvas.ActualWidth - imgW - 8));
            double top = Math.Max(8, pt.Y + 6);
            System.Windows.Controls.Canvas.SetLeft(rect, left);
            System.Windows.Controls.Canvas.SetTop(rect, top);

            double driftX = 22.0 + _easterRng.NextDouble() * 28.0;
            double driftY = 34.0 + _easterRng.NextDouble() * 22.0;
            double endAngle = (_easterRng.Next(2) == 0 ? -1.0 : 1.0) * (6.0 + _easterRng.NextDouble() * 8.0);

            var rt = new RotateTransform(0);
            var tt = new TranslateTransform(0, -4);
            var tg = new TransformGroup();
            tg.Children.Add(rt);
            tg.Children.Add(tt);
            rect.RenderTransform = tg;
            EasterOverlayCanvas.Children.Add(rect);

            var dur = TimeSpan.FromMilliseconds(1050);
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };

            var moveY = new System.Windows.Media.Animation.DoubleAnimation { From = -4, To = driftY, Duration = dur, EasingFunction = ease };
            var moveX = new System.Windows.Media.Animation.DoubleAnimation { From = 0, To = driftX, Duration = dur, EasingFunction = ease };
            var rotAnim = new System.Windows.Media.Animation.DoubleAnimation { From = 0, To = endAngle, Duration = dur, EasingFunction = ease };

            var fadeAnim = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames
            {
                FillBehavior = System.Windows.Media.Animation.FillBehavior.HoldEnd
            };
            fadeAnim.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0.0, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.Zero)));
            fadeAnim.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1.0, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(110))));
            fadeAnim.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0.95, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(580))));
            fadeAnim.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0.0, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1050))));
            fadeAnim.Completed += (_, _) => EasterOverlayCanvas.Children.Remove(rect);

            tt.BeginAnimation(TranslateTransform.YProperty, moveY);
            tt.BeginAnimation(TranslateTransform.XProperty, moveX);
            rt.BeginAnimation(RotateTransform.AngleProperty, rotAnim);
            brush.BeginAnimation(Brush.OpacityProperty, fadeAnim);
        }
        catch { }
    }

    private void ShakeEaster_Click(object sender, MouseButtonEventArgs e)
    {
        if (!Loc.IsRu || EasterOverlayCanvas == null) return;

        // For the CheckBox, only trigger when clicking on the text area (to the right of the 20px box)
        if (sender is System.Windows.Controls.CheckBox cb && e.GetPosition(cb).X < 22)
            return;

        try
        {
            if (_tryaskaImg == null)
            {
                var bmp = new System.Windows.Media.Imaging.BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri("pack://application:,,,/Assets/tryaska.jpg", UriKind.Absolute);
                bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                _tryaskaImg = bmp;
            }

            var pt = e.GetPosition(EasterOverlayCanvas);
            const double imgW = 64;
            const double imgH = 54;

            var brush = new ImageBrush(_tryaskaImg)
            {
                Stretch = Stretch.UniformToFill,
                Opacity = 0
            };
            var rect = new System.Windows.Shapes.Rectangle
            {
                Width = imgW,
                Height = imgH,
                RadiusX = 5,
                RadiusY = 5,
                Fill = brush,
                IsHitTestVisible = false,
                RenderTransformOrigin = new System.Windows.Point(0.5, 0.5)
            };
            RenderOptions.SetBitmapScalingMode(rect, BitmapScalingMode.HighQuality);

            double left = Compat.Clamp(pt.X - imgW * 0.5, 8, Math.Max(8, EasterOverlayCanvas.ActualWidth - imgW - 8));
            double top = Math.Max(8, pt.Y - imgH - 2);
            System.Windows.Controls.Canvas.SetLeft(rect, left);
            System.Windows.Controls.Canvas.SetTop(rect, top);

            // Randomize horizontal drift (left or right) and subtle tilt
            double sign = _easterRng.Next(2) == 0 ? -1.0 : 1.0;
            double driftX = sign * (14.0 + _easterRng.NextDouble() * 20.0);
            double driftY = -(38.0 + _easterRng.NextDouble() * 16.0);
            double endAngle = sign * (5.0 + _easterRng.NextDouble() * 7.0);

            var rt = new RotateTransform(0);
            var tt = new TranslateTransform(0, 4);
            var tg = new TransformGroup();
            tg.Children.Add(rt);
            tg.Children.Add(tt);
            rect.RenderTransform = tg;
            EasterOverlayCanvas.Children.Add(rect);

            var dur = TimeSpan.FromMilliseconds(950);
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };

            var moveY = new System.Windows.Media.Animation.DoubleAnimation { From = 4, To = driftY, Duration = dur, EasingFunction = ease };
            var moveX = new System.Windows.Media.Animation.DoubleAnimation { From = 0, To = driftX, Duration = dur, EasingFunction = ease };
            var rotAnim = new System.Windows.Media.Animation.DoubleAnimation { From = 0, To = endAngle, Duration = dur, EasingFunction = ease };

            var fadeAnim = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames
            {
                FillBehavior = System.Windows.Media.Animation.FillBehavior.HoldEnd
            };
            fadeAnim.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0.0, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.Zero)));
            fadeAnim.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1.0, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(110))));
            fadeAnim.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0.95, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(520))));
            fadeAnim.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0.0, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(950))));
            fadeAnim.Completed += (_, _) => EasterOverlayCanvas.Children.Remove(rect);

            tt.BeginAnimation(TranslateTransform.YProperty, moveY);
            tt.BeginAnimation(TranslateTransform.XProperty, moveX);
            rt.BeginAnimation(RotateTransform.AngleProperty, rotAnim);
            brush.BeginAnimation(Brush.OpacityProperty, fadeAnim);
        }
        catch { }
    }

    private void CamShakeCheck_Click(object sender, RoutedEventArgs e)
    {
        AppConfig.Current.ActiveGame.CamShakeEnabled = CamShakeCheck.IsChecked == true;
        AppConfig.Current.Save();
    }

    private void CamSaveSlot_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button b && int.TryParse(b.Tag?.ToString(), out int slot))
            _engine.SaveCameraSlot(slot);
    }

    private void CamLoadSlot_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button b && int.TryParse(b.Tag?.ToString(), out int slot))
            _engine.RestoreCameraSlot(slot);
    }

    private void DollyAddNode_Click(object sender, RoutedEventArgs e) => _engine.AddPathNode();
    private void DollyRemoveLast_Click(object sender, RoutedEventArgs e) => _engine.RemoveLastPathNode();
    private void DollyClear_Click(object sender, RoutedEventArgs e) => _engine.ClearPathNodes();
    private void DollyPlay_Click(object sender, RoutedEventArgs e) => _engine.TogglePathPlayback();
    private void DollyPause_Click(object sender, RoutedEventArgs e) => _engine.PathEngine.TogglePause();
    private void DollyRestart_Click(object sender, RoutedEventArgs e) => _engine.PathEngine.Restart();

    private void DollyOptionsCheck_Click(object sender, RoutedEventArgs e)
    {
        var cfg = AppConfig.Current.ActiveGame;
        cfg.CamPathLoop = DollyLoopCheck.IsChecked == true;
        cfg.CamPathEasing = DollyEasingCheck.IsChecked == true;
        AppConfig.Current.Save();
    }

    private void HideHudCheck_Click(object sender, RoutedEventArgs e) => _engine.ToggleHideHud(HideHudCheck.IsChecked == true);
    private void NoVignetteCheck_Click(object sender, RoutedEventArgs e) => _engine.ToggleNoVignette(NoVignetteCheck.IsChecked == true);
    private void NoBlurCheck_Click(object sender, RoutedEventArgs e) => _engine.ToggleNoBlur(NoBlurCheck.IsChecked == true);
    private void NoCaCheck_Click(object sender, RoutedEventArgs e) => _engine.ToggleNoChromaticAberration(NoCaCheck.IsChecked == true);
    private void NoBlackBarsCheck_Click(object sender, RoutedEventArgs e) => _engine.ToggleNoBlackBars(NoBlackBarsCheck.IsChecked == true);
    private void HigherLodsCheck_Click(object sender, RoutedEventArgs e) => _engine.ToggleHigherLods(HigherLodsCheck.IsChecked == true);
    private void BlockModHotkeysCheck_Click(object sender, RoutedEventArgs e) => _engine.ToggleBlockModHotkeys(BlockModHotkeysCheck.IsChecked == true);
    private void UnlockFpsCheck_Click(object sender, RoutedEventArgs e) => _engine.ToggleUnlockFps(UnlockFpsCheck.IsChecked == true);
    private void FreezeTimeCheck_Click(object sender, RoutedEventArgs e) => _engine.ToggleFreezeTime(FreezeTimeCheck.IsChecked == true);
    private void CamFollowPlayerCheck_Click(object sender, RoutedEventArgs e) => _engine.ToggleCamFollowPlayer(CamFollowPlayerCheck.IsChecked == true);
    private void CamLockAngleCheck_Click(object sender, RoutedEventArgs e) => _engine.ToggleCamLockAngle(CamLockAngleCheck.IsChecked == true);
    private void CamLookAtTargetCheck_Click(object sender, RoutedEventArgs e) => _engine.ToggleCamLookAtTarget(CamLookAtTargetCheck.IsChecked == true);

    private void TimePreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button b &&
            float.TryParse(b.Tag?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out float hours))
        {
            _engine.SetTimeOfDay(hours);
            SyncSlidersFromConfig();
        }
    }

    private static readonly (sbyte Type, string Name)[] WeatherPresets =
    [
        (0, "Default"),
        (1, "Rainy"),
        (2, "Snowy"),
        (3, "Windy rain"),
        (4, "Foggy"),
        (6, "Flat clouds"),
        (12, "Windy puffy clouds"),
        (15, "Rainy heavy fog"),
        (17, "Scattered rain"),
    ];

    private static string GetWeatherName(sbyte type)
    {
        foreach (var (t, name) in WeatherPresets)
            if (t == type) return name;
        return "Default";
    }

    private void WeatherMenuBtn_Click(object sender, RoutedEventArgs e)
    {
        if (WeatherPopup.IsOpen)
        {
            WeatherPopup.IsOpen = false;
            return;
        }

        WeatherPopupItems.Children.Clear();
        sbyte cur = _engine.CurrentWeatherType;
        var accent = (SolidColorBrush)System.Windows.Application.Current.Resources["AccentBrush"];
        var accentDim = Freeze(Color.FromArgb(36, accent.Color.R, accent.Color.G, accent.Color.B));
        var textBrush = (Brush)FindResource("TextBrush");

        for (int i = 0; i < WeatherPresets.Length; i++)
        {
            var (wType, wName) = WeatherPresets[i];
            bool active = wType == cur;
            var btn = new System.Windows.Controls.Button
            {
                Content = Loc.T(wName),
                Padding = new Thickness(10, 5, 10, 5),
                Margin = i > 0 ? new Thickness(0, 2, 0, 0) : new Thickness(0),
                HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
                FontSize = 11.5,
                BorderThickness = new Thickness(0),
                Foreground = active ? accent : textBrush,
                Background = active ? accentDim : System.Windows.Media.Brushes.Transparent,
            };
            btn.Click += (_, _) =>
            {
                WeatherPopup.IsOpen = false;
                _engine.SetWeather(wType);
            };
            WeatherPopupItems.Children.Add(btn);
        }

        WeatherPopup.IsOpen = true;
    }

    private void WeatherPopup_Opened(object? sender, EventArgs e) => WeatherChevronRotate.Angle = 180;
    private void WeatherPopup_Closed(object? sender, EventArgs e) => WeatherChevronRotate.Angle = 0;
    private void WeatherReset_Click(object sender, RoutedEventArgs e) => _engine.SetWeather(0);

    private BossEntry? _selectedBoss;
    private int _confirmRespawnAllUntil;
    private int _bossStatusHideAt;

    private void BossSelectBtn_Click(object sender, RoutedEventArgs e)
    {
        if (BossPopup.IsOpen)
        {
            BossPopup.IsOpen = false;
            return;
        }
        BossSearchBox.Text = "";
        BossSearchPlaceholder.Visibility = Visibility.Visible;
        RebuildBossPopupItems("");
        BossPopup.IsOpen = true;
    }

    private void BossPopup_Opened(object? sender, EventArgs e)
    {
        BossChevronRotate.Angle = 180;
        Dispatcher.BeginInvoke(() => BossSearchBox.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    private void BossPopup_Closed(object? sender, EventArgs e) => BossChevronRotate.Angle = 0;

    private void BossSearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        string q = BossSearchBox.Text ?? "";
        BossSearchPlaceholder.Visibility = string.IsNullOrEmpty(q) ? Visibility.Visible : Visibility.Collapsed;
        RebuildBossPopupItems(q);
    }

    private static readonly HashSet<string> MasterpieceBossIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "dsr_manus", "ds2_darklurker", "bb_laurence", "ds3_demon_prince", "sek_doh", "er_158"
    };

    private static readonly HashSet<string> TrashBossIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "dsr_gwyn", "ds2_gargoyles", "bb_micolash", "ds3_halflight", "sek_isshin_ss", "er_201"
    };

    private void RebuildBossPopupItems(string query)
    {
        BossPopupItems.Children.Clear();
        var bosses = _engine.GetAvailableBosses();
        if (bosses.Count == 0) return;

        string q = query.Trim();
        string qLow = q.ToLower(CultureInfo.InvariantCulture);
        bool matchMasterpiece =
            (qLow.Length >= 3 && "\u0448\u0435\u0434\u0435\u0432\u0440".StartsWith(qLow, StringComparison.Ordinal)) ||
            qLow.Contains("\u0448\u0435\u0434\u0435\u0432\u0440") ||
            (qLow.Length >= 4 && "masterpiece".StartsWith(qLow, StringComparison.Ordinal)) ||
            qLow.Contains("masterpiece") ||
            qLow == "peak";
        bool matchTrash =
            (qLow.Length >= 3 && "\u0433\u043E\u0432\u043D\u043E".StartsWith(qLow, StringComparison.Ordinal)) ||
            qLow.Contains("\u0433\u043E\u0432\u043D\u043E") ||
            (qLow.Length >= 3 && "\u0433\u0430\u0432\u043D\u043E".StartsWith(qLow, StringComparison.Ordinal)) ||
            qLow.Contains("\u0433\u0430\u0432\u043D\u043E") ||
            (qLow.Length >= 4 && "trash".StartsWith(qLow, StringComparison.Ordinal)) ||
            qLow.Contains("trash") ||
            qLow == "shit";
        var accent = (SolidColorBrush)System.Windows.Application.Current.Resources["AccentBrush"];
        var accentDim = Freeze(Color.FromArgb(36, accent.Color.R, accent.Color.G, accent.Color.B));
        var textBrush = (Brush)FindResource("TextBrush");
        var mutedBrush = (Brush)FindResource("MutedBrush");
        var aliveBrush = Freeze(Color.FromRgb(94, 194, 105));
        var deadBrush = Freeze(Color.FromRgb(201, 74, 90));

        string? lastArea = null;
        int shown = 0;

        foreach (var boss in bosses)
        {
            if (q.Length > 0)
            {
                bool easterEggHit = (matchMasterpiece && MasterpieceBossIds.Contains(boss.Id)) ||
                                    (matchTrash && TrashBossIds.Contains(boss.Id));
                if (!easterEggHit &&
                    boss.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    boss.Area.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
            }

            if (boss.Area != lastArea)
            {
                lastArea = boss.Area;
                BossPopupItems.Children.Add(new System.Windows.Controls.TextBlock
                {
                    Text = boss.Area.ToUpperInvariant(),
                    Foreground = mutedBrush,
                    FontSize = 9.5,
                    FontWeight = FontWeights.Bold,
                    Margin = shown == 0 ? new Thickness(6, 2, 6, 3) : new Thickness(6, 8, 6, 3)
                });
            }

            bool isSelected = _selectedBoss == boss;
            bool? defeated = _engine.IsBossDefeated(boss);

            var row = new System.Windows.Controls.Grid();
            row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });

            var dot = new System.Windows.Shapes.Ellipse
            {
                Width = 6,
                Height = 6,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Fill = defeated == true ? deadBrush : (defeated == false ? aliveBrush : mutedBrush)
            };
            System.Windows.Controls.Grid.SetColumn(dot, 0);
            row.Children.Add(dot);

            var nameTb = new System.Windows.Controls.TextBlock
            {
                Text = boss.Name,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            System.Windows.Controls.Grid.SetColumn(nameTb, 1);
            row.Children.Add(nameTb);

            if (defeated.HasValue)
            {
                var statusTb = new System.Windows.Controls.TextBlock
                {
                    Text = Loc.T(defeated.Value ? "Defeated" : "Alive"),
                    Foreground = defeated.Value ? deadBrush : aliveBrush,
                    FontSize = 10,
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                System.Windows.Controls.Grid.SetColumn(statusTb, 2);
                row.Children.Add(statusTb);
            }

            var btn = new System.Windows.Controls.Button
            {
                Content = row,
                Padding = new Thickness(8, 5, 8, 5),
                Margin = new Thickness(0, 1, 0, 0),
                HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch,
                FontSize = 11.5,
                BorderThickness = new Thickness(0),
                Foreground = isSelected ? accent : textBrush,
                Background = isSelected ? accentDim : System.Windows.Media.Brushes.Transparent
            };
            var captured = boss;
            btn.Click += (_, _) =>
            {
                _selectedBoss = captured;
                BossSelectText.Text = $"{captured.Name} ({captured.Area})";
                BossPopup.IsOpen = false;
                RefreshUiState();
            };
            BossPopupItems.Children.Add(btn);
            shown++;
        }

        if (shown == 0)
        {
            BossPopupItems.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = Loc.T("No matching bosses"),
                Foreground = mutedBrush,
                FontSize = 11,
                Margin = new Thickness(8, 10, 8, 10),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            });
        }
    }

    private void ShowBossRespawnStatus(string message)
    {
        BossReloadAreaBtn.Content = message;
        BossReloadAreaBtn.IsEnabled = _engine.IsGameLoaded && _engine.SupportsBonfireWarp;
        BossReloadAreaBtn.Visibility = Visibility.Visible;
        _bossStatusHideAt = Environment.TickCount + 12000;
    }

    private void BossReloadArea_Click(object sender, RoutedEventArgs e)
    {
        _bossStatusHideAt = 0;
        BossReloadAreaBtn.Visibility = Visibility.Collapsed;
        if (_engine.SupportsBonfireWarp)
            _engine.WarpToLastBonfire();
    }

    private void RespawnBoss_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedBoss == null) return;
        if (_engine.RespawnBoss(_selectedBoss))
            ShowBossRespawnStatus(Loc.T("Done — reload area"));
    }

    private void RespawnAllBosses_Click(object sender, RoutedEventArgs e)
    {
        if (_confirmRespawnAllUntil == 0 || Environment.TickCount > _confirmRespawnAllUntil)
        {
            _confirmRespawnAllUntil = Environment.TickCount + 3500;
            RespawnAllBossesBtn.Content = Loc.T("Confirm? (Click again)");
            return;
        }
        _confirmRespawnAllUntil = 0;
        RespawnAllBossesBtn.Content = Loc.T("Respawn All Bosses");
        int count = _engine.RespawnAllBosses();
        if (count > 0)
            ShowBossRespawnStatus(Loc.T("All reset — reload area"));
    }

    private UpdateInfo? _pendingUpdate;

    private async Task CheckForUpdatesIfEnabledAsync()
    {
        if (!AppConfig.Current.AutoCheckUpdates || !UpdateService.IsConfigured) return;
        var info = await UpdateService.CheckForUpdateAsync();
        if (info == null) return;
        _pendingUpdate = info;
        UpdateBannerBtn.Content = Loc.IsRu ? $"Обновить → {info.TagName}"
                                : Loc.IsUk ? $"Оновити → {info.TagName}"
                                : $"Update → {info.TagName}";
        UpdateBannerBtn.ToolTip = string.IsNullOrWhiteSpace(info.ReleaseNotes)
            ? info.HtmlUrl
            : info.ReleaseNotes;
        UpdateBannerBtn.Visibility = Visibility.Visible;
    }

    private void AutoUpdateCheck_Click(object sender, RoutedEventArgs e)
    {
        bool enabled = AutoUpdateCheck.IsChecked == true;
        AppConfig.Current.AutoCheckUpdates = enabled;
        AppConfig.Current.Save();
        if (enabled && _pendingUpdate == null)
            _ = CheckForUpdatesIfEnabledAsync();
    }

    private async void UpdateBannerBtn_Click(object sender, RoutedEventArgs e)
    {
        var info = _pendingUpdate;
        if (info == null) return;
        string prompt = Loc.IsRu
            ? $"Доступна версия {info.TagName} (текущая {UpdateService.CurrentVersionDisplay}).\nСкачать и обновить MeoTool сейчас?"
            : Loc.IsUk
                ? $"Доступна версія {info.TagName} (поточна {UpdateService.CurrentVersionDisplay}).\nЗавантажити та оновити MeoTool зараз?"
                : $"Version {info.TagName} is available (current {UpdateService.CurrentVersionDisplay}).\nDownload and update MeoTool now?";
        if (MessageBox.Show(this, prompt, "MeoTool", MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes)
            return;

        UpdateBannerBtn.IsEnabled = false;
        var (ok, msg) = await UpdateService.DownloadAndApplyUpdateAsync(info);
        if (ok)
        {
            Close();
        }
        else
        {
            UpdateBannerBtn.IsEnabled = true;
            MessageBox.Show(this, msg, "MeoTool", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void AlwaysOnTopCheck_Click(object sender, RoutedEventArgs e)
    {
        Topmost = AlwaysOnTopCheck.IsChecked == true;
        AppConfig.Current.AlwaysOnTop = Topmost;
        AppConfig.Current.Save();
    }

    private void HotkeysRequireFocusCheck_Click(object sender, RoutedEventArgs e)
    {
        AppConfig.Current.HotkeysRequireGameFocus = HotkeysRequireFocusCheck.IsChecked == true;
        AppConfig.Current.Save();
    }

    private void BlockGameHotkeyInputsCheck_Click(object sender, RoutedEventArgs e)
    {
        AppConfig.Current.BlockGameHotkeyInputs = BlockGameHotkeyInputsCheck.IsChecked == true;
        AppConfig.Current.Save();
    }

    private void SkipIntroCheck_Click(object sender, RoutedEventArgs e)
    {
        bool enabled = SkipIntroCheck.IsChecked == true;
        AppConfig.Current.SkipIntroLogos = enabled;
        AppConfig.Current.Save();
        _engine.ApplyNoLogo(enabled);
    }

    private void BorderlessWindowCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleBorderlessWindow(BorderlessWindowCheck.IsChecked == true);

    private void FasterMenuCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleFasterMenu(FasterMenuCheck.IsChecked == true);

    private void DisableDoubleClickCheck_Click(object sender, RoutedEventArgs e) =>
        _engine.ToggleDisableDoubleClick(DisableDoubleClickCheck.IsChecked == true);

    private void SyncSlidersFromConfig()
    {
        _isUpdatingSliders = true;
        var cfg = AppConfig.Current.ActiveGame;
        FreeCamSpeedSlider.Value = Compat.Clamp(cfg.FreeCamSpeed, FreeCamSpeedSlider.Minimum, FreeCamSpeedSlider.Maximum);
        NoclipSpeedSlider.Value = Compat.Clamp(cfg.NoclipSpeed, NoclipSpeedSlider.Minimum, NoclipSpeedSlider.Maximum);
        PlayerDamageSlider.Value = Compat.Clamp(cfg.PlayerDamageMultiplier, PlayerDamageSlider.Minimum, PlayerDamageSlider.Maximum);
        LookSensSlider.Value = Compat.Clamp(cfg.MouseSensitivity, LookSensSlider.Minimum, LookSensSlider.Maximum);
        GameSpeedSlider.Value = Compat.Clamp(cfg.GameSpeedValue, GameSpeedSlider.Minimum, GameSpeedSlider.Maximum);
        float fov = cfg.FovValue > 0f ? cfg.FovValue : _engine.ActiveProfile.DefaultFov;
        FovSlider.Value = Compat.Clamp(fov, FovSlider.Minimum, FovSlider.Maximum);
        CamMoveSmoothSlider.Value = Compat.Clamp(cfg.CamMoveSmoothing, CamMoveSmoothSlider.Minimum, CamMoveSmoothSlider.Maximum);
        CamLookSmoothSlider.Value = Compat.Clamp(cfg.CamLookSmoothing, CamLookSmoothSlider.Minimum, CamLookSmoothSlider.Maximum);
        CamFovSmoothSlider.Value = Compat.Clamp(cfg.CamFovSmoothing, CamFovSmoothSlider.Minimum, CamFovSmoothSlider.Maximum);
        CamShakeAmpSlider.Value = Compat.Clamp(cfg.CamShakeAmplitude, CamShakeAmpSlider.Minimum, CamShakeAmpSlider.Maximum);
        CamShakeFreqSlider.Value = Compat.Clamp(cfg.CamShakeFrequency, CamShakeFreqSlider.Minimum, CamShakeFreqSlider.Maximum);
        DollyDurationSlider.Value = Compat.Clamp(cfg.CamPathDuration, DollyDurationSlider.Minimum, DollyDurationSlider.Maximum);
        TimeOfDaySlider.Value = Compat.Clamp(cfg.SavedTimeOfDay, TimeOfDaySlider.Minimum, TimeOfDaySlider.Maximum);
        RefreshNumericBoxes();
        _isUpdatingSliders = false;
    }

    private void RefreshNumericBoxes()
    {
        var cfg = AppConfig.Current.ActiveGame;
        FreeCamSpeedBox.Text = cfg.FreeCamSpeed.ToString("0.##", CultureInfo.InvariantCulture);
        NoclipSpeedBox.Text = cfg.NoclipSpeed.ToString("0.##", CultureInfo.InvariantCulture);
        PlayerDamageBox.Text = cfg.PlayerDamageMultiplier.ToString("0.##", CultureInfo.InvariantCulture);
        LookSensBox.Text = cfg.MouseSensitivity.ToString("0.##", CultureInfo.InvariantCulture);
        GameSpeedBox.Text = cfg.GameSpeedValue.ToString("0.##", CultureInfo.InvariantCulture);
        float fov = cfg.FovValue > 0f ? cfg.FovValue : _engine.ActiveProfile.DefaultFov;
        FovBox.Text = fov.ToString("0.#", CultureInfo.InvariantCulture);
        CamMoveSmoothBox.Text = cfg.CamMoveSmoothing.ToString("0.##", CultureInfo.InvariantCulture);
        CamLookSmoothBox.Text = cfg.CamLookSmoothing.ToString("0.##", CultureInfo.InvariantCulture);
        CamFovSmoothBox.Text = cfg.CamFovSmoothing.ToString("0.##", CultureInfo.InvariantCulture);
        CamShakeAmpBox.Text = cfg.CamShakeAmplitude.ToString("0.##", CultureInfo.InvariantCulture);
        CamShakeFreqBox.Text = cfg.CamShakeFrequency.ToString("0.##", CultureInfo.InvariantCulture);
        DollyDurationBox.Text = cfg.CamPathDuration.ToString("0.#", CultureInfo.InvariantCulture);
        int totalMin = (int)Math.Round(Compat.Clamp(cfg.SavedTimeOfDay, 0f, 23.99f) * 60f);
        TimeOfDayText.Text = $"{(totalMin / 60) % 24:00}:{totalMin % 60:00}";
    }

    private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isUpdatingSliders) return;
        var cfg = AppConfig.Current.ActiveGame;
        if (ReferenceEquals(sender, FreeCamSpeedSlider))
            cfg.FreeCamSpeed = (float)Math.Round(FreeCamSpeedSlider.Value, 2);
        else if (ReferenceEquals(sender, NoclipSpeedSlider))
            cfg.NoclipSpeed = (float)Math.Round(NoclipSpeedSlider.Value, 2);
        else if (ReferenceEquals(sender, PlayerDamageSlider))
        {
            float val = (float)Math.Round(PlayerDamageSlider.Value, 2);
            cfg.PlayerDamageMultiplier = MathF.Abs(val - 1.0f) < 0.03f ? 1.0f : val;
            _engine.UpdatePlayerDamageMultiplier(cfg.PlayerDamageMultiplier);
        }
        else if (ReferenceEquals(sender, LookSensSlider))
        {
            cfg.MouseSensitivity = (float)Math.Round(LookSensSlider.Value, 2);
            cfg.GamepadStickSensitivity = cfg.MouseSensitivity;
        }
        else if (ReferenceEquals(sender, GameSpeedSlider))
        {
            cfg.GameSpeedValue = (float)Math.Round(GameSpeedSlider.Value, 2);
            _engine.UpdateGameSpeedIfActive(cfg.GameSpeedValue);
        }
        else if (ReferenceEquals(sender, FovSlider))
        {
            float val = (float)Math.Round(FovSlider.Value, 1);
            cfg.FovValue = MathF.Abs(val - _engine.ActiveProfile.DefaultFov) < 0.05f ? 0f : val;
            _engine.UpdateFov(cfg.FovValue);
        }
        else if (ReferenceEquals(sender, CamMoveSmoothSlider))
            cfg.CamMoveSmoothing = (float)Math.Round(CamMoveSmoothSlider.Value, 2);
        else if (ReferenceEquals(sender, CamLookSmoothSlider))
            cfg.CamLookSmoothing = (float)Math.Round(CamLookSmoothSlider.Value, 2);
        else if (ReferenceEquals(sender, CamFovSmoothSlider))
            cfg.CamFovSmoothing = (float)Math.Round(CamFovSmoothSlider.Value, 2);
        else if (ReferenceEquals(sender, CamShakeAmpSlider))
            cfg.CamShakeAmplitude = (float)Math.Round(CamShakeAmpSlider.Value, 2);
        else if (ReferenceEquals(sender, CamShakeFreqSlider))
            cfg.CamShakeFrequency = (float)Math.Round(CamShakeFreqSlider.Value, 2);
        else if (ReferenceEquals(sender, DollyDurationSlider))
            cfg.CamPathDuration = (float)Math.Round(DollyDurationSlider.Value, 1);
        else if (ReferenceEquals(sender, TimeOfDaySlider))
        {
            float hrs = (float)Math.Round(TimeOfDaySlider.Value, 2);
            _engine.SetTimeOfDay(hrs);
        }

        _configSaveTimer.Stop();
        _configSaveTimer.Start();
        RefreshNumericBoxes();
    }

    private void NumericBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter || e.Key == Key.Escape)
        {
            NumericBox_Commit(sender, e);
            Keyboard.ClearFocus();
        }
    }

    private void NumericBox_Commit(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox tb || tb.Tag is not string tag) return;
        string raw = tb.Text.Trim().TrimEnd('%', '°').Trim().Replace(',', '.');
        if (!float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float val))
        {
            RefreshNumericBoxes();
            return;
        }

        var cfg = AppConfig.Current.ActiveGame;
        switch (tag)
        {
            case "FreeCamSpeed":
                cfg.FreeCamSpeed = Compat.Clamp(val, 0.05f, 500f);
                break;
            case "NoclipSpeed":
                cfg.NoclipSpeed = Compat.Clamp(val, 0.05f, 500f);
                break;
            case "PlayerDamage":
                cfg.PlayerDamageMultiplier = Compat.Clamp(val, 0f, 1000f);
                _engine.UpdatePlayerDamageMultiplier(cfg.PlayerDamageMultiplier);
                break;
            case "PlayerHp":
                int hpPct = Math.Max(1, Math.Min(100, (int)Math.Round(val)));
                _engine.SetPlayerHpPercent(hpPct);
                _isUpdatingPlayerHp = true;
                try
                {
                    PlayerHpSlider.Value = hpPct;
                    PlayerHpBox.Text = $"{hpPct}%";
                }
                finally { _isUpdatingPlayerHp = false; }
                return;
            case "LookSens":
                cfg.MouseSensitivity = Compat.Clamp(val, 0.05f, 20f);
                cfg.GamepadStickSensitivity = cfg.MouseSensitivity;
                break;
            case "GameSpeed":
                cfg.GameSpeedValue = Compat.Clamp(val, 0.05f, 20f);
                _engine.UpdateGameSpeedIfActive(cfg.GameSpeedValue);
                break;
            case "Fov":
                float clampedFov = Compat.Clamp(val, 15f, 130f);
                cfg.FovValue = MathF.Abs(clampedFov - _engine.ActiveProfile.DefaultFov) < 0.05f ? 0f : clampedFov;
                _engine.UpdateFov(cfg.FovValue);
                break;
            case "CamMoveSmooth":
                cfg.CamMoveSmoothing = Compat.Clamp(val, 0f, 0.95f);
                break;
            case "CamLookSmooth":
                cfg.CamLookSmoothing = Compat.Clamp(val, 0f, 0.95f);
                break;
            case "CamFovSmooth":
                cfg.CamFovSmoothing = Compat.Clamp(val, 0f, 0.95f);
                break;
            case "CamShakeAmp":
                cfg.CamShakeAmplitude = Compat.Clamp(val, 0f, 5f);
                break;
            case "CamShakeFreq":
                cfg.CamShakeFrequency = Compat.Clamp(val, 0.1f, 10f);
                break;
            case "DollyDuration":
                cfg.CamPathDuration = Compat.Clamp(val, 0.25f, 300f);
                break;
            case "TargetSpeed":
                float spd = Compat.Clamp(val, 0f, 10f);
                _engine.Target.SetTargetSpeed(spd);
                _isUpdatingTargetSpeed = true;
                TargetSpeedSlider.Value = Compat.Clamp(spd, TargetSpeedSlider.Minimum, TargetSpeedSlider.Maximum);
                TargetSpeedBox.Text = spd.ToString("0.##", CultureInfo.InvariantCulture);
                _isUpdatingTargetSpeed = false;
                return;
            case "TargetRotation":
                float deg = ((val % 360f) + 360f) % 360f;
                _engine.Target.SetTargetYawDegrees(deg);
                _isUpdatingTargetRotation = true;
                TargetRotationSlider.Value = deg;
                TargetRotationBox.Text = $"{Math.Round(deg):0}°";
                _isUpdatingTargetRotation = false;
                return;
        }

        AppConfig.Current.Save();
        SyncSlidersFromConfig();
    }

    private void InitHotkeyDefinitionsAndUi()
    {
        _hotkeyDefs.Clear();

        void Add(string group, string id, string label, Action cb, Func<bool>? isSupported = null) =>
            _hotkeyDefs.Add((group, id, label, cb, g => g.GetHotkey(id), (g, vk) => g.SetHotkey(id, vk), isSupported));

        void AddMove(string id, string label, Func<GameSettings, int> getVk, Action<GameSettings, int> setVk) =>
            _hotkeyDefs.Add(("MOVEMENT", id, label, null, getVk, setVk, null));

        // Camera
        Add("CAMERA", "FreeCam", "Toggle Free Cam", () => _engine.ToggleFreeCam(!_engine.IsFreeCamEnabled));
        Add("CAMERA", "FreezeWorld", "Freeze World", () => _engine.ToggleFreezeWorld(!_engine.IsFreezeWorldEnabled));
        Add("CAMERA", "GameSpeed", "Toggle Game Speed", () => _engine.ToggleGameSpeed(!_engine.IsGameSpeedEnabled));
        Add("CAMERA", "CamToPlayer", "Cam → Player", () => _engine.MoveCamToPlayer());
        Add("CAMERA", "PlayerToCam", "Player → Cam", () => _engine.MovePlayerToCam());
        Add("CAMERA", "AllowPlayerMove", "Allow Player Move", () => _engine.ToggleAllowPlayerMovement(!_engine.IsAllowPlayerMovementEnabled));
        Add("CAMERA", "RememberFreeCamPos", "Keep Position", () => _engine.ToggleRememberFreeCamPos(!_engine.IsRememberFreeCamPosEnabled));
        Add("CAMERA", "CamFollowPlayer", "Follow Player", () => _engine.ToggleCamFollowPlayer(!_engine.IsCamFollowPlayerEnabled));
        Add("CAMERA", "CamLockAngle", "Lock Angle", () => _engine.ToggleCamLockAngle(!_engine.IsCamLockAngleEnabled));
        Add("CAMERA", "CamLookAtTarget", "Lock on Target", () => { if (_engine.SupportsFreeCamTargetLock) _engine.ToggleCamLookAtTarget(!_engine.IsCamLookAtTargetEnabled); }, () => _engine.SupportsFreeCamTargetLock);
        Add("CAMERA", "DisableCamAutoRotate", "No Auto-Rotate", () => { if (_engine.SupportsDisableCamAutoRotate) _engine.ToggleDisableCamAutoRotate(!_engine.IsDisableCamAutoRotateEnabled); }, () => _engine.SupportsDisableCamAutoRotate);
        Add("CAMERA", "Frameskip", "Frameskip (+1 Frame)", () => _engine.StepSingleFrame());
        Add("CAMERA", "CamShake", "Toggle Camera Shake", () => { AppConfig.Current.ActiveGame.CamShakeEnabled = !AppConfig.Current.ActiveGame.CamShakeEnabled; AppConfig.Current.Save(); RefreshUiState(); });
        Add("CAMERA", "Cam360", "360° Rotation", () => { AppConfig.Current.ActiveGame.CamUnlimitedRotation = !AppConfig.Current.ActiveGame.CamUnlimitedRotation; AppConfig.Current.Save(); RefreshUiState(); });
        Add("CAMERA", "SaveCam1", "Save Cam (Slot 1)", () => _engine.SaveCameraSlot(0));
        Add("CAMERA", "RestoreCam1", "Restore Cam (Slot 1)", () => _engine.RestoreCameraSlot(0));
        Add("CAMERA", "SaveCam2", "Save Cam (Slot 2)", () => _engine.SaveCameraSlot(1));
        Add("CAMERA", "RestoreCam2", "Restore Cam (Slot 2)", () => _engine.RestoreCameraSlot(1));
        Add("CAMERA", "SaveCam3", "Save Cam (Slot 3)", () => _engine.SaveCameraSlot(2));
        Add("CAMERA", "RestoreCam3", "Restore Cam (Slot 3)", () => _engine.RestoreCameraSlot(2));
        Add("CAMERA", "DollyAddNode", "Dolly: Add Node", () => _engine.AddPathNode());
        Add("CAMERA", "DollyPlayStop", "Dolly: Play / Stop", () => _engine.TogglePathPlayback());
        Add("CAMERA", "DollyPause", "Dolly: Pause / Resume", () => { _engine.PathEngine.TogglePause(); RefreshUiState(); });
        Add("CAMERA", "DollyRestart", "Dolly: Restart", () => { if (_engine.PathEngine.IsPlaying) { _engine.PathEngine.Restart(); RefreshUiState(); } });
        Add("CAMERA", "FovZoomIn", "FOV Zoom In (-5°)", () => { _engine.AdjustFov(-5f); SyncSlidersFromConfig(); });
        Add("CAMERA", "FovZoomOut", "FOV Zoom Out (+5°)", () => { _engine.AdjustFov(5f); SyncSlidersFromConfig(); });

        // Enemy Control
        Add("ENEMY CONTROL", "TargetHook", "Track Lock-On", () => { if (_engine.SupportsEnemyTab) _engine.ToggleTargetHook(!_engine.IsTargetHookDesired); }, () => _engine.SupportsEnemyTab);
        Add("ENEMY CONTROL", "TargetFreezeHp", "Freeze Target HP", () => { if (_engine.SupportsEnemyTab) { _engine.Target.ToggleFreezeHp(!_engine.Target.IsFreezeHpEnabled); RefreshUiState(); } }, () => _engine.SupportsEnemyTab);
        Add("ENEMY CONTROL", "TargetKill", "Kill Target", () => { if (_engine.SupportsEnemyTab) _engine.Target.KillTarget(); }, () => _engine.SupportsEnemyTab);
        Add("ENEMY CONTROL", "TargetHp1", "Target HP → 1", () => { if (_engine.SupportsEnemyTab) _engine.Target.SetHp(1); }, () => _engine.SupportsEnemyTab);
        Add("ENEMY CONTROL", "TargetHpFull", "Target HP → Full", () => { if (_engine.SupportsEnemyTab) _engine.Target.SetHpPercent(1f); }, () => _engine.SupportsEnemyTab);
        Add("ENEMY CONTROL", "TargetDisableAi", "Disable Target AI", () => { if (_engine.SupportsEnemyTab) { _engine.Target.ToggleDisableAi(!_engine.Target.ReadTelemetry().IsAiDisabled); RefreshUiState(); } }, () => _engine.SupportsEnemyTab && _engine.Target.SupportsAiControl);
        Add("ENEMY CONTROL", "TargetFreeze", "Freeze Target", () => { if (_engine.SupportsEnemyTab) { _engine.Target.ToggleFreezeTarget(); RefreshUiState(); } }, () => _engine.SupportsEnemyTab && _engine.Target.SupportsSpeed);
        Add("ENEMY CONTROL", "TargetFrameStep", "Target Frame +1", () => { if (_engine.SupportsEnemyTab) { _engine.Target.StepFrozenTargetFrame(); RefreshUiState(); } }, () => _engine.SupportsEnemyTab && _engine.Target.SupportsSpeed);
        Add("ENEMY CONTROL", "TargetToPlayer", "Target → Player", () => { if (_engine.SupportsEnemyTab && _engine.Target.SupportsTransform) _engine.MoveTargetToPlayer(); }, () => _engine.SupportsEnemyTab && _engine.Target.SupportsTransform);
        Add("ENEMY CONTROL", "TargetFlip", "Flip Target (180°)", () => { if (_engine.SupportsEnemyTab && _engine.Target.SupportsTransform) TargetFlipAngle_Click(this, new RoutedEventArgs()); }, () => _engine.SupportsEnemyTab && _engine.Target.SupportsTransform);
        Add("ENEMY CONTROL", "TargetNoAttack", "Target No Attack", () => { if (_engine.SupportsEnemyTab) { _engine.Target.ToggleNoAttack(!_engine.Target.ReadTelemetry().IsNoAttack); RefreshUiState(); } }, () => _engine.SupportsEnemyTab && _engine.Target.SupportsNoAttack);
        Add("ENEMY CONTROL", "TargetDisableLookAt", "Disable Look-At", () => { if (_engine.SupportsEnemyTab && _engine.Target.SupportsDisableLookAt) { _engine.Target.ToggleDisableLookAt(!_engine.Target.ReadTelemetry().IsLookAtDisabled); RefreshUiState(); } }, () => _engine.SupportsEnemyTab && _engine.Target.SupportsDisableLookAt);
        Add("ENEMY CONTROL", "TargetRepeatLastAct", "Repeat Last Action", () => { if (_engine.SupportsEnemyTab) { _engine.Target.ToggleRepeatLastAction(!_engine.Target.IsRepeatLastActEnabled); RefreshUiState(); } }, () => _engine.SupportsEnemyTab && _engine.Target.SupportsActionControl);
        Add("ENEMY CONTROL", "TargetLoopLastAct", "Loop Last Act", () => { if (_engine.SupportsEnemyTab && _engine.Target.SupportsActionControl) TargetLoopLastAct_Click(this, new RoutedEventArgs()); }, () => _engine.SupportsEnemyTab && _engine.Target.SupportsActionControl);
        Add("ENEMY CONTROL", "TargetClearAct", "Clear Action Loop", () => { if (_engine.SupportsEnemyTab && _engine.Target.SupportsActionControl) { TargetClearAct_Click(this, new RoutedEventArgs()); RefreshUiState(); } }, () => _engine.SupportsEnemyTab && _engine.Target.SupportsActionControl);
        Add("ENEMY CONTROL", "TargetCam", "Target Cam (3rd Person)", () => { if (_engine.SupportsEnemyTab) _engine.ToggleTargetCam(!_engine.IsTargetCamEnabled); }, () => _engine.SupportsEnemyTab);

        // Player & Session
        Add("PLAYER & SESSION", "Noclip", "Toggle Noclip", () => _engine.ToggleNoclip(!_engine.IsNoclipEnabled));
        Add("PLAYER & SESSION", "GodMode", "God Mode", () => _engine.ToggleGodMode(!_engine.IsGodModeEnabled));
        Add("PLAYER & SESSION", "NoHit", "No Hit", () => _engine.ToggleNoHit(!_engine.IsNoHitEnabled));
        Add("PLAYER & SESSION", "OneHitKill", "One Hit Kill", () => { if (_engine.SupportsOneHitKill) _engine.ToggleOneHitKill(!_engine.IsOneHitKillEnabled); }, () => _engine.SupportsOneHitKill);
        Add("PLAYER & SESSION", "Invisible", "Invisible", () => { if (_engine.SupportsInvisible) _engine.ToggleInvisible(!_engine.IsInvisibleEnabled); }, () => _engine.SupportsInvisible);
        Add("PLAYER & SESSION", "WarpAnywhere", "Warp Anywhere", () => { if (_engine.SupportsWarpAnywhere) _engine.ToggleWarpAnywhere(!_engine.IsWarpAnywhereEnabled); }, () => _engine.SupportsWarpAnywhere);
        Add("PLAYER & SESSION", "UnlockBonfires", "Unlock All Bonfires", () => { if (_engine.SupportsUnlockBonfires) _engine.ToggleUnlockBonfires(!_engine.IsUnlockBonfiresEnabled); }, () => _engine.SupportsUnlockBonfires);
        Add("PLAYER & SESSION", "UnlimitedAbilities", "Unlimited Skills & Ult", () => { if (_engine.SupportsUnlimitedAbilities) _engine.ToggleUnlimitedAbilities(!_engine.IsUnlimitedAbilitiesEnabled); }, () => _engine.SupportsUnlimitedAbilities);
        Add("PLAYER & SESSION", "InstantBossFight", "Instant Boss Fight", () => { if (_engine.SupportsInstantBossFight) _engine.ToggleInstantBossFight(!_engine.IsInstantBossFightEnabled); }, () => _engine.SupportsInstantBossFight);
        Add("PLAYER & SESSION", "WarpLastBonfire", "Warp to Last Bonfire", () => { if (_engine.SupportsBonfireWarp) _engine.WarpToLastBonfire(); }, () => _engine.SupportsBonfireWarp);
        Add("PLAYER & SESSION", "RestoreHumanForm", "Restore Human Form", () => { if (_engine.SupportsRestoreHumanForm) _engine.RestoreDesHumanForm(); }, () => _engine.SupportsRestoreHumanForm);
        Add("PLAYER & SESSION", "ReturnRoundtable", "Return to Roundtable", () => { if (_engine.SupportsInstantBossFight) _engine.WarpToRoundtableHold(); }, () => _engine.SupportsInstantBossFight);
        Add("PLAYER & SESSION", "SavePos1", "Save Pos 1", () => _engine.SavePlayerPosition(0));
        Add("PLAYER & SESSION", "RestorePos1", "Restore Pos 1", () => _engine.RestorePlayerPosition(0));
        Add("PLAYER & SESSION", "SavePos2", "Save Pos 2", () => _engine.SavePlayerPosition(1));
        Add("PLAYER & SESSION", "RestorePos2", "Restore Pos 2", () => _engine.RestorePlayerPosition(1));

        // Visuals
        Add("VISUALS", "DrawHitboxes", "Show Hitboxes", () => { if (_engine.SupportsHitboxes) _engine.ToggleDrawHitboxes(!_engine.IsDrawHitboxesEnabled); }, () => _engine.SupportsHitboxes);
        Add("VISUALS", "DrawRagdoll", "Show Ragdoll", () => { if (_engine.SupportsRagdoll) _engine.ToggleDrawRagdoll(!_engine.IsDrawRagdollEnabled); }, () => _engine.SupportsRagdoll);
        Add("VISUALS", "DrawCollision", "Show Killplanes", () => { if (_engine.SupportsCollision) _engine.ToggleDrawCollision(!_engine.IsDrawCollisionEnabled); }, () => _engine.SupportsCollision);
        Add("VISUALS", "DrawGeometry", "Show Geometry", () => { if (_engine.SupportsGeometry) _engine.ToggleDrawGeometry(!_engine.IsDrawGeometryEnabled); }, () => _engine.SupportsGeometry);
        Add("VISUALS", "HideMap", "Hide Map", () => { if (_engine.SupportsHideMap) _engine.ToggleHideMap(!_engine.IsHideMapEnabled); }, () => _engine.SupportsHideMap);
        Add("VISUALS", "HideCharacters", "Hide Characters", () => { if (_engine.SupportsGroupMask) _engine.ToggleHideCharacters(!_engine.IsHideCharactersEnabled); }, () => _engine.SupportsGroupMask);
        Add("VISUALS", "HideSfx", "Hide Effects", () => { if (_engine.SupportsHideSfx) _engine.ToggleHideSfx(!_engine.IsHideSfxEnabled); }, () => _engine.SupportsHideSfx);
        Add("VISUALS", "HideObjects", "Hide Objects", () => { if (_engine.SupportsHideObjects) _engine.ToggleHideObjects(!_engine.IsHideObjectsEnabled); }, () => _engine.SupportsHideObjects);
        Add("VISUALS", "HideGrass", "Hide Grass", () => { if (_engine.SupportsHideGrass) _engine.ToggleHideGrass(!_engine.IsHideGrassEnabled); }, () => _engine.SupportsHideGrass);
        Add("VISUALS", "HideExtraObjects", "Hide Extra Objects", () => { if (_engine.SupportsHideExtraObjects) _engine.ToggleHideExtraObjects(!_engine.IsHideExtraObjectsEnabled); }, () => _engine.SupportsHideExtraObjects);
        Add("VISUALS", "HideHud", "Hide HUD", () => { if (_engine.SupportsHideHud) _engine.ToggleHideHud(!_engine.IsHideHudEnabled); }, () => _engine.SupportsHideHud);
        Add("VISUALS", "NoVignette", "Remove Vignette", () => { if (_engine.SupportsVignette) _engine.ToggleNoVignette(!_engine.IsNoVignetteEnabled); }, () => _engine.SupportsVignette);
        Add("VISUALS", "NoBlur", "Remove Blur", () => { if (_engine.SupportsNoBlur) _engine.ToggleNoBlur(!_engine.IsNoBlurEnabled); }, () => _engine.SupportsNoBlur);
        Add("VISUALS", "NoCA", "Remove CA", () => { if (_engine.SupportsChromaticAberration) _engine.ToggleNoChromaticAberration(!_engine.IsNoChromaticAberrationEnabled); }, () => _engine.SupportsChromaticAberration);
        Add("VISUALS", "NoBlackBars", "Remove Black Bars", () => { if (_engine.SupportsNoBlackBars) _engine.ToggleNoBlackBars(!_engine.IsNoBlackBarsEnabled); }, () => _engine.SupportsNoBlackBars);
        Add("VISUALS", "HigherLods", "Higher LODs", () => { if (_engine.SupportsHigherLods) _engine.ToggleHigherLods(!_engine.IsHigherLodsEnabled); }, () => _engine.SupportsHigherLods);
        Add("VISUALS", "BlockModHotkeys", "Block Mod Hotkeys", () => { if (_engine.SupportsBlockModHotkeys) _engine.ToggleBlockModHotkeys(!_engine.IsBlockModHotkeysEnabled); }, () => _engine.SupportsBlockModHotkeys);
        Add("VISUALS", "UnlockFps", "Unlock FPS", () => { if (_engine.SupportsUnlockFps) _engine.ToggleUnlockFps(!_engine.IsUnlockFpsEnabled); }, () => _engine.SupportsUnlockFps);
        Add("VISUALS", "FreezeTime", "Freeze Time of Day", () => { if (_engine.SupportsTimeOfDay) _engine.ToggleFreezeTime(!_engine.IsFreezeTimeEnabled); }, () => _engine.SupportsTimeOfDay);
        Add("VISUALS", "WeatherDefault", "Weather: Default", () => { if (_engine.SupportsWeather) _engine.SetWeather(0); }, () => _engine.SupportsWeather);
        Add("VISUALS", "WeatherRainy", "Weather: Rainy", () => { if (_engine.SupportsWeather) _engine.SetWeather(1); }, () => _engine.SupportsWeather);
        Add("VISUALS", "WeatherSnowy", "Weather: Snowy", () => { if (_engine.SupportsWeather) _engine.SetWeather(2); }, () => _engine.SupportsWeather);
        Add("VISUALS", "WeatherWindyRain", "Weather: Windy rain", () => { if (_engine.SupportsWeather) _engine.SetWeather(3); }, () => _engine.SupportsWeather);
        Add("VISUALS", "WeatherFoggy", "Weather: Foggy", () => { if (_engine.SupportsWeather) _engine.SetWeather(4); }, () => _engine.SupportsWeather);
        Add("VISUALS", "WeatherFlatClouds", "Weather: Flat clouds", () => { if (_engine.SupportsWeather) _engine.SetWeather(6); }, () => _engine.SupportsWeather);

        // Movement (Free Cam / Noclip)
        AddMove("MoveForward", "Move Forward", g => g.KeyForward, (g, v) => g.KeyForward = v);
        AddMove("MoveBackward", "Move Backward", g => g.KeyBackward, (g, v) => g.KeyBackward = v);
        AddMove("MoveLeft", "Move Left", g => g.KeyLeft, (g, v) => g.KeyLeft = v);
        AddMove("MoveRight", "Move Right", g => g.KeyRight, (g, v) => g.KeyRight = v);
        AddMove("MoveUp", "Move Up", g => g.KeyUp, (g, v) => g.KeyUp = v);
        AddMove("MoveDown", "Move Down", g => g.KeyDown, (g, v) => g.KeyDown = v);
        AddMove("MoveFast", "Speed Boost", g => g.KeyFast, (g, v) => g.KeyFast = v);
        AddMove("MoveSlow", "Slow Move", g => g.KeySlow, (g, v) => g.KeySlow = v);
        AddMove("TiltLeft", "Tilt Left", g => g.KeyTiltLeft, (g, v) => g.KeyTiltLeft = v);
        AddMove("TiltRight", "Tilt Right", g => g.KeyTiltRight, (g, v) => g.KeyTiltRight = v);
        AddMove("ResetTilt", "Reset Tilt", g => g.KeyResetTilt, (g, v) => g.KeyResetTilt = v);

        RebuildHotkeysList();
    }

    private void RebuildHotkeysList()
    {
        _hotkeyBoxes.Clear();
        HotkeysContainer.Children.Clear();

        var keybindStyle = (Style)FindResource("KeybindBoxStyle");
        bool allGames = AppConfig.Current.ApplyHotkeysToAllGames;
        var filtered = _hotkeyDefs
            .Where(d => (_activeHotkeyCategory == "ALL" || d.Group == _activeHotkeyCategory)
                        && (allGames || d.IsSupported == null || d.IsSupported()))
            .ToList();

        bool showHeaders = _activeHotkeyCategory == "ALL";
        bool firstGroup = true;
        foreach (var group in filtered.GroupBy(d => d.Group))
        {
            if (showHeaders)
            {
                var hdr = new System.Windows.Controls.TextBlock
                {
                    Text = Loc.T(group.Key),
                    FontWeight = FontWeights.Bold,
                    FontSize = 10,
                    Margin = new Thickness(2, firstGroup ? 0 : 8, 0, 5)
                };
                hdr.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "AccentBrush");
                HotkeysContainer.Children.Add(hdr);
            }
            firstGroup = false;

            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
            var items = group.ToList();
            for (int i = 0; i < items.Count; i++)
            {
                bool isRight = (i % 2) == 1;
                var (_, id, label, _, _, _, _) = items[i];
                string effectiveLabel = (!allGames && id == "DrawRagdoll")
                    ? (_engine.ActiveProfile.IsBbPortEngine
                        ? "Show Capsules"
                        : (_engine.ActiveProfile.Id == GameProfile.DarkSoulsRemastered.Id ? "Player Capsule" : label))
                    : label;

                var card = new System.Windows.Controls.Border
                {
                    Background = BindCardBg,
                    BorderThickness = new Thickness(0),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(10, 5, 6, 5),
                    Margin = isRight ? new Thickness(3, 0, 0, 5) : new Thickness(0, 0, 3, 5)
                };

                var rowGrid = new System.Windows.Controls.Grid();
                rowGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(68) });

                var tbLabel = new System.Windows.Controls.TextBlock
                {
                    Text = Loc.T(effectiveLabel),
                    FontSize = 11.5,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 0, 6, 0)
                };
                System.Windows.Controls.Grid.SetColumn(tbLabel, 0);

                var box = new TextBox
                {
                    Style = keybindStyle,
                    Tag = id
                };
                box.GotFocus += HotkeyBox_GotFocus;
                box.LostFocus += HotkeyBox_LostFocus;
                box.PreviewKeyDown += HotkeyBox_PreviewKeyDown;
                box.PreviewMouseRightButtonUp += HotkeyBox_RightClickClear;
                System.Windows.Controls.Grid.SetColumn(box, 1);

                rowGrid.Children.Add(tbLabel);
                rowGrid.Children.Add(box);
                card.Child = rowGrid;
                grid.Children.Add(card);
                _hotkeyBoxes[id] = box;
            }

            HotkeysContainer.Children.Add(grid);
        }

        _hotkeysScrollOffset = 0;
        if (HotkeysScrollTransform != null) HotkeysScrollTransform.Y = 0;
        Dispatcher.BeginInvoke(UpdateHotkeysScrollBar, DispatcherPriority.Render);
        RefreshHotkeyBoxes();
        UpdateHotkeyScopeAndCategoryStyling();
    }

    private double GetHotkeysMaxScroll()
    {
        if (HotkeysViewport == null || HotkeysContainer == null) return 0;
        return Math.Max(0, HotkeysContainer.ActualHeight - HotkeysViewport.ActualHeight);
    }

    private void UpdateHotkeysScrollBar()
    {
        if (HotkeysViewport == null || HotkeysContainer == null || HotkeysScrollTrack == null || HotkeysScrollThumb == null) return;
        double availW = HotkeysViewport.ActualWidth;
        if (availW <= 1) availW = Math.Max(0, HotkeysScrollHost.ActualWidth - 6);
        if (availW > 1)
            HotkeysContainer.Measure(new System.Windows.Size(availW, double.PositiveInfinity));
        double contentH = HotkeysContainer.DesiredSize.Height > 1
            ? HotkeysContainer.DesiredSize.Height
            : HotkeysContainer.ActualHeight;
        if (contentH <= 1) return;
        double viewportH = Math.Min(256.0, contentH);
        if (double.IsNaN(HotkeysViewport.Height) || Math.Abs(HotkeysViewport.Height - viewportH) > 0.5)
            HotkeysViewport.Height = viewportH;
        double maxScroll = Math.Max(0, contentH - viewportH);
        _hotkeysScrollOffset = Compat.Clamp(_hotkeysScrollOffset, 0, maxScroll);
        HotkeysScrollTransform.Y = -Math.Round(_hotkeysScrollOffset);

        if (maxScroll <= 1 || viewportH <= 0)
        {
            HotkeysScrollTrack.Visibility = Visibility.Collapsed;
            return;
        }

        HotkeysScrollTrack.Visibility = Visibility.Visible;
        HotkeysScrollTrack.Height = viewportH;
        double thumbH = Compat.Clamp(viewportH * (viewportH / contentH), 26, viewportH);
        double trackRange = Math.Max(1, viewportH - thumbH);
        double thumbTop = (_hotkeysScrollOffset / maxScroll) * trackRange;
        HotkeysScrollThumb.Height = thumbH;
        HotkeysScrollThumb.Margin = new Thickness(0, thumbTop, 0, 0);
    }

    private void HotkeysViewport_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateHotkeysScrollBar();

    private void HotkeysScroll_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        double maxScroll = GetHotkeysMaxScroll();
        if (maxScroll <= 0) return;
        _hotkeysScrollOffset = Compat.Clamp(_hotkeysScrollOffset - (e.Delta > 0 ? 38 : -38), 0, maxScroll);
        UpdateHotkeysScrollBar();
        e.Handled = true;
    }

    private void HotkeysTrack_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, HotkeysScrollThumb)) return;
        double maxScroll = GetHotkeysMaxScroll();
        if (maxScroll <= 0) return;
        double clickY = e.GetPosition(HotkeysScrollTrack).Y;
        double ratio = Compat.Clamp((clickY - HotkeysScrollThumb.Height / 2.0) / Math.Max(1, HotkeysViewport.ActualHeight - HotkeysScrollThumb.Height), 0, 1);
        _hotkeysScrollOffset = ratio * maxScroll;
        UpdateHotkeysScrollBar();
    }

    private void HotkeysThumb_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _isDraggingHotkeysThumb = true;
        _thumbDragStartY = e.GetPosition(HotkeysScrollTrack).Y;
        _thumbDragStartOffset = _hotkeysScrollOffset;
        HotkeysScrollThumb.CaptureMouse();
        e.Handled = true;
    }

    private void HotkeysThumb_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isDraggingHotkeysThumb) return;
        double maxScroll = GetHotkeysMaxScroll();
        if (maxScroll <= 0) return;
        double trackRange = Math.Max(1, HotkeysViewport.ActualHeight - HotkeysScrollThumb.Height);
        double dy = e.GetPosition(HotkeysScrollTrack).Y - _thumbDragStartY;
        _hotkeysScrollOffset = Compat.Clamp(_thumbDragStartOffset + (dy / trackRange) * maxScroll, 0, maxScroll);
        UpdateHotkeysScrollBar();
    }

    private void HotkeysThumb_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDraggingHotkeysThumb) return;
        _isDraggingHotkeysThumb = false;
        HotkeysScrollThumb.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void UpdateHotkeyScopeAndCategoryStyling()
    {
        if (ScopeThisGameBtn == null) return;
        var accent = (Brush)System.Windows.Application.Current.Resources["AccentBrush"];
        var text = (Brush)FindResource("TextBrush");
        var muted = (Brush)FindResource("MutedBrush");
        var border = (Brush)FindResource("BorderBrush");

        void StylePill(System.Windows.Controls.Button btn, bool active)
        {
            btn.Background = active ? PillActiveBg : PillInactiveBg;
            btn.BorderBrush = active ? accent : border;
            btn.Foreground = active ? text : muted;
        }

        void StyleSub(System.Windows.Controls.Button btn, bool active)
        {
            btn.BorderBrush = active ? accent : System.Windows.Media.Brushes.Transparent;
            btn.Background = System.Windows.Media.Brushes.Transparent;
            btn.Foreground = active ? text : muted;
        }

        bool allGames = AppConfig.Current.ApplyHotkeysToAllGames;
        StyleSub(ScopeThisGameBtn, !allGames);
        StyleSub(ScopeAllGamesBtn, allGames);

        bool showEnemyCat = allGames || _engine.SupportsEnemyTab;
        bool showVisualsCat = allGames || _engine.SupportsVisualsTab;
        HkCatEnemyBtn.Visibility = showEnemyCat ? Visibility.Visible : Visibility.Collapsed;
        HkCatVisualsBtn.Visibility = showVisualsCat ? Visibility.Visible : Visibility.Collapsed;
        HkCatGrid.Columns = 4 + (showEnemyCat ? 1 : 0) + (showVisualsCat ? 1 : 0);
        if ((!showEnemyCat && _activeHotkeyCategory == "ENEMY CONTROL") ||
            (!showVisualsCat && _activeHotkeyCategory == "VISUALS"))
            _activeHotkeyCategory = "ALL";

        StylePill(HkCatAllBtn, _activeHotkeyCategory == "ALL");
        StylePill(HkCatCameraBtn, _activeHotkeyCategory == "CAMERA");
        StylePill(HkCatEnemyBtn, _activeHotkeyCategory == "ENEMY CONTROL");
        StylePill(HkCatPlayerBtn, _activeHotkeyCategory == "PLAYER & SESSION");
        StylePill(HkCatVisualsBtn, _activeHotkeyCategory == "VISUALS");
        StylePill(HkCatMoveBtn, _activeHotkeyCategory == "MOVEMENT");
    }

    private void ScopeThisGame_Click(object sender, RoutedEventArgs e)
    {
        AppConfig.Current.ApplyHotkeysToAllGames = false;
        AppConfig.Current.Save();
        RebuildHotkeysList();
    }

    private void ScopeAllGames_Click(object sender, RoutedEventArgs e)
    {
        AppConfig.Current.ApplyHotkeysToAllGames = true;
        AppConfig.Current.Save();
        RebuildHotkeysList();
    }

    private void SelectHotkeyCategory_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string cat && cat != _activeHotkeyCategory)
        {
            _activeHotkeyCategory = cat;
            RebuildHotkeysList();
        }
    }

    private void RefreshHotkeyBoxes()
    {
        var cfg = AppConfig.Current.ActiveGame;
        var textBrush = (Brush)FindResource("TextBrush");
        var mutedBrush = (Brush)FindResource("MutedBrush");

        foreach (var (_, id, _, _, getVk, _, _) in _hotkeyDefs)
        {
            if (!_hotkeyBoxes.TryGetValue(id, out var box)) continue;
            int vk = getVk(cfg);
            box.Text = vk == 0 ? "—" : KeyFormatter.VkToString(vk);
            box.Foreground = vk == 0 ? mutedBrush : textBrush;
        }
        _hotkeys.RebuildCache();
    }

    private void HotkeyBox_GotFocus(object sender, RoutedEventArgs e)
    {
        _hotkeys.IsSuspended = true;
        if (sender is TextBox tb)
        {
            tb.Text = "Press...";
            tb.Foreground = (Brush)System.Windows.Application.Current.Resources["AccentBrush"];
        }
    }

    private void HotkeyBox_LostFocus(object sender, RoutedEventArgs e)
    {
        _hotkeys.IsSuspended = false;
        RefreshHotkeyBoxes();
    }

    private void HotkeyBox_RightClickClear(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (sender is not TextBox tb || tb.Tag is not string tag) return;
        var def = _hotkeyDefs.FirstOrDefault(d => d.Id == tag);
        if (def.Id == null || def.Group == "MOVEMENT") return;

        AppConfig.Current.ApplyBindUpdate(GameProfile.All.Select(p => p.Id), gs => def.SetVk(gs, 0));
        Keyboard.ClearFocus();
        RefreshHotkeyBoxes();
    }

    private void HotkeyBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        e.Handled = true;
        if (sender is not TextBox tb || tb.Tag is not string tag) return;
        var def = _hotkeyDefs.FirstOrDefault(d => d.Id == tag);
        if (def.Id == null) return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            if (def.Group != "MOVEMENT")
                AppConfig.Current.ApplyBindUpdate(GameProfile.All.Select(p => p.Id), gs => def.SetVk(gs, 0));
        }
        else
        {
            int vk = KeyFormatter.KeyToVk(key);
            if (vk != 0)
            {
                AppConfig.Current.ApplyBindUpdate(GameProfile.All.Select(p => p.Id), gs =>
                {
                    if (def.Group != "MOVEMENT")
                    {
                        foreach (var other in _hotkeyDefs)
                        {
                            if (other.Group != "MOVEMENT" && other.Id != def.Id && KeyFormatter.NormalizeVk(other.GetVk(gs)) == vk)
                                other.SetVk(gs, 0);
                        }
                    }
                    def.SetVk(gs, vk);
                });
            }
        }

        Keyboard.ClearFocus();
        RefreshHotkeyBoxes();
    }

    private void ResetHotkeys_Click(object sender, RoutedEventArgs e)
    {
        if (_activeHotkeyCategory == "MOVEMENT")
            AppConfig.Current.ApplyBindUpdate(GameProfile.All.Select(p => p.Id), gs => gs.ResetMovementKeys());
        else if (_activeHotkeyCategory == "ALL")
            AppConfig.Current.ApplyBindUpdate(GameProfile.All.Select(p => p.Id), gs => { gs.ResetHotkeys(); gs.ResetMovementKeys(); });
        else
        {
            var defaults = new GameSettings();
            var catDefs = _hotkeyDefs.Where(d => d.Group == _activeHotkeyCategory).ToList();
            AppConfig.Current.ApplyBindUpdate(GameProfile.All.Select(p => p.Id), gs =>
            {
                foreach (var d in catDefs)
                    d.SetVk(gs, d.GetVk(defaults));
            });
        }

        RefreshHotkeyBoxes();
    }

    private static void SetText(System.Windows.Controls.TextBlock tb, string text)
    {
        if (tb.Text != text) tb.Text = text;
    }

    // ─── Quick Feature Search (Ctrl + F7) ────────────────────────────────────
    private sealed record SearchEntry(
        string EnName,
        string Aliases,
        SectionTab Section,
        bool IsCinemaSubTab,
        string? HotkeyId,
        Func<bool>? IsSupported,
        Func<bool>? CanExecute,
        Func<bool>? GetState,
        Action? Execute);

    private List<SearchEntry>? _searchCatalog;
    private readonly List<SearchEntry> _searchMatches = new();
    private readonly List<System.Windows.Controls.Border> _searchCards = new();
    private int _searchSelectedIdx;

    private List<SearchEntry> GetSearchCatalog()
    {
        if (_searchCatalog != null) return _searchCatalog;

        bool Loaded() => _engine.IsGameLoaded;
        bool Attached() => _engine.IsAttached;
        bool FreeCamOn() => _engine.IsGameLoaded && _engine.IsFreeCamEnabled;
        bool HasTarget() => _engine.IsGameLoaded && _engine.Target.IsTargetHookEnabled && _engine.Target.GetTargetPtr() != 0;

        _searchCatalog =
        [
            // Camera — Controls
            new("Free Cam", "freecam camera fly свободная камера полёт", SectionTab.Camera, false, "FreeCam", null, Loaded, () => _engine.IsFreeCamEnabled, () => _engine.ToggleFreeCam(!_engine.IsFreeCamEnabled)),
            new("Allow Player Move", "move character движение персонажа", SectionTab.Camera, false, "AllowPlayerMove", null, Loaded, () => _engine.IsAllowPlayerMovementEnabled, () => _engine.ToggleAllowPlayerMovement(!_engine.IsAllowPlayerMovementEnabled)),
            new("Freeze World", "pause time stop blur заморозить мир пауза", SectionTab.Camera, false, "FreezeWorld", null, Loaded, () => _engine.IsFreezeWorldEnabled, () => _engine.ToggleFreezeWorld(!_engine.IsFreezeWorldEnabled)),
            new("Toggle Game Speed", "slowmo speed скорость игры замедление", SectionTab.Camera, false, "GameSpeed", null, Loaded, () => _engine.IsGameSpeedEnabled, () => _engine.ToggleGameSpeed(!_engine.IsGameSpeedEnabled)),
            new("Keep Position", "remember keep save last position resume cam помнить запоминать сохранять позицию свободной камеры", SectionTab.Camera, false, "RememberFreeCamPos", null, () => true, () => _engine.IsRememberFreeCamPosEnabled, () => _engine.ToggleRememberFreeCamPos(!_engine.IsRememberFreeCamPosEnabled)),
            new("360° Rotation", "unlimited free 360 pitch roll свободный поворот", SectionTab.Camera, false, "Cam360", null, () => true, () => AppConfig.Current.ActiveGame.CamUnlimitedRotation, () => { AppConfig.Current.ActiveGame.CamUnlimitedRotation = !AppConfig.Current.ActiveGame.CamUnlimitedRotation; AppConfig.Current.Save(); RefreshUiState(); }),
            new("Follow Player", "attach follow lock camera player следовать за игроком привязать фиксация камеры игрок", SectionTab.Camera, false, "CamFollowPlayer", null, Loaded, () => _engine.IsCamFollowPlayerEnabled, () => _engine.ToggleCamFollowPlayer(!_engine.IsCamFollowPlayerEnabled)),
            new("Lock Angle", "fixed angle rotation cam зафиксировать фиксировать фиксация ракурс поворот", SectionTab.Camera, false, "CamLockAngle", null, Loaded, () => _engine.IsCamLockAngleEnabled, () => _engine.ToggleCamLockAngle(!_engine.IsCamLockAngleEnabled)),
            new("Lock on Target", "look at target focus lock free cam следить фокус на цели таргет лок от камеры привязка цілі", SectionTab.Camera, false, "CamLookAtTarget", () => _engine.SupportsFreeCamTargetLock, () => Loaded() && _engine.SupportsFreeCamTargetLock, () => _engine.IsCamLookAtTargetEnabled, () => _engine.ToggleCamLookAtTarget(!_engine.IsCamLookAtTargetEnabled)),
            new("No Auto-Rotate", "disable no auto rotate camera cam отключить без автоповорот камеры", SectionTab.Camera, false, "DisableCamAutoRotate", () => _engine.SupportsDisableCamAutoRotate, () => Attached() && _engine.SupportsDisableCamAutoRotate, () => _engine.IsDisableCamAutoRotateEnabled, () => _engine.ToggleDisableCamAutoRotate(!_engine.IsDisableCamAutoRotateEnabled)),
            new("Cam → Player", "teleport camera to player камера к игроку", SectionTab.Camera, false, "CamToPlayer", null, Loaded, null, () => _engine.MoveCamToPlayer()),
            new("Player → Cam", "teleport player to camera игрок к камере", SectionTab.Camera, false, "PlayerToCam", null, Loaded, null, () => _engine.MovePlayerToCam()),
            new("Frame +1", "frameskip step frame кадр +1 шаг", SectionTab.Camera, false, "Frameskip", null, Loaded, null, () => _engine.StepSingleFrame()),
            new("Save Cam (Slot 1)", "preset save camera сохранить камеру слот 1", SectionTab.Camera, false, "SaveCam1", null, FreeCamOn, null, () => _engine.SaveCameraSlot(0)),
            new("Restore Cam (Slot 1)", "preset load camera загрузить камеру слот 1", SectionTab.Camera, false, "RestoreCam1", null, () => FreeCamOn() && _engine.PathEngine.HasSlot(0), null, () => _engine.RestoreCameraSlot(0)),
            new("Save Cam (Slot 2)", "preset save camera сохранить камеру слот 2", SectionTab.Camera, false, "SaveCam2", null, FreeCamOn, null, () => _engine.SaveCameraSlot(1)),
            new("Restore Cam (Slot 2)", "preset load camera загрузить камеру слот 2", SectionTab.Camera, false, "RestoreCam2", null, () => FreeCamOn() && _engine.PathEngine.HasSlot(1), null, () => _engine.RestoreCameraSlot(1)),
            new("Save Cam (Slot 3)", "preset save camera сохранить камеру слот 3", SectionTab.Camera, false, "SaveCam3", null, FreeCamOn, null, () => _engine.SaveCameraSlot(2)),
            new("Restore Cam (Slot 3)", "preset load camera загрузить камеру слот 3", SectionTab.Camera, false, "RestoreCam3", null, () => FreeCamOn() && _engine.PathEngine.HasSlot(2), null, () => _engine.RestoreCameraSlot(2)),
            new("Free Cam Speed", "speed скорость камеры", SectionTab.Camera, false, null, null, null, null, null),
            new("Look Sensitivity", "mouse sensitivity чувствительность мыши", SectionTab.Camera, false, null, null, null, null, null),
            new("Game Speed", "multiplier скорость игры ползунок", SectionTab.Camera, false, null, null, null, null, null),

            // Camera — Cinema & Paths
            new("Camera Shake (Handheld — Manual & Paths)", "shake handheld тряска камеры", SectionTab.Camera, true, "CamShake", null, () => true, () => AppConfig.Current.ActiveGame.CamShakeEnabled, () => { AppConfig.Current.ActiveGame.CamShakeEnabled = !AppConfig.Current.ActiveGame.CamShakeEnabled; AppConfig.Current.Save(); RefreshUiState(); }),
            new("Dolly: Add Node", "dolly path keyframe путь маршрут добавить точку", SectionTab.Camera, true, "DollyAddNode", null, FreeCamOn, null, () => _engine.AddPathNode()),
            new("Dolly: Play / Stop", "dolly path play stop путь маршрут старт стоп", SectionTab.Camera, true, "DollyPlayStop", null, () => FreeCamOn() && _engine.PathEngine.NodeCount >= 2, () => _engine.PathEngine.IsPlaying, () => _engine.TogglePathPlayback()),
            new("Dolly: Pause / Resume", "dolly path pause resume slow stop space путь маршрут пауза пробел", SectionTab.Camera, true, "DollyPause", null, () => FreeCamOn() && _engine.PathEngine.IsPlaying, () => _engine.PathEngine.IsPaused, () => { _engine.PathEngine.TogglePause(); RefreshUiState(); }),
            new("Dolly: Restart", "dolly path restart reset first node путь маршрут перезапуск сначала", SectionTab.Camera, true, "DollyRestart", null, () => FreeCamOn() && _engine.PathEngine.IsPlaying, null, () => { _engine.PathEngine.Restart(); RefreshUiState(); }),
            new("Move Smoothing", "interpolation smoothing плавность движения", SectionTab.Camera, true, null, null, null, null, null),
            new("Look Smoothing", "interpolation smoothing плавность поворота", SectionTab.Camera, true, null, null, null, null, null),
            new("FOV Smoothing", "interpolation smoothing плавность fov", SectionTab.Camera, true, null, null, null, null, null),

            // Enemy Control
            new("Track Lock-On", "enemy target lock boss отслеживать цель враг босс", SectionTab.Enemy, false, "TargetHook", () => _engine.SupportsEnemyTab && _engine.Target.SupportsTargetHook, () => Loaded() && _engine.Target.SupportsTargetHook, () => _engine.Target.IsTargetHookEnabled, () => { _engine.ToggleTargetHook(!_engine.IsTargetHookDesired); RefreshUiState(); }),
            new("Freeze Target HP", "enemy hp freeze заморозить оз цели", SectionTab.Enemy, false, "TargetFreezeHp", () => _engine.SupportsEnemyTab, HasTarget, () => _engine.Target.IsFreezeHpEnabled, () => { _engine.Target.ToggleFreezeHp(!_engine.Target.IsFreezeHpEnabled); RefreshUiState(); }),
            new("Kill Target", "enemy kill убить цель босса", SectionTab.Enemy, false, "TargetKill", () => _engine.SupportsEnemyTab, HasTarget, null, () => _engine.Target.KillTarget()),
            new("Target HP → 1", "enemy hp 1 оз цели 1", SectionTab.Enemy, false, "TargetHp1", () => _engine.SupportsEnemyTab, HasTarget, null, () => _engine.Target.SetHp(1)),
            new("Target HP → 25%", "enemy hp 25% quarter оз цели 25", SectionTab.Enemy, false, null, () => _engine.SupportsEnemyTab, HasTarget, null, () => _engine.Target.SetHpPercent(0.25f)),
            new("Target HP → 50%", "enemy hp 50% half оз цели 50 половина", SectionTab.Enemy, false, null, () => _engine.SupportsEnemyTab, HasTarget, null, () => _engine.Target.SetHpPercent(0.50f)),
            new("Target HP → 75%", "enemy hp 75% оз цели 75", SectionTab.Enemy, false, null, () => _engine.SupportsEnemyTab, HasTarget, null, () => _engine.Target.SetHpPercent(0.75f)),
            new("Target HP → Full", "enemy hp full heal оз цели макс", SectionTab.Enemy, false, "TargetHpFull", () => _engine.SupportsEnemyTab, HasTarget, null, () => _engine.Target.SetHpPercent(1f)),
            new("Disable AI", "enemy ai freeze отключить ии", SectionTab.Enemy, false, "TargetDisableAi", () => _engine.SupportsEnemyTab && _engine.Target.SupportsAiControl, () => HasTarget() && _engine.Target.SupportsAiControl, () => HasTarget() && _engine.Target.ReadTelemetry().IsAiDisabled, () => { _engine.Target.ToggleDisableAi(!_engine.Target.ReadTelemetry().IsAiDisabled); RefreshUiState(); }),
            new("Freeze Target", "enemy boss speed 0 заморозить цель босса", SectionTab.Enemy, false, "TargetFreeze", () => _engine.SupportsEnemyTab && _engine.Target.SupportsSpeed, () => HasTarget() && _engine.Target.SupportsSpeed, () => _engine.Target.IsCurrentTargetFrozen, () => { _engine.Target.ToggleFreezeTarget(); RefreshUiState(); }),
            new("Target Frame +1", "enemy boss frameskip step кадр цели покадровый сдвиг", SectionTab.Enemy, false, "TargetFrameStep", () => _engine.SupportsEnemyTab && _engine.Target.SupportsSpeed, () => HasTarget() && _engine.Target.SupportsSpeed, null, () => { _engine.Target.StepFrozenTargetFrame(); RefreshUiState(); }),
            new("Target → Player", "enemy boss teleport move to player телепорт врага босса к игроку", SectionTab.Enemy, false, "TargetToPlayer", () => _engine.SupportsEnemyTab && _engine.Target.SupportsTransform, () => HasTarget() && _engine.Target.SupportsTransform, null, () => _engine.MoveTargetToPlayer()),
            new("Flip Target (180°)", "enemy boss rotate flip turn 180 развернуть повернуть врага босса", SectionTab.Enemy, false, "TargetFlip", () => _engine.SupportsEnemyTab && _engine.Target.SupportsTransform, () => HasTarget() && _engine.Target.SupportsTransform, null, () => TargetFlipAngle_Click(this, new RoutedEventArgs())),
            new("Target Angle", "enemy boss yaw rotate angle угол поворота врага босса", SectionTab.Enemy, false, null, () => _engine.SupportsEnemyTab && _engine.Target.SupportsTransform, null, null, null),
            new("No Attack", "enemy attack passive без атак", SectionTab.Enemy, false, "TargetNoAttack", () => _engine.SupportsEnemyTab && _engine.Target.SupportsNoAttack, () => HasTarget() && _engine.Target.SupportsNoAttack, () => HasTarget() && _engine.Target.ReadTelemetry().IsNoAttack, () => { _engine.Target.ToggleNoAttack(!_engine.Target.ReadTelemetry().IsNoAttack); RefreshUiState(); }),
            new("Disable Look-At", "enemy head look tracking twist поворот головы взгляд погляд", SectionTab.Enemy, false, "TargetDisableLookAt", () => _engine.SupportsEnemyTab && _engine.Target.SupportsDisableLookAt, () => HasTarget() && _engine.Target.SupportsDisableLookAt, () => HasTarget() && _engine.Target.ReadTelemetry().IsLookAtDisabled, () => { _engine.Target.ToggleDisableLookAt(!_engine.Target.ReadTelemetry().IsLookAtDisabled); RefreshUiState(); }),
            new("Repeat Last Action", "enemy repeat act action повтор последнего действия", SectionTab.Enemy, false, "TargetRepeatLastAct", () => _engine.SupportsEnemyTab && _engine.Target.SupportsActionControl, () => HasTarget() && _engine.Target.SupportsActionControl, () => _engine.Target.IsRepeatLastActEnabled, () => { _engine.Target.ToggleRepeatLastAction(!_engine.Target.IsRepeatLastActEnabled); RefreshUiState(); }),
            new("Loop Last Act", "enemy loop last act action зациклить последнее действие", SectionTab.Enemy, false, "TargetLoopLastAct", () => _engine.SupportsEnemyTab && _engine.Target.SupportsActionControl, () => HasTarget() && _engine.Target.SupportsActionControl, null, () => TargetLoopLastAct_Click(this, new RoutedEventArgs())),
            new("Clear Action Loop", "enemy clear reset act action сбросить цикл действия", SectionTab.Enemy, false, "TargetClearAct", () => _engine.SupportsEnemyTab && _engine.Target.SupportsActionControl, () => HasTarget() && _engine.Target.SupportsActionControl, null, () => { TargetClearAct_Click(this, new RoutedEventArgs()); RefreshUiState(); }),
            new("Target Cam (3rd Person)", "enemy boss camera 3rd person камера цели зрение босса", SectionTab.Enemy, false, "TargetCam", () => _engine.SupportsEnemyTab, () => HasTarget() || _engine.IsTargetCamEnabled, () => _engine.IsTargetCamEnabled, () => _engine.ToggleTargetCam(!_engine.IsTargetCamEnabled)),
            new("Respawn All Bosses", "boss respawn reset bosses респавн всех боссов сбросить боссов", SectionTab.Enemy, false, null, () => _engine.SupportsBossRespawn, () => Loaded() && _engine.SupportsBossRespawn, null, () =>
            {
                var res = MessageBox.Show(this,
                    Loc.T("Reset all bosses in the current save? Make sure you have a save backup."),
                    "MeoTool", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (res == MessageBoxResult.Yes && _engine.RespawnAllBosses() > 0)
                    ShowBossRespawnStatus(Loc.T("All reset — reload area"));
            }),
            new("Dynamic Target", "switch lock target смена цели по локу динамическая", SectionTab.Enemy, false, null, () => _engine.SupportsEnemyTab, Loaded, () => _engine.IsTargetCamDynamicEnabled, () => _engine.ToggleTargetCamDynamic(!_engine.IsTargetCamDynamicEnabled)),
            new("Loop Action", "enemy loop act action цикл действия", SectionTab.Enemy, false, null, () => _engine.SupportsEnemyTab && _engine.Target.SupportsActionControl, null, null, null),
            new("Target Speed", "enemy speed скорость цели врага", SectionTab.Enemy, false, null, () => _engine.SupportsEnemyTab && _engine.Target.SupportsSpeed, null, null, null),

            // Player & Session
            new("Noclip", "fly collision gravity ноуклип полёт сквозь стены", SectionTab.Player, false, "Noclip", null, Loaded, () => _engine.IsNoclipEnabled, () => _engine.ToggleNoclip(!_engine.IsNoclipEnabled)),
            new("God Mode", "immortal no death damage бессмертие год мод", SectionTab.Player, false, "GodMode", null, Loaded, () => _engine.IsGodModeEnabled, () => _engine.ToggleGodMode(!_engine.IsGodModeEnabled)),
            new("No Hit", "nohit stagger invulnerable без попаданий урон", SectionTab.Player, false, "NoHit", null, Loaded, () => _engine.IsNoHitEnabled, () => _engine.ToggleNoHit(!_engine.IsNoHitEnabled)),
            new("One Hit Kill", "oneshot exterminate kill instant ваншот убийство с одного удара", SectionTab.Player, false, "OneHitKill", () => _engine.SupportsOneHitKill, () => Loaded() && _engine.SupportsOneHitKill, () => _engine.IsOneHitKillEnabled, () => _engine.ToggleOneHitKill(!_engine.IsOneHitKillEnabled)),
            new("Invisible (Silent + Hidden)", "stealth hidden silent невидимость скрытый тихий", SectionTab.Player, false, "Invisible", () => _engine.SupportsInvisible, Loaded, () => _engine.IsInvisibleEnabled, () => _engine.ToggleInvisible(!_engine.IsInvisibleEnabled)),
            new("Warp Anywhere", "fast travel map телепорт откуда угодно", SectionTab.Player, false, "WarpAnywhere", () => _engine.SupportsWarpAnywhere, () => Loaded() && _engine.SupportsWarpAnywhere, () => _engine.IsWarpAnywhereEnabled, () => _engine.ToggleWarpAnywhere(!_engine.IsWarpAnywhereEnabled)),
            new("Unlock All Bonfires", "bonfire warp lordvessel открыть все костры телепорт вогнища", SectionTab.Player, false, "UnlockBonfires", () => _engine.SupportsUnlockBonfires, () => Loaded() && _engine.SupportsUnlockBonfires, () => _engine.IsUnlockBonfiresEnabled, () => _engine.ToggleUnlockBonfires(!_engine.IsUnlockBonfiresEnabled)),
            new("Instant Boss Fight (Day 3)", "nightlord boss arena сразу к боссу день 3", SectionTab.Player, false, "InstantBossFight", () => _engine.SupportsInstantBossFight, () => Loaded() && _engine.SupportsInstantBossFight, () => _engine.IsInstantBossFightEnabled, () => _engine.ToggleInstantBossFight(!_engine.IsInstantBossFightEnabled)),
            new("Unlock All Expeditions", "everdark sovereign открыть все экспедиции", SectionTab.Player, false, null, () => _engine.SupportsUnlockEverdarks, () => Loaded() && _engine.SupportsUnlockEverdarks, () => _engine.IsUnlockEverdarksEnabled, () => _engine.ToggleUnlockEverdarks(!_engine.IsUnlockEverdarksEnabled)),
            new("Unlimited Skills & Ult", "no cooldown character skill ultimate art способности высшие искусства ульта кд", SectionTab.Player, false, "UnlimitedAbilities", () => _engine.SupportsUnlimitedAbilities, () => Loaded() && _engine.SupportsUnlimitedAbilities, () => _engine.IsUnlimitedAbilitiesEnabled, () => _engine.ToggleUnlimitedAbilities(!_engine.IsUnlimitedAbilitiesEnabled)),
            new("Disable Double Click", "mouse delay ds2 убрать задержку двойного клика", SectionTab.Player, false, null, () => _engine.SupportsDisableDoubleClick, () => Attached() && _engine.SupportsDisableDoubleClick, () => _engine.IsDisableDoubleClickEnabled, () => _engine.ToggleDisableDoubleClick(!_engine.IsDisableDoubleClickEnabled)),
            new("Return to Roundtable Hold", "roundtable hub крепость круглого стола", SectionTab.Player, false, "ReturnRoundtable", () => _engine.SupportsInstantBossFight, () => Loaded() && _engine.SupportsInstantBossFight, null, () => _engine.WarpToRoundtableHold()),
            new("Warp to Last Bonfire", "bonfire lamp idol warp teleport костёр фонарь идол ліхтар ідол переместиться", SectionTab.Player, false, "WarpLastBonfire", () => _engine.SupportsBonfireWarp, () => Loaded() && _engine.SupportsBonfireWarp, null, () => _engine.WarpToLastBonfire()),
            new("Restore Human Form", "human body form soul revive demons souls человеческая форма тело душа призрак оживить", SectionTab.Player, false, "RestoreHumanForm", () => _engine.SupportsRestoreHumanForm, () => Loaded() && _engine.SupportsRestoreHumanForm, null, () => _engine.RestoreDesHumanForm()),
            new("Save Pos 1", "save position slot 1 сохранить позицию слот 1 зберегти позицію", SectionTab.Player, false, "SavePos1", null, Loaded, null, () => _engine.SavePlayerPosition(0)),
            new("Restore Pos 1", "restore teleport position slot 1 восстановить позицию слот 1 відновити позицію", SectionTab.Player, false, "RestorePos1", null, () => Loaded() && _engine.GetSavedPosition(0) != null, null, () => _engine.RestorePlayerPosition(0)),
            new("Save Pos 2", "save position slot 2 сохранить позицию слот 2 зберегти позицію", SectionTab.Player, false, "SavePos2", null, Loaded, null, () => _engine.SavePlayerPosition(1)),
            new("Restore Pos 2", "restore teleport position slot 2 восстановить позицию слот 2 відновити позицію", SectionTab.Player, false, "RestorePos2", null, () => Loaded() && _engine.GetSavedPosition(1) != null, null, () => _engine.RestorePlayerPosition(1)),
            new("Include Stats", "hp health stats save position оз здоровье статы", SectionTab.Player, false, null, () => _engine.SupportsPlayerStats, () => Loaded() && _engine.SupportsPlayerStats, () => _engine.IsIncludeStatsEnabled, () => _engine.ToggleIncludeStats(!_engine.IsIncludeStatsEnabled)),
            new("Noclip Speed", "speed скорость ноуклипа", SectionTab.Player, false, null, null, null, null, null),
            new("Field of View (FOV)", "fov zoom angle угол обзора", SectionTab.Player, false, null, null, null, null, null),
            new("Player Damage", "damage multiplier attack power урон игрока множитель", SectionTab.Player, false, null, () => _engine.SupportsPlayerDamageMult, null, null, null),
            new("Player HP (%)", "hp health percent здоровье оз игрока процент", SectionTab.Player, false, null, () => _engine.SupportsPlayerStats, null, null, null),

            // Visuals & Rendering
            new("Show Hitboxes", "hitbox attack debug хитбоксы атаки", SectionTab.Visuals, false, "DrawHitboxes", () => _engine.SupportsHitboxes, () => Loaded() && _engine.SupportsHitboxes, () => _engine.IsDrawHitboxesEnabled, () => _engine.ToggleDrawHitboxes(!_engine.IsDrawHitboxesEnabled)),
            new("Show Ragdoll", "ragdoll hurtbox capsule capsules регдоллы капсулы капсули капсула игрока", SectionTab.Visuals, false, "DrawRagdoll", () => _engine.SupportsRagdoll, () => Loaded() && _engine.SupportsRagdoll, () => _engine.IsDrawRagdollEnabled, () => _engine.ToggleDrawRagdoll(!_engine.IsDrawRagdollEnabled)),
            new("Show Killplanes", "map collision low hit death barrier fall килплейн килплейны барьер смерти падение", SectionTab.Visuals, false, "DrawCollision", () => _engine.SupportsCollision, () => Loaded() && _engine.SupportsCollision, () => _engine.IsDrawCollisionEnabled, () => _engine.ToggleDrawCollision(!_engine.IsDrawCollisionEnabled)),
            new("Show Geometry", "map collision wireframe walls floor геометрия коллизии карты сетка", SectionTab.Visuals, false, "DrawGeometry", () => _engine.SupportsGeometry, () => Loaded() && _engine.SupportsGeometry, () => _engine.IsDrawGeometryEnabled, () => _engine.ToggleDrawGeometry(!_engine.IsDrawGeometryEnabled)),
            new("Hide Map", "world geometry скрыть карту", SectionTab.Visuals, false, "HideMap", () => _engine.SupportsHideMap, () => Loaded() && _engine.SupportsHideMap, () => _engine.IsHideMapEnabled, () => _engine.ToggleHideMap(!_engine.IsHideMapEnabled)),
            new("Hide Characters", "models npc enemy скрыть персонажей", SectionTab.Visuals, false, "HideCharacters", () => _engine.SupportsGroupMask, () => Loaded() && _engine.SupportsGroupMask, () => _engine.IsHideCharactersEnabled, () => _engine.ToggleHideCharacters(!_engine.IsHideCharactersEnabled)),
            new("Hide Effects", "sfx vfx particles fire magic скрыть эффекты партиклы", SectionTab.Visuals, false, "HideSfx", () => _engine.SupportsHideSfx, () => Loaded() && _engine.SupportsHideSfx, () => _engine.IsHideSfxEnabled, () => _engine.ToggleHideSfx(!_engine.IsHideSfxEnabled)),
            new("Hide Objects", "props furniture barrels ladders boxes скрыть объекты декорации мебель гробы лестницы", SectionTab.Visuals, false, "HideObjects", () => _engine.SupportsHideObjects, () => Loaded() && _engine.SupportsHideObjects, () => _engine.IsHideObjectsEnabled, () => _engine.ToggleHideObjects(!_engine.IsHideObjectsEnabled)),
            new("Hide Grass", "foliage vegetation plants скрыть траву растительность", SectionTab.Visuals, false, "HideGrass", () => _engine.SupportsHideGrass, () => Loaded() && _engine.SupportsHideGrass, () => _engine.IsHideGrassEnabled, () => _engine.ToggleHideGrass(!_engine.IsHideGrassEnabled)),
            new("Hide Extra Objects", "lod distant trees decals props скрыть доп объекты дополнительные декорации деревья", SectionTab.Visuals, false, "HideExtraObjects", () => _engine.SupportsHideExtraObjects, () => Loaded() && _engine.SupportsHideExtraObjects, () => _engine.IsHideExtraObjectsEnabled, () => _engine.ToggleHideExtraObjects(!_engine.IsHideExtraObjectsEnabled)),
            new("Hide HUD", "hud ui interface скрыть интерфейс худ", SectionTab.Visuals, false, "HideHud", () => _engine.SupportsHideHud, () => Loaded() && _engine.SupportsHideHud, () => _engine.IsHideHudEnabled, () => _engine.ToggleHideHud(!_engine.IsHideHudEnabled)),
            new("Remove Vignette", "vignette dark edges убрать виньетку", SectionTab.Visuals, false, "NoVignette", () => _engine.SupportsVignette, () => _engine.SupportsVignette, () => _engine.IsNoVignetteEnabled, () => _engine.ToggleNoVignette(!_engine.IsNoVignetteEnabled)),
            new("Remove Blur", "motion blur radial blur убрать размытие блюр", SectionTab.Visuals, false, "NoBlur", () => _engine.SupportsNoBlur, () => _engine.SupportsNoBlur, () => _engine.IsNoBlurEnabled, () => _engine.ToggleNoBlur(!_engine.IsNoBlurEnabled)),
            new("Remove Chromatic Aberration", "ca rgb fringing убрать хроматическую аберрацию", SectionTab.Visuals, false, "NoCA", () => _engine.SupportsChromaticAberration, () => _engine.SupportsChromaticAberration, () => _engine.IsNoChromaticAberrationEnabled, () => _engine.ToggleNoChromaticAberration(!_engine.IsNoChromaticAberrationEnabled)),
            new("Remove Black Bars (UW)", "ultrawide pillarbox letterbox чёрные полосы", SectionTab.Visuals, false, "NoBlackBars", () => _engine.SupportsNoBlackBars, () => _engine.SupportsNoBlackBars, () => _engine.IsNoBlackBarsEnabled, () => _engine.ToggleNoBlackBars(!_engine.IsNoBlackBarsEnabled)),
            new("Higher LODs", "lod grass distance дальность прорисовки трава", SectionTab.Visuals, false, "HigherLods", () => _engine.SupportsHigherLods, () => Attached() && _engine.SupportsHigherLods, () => _engine.IsHigherLodsEnabled, () => _engine.ToggleHigherLods(!_engine.IsHigherLodsEnabled)),
            new("Block Mod Hotkeys", "ds2le lighting engine faraam preset f1 f2 mod binds блокировать бинды модов клавиши", SectionTab.Visuals, false, "BlockModHotkeys", () => _engine.SupportsBlockModHotkeys, () => _engine.SupportsBlockModHotkeys, () => _engine.IsBlockModHotkeysEnabled, () => _engine.ToggleBlockModHotkeys(!_engine.IsBlockModHotkeysEnabled)),
            new("Unlock FPS", "fps unlocker 144 240 framerate анлок фпс кадры", SectionTab.Visuals, false, "UnlockFps", () => _engine.SupportsUnlockFps, () => _engine.SupportsUnlockFps, () => _engine.IsUnlockFpsEnabled, () => _engine.ToggleUnlockFps(!_engine.IsUnlockFpsEnabled)),
            new("Freeze Time", "time of day sun заморозить время суток солнце", SectionTab.Visuals, false, "FreezeTime", () => _engine.SupportsTimeOfDay, () => Loaded() && _engine.SupportsTimeOfDay, () => _engine.IsFreezeTimeEnabled, () => _engine.ToggleFreezeTime(!_engine.IsFreezeTimeEnabled)),
            new("Sun / Time", "time of day dawn noon sunset night время суток рассвет полдень закат ночь", SectionTab.Visuals, false, null, () => _engine.SupportsTimeOfDay, null, null, null),
            new("Weather", "weather rain snow fog clouds погода дождь снег туман облака", SectionTab.Visuals, false, null, () => _engine.SupportsWeather, null, null, null),
            new("Weather: Default", "weather default clear погода по умолчанию ясно", SectionTab.Visuals, false, "WeatherDefault", () => _engine.SupportsWeather, () => Loaded() && _engine.SupportsWeather, null, () => _engine.SetWeather(0)),
            new("Weather: Rainy", "weather rain дождь погода", SectionTab.Visuals, false, "WeatherRainy", () => _engine.SupportsWeather, () => Loaded() && _engine.SupportsWeather, null, () => _engine.SetWeather(1)),
            new("Weather: Snowy", "weather snow снег погода", SectionTab.Visuals, false, "WeatherSnowy", () => _engine.SupportsWeather, () => Loaded() && _engine.SupportsWeather, null, () => _engine.SetWeather(2)),
            new("Weather: Windy rain", "weather wind rain storm дождь ветер гроза погода", SectionTab.Visuals, false, "WeatherWindyRain", () => _engine.SupportsWeather, () => Loaded() && _engine.SupportsWeather, null, () => _engine.SetWeather(3)),
            new("Weather: Foggy", "weather fog mist туман погода", SectionTab.Visuals, false, "WeatherFoggy", () => _engine.SupportsWeather, () => Loaded() && _engine.SupportsWeather, null, () => _engine.SetWeather(4)),
            new("Weather: Flat clouds", "weather clouds overcast пасмурно облака погода", SectionTab.Visuals, false, "WeatherFlatClouds", () => _engine.SupportsWeather, () => Loaded() && _engine.SupportsWeather, null, () => _engine.SetWeather(6)),

            // Footer & Hotkeys
            new("Skip Intros", "logo intro пропуск интро логотипы", SectionTab.Camera, false, null, () => _engine.SupportsNoLogo, () => true, () => AppConfig.Current.SkipIntroLogos, () => { bool v = !AppConfig.Current.SkipIntroLogos; AppConfig.Current.SkipIntroLogos = v; AppConfig.Current.Save(); SkipIntroCheck.IsChecked = v; _engine.ApplyNoLogo(v); }),
            new("Faster Menu", "ds2 menu transition быстрое меню", SectionTab.Camera, false, null, () => _engine.SupportsFasterMenu, () => true, () => _engine.IsFasterMenuEnabled, () => _engine.ToggleFasterMenu(!_engine.IsFasterMenuEnabled)),
            new("Always On Top", "topmost поверх окон", SectionTab.Camera, false, null, null, () => true, () => Topmost, () => { Topmost = !Topmost; AlwaysOnTopCheck.IsChecked = Topmost; AppConfig.Current.AlwaysOnTop = Topmost; AppConfig.Current.Save(); }),
            new("Game Focus Only", "hotkeys minimized background focus фокус свёрнута хоткеи бинды только в окне игры", SectionTab.Hotkeys, false, null, null, () => true, () => AppConfig.Current.HotkeysRequireGameFocus, () => { AppConfig.Current.HotkeysRequireGameFocus = !AppConfig.Current.HotkeysRequireGameFocus; HotkeysRequireFocusCheck.IsChecked = AppConfig.Current.HotkeysRequireGameFocus; AppConfig.Current.Save(); }),
            new("Auto-update", "update github release автообновление автопроверка обновлений", SectionTab.Camera, false, null, null, () => true, () => AppConfig.Current.AutoCheckUpdates, () => { bool v = !AppConfig.Current.AutoCheckUpdates; AppConfig.Current.AutoCheckUpdates = v; AppConfig.Current.Save(); AutoUpdateCheck.IsChecked = v; }),
            new("Borderless Window", "fullscreen window окно без рамок", SectionTab.Camera, false, null, () => _engine.SupportsBorderlessWindow, () => true, () => _engine.IsBorderlessWindowEnabled, () => _engine.ToggleBorderlessWindow(!_engine.IsBorderlessWindowEnabled)),
            new("Block Game Inputs", "hotkeys swallow block game keys input блокировать ввод клавиши хоткеи бинды", SectionTab.Hotkeys, false, null, null, null, () => AppConfig.Current.BlockGameHotkeyInputs, () => { AppConfig.Current.BlockGameHotkeyInputs = !AppConfig.Current.BlockGameHotkeyInputs; BlockGameHotkeyInputsCheck.IsChecked = AppConfig.Current.BlockGameHotkeyInputs; AppConfig.Current.Save(); }),
            new("Hotkeys", "keybinds binds хоткеи горячие клавиши бинды", SectionTab.Hotkeys, false, null, null, null, null, null),
        ];

        return _searchCatalog;
    }

    private string GetSearchDisplayName(SearchEntry entry)
    {
        if (entry.EnName == "Show Ragdoll")
        {
            if (_engine.ActiveProfile.IsBbPortEngine) return Loc.T("Show Capsules");
            if (_engine.ActiveProfile.Id == GameProfile.DarkSoulsRemastered.Id) return Loc.T("Player Capsule");
        }
        return Loc.T(entry.EnName);
    }

    private static string GetSearchSectionLabel(SearchEntry entry) => entry.Section switch
    {
        SectionTab.Camera => entry.IsCinemaSubTab ? Loc.T("Cinema & Paths") : Loc.T("Camera"),
        SectionTab.Enemy => Loc.T("Enemy"),
        SectionTab.Player => Loc.T("Player"),
        SectionTab.Visuals => Loc.T("Visuals"),
        SectionTab.Hotkeys => Loc.T("Hotkeys"),
        _ => ""
    };

    private void ToggleSearchOverlay()
    {
        if (SearchOverlay.Visibility == Visibility.Visible)
            CloseSearchOverlay();
        else
            OpenSearchOverlay();
    }

    private void OpenSearchOverlay()
    {
        ReleaseGameCursorAndFocus();
        _hotkeys.IsSuspended = true;
        SearchOverlay.Visibility = Visibility.Visible;
        SearchInputBox.Text = "";
        SearchPlaceholder.Visibility = Visibility.Visible;
        _searchSelectedIdx = 0;
        RefreshSearchResults();
        Dispatcher.BeginInvoke(() =>
        {
            SearchInputBox.Focus();
            Keyboard.Focus(SearchInputBox);
        });
    }

    private void CloseSearchOverlay()
    {
        SearchOverlay.Visibility = Visibility.Collapsed;
        _hotkeys.IsSuspended = false;
        Keyboard.ClearFocus();
    }

    private void SearchOpenBtn_Click(object sender, RoutedEventArgs e) => OpenSearchOverlay();
    private void SearchCloseBtn_Click(object sender, RoutedEventArgs e) => CloseSearchOverlay();
    private void SearchBackdrop_Click(object sender, MouseButtonEventArgs e) => CloseSearchOverlay();
    private void SearchCard_MouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private void SearchInputBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchInputBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        _searchSelectedIdx = 0;
        RefreshSearchResults();
    }

    private void SearchInputBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseSearchOverlay();
            return;
        }
        if (e.Key == Key.F7 && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            e.Handled = true;
            CloseSearchOverlay();
            return;
        }
        if (e.Key == Key.Down && _searchMatches.Count > 0)
        {
            e.Handled = true;
            _searchSelectedIdx = (_searchSelectedIdx + 1) % _searchMatches.Count;
            UpdateSearchSelectionVisuals(scrollIntoView: true);
            return;
        }
        if (e.Key == Key.Up && _searchMatches.Count > 0)
        {
            e.Handled = true;
            _searchSelectedIdx = (_searchSelectedIdx - 1 + _searchMatches.Count) % _searchMatches.Count;
            UpdateSearchSelectionVisuals(scrollIntoView: true);
            return;
        }
        if (e.Key == Key.Enter && _searchMatches.Count > 0)
        {
            e.Handled = true;
            bool goToTabOnly = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            ActivateSearchEntry(_searchMatches[_searchSelectedIdx], goToTabOnly);
        }
    }

    private void RefreshSearchResults()
    {
        string rawQuery = (SearchInputBox.Text ?? "").Trim();
        var tokens = rawQuery.Length > 0
            ? rawQuery.Split([' '], StringSplitOptions.RemoveEmptyEntries)
            : Array.Empty<string>();

        var scored = new List<(int Score, SearchEntry Entry)>();
        foreach (var entry in GetSearchCatalog())
        {
            if (entry.IsSupported != null && !entry.IsSupported()) continue;

            if (tokens.Length == 0)
            {
                scored.Add((0, entry));
                continue;
            }

            string display = GetSearchDisplayName(entry);
            string en = entry.EnName;
            string allLangs = Loc.AllTranslations(entry.EnName == "Show Ragdoll" && _engine.ActiveProfile.Id == GameProfile.DarkSoulsRemastered.Id ? "Player Capsule" : en);
            string section = GetSearchSectionLabel(entry);
            string haystack = $"{display} {allLangs} {entry.Aliases} {section}";

            bool allMatch = true;
            int score = 0;
            foreach (var tok in tokens)
            {
                if (haystack.IndexOf(tok, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    allMatch = false;
                    break;
                }
                if (display.StartsWith(tok, StringComparison.OrdinalIgnoreCase) || en.StartsWith(tok, StringComparison.OrdinalIgnoreCase))
                    score += 3;
                else if (display.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0 || en.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0)
                    score += 2;
                else
                    score += 1;
            }

            if (allMatch) scored.Add((score, entry));
        }

        _searchMatches.Clear();
        if (tokens.Length > 0)
            scored.Sort((a, b) => b.Score.CompareTo(a.Score));
        foreach (var item in scored)
            _searchMatches.Add(item.Entry);

        if (_searchSelectedIdx >= _searchMatches.Count)
            _searchSelectedIdx = Math.Max(0, _searchMatches.Count - 1);

        RenderSearchResultCards();
    }

    private void RenderSearchResultCards()
    {
        SearchResultsPanel.Children.Clear();
        _searchCards.Clear();
        var textBrush = (Brush)FindResource("TextBrush");
        var mutedBrush = (Brush)FindResource("MutedBrush");
        var accentBrush = (Brush)System.Windows.Application.Current.Resources["AccentBrush"];
        var cfg = AppConfig.Current.ActiveGame;

        if (_searchMatches.Count == 0)
        {
            SearchResultsPanel.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = Loc.T("No matching features"),
                Foreground = mutedBrush,
                FontSize = 11.5,
                Margin = new Thickness(6, 10, 6, 10),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            });
            return;
        }

        FrameworkElement? selectedCard = null;
        for (int i = 0; i < _searchMatches.Count; i++)
        {
            int idx = i;
            var entry = _searchMatches[i];
            bool isSelected = idx == _searchSelectedIdx;
            bool canExec = entry.Execute != null && (entry.CanExecute == null || entry.CanExecute());

            var card = new System.Windows.Controls.Border
            {
                Background = isSelected ? PillActiveBg : BindCardBg,
                BorderBrush = isSelected ? accentBrush : System.Windows.Media.Brushes.Transparent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(9, 6, 7, 6),
                Margin = new Thickness(0, 0, 0, 4),
                Cursor = System.Windows.Input.Cursors.Hand
            };

            var grid = new System.Windows.Controls.Grid();
            grid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });

            var leftStack = new System.Windows.Controls.StackPanel { VerticalAlignment = VerticalAlignment.Center };
            leftStack.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = GetSearchDisplayName(entry),
                Foreground = textBrush,
                FontSize = 11.5,
                FontWeight = isSelected ? FontWeights.SemiBold : FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            leftStack.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = GetSearchSectionLabel(entry),
                Foreground = mutedBrush,
                FontSize = 9.5
            });
            System.Windows.Controls.Grid.SetColumn(leftStack, 0);
            grid.Children.Add(leftStack);

            var rightStack = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            if (entry.HotkeyId != null)
            {
                int vk = cfg.GetHotkey(entry.HotkeyId);
                if (vk != 0)
                {
                    rightStack.Children.Add(new System.Windows.Controls.Border
                    {
                        Background = TabInactiveBg,
                        CornerRadius = new CornerRadius(3),
                        Padding = new Thickness(5, 1, 5, 1),
                        Margin = new Thickness(4, 0, 0, 0),
                        Child = new System.Windows.Controls.TextBlock
                        {
                            Text = KeyFormatter.VkToString(vk),
                            Foreground = mutedBrush,
                            FontSize = 9.5,
                            FontWeight = FontWeights.SemiBold
                        }
                    });
                }
            }

            if (entry.GetState != null)
            {
                bool on = entry.GetState();
                rightStack.Children.Add(new System.Windows.Controls.Border
                {
                    Background = on ? StatusGreen : TabInactiveBg,
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(5, 1, 5, 1),
                    Margin = new Thickness(5, 0, 0, 0),
                    Child = new System.Windows.Controls.TextBlock
                    {
                        Text = on ? Loc.T("ON") : Loc.T("OFF"),
                        Foreground = on ? System.Windows.Media.Brushes.White : mutedBrush,
                        FontSize = 9.5,
                        FontWeight = FontWeights.Bold
                    }
                });
            }

            var goBtn = new System.Windows.Controls.Button
            {
                Content = "→",
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(5, 0, 0, 0),
                FontSize = 10,
                ToolTip = GetSearchSectionLabel(entry)
            };
            goBtn.Click += (_, ev) =>
            {
                ev.Handled = true;
                ActivateSearchEntry(entry, goToTabOnly: true);
            };
            rightStack.Children.Add(goBtn);

            System.Windows.Controls.Grid.SetColumn(rightStack, 1);
            grid.Children.Add(rightStack);
            card.Child = grid;

            card.MouseEnter += (_, _) =>
            {
                if (_searchSelectedIdx != idx)
                {
                    _searchSelectedIdx = idx;
                    UpdateSearchSelectionVisuals(scrollIntoView: false);
                }
            };
            card.MouseLeftButtonUp += (_, ev) =>
            {
                ev.Handled = true;
                ActivateSearchEntry(entry, goToTabOnly: !canExec);
            };

            _searchCards.Add(card);
            SearchResultsPanel.Children.Add(card);
            if (isSelected) selectedCard = card;
        }

        selectedCard?.BringIntoView();
    }

    private void UpdateSearchSelectionVisuals(bool scrollIntoView)
    {
        var accentBrush = (Brush)System.Windows.Application.Current.Resources["AccentBrush"];
        for (int i = 0; i < _searchCards.Count; i++)
        {
            bool sel = i == _searchSelectedIdx;
            _searchCards[i].Background = sel ? PillActiveBg : BindCardBg;
            _searchCards[i].BorderBrush = sel ? accentBrush : System.Windows.Media.Brushes.Transparent;
        }
        if (scrollIntoView && _searchSelectedIdx >= 0 && _searchSelectedIdx < _searchCards.Count)
            _searchCards[_searchSelectedIdx].BringIntoView();
    }

    private void ActivateSearchEntry(SearchEntry entry, bool goToTabOnly)
    {
        bool canExec = !goToTabOnly && entry.Execute != null && (entry.CanExecute == null || entry.CanExecute());
        if (canExec)
        {
            entry.Execute!();
            RefreshUiState();
            CloseSearchOverlay();
            return;
        }

        _activeSection = entry.Section;
        UpdateSectionTabStyling();
        if (entry.Section == SectionTab.Camera)
        {
            CamControlsSubPanel.Visibility = entry.IsCinemaSubTab ? Visibility.Collapsed : Visibility.Visible;
            CamCinemaSubPanel.Visibility = entry.IsCinemaSubTab ? Visibility.Visible : Visibility.Collapsed;
            UpdateCamSubTabStyling();
        }
        RefreshUiState();
        CloseSearchOverlay();
    }

    private void ResetGameDefaults_Click(object sender, RoutedEventArgs e)
    {
        _engine.ResetCurrentGameToDefaults();
        SyncSlidersFromConfig();
        RebuildHotkeysList();
        RebuildResistGrid();
        RefreshUiState();
    }
}
