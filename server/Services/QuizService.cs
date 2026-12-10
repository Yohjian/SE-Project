using QuattroLingo.DTOs.Request;
using QuattroLingo.DTOs.Response;
using QuattroLingo.Entities;
using QuattroLingo.Exceptions;
using QuattroLingo.Extensions;
using QuattroLingo.Helpers;
using QuattroLingo.Interfaces.Repositories;
using QuattroLingo.Interfaces.Services;

namespace QuattroLingo.Services
{
    public class QuizService(IQuizRepository quizzes) : IQuizService
    {
        private const string QuizNotFound = "Quiz not found.";
        private const string QuestionNotFound = "Question not found.";
        private const string AnswerOptionNotFound = "Answer option not found.";
        private const string QuizForbidden = "Forbidden.";
        private const string TitleRequired = "Quiz title is required.";
        private const string MinimumAnswers = "A question must have at least 2 answer options.";
        private const string OneCorrectAnswer = "A question must have exactly one correct answer.";
        private const string CannotDeleteAnswer = "A question must have at least 2 answer options.";
        private const string CannotChangeCorrectAnswer = "A question must have exactly one correct answer.";
        private const string QuestionTextRequired = "Question text is required.";
        private const string AnswerTextRequired = "Answer text is required.";
        private static readonly string QuestionTimeRange = $"Question time limit must be between {Limits.TimeLimitMinSeconds} and {Limits.TimeLimitMaxSeconds} seconds.";
        private static readonly string QuestionPointsRange = $"Question points must be between {Limits.PointsMin} and {Limits.PointsMax}.";
        private const string QuizInUse = "This quiz is used by an active room. Edit it after the game has finished.";
        private const string CardNotFound = "Linked card not found.";

        public async Task<List<QuizSummary>> GetMyQuizzesAsync(string userId)
        {
            var items = await quizzes.GetByOwnerIdAsync(userId);
            return items.Select(q => q.ToSummary()).ToList();
        }

        public async Task<QuizEditorResponse> GetByIdAsync(string userId, int quizId)
        {
            var quiz = await quizzes.GetByIdAsync(quizId)
                ?? throw new NotFoundException(QuizNotFound);

            if (quiz.OwnerId != userId)
                throw new ForbiddenException(QuizForbidden);

            return ToResponse(quiz);
        }

        public async Task<QuizEditorResponse> GetPublicQuizByIdAsync(int quizId)
        {
            var quiz = await quizzes.GetByIdAsync(quizId)
                ?? throw new NotFoundException(QuizNotFound);

            if (!quiz.IsPublic)
                throw new NotFoundException(QuizNotFound);

            return ToResponse(quiz);
        }

        public async Task<QuizEditorResponse> CreateAsync(string userId, CreateQuizRequest request)
        {
            ValidateQuiz(request.Title, request.Description, request.Questions);
            await EnsureCardsOwnedAsync(userId, request.Questions.Select(q => q.CardId));

            if (await quizzes.CountByOwnerAsync(userId) >= Limits.QuizzesPerUser)
                throw new ValidationException($"You can have at most {Limits.QuizzesPerUser} quizzes.");

            if (request.Kind == QuizKind.Practice &&
                (!request.LanguageId.HasValue || !request.CategoryId.HasValue))
            {
                throw new ValidationException(
                    "Practice quizzes require a language and category.");
            }

            var quiz = new Quiz
            {
                OwnerId = userId,
                Title = request.Title,
                Description = request.Description,
                Kind = request.Kind,
                LanguageId = request.Kind == QuizKind.Practice
                    ? request.LanguageId
                    : null,
                CategoryId = request.Kind == QuizKind.Practice
                    ? request.CategoryId
                    : null,
                Questions = request.Questions.Select(ToQuestion).ToList()
            };

            await quizzes.AddAsync(quiz);

            return ToResponse(quiz);
        }

        public async Task<QuizEditorResponse> CopyPublicQuizAsync(string userId, int quizId)
        {
            var original = await quizzes.GetByIdAsync(quizId)
                ?? throw new NotFoundException(QuizNotFound);

            if (!original.IsPublic)
                throw new NotFoundException(QuizNotFound);

            if (await quizzes.CountByOwnerAsync(userId) >= Limits.QuizzesPerUser)
                throw new ValidationException($"You can have at most {Limits.QuizzesPerUser} quizzes.");

            int sourceQuizId = original.SourceQuizId ?? original.Id;

            var existingCopies = await quizzes.GetCopiesBySourceAsync(
                userId,
                sourceQuizId);

            if (existingCopies.Count >= 3)
                throw new ValidationException(
                    "You can save the same quiz only 3 times.");

            var sourceQuiz = original;

            if (original.SourceQuizId.HasValue)
            {
                sourceQuiz = await quizzes.GetByIdAsync(sourceQuizId)
                    ?? throw new NotFoundException(QuizNotFound);
            }

            string prefix = existingCopies.Count switch
            {
                0 => "Saved - ",
                1 => "Saved(1) - ",
                2 => "Saved(2) - ",
                _ => throw new ValidationException(
                    "You can save the same quiz only 3 times.")
            };

            string copyTitle = prefix + Truncate(sourceQuiz.Title, Limits.QuizTitleMax - prefix.Length);

            var copy = new Quiz
            {
                OwnerId = userId,
                Title = copyTitle,
                SourceQuizId = sourceQuizId,
                Description = original.Description,
                IsPublic = false,
                Questions = original.Questions.Select(question => new Question
                {
                    Text = question.Text,
                    TimeLimitSeconds = question.TimeLimitSeconds,
                    Points = question.Points,
                    OrderIndex = question.OrderIndex,
                    AnswerOptions = question.AnswerOptions.Select(answer => new AnswerOption
                    {
                        Text = answer.Text,
                        IsCorrect = answer.IsCorrect
                    }).ToList()
                }).ToList()
            };

            await quizzes.AddAsync(copy);

            return ToResponse(copy);
        }
        public async Task<QuizEditorResponse> UpdateAsync(string userId, int quizId, UpdateQuizRequest request)
        {
            var quiz = await quizzes.GetByIdAsync(quizId)
                ?? throw new NotFoundException(QuizNotFound);

            if (quiz.OwnerId != userId)
                throw new ForbiddenException(QuizForbidden);

            await EnsureQuizIsNotInUseAsync(quiz.Id);

            if (request.Questions.Count < 1)
                throw new ValidationException("A quiz must have at least 1 question.");

            ValidateQuiz(request.Title, request.Description, request.Questions);
            await EnsureCardsOwnedAsync(userId, request.Questions.Select(q => q.CardId));

            quiz.Title = request.Title;
            quiz.Description = request.Description;
            quiz.Questions = request.Questions.Select(ToQuestion).ToList();

            await quizzes.UpdateAsync(quiz);

            return ToResponse(quiz);
        }

        public async Task<QuizEditorResponse> UpdateVisibilityAsync(
            string userId,
            int quizId,
            bool isPublic)
        {
            var quiz = await quizzes.GetByIdAsync(quizId)
                ?? throw new NotFoundException(QuizNotFound);

            if (quiz.OwnerId != userId)
                throw new ForbiddenException(QuizForbidden);

            quiz.IsPublic = isPublic;

            await quizzes.UpdateAsync(quiz);

            return ToResponse(quiz);
        }
        public async Task DeleteAsync(string userId, int quizId)
        {
            var quiz = await quizzes.GetByIdAsync(quizId)
                ?? throw new NotFoundException(QuizNotFound);

            if (quiz.OwnerId != userId)
                throw new ForbiddenException(QuizForbidden);

            await EnsureQuizIsNotInUseAsync(quiz.Id);

            await quizzes.DeleteAsync(quiz);
        }

        public async Task<QuestionResponse> AddQuestionAsync(string userId, int quizId, QuestionRequest request)
        {
            var quiz = await quizzes.GetByIdAsync(quizId)
                ?? throw new NotFoundException(QuizNotFound);

            if (quiz.OwnerId != userId)
                throw new ForbiddenException(QuizForbidden);

            await EnsureQuizIsNotInUseAsync(quiz.Id);

            ValidateQuestion(request);
            await EnsureCardsOwnedAsync(userId, [request.CardId]);

            if (await quizzes.CountQuestionsAsync(quizId) >= Limits.QuestionsPerQuiz)
                throw new ValidationException($"A quiz can have at most {Limits.QuestionsPerQuiz} questions.");

            var question = ToQuestion(request);
            question.QuizId = quizId;

            await quizzes.AddQuestionAsync(question);

            return ToQuestionResponse(question);
        }

        public async Task<QuestionResponse> UpdateQuestionAsync(string userId, int questionId, QuestionRequest request)
        {
            var question = await quizzes.GetQuestionByIdAsync(questionId)
                ?? throw new NotFoundException(QuestionNotFound);

            if (question.Quiz?.OwnerId != userId)
                throw new ForbiddenException(QuizForbidden);

            await EnsureQuizIsNotInUseAsync(question.QuizId);

            ValidateQuestion(request);
            await EnsureCardsOwnedAsync(userId, [request.CardId]);

            question.Text = request.Text;
            question.TimeLimitSeconds = request.TimeLimitSeconds;
            question.Points = request.Points;
            question.OrderIndex = request.OrderIndex;
            question.CardId = request.CardId ?? question.CardId;
            question.AnswerOptions = request.AnswerOptions.Select(a => new AnswerOption
            {
                Text = a.Text,
                IsCorrect = a.IsCorrect
            }).ToList();

            await quizzes.SaveChangesAsync();

            return ToQuestionResponse(question);
        }

        public async Task DeleteQuestionAsync(string userId, int questionId)
        {
            var question = await quizzes.GetQuestionByIdAsync(questionId)
                ?? throw new NotFoundException(QuestionNotFound);

            if (question.Quiz?.OwnerId != userId)
                throw new ForbiddenException(QuizForbidden);

            await EnsureQuizIsNotInUseAsync(question.QuizId);

            await quizzes.DeleteQuestionAsync(question);
        }

        public async Task<AnswerOptionResponse> AddAnswerOptionAsync(string userId, int questionId, AnswerOptionRequest request)
        {
            var question = await quizzes.GetQuestionByIdAsync(questionId)
                ?? throw new NotFoundException(QuestionNotFound);

            if (question.Quiz?.OwnerId != userId)
                throw new ForbiddenException(QuizForbidden);

            await EnsureQuizIsNotInUseAsync(question.QuizId);

            if (string.IsNullOrWhiteSpace(request.Text))
                throw new ValidationException(AnswerTextRequired);

            Limits.EnsureMaxLength(request.Text, Limits.AnswerTextMax, "Answer text");
            if (question.AnswerOptions.Count >= Limits.AnswerOptionsMax)
                throw new ValidationException($"A question can have at most {Limits.AnswerOptionsMax} answer options.");

            if (request.IsCorrect && question.AnswerOptions.Any(a => a.IsCorrect))
                throw new ValidationException(CannotChangeCorrectAnswer);

            var answerOption = new AnswerOption
            {
                QuestionId = questionId,
                Text = request.Text,
                IsCorrect = request.IsCorrect
            };

            await quizzes.AddAnswerOptionAsync(answerOption);

            return answerOption.ToAnswerResponse();
        }

        public async Task<AnswerOptionResponse> UpdateAnswerOptionAsync(string userId, int answerOptionId, AnswerOptionRequest request)
        {
            var answerOption = await quizzes.GetAnswerOptionByIdAsync(answerOptionId)
                ?? throw new NotFoundException(AnswerOptionNotFound);

            if (answerOption.Question?.Quiz?.OwnerId != userId)
                throw new ForbiddenException(QuizForbidden);

            var question = answerOption.Question;

            await EnsureQuizIsNotInUseAsync(answerOption.Question.QuizId);

            if (string.IsNullOrWhiteSpace(request.Text))
                throw new ValidationException(AnswerTextRequired);

            Limits.EnsureMaxLength(request.Text, Limits.AnswerTextMax, "Answer text");

            if (request.IsCorrect && !answerOption.IsCorrect && question.AnswerOptions.Any(a => a.IsCorrect))
                throw new ValidationException(CannotChangeCorrectAnswer);

            if (!request.IsCorrect && answerOption.IsCorrect)
                throw new ValidationException(CannotChangeCorrectAnswer);

            answerOption.Text = request.Text;
            answerOption.IsCorrect = request.IsCorrect;

            await quizzes.SaveChangesAsync();

            return answerOption.ToAnswerResponse();
        }

        public async Task DeleteAnswerOptionAsync(string userId, int answerOptionId)
        {
            var answerOption = await quizzes.GetAnswerOptionByIdAsync(answerOptionId)
                ?? throw new NotFoundException(AnswerOptionNotFound);

            if (answerOption.Question?.Quiz?.OwnerId != userId)
                throw new ForbiddenException(QuizForbidden);

            await EnsureQuizIsNotInUseAsync(answerOption.Question.QuizId);

            if (answerOption.Question.AnswerOptions.Count <= 2)
                throw new ValidationException(CannotDeleteAnswer);

            if (answerOption.IsCorrect)
                throw new ValidationException(CannotChangeCorrectAnswer);

            await quizzes.DeleteAnswerOptionAsync(answerOption);
        }

        private static void ValidateQuiz(string title, string? description, List<QuestionRequest> questions)
        {
            if (string.IsNullOrWhiteSpace(title))
                throw new ValidationException(TitleRequired);

            Limits.EnsureMaxLength(title, Limits.QuizTitleMax, "Quiz title");
            Limits.EnsureMaxLength(description, Limits.QuizDescriptionMax, "Quiz description");

            if (questions.Count > Limits.QuestionsPerQuiz)
                throw new ValidationException($"A quiz can have at most {Limits.QuestionsPerQuiz} questions.");

            foreach (var question in questions)
                ValidateQuestion(question);
        }

        private async Task EnsureCardsOwnedAsync(string userId, IEnumerable<int?> cardIds)
        {
            var ids = cardIds.OfType<int>().ToList();

            if (ids.Count > 0 && !await quizzes.OwnsAllCardsAsync(userId, ids))
                throw new ValidationException(CardNotFound);
        }

        private async Task EnsureQuizIsNotInUseAsync(int quizId)
        {
            if (await quizzes.HasActiveRoomAsync(quizId))
                throw new ConflictException(QuizInUse);
        }

        private static void ValidateQuestion(QuestionRequest question)
        {
            if (string.IsNullOrWhiteSpace(question.Text))
                throw new ValidationException(QuestionTextRequired);

            Limits.EnsureMaxLength(question.Text, Limits.QuestionTextMax, "Question text");

            if (question.AnswerOptions.Count < 2)
                throw new ValidationException(MinimumAnswers);

            if (question.AnswerOptions.Count > Limits.AnswerOptionsMax)
                throw new ValidationException($"A question can have at most {Limits.AnswerOptionsMax} answer options.");

            if (question.TimeLimitSeconds < Limits.TimeLimitMinSeconds || question.TimeLimitSeconds > Limits.TimeLimitMaxSeconds)
                throw new ValidationException(QuestionTimeRange);

            if (question.Points < Limits.PointsMin || question.Points > Limits.PointsMax)
                throw new ValidationException(QuestionPointsRange);

            if (question.AnswerOptions.Any(a => string.IsNullOrWhiteSpace(a.Text)))
                throw new ValidationException(AnswerTextRequired);

            foreach (var a in question.AnswerOptions)
                Limits.EnsureMaxLength(a.Text, Limits.AnswerTextMax, "Answer text");

            if (question.AnswerOptions.Count(a => a.IsCorrect) != 1)
                throw new ValidationException(OneCorrectAnswer);
        }

        private static string Truncate(string value, int maxLength)
        {
            if (value.Length <= maxLength)
                return value;

            var cut = char.IsHighSurrogate(value[maxLength - 1]) ? maxLength - 1 : maxLength;
            return value[..cut];
        }

        private static Question ToQuestion(QuestionRequest request)
        {
            return new Question
            {
                Text = request.Text,
                TimeLimitSeconds = request.TimeLimitSeconds,
                Points = request.Points,
                OrderIndex = request.OrderIndex,
                CardId = request.CardId,
                AnswerOptions = request.AnswerOptions.Select(a => new AnswerOption
                {
                    Text = a.Text,
                    IsCorrect = a.IsCorrect
                }).ToList()
            };
        }

        private static QuizEditorResponse ToResponse(Quiz quiz)
        {
            return new QuizEditorResponse(quiz.Id, quiz.Title, quiz.Description, quiz.Questions.OrderBy(q => q.OrderIndex)
                .Select(q => new QuestionResponse(q.Id, q.Text, q.TimeLimitSeconds, q.Points, q.OrderIndex,
                    q.AnswerOptions.Select(a => a.ToAnswerResponse()).ToList(), q.CardId))
                .ToList(), quiz.IsPublic);
        }

        private static QuestionResponse ToQuestionResponse(Question question)
        {
            return new QuestionResponse(question.Id, question.Text, question.TimeLimitSeconds, question.Points, question.OrderIndex,
                question.AnswerOptions.Select(a => a.ToAnswerResponse()).ToList(), question.CardId);
        }

        public async Task<List<QuizSummary>> GetPublicQuizzesAsync()
        {
            var items = await quizzes.GetPublicAsync();

            return items.Select(q => q.ToSummary()).ToList();
        }
    }
}
