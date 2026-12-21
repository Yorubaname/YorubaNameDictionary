using System.ComponentModel.DataAnnotations;

namespace Words.Core.Dto.Request
{
    /// <summary>
    /// Why a word is being soft-deleted. Required.
    /// </summary>
    public record SoftDeleteWordDto
    {
        [Required(AllowEmptyStrings = false, ErrorMessage = "Say why the word is being deleted.")]
        public string Comment { get; init; } = string.Empty;
    }
}
