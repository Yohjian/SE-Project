using System.Text.Json;
using QuattroLingo.DTOs.Response;
using QuattroLingo.Enums;

namespace QuattroLingo.Interfaces.Services
{
    public interface ISetService
    {
        Task<List<SetSummary>> GetAllAsync(string userId);

        Task<SetSummary> CreateAsync(string userId, string name, int folderId);

        Task<CardResponse> AddCardAsync(string userId, int setId, string term, string definition, Dictionary<string, JsonElement>? metadata = null);

        Task<List<CardResponse>> GetCardsAsync(string userId, int setId);

        Task<DownloadFile> DownloadSetAsync(string userId, int setId, FileType ft);

        Task DeleteCardAsync(string userId, int setId, int cardId);

        Task DeleteSetAsync(string userId, int setId);

        Task SetCardMetadataAsync(string userId, int setId, int cardId, string key, JsonElement value);

        Task<List<FolderResponse>> GetFoldersAsync(string userId);

        Task<FolderResponse> CreateFolderAsync(string userId, string? name);

        Task<FolderResponse> RenameFolderAsync(string userId, int folderId, string? name);

        Task DeleteFolderAsync(string userId, int folderId);

        Task MoveSetAsync(string userId, int setId, int? folderId);
    }
}
