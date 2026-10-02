namespace Usagit;

public static class TerminalText
{
    /// <summary>
    ///     Terminal.Gui measures text one code point at a time, but terminals measure whole emoji sequences.
    ///     "🛠️" is 🛠 + VARIATION SELECTOR-16: Terminal.Gui counts 1 column, the terminal draws 2, and the
    ///     row's border gets pushed out. Dropping the selector (and the zero-width joiner, which glues emoji
    ///     like 👩‍💻 into one glyph) makes both sides agree on the width.
    /// </summary>
    public static string NormalizeEmoji (string text) =>
        text.Replace ("️", "").Replace ("‍", "");
}
