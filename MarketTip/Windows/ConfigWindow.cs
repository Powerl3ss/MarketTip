using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Utility;
using MarketTip.Core;
using MarketTip.Market;

namespace MarketTip.Windows;

/// <summary>Les réglages de MarketTip : les prix affichés, la valeur de l'inventaire et la fenêtre.</summary>
internal sealed class ConfigWindow(Plugin plugin) : SettingsPanel("MarketTip", Plugin.PluginInterface, plugin.Configuration.Save)
{
    private static readonly Configuration D = new();
    private readonly Plugin plugin = plugin;
    private Configuration Cfg => plugin.Configuration;

    protected override IReadOnlyList<string> Tabs { get; } = new[] { "Prix", "Inventaire", "Apparence" };

    /// <summary>Ouvre la fenêtre sur la valeur de l'inventaire.</summary>
    public void OpenInventory() => OpenAt(1);

    protected override void DrawTab(int index)
    {
        switch (index)
        {
            case 0: Prices(); break;
            case 1: Inventory(); break;
            default: Look(); break;
        }
    }

    // ------------------------------------------------------------------ Prix

    // Couleur des prix mis en valeur dans l'aperçu, proche de celle du jeu.
    private static readonly Vector4 PreviewHighlight = Tip.Amber;
    private static readonly Vector4 PreviewWarning = Tip.Amber;

    // L'objet d'exemple : racheté 40 gils par le marchand.
    private static readonly ItemContext PreviewContext = new() { VendorPrice = 40 };

    // Espace en plus avant le conseil du marchand, comme dans l'infobulle du jeu.
    private static float ParagraphGap => 5f * S;

    private void Prices()
    {
        var lookup = plugin.Lookup;
        // Les vrais noms du monde, du centre de données et de la région quand ils sont connus.
        var world = plugin.Universalis.WorldName(lookup.WorldId);
        var datacenter = Or(plugin.Universalis.DatacenterName(lookup.WorldId), "Centre de données");
        var region = Or(plugin.Universalis.RegionName(lookup.WorldId), "Région");

        var failed = lookup.LastAnswer != null && lookup.LastFailed;
        Group("Infobulles", lookup.LastAnswer == null ? "en attente" : failed ? "Universalis ne répond pas" : "Universalis connecté", failed);
        Toggle("Afficher les prix", "Dans les infobulles des objets. Aussi avec /markettip.", Cfg.Enabled, D.Enabled, v => Cfg.Enabled = v);
        Info("Prix en mémoire", $"{lookup.CachedCount} objets", string.IsNullOrEmpty(world)
            ? "Les prix sont lus une fois un personnage connecté."
            : $"Vus depuis {world}. Ils sont redemandés au bout d'une heure.");

        Group("Chercher moins cher");
        Choice("Ailleurs que sur son monde", $"Le prix sur {Or(world, "le monde du personnage")} est toujours affiché.",
               new[] { "Non", datacenter, region }, (int)Cfg.SearchScope, (int)D.SearchScope, v => Cfg.SearchScope = (Scope)v);

        Group("Afficher aussi");
        Toggle("Dernière vente", "Le prix et l'ancienneté de la dernière vente.", Cfg.ShowLastSale, D.ShowLastSale, v => Cfg.ShowLastSale = v);
        Toggle("Ventes par jour", "Pour savoir si l'objet part vite.", Cfg.ShowDailySales, D.ShowDailySales, v => Cfg.ShowDailySales = v);
        Toggle("Prix moyen", "Le prix moyen des ventes récentes.", Cfg.ShowAveragePrice, D.ShowAveragePrice, v => Cfg.ShowAveragePrice = v);
        Toggle("Les deux qualités", "Le prix normal et le prix HQ, côte à côte.", Cfg.ShowBothQualities, D.ShowBothQualities, v => Cfg.ShowBothQualities = v);

        Group("Aperçu", "faux prix");
        if (Drawing) Preview();
    }

    // ------------------------------------------------------------------ Apparence

    private void Look()
    {
        Group("Prix");
        Choice("En ambre", "La qualité mise en valeur quand « Les deux qualités » est activé, dans l'onglet Prix.", new[] { "Prix normal", "Prix HQ" },
               Cfg.HighlightHq ? 1 : 0, 0, v => Cfg.HighlightHq = v == 1, Cfg.ShowBothQualities);
        Group("Aperçu", "faux prix");
        if (Drawing) Preview();
    }

    private void Preview()
    {
        var segments = TooltipText.Build(PreviewData(), LookupState.Ready, false, Cfg, DateTime.Now, PreviewContext);
        var pad = new Vector2(Gutter, P(12f));
        var lineGap = 3f * S;
        var lines = 1;
        var paragraphs = 0;
        foreach (var segment in segments)
        {
            lines += segment.Text.Split('\n').Length - 1;
            if (segment.Kind != SegmentKind.Paragraph) continue;
            lines++;
            paragraphs++;
        }
        var height = lines * ImGui.GetTextLineHeight() + (lines - 1) * lineGap + paragraphs * ParagraphGap + pad.Y * 2f;
        if (!Block(height, out var min, out _)) return;
        var after = ImGui.GetCursorScreenPos();
        ImGui.SetCursorScreenPos(min + pad);
        ImGui.BeginGroup();
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(0f, lineGap)))
            DrawSegments(segments);
        ImGui.EndGroup();
        ImGui.SetCursorScreenPos(after);
    }

    private static void DrawSegments(List<Segment> segments)
    {
        var lineStart = true;
        foreach (var segment in segments)
        {
            if (segment.Kind == SegmentKind.Paragraph)
            {
                ImGui.Dummy(new Vector2(0f, ParagraphGap - ImGui.GetStyle().ItemSpacing.Y));
                lineStart = true;
                continue;
            }

            var (text, color) = segment.Kind switch
            {
                SegmentKind.Highlight => (segment.Text, PreviewHighlight),
                SegmentKind.Dim => (segment.Text, Tip.Graphite),
                SegmentKind.Warning => (segment.Text, PreviewWarning),
                SegmentKind.CrossWorldIcon => (SeIconChar.CrossWorld.ToIconString(), Tip.Mist),
                SegmentKind.LoadingIcon or SegmentKind.WarningIcon => (string.Empty, Tip.Mist),
                _ => (segment.Text, Tip.Mist),
            };

            var parts = text.Split('\n');
            for (var i = 0; i < parts.Length; i++)
            {
                if (i > 0)
                    lineStart = true;
                if (parts[i].Length == 0)
                    continue;
                if (!lineStart)
                    ImGui.SameLine(0f, 0f);
                ImGui.TextColored(color, parts[i]);
                lineStart = false;
            }
        }
    }

    // De faux prix, avec les vrais noms du monde de référence quand ils sont connus.
    private MarketData PreviewData()
    {
        var worldId = plugin.Lookup.WorldId;
        var world = Or(plugin.Universalis.WorldName(worldId), "Moogle");
        var dc = Or(plugin.Universalis.DatacenterName(worldId), "Chaos");
        var region = Or(plugin.Universalis.RegionName(worldId), "Europe");
        var otherWorld = world == "Cerberus" ? "Omega" : "Cerberus";
        var otherDc = dc == "Light" ? "Chaos" : "Light";
        var regionWorld = otherDc == "Light" ? "Odin" : "Ragnarok";
        var now = DateTime.Now;

        Listing L(long price, string w, string d, double hoursAgo) => new(price, w, d, now.AddHours(-hoursAgo));

        return new MarketData
        {
            World = world,
            Datacenter = dc,
            Region = region,
            Cheapest = new Scopes<Listing>
            {
                World = new() { Nq = L(1_450, world, dc, 2), Hq = L(2_300, world, dc, 2) },
                Datacenter = new() { Nq = L(1_180, otherWorld, dc, 5), Hq = L(1_990, otherWorld, dc, 5) },
                Region = new() { Nq = L(990, regionWorld, otherDc, 1), Hq = L(1_750, regionWorld, otherDc, 1) },
            },
            LastSale = new Scopes<Listing>
            {
                World = new() { Nq = L(1_400, world, dc, 0.4), Hq = L(2_250, world, dc, 100) },
                Datacenter = new() { Nq = L(1_200, otherWorld, dc, 0.1), Hq = L(2_000, otherWorld, dc, 3) },
                Region = new() { Nq = L(1_000, regionWorld, otherDc, 0.05), Hq = L(1_800, regionWorld, otherDc, 7) },
            },
            AveragePrice = new Scopes<double>
            {
                World = new() { Nq = 1_420d, Hq = 2_280d },
                Datacenter = new() { Nq = 1_260d, Hq = 2_060d },
                Region = new() { Nq = 1_150d, Hq = 1_940d },
            },
            DailySales = new Scopes<double>
            {
                World = new() { Nq = 6.5, Hq = 1.2 },
                Datacenter = new() { Nq = 38d, Hq = 9.4 },
                Region = new() { Nq = 145d, Hq = 31d },
            },
        };
    }

    private static string Or(string value, string fallback) => string.IsNullOrEmpty(value) ? fallback : value;

    // ------------------------------------------------------------------ Inventaire

    private const int InventoryRows = 30;

    // Contenu des sacs, relu une fois par seconde.
    private List<OwnedItem> bagItems = new();
    private DateTime lastBagRead = DateTime.MinValue;

    private void Inventory()
    {
        // Aucun réglage ici : rien à compter, à rétablir ni à chercher.
        if (!Drawing) return;
        if ((DateTime.Now - lastBagRead).TotalSeconds > 1)
        {
            bagItems = plugin.Items.ScanBags();
            lastBagRead = DateTime.Now;
        }

        // Chaque objet vendable des sacs, au prix le plus bas sur le monde de référence (à défaut, sa dernière vente).
        var rows = new List<(string Name, int Count, long Unit, long Total)>();
        var pending = 0;
        long total = 0;
        foreach (var item in bagItems)
        {
            if (!plugin.Lookup.TryGetMarketableId(item.ItemId, out var id, out _))
                continue;
            var (data, state) = plugin.Lookup.Get(id);
            if (data == null)
            {
                if (state == LookupState.Loading) pending++;
                continue;
            }
            var price = item.Hq ? data.Cheapest.World.Hq : data.Cheapest.World.Nq;
            if (!price.HasValue) price = item.Hq ? data.LastSale.World.Hq : data.LastSale.World.Nq;
            if (!price.HasValue) continue;
            var value = price.Value.Price * item.Count;
            rows.Add((plugin.Items.Name(id) + (item.Hq ? " " + TooltipText.HqIcon : string.Empty), item.Count, price.Value.Price, value));
            total += value;
        }
        rows.Sort((a, b) => b.Total.CompareTo(a.Total));

        var world = Or(plugin.Universalis.WorldName(plugin.Lookup.WorldId), "le monde du personnage");
        Group("Valeur des sacs", pending > 0 ? $"recherche de {pending} prix…" : "");
        Info($"{rows.Count} objets vendables", TooltipText.Gil(total), $"Valeur estimée au prix le plus bas sur {world}. Tout vendre d'un coup ferait baisser les prix.", Tip.Mist);

        Group("Ce qui vaut le plus");
        if (rows.Count == 0)
        {
            Note("Aucun objet vendable trouvé. Il faut un personnage connecté et un inventaire déjà ouvert.");
            return;
        }
        for (var i = 0; i < Math.Min(rows.Count, InventoryRows); i++)
        {
            var row = rows[i];
            ImGui.PushID(i);
            if (Begin(row.Name, "Le nombre d'exemplaires et le prix le plus bas pour un. À droite, la valeur du tout.", detail: $"x{TooltipText.Number(row.Count)} à {TooltipText.Gil(row.Unit)}"))
            {
                Trail(TooltipText.Gil(row.Total), PreviewHighlight);
                End();
            }
            ImGui.PopID();
        }
        if (rows.Count > InventoryRows)
            Note($"Et {rows.Count - InventoryRows} autres objets de moindre valeur.");
    }
}
