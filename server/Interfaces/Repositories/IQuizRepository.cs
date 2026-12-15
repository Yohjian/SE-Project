using QuattroLingo.Entities;

namespace QuattroLingo.Interfaces.Repositories
{
    public interface IQuizRepository
    {
        Task<List<Quiz>> GetByOwnerIdAsync(string ownerId);
        Task<Quiz?> GetByIdAsync(int id);
        Task<List<Quiz>> GetCopiesBySourceAsync(string userId, int sourceQuizId);
        Task AddAsync(Quiz quiz);
        Task UpdateAsync(Quiz quiz);
        Task DeleteAsync(Quiz quiz);
        Task<List<Quiz>> GetPublicAsync();
        /// <summary>True while a Waiting or InProgress room uses this quiz.</summary>
        Task<bool> HasActiveRoomAsync(int izId);
        Task<int> CountByOwnerAsync(string ownerId);
        Task<bool> OwnsAllCardsAsync(string userId, IEnumerable<int> cardIds);
    }
}
