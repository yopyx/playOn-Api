using BFF;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace PlayOn.Api.Tests;

public sealed class DistributedTokenStoreTests
{
    [Fact]
    public async Task Save_and_get_round_trip_preserves_the_complete_token_record()
    {
        var services = new ServiceCollection();
        services.AddDistributedMemoryCache();

        using var provider = services.BuildServiceProvider();
        var cache = provider.GetRequiredService<IDistributedCache>();
        var store = new Models.DistributedTokenStore(cache);
        var tokens = new Models.TokenData(
            AccessToken: "access-token",
            RefreshToken: "refresh-token",
            IdToken: "id-token",
            ExpiresAt: DateTimeOffset.UtcNow.AddMinutes(10),
            LastIntrospectedAt: DateTimeOffset.UtcNow);

        await store.SaveAsync("session-1", tokens);

        var stored = await store.GetAsync("session-1");

        Assert.Equal(tokens, stored);
    }

    [Fact]
    public async Task Remove_deletes_only_the_selected_session_record()
    {
        var services = new ServiceCollection();
        services.AddDistributedMemoryCache();

        using var provider = services.BuildServiceProvider();
        var store = new Models.DistributedTokenStore(
            provider.GetRequiredService<IDistributedCache>());

        var sessionOne = new Models.TokenData(
            "access-1", "refresh-1", "id-1",
            DateTimeOffset.UtcNow.AddMinutes(10), DateTimeOffset.UtcNow);
        var sessionTwo = new Models.TokenData(
            "access-2", "refresh-2", "id-2",
            DateTimeOffset.UtcNow.AddMinutes(10), DateTimeOffset.UtcNow);

        await store.SaveAsync("session-1", sessionOne);
        await store.SaveAsync("session-2", sessionTwo);

        await store.RemoveAsync("session-1");

        Assert.Null(await store.GetAsync("session-1"));
        Assert.Equal(sessionTwo, await store.GetAsync("session-2"));
    }
}
