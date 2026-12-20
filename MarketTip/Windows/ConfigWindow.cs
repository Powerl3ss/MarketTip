using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Utility;
using MarketTip.Core;

namespace MarketTip.Windows;

/// <summary>Roue flottante et éditeur de la rubrique sélectionnée.</summary>
public sealed partial class ConfigWindow : Window, IDisposable
{
    private enum Page { Home, Inventory, Appearance }

    private static readonly Page[] Sections = { Page.Home, Page.Inventory, Page.Appearance };
    private readonly Powerl3ss.Settings.SettingsDial dial = new(Plugin.PluginInterface.UiBuilder.FontAtlas,
        (FontAwesomeIcon.Coins, "Prix affichés"),
        (FontAwesomeIcon.BoxOpen, "Inventaire"),
        (FontAwesomeIcon.Palette, "Fenêtre"));

    private readonly Plugin plugin;
    private Configuration Cfg => plugin.Configuration;

    private Page page = Page.Home;

    /// <summary>Ouvre la fenêtre sur la valeur de l'inventaire.</summary>
    public void OpenInventory()
    {
        page = Page.Inventory;
        dial.Open(Array.IndexOf(Sections, page));
        IsOpen = true;
    }

    // Styles de fenêtre poussés avant Begin (PreDraw) et retirés après End (PostDraw).
    private IDisposable? windowStyle;
    private IDisposable? windowColors;

    public ConfigWindow(Plugin plugin)
        : base("MarketTip | Réglages###MarketTipSettings",
               ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar |
               ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoCollapse)
    {
        this.plugin = plugin;
        SizeCondition = ImGuiCond.Always;
    }

    // Tailles en pixels "non mis à l'échelle" (Dalamud applique l'échelle de l'interface).
    private const float HeaderHeight = 44f;

    private bool savePending;

    /// <summary>Demande l'enregistrement des réglages : il est fait dès que plus rien n'est en cours de modification.</summary>
    private void SaveSoon() => savePending = true;

    private void FlushSave()
    {
        if (!savePending)
            return;
        savePending = false;
        Cfg.Save();
    }

    public override void OnClose()
    {
        dial.Reset();
        FlushSave();
    }

    public void Dispose()
    {
        FlushSave();
        dial.Dispose();
    }

    // =================================================================== Cadre

    public override void PreDraw()
    {
        Size = new Vector2(Powerl3ss.Settings.SettingsDial.Diameter(S));
        Flags = dial.Prepare(S);
        windowStyle = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero)
                            .Push(ImGuiStyleVar.WindowRounding, 0f)
                            .Push(ImGuiStyleVar.WindowBorderSize, 1f);
        windowColors = ImRaii.PushColor(ImGuiCol.WindowBg, WindowBg with { W = Math.Clamp(Cfg.SettingsOpacity, 0f, 1f) })
                             .Push(ImGuiCol.Border, Tip.Rule);

    }

    public override void PostDraw()
    {
        // Enregistré une fois le geste fini (curseur relâché, couleur choisie, texte validé),
        // et non à chaque image pendant qu'on fait glisser un curseur.
        if (savePending && !ImGui.IsAnyItemActive())
            FlushSave();

        windowColors?.Dispose();
        windowColors = null;
        windowStyle?.Dispose();
        windowStyle = null;
    }

    public override void Draw()
    {
        using var style = ImRaii.PushStyle(ImGuiStyleVar.FrameRounding, 0f)
                                .Push(ImGuiStyleVar.GrabRounding, 0f)
                                .Push(ImGuiStyleVar.PopupRounding, 0f)
                                .Push(ImGuiStyleVar.ScrollbarRounding, 0f)
                                .Push(ImGuiStyleVar.ChildRounding, 0f)
                                .Push(ImGuiStyleVar.FrameBorderSize, 1f)
                                .Push(ImGuiStyleVar.ScrollbarSize, 8f * S)
                                .Push(ImGuiStyleVar.FramePadding, new Vector2(9f, 5f) * S)
                                .Push(ImGuiStyleVar.ItemSpacing, new Vector2(8f, 8f) * S)
                                .Push(ImGuiStyleVar.WindowPadding, new Vector2(10f, 10f) * S);
        using var colors = ImRaii.PushColor(ImGuiCol.Text, TextMain)
                                 .Push(ImGuiCol.TextDisabled, TextDim)
                                 .Push(ImGuiCol.ChildBg, Vector4.Zero)
                                 .Push(ImGuiCol.FrameBg, InputBg)
                                 .Push(ImGuiCol.FrameBgHovered, InputBgHover)
                                 .Push(ImGuiCol.FrameBgActive, InputBgHover)
                                 .Push(ImGuiCol.Border, Tip.Rule)
                                 .Push(ImGuiCol.Button, InputBg)
                                 .Push(ImGuiCol.ButtonHovered, InputBgHover)
                                 .Push(ImGuiCol.ButtonActive, AccentSoft)
                                 .Push(ImGuiCol.Header, AccentSoft)
                                 .Push(ImGuiCol.HeaderHovered, AccentSoft)
                                 .Push(ImGuiCol.HeaderActive, AccentBorder)
                                 .Push(ImGuiCol.CheckMark, Accent)
                                 .Push(ImGuiCol.SliderGrab, TextMain)
                                 .Push(ImGuiCol.SliderGrabActive, White)
                                 .Push(ImGuiCol.PopupBg, Tip.Background)
                                 .Push(ImGuiCol.ScrollbarBg, Vector4.Zero)
                                 .Push(ImGuiCol.ScrollbarGrab, Tip.Mist with { W = 0.14f })
                                 .Push(ImGuiCol.ScrollbarGrabHovered, Tip.Mist with { W = 0.24f })
                                 .Push(ImGuiCol.ScrollbarGrabActive, AccentBorder)
                                 .Push(ImGuiCol.Separator, Line);

        // Le contenu des pages est en Inter fine, comme les HUD ; la roue garde ses propres polices.

        using var interFont = Tip.Fonts.Push(false, ImGui.GetFontSize());

        if (!dial.Draw("MarketTip", Array.IndexOf(Sections, page), S, Accent,
                       i => page = Sections[i], DrawPage))
            IsOpen = false;
    }

    private void DrawPage()
    {
        var pad = PanelGap;
        pageWidth = ImGui.GetContentRegionAvail().X - 2f * pad;

        // Transition : la nouvelle page apparaît en fondu en remontant légèrement.
        var pageBefore = lastPage;
        var appear = PageAppear();
        if (pageBefore != page)
            ImGui.SetScrollY(0);
        using var fade = ImRaii.PushStyle(ImGuiStyleVar.Alpha, Math.Max(0.02f, appear) * ImGui.GetStyle().Alpha);

        ImGui.SetCursorPos(new Vector2(pad, (6f + (1f - appear) * 12f) * S));
        ImGui.BeginGroup();
        switch (page)
        {
            case Page.Home: DrawHomePage(); break;
            case Page.Inventory: DrawInventoryPage(); break;
            case Page.Appearance: DrawAppearancePage(); break;
        }
        // La page s'arrête au bas de son dernier élément, sans marge en plus.
        ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, ImGui.GetItemRectMax().Y));
        ImGui.EndGroup();
    }

}
