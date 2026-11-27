namespace Culto.Core;

public enum PresenterKeyMode
{
    Auto = 0,
    HorizontalArrows = 1,
    PageKeys = 2,
    VerticalArrows = 3
}

public enum PresenterAction
{
    None = 0,
    Next = 1,
    Previous = 2,
    Blackout = 3
}

public static class PresenterKeyMapping
{
    public const uint VkPageUp = 0x21;
    public const uint VkPageDown = 0x22;
    public const uint VkLeft = 0x25;
    public const uint VkUp = 0x26;
    public const uint VkRight = 0x27;
    public const uint VkDown = 0x28;
    public const uint VkB = 0x42;
    public const uint VkPeriod = 0xBE;

    public static PresenterKeyMode ParseMode(string? value, bool legacyUsesArrows) => value switch
    {
        nameof(PresenterKeyMode.Auto) => PresenterKeyMode.Auto,
        nameof(PresenterKeyMode.HorizontalArrows) => PresenterKeyMode.HorizontalArrows,
        nameof(PresenterKeyMode.PageKeys) => PresenterKeyMode.PageKeys,
        nameof(PresenterKeyMode.VerticalArrows) => PresenterKeyMode.VerticalArrows,
        _ => legacyUsesArrows ? PresenterKeyMode.HorizontalArrows : PresenterKeyMode.Auto
    };

    public static PresenterAction Resolve(uint virtualKey, PresenterKeyMode mode, bool allowBlackoutKeys)
    {
        if (allowBlackoutKeys && virtualKey is VkB or VkPeriod) return PresenterAction.Blackout;
        return mode switch
        {
            PresenterKeyMode.PageKeys => virtualKey switch
            {
                VkPageDown => PresenterAction.Next,
                VkPageUp => PresenterAction.Previous,
                _ => PresenterAction.None
            },
            PresenterKeyMode.HorizontalArrows => virtualKey switch
            {
                VkRight => PresenterAction.Next,
                VkLeft => PresenterAction.Previous,
                _ => PresenterAction.None
            },
            PresenterKeyMode.VerticalArrows => virtualKey switch
            {
                VkDown => PresenterAction.Next,
                VkUp => PresenterAction.Previous,
                _ => PresenterAction.None
            },
            _ => virtualKey switch
            {
                VkPageDown or VkRight or VkDown => PresenterAction.Next,
                VkPageUp or VkLeft or VkUp => PresenterAction.Previous,
                _ => PresenterAction.None
            }
        };
    }

    public static PresenterKeyMode? SuggestMode(uint virtualKey) => virtualKey switch
    {
        VkPageDown or VkPageUp => PresenterKeyMode.PageKeys,
        VkRight or VkLeft => PresenterKeyMode.HorizontalArrows,
        VkDown or VkUp => PresenterKeyMode.VerticalArrows,
        _ => null
    };

    public static string DescribeKey(uint virtualKey) => virtualKey switch
    {
        VkPageDown => "Av Pág (Siguiente)",
        VkPageUp => "Re Pág (Anterior)",
        VkRight => "Flecha → (Siguiente)",
        VkLeft => "Flecha ← (Anterior)",
        VkDown => "Flecha ↓ (Siguiente)",
        VkUp => "Flecha ↑ (Anterior)",
        VkB => "Tecla B (Pantalla negra)",
        VkPeriod => "Tecla . (Pantalla negra)",
        0x74 => "F5 (Iniciar presentación)",
        0x1B => "Escape",
        _ => $"Tecla 0x{virtualKey:X2}"
    };

    public static string ModeSummary(PresenterKeyMode mode) => mode switch
    {
        PresenterKeyMode.HorizontalArrows => "Flechas ← / →",
        PresenterKeyMode.PageKeys => "Av Pág / Re Pág",
        PresenterKeyMode.VerticalArrows => "Flechas ↑ / ↓",
        _ => "Automático"
    };
}
