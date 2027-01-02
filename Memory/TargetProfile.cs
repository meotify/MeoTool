namespace FromCam.Memory;

public sealed record ResistSpec(
    string Name,
    string ColorHex,
    int CurrentOffset,
    int MaxOffset,
    bool IsFloat = false,
    int ImmuneOffset = -1,
    int[]? ImmuneIds = null,
    int ImmuneMinValue = -1);

public enum LockedTargetReg
{
    None,
    /// <summary>mov rcx, [rdi+0x88] (ER/Nightreign): execute original, then save rax (ChrIns*)</summary>
    AfterOrigRax,
    /// <summary>mov rax, [rax+0x1F90/0x1FF8] (DS3/Sekiro): save rax BEFORE original</summary>
    BeforeOrigRax,
    /// <summary>mov [rbx+0xC0], rdi (DS2 SotFS): save rdi BEFORE original</summary>
    BeforeOrigRdi,
    /// <summary>DS2 SotFS Player TargetCtrl (0x64971): save rbp if non-zero BEFORE original</summary>
    BeforeOrigRbpNonZero
}

public sealed class TargetSpec
{
    public AobPattern? LockedTargetHookPattern { get; init; }
    public byte[] LockedTargetOrigBytes { get; init; } = [];
    public LockedTargetReg LockedTargetReg { get; init; }

    /// <summary>Optional direct pointer chain from WorldChrMan (or base) when no hook is needed (e.g. DSR fallback).</summary>
    public bool SupportsDirectTarget => LockedTargetHookPattern != null;

    // Vitals (pointer chain from TargetPtr; last offset is NOT dereferenced)
    public int[] HpOffsets { get; init; } = [];
    public int[] MaxHpOffsets { get; init; } = [];

    // Poise / Posture
    public string PoiseLabel { get; init; } = "POISE";
    public bool PoiseIsInt { get; init; }
    public int[] PoiseOffsets { get; init; } = [];
    public int[] MaxPoiseOffsets { get; init; } = [];
    public int[] PoiseTimerOffsets { get; init; } = [];

    // Statuses / Resistances
    public int[] ResistBaseOffsets { get; init; } = []; // empty = directly on TargetPtr
    public int[] NpcParamOffsets { get; init; } = [];   // pointer chain to NpcParam row for immunity checks
    public float MaxImmuneThreshold { get; init; } = 99999f;
    public ResistSpec[] Resists { get; init; } = [];

    // Animation speed
    public int[] SpeedOffsets { get; init; } = [];

    // Behavior flags (on TargetPtr via pointer chain, last offset NOT dereferenced)
    public int[] DisableAiOffsets { get; init; } = [];
    public int DisableAiBit { get; init; }
    public int[] NoAttackOffsets { get; init; } = [];
    public int NoAttackBit { get; init; }

    // AI Action control (ForceAct / LastAct on AiThink)
    public int[] AiThinkOffsets { get; init; } = [];
    public int ForceActOffset { get; init; }
    public int LastActOffset { get; init; }

    // DS2 specific RepeatAct / SetCurrentAct & DisableTargetAi hooks
    public AobPattern? Ds2SetCurrentActPattern { get; init; }
    public AobPattern? Ds2DisableTargetAiPattern { get; init; }
    public AobPattern? Ds2EnemyLookAtUpdatePattern { get; init; }
}
