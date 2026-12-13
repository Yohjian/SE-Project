using Microsoft.AspNetCore.Identity;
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
    public class QuizControllerTests
    {
        private const string UserId = "user-1";

        private readonly IQuizService _quizzes = Substitute.For<IQuizService>();
        private readonly UserManager<ApplicationUser> _users;
        private readonly QuizController _controller;

        public QuizControllerTests()
        {
            _users = Substitute.For<UserManager<ApplicationUser>>(
                Substitute.For<IUserStore<ApplicationUser>>(), null, null, null, null, null, null, null, null);
            _users.FindByIdAsync(UserId).Returns(new ApplicationUser { Id = UserId, IsActive = true });

            _controller = new QuizController(_quizzes, _users).WithUser(UserId);
        }

        private static QuizEditorResponse MakeEditor(int id = 7, bool isPublic = false) =>
            new(id, "Lithuanian basics", "Greetings", [], isPublic);

        private static QuestionRequest MakeQuestionRequest() =>
            new("Labas means?", 20, 1000, 0, [new("Hello", true), new("Bye", false)]);

        private static CreateQuizRequest MakeCreateRequest() =>
            new("Lithuanian basics", "Greetings", [MakeQuestionRequest()]);



        [Fact]
        public async Task GetMine_SignedInUser_ReturnsOkWithThatUsersQuizzes()
        {
            var mine = new List<QuizSummary> { new(7, "Lithuanian basics", null, false, "Ona", 1) };
            _quizzes.GetMyQuizzesAsync(UserId).Returns(mine);

            var ok = Assert.IsType<OkObjectResult>(await _controller.GetMine());

            Assert.Same(mine, ok.Value);
        }



        [Fact]
        public async Task GetPublic_AnyUser_ReturnsOkWithPublicQuizzes()
        {
            var publicQuizzes = new List<QuizSummary> { new(8, "Numbers", null, true, "Jonas", 1) };
            _quizzes.GetPublicQuizzesAsync().Returns(publicQuizzes);

            var ok = Assert.IsType<OkObjectResult>(await _controller.GetPublic());

            Assert.Same(publicQuizzes, ok.Value);
        }

        [Fact]
        public async Task GetPublicById_PublicQuiz_ReturnsOkWithQuiz()
        {
            var quiz = MakeEditor(8, isPublic: true);
            _quizzes.GetPublicQuizByIdAsync(8).Returns(quiz);

            var ok = Assert.IsType<OkObjectResult>(await _controller.GetPublicById(8));

            Assert.Same(quiz, ok.Value);
        }

        [Fact]
        public async Task GetPublicById_PrivateOrMissingQuiz_LetsNotFoundBubbleToMiddleware()
        {
            _quizzes.GetPublicQuizByIdAsync(8).ThrowsAsync(new NotFoundException("Quiz not found."));

            await Assert.ThrowsAsync<NotFoundException>(() => _controller.GetPublicById(8));
        }



        [Fact]
        public async Task Get_OwnQuiz_ReturnsOkWithEditorView()
        {
            var quiz = MakeEditor();
            _quizzes.GetByIdAsync(UserId, 7).Returns(quiz);

            var ok = Assert.IsType<OkObjectResult>(await _controller.Get(7));

            Assert.Same(quiz, ok.Value);
        }

        [Fact]
        public async Task Get_SomeoneElsesQuiz_LetsForbiddenBubbleToMiddleware()
        {
            _quizzes.GetByIdAsync(UserId, 7).ThrowsAsync(new ForbiddenException("Not your quiz."));

            await Assert.ThrowsAsync<ForbiddenException>(() => _controller.Get(7));
        }



        [Fact]
        public async Task CopyPublicQuiz_PublicQuiz_ReturnsCreatedAtGetWithNewQuizId()
        {
            var copy = MakeEditor(id: 15);
            _quizzes.CopyPublicQuizAsync(UserId, 8).Returns(copy);

            var created = Assert.IsType<CreatedAtActionResult>(await _controller.CopyPublicQuiz(8));

            Assert.Equal(nameof(QuizController.Get), created.ActionName);
            Assert.Equal(15, created.RouteValues!["id"]);
            Assert.Same(copy, created.Value);
        }



        [Fact]
        public async Task Create_ActiveUser_PassesUserIdAndRequestToService()
        {
            var request = MakeCreateRequest();
            _quizzes.CreateAsync(UserId, request).Returns(MakeEditor());

            await _controller.Create(request);

            await _quizzes.Received(1).CreateAsync(UserId, request);
        }

        [Fact]
        public async Task Create_ActiveUser_ReturnsCreatedAtGetWithNewQuizId()
        {
            var quiz = MakeEditor(id: 21);
            _quizzes.CreateAsync(UserId, Arg.Any<CreateQuizRequest>()).Returns(quiz);

            var created = Assert.IsType<CreatedAtActionResult>(await _controller.Create(MakeCreateRequest()));

            Assert.Equal(nameof(QuizController.Get), created.ActionName);
            Assert.Equal(21, created.RouteValues!["id"]);
            Assert.Same(quiz, created.Value);
        }

        public static TheoryData<string, Func<QuizController, Task<IActionResult>>> EveryActionThatNeedsAUser => new()
        {
            { nameof(QuizController.GetMine), c => c.GetMine() },
            { nameof(QuizController.Get), c => c.Get(7) },
            { nameof(QuizController.CopyPublicQuiz), c => c.CopyPublicQuiz(7) },
            { nameof(QuizController.Create), c => c.Create(MakeCreateRequest()) },
            { nameof(QuizController.Update), c => c.Update(7, new UpdateQuizRequest("T", "D", [])) },
            { nameof(QuizController.UpdateVisibility), c => c.UpdateVisibility(7, new UpdateQuizVisibilityRequest(true)) },
            { nameof(QuizController.Delete), c => c.Delete(7) }
        };

        [Theory]
        [MemberData(nameof(EveryActionThatNeedsAUser))]
        public async Task AnyAction_TokenWithoutUserId_ThrowsUnauthorizedAndCallsNoService(
            string action, Func<QuizController, Task<IActionResult>> call)
        {
            _controller.WithUser(userId: null);

            await Assert.ThrowsAsync<UnauthorizedException>(() => call(_controller));
            Assert.False(_quizzes.ReceivedCalls().Any(), $"{action} called the service without a user id.");
        }

        [Fact]
        public async Task Create_UserNoLongerExists_ReturnsUnauthorizedAndCreatesNothing()
        {
            _users.FindByIdAsync(UserId).Returns((ApplicationUser?)null);

            Assert.IsType<UnauthorizedResult>(await _controller.Create(MakeCreateRequest()));
            await _quizzes.DidNotReceiveWithAnyArgs().CreateAsync(default!, default!);
        }

        [Fact]
        public async Task Create_DeactivatedUser_ReturnsUnauthorizedAndCreatesNothing()
        {
            _users.FindByIdAsync(UserId).Returns(new ApplicationUser { Id = UserId, IsActive = false });

            Assert.IsType<UnauthorizedResult>(await _controller.Create(MakeCreateRequest()));
            await _quizzes.DidNotReceiveWithAnyArgs().CreateAsync(default!, default!);
        }



        [Fact]
        public async Task Update_OwnQuiz_ReturnsOkWithUpdatedQuiz()
        {
            var request = new UpdateQuizRequest("New title", null, [MakeQuestionRequest()]);
            var updated = MakeEditor();
            _quizzes.UpdateAsync(UserId, 7, request).Returns(updated);

            var ok = Assert.IsType<OkObjectResult>(await _controller.Update(7, request));

            Assert.Same(updated, ok.Value);
        }

        [Fact]
        public async Task Update_QuizWithActiveRoom_LetsConflictBubbleToMiddleware()
        {
            _quizzes.UpdateAsync(UserId, 7, Arg.Any<UpdateQuizRequest>())
                .ThrowsAsync(new ConflictException("Quiz is used by an active room."));

            await Assert.ThrowsAsync<ConflictException>(
                () => _controller.Update(7, new UpdateQuizRequest("Title", null, [])));
        }



        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task UpdateVisibility_OwnQuiz_PassesRequestedVisibilityAndReturnsOk(bool isPublic)
        {
            var updated = MakeEditor(isPublic: isPublic);
            _quizzes.UpdateVisibilityAsync(UserId, 7, isPublic).Returns(updated);

            var ok = Assert.IsType<OkObjectResult>(
                await _controller.UpdateVisibility(7, new UpdateQuizVisibilityRequest(isPublic)));

            Assert.Same(updated, ok.Value);
            await _quizzes.Received(1).UpdateVisibilityAsync(UserId, 7, isPublic);
        }



        [Fact]
        public async Task Delete_OwnQuiz_DeletesThroughServiceAndReturnsNoContent()
        {
            Assert.IsType<NoContentResult>(await _controller.Delete(7));

            await _quizzes.Received(1).DeleteAsync(UserId, 7);
        }



        [Fact]
        public async Task CopyPublicQuiz_PrivateOrMissingQuiz_LetsNotFoundBubbleToMiddleware()
        {
            _quizzes.CopyPublicQuizAsync(UserId, 8).ThrowsAsync(new NotFoundException("Quiz not found."));

            await Assert.ThrowsAsync<NotFoundException>(() => _controller.CopyPublicQuiz(8));
        }

        [Fact]
        public async Task Create_InvalidQuiz_LetsValidationBubbleToMiddleware()
        {
            _quizzes.CreateAsync(UserId, Arg.Any<CreateQuizRequest>())
                .ThrowsAsync(new ValidationException("Title is required."));

            await Assert.ThrowsAsync<ValidationException>(() => _controller.Create(MakeCreateRequest()));
        }

        [Fact]
        public async Task UpdateVisibility_SomeoneElsesQuiz_LetsForbiddenBubbleToMiddleware()
        {
            _quizzes.UpdateVisibilityAsync(UserId, 7, true).ThrowsAsync(new ForbiddenException("Not your quiz."));

            await Assert.ThrowsAsync<ForbiddenException>(
                () => _controller.UpdateVisibility(7, new UpdateQuizVisibilityRequest(true)));
        }

        [Fact]
        public async Task Delete_QuizWithActiveRoom_LetsConflictBubbleToMiddleware()
        {
            _quizzes.DeleteAsync(UserId, 7).ThrowsAsync(new ConflictException("Quiz is used by an active room."));

            await Assert.ThrowsAsync<ConflictException>(() => _controller.Delete(7));
        }

        [Theory]
        [InlineData(nameof(QuizController.GetMine), "GET", "api/quizzes/mine")]
        [InlineData(nameof(QuizController.GetPublic), "GET", "api/quizzes/public")]
        [InlineData(nameof(QuizController.GetPublicById), "GET", "api/quizzes/public/{id:int}")]
        [InlineData(nameof(QuizController.Get), "GET", "api/quizzes/{id}")]
        [InlineData(nameof(QuizController.CopyPublicQuiz), "POST", "api/quizzes/{id}/copy")]
        [InlineData(nameof(QuizController.Create), "POST", "api/quizzes")]
        [InlineData(nameof(QuizController.Update), "PUT", "api/quizzes/{id}")]
        [InlineData(nameof(QuizController.UpdateVisibility), "PATCH", "api/quizzes/{id}/visibility")]
        [InlineData(nameof(QuizController.Delete), "DELETE", "api/quizzes/{id}")]
        public void RouteAttributes_EachAction_MapToExpectedVerbAndRoute(string action, string verb, string route)
        {
            Assert.Equal((verb, route), ControllerTestHelpers.RouteOf<QuizController>(action));
        }

        [Theory]
        [InlineData(nameof(QuizController.GetMine))]
        [InlineData(nameof(QuizController.GetPublic))]
        [InlineData(nameof(QuizController.GetPublicById))]
        [InlineData(nameof(QuizController.Get))]
        [InlineData(nameof(QuizController.CopyPublicQuiz))]
        [InlineData(nameof(QuizController.Create))]
        [InlineData(nameof(QuizController.Update))]
        [InlineData(nameof(QuizController.UpdateVisibility))]
        [InlineData(nameof(QuizController.Delete))]
        public void AuthorizeAttributes_EachAction_RequireLogin(string action)
        {
            Assert.True(ControllerTestHelpers.RequiresAuthorization<QuizController>(action));
        }
    }
}
