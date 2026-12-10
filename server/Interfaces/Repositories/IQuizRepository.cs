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
        Task<Question?> GetQuestionByIdAsync(int questionId);
        Task<AnswerOption?> GetAnswerOptionByIdAsync(int answerOptionId);
        Task AddQuestionAsync(Question question);
        Task DeleteQuestionAsync(Question question);
        Task AddAnswerOptionAsync(AnswerOption answerOption);
        Task DeleteAnswerOptionAsync(AnswerOption answerOption);
        Task SaveChangesAsync();
        Task<List<Quiz>> GetPublicAsync();
        /// <summary>True while a Waiting or InProgress room uses this quiz.</summary>
        Task<bool> HasActiveRoomAsync(int izId);
        Task<int> CountByOwnerAsync(string ownerId);
        Task<int> CountQuestionsAsync(int quizId);
        Task<bool> OwnsAllCardsAsync(string userId, IEnumerable<int> cardIds);
    }
}
