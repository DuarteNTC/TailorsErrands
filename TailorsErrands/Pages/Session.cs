using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Dalamud.Utility;
using TailorsErrands.Character;
using TailorsErrands.Looks;
using TailorsErrands.Owned;

namespace TailorsErrands.Pages;

public enum NoticeKind
{
    /// <summary>There is no look yet.</summary>
    Welcome,

    /// <summary>A look is on its way.</summary>
    Busy,

    /// <summary>The player has to copy the page of a look.</summary>
    Page,

    /// <summary>Something went wrong.</summary>
    Message,
}

/// <summary>What the player has to know or to decide before anything else.</summary>
/// <param name="First">The words on the button that matters. Empty for none.</param>
/// <param name="Second">The words on the other one. Empty for none.</param>
public sealed record Notice(NoticeKind Kind, string Words, string First, string Second);

/// <summary>A place where things of the player are, and how well it is known.</summary>
/// <param name="Storage">Null for what the character has with them.</param>
public readonly record struct Store(Storage? Storage, string Title, Freshness Freshness, string Words);

/// <summary>What is open in the window, and what the player changes there. The designs only draw it.</summary>
public sealed class Session
{
    public const string Site = "https://ffxiv.eorzeacollection.com/glamours";

    private readonly LookImporter importer;
    private readonly LookPictures pictures;
    private readonly IPlayer player;
    private long nextReading;
    private long nextClipboardCheck;
    private bool readingFailed;

    public Session(Configuration configuration, LookImporter importer, PieceFacts pieces, ErrandPlan plan, WayTrail trail, RunDesk runs, PlateDesk plates, LookPictures pictures, IPlayer player,
        Func<Wardrobe> createWardrobe, EnglishNames names)
    {
        (this.Configuration, this.importer, this.Pieces, this.Plan, this.Trail, this.Runs, this.Plates, this.pictures, this.player) = (configuration, importer, pieces, plan, trail, runs, plates, pictures, player);
        this.Words = new LookWords(pieces);
        this.Export = new ExportDesk(names.OfDye);
        this.Atelier = new AtelierDesk(pieces, new Atelier(names.Of), new GarmentSearch(pieces), new DyeBox(), createWardrobe, player.Worn, configuration.Save);
        this.Atelier.Atelier.Changed += this.OnAtelierChanged;
    }

    public Configuration Configuration { get; }

    public PieceFacts Pieces { get; }

    public LookWords Words { get; }

    public ErrandPlan Plan { get; }

    public WayTrail Trail { get; }

    public RunDesk Runs { get; }

    public PlateDesk Plates { get; }

    public ExportDesk Export { get; }

    public AtelierDesk Atelier { get; }

    /// <summary>Newest first.</summary>
    public List<Look> Looks => this.Configuration.Looks;

    /// <summary>The look with its page open, null while all of them are shown.</summary>
    public Look? Open { get; set; }

    /// <summary>The look the player is asked about before it is removed, or null.</summary>
    public Look? Removing { get; set; }

    public bool InAtelier { get; set; }

    /// <summary>The page about where the player's things are is in front of the others.</summary>
    public bool ShowStores { get; set; }

    /// <summary>The link in the line for it.</summary>
    public string Link { get; set; } = string.Empty;

    public bool IsImporting => this.importer.Busy;

    /// <summary>Whether everything the player has is known, in a few words.</summary>
    public State SyncState => this.Pieces.Belongings switch
    {
        null when this.readingFailed => new State(new Sign(Mark.Missing), "Could not read what you own. The game may have been updated.", Tone.Warning),
        null => new State(new Sign(Mark.Wait), "Log in to see what you already own.", Tone.Soft),
        { } known when known.Sources.All(source => source.Freshness == Freshness.Current) => new State(new Sign(Mark.Good), known.SyncState, Tone.Good),
        { } known => new State(new Sign(Mark.Old), known.SyncState, Tone.Plain),
    };

    public IEnumerable<Store> Stores
    {
        get
        {
            yield return new Store(null, "Inventory, armoury chest and what you wear", Freshness.Current, "Always up to date");
            foreach (var source in this.Pieces.Belongings?.Sources ?? [])
            {
                var read = source.Read is { } time ? $"Read {time.ToLocalTime().ToString("MMM d, HH:mm", CultureInfo.InvariantCulture)}" : "Read before";
                yield return new Store(source.Storage, source.Title, source.Freshness, source.Freshness switch
                {
                    Freshness.Current => $"Up to date, {source.Items} different items",
                    Freshness.Earlier => $"{read}. {source.HowTo}",
                    _ => $"Never read. {source.HowTo}",
                });
            }
        }
    }

    /// <summary>What to say in front of the page, or null.</summary>
    public Notice? Notice
        => this.importer.Busy ? new Notice(NoticeKind.Busy, "Reading the look...", string.Empty, string.Empty)
            : this.importer.WaitsForPage != null ? new Notice(NoticeKind.Page, $"{this.importer.Message} You can still get it: open the page, press Ctrl+A and then Ctrl+C. The look shows up here by itself.", "Open the page", "Cancel")
            : this.importer.Message.Length > 0 ? new Notice(NoticeKind.Message, this.importer.Message, "OK", string.Empty)
            : this.Looks.Count == 0 && !this.ShowStores && !this.InAtelier
                ? new Notice(NoticeKind.Welcome, "Find a look you like on Eorzea Collection, copy its link and press Paste. Or make one of your own.", "Open Eorzea Collection", "Make my own")
            : null;

    /// <summary>The player pressed the first button.</summary>
    public void Accept(Notice notice)
    {
        if (notice.Kind == NoticeKind.Page)
            Util.OpenLink(this.importer.WaitsForPage!.Value.Page);
        else if (notice.Kind == NoticeKind.Welcome)
            Util.OpenLink(Site);
        else
            this.importer.StopWaiting();
    }

    /// <summary>The player pressed the second one.</summary>
    public void Decline(Notice notice)
    {
        if (notice.Kind == NoticeKind.Welcome)
            this.InAtelier = true;
        else
            this.importer.StopWaiting();
    }

    /// <summary>Call it in every frame in which something is drawn, before that.</summary>
    public void Update()
    {
        if (this.importer.Collect() is { } look)
        {
            foreach (var known in this.Looks.Where(known => look.Link.Length > 0 && known.Link == look.Link).ToList())
            {
                look.RemoveLike(known); // imported again
                this.Drop(known);
            }

            this.Looks.Insert(0, look);
            this.Configuration.Save();
            this.Open = look;
            this.ShowStores = this.InAtelier = false;
            this.Link = string.Empty;
        }

        this.ReadBelongings();
        this.ShowStores &= this.Pieces.Belongings != null;

        // The clipboard is only read while the player was asked to copy the page.
        if (this.importer.WaitsForPage == null || Environment.TickCount64 < this.nextClipboardCheck)
            return;
        this.nextClipboardCheck = Environment.TickCount64 + 500;
        this.importer.TakePage(ImGui.GetClipboardText() ?? string.Empty);
    }

    /// <summary>A link, or a look as text, or a whole page.</summary>
    public void Import(string text) => this.importer.Take(text);

    public void Paste() => this.Import(ImGui.GetClipboardText() ?? string.Empty);

    /// <summary>To all looks.</summary>
    public void GoHome()
    {
        this.InAtelier = this.ShowStores = false;
        this.Open = null;
    }

    public void GoToAtelier()
    {
        this.InAtelier = true;
        this.ShowStores = false;
    }

    /// <summary>Goes on with a look in the atelier, or with a copy if it is from somebody else.</summary>
    public void Edit(Look look)
    {
        this.Atelier.Atelier.Open(look);
        this.InAtelier = true;
        this.Open = null;
    }

    /// <summary>From the atelier to the page of the look that was made there.</summary>
    public void LeaveAtelier(bool export = false)
    {
        this.InAtelier = false;
        this.Open = this.Atelier.Atelier.CopyOf ?? this.Atelier.Atelier.Look;
        if (export)
            this.Export.Open(this.Atelier.Atelier.Look);
    }

    /// <summary>Why a look has to stay for now. Empty if nothing is in the way.</summary>
    public string NeededFor(Look look)
        => this.Runs.IsOpen(look) && this.Runs.IsWorking ? "The plugin is running an errand for this look. Stop it first."
            : this.Plates.IsOpen(look) && this.Plates.IsBusy ? "This look is being put on a glamour plate. Finish that first."
            : string.Empty;

    public void Remove(Look look)
    {
        if (this.NeededFor(look).Length > 0)
            return;
        if (this.Runs.IsOpen(look))
            this.Runs.Close();
        if (this.Plates.IsOpen(look))
            this.Plates.Close();
        this.Drop(look);
        if (this.Open == look)
            this.Open = null;
        this.Configuration.Save();
    }

    /// <summary>Reads everything the player has again, and shows what still has to be opened.</summary>
    public void Sync()
    {
        if (this.Pieces.Belongings is not { } belongings)
            return;
        this.ShowStores = true;
        this.nextReading = 0;
        if (belongings.Sources.Any(source => source is { Storage: Storage.Saddlebag, Freshness: not Freshness.Current }))
            this.player.OpenSaddlebag();
    }

    internal void ReadAgain() => this.nextReading = 0;

    private void Drop(Look look)
    {
        this.Looks.Remove(look);
        this.pictures.Delete(look.Picture);
        if (this.Atelier.Atelier.Look == look)
            this.Atelier.Atelier.Begin();
    }

    // A look belongs to the catalog from its first piece on.
    private void OnAtelierChanged(Look look)
    {
        if (look.Pieces.Count == 0)
            this.Looks.Remove(look);
        else if (!this.Looks.Contains(look))
            this.Looks.Insert(0, look);
        this.pictures.Delete(look.Picture); // the next one is taken once the player is done
        look.Picture = string.Empty;
        this.Configuration.Save();
    }

    // Once a second is enough to follow what the player moves around.
    private void ReadBelongings()
    {
        if (this.readingFailed || Environment.TickCount64 < this.nextReading)
            return;
        this.nextReading = Environment.TickCount64 + 1000;
        try
        {
            this.Pieces.Belongings = this.player.Read();
            this.Pieces.Wearer = this.player.Wearer();
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Could not read what the player owns");
            this.Pieces.Belongings = null;
            this.readingFailed = true;
        }
    }
}
