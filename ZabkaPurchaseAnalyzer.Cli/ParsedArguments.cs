namespace ZabkaPurchaseAnalyzer.Cli;

/// <summary>
/// A minimal command-line argument parser supporting <c>--option value</c> and
/// <c>--option=value</c> syntax alongside positional arguments.
/// </summary>
internal sealed class ParsedArguments
{
    private readonly Dictionary<string, string> _options = new(StringComparer.OrdinalIgnoreCase);

    private ParsedArguments()
    {
    }

    /// <summary>Gets the positional (non-option) arguments.</summary>
    public List<string> Positional { get; } = new();

    /// <summary>Gets a parse error message, or <c>null</c> when parsing succeeded.</summary>
    public string? Error { get; private init; }

    /// <summary>
    /// Parses the supplied arguments.
    /// </summary>
    /// <param name="args">The arguments to parse.</param>
    /// <returns>The parsed arguments, including any parse error.</returns>
    public static ParsedArguments Parse(IEnumerable<string> args)
    {
        var parsed = new ParsedArguments();

        using var enumerator = args.GetEnumerator();
        while (enumerator.MoveNext())
        {
            var token = enumerator.Current;
            if (string.IsNullOrEmpty(token))
            {
                continue;
            }

            if (!token.StartsWith("--", StringComparison.Ordinal))
            {
                parsed.Positional.Add(token);
                continue;
            }

            var option = token[2..];
            var separatorIndex = option.IndexOf('=');
            if (separatorIndex >= 0)
            {
                parsed._options[option[..separatorIndex]] = option[(separatorIndex + 1)..];
                continue;
            }

            if (!enumerator.MoveNext())
            {
                return new ParsedArguments { Error = $"Option '--{option}' requires a value." };
            }

            parsed._options[option] = enumerator.Current;
        }

        return parsed;
    }

    /// <summary>
    /// Gets the value of the specified option, or <c>null</c> when it was not supplied.
    /// </summary>
    /// <param name="name">The option name without the leading dashes.</param>
    /// <returns>The option value, or <c>null</c>.</returns>
    public string? GetOption(string name) => _options.TryGetValue(name, out var value) ? value : null;
}
