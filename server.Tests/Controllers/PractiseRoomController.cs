using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using QuattroLingo.Controllers;
using QuattroLingo.DTOs.Request;
using QuattroLingo.DTOs.Response;
using QuattroLingo.Entities;
using QuattroLingo.Exceptions;
using QuattroLingo.Interfaces.Services;

namespace QuattroLingo.Tests.Controllers
{
    public class PracticeControllerTests
    {
        private const string UserId = "user-1";

        private readonly IPracticeService _practice = Substitute.For<IPracticeService>();
        private readonly PracticeController _controller;

        public PracticeControllerTests()
        {
            _controller = new PracticeController(_practice).WithUser(UserId);
        }

        private static PracticeQuizSummary MakeSummary(int id = 1) =>
            new(id, "Lithuanian basics", "Greetings", 1, 1, QuizDifficulty.Easy, 5);

        private static PracticeQuizResponse MakeQuizResponse(int id = 1) =>
            new(id, "Lithuanian basics", "Greetings",
            [
                new PracticeQuestionResponse(10, "What is apple?", 0,
                [
                    new PracticeAnswerOptionResponse(101, "Obuolys"),
                    new PracticeAnswerOptionResponse(102, "Šuo")
                ])
            ]);

        private static PracticeAnswerRequest MakeAnswerRequest() =>
            new(QuizId: 1, QuestionId: 10, AnswerOptionId: 101);

        private static PracticeFiltersResponse MakeFiltersResponse() =>
            new(
                Languages: [new PracticeFilterOptionResponse(1, "English")],
                Categories: [new PracticeFilterOptionResponse(1, "Food")]
            );



        [Fact]
        public async Task GetQuizzes_SignedInUser_ReturnsOkWithServiceResult()
        {
            var summaries = new List<PracticeQuizSummary> { MakeSummary(1), MakeSummary(2) };
            _practice.GetQuizzesAsync(UserId, null, null, null).Returns(summaries);

            var ok = Assert.IsType<OkObjectResult>(
                await _controller.GetQuizzes(null, null, null));

            Assert.Same(summaries, ok.Value);
        }

        [Fact]
        public async Task GetQuizzes_WithCategoryFilter_PassesFilterToService()
        {
            _practice.GetQuizzesAsync(UserId, 2, null, null)
                .Returns(new List<PracticeQuizSummary> { MakeSummary() });

            await _controller.GetQuizzes(category: 2, language: null, difficulty: null);

            await _practice.Received(1).GetQuizzesAsync(UserId, 2, null, null);
        }

        [Fact]
        public async Task GetQuizzes_WithAllFilters_PassesAllFiltersToService()
        {
            _practice.GetQuizzesAsync(UserId, 1, 2, QuizDifficulty.Hard).Returns([]);

            await _controller.GetQuizzes(category: 1, language: 2, difficulty: QuizDifficulty.Hard);

            await _practice.Received(1).GetQuizzesAsync(UserId, 1, 2, QuizDifficulty.Hard);
        }



        [Fact]
        public async Task GetQuiz_ExistingAccessibleQuiz_ReturnsOkWithQuiz()
        {
            var quiz = MakeQuizResponse();
            _practice.GetQuizAsync(1, UserId).Returns(quiz);

            var ok = Assert.IsType<OkObjectResult>(await _controller.GetQuiz(1));

            Assert.Same(quiz, ok.Value);
        }

        [Fact]
        public async Task GetQuiz_InaccessibleOrMissingQuiz_LetsNotFoundBubbleToMiddleware()
        {
            _practice.GetQuizAsync(99, UserId).ThrowsAsync(new NotFoundException("Quiz not found."));

            await Assert.ThrowsAsync<NotFoundException>(() => _controller.GetQuiz(99));
        }



        [Fact]
        public async Task CheckAnswer_ValidRequest_ReturnsOkWithServiceResult()
        {
            var request = MakeAnswerRequest();
            var response = new PracticeAnswerResponse(IsCorrect: true, CorrectAnswerOptionId: 101);
            _practice.CheckAnswerAsync(request, UserId).Returns(response);

            var ok = Assert.IsType<OkObjectResult>(await _controller.CheckAnswer(request));

            Assert.Same(response, ok.Value);
        }

        [Fact]
        public async Task CheckAnswer_ValidRequest_PassesRequestAndUserIdToService()
        {
            var request = MakeAnswerRequest();
            _practice.CheckAnswerAsync(request, UserId)
                .Returns(new PracticeAnswerResponse(true, 101));

            await _controller.CheckAnswer(request);

            await _practice.Received(1).CheckAnswerAsync(request, UserId);
        }

        [Fact]
        public async Task CheckAnswer_WrongAnswer_ReturnsOkWithIsCorrectFalse()
        {
            var request = new PracticeAnswerRequest(1, 10, 102);
            _practice.CheckAnswerAsync(request, UserId)
                .Returns(new PracticeAnswerResponse(IsCorrect: false, CorrectAnswerOptionId: 101));

            var ok = Assert.IsType<OkObjectResult>(await _controller.CheckAnswer(request));
            var result = Assert.IsType<PracticeAnswerResponse>(ok.Value);

            Assert.False(result.IsCorrect);
            Assert.Equal(101, result.CorrectAnswerOptionId);
        }

        [Fact]
        public async Task CheckAnswer_InaccessibleQuiz_LetsNotFoundBubbleToMiddleware()
        {
            var request = MakeAnswerRequest();
            _practice.CheckAnswerAsync(request, UserId)
                .ThrowsAsync(new NotFoundException("Quiz not found."));

            await Assert.ThrowsAsync<NotFoundException>(() => _controller.CheckAnswer(request));
        }

        [Fact]
        public async Task CheckAnswer_AnswerOptionFromAnotherQuestion_LetsValidationBubbleToMiddleware()
        {
            var request = MakeAnswerRequest();
            _practice.CheckAnswerAsync(request, UserId)
                .ThrowsAsync(new ValidationException("Answer option does not belong to this question."));

            await Assert.ThrowsAsync<ValidationException>(() => _controller.CheckAnswer(request));
        }



        [Fact]
        public async Task GetFilters_ReturnsOkWithServiceResult()
        {
            var filters = MakeFiltersResponse();
            _practice.GetFiltersAsync().Returns(filters);

            var ok = Assert.IsType<OkObjectResult>(await _controller.GetFilters());

            Assert.Same(filters, ok.Value);
        }

        [Fact]
        public async Task GetFilters_CallsServiceWithNoArguments()
        {
            _practice.GetFiltersAsync().Returns(MakeFiltersResponse());

            await _controller.GetFilters();

            await _practice.Received(1).GetFiltersAsync();
        }



        public static TheoryData<string, Func<PracticeController, Task<IActionResult>>> EveryActionThatNeedsAUserId => new()
        {
            { nameof(PracticeController.GetQuizzes), c => c.GetQuizzes(null, null, null) },
            { nameof(PracticeController.GetQuiz), c => c.GetQuiz(1) },
            { nameof(PracticeController.CheckAnswer), c => c.CheckAnswer(MakeAnswerRequest()) },
        };

        [Theory]
        [MemberData(nameof(EveryActionThatNeedsAUserId))]
        public async Task AnyAction_TokenWithoutUserId_ThrowsUnauthorizedAndCallsNoService(
            string action, Func<PracticeController, Task<IActionResult>> call)
        {
            _controller.WithUser(userId: null);

            await Assert.ThrowsAsync<UnauthorizedException>(() => call(_controller));
            Assert.False(_practice.ReceivedCalls().Any(), $"{action} called the service without a user id.");
        }



        [Theory]
        [InlineData(nameof(PracticeController.GetQuizzes), "GET", "api/practice/quizzes")]
        [InlineData(nameof(PracticeController.GetQuiz), "GET", "api/practice/quizzes/{id}")]
        [InlineData(nameof(PracticeController.CheckAnswer), "POST", "api/practice/answer")]
        [InlineData(nameof(PracticeController.GetFilters), "GET", "api/practice/filters")]
        public void RouteAttributes_EachAction_MapToExpectedVerbAndRoute(string action, string verb, string route)
        {
            Assert.Equal((verb, route), ControllerTestHelpers.RouteOf<PracticeController>(action));
        }

        [Theory]
        [InlineData(nameof(PracticeController.GetQuizzes))]
        [InlineData(nameof(PracticeController.GetQuiz))]
        [InlineData(nameof(PracticeController.CheckAnswer))]
        [InlineData(nameof(PracticeController.GetFilters))]
        public void AuthorizeAttributes_EachAction_RequireLogin(string action)
        {
            Assert.True(ControllerTestHelpers.RequiresAuthorization<PracticeController>(action));
        }
    }
}
