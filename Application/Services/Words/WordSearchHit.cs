using Words.Core.Dto.Response;
using Words.Core.Entities;

namespace Application.Services.Words
{
    /// <summary>A search result. <paramref name="EnglishMatch"/> is null when the word is listed for its Yoruba title or variants.</summary>
    public record WordSearchHit(WordEntry Entry, EnglishMatchDto? EnglishMatch = null);
}
