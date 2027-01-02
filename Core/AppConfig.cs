using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace FromCam.Core;

[DataContract]
public sealed class GameSettings
{
    // Speed & sensitivity
    [DataMember] public float FreeCamSpeed { get; set; } = 7.0f;
    [DataMember] public float FreeCamFastMultiplier { get; set; } = 3.0f;
    [DataMember] public float MouseSensitivity { get; set; } = 1.0f;
    [DataMember] public float GamepadStickSensitivity { get; set; } = 1.0f;
    [DataMember] public float NoclipSpeed { get; set; } = 10.0f;
    [DataMember] public float PlayerDamageMultiplier { get; set; } = 1.0f;
    [DataMember] public float GameSpeedValue { get; set; } = 0.5f;
    [DataMember] public float FovValue { get; set; } = 0f; // 0 = game default

    // Camera interpolation, unlimited rotation, shake & dolly path
    [DataMember] public bool CamUnlimitedRotation { get; set; } = false;
    [DataMember] public float CamMoveSmoothing { get; set; } = 0f;
    [DataMember] public float CamLookSmoothing { get; set; } = 0f;
    [DataMember] public float CamFovSmoothing { get; set; } = 0.50f;
    [DataMember] public bool CamShakeEnabled { get; set; }
    [DataMember] public float CamShakeAmplitude { get; set; } = 0.35f;
    [DataMember] public float CamShakeFrequency { get; set; } = 1.5f;
    [DataMember] public float CamPathDuration { get; set; } = 8.0f;
    [DataMember] public bool CamPathLoop { get; set; }
    [DataMember] public bool CamPathEasing { get; set; } = true;

    // Persisted toggle states
    [DataMember] public bool SavedAllowPlayerMove { get; set; }
    [DataMember] public bool SavedRememberFreeCamPos { get; set; } = false;

    [OnDeserializing]
    private void OnDeserializing(StreamingContext _)
    {
        SavedTargetHook = true;
        SavedNoBlur = true;
        SavedBlockModHotkeys = true;
        SavedDisableDoubleClick = true;
        PlayerDamageMultiplier = 1.0f;
    }
    [DataMember] public bool SavedTargetHook { get; set; } = true;
    [DataMember] public bool SavedGodMode { get; set; }
    [DataMember] public bool SavedNoHit { get; set; }
    [DataMember] public bool SavedOneHitKill { get; set; }
    [DataMember] public bool SavedInvisible { get; set; }
    [DataMember] public bool SavedWarpAnywhere { get; set; }
    [DataMember] public bool SavedUnlockBonfires { get; set; }
    [DataMember] public bool SavedIncludeStats { get; set; }
    [DataMember] public bool SavedGameSpeedEnabled { get; set; }
    [DataMember] public bool SavedUnlockEverdarks { get; set; }
    [DataMember] public bool SavedUnlimitedAbilities { get; set; }
    [DataMember] public bool SavedInstantBossFight { get; set; }
    [DataMember] public bool SavedDrawHitboxes { get; set; }
    [DataMember] public bool SavedDrawRagdoll { get; set; }
    [DataMember] public bool SavedDrawCollision { get; set; }
    [DataMember] public bool SavedDrawGeometry { get; set; }
    [DataMember] public bool SavedHideMap { get; set; }
    [DataMember] public bool SavedHideCharacters { get; set; }
    [DataMember] public bool SavedHideSfx { get; set; }
    [DataMember] public bool SavedHideObjects { get; set; }
    [DataMember] public bool SavedHideGrass { get; set; }
    [DataMember] public bool SavedHideExtraObjects { get; set; }
    [DataMember] public bool SavedHideHud { get; set; }
    [DataMember] public bool SavedNoVignette { get; set; }
    [DataMember] public bool SavedNoBlur { get; set; } = true;
    [DataMember] public bool SavedNoChromaticAberration { get; set; }
    [DataMember] public bool SavedNoBlackBars { get; set; }
    [DataMember] public bool SavedHigherLods { get; set; }
    [DataMember] public bool SavedFreezeTime { get; set; }
    [DataMember] public float SavedTimeOfDay { get; set; } = 12.0f;
    [DataMember] public bool SavedBorderlessWindow { get; set; } = true;
    [DataMember] public bool SavedFasterMenu { get; set; } = true;
    [DataMember] public bool SavedDisableDoubleClick { get; set; } = true;
    [DataMember] public bool SavedDisableCamAutoRotate { get; set; } = true;
    [DataMember] public bool SavedBlockModHotkeys { get; set; } = true;
    [DataMember] public bool SavedUnlockFps { get; set; }

    // Global Hotkeys (Win32 VK codes): F1=0x70 .. F6=0x75
    [DataMember] public int HotkeyToggleNoclip { get; set; } = 0x70;        // F1
    [DataMember] public int HotkeyToggleFreeCam { get; set; } = 0x71;       // F2
    [DataMember] public int HotkeyToggleFreezeWorld { get; set; } = 0x72;   // F3
    [DataMember] public int HotkeyToggleGameSpeed { get; set; } = 0x73;     // F4
    [DataMember] public int HotkeyMoveCamToPlayer { get; set; } = 0x74;     // F5
    [DataMember] public int HotkeyMovePlayerToCam { get; set; } = 0x75;     // F6
    [DataMember] public Dictionary<string, int> ExtraHotkeys { get; set; } = new();

    public int GetHotkey(string id) => id switch
    {
        "Noclip" => HotkeyToggleNoclip,
        "FreeCam" => HotkeyToggleFreeCam,
        "FreezeWorld" => HotkeyToggleFreezeWorld,
        "GameSpeed" => HotkeyToggleGameSpeed,
        "CamToPlayer" => HotkeyMoveCamToPlayer,
        "PlayerToCam" => HotkeyMovePlayerToCam,
        _ => ExtraHotkeys != null && ExtraHotkeys.TryGetValue(id, out int vk) ? vk : 0
    };

    public void SetHotkey(string id, int vk)
    {
        switch (id)
        {
            case "Noclip": HotkeyToggleNoclip = vk; break;
            case "FreeCam": HotkeyToggleFreeCam = vk; break;
            case "FreezeWorld": HotkeyToggleFreezeWorld = vk; break;
            case "GameSpeed": HotkeyToggleGameSpeed = vk; break;
            case "CamToPlayer": HotkeyMoveCamToPlayer = vk; break;
            case "PlayerToCam": HotkeyMovePlayerToCam = vk; break;
            default:
                ExtraHotkeys ??= new();
                if (vk == 0) ExtraHotkeys.Remove(id);
                else ExtraHotkeys[id] = vk;
                break;
        }
    }

    // Free Cam / Noclip movement keys
    [DataMember] public int KeyForward { get; set; } = 0x57;     // W
    [DataMember] public int KeyBackward { get; set; } = 0x53;    // S
    [DataMember] public int KeyLeft { get; set; } = 0x41;        // A
    [DataMember] public int KeyRight { get; set; } = 0x44;       // D
    [DataMember] public int KeyUp { get; set; } = 0x20;          // Space
    [DataMember] public int KeyDown { get; set; } = 0x11;        // Ctrl
    [DataMember] public int KeyFast { get; set; } = 0x10;        // Shift
    [DataMember] public int KeySlow { get; set; } = 0x58;        // X
    [DataMember] public int KeyTiltLeft { get; set; } = 0x5A;    // Z
    [DataMember] public int KeyTiltRight { get; set; } = 0x43;   // C
    [DataMember] public int KeyResetTilt { get; set; } = 0x52;   // R

    public void ResetMovementKeys()
    {
        KeyForward = 0x57;
        KeyBackward = 0x53;
        KeyLeft = 0x41;
        KeyRight = 0x44;
        KeyUp = 0x20;
        KeyDown = 0x11;
        KeyFast = 0x10;
        KeySlow = 0x58;
        KeyTiltLeft = 0x5A;
        KeyTiltRight = 0x43;
        KeyResetTilt = 0x52;
    }

    public void ResetHotkeys()
    {
        HotkeyToggleNoclip = 0x70;       // F1
        HotkeyToggleFreeCam = 0x71;      // F2
        HotkeyToggleFreezeWorld = 0x72;  // F3
        HotkeyToggleGameSpeed = 0x73;    // F4
        HotkeyMoveCamToPlayer = 0x74;    // F5
        HotkeyMovePlayerToCam = 0x75;    // F6
        ExtraHotkeys?.Clear();
    }

    public void ResetAll()
    {
        FreeCamSpeed = 7.0f;
        FreeCamFastMultiplier = 3.0f;
        MouseSensitivity = 1.0f;
        GamepadStickSensitivity = 1.0f;
        NoclipSpeed = 10.0f;
        PlayerDamageMultiplier = 1.0f;
        GameSpeedValue = 0.5f;
        FovValue = 0f;

        CamUnlimitedRotation = false;
        CamMoveSmoothing = 0f;
        CamLookSmoothing = 0f;
        CamFovSmoothing = 0.50f;
        CamShakeEnabled = false;
        CamShakeAmplitude = 0.35f;
        CamShakeFrequency = 1.5f;
        CamPathDuration = 8.0f;
        CamPathLoop = false;
        CamPathEasing = true;

        SavedAllowPlayerMove = false;
        SavedRememberFreeCamPos = false;
        SavedTargetHook = true;
        SavedGodMode = false;
        SavedNoHit = false;
        SavedOneHitKill = false;
        SavedInvisible = false;
        SavedWarpAnywhere = false;
        SavedUnlockBonfires = false;
        SavedIncludeStats = false;
        SavedGameSpeedEnabled = false;
        SavedUnlockEverdarks = false;
        SavedUnlimitedAbilities = false;
        SavedInstantBossFight = false;
        SavedDrawHitboxes = false;
        SavedDrawRagdoll = false;
        SavedDrawCollision = false;
        SavedDrawGeometry = false;
        SavedHideMap = false;
        SavedHideCharacters = false;
        SavedHideSfx = false;
        SavedHideObjects = false;
        SavedHideGrass = false;
        SavedHideExtraObjects = false;
        SavedHideHud = false;
        SavedNoVignette = false;
        SavedNoBlur = true;
        SavedNoChromaticAberration = false;
        SavedNoBlackBars = false;
        SavedHigherLods = false;
        SavedFreezeTime = false;
        SavedTimeOfDay = 12.0f;
        SavedBorderlessWindow = true;
        SavedFasterMenu = true;
        SavedDisableDoubleClick = true;
        SavedDisableCamAutoRotate = true;
        SavedBlockModHotkeys = true;
        SavedUnlockFps = false;

        ResetHotkeys();
        ResetMovementKeys();
    }
}

[DataContract]
public sealed class AppConfig
{
    private static readonly string ConfigDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MeoTool");
    private static readonly string[] LegacyConfigPaths =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Meo Tool", "config.json"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MeoFreeCam", "config.json")
    ];
    private static readonly string ConfigPath = Path.Combine(ConfigDir, "config.json");
    private static readonly DataContractJsonSerializerSettings JsonSettings = new() { UseSimpleDictionaryFormat = true };

    public static AppConfig Current { get; private set; } = Load();

    [DataMember] public string SelectedGameId { get; set; } = "elden_ring";
    [DataMember] public bool AlwaysOnTop { get; set; } = false;
    [DataMember] public bool SkipIntroLogos { get; set; } = true;
    [DataMember] public bool AutoCheckUpdates { get; set; } = true;
    [DataMember] public bool ApplyHotkeysToAllGames { get; set; } = false;
    [DataMember] public bool HotkeysRequireGameFocus { get; set; } = true;
    [DataMember] public bool BlockGameHotkeyInputs { get; set; } = false;
    [DataMember] public string Language { get; set; } = "en";
    [DataMember] public double WindowLeft { get; set; } = double.NaN;
    [DataMember] public double WindowTop { get; set; } = double.NaN;

    [OnDeserializing]
    private void OnDeserializing(StreamingContext _)
    {
        HotkeysRequireGameFocus = true;
        WindowLeft = double.NaN;
        WindowTop = double.NaN;
    }
    private const int CurrentConfigVersion = 5;

    [DataMember] public string BloodborneLauncherDir { get; set; } = "";
    [DataMember] public string DemonsSoulsLauncherDir { get; set; } = "";
    [DataMember] public int ConfigVersion { get; set; } = CurrentConfigVersion;

    [DataMember] public Dictionary<string, GameSettings> PerGame { get; set; } = new();

    public void ApplyBindUpdate(IEnumerable<string> allGameIds, Action<GameSettings> update)
    {
        if (ApplyHotkeysToAllGames)
        {
            foreach (var id in allGameIds)
                update(GetGame(id));
        }
        else
        {
            update(ActiveGame);
        }
        Save();
    }

    public GameSettings GetGame(string gameId)
    {
        if (!PerGame.TryGetValue(gameId, out var gs))
        {
            gs = new GameSettings();
            PerGame[gameId] = gs;
        }
        return gs;
    }

    public GameSettings ActiveGame => GetGame(SelectedGameId);

    public void ResetGame(string gameId)
    {
        PerGame[gameId] = new GameSettings();
        Save();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            var ser = new DataContractJsonSerializer(typeof(AppConfig), JsonSettings);
            using var ms = new MemoryStream();
            ser.WriteObject(ms, this);
            string tmpPath = ConfigPath + ".tmp";
            string bakPath = ConfigPath + ".bak";
            File.WriteAllBytes(tmpPath, ms.ToArray());
            if (File.Exists(ConfigPath))
                File.Copy(ConfigPath, bakPath, overwrite: true);
            File.Copy(tmpPath, ConfigPath, overwrite: true);
            try { File.Delete(tmpPath); } catch { }
        }
        catch (Exception ex)
        {
            App.LogError("AppConfig.Save", ex);
        }
    }

    private static AppConfig? TryReadConfigFile(string path)
    {
        if (!File.Exists(path)) return null;
        var ser = new DataContractJsonSerializer(typeof(AppConfig), JsonSettings);
        using var ms = new MemoryStream(File.ReadAllBytes(path));
        return ser.ReadObject(ms) as AppConfig;
    }

    private static AppConfig Load()
    {
        string? path = File.Exists(ConfigPath) ? ConfigPath : LegacyConfigPaths.FirstOrDefault(File.Exists);
        AppConfig? cfg = null;
        if (path != null)
        {
            try
            {
                cfg = TryReadConfigFile(path);
            }
            catch (Exception ex)
            {
                App.LogError("AppConfig.Load", ex);
                try { File.Copy(path, path + ".corrupt", overwrite: true); } catch { }
            }
        }
        if (cfg == null && File.Exists(ConfigPath + ".bak"))
        {
            try { cfg = TryReadConfigFile(ConfigPath + ".bak"); }
            catch (Exception ex) { App.LogError("AppConfig.LoadBackup", ex); }
        }
        if (cfg != null)
        {
            try
            {
                {
                    cfg.PerGame ??= new();
                    if (cfg.ConfigVersion < 1)
                    {
                        foreach (var gs in cfg.PerGame.Values)
                        {
                            if (gs.KeyTiltLeft == 0x51 && gs.KeyTiltRight == 0x45)
                            {
                                gs.KeyTiltLeft = 0x5A;  // Z
                                gs.KeyTiltRight = 0x43; // C
                            }
                            if (gs.KeySlow == 0) gs.KeySlow = 0x58; // X
                        }
                        cfg.ConfigVersion = 1;
                        cfg.Save();
                    }
                    if (cfg.ConfigVersion < 2)
                    {
                        foreach (var gs in cfg.PerGame.Values)
                            gs.SavedRememberFreeCamPos = true;
                        cfg.ConfigVersion = 2;
                        cfg.Save();
                    }
                    if (cfg.ConfigVersion < 3)
                    {
                        foreach (var gs in cfg.PerGame.Values)
                            gs.SavedRememberFreeCamPos = false;
                        cfg.ConfigVersion = 3;
                        cfg.Save();
                    }
                    if (cfg.ConfigVersion < 4)
                    {
                        foreach (var gs in cfg.PerGame.Values)
                            gs.SavedTargetHook = true;
                        cfg.ConfigVersion = 4;
                        cfg.Save();
                    }
                    if (cfg.ConfigVersion < CurrentConfigVersion)
                    {
                        foreach (var gs in cfg.PerGame.Values)
                            gs.SavedNoBlur = true;
                        cfg.ConfigVersion = CurrentConfigVersion;
                        cfg.Save();
                    }
                    return cfg;
                }
            }
            catch (Exception ex)
            {
                App.LogError("AppConfig.Migrate", ex);
            }
        }
        return new AppConfig();
    }
}
