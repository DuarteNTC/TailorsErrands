using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Utility;
using Lumina.Excel.Sheets;
using TailorsErrands.Looks;
using TailorsErrands.Owned;

namespace TailorsErrands.Windows;

public sealed class MainWindow : Window
{
    private readonly Configuration configuration;
    private readonly LookImporter importer;
    private readonly Dictionary<(PieceKind Kind, uint Id), (string Name, uint Icon)> shown = [];

    private readonly Func<ItemTags> createTags;
    private readonly Func<Belongings?> readBelongings;

    private Task<ItemTags>? tags;
    private Belongings? belongings;
    private long nextReading;
    private bool readingFailed;
    private string input = string.Empty;
    private int selected;
    private long nextClipboardCheck;

    public MainWindow(Configuration configuration, LookImporter importer, Func<ItemTags> createTags, Func<Belongings?> readBelongings)
        : base("Tailor's Errands###TailorsErrandsMain")
    {
        this.configuration = configuration;
        this.importer = importer;
        this.createTags = createTags;
        this.readBelongings = readBelongings;
        this.Size = new Vector2(520, 560);
        this.SizeCondition = ImGuiCond.FirstUseEver;
        this.SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(380, 260),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    // Reading the tags takes a moment, so it happens in the background and only once the window is used.
    public override void OnOpen() => this.tags ??= Task.Run(this.CreateTags);

    public void OpenWith(string text)
    {
        this.IsOpen = true;
        this.importer.Take(text);
    }

    public override void Draw()
    {
        if (this.importer.Collect() is { } look)
        {
            if (look.Link.Length > 0)
                this.configuration.Looks.RemoveAll(known => known.Link == look.Link); // imported again
            this.configuration.Looks.Insert(0, look);
            this.configuration.Save();
            this.selected = 0;
            this.input = string.Empty;
        }

        this.DrawImport();
        ImGui.Separator();
        this.DrawLook();
    }

    private void DrawImport()
    {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var buttons = ImGui.CalcTextSize("Paste").X + ImGui.CalcTextSize("Import").X + (4 * ImGui.GetStyle().FramePadding.X) + (2 * spacing);
        using (ImRaii.Disabled(this.importer.Busy))
        {
            ImGui.SetNextItemWidth(-buttons);
            var entered = ImGui.InputTextWithHint("##link", "Link of a glamour on Eorzea Collection", ref this.input, 512, ImGuiInputTextFlags.EnterReturnsTrue);
            ImGui.SameLine();
            if (ImGui.Button("Paste"))
                this.importer.Take(ImGui.GetClipboardText() ?? string.Empty);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Takes the link you copied, or a whole page copied with Ctrl+A and Ctrl+C.");
            ImGui.SameLine();
            using (ImRaii.Disabled(this.input.Length == 0))
                entered |= ImGui.Button("Import");
            if (entered && this.input.Length > 0)
                this.importer.Take(this.input);
        }

        if (this.importer.Busy)
            ImGui.TextUnformatted("Reading the look...");
        if (this.importer.Message.Length > 0)
        {
            using (ImRaii.PushColor(ImGuiCol.Text, ImGuiColors.DalamudOrange))
                ImGui.TextWrapped(this.importer.Message);
        }

        if (this.importer.WaitsForPage is { } link)
            this.DrawWaiting(link);
    }

    // The clipboard is only read while the player was asked to copy the page.
    private void DrawWaiting(LookLink link)
    {
        ImGui.TextWrapped("You can still get it: open the page, press Ctrl+A and then Ctrl+C. The look shows up here by itself.");
        if (ImGui.Button("Open the page"))
            Util.OpenLink(link.Page);
        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
        {
            this.importer.StopWaiting();
            return;
        }

        if (Environment.TickCount64 < this.nextClipboardCheck)
            return;
        this.nextClipboardCheck = Environment.TickCount64 + 500;
        this.importer.TakePage(ImGui.GetClipboardText() ?? string.Empty);
    }

    private void DrawLook()
    {
        var looks = this.configuration.Looks;
        if (looks.Count == 0)
        {
            ImGui.TextWrapped("Find a look you like on Eorzea Collection, copy its link and press Paste.");
            return;
        }

        this.selected = Math.Clamp(this.selected, 0, looks.Count - 1);
        ImGui.SetNextItemWidth(-1);
        using (var combo = ImRaii.Combo("##looks", TitleOf(looks[this.selected])))
        {
            if (combo)
            {
                for (var i = 0; i < looks.Count; i++)
                {
                    using var id = ImRaii.PushId(i);
                    if (ImGui.Selectable(TitleOf(looks[i]), i == this.selected))
                        this.selected = i;
                }
            }
        }

        var look = looks[this.selected];
        if (look.Link.Length > 0)
        {
            if (ImGui.Button("Open the page##look"))
                Util.OpenLink(look.Link);
            ImGui.SameLine();
        }

        var mayRemove = ImGui.GetIO().KeyCtrl;
        using (ImRaii.Disabled(!mayRemove))
        {
            if (ImGui.Button("Remove"))
            {
                looks.RemoveAt(this.selected);
                this.configuration.Save();
                return;
            }
        }

        if (!mayRemove && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Hold Ctrl to remove this look.");

        this.ReadBelongings();
        this.DrawSummary(look);
        this.DrawPieces(look);
    }

    // Once a second is enough to follow what the player moves around.
    private void ReadBelongings()
    {
        if (this.readingFailed || Environment.TickCount64 < this.nextReading)
            return;
        this.nextReading = Environment.TickCount64 + 1000;
        try
        {
            this.belongings = this.readBelongings();
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Could not read what the player owns");
            this.belongings = null;
            this.readingFailed = true;
        }
    }

    private void DrawSummary(Look look)
    {
        if (this.belongings == null)
        {
            ImGui.TextDisabled(this.readingFailed ? "Could not read what you own. The game may have been updated." : "Log in to see what you already own.");
            return;
        }

        var all = look.Pieces.Count(piece => piece.Kind != PieceKind.Unknown);
        var have = look.Pieces.Count(piece => this.Owned(piece).Having > Having.Missing);
        var ready = look.Pieces.Count(piece => this.Owned(piece).Having == Having.Ready);
        var text = have == all && all > 0 ? "You have every piece" : $"You have {have} of {all} pieces";
        using (ImRaii.PushColor(ImGuiCol.PlotHistogram, new Vector4(0.20f, 0.45f, 0.25f, 1)))
            ImGui.ProgressBar(all == 0 ? 0 : have / (float)all, new Vector2(-1, 0), text);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip($"{ready} can go on a glamour plate right away.");

        if (this.belongings.NotSeen.Count > 0)
        {
            using (ImRaii.PushColor(ImGuiCol.Text, ImGuiColors.DalamudGrey))
                ImGui.TextWrapped($"Not checked yet: {string.Join(", ", this.belongings.NotSeen)}. Open them once and they count from then on.");
        }
    }

    private (Having Having, string Where) Owned(LookPiece piece)
    {
        var unlockItem = this.tags is { IsCompletedSuccessfully: true } tags ? tags.Result.UnlockItem(piece.Kind, piece.Id) : 0;
        return this.belongings!.Of(piece, unlockItem);
    }

    private void DrawPieces(Look look)
    {
        using var table = ImRaii.Table("pieces", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.BordersInnerH);
        if (!table)
            return;

        var iconSize = new Vector2(40 * ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn("##icon", ImGuiTableColumnFlags.WidthFixed, iconSize.X);
        ImGui.TableSetupColumn("##piece", ImGuiTableColumnFlags.WidthStretch);
        foreach (var piece in look.Pieces)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            var (name, icon) = this.Shown(piece);
            if (icon != 0)
                ImGui.Image(Plugin.TextureProvider.GetFromGameIcon(icon).GetWrapOrEmpty().Handle, iconSize);
            else
                ImGui.Dummy(iconSize);

            ImGui.TableNextColumn();
            if (piece.Kind == PieceKind.Unknown)
            {
                using (ImRaii.PushColor(ImGuiCol.Text, ImGuiColors.DalamudOrange))
                    ImGui.TextWrapped($"{name} (not found in the game)");
            }
            else
            {
                ImGui.TextWrapped(name);
            }

            if (this.belongings != null && piece.Kind != PieceKind.Unknown)
                this.DrawOwned(piece);
            this.DrawTagsAndDyes(piece);
        }
    }

    private void DrawOwned(LookPiece piece)
    {
        var (having, where) = this.Owned(piece);
        var (icon, colour) = having switch
        {
            Having.Ready => (FontAwesomeIcon.Check, ImGuiColors.HealerGreen),
            Having.Missing => (FontAwesomeIcon.Times, ImGuiColors.DalamudGrey),
            _ => (FontAwesomeIcon.Check, ImGuiColors.DalamudYellow),
        };
        using var text = ImRaii.PushColor(ImGuiCol.Text, colour);
        using (Plugin.PluginInterface.UiBuilder.IconFontHandle.Push())
            ImGui.TextUnformatted(icon.ToIconString());
        ImGui.SameLine();
        ImGui.TextWrapped(where);
    }

    private void DrawTagsAndDyes(LookPiece piece)
    {
        // Side by side while there is room.
        var first = true;
        var end = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        void Place(float width)
        {
            if (!first && ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X + width <= end)
                ImGui.SameLine();
            first = false;
        }

        if (this.tags is { IsCompletedSuccessfully: true } tags)
        {
            var (onlineStore, name, seasonal) = tags.Result.Of(piece.Kind, piece.Id);
            if (onlineStore)
                DrawTag("Online Store", new Vector4(0.62f, 0.30f, 0.12f, 1), "Sold on the FINAL FANTASY XIV Online Store for real money.");
            if (name != null)
            {
                var when = name.Length > 0 ? $"From an event: {name}." : "From an event.";
                DrawTag(seasonal ? "Seasonal event" : "Special event", new Vector4(0.12f, 0.42f, 0.40f, 1), when);
            }
        }

        foreach (var dye in piece.Dyes)
        {
            if (dye == 0 || !Plugin.DataManager.GetExcelSheet<Stain>().TryGetRow(dye, out var stain))
                continue;

            // The sheet has the colour as 0xRRGGBB.
            var text = stain.Name.ToString();
            var colour = new Vector4(((stain.Color >> 16) & 255) / 255f, ((stain.Color >> 8) & 255) / 255f, (stain.Color & 255) / 255f, 1);
            var size = new Vector2(ImGui.GetTextLineHeight());
            Place(size.X + ImGui.GetStyle().ItemSpacing.X + ImGui.CalcTextSize(text).X);
            using var group = ImRaii.Group();
            var corner = ImGui.GetCursorScreenPos();
            ImGui.GetWindowDrawList().AddRectFilled(corner, corner + size, ImGui.GetColorU32(colour), 3 * ImGuiHelpers.GlobalScale);
            ImGui.Dummy(size);
            ImGui.SameLine();
            ImGui.TextUnformatted(text);
        }

        void DrawTag(string text, Vector4 colour, string tooltip)
        {
            var padding = new Vector2(5 * ImGuiHelpers.GlobalScale, 0);
            var size = ImGui.CalcTextSize(text) + (2 * padding);
            Place(size.X);
            var corner = ImGui.GetCursorScreenPos();
            ImGui.Dummy(size);
            ImGui.GetWindowDrawList().AddRectFilled(corner, corner + size, ImGui.GetColorU32(colour), 4 * ImGuiHelpers.GlobalScale);
            ImGui.GetWindowDrawList().AddText(corner + padding, ImGui.GetColorU32(Vector4.One), text);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(tooltip);
        }

        if (piece.UnknownDyes.Count > 0)
        {
            using (ImRaii.PushColor(ImGuiCol.Text, ImGuiColors.DalamudOrange))
                ImGui.TextWrapped($"Unknown dye: {string.Join(", ", piece.UnknownDyes)}");
        }
    }

    private ItemTags CreateTags()
    {
        try
        {
            return this.createTags();
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Could not read which items come from events and the online store");
            throw;
        }
    }

    /// <summary>Name in the player's language, and the icon.</summary>
    private (string Name, uint Icon) Shown(LookPiece piece)
    {
        if (piece.Kind == PieceKind.Unknown)
            return (piece.Name, 0);
        if (this.shown.TryGetValue((piece.Kind, piece.Id), out var known))
            return known;

        var (name, icon) = piece.Kind switch
        {
            PieceKind.Gear when Plugin.DataManager.GetExcelSheet<Item>().TryGetRow(piece.Id, out var item) => (item.Name.ToString(), (uint)item.Icon),
            PieceKind.Facewear when Plugin.DataManager.GetExcelSheet<Glasses>().TryGetRow(piece.Id, out var glasses) => (glasses.Name.ToString(), (uint)glasses.Icon),
            PieceKind.FashionAccessory when Plugin.DataManager.GetExcelSheet<Ornament>().TryGetRow(piece.Id, out var ornament) => (ornament.Singular.ToString(), (uint)ornament.Icon),
            _ => (piece.Name, 0u),
        };
        return this.shown[(piece.Kind, piece.Id)] = (name.Length > 0 ? name : piece.Name, icon);
    }

    private static string TitleOf(Look look)
    {
        var title = look.Title.Length > 0 ? look.Title : $"Look of {look.Added.ToLocalTime():g}";
        return look.Author.Length > 0 ? $"{title}, by {look.Author}" : title;
    }
}
