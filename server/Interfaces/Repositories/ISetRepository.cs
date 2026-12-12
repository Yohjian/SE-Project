using System.Text.Json;
using QuattroLingo.Entities;
using QuattroLingo.Repositories;

namespace QuattroLingo.Interfaces.Repositories
{
    public interface ISetRepository
    {
        Task<List<SetListItem>> GetByUserAsync(string userId);

        Task<int> CountByUserAsync(string userId);

        Task<VocabularySet?> GetOwnedWithCardsAsync(string userId, int setId);

        Task<bool> ExistsForUserAsync(string userId, int setId);

        Task<List<VocabularyCard>> GetCardsAsync(int setId);

        Task<VocabularySet> AddAsync(VocabularySet set);

        Task<VocabularyCard> AddCardAsync(VocabularyCard card);

        Task DeleteCardAsync(int cardId);

        Task DeleteSetAsync(int setId);

        Task<VocabularyCard?> GetCardAsync(int setId, int cardId);

        Task SetCardMetadataAsync(int cardId, string key, JsonElement value);

        Task<List<SetFolder>> GetFoldersAsync(string userId);

        Task<bool> FolderExistsForUserAsync(string userId, int folderId);

        Task<bool> FolderNameTakenAsync(string userId, string name, int? excludeFolderId = null);

        Task<SetFolder> AddFolderAsync(SetFolder folder);

        Task RenameFolderAsync(int folderId, string name);

        Task DeleteFolderAsync(int folderId);

        Task MoveSetAsync(int setId, int? folderId);
    }
}
