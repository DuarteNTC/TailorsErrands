using System;
using System.Threading.Tasks;

namespace TailorsErrands.Looks;

/// <summary>
/// Turns what the player pastes into a look. A link is read from the site. If the site does not answer, it waits for the copied page instead.
/// Everything here runs on the main thread, except reading the site and matching.
/// </summary>
public sealed class LookImporter(LinkReader reader, Func<LookMatcher> createMatcher)
{
    private readonly Lazy<LookMatcher> matcher = new(createMatcher);
    private Task<(LinkAnswer Answer, Look? Look)>? work;
    private LookLink? link;

    public bool Busy => this.work != null;

    /// <summary>The page to copy in the browser, while the importer waits for that.</summary>
    public LookLink? WaitsForPage { get; private set; }

    public string Message { get; private set; } = string.Empty;

    /// <summary>Takes a link, a look as text or a copied page.</summary>
    public void Take(string text)
    {
        if (this.Busy)
            return;

        if (EorzeaCollection.ReadLink(text) is { } newLink)
        {
            this.link = newLink;
            this.WaitsForPage = null;
            this.Message = string.Empty;
            this.work = Task.Run(async () =>
            {
                var (answer, page) = await reader.ReadAsync(newLink).ConfigureAwait(false);
                return (answer, page == null ? null : this.matcher.Value.Match(page, newLink.Page, DateTime.UtcNow));
            });
        }
        else if (this.TakePage(text))
        {
            return;
        }
        else if (LookText.Read(text) is { } page)
        {
            this.Match(page, string.Empty);
        }
        else
        {
            this.Message = "That is neither a link to a glamour on Eorzea Collection nor a look copied from there or from this plugin.";
        }
    }

    /// <summary>Takes a copied page. False if the text is something else.</summary>
    public bool TakePage(string text)
    {
        if (this.Busy || EorzeaCollection.ReadCopiedPage(text) is not { } page)
            return false;

        // The copied page does not say its own address. Keep the link only if it can be the same glamour.
        this.Match(page, this.WaitsForPage is { } waiting && EorzeaCollection.Fits(waiting, page) ? waiting.Page : string.Empty);
        return true;
    }

    public void StopWaiting()
    {
        this.WaitsForPage = null;
        this.Message = string.Empty;
    }

    /// <summary>Call every frame. Returns a look once, when it is ready.</summary>
    public Look? Collect()
    {
        if (this.work is not { IsCompleted: true } done)
            return null;

        this.work = null;
        if (done.IsFaulted)
        {
            Plugin.Log.Error(done.Exception!, "Import failed");
            this.Message = "Something went wrong while reading this look. The details are in /xllog.";
            return null;
        }

        var (answer, look) = done.Result;
        if (look != null)
            return look;

        this.WaitsForPage = this.link;
        this.Message = answer switch
        {
            LinkAnswer.Refused => "Eorzea Collection only lets browsers read this page.",
            LinkAnswer.Missing => "Eorzea Collection did not find this glamour. Check that its page opens.",
            _ => "Eorzea Collection could not be read right now.",
        };
        return null;
    }

    private void Match(LookPage page, string address)
    {
        this.WaitsForPage = null;
        this.Message = string.Empty;
        this.work = Task.Run(() => (LinkAnswer.Found, (Look?)this.matcher.Value.Match(page, address, DateTime.UtcNow)));
    }
}
