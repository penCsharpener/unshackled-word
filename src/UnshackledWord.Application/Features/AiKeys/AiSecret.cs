namespace UnshackledWord.Application.Features.AiKeys;

/// <summary>
/// The only carrier of a plain AI provider key (own key or operator key). There is no public property and
/// <see cref="ToString"/> never shows the value: the key is reachable only through <see cref="Use{T}"/>, inside the
/// adapters' <c>Authorize</c>, the cipher and the redactor. Serilog renders it as <c>***</c>
/// (<c>AiSecretDestructuringPolicy</c>).
/// </summary>
public sealed class AiSecret
{
    private readonly string _value;

    private AiSecret(string value)
    {
        _value = value;
    }

    /// <summary>Wraps a plain key; empty input is refused, so a secret always holds something.</summary>
    public static AiSecret From(string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        return new AiSecret(value);
    }

    public T Use<T>(Func<string, T> use) => use(_value);

    public void Use(Action<string> use) => use(_value);

    public override string ToString() => "AiSecret(***)";
}
