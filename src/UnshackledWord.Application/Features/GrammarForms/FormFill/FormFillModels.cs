namespace UnshackledWord.Application.Features.GrammarForms.FormFill;

/// <summary>One empty cell of a paradigm table (roadmap 0037.11): its code (no suffix), the German label and where it sits in the layout.</summary>
public sealed record FormFillSlot(string Code, string Label, string TableId, string RowKey, string ColumnKey);

/// <summary>An attested or already added form shown to the model as context.</summary>
public sealed record FormFillKnownForm(string Code, string Label, string Form);

/// <summary>
/// One package of a <c>form-fill</c> run: a lemma group with its German meaning, the forms it already has and the empty slots of the chosen tables.
/// <see cref="AttestedKeys"/> (code, form key of confirmed attested rows) and <see cref="AdditionKeys"/> (code, form key of every stored addition) feed the validator.
/// </summary>
public sealed record FormFillGroupPlan(
    LemmaGroupInfo Group,
    IReadOnlyList<FormFillKnownForm> Attested,
    IReadOnlyList<FormFillKnownForm> Additions,
    IReadOnlyList<FormFillSlot> Slots,
    IReadOnlySet<(string Code, string FormKey)> AttestedKeys,
    IReadOnlySet<(string Code, string FormKey)> AdditionKeys)
{
    public string LemmaKey => Group.LemmaKey;
}

/// <summary>One answered slot; <see cref="Form"/> is null when the model says the word has no such form.</summary>
public sealed record FormFillAnswer(string Code, string? Form);

/// <summary>Kinds of the run report items (<c>LemmaFormFillRunItems.Kind</c>).</summary>
public static class FormFillItemKind
{
    public const string Null = "null";
    public const string Rejected = "rejected";
    public const string Extra = "extra";
}
