using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace QuattroLingo.Tests.Integration
{
    public class SetFoldersEndToEndTests(QuattroLingoFactory factory) : IClassFixture<QuattroLingoFactory>
    {
        private const string Password = "Password1";

        private record LoginResult(string Token);
        private record FolderResult(int Id, string Name);
        private record SetResult(int Id, string Name, int? FolderId);

        private async Task<HttpClient> LoggedInClientAsync()
        {
            var email = $"{Guid.NewGuid():N}@test.com";
            var client = factory.CreateClient();
            (await client.PostAsJsonAsync("/api/auth/register", new { email, password = Password })).EnsureSuccessStatusCode();

            var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
            login.EnsureSuccessStatusCode();
            var body = await login.Content.ReadFromJsonAsync<LoginResult>();

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.Token);
            return client;
        }

        private static async Task<FolderResult> CreateFolderAsync(HttpClient client, string name)
        {
            var response = await client.PostAsJsonAsync("/api/set-folders", new { name });
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<FolderResult>())!;
        }

        private static async Task<int> CreateSetAsync(HttpClient client, int folderId)
        {
            var response = await client.PostAsJsonAsync("/api/sets", new { name = "Set", folderId });
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<SetResult>())!.Id;
        }

        private static async Task<List<FolderResult>> GetFoldersAsync(HttpClient client) =>
            (await client.GetFromJsonAsync<List<FolderResult>>("/api/set-folders"))!;

        private static async Task<List<SetResult>> GetSetsAsync(HttpClient client) =>
            (await client.GetFromJsonAsync<List<SetResult>>("/api/sets"))!;

        private static async Task<int?> FolderOfSetAsync(HttpClient client, int setId) =>
            (await GetSetsAsync(client)).Single(s => s.Id == setId).FolderId;

        private static void AssertProblem(HttpResponseMessage response, HttpStatusCode status)
        {
            Assert.Equal(status, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        }



        [Fact]
        public async Task GetFolders_ReturnsOnlyOwnFoldersSortedByName()
        {
            var client = await LoggedInClientAsync();
            var other = await LoggedInClientAsync();
            await CreateFolderAsync(client, "Beta");
            await CreateFolderAsync(client, "Alpha");
            await CreateFolderAsync(other, "Gamma");

            var folders = await GetFoldersAsync(client);

            Assert.Equal(["Alpha", "Beta"], folders.Select(f => f.Name));
        }

        [Fact]
        public async Task CreateFolder_ValidName_ReturnsTrimmedFolderAndStoresIt()
        {
            var client = await LoggedInClientAsync();

            var response = await client.PostAsJsonAsync("/api/set-folders", new { name = "  Verbs  " });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var folder = (await response.Content.ReadFromJsonAsync<FolderResult>())!;
            Assert.Equal("Verbs", folder.Name);
            Assert.Equal(folder, (await GetFoldersAsync(client)).Single());
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        [InlineData("basic")]
        [InlineData(" Basic ")]
        public async Task CreateFolder_EmptyOrReservedName_Returns400(string? name)
        {
            var client = await LoggedInClientAsync();

            var response = await client.PostAsJsonAsync("/api/set-folders", new { name });

            AssertProblem(response, HttpStatusCode.BadRequest);
            Assert.Empty(await GetFoldersAsync(client));
        }

        [Fact]
        public async Task CreateFolder_NameOf100Characters_IsAllowedButNot101()
        {
            var client = await LoggedInClientAsync();

            Assert.Equal(HttpStatusCode.OK,
                (await client.PostAsJsonAsync("/api/set-folders", new { name = new string('a', 100) })).StatusCode);
            AssertProblem(
                await client.PostAsJsonAsync("/api/set-folders", new { name = new string('b', 101) }),
                HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task CreateFolder_NameAlreadyUsedInAnotherCase_Returns400()
        {
            var client = await LoggedInClientAsync();
            await CreateFolderAsync(client, "Verbs");

            var response = await client.PostAsJsonAsync("/api/set-folders", new { name = "VERBS" });

            AssertProblem(response, HttpStatusCode.BadRequest);
            Assert.Single(await GetFoldersAsync(client));
        }

        [Fact]
        public async Task CreateFolder_NameUsedByAnotherUser_IsAllowed()
        {
            var other = await LoggedInClientAsync();
            await CreateFolderAsync(other, "Verbs");
            var client = await LoggedInClientAsync();

            var response = await client.PostAsJsonAsync("/api/set-folders", new { name = "Verbs" });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        [Fact]
        public async Task RenameFolder_OwnFolder_ReturnsAndStoresNewName()
        {
            var client = await LoggedInClientAsync();
            var folder = await CreateFolderAsync(client, "Verbs");

            var response = await client.PutAsJsonAsync($"/api/set-folders/{folder.Id}", new { name = " Nouns " });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(new FolderResult(folder.Id, "Nouns"), await response.Content.ReadFromJsonAsync<FolderResult>());
            Assert.Equal("Nouns", (await GetFoldersAsync(client)).Single().Name);
        }

        [Fact]
        public async Task RenameFolder_ToItsOwnNameInAnotherCase_IsAllowed()
        {
            var client = await LoggedInClientAsync();
            var folder = await CreateFolderAsync(client, "Verbs");

            var response = await client.PutAsJsonAsync($"/api/set-folders/{folder.Id}", new { name = "VERBS" });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("VERBS", (await GetFoldersAsync(client)).Single().Name);
        }

        [Fact]
        public async Task RenameFolder_ToAnotherFoldersName_Returns400AndKeepsName()
        {
            var client = await LoggedInClientAsync();
            await CreateFolderAsync(client, "Verbs");
            var nouns = await CreateFolderAsync(client, "Nouns");

            var response = await client.PutAsJsonAsync($"/api/set-folders/{nouns.Id}", new { name = "verbs" });

            AssertProblem(response, HttpStatusCode.BadRequest);
            Assert.Contains(await GetFoldersAsync(client), f => f.Name == "Nouns");
        }

        [Fact]
        public async Task RenameFolder_ReservedName_Returns400()
        {
            var client = await LoggedInClientAsync();
            var folder = await CreateFolderAsync(client, "Verbs");

            var response = await client.PutAsJsonAsync($"/api/set-folders/{folder.Id}", new { name = "Basic" });

            AssertProblem(response, HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task RenameFolder_SomeoneElsesFolder_Returns404EvenWithAnInvalidName()
        {
            var other = await LoggedInClientAsync();
            var theirs = await CreateFolderAsync(other, "Verbs");
            var client = await LoggedInClientAsync();

            AssertProblem(
                await client.PutAsJsonAsync($"/api/set-folders/{theirs.Id}", new { name = "Mine" }),
                HttpStatusCode.NotFound);
            AssertProblem(
                await client.PutAsJsonAsync($"/api/set-folders/{theirs.Id}", new { name = "" }),
                HttpStatusCode.NotFound);
            Assert.Equal("Verbs", (await GetFoldersAsync(other)).Single().Name);
        }

        [Fact]
        public async Task DeleteFolder_OwnFolder_DeletesItAndOnlyItsSets()
        {
            var client = await LoggedInClientAsync();
            var folder = await CreateFolderAsync(client, "Verbs");
            var other = await CreateFolderAsync(client, "Nouns");
            await CreateSetAsync(client, folder.Id);
            var keptSetId = await CreateSetAsync(client, other.Id);

            var response = await client.DeleteAsync($"/api/set-folders/{folder.Id}");

            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            Assert.Equal([other], await GetFoldersAsync(client));
            Assert.Equal([keptSetId], (await GetSetsAsync(client)).Select(s => s.Id));
        }

        [Fact]
        public async Task DeleteFolder_SomeoneElsesFolder_Returns404AndKeepsIt()
        {
            var other = await LoggedInClientAsync();
            var theirs = await CreateFolderAsync(other, "Verbs");
            var client = await LoggedInClientAsync();

            AssertProblem(await client.DeleteAsync($"/api/set-folders/{theirs.Id}"), HttpStatusCode.NotFound);

            Assert.Single(await GetFoldersAsync(other));
        }

        [Fact]
        public async Task MoveSet_ToOwnFolder_UpdatesTheSet()
        {
            var client = await LoggedInClientAsync();
            var from = await CreateFolderAsync(client, "From");
            var to = await CreateFolderAsync(client, "To");
            var setId = await CreateSetAsync(client, from.Id);

            var response = await client.PutAsJsonAsync($"/api/sets/{setId}/folder", new { folderId = to.Id });

            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            Assert.Equal(to.Id, await FolderOfSetAsync(client, setId));
        }

        [Fact]
        public async Task MoveSet_WithoutAFolder_Returns400AndLeavesTheSetInPlace()
        {
            var client = await LoggedInClientAsync();
            var folder = await CreateFolderAsync(client, "Verbs");
            var setId = await CreateSetAsync(client, folder.Id);

            var response = await client.PutAsJsonAsync($"/api/sets/{setId}/folder", new { folderId = (int?)null });

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(folder.Id, await FolderOfSetAsync(client, setId));
        }

        [Fact]
        public async Task MoveSet_SomeoneElsesSet_Returns404AndLeavesItInPlace()
        {
            var other = await LoggedInClientAsync();
            var theirFolder = await CreateFolderAsync(other, "Theirs");
            var theirSet = await CreateSetAsync(other, theirFolder.Id);
            var client = await LoggedInClientAsync();
            var mine = await CreateFolderAsync(client, "Mine");

            var response = await client.PutAsJsonAsync($"/api/sets/{theirSet}/folder", new { folderId = mine.Id });

            AssertProblem(response, HttpStatusCode.NotFound);
            Assert.Equal(theirFolder.Id, await FolderOfSetAsync(other, theirSet));
        }

        [Fact]
        public async Task MoveSet_IntoSomeoneElsesFolder_Returns404AndLeavesTheSetInPlace()
        {
            var other = await LoggedInClientAsync();
            var theirFolder = await CreateFolderAsync(other, "Theirs");
            var client = await LoggedInClientAsync();
            var mine = await CreateFolderAsync(client, "Mine");
            var setId = await CreateSetAsync(client, mine.Id);

            var response = await client.PutAsJsonAsync($"/api/sets/{setId}/folder", new { folderId = theirFolder.Id });

            AssertProblem(response, HttpStatusCode.NotFound);
            Assert.Equal(mine.Id, await FolderOfSetAsync(client, setId));
        }
    }
}
