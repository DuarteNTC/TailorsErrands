using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TailorsErrands.Looks;

namespace TailorsErrands.Pages;

/// <summary>The atelier: which place on the character is chosen, and everything in the game that can be worn there, or the dyes for it.</summary>
/// <param name="createWardrobe">Reads everything there is to wear. It takes a moment, so it runs in the background.</param>
/// <param name="readWorn">What the character wears right now.</param>
/// <param name="save">Saves the looks, for what is not a change of the pieces.</param>
public sealed class AtelierDesk(PieceFacts pieces, Atelier atelier, GarmentSearch search, DyeBox dyes, Func<Wardrobe> createWardrobe, Func<List<WornPiece>> readWorn, Action save)
{
    // In the order of the game.
    public static readonly Spot[] AtLeft = [Spot.MainHand, Spot.Head, Spot.Body, Spot.Hands, Spot.Legs, Spot.Feet, Spot.Facewear];
    public static readonly Spot[] AtRight = [Spot.OffHand, Spot.Ears, Spot.Neck, Spot.Wrists, Spot.RightRing, Spot.LeftRing, Spot.FashionAccessory];

    private Task<Wardrobe>? work;
    private int? channel;

    public Atelier Atelier => atelier;

    public GarmentSearch Search => search;

    public DyeBox Dyes => dyes;

    /// <summary>The pieces of the game could not be read.</summary>
    public bool Failed { get; private set; }

    public Spot Chosen { get; private set; } = Spot.Body;

    /// <summary>The dye that is being chosen, null while it is the piece.</summary>
    public int? Channel => this.channel < this.ChannelsAt(this.Chosen) ? this.channel : this.channel = null;

    public bool IsEmpty => atelier.Look.Pieces.Count == 0;

    /// <summary>Not a copy that looks like the original.</summary>
    public bool IsOwnWork => atelier.CopyOf == null;

    public bool CanStartWithWorn => atelier.Wardrobe != null && pieces.Belongings != null;

    public void Choose(Spot spot, int? channel = null) => (this.Chosen, this.channel) = (spot, channel);

    public int ChannelsAt(Spot spot) => atelier.At(spot) is { } piece ? atelier.ChannelsOf(piece) : 0;

    public void StartWithWorn() => atelier.Copy(readWorn());

    public void Begin()
    {
        atelier.Begin();
        this.channel = null;
    }

    public void Rename(string title) => atelier.Look.Title = title;

    public void Save() => save();

    /// <summary>Call it in every frame while the atelier is open.</summary>
    public void OpenWardrobe()
    {
        if (atelier.Wardrobe != null || this.Failed)
            return;
        this.work ??= Task.Run(createWardrobe);
        if (this.work.IsCompletedSuccessfully)
            atelier.Wardrobe = this.work.Result;
        this.Failed = this.work.IsFaulted;
        if (this.Failed)
            Plugin.Log.Error(this.work.Exception!, "Could not read what there is to wear");
    }

    /// <summary>Who can wear the look as a glamour. Null while nothing is on.</summary>
    public (string Words, bool Nobody)? Who
    {
        get
        {
            var worn = atelier.Wardrobe == null ? [] : atelier.Look.Kept().Select(piece => atelier.Wardrobe.Find(piece.Kind, piece.Id)).OfType<Garment>().Where(garment => garment.Kind == PieceKind.Gear).ToList();
            if (worn.Count == 0)
                return null;
            var jobs = atelier.Wardrobe!.JobsForGlamour(worn);
            return jobs == 0 ? ("No job can hold both weapons", true) : (atelier.Wardrobe.NameOf(jobs), false);
        }
    }

    public string DescriptionOf(Spot spot) => atelier.At(spot) is not { } piece ? Spots.NameOf(spot)
        : $"{Spots.NameOf(spot)}: {pieces.Shown(piece).Name}{(pieces.Fits(piece) ? "" : $"\n{PieceFacts.ForOthers}")}\nCtrl + click to take it off";
}
