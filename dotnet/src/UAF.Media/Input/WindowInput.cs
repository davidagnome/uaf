namespace UAF.Media;

/// <summary>
/// Window-level keyboard gestures the host handles before the game sees them.
/// </summary>
public static class WindowInput
{
    /// <summary>
    /// Whether an input toggles fullscreen — F11, or Alt+Enter.
    /// </summary>
    /// <remarks>
    /// This is a host convenience, not a game rule. It is separated from the SDL loop so the
    /// predicate can be tested without a window.
    /// </remarks>
    public static bool TogglesFullscreen(InputEvent input) =>
        input.Kind == InputEventKind.KeyDown
        && (input.Key == VirtualKey.F11
            || (input.Key == VirtualKey.Return && (input.Modifiers & KeyModifiers.Alt) != 0));
}
