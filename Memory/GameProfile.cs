namespace FromCam.Memory;

public enum DamageMultHookKind { None, DsrSetHp, Ds2SubHp, Ds3AtkParam, Xmm6R12Attacker, Xmm6R13Attacker, SekiroXmm9, BbApplyDamage, DesApplyDamage }

public sealed record CodePatchSpec(AobPattern Pattern, byte[] PatchBytes, byte[] OriginalBytes);

public sealed class ResolvedAddresses
{
    public nint WorldChrMan { get; set; }
    public nint FieldArea { get; set; }
    public nint GxRenderer { get; set; }
    public nint SekiroTaaJitter { get; set; }
    public nint SekiroTaaPass { get; set; }
    public nint SekiroMotionBlurCall { get; set; }
    public nint Ds3MotionBlurPatch { get; set; }
    public nint ErRadialBlurPatch { get; set; }
    public nint DsrDisplayConfig { get; set; }
    public nint EnableFreeCam { get; set; }
    public nint FollowCamWrite1 { get; set; }
    public nint FollowCamWrite2 { get; set; }
    public nint FollowCamWrite3 { get; set; }
    public nint ChrCamWrite { get; set; }
    public nint IsWorldPaused { get; set; }
    public nint PauseRequest { get; set; }
    public nint WorldStepLoad { get; set; }
    public nint Ds2SpeedHook { get; set; }
    public nint Ds2HkHardwareInfo { get; set; }
    public nint Ds2PlayerNoDamageHook { get; set; }
    public nint Ds2SilentPatch { get; set; }
    public nint Ds2HiddenPatch { get; set; }
    public nint Ds2NoHitPatch { get; set; }
    public nint Ds2HideMapPatch { get; set; }
    public nint Ds2HideChrPatch { get; set; }
    public nint Ds2MenuTransition { get; set; }
    public nint Ds2FasterMenuHook { get; set; }
    public nint Ds2KatanaMainApp { get; set; }
    public nint Ds2LoginHost { get; set; }
    public nint Ds2MotionBlurExec { get; set; }
    public nint Ds2DofExec { get; set; }
    public nint Ds2PlayerInputBlock { get; set; }
    public nint Ds2LockOriginHook { get; set; }
    public nint Ds2LockRangeHook { get; set; }
    public nint Ds2LockEvalBase { get; set; }
    public nint LockTgtMan { get; set; }
    public nint Ds3LockOriginHook { get; set; }
    public nint BbLockOriginHook { get; set; }
    public nint SekiroLockOriginHook { get; set; }
    public nint NrLockOriginHook { get; set; }
    public nint ErLockOriginHook { get; set; }
    public nint DsrLockOriginHook { get; set; }
    public nint SetActionRequested { get; set; }
    public nint CSFlipperImp { get; set; }
    public nint DirectGameSpeed { get; set; }
    public nint Ds3ChrSpeedMul { get; set; }
    public nint Ds3BulletUpdate { get; set; }
    public nint Ds3BulletSpawn { get; set; }
    public nint Ds3SfxImp { get; set; }
    public nint NoLogo { get; set; }
    public nint UpdateCoords { get; set; }
    public nint InAirTimer { get; set; }
    public nint ChrDbgFlags { get; set; }
    public nint CanFastTravel { get; set; }
    public nint OpenMap { get; set; }
    public nint CloseMap { get; set; }
    public nint UnlockEverdarks { get; set; }
    public nint NoSkillCooldown { get; set; }
    public nint NoUltimateCooldown { get; set; }
    public nint VirtualMemFlag { get; set; }
    public nint EventFlags { get; set; }
    public nint MapDebugFlags { get; set; }
    public nint SetEvent { get; set; }
    public nint GetEvent { get; set; }
    public nint CSEmkSystem { get; set; }
    public nint EmkEventInsCtor { get; set; }
    public nint EmevdSwitch { get; set; }
    public nint GameMan { get; set; }
    public nint DamageManager { get; set; }
    public nint WorldHitMan { get; set; }
    public nint RagdollDrawCall { get; set; }
    public nint KillplaneDrawCall { get; set; }
    public nint[] RagdollExtraPatchAddrs { get; set; } = [];
    public nint WorldChrManDbg { get; set; }
    public nint DebugFont { get; set; }
    public nint DbgDrawFlag { get; set; }
    public nint GroupMask { get; set; }
    public nint ChrClassBase { get; set; }
    public nint BonfireWarp { get; set; }
    public nint DamageMultHook { get; set; }
    public nint FovHook { get; set; }
    public nint LockedTargetHook { get; set; }
    public nint Ds2SetCurrentActHook { get; set; }
    public nint Ds2DisableTargetAiHook { get; set; }
    public nint Ds2EnemyLookAtUpdateHook { get; set; }
    public nint[] CamAutoRotateAddrs { get; set; } = [];
    public nint GameDataMan { get; set; }
    public nint HideHudPatchAddr { get; set; }
    public nint WorldAreaTime { get; set; }
    public nint VignettePatchAddr { get; set; }
    public nint ChromaticAberrationPatchAddr { get; set; }
    public nint NoBlackBarsPatchAddr { get; set; }
    public nint HigherLodsPatchAddr { get; set; }
    public nint SoloParamRepository { get; set; }
    public nint[] UnlockFpsPatchAddrs { get; set; } = [];

    public bool IsReady => WorldChrMan != 0 && FieldArea != 0;
}

public sealed class GameProfile
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required string ProcessName { get; init; }
    public string[] ExtraProcessNames { get; init; } = [];
    public nint FixedCodeBase { get; init; }
    public int FixedCodeSize { get; init; }
    public bool IsBbPortEngine { get; init; }
    public bool IsDesPortEngine { get; init; }
    public int DesPlayerNoDeadRva { get; init; }
    public int DesPlayerNoDamageRva { get; init; }
    public int DesPlayerNoHitRva { get; init; }
    public int DesGravityMulRva { get; init; }
    public int DesGameSpeedRva { get; init; }
    public int DesCameraModeRva { get; init; }
    public int DesPadSendDataRva { get; init; }
    public int DesShowParticleRva { get; init; }
    public int DesShowParticleModelsRva { get; init; }
    public bool ChrModulesInline { get; init; }
    public int BbPauseOffset { get; init; } = -1;
    public int BbSpeedHookRva { get; init; }
    public int BbWorldStepDtHookRva { get; init; }
    public int FixedPadManRva { get; init; }
    public int FixedBbPadKeyRva { get; init; }
    public int FixedBbWarpRestartRva { get; init; }
    public int FixedVirtualMemFlagRva { get; init; }
    public int FixedDamageMultHookRva { get; init; }
    public int FixedWorldChrManRva { get; init; }
    public int FixedFieldAreaRva { get; init; }
    public int FixedChrDbgFlagsRva { get; init; }
    public int FixedFlipperRva { get; init; }
    public int FixedEnableFreeCamRva { get; init; }
    public int FixedUpdateCoordsRva { get; init; }
    public int FixedFovHookRva { get; init; }
    public int FixedGroupMaskRva { get; init; }
    public int FixedGameDataManRva { get; init; }
    public int FixedLockTgtManRva { get; init; }
    public int FixedBbLockOriginRva { get; init; }
    public required string SteamAppId { get; init; }
    public required string SteamRelativeExePath { get; init; }
    public required string AccentHex { get; init; }

    // AOB Patterns
    public required AobPattern WorldChrManPattern { get; init; }
    public required AobPattern FieldAreaPattern { get; init; }
    public AobPattern? GxRendererPattern { get; init; }
    public AobPattern? SekiroTaaJitterPattern { get; init; }
    public AobPattern? SekiroTaaPassPattern { get; init; }
    public AobPattern? SekiroMotionBlurCallPattern { get; init; }
    public AobPattern? Ds3MotionBlurPatchPattern { get; init; }
    public AobPattern? ErRadialBlurPatchPattern { get; init; }
    public AobPattern? DsrDisplayConfigPattern { get; init; }
    public AobPattern? EnableFreeCamPattern { get; init; }
    public AobPattern? FollowCamWrite1Pattern { get; init; }
    public int FollowCamWrite1Length { get; init; }
    public AobPattern? FollowCamWrite2Pattern { get; init; }
    public int FollowCamWrite2Length { get; init; }
    public AobPattern? FollowCamWrite3Pattern { get; init; }
    public int FollowCamWrite3Length { get; init; }
    public AobPattern? ChrCamWritePattern { get; init; }
    public int ChrCamWriteLength { get; init; }
    public AobPattern? IsWorldPausedPattern { get; init; }
    public AobPattern? PauseRequestPattern { get; init; }
    public AobPattern? WorldStepLoadPattern { get; init; }
    public AobPattern? Ds2SpeedHookPattern { get; init; }
    public AobPattern? Ds2HkHardwareInfoPattern { get; init; }
    public AobPattern? Ds2PlayerNoDamageHookPattern { get; init; }
    public AobPattern? Ds2SilentPatchPattern { get; init; }
    public AobPattern? Ds2HiddenPatchPattern { get; init; }
    public AobPattern? Ds2NoHitPatchPattern { get; init; }
    public AobPattern? Ds2HideMapPatchPattern { get; init; }
    public AobPattern? Ds2HideChrPatchPattern { get; init; }
    public AobPattern? Ds2MenuTransitionPattern { get; init; }
    public AobPattern? Ds2FasterMenuHookPattern { get; init; }
    public AobPattern? Ds2KatanaMainAppPattern { get; init; }
    public AobPattern? Ds2LoginHostPattern { get; init; }
    public AobPattern? Ds2MotionBlurExecPattern { get; init; }
    public AobPattern? Ds2DofExecPattern { get; init; }
    public AobPattern? Ds2PlayerInputBlockPattern { get; init; }
    public AobPattern? Ds2LockOriginHookPattern { get; init; }
    public AobPattern? Ds2LockRangeHookPattern { get; init; }
    public AobPattern? Ds2LockEvalBasePattern { get; init; }
    public AobPattern? LockTgtManPattern { get; init; }
    public AobPattern? Ds3LockOriginHookPattern { get; init; }
    public AobPattern? SekiroLockOriginHookPattern { get; init; }
    public AobPattern? NrLockOriginHookPattern { get; init; }
    public AobPattern? ErLockOriginHookPattern { get; init; }
    public AobPattern? DsrLockOriginHookPattern { get; init; }
    public AobPattern? SetActionRequestedPattern { get; init; }
    public AobPattern? CSFlipperImpPattern { get; init; }
    public AobPattern? DirectGameSpeedPattern { get; init; }
    public AobPattern? Ds3ChrSpeedMulPattern { get; init; }
    public AobPattern? Ds3BulletUpdatePattern { get; init; }
    public AobPattern? Ds3BulletSpawnPattern { get; init; }
    public AobPattern? Ds3SfxImpPattern { get; init; }
    public AobPattern? NoLogoPattern { get; init; }
    public required AobPattern UpdateCoordsPattern { get; init; }
    public required int UpdateCoordsPatchLength { get; init; }
    public required AobPattern InAirTimerPattern { get; init; }
    public int InAirTimerPatchLength { get; init; } = 5;
    public required AobPattern ChrDbgFlagsPattern { get; init; }
    public int ChrDbgFlagsAdjust { get; init; }
    public AobPattern? CanFastTravelPattern { get; init; }
    public AobPattern? OpenMapPattern { get; init; }
    public AobPattern? CloseMapPattern { get; init; }
    public AobPattern? UnlockEverdarksPattern { get; init; }
    public AobPattern? NoSkillCooldownPattern { get; init; }
    public AobPattern? NoUltimateCooldownPattern { get; init; }
    public AobPattern? VirtualMemFlagPattern { get; init; }
    public AobPattern? EventFlagsPattern { get; init; }
    public AobPattern? MapDebugFlagsPattern { get; init; }
    public AobPattern? SetEventPattern { get; init; }
    public AobPattern? GetEventPattern { get; init; }
    public AobPattern? CSEmkSystemPattern { get; init; }
    public AobPattern? EmkEventInsCtorPattern { get; init; }
    public AobPattern? EmevdSwitchPattern { get; init; }
    public AobPattern? GameManPattern { get; init; }
    public AobPattern? DamageManagerPattern { get; init; }
    public AobPattern? WorldHitManPattern { get; init; }
    public AobPattern? RagdollDrawCallPattern { get; init; }
    public CodePatchSpec[] RagdollExtraPatches { get; init; } = [];
    public int RagdollPosOffset { get; init; } = 0x240;
    public int RagdollPosMatrixPtrOffset { get; init; } = -1;
    public float RagdollMaxDistance { get; init; } = 75f;
    public int RagdollOffset { get; init; } = -1;
    public int RagdollModeOffset { get; init; } = -1;
    public int[] CollisionOffsets { get; init; } = [];
    public int CollisionModeOffset { get; init; } = -1;
    public byte CollisionModeValue { get; init; } = 1;
    public AobPattern? KillplaneDrawCallPattern { get; init; }
    public bool KillplaneUsesRdi { get; init; }
    public int KillplanePartOffset { get; init; } = 0x28;
    public int KillplaneTypeDataOffset { get; init; } = 0x68;
    public AobPattern? WorldChrManDbgPattern { get; init; }
    public AobPattern? DebugFontPatchPattern { get; init; }
    public AobPattern? DbgDrawFlagPattern { get; init; }
    public int EnableDebugDrawOffset { get; init; }
    public int HitboxViewOffset { get; init; }
    public AobPattern? GroupMaskPattern { get; init; }
    public AobPattern? ChrClassBasePattern { get; init; }
    public AobPattern? BonfireWarpPattern { get; init; }
    public AobPattern? DamageMultHookPattern { get; init; }
    public DamageMultHookKind DamageMultKind { get; init; } = DamageMultHookKind.None;
    public int DbgExterminateOffset { get; init; } = -1;
    public AobPattern? FovHookPattern { get; init; }
    public byte[] FovHookOriginal { get; init; } = [0xF3, 0x0F, 0x5C, 0x4E, 0x50];
    public bool FovHookIsPersCamXmm8 { get; init; }
    public float DefaultFov { get; init; } = 48f;
    public CodePatchSpec[] CamAutoRotatePatches { get; init; } = [];
    public AobPattern? GameDataManPattern { get; init; }
    public CodePatchSpec? HideHudPatch { get; init; }
    public int GameDataOptionsOffset { get; init; } = 0x58;
    public int OptionsHudTypeOffset { get; init; } = 0x09;
    public int GameDataIgtOffset { get; init; } = 0xA0;
    public AobPattern? WorldAreaTimePattern { get; init; }
    public CodePatchSpec? VignettePatch { get; init; }
    public CodePatchSpec? ChromaticAberrationPatch { get; init; }
    public int ChromaticAberrationExtraOffset { get; init; } = -1;
    public CodePatchSpec? NoBlackBarsPatch { get; init; }
    public CodePatchSpec? HigherLodsPatch { get; init; }
    public CodePatchSpec[] UnlockFpsPatches { get; init; } = [];
    public int FlipperVsyncOffset { get; init; } = -1;
    public AobPattern? SoloParamRepositoryPattern { get; init; }
    public int GrassLodParamIndex { get; init; } = -1;
    public int PartsDrawParamIndex { get; init; } = -1;
    public TargetSpec? Target { get; init; }
    public int[] HideMapOffsets { get; init; } = [];
    public int HideObjectsOffset { get; init; } = -1;
    public int HideCharactersOffset { get; init; } = -1;
    public int HideSfxOffset { get; init; } = -1;
    public int[] HideGrassOffsets { get; init; } = [];
    public int[] HideExtraObjectsOffsets { get; init; } = [];
    public required int[] ActiveCamMatrixOffsets { get; init; }
    public int ActiveCamMatrixBaseOffset { get; init; } = 0x10;
    public int[]? HavokCoordsOffsets { get; init; }
    public int GameSpeedOffset { get; init; }
    public required int ChrDataFlagsOffset { get; init; }
    public required int ChrNoDeathBit { get; init; }
    public required int ChrNoDamageBit { get; init; }
    public required int ChrNoHitBit { get; init; }
    public required int DbgHiddenOffset { get; init; }
    public required int DbgSilentOffset { get; init; }

    // Feature behavior flags
    public bool IsDirectFollowCamFreeCam { get; init; }
    public bool IsDs2Engine { get; init; }
    public bool UpdateCoordsUsesRsi { get; init; }
    public byte FreeCamEnableMode { get; init; } = 1;
    public byte FreeCamDisableMode { get; init; } = 0;
    public byte FreeCamAllowMoveMode { get; init; } = 3;
    public int ChrDataModuleOffset { get; init; }
    public int ChrSuperArmorModuleOffset { get; init; }
    public bool NoGravityOnPlayerIns { get; init; }
    public int NoGravityBit { get; init; }
    public bool GodModeOnPlayerIns { get; init; }
    public int InfinitePoiseOffset { get; init; }
    public int InfinitePoiseBit { get; init; }
    public bool NeedsDsrDebugDrawHook { get; init; }
    public bool SupportsBorderlessWindow { get; init; }

    // Patch bytes
    public byte[] EnableFreeCamPatch { get; init; } = [];
    public byte[] EnableFreeCamOriginal { get; init; } = [];
    public byte[] SetActionRequestedOriginal { get; init; } = [];
    public byte[] NoLogoPatchBytes { get; init; } = [0x90, 0x90];
    public int FastNoLogoRva { get; init; }
    public byte[] FastNoLogoExpectedBytes { get; init; } = [];

    // Structure offsets
    public required int PlayerInsOffset { get; init; }
    public required int ChrModulesOffset { get; init; }
    public required int ChrPhysicsModuleOffset { get; init; }
    public required int ChrPhysicsCoordsOffset { get; init; }
    public required int ChrFlagsOffset { get; init; }
    public required int ChrNoMoveBit { get; init; }
    public required int NoGravityOffset { get; init; }

    public required int GameRendOffset { get; init; }
    public int CamModeOffset { get; init; }
    public required int DebugCamOffset { get; init; }
    public int DebugCamMatrixOffset { get; init; } = 0x10;
    public required int CamCoordsOffset { get; init; }

    public int GxAaConfigOffset { get; init; }
    public int GxDisableTaaOffset { get; init; }
    public int GxEnableMotionBlurOffset { get; init; }

    public static GameProfile EldenRing { get; } = new()
    {
        Id = "elden_ring",
        DisplayName = "Elden Ring",
        ProcessName = "eldenring",
        SteamAppId = "1245620",
        SteamRelativeExePath = @"steamapps\common\ELDEN RING\Game\eldenring.exe",
        AccentHex = "#D4A359",

        WorldChrManPattern = new(
            [0x41, 0x8B, 0xF0, 0x48, 0x8B, 0xDA, 0x48, 0x8B, 0xF9, 0x4C, 0x8B, 0xB5, 0xE8, 0x00, 0x00, 0x00, 0x4C, 0x8B, 0xBD, 0xF0, 0x00, 0x00, 0x00, 0x45, 0x33, 0xE4],
            "xxxxxxxxxxxxxxxxxxxxxxxxxx",
            0x1A, AddressingMode.Relative, 3, 7),

        FieldAreaPattern = new(
            [0x48, 0x8B, 0x3D, 0x00, 0x00, 0x00, 0x00, 0x49, 0x8B, 0xD8, 0x48, 0x8B, 0xF2, 0x48, 0x8B, 0xE9, 0x48, 0x85, 0xFF, 0x0F, 0x84, 0xB3, 0x00, 0x00, 0x00],
            "xxx????xxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Relative, 3, 7),

        GxRendererPattern = new(
            [0x48, 0x8B, 0x15, 0x00, 0x00, 0x00, 0x00, 0x48, 0x85, 0xD2, 0x74, 0x28, 0x48, 0x8B, 0x82, 0x60, 0x3A, 0x01, 0x00],
            "xxx????xxxxxxxxxxxx",
            0, AddressingMode.Relative, 3, 7),

        // GXFXCGAppearanceRadialBlur::Render: `je epilogue` (0F 84 at +0x45) -> `nop; jmp epilogue` (90 E9)
        ErRadialBlurPatchPattern = new(
            [0x40, 0x55, 0x56, 0x41, 0x54, 0x41, 0x55, 0x41, 0x56, 0x48, 0x8D, 0xAC, 0x24, 0xA0, 0xF5, 0xFF, 0xFF, 0x48, 0x81, 0xEC, 0x60, 0x0B, 0x00, 0x00],
            "xxxxxxxxxxxxxxxxxxxxxxxx",
            0x45, AddressingMode.Absolute),

        EnableFreeCamPattern = new(
            [0xF3, 0x0F, 0x59, 0xC2, 0xF3, 0x0F, 0x58, 0xC1, 0xF3, 0x0F, 0x11, 0x43],
            "xxxxxxxxxxxx",
            0xD, AddressingMode.Relative, 1, 5),

        IsWorldPausedPattern = new(
            [0x0F, 0x84, 0x87, 0x00, 0x00, 0x00, 0xC6, 0x83],
            "xxxxxxxx",
            0, AddressingMode.Absolute),

        SetActionRequestedPattern = new(
            [0x74, 0x05, 0x49, 0x09, 0x41, 0x10],
            "xxxxxx",
            2, AddressingMode.Absolute),

        CSFlipperImpPattern = new(
            [0xF3, 0x0F, 0x10, 0xB7, 0x14, 0x01, 0x00, 0x00, 0x85],
            "xxxxxxxxx",
            0xC, AddressingMode.Relative, 3, 7),
        NoLogoPattern = new(
            [0x48, 0x85, 0xD2, 0x74, 0x07, 0xC6, 0x82],
            "xxxxxxx",
            0x18, AddressingMode.Absolute),
        UpdateCoordsPattern = new(
            [0x0F, 0x11, 0x43, 0x70, 0xC7, 0x43],
            "xxxxxx",
            0, AddressingMode.Absolute),
        UpdateCoordsPatchLength = 11, // movups [rbx+70],xmm0 (4) + mov dword [rbx+7c],3f800000 (7)
        InAirTimerPattern = new(
            [0xF3, 0x0F, 0x11, 0x43, 0x18, 0xC6],
            "xxxxxx",
            0, AddressingMode.Absolute),
        ChrDbgFlagsPattern = new(
            [0x80, 0x3D, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0F, 0x85, 0x6C],
            "xx????xxxx",
            0, AddressingMode.Relative, 2, 7),
        CanFastTravelPattern = new(
            [0x74, 0x14, 0xBA, 0x16, 0x01, 0x00, 0x00],
            "xxxxxxx",
            0xC, AddressingMode.Absolute),
        OpenMapPattern = new(
            [0x84, 0xC0, 0x74, 0x2E, 0xC7, 0x45, 0x50],
            "xxxxxxx",
            2, AddressingMode.Absolute),
        CloseMapPattern = new(
            [0xFF, 0x50, 0x60, 0x48, 0x8D, 0x8B, 0xD8, 0x27, 0x00, 0x00, 0x66, 0xC7, 0x83, 0x44, 0x0A, 0x00, 0x00, 0x00, 0x00, 0xC6, 0x83, 0x46, 0x0A, 0x00, 0x00, 0x00],
            "xxxxxxxxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),
        DamageManagerPattern = new(
            [0x48, 0x3B, 0xDF, 0x0F, 0x84, 0x87, 0x01],
            "xxxxxxx",
            0x27, AddressingMode.Relative, 3, 7),
        HitboxViewOffset = 0xA8,
        WorldHitManPattern = new(
            [0x48, 0x8B, 0x2D, 0x00, 0x00, 0x00, 0x00, 0x48, 0x63, 0xD8],
            "xxx????xxx",
            0, AddressingMode.Relative, 3, 7),
        RagdollDrawCallPattern = new(
            [0xE8, 0x00, 0x00, 0x00, 0x00, 0x90, 0xE9, 0x00, 0x00, 0x00, 0x00, 0xCC, 0xE2, 0x48, 0x90, 0xE4, 0x69, 0xE4, 0xBD, 0x4C, 0xE8],
            "x????xx????xxxxxxxxxx",
            0, AddressingMode.Absolute),
        RagdollOffset = 0xF,
        GroupMaskPattern = new(
            [0x80, 0x3D, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0F, 0x10, 0x00],
            "xx????xxxx",
            0, AddressingMode.Relative, 2, 7),
        HideMapOffsets = [0x1, 0xB],
        HideObjectsOffset = 0x9,
        HideCharactersOffset = 0xD,
        HideSfxOffset = 0xE,
        HideGrassOffsets = [0x11],
        HideExtraObjectsOffsets = [0x2, 0x3, 0x4, 0x5, 0x6, 0x7, 0x8, 0xA, 0xC, 0xF],
        ActiveCamMatrixOffsets = [0x20, 0x18],
        GameSpeedOffset = 0x2CC,
        ChrDataFlagsOffset = 0x19B,
        ChrNoDeathBit = 1 << 0,
        ChrNoDamageBit = 1 << 1,
        ChrNoHitBit = 1 << 3,
        DbgHiddenOffset = 0x8,
        DbgSilentOffset = 0x9,
        DbgExterminateOffset = 0x1,
        VirtualMemFlagPattern = new(
            [0x48, 0x8B, 0x3D, 0x00, 0x00, 0x00, 0x00, 0x48, 0x85, 0xFF, 0x74, 0x53],
            "xxx????xxxxx",
            0, AddressingMode.Relative, 3, 7),
        SetEventPattern = new(
            [0x48, 0x89, 0x5C, 0x24, 0x08, 0x44, 0x8B, 0x49, 0x1C, 0x44, 0x8B, 0xD2, 0x33, 0xD2, 0x41, 0x8B, 0xC2, 0x41, 0xF7, 0xF1],
            "xxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),
        MapDebugFlagsPattern = new(
            [
                0x0F, 0xB6, 0x05, 0x00, 0x00, 0x00, 0x00, 0x88, 0x83, 0x00, 0x00, 0x00, 0x00,
                0x0F, 0xB6, 0x05, 0x00, 0x00, 0x00, 0x00, 0x88, 0x83, 0x00, 0x00, 0x00, 0x00,
                0x0F, 0xB6, 0x05, 0x00, 0x00, 0x00, 0x00, 0x88, 0x83, 0x00, 0x00, 0x00, 0x00,
                0x0F, 0xB6, 0x05, 0x00, 0x00, 0x00, 0x00, 0x88, 0x83, 0x00, 0x00, 0x00, 0x00
            ],
            "xxx????xx????xxx????xx????xxx????xx????xxx????xx????",
            0, AddressingMode.Relative, 3, 7),
        GameManPattern = new(
            [0x0F, 0x28, 0x01, 0x0F, 0x11, 0x80, 0xB0, 0x0A, 0x00, 0x00, 0xC3],
            "xxxxxxxxxxx",
            -0x7, AddressingMode.Relative, 3, 7),
        BonfireWarpPattern = new(
            [0xC7, 0x44, 0x24, 0x30, 0x10, 0x27, 0x00, 0x00, 0x48, 0x8B, 0xCF],
            "xxxxxxxxxxx",
            -0x14, AddressingMode.Absolute),
        DamageMultKind = DamageMultHookKind.Xmm6R13Attacker,
        DamageMultHookPattern = new(
            [0xC7, 0x85, 0x80, 0x01, 0x00, 0x00, 0x00, 0x00, 0x80, 0x3F, 0x48, 0x85, 0xDB, 0x75, 0x2E],
            "xxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        EnableFreeCamPatch = [0xB0, 0x01, 0xC3],
        EnableFreeCamOriginal = [0xEB, 0x80, 0xCC],
        SetActionRequestedOriginal = [0x49, 0x09, 0x41, 0x10],

        PlayerInsOffset = 0x1E508,
        ChrModulesOffset = 0x190,
        ChrPhysicsModuleOffset = 0x68,
        ChrPhysicsCoordsOffset = 0x70,
        ChrFlagsOffset = 0x538, // ER 2.7.0 - 2.7.2 (1.16.1)
        ChrNoMoveBit = 1 << 5,
        NoGravityOffset = 0x1D6, // on ChrPhysicsModule

        GameRendOffset = 0x20,
        CamModeOffset = 0xC8,
        DebugCamOffset = 0xD0,
        CamCoordsOffset = 0x40,

        GxAaConfigOffset = 0x13A60,
        GxDisableTaaOffset = 0x9,
        GxEnableMotionBlurOffset = 0x20,

        FovHookPattern = new(
            [
                0x44, 0x0F, 0x29, 0x44, 0x24, 0x60,
                0x48, 0x8B, 0xDA,
                0, 0, 0, 0, 0, 0,
                0x48, 0x8B, 0xF9,
                0xF3, 0x48, 0x0F, 0x2A, 0xCE,
                0xF3, 0x48, 0x0F, 0x2A, 0xC5,
                0xF3, 0x0F, 0x5E, 0xC8,
                0xF3, 0x0F, 0x11, 0x49, 0x54
            ],
            "xxxxxxxxx??????xxxxxxxxxxxxxxxxxxxxxx",
            9, AddressingMode.Absolute),
        FovHookOriginal = [0xF3, 0x44, 0x0F, 0x10, 0x41, 0x50],
        FovHookIsPersCamXmm8 = true,

        GameDataManPattern = new(
            [0x0F, 0x84, 0x27, 0x01, 0x00, 0x00, 0xF6, 0x41],
            "xxxxxxxx",
            -0x1B, AddressingMode.Relative, 3, 7),
        WorldAreaTimePattern = new(
            [0x48, 0x8B, 0x2D, 0x00, 0x00, 0x00, 0x00, 0x48, 0xC1],
            "xxx????xx",
            0, AddressingMode.Relative, 3, 7),
        CSEmkSystemPattern = new(
            [0x0F, 0x11, 0x80, 0x8C],
            "xxxx",
            0x7, AddressingMode.Relative, 3, 7),
        EmkEventInsCtorPattern = new(
            [0x75, 0x0C, 0x0F, 0xB7, 0x47],
            "xxxxx",
            -0x2E, AddressingMode.Relative, 1, 5),
        EmevdSwitchPattern = new(
            [
                0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x83, 0xEC, 0x20, 0x49, 0x8B, 0x80, 0xD0, 0x00, 0x00, 0x00,
                0x49, 0x8B, 0xF8, 0x8B, 0x10, 0x81, 0xFA, 0xE8, 0x03, 0x00, 0x00, 0x0F, 0x87, 0x00, 0x00, 0x00, 0x00,
                0x0F, 0x84, 0x00, 0x00, 0x00, 0x00, 0x83, 0xFA, 0x14, 0x0F, 0x87
            ],
            "xxxxxxxxxxxxxxxxxxxxxxxxxxxxxx????xx????xxxxx",
            0, AddressingMode.Absolute),
        VignettePatch = new(
            new([0xF3, 0x0F, 0x10, 0, 0, 0xF3, 0x0F, 0x59, 0, 0, 0, 0, 0, 0xE8, 0, 0, 0, 0, 0xF3, 0x41, 0x0F, 0, 0, 0, 0, 0, 0, 0, 0x4C, 0x8D, 0, 0, 0, 0, 0, 0, 0x48],
                "xxx??xxx?????x????xxx???????xx??????x", 23, AddressingMode.Absolute),
            [0xF3, 0x0F, 0x5C, 0xC0, 0x90],
            [0xF3, 0x45, 0x0F, 0x59, 0xC2]),
        ChromaticAberrationPatch = new(
            new([0x0F, 0x11, 0x43, 0x60, 0x48, 0x8D, 0x8B, 0x80, 0x00, 0x00, 0x00, 0x0F, 0x10, 0x87, 0xA0, 0x00, 0x00, 0x00, 0x0F, 0x11, 0x41, 0xF0, 0x48, 0x8D, 0x87, 0xB0, 0x00, 0x00, 0x00, 0x0F, 0x10, 0x08, 0x0F, 0x11, 0x09],
                "xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx", 47, AddressingMode.Absolute),
            [0x66, 0x0F, 0xEF, 0xC9],
            [0x0F, 0x11, 0x49, 0x20]),
        NoBlackBarsPatch = new(
            new([0x00, 0x4F, 0x45, 0x8B, 0x94, 0xCC], "?xxxxx", 0, AddressingMode.Absolute),
            [0xEB],
            [0x74]),
        SoloParamRepositoryPattern = new(
            [0x45, 0x33, 0xC0, 0xBA, 0x8F],
            "xxxxx",
            -0x10, AddressingMode.Relative, 3, 7),
        GrassLodParamIndex = 66,
        PartsDrawParamIndex = 68,

        Target = new()
        {
            LockedTargetHookPattern = new(
                [0x48, 0x85, 0xC0, 0x74, 0x5C, 0x4D, 0x85, 0xED, 0x74, 0x17, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xE8],
                "xxxxxxxxxx???????x",
                10, AddressingMode.Absolute),
            LockedTargetOrigBytes = [0x48, 0x8B, 0x8F, 0x88, 0x00, 0x00, 0x00],
            LockedTargetReg = LockedTargetReg.AfterOrigRax,

            HpOffsets = [0x190, 0x0, 0x138],
            MaxHpOffsets = [0x190, 0x0, 0x13C],
            PoiseOffsets = [0x190, 0x40, 0x10],
            MaxPoiseOffsets = [0x190, 0x40, 0x14],
            PoiseTimerOffsets = [0x190, 0x40, 0x1C],

            ResistBaseOffsets = [0x190, 0x20],
            NpcParamOffsets = [0x580, 0xC0, 0x18],
            Resists =
            [
                new("Poison", "#78C257", 0x10, 0x2C, false, 0x64, [90000, 14506, 9642]),
                new("Scarlet Rot", "#D95F43", 0x14, 0x30, false, 0x68, [90010, 14506, 9642]),
                new("Bleed", "#C93B4B", 0x18, 0x34, false, 0x178, [90020, 14506, 9642]),
                new("Frost", "#69B8E8", 0x20, 0x3C, false, 0x180, [90040, 14506, 9642]),
                new("Sleep", "#9C7AE8", 0x24, 0x40, false, 0x184, [90300, 5852, 9648, 9642]),
                new("Madness", "#E6A832", 0x28, 0x44, false, 0x188, [90060, 9642, 18656]),
                new("Death Blight", "#8B8F9E", 0x1C, 0x38, false, 0x17C, [90030, 9634, 9642, 14506]),
            ],

            SpeedOffsets = [0x190, 0x28, 0x17C8],
            DisableAiOffsets = [0x538],
            DisableAiBit = 0x30, // NoAttack (0x10) | NoMove (0x20) — avoids [0x58,0xC8,0x24] which triggers boss death/reward scripts
            NoAttackOffsets = [0x538],
            NoAttackBit = 0x10,
            AiThinkOffsets = [0x580, 0xC0],
            ForceActOffset = 0xE9C1,
            LastActOffset = 0xE9C2
        },

        UnlockFpsPatches =
        [
            // CSFlipper: NOP mov [rbx+0x18], esi (VSync) and change 1/60f -> 1/240f (240 FPS)
            new(
                new([0x89, 0x73, 0x18, 0xC7, 0x43, 0x1C, 0x89, 0x88, 0x88, 0x3C, 0xEB, 0x6D],
                    "xxxxxxxxxxxx", 0, AddressingMode.Absolute),
                [0x90, 0x90, 0x90, 0xC7, 0x43, 0x1C, 0x89, 0x88, 0x88, 0x3B],
                [0x89, 0x73, 0x18, 0xC7, 0x43, 0x1C, 0x89, 0x88, 0x88, 0x3C])
        ],
        FlipperVsyncOffset = 0x18,

        LockTgtManPattern = new(
            [0x48, 0x8B, 0x0D, 0, 0, 0, 0, 0x80, 0xB9, 0x30, 0x28, 0x00, 0x00],
            "xxx????xxxxxx",
            0, AddressingMode.Relative, 3, 7),
        ErLockOriginHookPattern = new(
            [0x48, 0x8B, 0x86, 0x38, 0x28, 0x00, 0x00, 0x0F, 0x28, 0x40, 0x10, 0x0F, 0x29, 0x45, 0x00, 0x0F, 0x28, 0x48, 0x20, 0x0F, 0x29, 0x4D, 0x10, 0x0F, 0x28, 0x40, 0x30, 0x0F, 0x28, 0x48, 0x40],
            "xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute)
    };

    public static GameProfile Nightreign { get; } = new()
    {
        Id = "nightreign",
        DisplayName = "ER: Nightreign",
        ProcessName = "nightreign",
        SteamAppId = "2622380",
        SteamRelativeExePath = @"steamapps\common\ELDEN RING NIGHTREIGN\Game\nightreign.exe",
        AccentHex = "#4E6FD0",

        WorldChrManPattern = new(
            [0x48, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0xC7, 0x44, 0x24, 0x20, 0x06, 0x00, 0x00, 0x00, 0xC7, 0x44, 0x24, 0x24, 0x01, 0x00, 0x00, 0x00, 0x48, 0xC7, 0x44, 0x24, 0x30, 0xFF, 0xFF, 0xFF, 0xFF, 0xC7, 0x44, 0x24, 0x38, 0x20, 0x00, 0x00, 0x00],
            "xxx????xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Relative, 3, 7),

        FieldAreaPattern = new(
            [0x48, 0x8B, 0x1D, 0x00, 0x00, 0x00, 0x00, 0x48, 0x85, 0xDB, 0x74, 0x1A, 0x48, 0x8D, 0x54, 0x24, 0x30, 0x48, 0x8B, 0xCB],
            "xxx????xxxxxxxxxxxxx",
            0, AddressingMode.Relative, 3, 7),

        GxRendererPattern = new(
            [0x48, 0x8B, 0x15, 0x00, 0x00, 0x00, 0x00, 0x48, 0x85, 0xD2, 0x74, 0x18, 0x48, 0x8B, 0x82, 0x20, 0x41, 0x01, 0x00, 0x48, 0x85, 0xC0, 0x74, 0x0C],
            "xxx????xxxxxxxxxxxxxxxxx",
            0, AddressingMode.Relative, 3, 7),

        // GXFXCGAppearanceRadialBlur::Render: `je epilogue` (0F 84 at +5) -> `nop; jmp epilogue` (90 E9)
        ErRadialBlurPatchPattern = new(
            [0x41, 0x83, 0x79, 0x78, 0x00, 0x0F, 0x84, 0, 0, 0, 0, 0x48, 0x8D, 0x95, 0x40, 0x05, 0x00, 0x00, 0x49, 0x8B, 0xC8, 0xE8, 0, 0, 0, 0, 0x45, 0x0F, 0x57, 0xFF, 0x41, 0x83, 0x7C, 0x24, 0x38, 0x00, 0x74, 0x0B],
            "xxxxx??????xxxxxxxxxxx????xxxxxxxxxxxx",
            5, AddressingMode.Absolute),

        EnableFreeCamPattern = new(
            [0xE8, 0x00, 0x00, 0x00, 0x00, 0x84, 0xC0, 0x75, 0x42, 0x48, 0x8B, 0x43, 0x60, 0xF3, 0x0F, 0x10, 0x88, 0x94, 0x00, 0x00, 0x00, 0xF3, 0x0F, 0x10, 0x90, 0x90, 0x00, 0x00, 0x00],
            "x????xxxxxxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Relative, 1, 5),

        IsWorldPausedPattern = new(
            [0x0F, 0x84, 0x00, 0x00, 0x00, 0x00, 0xC6, 0x83, 0x30, 0x04, 0x00, 0x00, 0x00, 0x4C, 0x8D, 0x3D, 0x00, 0x00, 0x00, 0x00, 0x4C, 0x89, 0x7C, 0x24, 0x50],
            "xx????xxxxxxxxxx????xxxxx",
            0, AddressingMode.Absolute),

        SetActionRequestedPattern = new(
            [0x49, 0x89, 0x51, 0x10, 0xC3, 0x48, 0xF7, 0xD0, 0x48, 0x23, 0xC2, 0x49, 0x89, 0x41, 0x10, 0xC3],
            "xxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        CSFlipperImpPattern = new(
            [0xEB, 0x05, 0xF3, 0x0F, 0x10, 0x76, 0x08, 0x48, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x48, 0x85, 0xC9, 0x75, 0x2E],
            "xxxxxxxxxx????xxxxx",
            7, AddressingMode.Relative, 3, 7),
        NoLogoPattern = new(
            [0xC6, 0x82, 0xA8, 0x02, 0x00, 0x00, 0x00, 0xE8, 0x00, 0x00, 0x00, 0x00, 0xE8, 0x00, 0x00, 0x00, 0x00, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x80, 0xBF, 0xB8, 0x00, 0x00, 0x00, 0x00, 0x74, 0x00],
            "xxxxxxxx????x????x????xxxxxxxx?",
            29, AddressingMode.Absolute),
        UpdateCoordsPattern = new(
            [0xF3, 0x0F, 0x11, 0x73, 0x70, 0xF3, 0x0F, 0x11, 0x7B, 0x74, 0xF3, 0x44, 0x0F, 0x11, 0x43, 0x78, 0xC7, 0x43, 0x7C, 0x00, 0x00, 0x80, 0x3F],
            "xxxxxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),
        UpdateCoordsPatchLength = 16, // movss [rbx+70],xmm6 (5) + movss [rbx+74],xmm7 (5) + movss [rbx+78],xmm8 (6)
        InAirTimerPattern = new(
            [0xF3, 0x0F, 0x11, 0x47, 0x18, 0xEB, 0x07, 0xC7, 0x47, 0x18, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x4C, 0x24, 0x40, 0x48, 0x33, 0xCC],
            "xxxxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),
        ChrDbgFlagsPattern = new(
            [0x80, 0x3D, 0x00, 0x00, 0x00, 0x00, 0x00, 0x75, 0x08, 0x32, 0xC0, 0x48, 0x83, 0xC4, 0x20, 0x5B, 0xC3],
            "xx????xxxxxxxxxxx",
            0, AddressingMode.Relative, 2, 7),
        UnlockEverdarksPattern = new(
            [0x49, 0x8B, 0xCE, 0x45, 0x84, 0xFF, 0x74, 0x07, 0xE8, 0x00, 0x00, 0x00, 0x00, 0xEB, 0x05, 0xE8, 0x00, 0x00, 0x00, 0x00],
            "xxxxxxxxx????xxx????",
            6, AddressingMode.Absolute),
        NoSkillCooldownPattern = new(
            [0x00, 0x00, 0x00, 0x48, 0x8D, 0x44, 0x24, 0x08, 0x48, 0x83, 0xC1, 0x20, 0xC6, 0x44, 0x24, 0x08, 0x00, 0x80, 0x39, 0x00],
            "???xxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),
        NoUltimateCooldownPattern = new(
            [0x00, 0x00, 0x00, 0x00, 0x0F, 0x28, 0xC1, 0x4C, 0x8B, 0xC1, 0xA8, 0x02, 0x75, 0x5C, 0xA8, 0x10, 0x75, 0x58],
            "????xxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),
        VirtualMemFlagPattern = new(
            [0x48, 0x83, 0x3D, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0F, 0x84, 0x00, 0x00, 0x00, 0x00, 0x0F, 0x57, 0xC0, 0xF3, 0x0F, 0x7F, 0x44, 0x24, 0x28, 0x45, 0x33, 0xC0],
            "xxx????xxx????xxxxxxxxxxxx",
            0, AddressingMode.Relative, 3, 8),
        SetEventPattern = new(
            [0x48, 0x89, 0x5C, 0x24, 0x08, 0x44, 0x8B, 0x49, 0x1C, 0x44, 0x8B, 0xD2, 0x33, 0xD2, 0x41, 0x8B, 0xC2, 0x41, 0xF7, 0xF1],
            "xxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),
        GetEventPattern = new(
            [0x44, 0x8B, 0x41, 0x1C, 0x44, 0x8B, 0xDA, 0x33, 0xD2, 0x41, 0x8B, 0xC3, 0x41, 0xF7, 0xF0, 0x4C, 0x8B, 0xD1, 0x45, 0x33, 0xC9],
            "xxxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),
        CSEmkSystemPattern = new(
            [0x48, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x48, 0x85, 0xC9, 0x75, 0x2E, 0x48, 0x8D, 0x0D, 0x00, 0x00, 0x00, 0x00, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x4C, 0x8B, 0xC8, 0x4C, 0x8D, 0x05, 0x00, 0x00, 0x00, 0x00, 0xBA, 0xB8, 0x00, 0x00, 0x00, 0x48, 0x8D, 0x0D, 0x00, 0x00, 0x00, 0x00, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8D, 0x54, 0x24, 0x20, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0xC8, 0x48, 0x85, 0xC0],
            "xxx????xxxxxxxx????x????xxxxxx????xxxxxxxx????x????xxx????xxxxxx????xxxxxx",
            0, AddressingMode.Relative, 3, 7),
        EmkEventInsCtorPattern = new(
            [0x48, 0x89, 0x5C, 0x24, 0x10, 0x48, 0x89, 0x6C, 0x24, 0x18, 0x48, 0x89, 0x74, 0x24, 0x20, 0x48, 0x89, 0x4C, 0x24, 0x08, 0x57, 0x48, 0x83, 0xEC, 0x40, 0x49, 0x8B, 0xD9, 0x49, 0x8B, 0xF8],
            "xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),
        EmevdSwitchPattern = new(
            [0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x83, 0xEC, 0x20, 0x49, 0x8B, 0x80, 0xC0, 0x00, 0x00, 0x00, 0x49, 0x8B, 0xF8],
            "xxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),
        GameManPattern = new(
            [0x48, 0x8B, 0x15, 0x00, 0x00, 0x00, 0x00, 0x48, 0x81, 0xC2, 0x00, 0x0B, 0x00, 0x00, 0x48, 0x8B, 0xCA, 0x48, 0xF7, 0xD9, 0x83, 0xE1, 0x03, 0x48, 0x8B, 0x42, 0x18, 0x48, 0x8D, 0x3C, 0x11],
            "xxx????xxx?xxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Relative, 3, 7),
        GameDataManPattern = new(
            [0x48, 0x83, 0x3D, 0x00, 0x00, 0x00, 0x00, 0x00, 0x74, 0x07, 0xE8, 0x00, 0x00, 0x00, 0x00, 0xEB, 0x08, 0x41, 0x0F, 0xB6, 0x87, 0xC8, 0x00, 0x00, 0x00, 0x3C, 0x02],
            "xxx????xxxx????xxxxxxxxxxxx",
            0, AddressingMode.Relative, 3, 8),
        GameDataOptionsOffset = 0x98,
        GameDataIgtOffset = 0x08,
        WorldAreaTimePattern = new(
            [0x48, 0x83, 0x3D, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0F, 0x84, 0x00, 0x00, 0x00, 0x00, 0xF3, 0x41, 0x0F, 0x10, 0x47, 0x60, 0xF3, 0x0F, 0x5C, 0xC6],
            "xxx????xxx????xxxxxxxxxx",
            0, AddressingMode.Relative, 3, 8),
        ChromaticAberrationPatch = new(
            new([
                0x4C, 0x8D, 0x05, 0, 0, 0, 0,
                0x8B, 0x54, 0x24, 0x40, 0x48, 0x8B, 0, 0xE8, 0, 0, 0, 0,
                0x48, 0x8D, 0, 0, 0, 0, 0, 0x48, 0, 0, 0, 0, 0, 0,
                0xC6, 0, 0, 0, 0, 0, 0, 0x48, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
                0xC6, 0, 0, 0, 0, 0, 0, 0x4C, 0, 0, 0, 0, 0, 0,
                0x4C, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x48
            ],
            "xxx????xxxxxx?x????xx?????x??????x??????x??????????x??????x??????x????????????x",
            -7, AddressingMode.Absolute),
            [0x90, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90],
            []),
        ChromaticAberrationExtraOffset = 0x7B,
        NoBlackBarsPatch = new(
            new([0x85, 0xC0, 0x74, 0x73, 0x46, 0x8B, 0x84, 0x21, 0xB4, 0x04, 0x00, 0x00, 0x45, 0x85, 0xC0, 0x00],
                "xxxxxxxxxxxxxxx?", 0x0F, AddressingMode.Absolute),
            [0xEB],
            [0x74]),
        FovHookPattern = new(
            [
                0x44, 0x0F, 0x29, 0x44, 0x24, 0x60,
                0x48, 0x8B, 0xDA,
                0, 0, 0, 0, 0, 0,
                0x48, 0x8B, 0xF9,
                0xF3, 0x48, 0x0F, 0x2A, 0xCE,
                0xF3, 0x48, 0x0F, 0x2A, 0xC5,
                0xF3, 0x0F, 0x5E, 0xC8,
                0xF3, 0x0F, 0x11, 0x49, 0x54
            ],
            "xxxxxxxxx??????xxxxxxxxxxxxxxxxxxxxxx",
            9, AddressingMode.Absolute),
        FovHookOriginal = [0xF3, 0x44, 0x0F, 0x10, 0x41, 0x50],
        FovHookIsPersCamXmm8 = true,
        SoloParamRepositoryPattern = new(
            [0x48, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x49, 0x83, 0xC7, 0x10, 0x48, 0x83, 0xED, 0x10, 0x66, 0x0F, 0x6F, 0xC1, 0x66, 0x41, 0x0F, 0x7E, 0xCC],
            "xxx????xxxxxxxxxxxxxxxxx",
            0, AddressingMode.Relative, 3, 7),
        GrassLodParamIndex = 67,
        PartsDrawParamIndex = 69,
        DamageManagerPattern = new(
            [0x48, 0x8B, 0x05, 0x00, 0x00, 0x00, 0x00, 0x48, 0x85, 0xC0, 0x75, 0x3B, 0x48, 0x8D, 0x0D, 0x00, 0x00, 0x00, 0x00, 0xE8],
            "xxx????xxxxxxxx????x",
            0, AddressingMode.Relative, 3, 7),
        HitboxViewOffset = 0xA0,
        WorldHitManPattern = new(
            [0x45, 0x0F, 0xB6, 0xC0, 0x89, 0x44, 0x24, 0x20, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x48, 0x85, 0xC9],
            "xxxxxxxxx????xxx????xxx",
            13, AddressingMode.Relative, 3, 7),
        RagdollDrawCallPattern = new(
            [0x84, 0xC0, 0x74, 0x0B, 0x48, 0x8B, 0xD7, 0x48, 0x8B, 0xCB, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x80, 0xBB, 0x51, 0x02, 0x00, 0x00, 0x00, 0x74, 0x0B],
            "xxxxxxxxxxx????xxxxxxxxx",
            10, AddressingMode.Absolute),
        RagdollExtraPatches =
        [
            // Skip Type 3 pure-black proxy collider under characters/NPCs
            new(
                new([0x83, 0xE8, 0x01, 0x74, 0x3D, 0x83, 0xE8, 0x01, 0x74, 0x28, 0x83, 0xF8, 0x01, 0x75, 0x41],
                    "xxxxxxxxxxxxxxx", 15, AddressingMode.Absolute),
                [0xE9, 0x1D, 0x02, 0x00, 0x00],
                [0x33, 0xD2, 0x48, 0x8D, 0x4C]),
            // Skip Loop 2 red joint/anchor spheres (0.1m spheres)
            new(
                new([0x49, 0x8B, 0x4E, 0x78, 0x48, 0x8B, 0x51, 0x50, 0x4C, 0x63, 0x7A, 0x38, 0x4D, 0x85, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xC7, 0x45, 0xDC, 0x00, 0x00, 0x80, 0x3F],
                    "xxxxxxxxxxxxxxx??????xxxxxxx", 15, AddressingMode.Absolute),
                [0xE9, 0x9A, 0x02, 0x00, 0x00, 0x90],
                [0x0F, 0x8E, 0x99, 0x02, 0x00, 0x00]),
        ],
        RagdollOffset = 0xF,
        GroupMaskPattern = new(
            [0xC6, 0x05, 0x00, 0x00, 0x00, 0x00, 0x01, 0x48, 0x8B, 0xCF, 0xE8, 0x00, 0x00, 0x00, 0x00, 0xC7, 0x87, 0xB0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xE9],
            "xx????xxxxx????xxxxxxxxxxx",
            0, AddressingMode.Relative, 2, 7),
        HideMapOffsets = [0x1, 0x7],
        HideObjectsOffset = 0x5,
        HideCharactersOffset = 0x9,
        HideSfxOffset = 0xA,
        HideGrassOffsets = [0xD],
        HideExtraObjectsOffsets = [0x2, 0x3, 0x4, 0x6, 0x8, 0xB],
        ActiveCamMatrixOffsets = [0x68],
        GameSpeedOffset = 0x2D4,
        ChrDataFlagsOffset = 0x189,
        ChrNoDeathBit = (1 << 1) | (1 << 2),
        ChrNoDamageBit = 1 << 3,
        ChrNoHitBit = 1 << 3,
        DbgHiddenOffset = 0x5,
        DbgSilentOffset = 0x6,
        DbgExterminateOffset = 0x1,
        DamageMultKind = DamageMultHookKind.Xmm6R12Attacker,
        DamageMultHookPattern = new(
            [0x41, 0x8B, 0x86, 0x84, 0x01, 0x00, 0x00, 0x41, 0x89, 0x86, 0xBC, 0x01, 0x00, 0x00, 0x80, 0x7D, 0x80, 0x00, 0x74, 0x08, 0xF3, 0x0F, 0x10, 0x35],
            "xxxxxxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        EnableFreeCamPatch = [0xB0, 0x01, 0xC3],
        EnableFreeCamOriginal = [0xEB, 0x88, 0xCC],
        SetActionRequestedOriginal = [0x49, 0x89, 0x51, 0x10],

        PlayerInsOffset = 0x174E8,
        ChrModulesOffset = 0x1B8,
        ChrPhysicsModuleOffset = 0x68,
        ChrPhysicsCoordsOffset = 0x70,
        ChrFlagsOffset = 0x550,
        ChrNoMoveBit = 1 << 5,
        NoGravityOffset = 0x1E6, // on ChrPhysicsModule (matches NightfarerTool NoClip_UpdateCoords)

        GameRendOffset = 0x20,
        CamModeOffset = 0xA4,
        DebugCamOffset = 0xB0,
        CamCoordsOffset = 0x40,

        GxAaConfigOffset = 0x14120,
        GxDisableTaaOffset = 0x9,
        GxEnableMotionBlurOffset = 0x20,

        UnlockFpsPatches =
        [
            // CSFlipper: NOP mov [rbx+0x18], esi (VSync) and change 1/60f -> 1/240f (240 FPS)
            new(
                new([0x89, 0x73, 0x18, 0xC7, 0x43, 0x20, 0x89, 0x88, 0x88, 0x3C, 0xEB, 0x5B],
                    "xxxxxxxxxxxx", 0, AddressingMode.Absolute),
                [0x90, 0x90, 0x90, 0xC7, 0x43, 0x20, 0x89, 0x88, 0x88, 0x3B],
                [0x89, 0x73, 0x18, 0xC7, 0x43, 0x20, 0x89, 0x88, 0x88, 0x3C])
        ],
        FlipperVsyncOffset = 0x18,

        LockTgtManPattern = new(
            [0x48, 0x8B, 0x0D, 0, 0, 0, 0, 0x80, 0xB9, 0x30, 0x28, 0x00, 0x00],
            "xxx????xxxxxx",
            0, AddressingMode.Relative, 3, 7),
        NrLockOriginHookPattern = new(
            [0x49, 0x8B, 0x87, 0x38, 0x28, 0x00, 0x00, 0x0F, 0x10, 0x40, 0x10, 0x0F, 0x29, 0x45, 0xB0, 0x0F, 0x10, 0x48, 0x20, 0x0F, 0x29, 0x4D, 0xC0, 0x0F, 0x10, 0x50, 0x30, 0x0F, 0x10, 0x40, 0x40],
            "xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        Target = new()
        {
            LockedTargetHookPattern = new(
                [0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x48, 0x08, 0x48, 0x89, 0x8B, 0x00, 0x07, 0x00, 0x00],
                "???????x????xxxxxxx?xxx",
                0, AddressingMode.Absolute),
            LockedTargetOrigBytes = [0x48, 0x8B, 0x8F, 0x90, 0x00, 0x00, 0x00],
            LockedTargetReg = LockedTargetReg.AfterOrigRax,

            HpOffsets = [0x1B8, 0x0, 0x140],
            MaxHpOffsets = [0x1B8, 0x0, 0x144],
            PoiseOffsets = [0x1B8, 0x40, 0x10],
            MaxPoiseOffsets = [0x1B8, 0x40, 0x14],
            PoiseTimerOffsets = [0x1B8, 0x40, 0x1C],

            ResistBaseOffsets = [0x1B8, 0x20],
            NpcParamOffsets = [0x5A0, 0xC0, 0x18],
            Resists =
            [
                new("Poison", "#78C257", 0x10, 0x2C, false, 0x64, [90000, 14506, 9642]),
                new("Scarlet Rot", "#D95F43", 0x14, 0x30, false, 0x68, [90010, 14506, 9642, 8201]),
                new("Bleed", "#C93B4B", 0x18, 0x34, false, 0x178, [90020, 14506, 9642]),
                new("Frost", "#69B8E8", 0x20, 0x3C, false, 0x180, [90040, 14506, 9642]),
                new("Sleep", "#9C7AE8", 0x24, 0x40, false, 0x184, [90300, 5852, 9648, 9642]),
                new("Madness", "#E6A832", 0x28, 0x44, false, 0x188, [90060, 9642, 18656]),
                new("Death Blight", "#8B8F9E", 0x1C, 0x38, false, 0x17C, [90030, 9634, 9642, 14506]),
            ],

            SpeedOffsets = [0x1B8, 0x28, 0x1818],
            DisableAiOffsets = [0x550],
            DisableAiBit = 0x30, // NoAttack (0x10) | NoMove (0x20) — avoids [0x60,0xC8,0x24] which triggers boss death/reward scripts
            NoAttackOffsets = [0x550],
            NoAttackBit = 0x10,
            AiThinkOffsets = [0x5A0, 0xC0],
            ForceActOffset = 0xE951,
            LastActOffset = 0xE952
        }
    };

    public static GameProfile DarkSoulsRemastered { get; } = new()
    {
        Id = "dsr",
        DisplayName = "DS: Remastered",
        ProcessName = "DarkSoulsRemastered",
        SteamAppId = "570940",
        SteamRelativeExePath = @"steamapps\common\DARK SOULS REMASTERED\DarkSoulsRemastered.exe",
        AccentHex = "#3CB371",

        WorldChrManPattern = new(
            [0x48, 0x8B, 0x05, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x48, 0x68, 0x48, 0x85, 0xC9, 0x0F, 0x84, 0x00, 0x00, 0x00, 0x00, 0x48, 0x39, 0x5E, 0x10],
            "xxx????xxxxxxxxx????xxxx",
            0, AddressingMode.Relative, 3, 7),

        FieldAreaPattern = new(
            [0x48, 0x8B, 0x05, 0x00, 0x00, 0x00, 0x00, 0x48, 0x63, 0xD1, 0x48, 0x8B, 0x44, 0xD0, 0x08, 0xC3],
            "xxx????xxxxxxxxx",
            0, AddressingMode.Relative, 3, 7), // CameraMan (0x1C6E188)

        FollowCamWrite1Pattern = new(
            [
                0x0F, 0x28, 0x00, 0x66, 0x0F, 0x7F, 0x47, 0x10,
                0x0F, 0x28, 0x48, 0x10, 0x66, 0x0F, 0x7F, 0x4F, 0x20,
                0x0F, 0x28, 0x40, 0x20, 0x66, 0x0F, 0x7F, 0x47, 0x30,
                0x0F, 0x28, 0x48, 0x30, 0x66, 0x0F, 0x7F, 0x4F, 0x40,
                0x48, 0x8B, 0x4E, 0x58, 0x8B, 0x99, 0x28, 0x03, 0x00, 0x00
            ],
            "xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute), // 0x24FDC4: per-frame copy into CameraMan+0x30..0x6F
        FollowCamWrite1Length = 35,

        FollowCamWrite2Pattern = new(
            [
                0x0F, 0x28, 0x00, 0x66, 0x0F, 0x7F, 0x47, 0x10,
                0x0F, 0x28, 0x48, 0x10, 0x66, 0x0F, 0x7F, 0x4F, 0x20,
                0x0F, 0x28, 0x40, 0x20, 0x66, 0x0F, 0x7F, 0x47, 0x30,
                0x0F, 0x28, 0x48, 0x30, 0x66, 0x0F, 0x7F, 0x4F, 0x40,
                0x8B, 0x43, 0x50, 0x89, 0x47, 0x50
            ],
            "xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute), // 0x248E68: second per-frame copy into CameraMan+0x30..0x6F
        FollowCamWrite2Length = 35,

        WorldStepLoadPattern = new(
            [0xF3, 0x0F, 0x10, 0x35, 0x00, 0x00, 0x00, 0x00, 0x0F, 0x28, 0xCE, 0x48, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0xE8],
            "xxxx????xxxxxx????x",
            0, AddressingMode.Absolute),

        NoLogoPattern = new(
            [0x48, 0xC7, 0x83, 0x10, 0x02, 0x00, 0x00, 0x00, 0x00, 0x40, 0x40],
            "xxxxxxxxxxx",
            7, AddressingMode.Absolute),
        NoLogoPatchBytes = [0x00, 0x00, 0x00, 0x00],
        FastNoLogoRva = 0x70ED06,
        FastNoLogoExpectedBytes = [0x00, 0x00, 0x40, 0x40],

        UpdateCoordsPattern = new(
            [0x0F, 0x14, 0xDA, 0x0F, 0x29, 0x5B, 0x10, 0x0F, 0x57, 0xC0, 0xC6, 0x83, 0xF9, 0x01, 0x00, 0x00],
            "xxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),
        UpdateCoordsPatchLength = 7, // unpcklps xmm3,xmm2 (3) + movaps [rbx+10],xmm3 (4)

        InAirTimerPattern = new(
            [0xF3, 0x0F, 0x58, 0x9B, 0xB0, 0x01, 0x00, 0x00, 0xF3, 0x0F, 0x11, 0x9B, 0xB0, 0x01, 0x00, 0x00],
            "xxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),
        InAirTimerPatchLength = 8,

        ChrDbgFlagsPattern = new(
            [0x80, 0x3D, 0x00, 0x00, 0x00, 0x00, 0x00, 0x75, 0x2D, 0x48, 0x81, 0xC1, 0xEC, 0x03, 0x00, 0x00],
            "xx????xxxxxxxxxx",
            0, AddressingMode.Relative, 2, 7),
        ChrDbgFlagsAdjust = -9, // Resolves +0x9 (AllNoDamage); base is -9 (PlayerNoDead = 0x0)
        GroupMaskPattern = new(
            [0x80, 0x3D, 0x00, 0x00, 0x00, 0x00, 0x00, 0xBE, 0x00, 0x00, 0x00, 0x80],
            "xx????xxxxxx",
            0, AddressingMode.Relative, 2, 7),
        ChrClassBasePattern = new(
            [0x48, 0x8B, 0x05, 0x00, 0x00, 0x00, 0x00, 0x48, 0x85, 0xC0, 0x00, 0x00, 0xF3, 0x0F, 0x58, 0x80, 0xAC, 0x00, 0x00, 0x00],
            "xxx????xxx??xxxxxxxx",
            0, AddressingMode.Relative, 3, 7),
        // GameDataMan (0x1C8A530) -> +0x58 (GameOptions) -> +0x11 (HUD: 0=Off, 1=On; +0x12 is HUD Scale=100)
        GameDataManPattern = new(
            [0x48, 0x8B, 0x05, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x40, 0x58, 0xC3, 0x8B, 0x05],
            "xxx????xxxxxxx",
            0, AddressingMode.Relative, 3, 7),
        GameDataOptionsOffset = 0x58,
        OptionsHudTypeOffset = 0x11,
        // DisplayConfig (0x1C6AEC8) -> +0x660 (int Blur: 1=On, 0=Off)
        DsrDisplayConfigPattern = new(
            [0x48, 0x8B, 0x05, 0x00, 0x00, 0x00, 0x00, 0x83, 0xB8, 0xC0, 0x06, 0x00, 0x00, 0x00, 0x0F, 0x95],
            "xxx????xxxxxxxxx",
            0, AddressingMode.Relative, 3, 7),
        BonfireWarpPattern = new(
            [0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x83, 0xEC, 0x20, 0x48, 0x8B, 0xD9, 0x8B, 0xFA, 0x48, 0x8B, 0x49, 0x08, 0x48, 0x85, 0xC9, 0x0F, 0x84, 0x00, 0x00, 0x00, 0x00, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x4B, 0x08],
            "xxxxxxxxxxxxxxxxxxxxxxxx????x????xxxx",
            0, AddressingMode.Absolute),
        EventFlagsPattern = new(
            [0x48, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x99, 0x33, 0xC2, 0x45, 0x33, 0xC0, 0x2B, 0xC2, 0x8D, 0x50, 0xF6],
            "xxx????xxxxxxxxxxx",
            0, AddressingMode.Relative, 3, 7),
        DamageMultKind = DamageMultHookKind.DsrSetHp,
        DamageMultHookPattern = new(
            [0x89, 0x54, 0x24, 0x10, 0x53, 0x48, 0x83, 0xEC, 0x20, 0xF6, 0x81, 0x24, 0x05, 0x00, 0x00, 0x40, 0x48, 0x8B, 0xD9, 0x75, 0x36, 0x80, 0x3D, 0x00, 0x00, 0x00, 0x00, 0x00, 0x75, 0x2D],
            "xxxxxxxxxxxxxxxxxxxxxxx????xxx",
            0, AddressingMode.Absolute),
        HideMapOffsets = [0x0],
        HideObjectsOffset = 0x1,
        HideCharactersOffset = 0x2,
        HideSfxOffset = 0x3,

        ActiveCamMatrixOffsets = [0x10],
        HavokCoordsOffsets = [0x38, 0x80, 0x30, 0x30],

        IsDirectFollowCamFreeCam = true,
        NoGravityOnPlayerIns = true,
        NoGravityBit = 1 << 5,
        GodModeOnPlayerIns = true,
        InfinitePoiseOffset = 0x2A6,
        InfinitePoiseBit = 1 << 0,
        NeedsDsrDebugDrawHook = true,
        HitboxViewOffset = 0x30,

        ChrDataFlagsOffset = 0x524,
        ChrNoDeathBit = 1 << 5,
        ChrNoDamageBit = 1 << 6,
        ChrNoHitBit = 1 << 7, // 0x80 NoHit (bit 2 is DrawHit / player capsule; projectiles/traps are handled by ApplyDsrNoHitVtableHook)
        DbgHiddenOffset = 0x6,
        DbgSilentOffset = 0x7,
        DbgExterminateOffset = 0x1,

        PlayerInsOffset = 0x68,
        ChrModulesOffset = 0x68, // ChrCtrl (1.0.3.1)
        ChrPhysicsModuleOffset = 0x28, // PhysicsModule
        ChrPhysicsCoordsOffset = 0x10,
        ChrFlagsOffset = 0x525, // ChrFlags2 high byte: bit 0 = NoAttack, bit 1 = NoMove
        ChrNoMoveBit = (1 << 0) | (1 << 1),
        NoGravityOffset = 0x2A5, // on PlayerIns (1.0.3.1)

        GameRendOffset = 0x10, // [CameraMan + 0x10] -> CameraMan+0x20 (matrix at +0x10 = CameraMan+0x30)
        DebugCamOffset = 0x10,
        CamCoordsOffset = 0x40,
        DefaultFov = 43f,

        FovHookPattern = new(
            [0x00, 0x00, 0x00, 0x00, 0x00, 0xF3, 0x0F, 0x59, 0x8E, 0x20, 0x03, 0x00, 0x00, 0xF3, 0x0F, 0x58, 0x4E, 0x50, 0xF3, 0x0F, 0x11, 0x4E, 0x50],
            "?????xxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        DsrLockOriginHookPattern = new(
            [0x44, 0x0F, 0x58, 0x38, 0x48, 0x8D, 0x55, 0xB0, 0x48, 0x8B, 0xCF, 0xE8, 0, 0, 0, 0, 0x0F, 0x28, 0x45, 0xE0, 0x66, 0x0F, 0x7F, 0x45, 0x00],
            "xxxxxxxxxxxx????xxxxxxxxx",
            0x10, AddressingMode.Absolute),

        CamAutoRotatePatches =
        [
            new(new([0xE8, 0x58, 0xD5, 0xFF, 0xFF, 0xF3, 0x0F, 0x00, 0x86, 0x40, 0x01, 0x00, 0x00, 0x48, 0x8D, 0x8D, 0x30, 0x0E, 0x00, 0x00], "xxxxxxx?xxxxxxxxxxxx", 7, AddressingMode.Absolute), [0x10], [0x11]),
            new(new([0xE8, 0xDC, 0xD5, 0xFF, 0xFF, 0xF3, 0x0F, 0x00, 0x86, 0x44, 0x01, 0x00, 0x00, 0x45, 0x33, 0xED, 0x80, 0xBE, 0x63, 0x02, 0x00, 0x00, 0x00], "xxxxxxx?xxxxxxxxxxxxxxx", 7, AddressingMode.Absolute), [0x10], [0x11]),
            new(new([0xE8, 0x26, 0x5C, 0x00, 0x00, 0xF3, 0x0F, 0x00, 0x86, 0x40, 0x01, 0x00, 0x00, 0xF3, 0x0F, 0x10, 0x86, 0x44, 0x01, 0x00, 0x00, 0xF3, 0x0F, 0x58], "xxxxxxx?xxxxxxxxxxxxxxxx", 7, AddressingMode.Absolute), [0x10], [0x11]),
            new(new([0xE8, 0x09, 0x5C, 0x00, 0x00, 0xF3, 0x0F, 0x00, 0x86, 0x44, 0x01, 0x00, 0x00, 0xE9, 0x83, 0x06, 0x00, 0x00, 0x40, 0x84, 0xFF, 0x74, 0x54], "xxxxxxx?xxxxxxxxxxxxxxx", 7, AddressingMode.Absolute), [0x10], [0x11])
        ],

        Target = new()
        {
            // Direct pointer to LockTgtManImp (0x1C7A138) — read live lock-on target without code hooking
            LockedTargetHookPattern = new(
                [0x48, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x80, 0xB9, 0x30, 0x14, 0x00, 0x00, 0x00, 0x0F, 0x94, 0xC0],
                "xxx????xxxxxxxxxx",
                0, AddressingMode.Relative, 3, 7),
            LockedTargetOrigBytes = [],
            LockedTargetReg = LockedTargetReg.BeforeOrigRax,

            HpOffsets = [0x3E8],
            MaxHpOffsets = [0x3EC],
            PoiseOffsets = [0x250],
            MaxPoiseOffsets = [0x254],
            PoiseTimerOffsets = [0x258],
            ResistBaseOffsets = [],
            MaxImmuneThreshold = 999f,
            Resists =
            [
                new("Poison", "#78C257", 0x410, 0x420),
                new("Toxic", "#A855C7", 0x414, 0x424),
                new("Bleed", "#C93B4B", 0x418, 0x428),
            ],
            SpeedOffsets = [0x68, 0x18, 0xA8],
            DisableAiOffsets = [0x448, 0x20],
            DisableAiBit = 0x1,
            NoAttackOffsets = [0x525],
            NoAttackBit = 0x1
        }
    };

    public static GameProfile Sekiro { get; } = new()
    {
        Id = "sekiro",
        DisplayName = "Sekiro",
        ProcessName = "sekiro",
        SteamAppId = "814380",
        SteamRelativeExePath = @"steamapps\common\Sekiro\sekiro.exe",
        AccentHex = "#DC4A4A",
        SupportsBorderlessWindow = true,

        WorldChrManPattern = new(
            [0x48, 0x8B, 0x3D, 0x00, 0x00, 0x00, 0x00, 0x40, 0x32],
            "xxx????xx",
            0, AddressingMode.Relative, 3, 7),

        FieldAreaPattern = new(
            [0x48, 0x8B, 0x1D, 0x00, 0x00, 0x00, 0x00, 0x41, 0x0F, 0xB6, 0xF8, 0x48, 0x85, 0xDB, 0x74, 0x25],
            "xxx????xxxxxxxxx",
            0, AddressingMode.Relative, 3, 7),

        // NOP Sekiro's built-in CSDebugCam::Update call while Free Cam is active
        // so RMB / Alt+Tab don't fight MeoTool's camera matrix or trigger LOD/texture reload.
        EnableFreeCamPattern = new(
            [
                0x48, 0x8B, 0x8B, 0xE8, 0x00, 0x00, 0x00,
                0, 0, 0, 0, 0,
                0xE8, 0, 0, 0, 0,
                0x48, 0x8B, 0x8B, 0xF0, 0x00, 0x00, 0x00,
                0x84, 0xC0, 0x74, 0x7E
            ],
            "xxxxxxx?????x????xxxxxxxxxxx",
            7, AddressingMode.Absolute),
        EnableFreeCamPatch = [0x90, 0x90, 0x90, 0x90, 0x90],
        EnableFreeCamOriginal = [0xE8, 0x2D, 0x46, 0x6C, 0x00],

        PauseRequestPattern = new(
            [0x0F, 0xB6, 0x05, 0x00, 0x00, 0x00, 0x00, 0x84, 0xC0, 0x74, 0x12],
            "xxx????xxxx",
            0, AddressingMode.Relative, 3, 7),

        CSFlipperImpPattern = new(
            [0x8B, 0x83, 0x44, 0x01, 0x00, 0x00, 0xA8, 0x10, 0x0F, 0x85, 0x8C, 0x02, 0x00, 0x00],
            "xxxxxxxxxxxxxx",
            86, AddressingMode.Relative, 3, 7),

        NoLogoPattern = new(
            [0xBB, 0x01, 0x00, 0x00, 0x00, 0x89, 0x5C, 0x24, 0x20, 0x44, 0x0F, 0xB6, 0x4E, 0x04],
            "xxxxxxxxxxxxxx",
            -16, AddressingMode.Absolute),
        NoLogoPatchBytes = [0xEB],
        FastNoLogoRva = 0x00E1B51B,
        FastNoLogoExpectedBytes = [0x74, 0x30, 0x48, 0x8D],

        SekiroTaaJitterPattern = new(
            [0x48, 0x8D, 0x8E, 0x40, 0x0A, 0x01, 0x00, 0x80, 0x79, 0x08, 0x00, 0x75, 0x09, 0x48, 0x8D, 0x55, 0xA0, 0xE8],
            "xxxxxxxxxxxxxxxxxx",
            11, AddressingMode.Absolute),

        SekiroTaaPassPattern = new(
            [0x4C, 0x0A, 0x01, 0x00, 0x04, 0x75, 0x6A, 0x48, 0x8B, 0x86, 0x08, 0x03, 0x00, 0x00, 0x4C, 0x8B, 0x80, 0x80, 0x00, 0x00, 0x00],
            "xxxxxxxxxxxxxxxxxxxxx",
            5, AddressingMode.Absolute),

        SekiroMotionBlurCallPattern = new(
            [0x48, 0x8D, 0x55, 0x20, 0x48, 0x8B, 0x8E, 0xC0, 0x0F, 0x01, 0x00, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x80, 0xBE, 0xED, 0x0F, 0x01, 0x00, 0x00],
            "xxxxxxxxxxxx????xxxxxxx",
            11, AddressingMode.Absolute),

        UpdateCoordsPattern = new(
            [0x75, 0x0F, 0x0F, 0x29, 0xB6],
            "xxxxx",
            2, AddressingMode.Absolute),
        UpdateCoordsPatchLength = 7, // movaps [rsi+0x80],xmm6
        UpdateCoordsUsesRsi = true,

        InAirTimerPattern = new(
            [0xF3, 0x0F, 0x58, 0x87, 0xD0],
            "xxxxx",
            0, AddressingMode.Absolute),
        InAirTimerPatchLength = 8, // addss xmm0,[rdi+0x8D0]

        ChrDbgFlagsPattern = new(
            [0x80, 0x3D, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0F, 0x85, 0x6C, 0xFF, 0xFF, 0xFF, 0x32, 0xC0, 0x48, 0x83, 0xC4, 0x20, 0x5B, 0xC3],
            "xx????xxxxxxxxxxxxxxx",
            0, AddressingMode.Relative, 2, 7),

        WorldChrManDbgPattern = new(
            [0x7D, 0x4B, 0xF6, 0x81],
            "xxxx",
            15, AddressingMode.Relative, 3, 8),
        DebugFontPatchPattern = new(
            [0x48, 0x8D, 0x54, 0x24, 0x20, 0x48, 0x8B, 0x4B, 0x38, 0x4C],
            "xxxxxxxxxx",
            48, AddressingMode.Absolute),
        EnableDebugDrawOffset = 0x6F,

        DamageManagerPattern = new(
            [0x74, 0x1D, 0x8B, 0x53],
            "xxxx",
            5, AddressingMode.Relative, 3, 7),
        HitboxViewOffset = 0x30,
        WorldHitManPattern = new(
            [0x88, 0x43, 0x08, 0x48, 0x8B, 0xC3, 0x85],
            "xxxxxxx",
            26, AddressingMode.Relative, 2, 7),
        RagdollDrawCallPattern = new(
            [0x48, 0x8B, 0x52, 0x30, 0x48, 0x8B, 0xCB, 0x48, 0x83, 0xC4, 0x30, 0x5B, 0xE9, 0x00, 0x00, 0x00, 0x00, 0x48, 0x83, 0xC4, 0x30, 0x5B, 0xC3],
            "xxxxxxxxxxxxx????xxxxxx",
            12, AddressingMode.Absolute),
        RagdollPosMatrixPtrOffset = 0x2E8,
        RagdollExtraPatches =
        [
            // Render ragdolls on top of clothes & level geometry ([rax+0x20] DepthFunc 0 -> 5 ALWAYS)
            new(
                new([0x48, 0x63, 0x43, 0x20, 0x48, 0x8B, 0x4C, 0xC3, 0x10, 0x48, 0x8B, 0x41, 0x40, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x48, 0x63, 0x43, 0x20, 0x48, 0x8B, 0x4C, 0xC3, 0x10, 0x48, 0x8B, 0x41, 0x40, 0x83, 0x78, 0x24],
                    "xxxxxxxxxxxxx????????????xxxxxxxxxxxxxxxx", 13, AddressingMode.Absolute),
                [0xC7, 0x40, 0x20, 0x05, 0x00, 0x00, 0x00, 0x83, 0x48, 0x10, 0x04, 0x90],
                [0x39, 0x70, 0x20, 0x74, 0x07, 0x89, 0x70, 0x20, 0x83, 0x48, 0x10, 0x04]),
        ],
        RagdollOffset = 0x3,
        RagdollModeOffset = 0xC,
        CollisionOffsets = [0x0],
        CollisionModeOffset = 0xC,
        CollisionModeValue = 3,
        KillplaneDrawCallPattern = new(
            [0x48, 0x8B, 0x15, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x52, 0x30, 0x48, 0x8B, 0xCE, 0xE8, 0x00, 0x00, 0x00, 0x00, 0xE9, 0xD9, 0x00, 0x00, 0x00],
            "xxx????xxxxxxxx????xxxxx",
            14, AddressingMode.Absolute),

        GroupMaskPattern = new(
            [0x74, 0x0E, 0x80, 0x7B, 0x06],
            "xxxxx",
            -17, AddressingMode.Relative, 2, 7),
        HideMapOffsets = [0x0],
        HideObjectsOffset = 0x1,
        HideCharactersOffset = 0x2,
        HideSfxOffset = 0x3,
        HideGrassOffsets = [0x6],
        HideExtraObjectsOffsets = [0x4],

        ChrClassBasePattern = new( // GameMan (LastBonfire at +0xB50 / +0xB4C)
            [0x48, 0x8B, 0x05, 0x00, 0x00, 0x00, 0x00, 0x8B, 0x88, 0x50, 0x0B, 0x00, 0x00, 0x85, 0xC9, 0x78, 0x03, 0x8B, 0xC1, 0xC3, 0x8B, 0x80, 0x4C, 0x0B, 0x00, 0x00, 0xC3],
            "xxx????xxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Relative, 3, 7),
        BonfireWarpPattern = new(
            [0x40, 0x57, 0x48, 0x83, 0xEC, 0x40, 0x48, 0xC7, 0x44, 0x24, 0x20, 0xFE, 0xFF, 0xFF, 0xFF, 0x48, 0x89, 0x5C, 0x24, 0x50, 0x41, 0x8B, 0xF8, 0x8B, 0xDA, 0x85, 0xD2, 0x0F, 0x84],
            "xxxxxxxxxxxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        ActiveCamMatrixOffsets = [0x30, 0x60],
        GameSpeedOffset = 0x344,

        PlayerInsOffset = 0x88,
        ChrModulesOffset = 0x1FF8,
        ChrDataModuleOffset = 0x18,
        ChrPhysicsModuleOffset = 0x68,
        ChrPhysicsCoordsOffset = 0x80,
        NoGravityOffset = 0x92D,

        ChrFlagsOffset = 0x1F40,
        ChrNoHitBit = 0x20,
        ChrNoMoveBit = 0x40 | 0x80,
        ChrDataFlagsOffset = 0x228,
        ChrNoDeathBit = 0x4,
        ChrNoDamageBit = 0x8 | 0x10, // NoDamage + NoPostureConsume
        DbgHiddenOffset = 0x9,
        DbgSilentOffset = 0xA,
        DbgExterminateOffset = 0x1,
        EventFlagsPattern = new(
            [0x48, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x48, 0x89, 0x5C, 0x24, 0x50, 0x48, 0x89, 0x6C, 0x24, 0x58, 0x48, 0x89, 0x74, 0x24, 0x60],
            "xxx????xxxxxxxxxxxxxxx",
            0, AddressingMode.Relative, 3, 7),
        SetEventPattern = new(
            [0x45, 0x33, 0xC9, 0x44, 0x0F, 0xB6, 0xC3, 0xBA, 0xDA],
            "xxxxxxxxx",
            0xC, AddressingMode.Relative, 1, 5),
        DamageMultKind = DamageMultHookKind.SekiroXmm9,
        DamageMultHookPattern = new(
            [0xF3, 0x0F, 0x59, 0xF8, 0xF3, 0x41, 0x0F, 0x2C, 0xC1, 0x41, 0x89, 0x87, 0xE0, 0x01, 0x00, 0x00],
            "xxxxxxxxxxxxxxxx",
            4, AddressingMode.Absolute),

        GameRendOffset = 0x20,
        CamModeOffset = 0xE0,
        FreeCamAllowMoveMode = 1,
        DebugCamOffset = 0xE8,
        CamCoordsOffset = 0x40,
        DefaultFov = 48f,

        FovHookPattern = new(
            [0xF3, 0x0F, 0x10, 0x08, 0xF3, 0x0F, 0x59, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00],
            "xxxxxxxx?????????",
            12, AddressingMode.Absolute),
        NoBlackBarsPatch = new(
            new([0x85, 0xC9, 0x74, 0, 0x47, 0x8B, 0, 0, 0, 0, 0, 0, 0x45, 0, 0, 0x74],
                "xxx?xx??????x??x", 0, AddressingMode.Absolute),
            [0x90, 0x90, 0xEB],
            [0x85, 0xC9, 0x74]),
        GameDataManPattern = new(
            [0x48, 0x8B, 0x05, 0, 0, 0, 0, 0x48, 0x85, 0xC0, 0x74, 0x05, 0x48, 0x8B, 0x40, 0x50, 0xC3],
            "xxx????xxxxxxxxxx",
            0, AddressingMode.Relative, 3, 7),
        GameDataOptionsOffset = 0x50,
        OptionsHudTypeOffset = 0x09,

        LockTgtManPattern = new(
            [0x48, 0x8B, 0xD9, 0x40, 0x32, 0xFF, 0x48, 0x8B, 0x0D, 0, 0, 0, 0, 0xE8, 0, 0, 0, 0, 0x48, 0x85, 0xC0],
            "xxxxxxxxx????x????xxx",
            6, AddressingMode.Relative, 3, 7),
        SekiroLockOriginHookPattern = new(
            [0x44, 0x0F, 0x28, 0x20, 0x44, 0x0F, 0x58, 0xE6, 0x44, 0x0F, 0x29, 0x65, 0xF0, 0x0F, 0x28, 0x47, 0x30, 0x0F, 0x29, 0x85, 0x80, 0x00, 0x00, 0x00, 0x0F, 0x28, 0x7F, 0x40, 0x0F, 0x29, 0x7D, 0xE0],
            "xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx",
            0x0D, AddressingMode.Absolute),

        CamAutoRotatePatches =
        [
            new(new([0x0F, 0x00, 0xA6, 0x70, 0x01, 0x00, 0x00, 0xEB, 0x1C, 0xF3, 0x0F, 0x10, 0x8E, 0x74, 0x01, 0x00, 0x00], "x?xxxxxxxxxxxxxxx", 1, AddressingMode.Absolute), [0x28], [0x29]),
            new(new([0xE8, 0x00, 0x00, 0x00, 0x00, 0xF3, 0x0F, 0x00, 0x86, 0x74, 0x01, 0x00, 0x00, 0x80, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0F, 0x84], "x????xx?xxxxxx???xxxxx", 7, AddressingMode.Absolute), [0x10], [0x11]),
            new(new([0xF3, 0x0F, 0x10, 0x00, 0xF3, 0x0F, 0x11, 0x86, 0x70, 0x01, 0x00, 0x00, 0xF3, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x0F], "xxxxxxxxxxxxx???????x????x", 0, AddressingMode.Absolute), [0xF3, 0x0F, 0x10, 0x86, 0x70, 0x01, 0x00, 0x00, 0xF3, 0x0F, 0x11, 0x00], [0xF3, 0x0F, 0x10, 0x00, 0xF3, 0x0F, 0x11, 0x86, 0x70, 0x01, 0x00, 0x00]),
            new(new([0xE8, 0x00, 0x00, 0x00, 0x00, 0xF3, 0x0F, 0x00, 0x86, 0x74, 0x01, 0x00, 0x00, 0xE9], "x????xx?xxxxxx", 7, AddressingMode.Absolute), [0x10], [0x11])
        ],

        Target = new()
        {
            LockedTargetHookPattern = new(
                [0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x08, 0x48, 0xB8],
                "???????xxxxx",
                0, AddressingMode.Absolute),
            LockedTargetOrigBytes = [0x48, 0x8B, 0x80, 0xF8, 0x1F, 0x00, 0x00],
            LockedTargetReg = LockedTargetReg.BeforeOrigRax,

            HpOffsets = [0x1FF8, 0x18, 0x130],
            MaxHpOffsets = [0x1FF8, 0x18, 0x134],
            PoiseLabel = "POSTURE",
            PoiseIsInt = true,
            PoiseOffsets = [0x1FF8, 0x18, 0x148],
            MaxPoiseOffsets = [0x1FF8, 0x18, 0x14C],

            ResistBaseOffsets = [0x1FF8, 0x20],
            MaxImmuneThreshold = 999f,
            Resists =
            [
                new("Poison", "#78C257", 0x10, 0x24),
                new("Burn", "#E67E32", 0x18, 0x2C),
                new("Shock", "#69B8E8", 0x20, 0x34),
            ],

            SpeedOffsets = [0x1FF8, 0x28, 0xD00],
            DisableAiOffsets = [0x1F40],
            DisableAiBit = 0xC0, // NoAttack (0x40) | NoMove (0x80) — managed cleanly via TargetEngine
            NoAttackOffsets = [0x1F40],
            NoAttackBit = 0x40,
            AiThinkOffsets = [0x58, 0x340],
            ForceActOffset = 0xB741,
            LastActOffset = 0xB742
        },

        UnlockFpsPatches =
        [
            // Sekiro CSFlipper: 1/60f -> 1/240f (240 FPS)
            new(
                new([0xC7, 0x43, 0x18, 0x89, 0x88, 0x88, 0x3C],
                    "xxxxxxx", 3, AddressingMode.Absolute),
                [0x89, 0x88, 0x88, 0x3B],
                [0x89, 0x88, 0x88, 0x3C])
        ],
        FlipperVsyncOffset = 0x14
    };

    public static GameProfile DarkSouls2Sotfs { get; } = new()
    {
        Id = "ds2_sotfs",
        DisplayName = "DS2: SotFS",
        ProcessName = "DarkSoulsII",
        SteamAppId = "335300",
        SteamRelativeExePath = @"steamapps\common\Dark Souls II Scholar of the First Sin\Game\DarkSoulsII.exe",
        AccentHex = "#D97A4E",
        IsDs2Engine = true,
        SupportsBorderlessWindow = true,

        WorldChrManPattern = new(
            [0x48, 0x8B, 0x05, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x58, 0x38, 0x48, 0x85, 0xDB, 0x74, 0x00, 0xF6],
            "xxx????xxxxxxxx?x",
            0, AddressingMode.Relative, 3, 7),

        FieldAreaPattern = new(
            [0x48, 0x8B, 0x05, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x58, 0x38, 0x48, 0x85, 0xDB, 0x74, 0x00, 0xF6],
            "xxx????xxxxxxxx?x",
            0, AddressingMode.Relative, 3, 7),

        Ds2SpeedHookPattern = new(
            [0xF3, 0x0F, 0x10, 0x32, 0x33, 0xDB, 0xF6, 0x81, 0xB2, 0x24, 0x00, 0x00, 0x08, 0x48, 0x8B, 0xEA],
            "xxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        Ds2HkHardwareInfoPattern = new(
            [0x48, 0x8B, 0x05, 0x00, 0x00, 0x00, 0x00, 0x83, 0x78, 0x10, 0x01, 0x0F, 0x8E, 0xD1, 0x00, 0x00],
            "xxx????xxxxxxxxx",
            0, AddressingMode.Relative, 3, 7),

        Ds2PlayerNoDamageHookPattern = new(
            [0x89, 0x83, 0x68, 0x01, 0x00, 0x00, 0x49, 0x8B, 0x0E, 0xE8, 0x48, 0x35, 0x00, 0x00, 0x84, 0xC0],
            "xxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        UpdateCoordsPattern = new(
            [0x66, 0x0F, 0x7F, 0xB8, 0x90, 0x00, 0x00, 0x00, 0x0F, 0x28, 0xBC, 0x24, 0xF0, 0x00, 0x00, 0x00],
            "xxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),
        UpdateCoordsPatchLength = 8, // movdqa [rax+0x90],xmm7

        InAirTimerPattern = new(
            [0x00, 0x00],
            "xx",
            0, AddressingMode.Absolute), // Unused in DS2

        ChrDbgFlagsPattern = new(
            [0x00, 0x00],
            "xx",
            0, AddressingMode.Absolute), // DS2 uses code patches for Silent/Hidden

        Ds2SilentPatchPattern = new(
            [0xE8, 0x85, 0xFE, 0xFF, 0xFF, 0x84, 0xC0, 0x74, 0x4C, 0x48, 0x8B, 0x83, 0x10, 0x14, 0x00, 0x00],
            "xxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        Ds2HiddenPatchPattern = new(
            [0x0F, 0x84, 0x02, 0x02, 0x00, 0x00, 0x48, 0x85, 0xFF, 0x0F, 0x84, 0xF9, 0x01, 0x00, 0x00, 0x48],
            "xxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        Ds2NoHitPatchPattern = new(
            [0x83, 0x20, 0xFE, 0x80, 0xA1, 0xC8, 0x00, 0x00, 0x00, 0xF7, 0x80, 0xE2, 0x01, 0xC0, 0xE2, 0x03],
            "xxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        // ChrPadManipulator::Update: cmp [rcx+10], rax; mov rax, [InputDevMan]; jne use_dummy_pad (75 05 -> EB 05 forces empty pad 5)
        Ds2PlayerInputBlockPattern = new(
            [0x4C, 0x8B, 0x40, 0x50, 0x49, 0x8B, 0x40, 0x10, 0x48, 0x39, 0x41, 0x10, 0x48, 0x8B, 0x05, 0x00, 0x00, 0x00, 0x00, 0x75, 0x05, 0x8B, 0x51, 0x30, 0xEB, 0x05, 0xBA, 0x05, 0x00, 0x00, 0x00],
            "xxxxxxxxxxxxxxx?????xxxxxxxxxxx",
            19, AddressingMode.Absolute),

        Ds2HideMapPatchPattern = new(
            [0x0F, 0x88, 0x86, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x4B, 0x20, 0x48, 0x98, 0x48, 0x8D, 0x7C, 0x24],
            "xxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        Ds2HideChrPatchPattern = new(
            [0x74, 0x05, 0x80, 0xC9, 0x08, 0xEB, 0x03, 0x80, 0xE1, 0xF7, 0x3A, 0x8F, 0x71, 0x04, 0x00, 0x00],
            "xxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        Ds2MenuTransitionPattern = new(
            [0x75, 0xEA, 0x48, 0x8B, 0x4F, 0x38, 0x33, 0xD2, 0x48, 0x8B, 0x01, 0xFF, 0x10, 0xC7, 0x47, 0x30],
            "xxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        Ds2FasterMenuHookPattern = new(
            [0x48, 0x89, 0x84, 0x24, 0x50, 0x01, 0x00, 0x00, 0x83, 0x79, 0x10, 0x00, 0x48, 0x8B, 0xF9, 0x7E],
            "xxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        Ds2KatanaMainAppPattern = new(
            [0x48, 0x8B, 0x05, 0x00, 0x00, 0x00, 0x00, 0x0F, 0x29, 0x74, 0x24, 0x20, 0x48, 0x8B, 0x48, 0x40],
            "xxx????xxxxxxxxx",
            0, AddressingMode.Relative, 3, 7),

        Ds2LoginHostPattern = new(
            [0x66, 0x00, 0x72, 0x00, 0x70, 0x00, 0x67, 0x00, 0x32, 0x00, 0x2D, 0x00, 0x73, 0x00, 0x74, 0x00, 0x65, 0x00, 0x61, 0x00, 0x6D, 0x00, 0x36, 0x00, 0x34, 0x00],
            "xxxxxxxxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        Ds2MotionBlurExecPattern = new(
            [0x48, 0x83, 0xEC, 0x38, 0x49, 0x8B, 0x40, 0x08, 0x48, 0x85, 0xC0, 0x75, 0x24, 0x4D, 0x8B, 0x00, 0x48, 0x8B, 0x92, 0xF0, 0x03, 0x00, 0x00],
            "?xxxxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        Ds2DofExecPattern = new(
            [0x48, 0x83, 0xEC, 0x58, 0x49, 0x8B, 0x40, 0x08, 0x4C, 0x8B, 0xD1, 0x48, 0x85, 0xC0, 0x74, 0x2C, 0x48, 0xFF, 0xC8, 0x75, 0x78],
            "?xxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        Ds2LockOriginHookPattern = new(
            [0x49, 0x8B, 0x06, 0x48, 0x8D, 0x55, 0x80, 0x49, 0x8B, 0xCE, 0x48, 0x89, 0xBC, 0x24, 0x00, 0x01, 0x00, 0x00, 0xFF, 0x90, 0x48, 0x01, 0x00, 0x00],
            "xxxxxxxxxxxxxxxxxxxxxxxx",
            0x12, AddressingMode.Absolute),

        Ds2LockRangeHookPattern = new(
            [0x8B, 0x01, 0x41, 0x89, 0x47, 0x20, 0x8B, 0x41, 0x04, 0x41, 0x89, 0x47, 0x24, 0x8B, 0x41, 0x08, 0x41, 0x89, 0x47, 0x28],
            "xxxxxxxxxxxxxxxxxxxx",
            0x30, AddressingMode.Absolute),

        Ds2LockEvalBasePattern = new(
            [0x44, 0x0F, 0x28, 0x8A, 0x90, 0x01, 0x00, 0x00, 0x44, 0x0F, 0x28, 0x92, 0xA0, 0x01, 0x00, 0x00, 0x48, 0x8D, 0x94, 0x24, 0xD0, 0x00, 0x00, 0x00, 0xFF, 0x90, 0x40, 0x02, 0x00, 0x00],
            "xxxxxxxxxxxxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        BonfireWarpPattern = new(
            [0x40, 0x53, 0x48, 0x83, 0xEC, 0x60, 0x48, 0x8B, 0x05, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x58, 0x70, 0x48, 0x85, 0xDB, 0x74, 0x21, 0x48, 0x8B, 0x5B, 0x70, 0x48, 0x8D, 0x4C, 0x24, 0x20, 0xE8],
            "xxxxxxxxx????xxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        SetEventPattern = new(
            [0x48, 0x89, 0x74, 0x24, 0x10, 0x57, 0x48, 0x83, 0xEC, 0x20, 0x8B, 0xFA, 0x45, 0x0F, 0xB6, 0xD8, 0xB8, 0x59, 0x17, 0xB7, 0xD1],
            "xxxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        DamageMultKind = DamageMultHookKind.Ds2SubHp,
        DamageMultHookPattern = new(
            [0x4C, 0x8B, 0xF1, 0x48, 0x8B, 0x09, 0x8B, 0xF2, 0xE8, 0x38, 0x4E, 0x00, 0x00, 0x84, 0xC0],
            "xxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        ActiveCamMatrixOffsets = [0x1158], // GMI+0x1158 (= CameraManager+0x170, world 4x4 matrix at +0x00..+0x3F)
        ActiveCamMatrixBaseOffset = 0x0,
        HavokCoordsOffsets = null, // DS2 Havok capsule handled via HkHardwareInfo chain

        PlayerInsOffset = 0xD0,
        ChrModulesOffset = 0x0,
        ChrPhysicsModuleOffset = 0x0,
        ChrPhysicsCoordsOffset = 0x90,
        NoGravityOffset = 0x134, // on ChrPhysicsCtrl (+0x100)

        ChrFlagsOffset = 0xD8,
        ChrNoHitBit = 0x1,
        ChrNoMoveBit = 0x0,
        ChrDataFlagsOffset = 0x16C, // MinHp (int: 1 = NoDeath)
        ChrNoDeathBit = 0x0,
        ChrNoDamageBit = 0x0,
        DbgHiddenOffset = 0x0,
        DbgSilentOffset = 0x0,

        GameRendOffset = 0x20,       // CameraManager
        CamModeOffset = 0x10,        // 0 = FreeCam (pauses camera updates), 1 = PlayerCamera
        FreeCamEnableMode = 0,
        FreeCamDisableMode = 1,
        FreeCamAllowMoveMode = 0,
        DebugCamOffset = 0x28,       // Active CameraOperator (+0x10..+0x4F)
        DebugCamMatrixOffset = 0x10,
        CamCoordsOffset = 0x40,
        DefaultFov = 44f,

        Target = new()
        {
            // Unconditional Player->TargetCtrl hook (0x64971): runs in both normal camera and Free Cam,
            // independent of CameraManager+0x3B6 in-game option (unlike 0x38282E which skips when +0x3B6 != 0).
            LockedTargetHookPattern = new(
                [0xFF, 0x52, 0x30, 0x48, 0x8B, 0xC8, 0xE8, 0, 0, 0, 0, 0x48, 0x8B, 0xE8, 0xEB, 0x03, 0x49, 0x8B, 0xEC, 0x48, 0x8B, 0x83, 0xB0, 0x00, 0x00, 0x00],
                "xxxxxxx????xxxxxxxxxxxxxxx",
                0x13, AddressingMode.Absolute),
            LockedTargetOrigBytes = [0x48, 0x8B, 0x83, 0xB0, 0x00, 0x00, 0x00],
            LockedTargetReg = LockedTargetReg.BeforeOrigRbpNonZero,

            HpOffsets = [0x168],
            MaxHpOffsets = [0x170],
            PoiseOffsets = [0x1B8],
            MaxPoiseOffsets = [0x1C0],

            ResistBaseOffsets = [],
            NpcParamOffsets = [0x38], // ChrParam
            Resists =
            [
                new("Light Poise", "#D4A359", 0x218, 0x220, IsFloat: true),
                new("Poison", "#78C257", 0x1C4, 0x1CC, IsFloat: true, ImmuneOffset: 0xB0, ImmuneMinValue: 100),
                new("Toxic", "#A855C7", 0x200, 0x208, IsFloat: true, ImmuneOffset: 0xB0, ImmuneMinValue: 100),
                new("Bleed", "#C93B4B", 0x1D0, 0x1D8, IsFloat: true, ImmuneOffset: 0xB4, ImmuneMinValue: 100),
            ],

            SpeedOffsets = [0x2A8],
            Ds2SetCurrentActPattern = new(
                [0xCC, 0xC1, 0x48, 0x89, 0x44, 0x24, 0x28, 0x41, 0xB8, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00],
                "xxxxxxxxxx??????????????",
                10, AddressingMode.Absolute),
            Ds2DisableTargetAiPattern = new(
                [0x48, 0x8B, 0x5E, 0x10, 0x48, 0x85, 0xDB, 0x74, 0x15, 0x48, 0x8B, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x50, 0x38, 0x48, 0x8B, 0x5B, 0x10],
                "xxxxxxxxxxxx??????xxxxxxx",
                12, AddressingMode.Absolute),
            // EnemyLookAtCtrl::Update (0x3AA300): push rbx; sub rsp, 0x30 (40 53 48 83 EC 30, 6 bytes)
            Ds2EnemyLookAtUpdatePattern = new(
                [0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0F, 0x29, 0x74, 0x24, 0x20, 0x48, 0x8B, 0xD9, 0x0F, 0x28, 0xF1, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x03, 0x48, 0x8B, 0xCB, 0x0F, 0x28, 0xCE, 0xFF, 0x50, 0x28],
                "??????xxxxxxxxxxxx????xxxxxxxxxxxx",
                0, AddressingMode.Absolute)
        }
    };

    public static GameProfile DarkSouls3 { get; } = new()
    {
        Id = "ds3",
        DisplayName = "Dark Souls III",
        ProcessName = "DarkSoulsIII",
        SteamAppId = "374320",
        SteamRelativeExePath = @"steamapps\common\DARK SOULS III\Game\DarkSoulsIII.exe",
        AccentHex = "#4E96D8",

        WorldChrManPattern = new(
            [0x48, 0x83, 0xC4, 0x40, 0x5F, 0xC3, 0x48, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0xE9, 0x00, 0x00, 0x00, 0x00, 0x48, 0x89, 0x5C, 0x24, 0x18, 0x48, 0x89, 0x74, 0x24, 0x20, 0x55, 0x57, 0x41],
            "xxxxxxxxx????x????xxxxxxxxxxxxx",
            6, AddressingMode.Relative, 3, 7),

        FieldAreaPattern = new(
            [0x48, 0x8B, 0x05, 0x00, 0x00, 0x00, 0x00, 0x48, 0x63, 0x58, 0x20, 0x48, 0x85, 0xC9, 0x75, 0x26, 0x4C, 0x8D],
            "xxx????xxxxxxxxxxx",
            0, AddressingMode.Relative, 3, 7),

        // NOP DS3's built-in CSDebugCam::Update call while Free Cam is active
        // so Alt+Tab doesn't jump the camera or trigger LOD/texture reload.
        EnableFreeCamPattern = new(
            [
                0x48, 0x8B, 0x8B, 0xE8, 0x00, 0x00, 0x00,
                0, 0, 0, 0, 0,
                0xE8, 0, 0, 0, 0,
                0x48, 0x8B, 0x8B, 0xF0, 0x00, 0x00, 0x00,
                0x84, 0xC0, 0x74, 0x7E
            ],
            "xxxxxxx?????x????xxxxxxxxxxx",
            7, AddressingMode.Absolute),
        EnableFreeCamPatch = [0x90, 0x90, 0x90, 0x90, 0x90],
        EnableFreeCamOriginal = [0xE8, 0x8F, 0xE5, 0x6B, 0x00],

        DirectGameSpeedPattern = new(
            [0xF3, 0x0F, 0x10, 0x8B, 0x54, 0x0A, 0x00, 0x00, 0x48, 0x8B, 0x4B, 0x10, 0x0F, 0x2F, 0xF1, 0x76],
            "xxxxxxxxxxxxxxxx",
            -4, AddressingMode.Absolute),

        // SprjChrBehaviorModule speed multiply (0x9A3DCD): mulss xmm0, [rbx+0x960] (8 bytes) -> xorps xmm0, xmm0; 5x nop
        // Guarantees 0.0 speed on Freeze World even if an enemy/boss transition resets [rbx+0x960] to 1.0f for 1-2 frames.
        Ds3ChrSpeedMulPattern = new(
            [
                0xF3, 0x0F, 0x10, 0x83, 0x58, 0x0A, 0x00, 0x00,
                0, 0, 0, 0, 0, 0, 0, 0,
                0xF3, 0x0F, 0x59, 0xD0, 0x80, 0xBB, 0x61, 0x0A, 0x00, 0x00, 0x00
            ],
            "xxxxxxxx????????xxxxxxxxxxx",
            8, AddressingMode.Absolute),

        // SprjBulletIns::Update (0x97AE49): movaps xmm7, xmm1 (3 bytes: 0F 28 F9) -> xorps xmm7, xmm7 (0F 57 FF)
        // Zeroes bullet dt for movement, lifetime, timers, and state transitions while keeping active bullets & hitboxes alive!
        Ds3BulletUpdatePattern = new(
            [
                0, 0, 0,
                0x48, 0x8B, 0xF9,
                0xF3, 0x0F, 0x10, 0x81, 0x64, 0x0B, 0x00, 0x00,
                0x0F, 0x57, 0xF6,
                0x0F, 0x2F, 0xF0,
                0x72, 0x09
            ],
            "???xxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        // SprjBulletManagerImp::AllocBullet (0x983FF0): push rbx; sub rsp, 0x30 (40 53 48 83 EC 30) -> xor eax, eax; ret; 3x nop
        // Prevents TAE events stuck on a bullet-spawn frame during Freeze World from queueing up to 128 stacked bullets on unfreeze!
        Ds3BulletSpawnPattern = new(
            [
                0, 0, 0, 0, 0, 0,
                0x48, 0xC7, 0x44, 0x24, 0x20, 0xFE, 0xFF, 0xFF, 0xFF,
                0x48, 0x8B, 0xD9, 0x48, 0x8B, 0x51, 0x10, 0x48, 0x85, 0xD2,
                0x74, 0x0D, 0x48, 0x8B, 0x82, 0xD8, 0x0C, 0x00, 0x00
            ],
            "??????xxxxxxxxxxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),

        // SprjSfxImp (+0x58 -> GXFfxSceneCtrl, +0x5D0 = m_fSfxTimeScale)
        Ds3SfxImpPattern = new(
            [
                0x48, 0x8B, 0x0D, 0, 0, 0, 0,
                0x0F, 0xB6, 0x15, 0, 0, 0, 0,
                0xE8, 0, 0, 0, 0,
                0x80, 0x3D, 0, 0, 0, 0, 0x00
            ],
            "xxx????xxx????x????xx????x",
            0, AddressingMode.Relative, 3, 7),

        // Per-frame CPostEffect::SetMotionBlurEnable(dl): `setne dl` (0F 95 C2) -> `xor edx, edx; nop` (31 D2 90)
        Ds3MotionBlurPatchPattern = new(
            [
                0x49, 0x8B, 0xCF, 0x4D, 0x85, 0xED, 0x74, 0x0D,
                0x41, 0x83, 0xBE, 0xDC, 0x01, 0x00, 0x00, 0x00,
                0x0F, 0x95, 0xC2, 0xEB, 0x02, 0x33, 0xD2, 0xE8,
                0x00, 0x00, 0x00, 0x00, 0x41, 0x0F, 0xB6, 0x96, 0x04, 0x02, 0x00, 0x00
            ],
            "xxxxxxxxxxxxxxxx???xxxxx????xxxxxxxx",
            16, AddressingMode.Absolute),

        // Skip all intro logos completely via built-in bEnabled==false branch in LogoItem ctor (0xBF70AE: jne +0x12 -> 2x nop)
        NoLogoPattern = new(
            [
                0x33, 0xF6, 0x89, 0x75, 0xC7, 0x40, 0x38, 0x75, 0x77,
                0x00, 0x00,
                0x48, 0x89, 0x31, 0xC7, 0x45, 0xC7, 0x01, 0x00, 0x00, 0x00,
                0x48, 0x8B, 0xC1, 0xE9, 0xE7, 0x00, 0x00, 0x00
            ],
            "xxxxxxxxx??xxxxxxxxxxxxxxxxxx",
            9, AddressingMode.Absolute),
        NoLogoPatchBytes = [0x90, 0x90],
        FastNoLogoRva = 0xBF70AE,
        FastNoLogoExpectedBytes = [0x75, 0x12],

        UpdateCoordsPattern = new(
            [0x66, 0x0F, 0x7F, 0xB3, 0x80, 0x00, 0x00, 0x00, 0x0F, 0x57, 0xC0, 0xC6, 0x83, 0xE1, 0x01, 0x00, 0x00, 0x00],
            "xxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),
        UpdateCoordsPatchLength = 8, // movdqa [rbx+0x80],xmm6

        InAirTimerPattern = new(
            [0xF3, 0x0F, 0x11, 0x81, 0xB0, 0x01, 0x00, 0x00, 0x48, 0x83, 0x3D, 0x00, 0x00, 0x00, 0x00, 0x00, 0x75, 0x1F, 0x4C, 0x8D],
            "xxxxxxxxxxx????xxxxx",
            0, AddressingMode.Absolute),
        InAirTimerPatchLength = 8,

        ChrDbgFlagsPattern = new(
            [0x80, 0x3D, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0F, 0x85, 0x95, 0x01, 0x00, 0x00, 0x48, 0x8B, 0x9B, 0xC8, 0x11, 0x00, 0x00],
            "xx????xxxxxxxxxxxxxx",
            0, AddressingMode.Relative, 2, 7),

        DamageManagerPattern = new(
            [0x48, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0xE9, 0x00, 0x00, 0x00, 0x00, 0x48, 0x83, 0xEC, 0x28, 0xE8, 0x47],
            "xxx????x????xxxxxx",
            0, AddressingMode.Relative, 3, 7),
        HitboxViewOffset = 0x30,

        WorldHitManPattern = new(
            [0x0F, 0xB6, 0x05, 0x00, 0x00, 0x00, 0x00, 0x33, 0xC9, 0x38, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x0F, 0x45, 0xC1, 0xC3, 0xCC],
            "xxx????xxxx????xxxxx",
            0, AddressingMode.Relative, 3, 7),
        RagdollDrawCallPattern = new(
            [0x48, 0x8B, 0x52, 0x30, 0x48, 0x8B, 0xCF, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x5C, 0x24, 0x50, 0x48, 0x83, 0xC4, 0x30, 0x5F, 0xC3],
            "xxxxxxxx????xxxxxxxxxxx",
            7, AddressingMode.Absolute),
        RagdollPosMatrixPtrOffset = 0x2A8,
        RagdollExtraPatches =
        [
            // Render ragdolls on top of armor & level geometry ([rax+0x18] DepthFunc 0 -> 5 ALWAYS)
            new(
                new([0x44, 0x38, 0xB9, 0xB8, 0x02, 0x00, 0x00, 0x75, 0x10, 0x48, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x84, 0xC0, 0x74, 0x44],
                    "xxxxxxxxxxxx????x????xxxx", 38, AddressingMode.Absolute),
                [0xC7, 0x40, 0x18, 0x05, 0x00, 0x00, 0x00, 0x83, 0x48, 0x08, 0x04, 0x90, 0x90, 0x90],
                [0x44, 0x39, 0x78, 0x18, 0x74, 0x08, 0x44, 0x89, 0x78, 0x18, 0x83, 0x48, 0x08, 0x04]),
        ],
        RagdollOffset = 0x3,
        CollisionOffsets = [0x0],
        CollisionModeOffset = 0x8,
        CollisionModeValue = 3,
        KillplaneDrawCallPattern = new(
            [0x48, 0x8B, 0x15, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x52, 0x30, 0x48, 0x8B, 0xCE, 0xE8, 0x00, 0x00, 0x00, 0x00, 0xE9, 0xBE, 0x00, 0x00, 0x00],
            "xxx????xxxxxxxx????xxxxx",
            14, AddressingMode.Absolute),
        KillplaneUsesRdi = true,
        KillplanePartOffset = 0x20,
        KillplaneTypeDataOffset = 0xB8,

        DebugFontPatchPattern = new(
            [0x24, 0x20, 0x66, 0x0F, 0x7F, 0x4C, 0x24, 0x20, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x0F, 0x28, 0x74, 0x24, 0x50, 0x0F, 0x28, 0x7C, 0x24, 0x40, 0x44, 0x0F, 0x28, 0x44, 0x24, 0x30, 0x48, 0x83, 0xC4, 0x60],
            "xxxxxxxxx????xxxxxxxxxxxxxxxxxxxx",
            8, AddressingMode.Absolute),

        DbgDrawFlagPattern = new(
            [0x80, 0x78, 0x65, 0x00, 0x74, 0x7D, 0x48, 0x89, 0x6C, 0x24, 0x38, 0x49, 0x63, 0xAE, 0xC8, 0x01, 0x00, 0x00, 0x48, 0x85],
            "xxx?xxxxxxxxxxxxxxxx",
            3, AddressingMode.Absolute),

        GroupMaskPattern = new(
            [0x80, 0x3D, 0x00, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x15, 0x00, 0x00, 0x00, 0x00, 0x0F, 0x10, 0x02, 0x0F, 0x29, 0x45],
            "xx????xxxx????xxxxxx",
            0, AddressingMode.Relative, 2, 7),
        HideMapOffsets = [0x0],
        HideObjectsOffset = 0x1,
        HideCharactersOffset = 0x2,
        HideSfxOffset = 0x3,
        HideExtraObjectsOffsets = [0x4],

        ChrClassBasePattern = new( // GameMan (LastBonfire at +0xACC)
            [0x48, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0xE9, 0x00, 0x00, 0x00, 0x00, 0x48, 0x85, 0xC9, 0x0F, 0x85, 0xAD],
            "xxx????x????xxxxxx",
            0, AddressingMode.Relative, 3, 7),
        BonfireWarpPattern = new(
            [0x85, 0xD2, 0x0F, 0x88, 0xDC, 0x00, 0x00, 0x00, 0x57, 0x48, 0x83, 0xEC, 0x40, 0x48, 0xC7, 0x44, 0x24, 0x20, 0xFE, 0xFF],
            "xxxxxxxxxxxxxxxxxxxx",
            0, AddressingMode.Absolute),
        EventFlagsPattern = new(
            [0x48, 0xC7, 0x05, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x7C, 0x24, 0x38, 0xC7, 0x46, 0x54, 0xFF, 0xFF, 0xFF, 0xFF],
            "xxx????xxxxxxxxxxxxxxxx",
            0, AddressingMode.Relative, 3, 11),
        DamageMultKind = DamageMultHookKind.Ds3AtkParam,
        SoloParamRepositoryPattern = new(
            [0x48, 0x8B, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x45, 0x33, 0xC0, 0x41, 0x8D, 0x50, 0x51, 0xE8, 0x00, 0x00, 0x00, 0x00, 0x48, 0x85, 0xC0],
            "xxx????xxxxxxxx????xxx",
            0, AddressingMode.Relative, 3, 7),

        ActiveCamMatrixOffsets = [0x28, 0x60],
        HavokCoordsOffsets = [0x170],
        SupportsBorderlessWindow = true,

        PlayerInsOffset = 0x80,
        ChrModulesOffset = 0x1F90,
        ChrDataModuleOffset = 0x18,
        ChrSuperArmorModuleOffset = 0x40,
        ChrPhysicsModuleOffset = 0x68,
        ChrPhysicsCoordsOffset = 0x80,
        NoGravityOnPlayerIns = true,
        NoGravityOffset = 0x1A08,
        NoGravityBit = 1 << 6,

        ChrFlagsOffset = 0x1EE8,
        ChrNoHitBit = 0x20,
        ChrNoMoveBit = 0x0, // DS3 CamMode=1 blocks player input natively
        ChrDataFlagsOffset = 0x1C0,
        ChrNoDeathBit = 0x0,
        ChrNoDamageBit = 0x2,
        InfinitePoiseOffset = 0x10,
        InfinitePoiseBit = 0x1,
        DbgHiddenOffset = 0x6,
        DbgSilentOffset = 0x7,
        DbgExterminateOffset = 0x1,

        GameRendOffset = 0x18,
        CamModeOffset = 0xE0,
        FreeCamEnableMode = 1,
        FreeCamDisableMode = 0,
        FreeCamAllowMoveMode = 3,
        DebugCamOffset = 0xE8,
        CamCoordsOffset = 0x40,
        DefaultFov = 43f,

        GameDataManPattern = new(
            [0x48, 0x8B, 0x05, 0, 0, 0, 0, 0x48, 0x85, 0xC0, 0x74, 0x05, 0x48, 0x8B, 0x40, 0x58, 0xC3],
            "xxx????xxxxxxxxxx",
            0, AddressingMode.Relative, 3, 7),
        GameDataOptionsOffset = 0x58,
        OptionsHudTypeOffset = 0x11,

        LockTgtManPattern = new(
            [0x48, 0x8B, 0x0D, 0, 0, 0, 0, 0x80, 0xB9, 0x20, 0x28, 0x00, 0x00],
            "xxx????xxxxxx",
            0, AddressingMode.Relative, 3, 7),
        WorldChrManDbgPattern = new(
            [0x4C, 0x8B, 0x05, 0, 0, 0, 0, 0x49, 0x83, 0xC0, 0x24, 0xF3, 0x0F, 0x10, 0x3D],
            "xxx????xxxxxxxx",
            0, AddressingMode.Relative, 3, 7),
        Ds3LockOriginHookPattern = new(
            [0x0F, 0x29, 0x75, 0xA0, 0x48, 0x8D, 0x55, 0xD0, 0x48, 0x8B, 0x4D, 0x80, 0xE8, 0, 0, 0, 0, 0x0F, 0x28, 0x45, 0x00, 0x66, 0x0F, 0x7F, 0x45, 0x60],
            "xxxxxxxxxxxxx????xxxxxxxxx",
            0x11, AddressingMode.Absolute),

        FovHookPattern = new(
            [0xF3, 0x0F, 0x10, 0x08, 0xF3, 0x0F, 0x59, 0xCC, 0x00, 0x00, 0x00, 0x00, 0x00, 0xF3, 0x0F, 0x59, 0x8E, 0xD0, 0x03, 0x00, 0x00],
            "xxxxxxxx?????xxxxxxxx",
            8, AddressingMode.Absolute),

        CamAutoRotatePatches =
        [
            new(new([0x80, 0xBE, 0xB3, 0x02, 0x00, 0x00, 0x00, 0x0F, 0x84, 0x9C, 0x03, 0x00, 0x00, 0xF3, 0x0F, 0x10, 0x86, 0xB4, 0x02, 0x00], "xxxxxxxxxxxxxxxxxxxx", -8, AddressingMode.Absolute), [0x90, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90], [0x66, 0x0F, 0x7F, 0xA6, 0x40, 0x01, 0x00, 0x00])
        ],

        Target = new()
        {
            LockedTargetHookPattern = new(
                [0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x40, 0x18, 0x48, 0x85, 0xC0],
                "???????xxxxxxx",
                0, AddressingMode.Absolute),
            LockedTargetOrigBytes = [0x48, 0x8B, 0x80, 0x90, 0x1F, 0x00, 0x00],
            LockedTargetReg = LockedTargetReg.BeforeOrigRax,

            HpOffsets = [0x1F90, 0x18, 0xD8],
            MaxHpOffsets = [0x1F90, 0x18, 0xDC],
            PoiseOffsets = [0x1F90, 0x40, 0x28],
            MaxPoiseOffsets = [0x1F90, 0x40, 0x2C],
            PoiseTimerOffsets = [0x1F90, 0x40, 0x34],

            ResistBaseOffsets = [0x1F90, 0x20],
            NpcParamOffsets = [0x58, 0x320, 0x20],
            MaxImmuneThreshold = 9999f,
            Resists =
            [
                new("Poison", "#78C257", 0x10, 0x24, false, 0x60, [30000]),
                new("Toxic", "#A855C7", 0x14, 0x28, false, 0x64, [30010]),
                new("Bleed", "#C93B4B", 0x18, 0x2C, false, 0x170, [30020]),
                new("Frost", "#69B8E8", 0x20, 0x34, false, 0x178, [30040]),
            ],

            SpeedOffsets = [0x1F90, 0x28, 0xA58],
            DisableAiOffsets = [0x1EE8],
            DisableAiBit = 0xC0, // NoAttack (0x40) | NoMove (0x80) — only safe per-enemy AI stop in DS3 without breaking ragdolls or despawning bosses
            NoAttackOffsets = [0x1EE8],
            NoAttackBit = 0x40,
            AiThinkOffsets = [0x58, 0x320],
            ForceActOffset = 0xB681,
            LastActOffset = 0xB682
        },

        UnlockFpsPatches =
        [
            // DS3 CSFlipper: 1/60f -> 1/240f (240 FPS) + SyncInterval [rbx+0x10] = 0 (r12d, VSync OFF)
            new(
                new([0x44, 0x88, 0x63, 0x14, 0xC7, 0x43, 0x18, 0x89, 0x88, 0x88, 0x3C, 0x44, 0x89, 0x43, 0x10],
                    "xxxxxxxxxxxxxxx", 0, AddressingMode.Absolute),
                [0x44, 0x88, 0x63, 0x14, 0xC7, 0x43, 0x18, 0x89, 0x88, 0x88, 0x3B, 0x44, 0x89, 0x63, 0x10],
                [0x44, 0x88, 0x63, 0x14, 0xC7, 0x43, 0x18, 0x89, 0x88, 0x88, 0x3C, 0x44, 0x89, 0x43, 0x10])
        ]
    };

    public static GameProfile Bloodborne { get; } = new()
    {
        Id = "bloodborne",
        DisplayName = "Bloodborne (Supermedo)",
        ProcessName = "bb-probe",
        ExtraProcessNames = ["bb-probe-seamless"],
        SteamAppId = "",
        SteamRelativeExePath = "",
        AccentHex = "#8560D4",

        IsBbPortEngine = true,
        ChrModulesInline = false,
        FixedCodeBase = unchecked((nint)0x800000000L),
        FixedCodeSize = 0x50DA000,

        // Verified Bloodborne 01.09 eboot.bin RVAs (mapped at 0x800000000 by SuperMedo bb-probe.exe)
        FixedWorldChrManRva = 0x553E878,
        FixedFieldAreaRva = 0x553B148,
        FixedChrDbgFlagsRva = 0x553E888,
        FixedFlipperRva = 0x55404F8,
        FixedEnableFreeCamRva = 0x1572A90, // call SprjDebugCam::Update (E8 1B 1B 7A 00 -> 5 NOPs)
        FixedUpdateCoordsRva = 0,          // Noclip uses native SprjChrPhysicsModule::Warp (+0x210/+0x32A)
        FixedFovHookRva = 0x1D166B7,       // CSPersCam::CopyToRenderCam: vmovss xmm0, [rdi+0x50] (C5 FA 10 47 50, 5 bytes)
        FixedGroupMaskRva = 0x5127B88,     // GROUP MASK: +0 Map, +1 Obj, +2 Chr, +3 Sfx
        FixedGameDataManRva = 0x553B130,   // GameDataMan -> +0x48 OptionData -> +0x09 FE Visible (HUD)
        FixedLockTgtManRva = 0x553E860,    // LockTgtMan (+0x2820 IsLockedOn, +0x08 node list, +0x2918 bonus, +0x2924 breakDist)
        FixedBbLockOriginRva = 0x188EFB1,  // LockTgtMan::Update: vmovaps [rbp-0x280], xmm1 (8 bytes)
        BbPauseOffset = -1,                // Freeze World uses BbSpeedHook + BbWorldStepDtHook (dt * 0.0f)
        BbSpeedHookRva = 0x2034CF0,        // vmovss [r12+0x264], xmm0 (C4 C1 7A 11 84 24 64 02 00 00, 10 bytes)
        BbWorldStepDtHookRva = 0x191532D,  // WorldChrMan::Update prologue: sub rsp, 0x1D8 (7 bytes — keeps FollowCam smooth while freezing world!)
        FixedPadManRva = 0x54B31F0,        // PadMan -> +0x38 tree -> node(key=base+0x56CED91)+0x30 = mute gameplay pad
        FixedBbPadKeyRva = 0x56CED91,
        FixedBbWarpRestartRva = 0x5556678, // SprjWarpMan (+0x0C = 0x01000000, +0x10 = -1, +0x08 = 1 -> full WarpNextStage_Bonfire reload)
        FixedVirtualMemFlagRva = 0x553B100, // SprjEventFlagMan (RB-tree identical to ER CSFD4VirtualMemoryFlag)
        FixedDamageMultHookRva = 0x1A2BC9F, // ChrIns::ApplyDamage: vcvttss2si eax, xmm1; mov [rcx+0x22C], eax (10 bytes)
        DamageMultKind = DamageMultHookKind.BbApplyDamage,

        // Placeholder patterns (Bloodborne uses instant fixed 1.09 RVA resolution)
        WorldChrManPattern = new([0x00], "x"),
        FieldAreaPattern = new([0x00], "x"),
        UpdateCoordsPattern = new([0x00], "x"),
        UpdateCoordsPatchLength = 8,
        InAirTimerPattern = new([0x00], "x"),
        ChrDbgFlagsPattern = new([0x00], "x"),

        EnableFreeCamPatch = [0x90, 0x90, 0x90, 0x90, 0x90],
        EnableFreeCamOriginal = [0xE8, 0x1B, 0x1B, 0x7A, 0x00],

        ActiveCamMatrixOffsets = [0x18, 0x10],
        ActiveCamMatrixBaseOffset = 0x10,
        HavokCoordsOffsets = null,
        SupportsBorderlessWindow = false,

        // Universal ChrModuleBag pointer at [ChrIns + 0x3B0] (works for both PlayerIns and EnemyIns)
        PlayerInsOffset = 0x60,
        ChrModulesOffset = 0x3B0,
        ChrSuperArmorModuleOffset = 0x08,
        ChrDataModuleOffset = 0x20,
        ChrPhysicsModuleOffset = 0x68,
        ChrPhysicsCoordsOffset = 0x1C0,
        NoGravityOnPlayerIns = true,
        NoGravityOffset = 0x1E1,
        NoGravityBit = 0x40,

        ChrFlagsOffset = 0x200,
        ChrNoHitBit = 0x18,      // ChrDataModule+0x200: 0x10 = NoHit | 0x08 = NoDamage
        ChrNoMoveBit = 0x0,      // Handled via ChrDataModule+0x200 (0x20 | 0x40) in SetPlayerInputBlock
        ChrDataFlagsOffset = 0x200,
        ChrNoDeathBit = 0x04,    // ChrDataModule+0x200 bit 0x04 = NoDead
        ChrNoDamageBit = 0x08,   // ChrDataModule+0x200 bit 0x08 = NoDamage (prevents HP loss in God Mode)
        DbgHiddenOffset = 0x6,   // ChrDbgFlags+0x06 = PlayerStealth
        DbgSilentOffset = 0x7,   // ChrDbgFlags+0x07 = PlayerSilent
        DbgExterminateOffset = 0x1,

        // Visuals (GroupMask + Hide HUD)
        HideMapOffsets = [0],
        HideObjectsOffset = 1,
        HideCharactersOffset = 2,
        HideSfxOffset = 3,
        GameDataOptionsOffset = 0x48,
        OptionsHudTypeOffset = 0x09,

        GameRendOffset = 0x18,
        CamModeOffset = 0xC4,
        FreeCamEnableMode = 1,
        FreeCamDisableMode = 0,
        FreeCamAllowMoveMode = 2,
        DebugCamOffset = 0xD0,
        DebugCamMatrixOffset = 0x10,
        CamCoordsOffset = 0x40,
        DefaultFov = 43f,

        Target = new()
        {
            HpOffsets = [0x3B0, 0x20, 0xF8],
            MaxHpOffsets = [0x3B0, 0x20, 0xFC],
            PoiseOffsets = [0x3B0, 0x08, 0x28],
            MaxPoiseOffsets = [0x3B0, 0x08, 0x2C],
            PoiseTimerOffsets = [0x3B0, 0x08, 0x38],

            ResistBaseOffsets = [0x3B0, 0x28],
            MaxImmuneThreshold = 9999f,
            Resists =
            [
                new("Slow Poison", "#78C257", 0x10, 0x24, false),
                new("Rapid Poison", "#C93B4B", 0x14, 0x28, false),
                new("Frenzy", "#D68F3C", 0x1C, 0x30, false),
                new("Beasthood", "#A855C7", 0x20, 0x34, false),
            ],

            SpeedOffsets = [0x3B0, 0x30, 0x374],
            DisableAiOffsets = [0x3B0, 0x88, 0x28, 0x20],
            DisableAiBit = 0x01,
            NoAttackOffsets = [0x3B0, 0x20, 0x200],
            NoAttackBit = 0x20,
            AiThinkOffsets = [0x60, 0xB0],
            ForceActOffset = 0x0A61,
            LastActOffset = 0x0A62,
        },
    };

    public static GameProfile DemonsSouls { get; } = new()
    {
        Id = "demons_souls",
        DisplayName = "Demon's Souls (Regaliant)",
        ProcessName = "regaliant",
        SteamAppId = "",
        SteamRelativeExePath = "",
        AccentHex = "#20C9B0",
        IsDesPortEngine = true,
        FixedCodeBase = unchecked((nint)0x800000000L),
        FixedCodeSize = 0x1E7C000,
        SupportsBorderlessWindow = false,

        // Verified Demon's Souls Remake (PS5 PPSA01341 v01.007) RVAs mapped at 0x800000000 by Regaliant
        FixedWorldChrManRva = 0x27CF378,     // WorldChrMan -> +0x258 PlayerIns -> +0x38 -> +0x20 -> +0x20 Pos
        FixedFieldAreaRva = 0x27DF318,       // FieldArea -> +0x10 GameRend (+0x178 override flag, +0x17C FOV, +0x180..+0x1B0 matrix)
        FixedEnableFreeCamRva = 0x2F617B,    // GameRend::Update: mov byte ptr [rdi+0x178], 0 (7 bytes -> 7 NOPs)
        FixedFovHookRva = 0x8E71EC,          // bpe::Matrix4::Perspective: call tanf(fovY * 0.5f) (5 bytes)
        FovHookOriginal = [0xE8, 0xCF, 0xCC, 0x58, 0x01],
        DesPlayerNoDeadRva = 0x27CBC60,      // cp11_characters_playerNoDead
        DesPlayerNoDamageRva = 0x27CBD50,    // cp11_characters_playerNoDamage
        DesPlayerNoHitRva = 0x32CF20,        // ChrIns::ReceiveDamage(ChrIns* rdi, ...) -> skip when rdi == PlayerIns (6 bytes)
        FixedDamageMultHookRva = 0x32D6CC,   // ChrIns::ApplyDamage: mov r12d, [r14+0x16C]; mov esi, r13d (10 bytes)
        DamageMultKind = DamageMultHookKind.DesApplyDamage,
        DesGravityMulRva = 0x27A0148,        // cp11_characters_gravityMultiplier (float, 1.0 normal / 0.0 noclip)
        DesGameSpeedRva = 0x2F78CD8,         // gameSpeed (float, 1.0 normal / 0.0 freeze world)
        DesCameraModeRva = 0x27AA550,        // cp11_cameraMode (2 = Manual / No Auto-Rotate, 3 = UseUISetting)
        DesPadSendDataRva = 0x3A92CF,        // PadManipulator::Update after ClearInput/ClearActions: jz epilogue -> jmp epilogue (6 bytes)
        FixedGroupMaskRva = 0x2724700,       // cp11_render_environment_map (+0), obj (+1), chr (+2), sfx (+3)
        FixedGameDataManRva = 0x27E6948,     // GameDataMan -> +0x50 OptionData -> +0x34 Setting_ShowHUD
        DesShowParticleRva = 0x2F143B0,      // showParticle (Bluepoint particle renderer)
        DesShowParticleModelsRva = 0x2F143C2,// showParticleModels

        HideMapOffsets = [],
        HideObjectsOffset = 1,
        HideCharactersOffset = 2,
        HideSfxOffset = 3,

        WorldChrManPattern = new([0x00], "x"),
        FieldAreaPattern = new([0x00], "x"),
        UpdateCoordsPattern = new([0x00], "x"),
        UpdateCoordsPatchLength = 8,
        InAirTimerPattern = new([0x00], "x"),
        ChrDbgFlagsPattern = new([0x00], "x"),

        EnableFreeCamPatch = [0x90, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90],
        EnableFreeCamOriginal = [0xC6, 0x87, 0x78, 0x01, 0x00, 0x00, 0x00],

        ActiveCamMatrixOffsets = [0x10, 0x08],
        ActiveCamMatrixBaseOffset = 0x10,
        HavokCoordsOffsets = null,

        PlayerInsOffset = 0x258,
        ChrModulesOffset = 0x38,
        ChrPhysicsModuleOffset = 0x20,
        ChrPhysicsCoordsOffset = 0x20,
        NoGravityOffset = -1,
        ChrFlagsOffset = 0,
        ChrNoHitBit = 0,
        ChrNoMoveBit = 0,
        ChrDataModuleOffset = 0,
        ChrDataFlagsOffset = 0,
        ChrNoDeathBit = 0,
        ChrNoDamageBit = 0,
        DbgHiddenOffset = 0,
        DbgSilentOffset = 0,

        GameRendOffset = 0x10,
        CamModeOffset = 0x178,
        FreeCamEnableMode = 1,
        FreeCamDisableMode = 0,
        FreeCamAllowMoveMode = 1,
        DebugCamOffset = 0,
        DebugCamMatrixOffset = 0x180,
        CamCoordsOffset = 0x1B0,
        DefaultFov = 43f,
        GameDataOptionsOffset = 0x50,
        OptionsHudTypeOffset = 0x34,

        Target = new()
        {
            HpOffsets = [0x710],
            MaxHpOffsets = [0x718],
        },
    };

    public static IReadOnlyList<GameProfile> All { get; } = [EldenRing, Nightreign, DarkSoulsRemastered, DarkSouls2Sotfs, DarkSouls3, Sekiro, Bloodborne, DemonsSouls];
}
