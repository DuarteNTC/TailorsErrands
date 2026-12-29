using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace TailorsErrands.Looks;

public enum LinkAnswer
{
    Found,

    /// <summary>The site does not let programs in, only browsers.</summary>
    Refused,

    /// <summary>There is no such glamour.</summary>
    Missing,

    /// <summary>No connection, or an answer that is not a glamour.</summary>
    Failed,
}

/// <summary>Asks Eorzea Collection for one glamour, only when the player pastes its link.</summary>
public sealed class LinkReader : IDisposable
{
    // The site turns away programs it does not know, so this asks the way a browser does, as Glamaholic also does.
    // Keep it to one request for each link the player pastes. If the site still says no, the player copies the page.
    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36";

    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly CancellationTokenSource closing = new();

    public LinkReader()
    {
        this.http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        this.http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    public async Task<(LinkAnswer Answer, LookPage? Page)> ReadAsync(LookLink link)
    {
        try
        {
            using var response = await this.http.GetAsync(link.Data, this.closing.Token).ConfigureAwait(false);
            Plugin.Log.Information("Eorzea Collection answered {Status} for glamour {Id}", (int)response.StatusCode, link.Id);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return (LinkAnswer.Missing, null);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized or HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
                return (LinkAnswer.Refused, null);
            if (!response.IsSuccessStatusCode)
                return (LinkAnswer.Failed, null);

            var data = await response.Content.ReadAsStringAsync(this.closing.Token).ConfigureAwait(false);
#if DEBUG
            Plugin.Log.Information("Its data: {Data}", data.Length > 6000 ? data[..6000] : data);
#endif
            var page = EorzeaCollection.ReadData(data);
            return page == null ? (LinkAnswer.Failed, null) : (LinkAnswer.Found, page);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            Plugin.Log.Warning("Could not reach Eorzea Collection: {Reason}", ex.Message);
            return (LinkAnswer.Failed, null);
        }
    }

    public void Dispose()
    {
        this.closing.Cancel();
        this.http.Dispose();
        this.closing.Dispose();
    }
}
