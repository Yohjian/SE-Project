using NSubstitute;
using QuattroLingo.DTOs.Request;
using QuattroLingo.Entities;
using QuattroLingo.Exceptions;
using QuattroLingo.Interfaces.Repositories;
using QuattroLingo.Services;

namespace QuattroLingo.Tests.Services
{
    public class QuizServiceCardOwnershipTests
    {
        private const string Owner = "user-1";
        private const int ForeignCard = 42;
        private const int OwnCard = 7;

        private readonly IQuizRepository _repo = Substitute.For<IQuizRepository>();
        private readonly QuizService _service;

        public QuizServiceCardOwnershipTests()
        {
            _repo.OwnsAllCardsAsync(Owner, Arg.Any<IEnumerable<int>>())
                .Returns(call => call.Arg<IEnumerable<int>>().All(id => id == OwnCard));
            _service = new QuizService(_repo);
        }

        private static QuestionRequest Question(int? cardId = null) => new(
            "What is apple?", 30, 100, 0,
            [new AnswerOptionRequest("Obuolys", true), new AnswerOptionRequest("Šuo", false)],
            cardId);

        private Question StoredQuestion(int? cardId = null)
        {
            var question = new Question
            {
                Id = 5,
                QuizId = 1,
                Quiz = new Quiz { Id = 1, OwnerId = Owner, Title = "Quiz" },
                Text = "Q",
                CardId = cardId
            };
            _repo.GetQuestionByIdAsync(5).Returns(question);
            return question;
        }

        [Fact]
        public async Task Create_WithCardNotOwned_ThrowsValidationAndSavesNothing()
        {
            await Assert.ThrowsAsync<ValidationException>(() => _service.CreateAsync(
                Owner, new CreateQuizRequest("Quiz", null, [Question(OwnCard), Question(ForeignCard)])));

            await _repo.DidNotReceive().AddAsync(Arg.Any<Quiz>());
        }

        [Fact]
        public async Task Create_WithOwnCard_KeepsTheCard()
        {
            var created = await _service.CreateAsync(
                Owner, new CreateQuizRequest("Quiz", null, [Question(OwnCard)]));

            Assert.Equal(OwnCard, created.Questions.Single().CardId);
        }

        [Fact]
        public async Task Create_WithoutCards_DoesNotQueryCardOwnership()
        {
            await _service.CreateAsync(Owner, new CreateQuizRequest("Quiz", null, [Question()]));

            await _repo.DidNotReceive().OwnsAllCardsAsync(Arg.Any<string>(), Arg.Any<IEnumerable<int>>());
        }

        [Fact]
        public async Task Update_WithCardNotOwned_ThrowsValidationAndSavesNothing()
        {
            _repo.GetByIdAsync(1).Returns(new Quiz { Id = 1, OwnerId = Owner, Title = "Quiz" });

            await Assert.ThrowsAsync<ValidationException>(() => _service.UpdateAsync(
                Owner, 1, new UpdateQuizRequest("Quiz", null, [Question(ForeignCard)])));

            await _repo.DidNotReceive().UpdateAsync(Arg.Any<Quiz>());
        }

        [Fact]
        public async Task AddQuestion_WithCardNotOwned_ThrowsValidationAndSavesNothing()
        {
            _repo.GetByIdAsync(1).Returns(new Quiz { Id = 1, OwnerId = Owner, Title = "Quiz" });

            await Assert.ThrowsAsync<ValidationException>(
                () => _service.AddQuestionAsync(Owner, 1, Question(ForeignCard)));

            await _repo.DidNotReceive().AddQuestionAsync(Arg.Any<Question>());
        }

        [Fact]
        public async Task UpdateQuestion_WithCardNotOwned_ThrowsValidationAndKeepsTheOldCard()
        {
            var question = StoredQuestion(OwnCard);

            await Assert.ThrowsAsync<ValidationException>(
                () => _service.UpdateQuestionAsync(Owner, 5, Question(ForeignCard)));

            Assert.Equal(OwnCard, question.CardId);
            await _repo.DidNotReceive().SaveChangesAsync();
        }

        [Fact]
        public async Task UpdateQuestion_WithoutCardId_KeepsTheExistingCard()
        {
            var question = StoredQuestion(OwnCard);

            await _service.UpdateQuestionAsync(Owner, 5, Question());

            Assert.Equal(OwnCard, question.CardId);
            await _repo.DidNotReceive().OwnsAllCardsAsync(Arg.Any<string>(), Arg.Any<IEnumerable<int>>());
        }
    }
}
