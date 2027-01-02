namespace UnshackledWord.Domain.Models.Dbo.Step;

public sealed class StepNameFormDbo
{
    public const string DbName = "\"unshackled-word\".\"StepNameForms\"";

    public string Kind { get; set; } = default!;
    public int LexiconId { get; set; }
    public string Strongs { get; set; } = default!;
}
