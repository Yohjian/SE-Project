using System.ComponentModel.DataAnnotations;

namespace QuattroLingo.DTOs.Request
{
    public record MoveSetRequest([Required] int? FolderId);
}
