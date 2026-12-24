using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DataLayer.EfClasses;
using DataLayer.EfCode;
using Microsoft.Extensions.DependencyInjection;
using PlayOn.Api.Tests.Infrastructure;
using Xunit;

namespace PlayOn.Api.Tests;

public sealed class ResourceApiIntegrationTests : IClassFixture<PlayOnApiFactory>
{
    private readonly PlayOnApiFactory _factory;
    private readonly HttpClient _client;

    public ResourceApiIntegrationTests(PlayOnApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Protected_resource_rejects_anonymous_requests()
    {
        await ResetDatabaseAsync();

        var response = await _client.GetAsync("/resources_api/search_suggestions?q=react");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Protected_resource_rejects_a_principal_without_the_required_role()
    {
        await ResetDatabaseAsync();

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/resources_api/search_suggestions?q=react");
        request.Headers.Add("X-Test-Auth", "true");
        request.Headers.Add("X-Test-Role", "admin");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Search_suggestions_uses_normalized_query_to_read_cached_results()
    {
        await ResetDatabaseAsync(db =>
        {
            db.SearchSuggestions.Add(new SearchSuggestions
            {
                Title = "react",
                Suggestions = ["react hooks", "react testing"]
            });
        });

        using var request = CreateAuthorizedRequest(
            "/resources_api/search_suggestions?q=%20REACT%20");

        var response = await _client.SendAsync(request);
        var suggestions = await response.Content.ReadFromJsonAsync<string[]>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["react hooks", "react testing"], suggestions);
    }

    [Fact]
    public async Task Search_suggestions_rejects_a_blank_query_without_calling_the_external_provider()
    {
        await ResetDatabaseAsync();

        using var request = CreateAuthorizedRequest(
            "/resources_api/search_suggestions?q=%20%20");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Replies_returns_nested_comments_for_a_known_parent_comment()
    {
        await ResetDatabaseAsync(db =>
        {
            var channel = new Channel
            {
                ChId = "channel-1",
                Title = "Test Channel"
            };

            var watchedVideo = new VideoWatched
            {
                VId = "video-1",
                Title = "Test Video",
                Channel = channel
            };

            db.Comments.Add(new Comment
            {
                CId = "parent-comment",
                TextOriginal = "Parent comment",
                TotalReplyCount = 1,
                VideoWatched = watchedVideo,
                NestedComments =
                [
                    new NestedComment
                    {
                        CId = "reply-1",
                        ParentId = "parent-comment",
                        TextOriginal = "First reply",
                        AuthorDisplayName = "Reply Author",
                        PublishedAt = "2026-01-01T00:00:00Z"
                    }
                ]
            });
        });

        using var request = CreateAuthorizedRequest(
            "/resources_api/replies?commentId=parent-comment");

        var response = await _client.SendAsync(request);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(JsonValueKind.Array, body.ValueKind);
        Assert.Equal(1, body.GetArrayLength());
        Assert.Equal("reply-1", body[0].GetProperty("id").GetString());
        Assert.Equal("First reply", body[0].GetProperty("textOriginal").GetString());
        Assert.Equal("parent-comment", body[0].GetProperty("parentId").GetString());
    }

    [Fact]
    public async Task Replies_returns_not_found_when_the_parent_comment_does_not_exist()
    {
        await ResetDatabaseAsync();

        using var request = CreateAuthorizedRequest(
            "/resources_api/replies?commentId=unknown-comment");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Comments_returns_not_found_when_the_video_has_not_been_watched_or_cached()
    {
        await ResetDatabaseAsync();

        using var request = CreateAuthorizedRequest(
            "/resources_api/comments?videoId=unknown-video&pageNum=1");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Live_chat_returns_not_found_when_the_video_has_no_cached_live_chat()
    {
        await ResetDatabaseAsync();

        using var request = CreateAuthorizedRequest(
            "/resources_api/liveChat?videoId=unknown-video&pageNum=1");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Video_categories_reads_existing_categories_from_the_database()
    {
        await ResetDatabaseAsync(db =>
        {
            db.VideoCategories.AddRange(
                new VideoCategory { VCId = "10", Etag = "etag-10", Title = "Science" },
                new VideoCategory { VCId = "20", Etag = "etag-20", Title = "Technology" });
        });

        using var request = CreateAuthorizedRequest(
            "/resources_api/video_categories");

        var response = await _client.SendAsync(request);
        var categories = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(JsonValueKind.Array, categories.ValueKind);
        Assert.Equal(2, categories.GetArrayLength());
        Assert.Equal("10", categories[0].GetProperty("id").GetString());
        Assert.Equal("Science", categories[0].GetProperty("title").GetString());
        Assert.Equal("Technology", categories[1].GetProperty("title").GetString());
    }

    [Fact]
    public async Task Watch_history_returns_an_empty_collection_for_a_user_without_history()
    {
        await ResetDatabaseAsync(db =>
        {
            db.Users.Add(new User { UId = "integration-test-user" });
        });

        using var request = CreateAuthorizedRequest(
            "/resources_api/feed_history");

        var response = await _client.SendAsync(request);
        var history = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(JsonValueKind.Object, history.ValueKind);
        Assert.Empty(history.EnumerateObject());
    }

    private static HttpRequestMessage CreateAuthorizedRequest(string path)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("X-Test-Auth", "true");
        return request;
    }

    private async Task ResetDatabaseAsync(Action<EfCoreContext>? seed = null)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EfCoreContext>();

        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();

        seed?.Invoke(db);
        await db.SaveChangesAsync();
    }
}
