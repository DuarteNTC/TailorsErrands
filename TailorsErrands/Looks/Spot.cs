using System.Collections.Generic;
using System.Linq;

namespace TailorsErrands.Looks;

/// <summary>A place on the character, with one for the ring on each hand. The first twelve have the numbers of the slots of a glamour plate.</summary>
public enum Spot
{
    MainHand,
    OffHand,
    Head,
    Body,
    Hands,
    Legs,
    Feet,
    Ears,
    Neck,
    Wrists,
    RightRing,
    LeftRing,
    Facewear,
    FashionAccessory,
}

public static class Spots
{
    /// <summary>
    /// Where each piece goes. Null for what has no place: pieces the game does not know, and a third ring. Rings go where they say. Those saved before
    /// rings had a hand do not say it: then the first one is on the right hand.
    /// </summary>
    public static IEnumerable<(LookPiece Piece, Spot? Spot)> Of(IEnumerable<LookPiece> pieces)
    {
        var all = pieces.ToList();
        var rings = all.Where(piece => piece.Slot == Slot.Ring).ToList();
        var right = rings.Find(ring => !ring.LeftHand) ?? rings.Skip(1).FirstOrDefault();
        var left = rings.Find(ring => ring.LeftHand) ?? rings.Find(ring => ring != right);
        return all.Select(piece => (piece, piece.Slot switch
        {
            Slot.Ring => piece == right ? Spot.RightRing : piece == left ? Spot.LeftRing : null,
            < Slot.Ring => (Spot?)(int)piece.Slot,
            Slot.Facewear => Spot.Facewear,
            Slot.FashionAccessory => Spot.FashionAccessory,
            _ => null,
        }));
    }

    public static Slot SlotOf(Spot spot) => spot switch
    {
        Spot.RightRing or Spot.LeftRing => Slot.Ring,
        Spot.Facewear => Slot.Facewear,
        Spot.FashionAccessory => Slot.FashionAccessory,
        _ => (Slot)(int)spot,
    };

    /// <summary>The number the game gives to a piece of gear that is worn. It still has a place for belts, after the hands.</summary>
    public static int Worn(Spot spot) => spot <= Spot.Hands ? (int)spot : (int)spot + 1;

    public static string NameOf(Spot spot) => spot switch
    {
        Spot.MainHand => "Main hand",
        Spot.OffHand => "Off hand",
        Spot.RightRing => "Right ring",
        Spot.LeftRing => "Left ring",
        Spot.FashionAccessory => "Fashion accessory",
        _ => spot.ToString(),
    };
}
