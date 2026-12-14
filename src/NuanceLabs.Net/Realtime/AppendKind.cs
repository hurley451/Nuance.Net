namespace NuanceLabs.Net.Realtime;

/// <summary>
/// What the persona does with an appended line.
/// </summary>
public enum AppendKind
{
    /// <summary>Background the persona may mention or not: <c>session.thinking.append</c>.</summary>
    Thinking,

    /// <summary>Something the persona acts on, speaking up on its own if it needs to: <c>session.instructions.append</c>.</summary>
    Instructions,

    /// <summary>Something the persona tells the user at the next chance: <c>session.commentary.append</c>.</summary>
    Commentary,
}
