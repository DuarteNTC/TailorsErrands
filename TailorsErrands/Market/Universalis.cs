using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace TailorsErrands.Market;

/// <summary>
/// Asks Universalis, where players share what they see on the market boards (https://docs.universalis.app). It is told the numbers of the items and of the world,
/// and nothing about the character or the player.
/// </summary>
public sealed class Universalis : IDisposable
{
    private readonly HttpClient http = new(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(15) };
    private readonly CancellationTokenSource closing = new();

    public Universalis() => this.http.DefaultRequestHeaders.UserAgent.ParseAdd("DalamudPlugin/1.0");

    /// <returns>The answer, empty if it knows none of the items. Throws if it can not be reached.</returns>
    public async Task<string?> AskAsync(uint world, IReadOnlyList<uint> items)
    {
        using var response = await this.http.GetAsync($"https://universalis.app/api/v2/aggregated/{world}/{string.Join(',', items)}", this.closing.Token).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound)
            return "{}"; // that is what it says when nothing of it can be sold, or when it does not know the world
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(this.closing.Token).ConfigureAwait(false);
    }

    public void Dispose()
    {
        this.closing.Cancel();
        this.http.Dispose();
        this.closing.Dispose();
    }
}
