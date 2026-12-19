namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>
/// Keeps the Greek forms of the Grammatik page current after LXX tags changed (roadmap 0037.6): recomputes only the groups of the given Strong's numbers.
/// Implemented by <see cref="GrammarFormsRebuildService"/>; a failure is logged and leaves the status <c>stale</c>, it never reaches the caller.
/// </summary>
public interface IGrammarFormsRefresher
{
    /// <summary>The Greek groups (NT and LXX rows) of the base numbers of <paramref name="strongs"/> (<c>G3089</c>, <c>G3089A</c> → <c>G3089</c>); null and non-Greek entries are ignored.</summary>
    Task RefreshGreekGroupsAsync(IEnumerable<string?> strongs, CancellationToken token = default);
}
