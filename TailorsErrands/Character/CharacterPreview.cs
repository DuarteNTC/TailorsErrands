using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Lumina.Excel.Sheets;
using TailorsErrands.Looks;
using Action = System.Action;
using GameCharacter = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;

namespace TailorsErrands.Character;

/// <summary>
/// The player's character in a look, drawn by the game the way it draws the character in its own windows. It makes a copy of the character that only
/// exists on this computer, dresses it, and gives the picture to our window. Nothing is sent to the server and the real character does not change.
/// </summary>
/// <remarks>
/// The game has eight places for such characters. This uses the last one, which only the group portraits at the start and end of a duty use too,
/// so there is no preview in duties. The order of the calls follows the pose preview of Ktisis.
/// </remarks>
public sealed unsafe class CharacterPreview : ICharacterPreview, IDisposable
{
    private const uint Place = 7;
    private const ushort FirstPlace = 240; // of these characters in the list of client objects
    private const uint Ready = 6;
    private const long Farewell = 5_000; // how long the character stays after the player left, in milliseconds

    private static readonly ConditionFlag[] NotDuring =
    [
        ConditionFlag.BoundByDuty, ConditionFlag.BoundByDuty56, ConditionFlag.BoundByDuty95, ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51,
        ConditionFlag.WatchingCutscene, ConditionFlag.WatchingCutscene78, ConditionFlag.LoggingOut,
    ];

    private readonly IFramework framework;
    private readonly IClientState clientState;
    private readonly IObjectTable objects;
    private readonly ICondition condition;
    private readonly IDataManager data;
    private readonly ITextureReadbackProvider readback;
    private readonly IPluginLog log;
    private readonly LookPictures pictures;
    private readonly Func<Look, bool> isSaved;
    private readonly Action save;

    private CharaView* view; // null until it is first needed
    private Texture* held; // the game may replace its texture while ours is still on the way to the screen
    private Look? wanted;
    private Look? seen; // the look the camera was moved for
    private Look? dressed; // what the character wears now, null while there is no character
    private List<LookPiece> worn = []; // the pieces of it, because the player can change them
    private Wearer wearer;
    private bool unfinished;
    private readonly Attention attention = new();
    private long readySince; // the last time that clothes began to load
    private uint frame;
    private int framesReady;
    private int framesWhole; // in a row with the first view of the camera
    private (Vector3 Position, Vector3 Target, float Height, float Rotation)? first; // what the game set for the first view
    private PreviewCamera.View pointed = PreviewCamera.Whole; // where the game's camera is now
    private bool usedBefore;
    private bool failed;
    private bool pictureTaken;
    private Task<(Look Look, string Name)>? picture;

    public CharacterPreview(IFramework framework, IClientState clientState, IObjectTable objects, ICondition condition, IDataManager data,
        ITextureReadbackProvider readback, IPluginLog log, LookPictures pictures, Func<Look, bool> isSaved, Action save)
    {
        this.framework = framework;
        this.clientState = clientState;
        this.objects = objects;
        this.condition = condition;
        this.data = data;
        this.readback = readback;
        this.log = log;
        this.pictures = pictures;
        this.isSaved = isSaved;
        this.save = save;
        framework.Update += this.OnUpdate;
    }

    public string? Problem { get; private set; }

    public PreviewCamera Camera { get; } = new();

    // Clothes take a moment to load.
    private bool HasClothes => this.readySince != 0 && Environment.TickCount64 - this.readySince > 1500;

    public void Dispose()
    {
        this.framework.Update -= this.OnUpdate;
        this.framework.RunOnFrameworkThread(this.Free).Wait(TimeSpan.FromSeconds(5));
    }

    public (ImTextureID Texture, Vector2 End)? Show(Look look, bool unfinished = false)
    {
        this.wanted = look;
        this.unfinished = unfinished;
        this.attention.Ask(Environment.TickCount64);
        // The first frames may still come from before the camera was moved.
        return this.dressed == look && this.framesReady > 2 ? this.FindTexture() : null;
    }

    private (ImTextureID Texture, Vector2 End)? FindTexture()
    {
        if (this.view == null || this.view->State != Ready)
            return null;
        var texture = RenderTargetManager.Instance()->GetCharaViewTexture(Place);
        if (texture == null || texture->D3D11ShaderResourceView == null || texture->AllocatedWidth == 0 || texture->AllocatedHeight == 0)
            return null;

        if (texture != this.held)
        {
            texture->IncRef();
            this.LetGoOfTexture();
            this.held = texture;
        }

        // The picture may only fill a part of the texture.
        var end = new Vector2((float)texture->ActualWidth / texture->AllocatedWidth, (float)texture->ActualHeight / texture->AllocatedHeight);
        return (new ImTextureID((nint)texture->D3D11ShaderResourceView), end);
    }

    private void OnUpdate(IFramework sender)
    {
        try
        {
            this.CollectPicture();
#if DEBUG
            this.NoticeStandstill();
#endif
            this.attention.Pass();
            var look = this.attention.IsThere(Environment.TickCount64) ? this.wanted : null;
            if (look != this.seen)
                this.Camera.Restart();
            this.seen = look;
            var isSeen = look != null;
            if (look == null && this.MayComeBack())
                look = this.dressed;
            this.Problem = look == null ? null : this.FindProblem();
            if (look == null || this.Problem != null || (this.dressed != null && this.dressed != look))
                this.Stop();
            if (look == null || this.Problem != null)
                return;
            if (this.dressed == null)
                this.Start(look);
            if (this.dressed == null)
                return;

            this.view->Render(this.frame++);
            if (this.view->State != Ready)
                return;
            if (this.framesReady++ == 0)
                this.readySince = Environment.TickCount64;
            if (!this.worn.SequenceEqual(look.Kept()) && this.picture == null)
                this.Change(look);
            if (this.picture == null) // or it would show a movement
                this.PointCamera((float)sender.UpdateDelta.TotalSeconds);
            // The picture on the card shows the whole character from the front. The screen is a little behind the camera.
            this.framesWhole = this.pointed == PreviewCamera.Whole ? this.framesWhole + 1 : 0;
            if (!this.pictureTaken && this.picture == null && this.HasClothes && this.framesWhole > 5 && this.worn.Count > 0 && !(isSeen && this.unfinished))
                this.TakePicture(look);
#if DEBUG
            this.Compare();
#endif
        }
        catch (Exception ex)
        {
            this.log.Error(ex, "Could not show the character");
            this.failed = true;
        }
    }

    // The character stays for a moment after the player left, so that they see it at once if they come back. If there is no picture yet, it is taken now that nobody sees
    // the camera go back.
    private bool MayComeBack() => this.dressed != null && this.attention.WasThere(Environment.TickCount64, Farewell) && this.isSaved(this.dressed) && this.dressed.Kept().Any();

    private void PointCamera(float seconds)
    {
        var camera = this.view->Camera;
        var character = this.view->GetCharacter();
        if (camera == null || camera->RenderCamera == null || character == null)
            return;
        if (this.first is not { } first)
        {
            this.first = first = (camera->Position, camera->LookAtVector, camera->RenderCamera->OrthoHeight, character->Rotation);
#if DEBUG
            this.log.Information("The first view of the character: {View}", first);
#endif
        }

        this.Camera.Follow(seconds);
        var now = this.Camera.Now;
        if (now == this.pointed)
            return;

        // This camera knows no perspective: it comes closer by seeing less. To look at another place, the game's own windows move the character. Here the
        // camera moves, so that hair and clothes stay still.
        var middle = new Vector3(now.Middle * first.Height, 0);
        camera->Position = first.Position + middle;
        camera->LookAtVector = first.Target + middle;
        camera->IsTransformChanged = true;
        camera->RenderCamera->OrthoHeight = first.Height * now.Height;
        character->SetRotation(first.Rotation + now.Angle);
        this.pointed = now;
    }

    private string? FindProblem()
    {
        if (this.failed)
            return "Could not show your character. The game may have been updated.";
        if (!this.clientState.IsLoggedIn || this.objects.LocalPlayer == null)
            return "Log in to see your character in this look.";
        if (this.clientState.IsGPosing || this.condition.AsReadOnlySet().Overlaps(NotDuring))
            return "Your character shows up here outside of duties, cutscenes and group pose.";
        return null;
    }

    private void Start(Look look)
    {
        var player = (GameCharacter*)(this.objects.LocalPlayer?.Address ?? 0);
        if (player == null || player->DrawObject == null)
            return;
        if (!this.usedBefore && ClientObjectManager.Instance()->GetObjectByIndex((ushort)(FirstPlace + Place)) != null)
        {
            this.Problem = "The game or another plugin is showing a character in this place right now.";
            return;
        }

        if (this.view == null)
        {
            this.view = (CharaView*)NativeMemory.AlignedAlloc((nuint)sizeof(CharaView), 16);
            NativeMemory.Clear(this.view, (nuint)sizeof(CharaView));
            this.view->Ctor();
        }

        CharaViewModelData model = default;
        model.CopyFromCharacter(player);
        this.wearer = new Wearer(model.CustomizeData.Race, model.CustomizeData.Sex);
        this.worn = look.Kept().ToList();
        var outfit = Outfit.Of(this.worn, this.data.GetExcelSheet<Item>(), this.wearer);
        for (var i = 0; i < outfit.Gear.Length; i++)
            model.EquipmentModelIds[i].Value = outfit.Gear[i];
        for (var i = 0; i < outfit.Weapons.Length; i++)
            model.WeaponModelIds[i].Value = outfit.Weapons[i];
        model.GlassesIds[0] = outfit.Glasses;
        model.GlassesIds[1] = 0;
        model.HeadgearHidden = false;
        model.WeaponHidden = false; // also without one, or a weapon that is put on later would stay hidden
        model.VisorClosed = false;

        this.usedBefore = true;
        this.view->Initialize(null, Place, 0);
        this.view->SetModelData(&model);
        this.dressed = look;
        this.readySince = 0;
        this.framesReady = this.framesWhole = 0;
        this.first = null;
        this.pointed = PreviewCamera.Whole;
        this.pictureTaken = false;
    }

    /// <summary>Changes the clothes of the character that is there already, the way the game's window for glamour plates does it.</summary>
    private void Change(Look look)
    {
        this.worn = look.Kept().ToList();
        this.view->UnequipGear(false, true); // everything off, and what the character wears has changed
        ushort glasses = 0;
        foreach (var (piece, spot) in Spots.Of(this.worn))
        {
            if (piece.Kind == PieceKind.Facewear)
                glasses = (ushort)piece.Id;
            else if (piece.Kind == PieceKind.Gear && spot is { } there)
                this.view->SetItemSlotData((byte)Spots.Worn(there), piece.Id, (byte)piece.Dyes.ElementAtOrDefault(0), (byte)piece.Dyes.ElementAtOrDefault(1), 0, true);
        }

        var character = this.view->GetCharacter();
        if (character != null)
        {
            character->DrawData.SetGlasses(0, glasses);
            character->DrawData.SetGlasses(1, 0);
        }

        this.readySince = Environment.TickCount64;
        this.pictureTaken = false;
#if DEBUG
        this.compareAt = this.readySince + 1500;
#endif
    }

#if DEBUG
    private long compareAt;
    private long lastUpdate;
    private TimeSpan lastPause;

    /// <summary>Writes to the log when the whole game stood still while there was a character, and how much of that was the garbage collection.</summary>
    private void NoticeStandstill()
    {
        var (now, pause) = (Environment.TickCount64, GC.GetTotalPauseDuration());
        if (this.dressed != null && this.lastUpdate != 0 && now - this.lastUpdate > 400)
            this.log.Information("The game stood still for {Time} ms, {Garbage:F0} ms of it for garbage collection", now - this.lastUpdate, (pause - this.lastPause).TotalMilliseconds);
        (this.lastUpdate, this.lastPause) = (now, pause);
    }

    /// <summary>Writes to the log whether the character wears what it should after a change.</summary>
    private void Compare()
    {
        if (this.compareAt == 0 || Environment.TickCount64 < this.compareAt)
            return;
        this.compareAt = 0;
        var character = this.view->GetCharacter();
        if (character == null)
            return;
        var expected = Outfit.Of(this.worn, this.data.GetExcelSheet<Item>(), this.wearer);
        var wrong = new List<string>();
        for (var i = 0; i < expected.Gear.Length; i++)
        {
            if (character->DrawData.EquipmentModelIds[i].Value != expected.Gear[i])
                wrong.Add($"{(Spot)(i + 2)} {character->DrawData.EquipmentModelIds[i].Value:X} instead of {expected.Gear[i]:X}");
        }

        for (var i = 0; i < 2; i++)
        {
            // Without a weapon the game gives the character a sword that nobody sees.
            var (weapon, wanted) = (character->DrawData.WeaponData[i], expected.Weapons[i]);
            var isSeen = weapon.ModelId.Value != 0 && (weapon.State & 0b1010) == 0;
            if (isSeen != (wanted != 0) || (isSeen && weapon.ModelId.Value != wanted))
                wrong.Add($"{(Spot)i} {weapon.ModelId.Value:X} with state {weapon.State:X} instead of {wanted:X}");
        }

        if (character->DrawData.GlassesIds[0] != expected.Glasses)
            wrong.Add($"facewear {character->DrawData.GlassesIds[0]} instead of {expected.Glasses}");
        this.log.Information("The character changed into {Count} pieces: {Result}. Still copying {Copied}, still loading {Loaded}", this.worn.Count,
            wrong.Count == 0 ? "all as expected" : string.Join(", ", wrong), this.view->CharacterDataCopied, this.view->CharacterLoaded);
    }
#endif

    private void Stop()
    {
        if (this.dressed == null)
            return;
        this.dressed = null;
        this.view->Release();
    }

    private void Free()
    {
        this.Stop();
        this.LetGoOfTexture();
        if (this.view == null)
            return;
        this.view->Dtor(0);
        NativeMemory.AlignedFree(this.view);
        this.view = null;
    }

    private void LetGoOfTexture()
    {
        if (this.held != null)
            this.held->DecRef();
        this.held = null;
    }

    private void TakePicture(Look look)
    {
        this.pictureTaken = true;
        if (this.FindTexture() is not { } shown)
            return;
        var png = this.readback.GetSupportedImageEncoderInfos().FirstOrDefault(codec => codec.Extensions.Contains(".png", StringComparer.OrdinalIgnoreCase));
        if (png == null)
            return;
        IDalamudTextureWrap texture = new GameTexture(shown.Texture, (int)this.held->AllocatedWidth, (int)this.held->AllocatedHeight);
        this.picture = this.pictures.SaveAsync(look, texture.CreateWrapSharingLowLevelResource(), png.ContainerGuid, this.readback);
    }

    // The settings are only touched on the main thread.
    private void CollectPicture()
    {
        if (this.picture is not { IsCompleted: true } done)
            return;
        this.picture = null;
        if (!done.IsCompletedSuccessfully)
        {
            this.log.Warning(done.Exception, "Could not save the picture of a look");
            return;
        }

        var (look, name) = done.Result;
        if (!this.isSaved(look))
        {
            this.pictures.Delete(name); // the player removed the look in the meantime
            return;
        }

        this.pictures.Delete(look.Picture);
        look.Picture = name;
        this.save();
    }

    /// <summary>A texture that belongs to the game.</summary>
    private sealed class GameTexture(ImTextureID handle, int width, int height) : IDalamudTextureWrap
    {
        public ImTextureID Handle => handle;

        public int Width => width;

        public int Height => height;

        public void Dispose()
        {
        }
    }
}
