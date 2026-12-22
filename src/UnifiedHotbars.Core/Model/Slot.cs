namespace UnifiedHotbars.Core.Model;

/// <summary>
/// One hotbar slot. <see cref="Type"/> uses the game's HotbarSlotType values.
/// Only type 0 means empty: ID 0 is valid, for example the first gearset or first macro.
/// </summary>
public readonly record struct Slot(byte Type, uint Id)
{
    public const byte ActionType = 1;
    public const byte MacroType = 7;
    public const byte CraftActionType = 9;
    public const byte GearsetType = 15;

    /// <summary>Never used by the game. Marks a shared-state slot that each character keeps to itself.</summary>
    public const byte LocalType = 255;

    public static readonly Slot Empty = default;
    public static readonly Slot Local = new(LocalType, 0);

    public bool IsEmpty => Type == 0;
    public bool IsLocal => Type == LocalType;

    public static Slot Action(uint id) => new(ActionType, id);
}
