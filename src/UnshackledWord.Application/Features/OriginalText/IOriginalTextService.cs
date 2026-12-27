using UnshackledWord.Domain.WebApi.Elberfelder.GetOriginalText;

namespace UnshackledWord.Application.Features.OriginalText;

public interface IOriginalTextService
{
    /// <summary>Hebrew (books 1-39) or Greek (40-66) words of a whole book per Elb1871 verse, with links.</summary>
    Task<GetOriginalTextResponse> GetOriginalAsync(int bibleBookId, CancellationToken token = default);

    /// <summary>LXX of a whole Old Testament book per Elb1871 verse; <paramref name="form"/> (og | th) chooses the text of Daniel.</summary>
    Task<GetOriginalTextResponse> GetLxxAsync(int bibleBookId, string form, CancellationToken token = default);
}
