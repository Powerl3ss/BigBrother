using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using static BigBrother.Ui;

namespace BigBrother;

/// <summary>
/// Les joueurs qui ciblent le personnage, au même style que les HUD de DailyToDo et Pomme : un en-tête qui sert de
/// poignée, puis un panneau avec une ligne par joueur. Un clic sur une ligne cible ce joueur. La hauteur suit le
/// contenu, la largeur se règle avec la poignée en bas à droite.
/// </summary>
internal sealed class HudWindow : Window, IDisposable
{
    private const ImGuiWindowFlags BaseFlags =
        ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoCollapse |
        ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse |
        ImGuiWindowFlags.NoFocusOnAppearing;

    private const float MinWidth = 200f;
    private const float MaxWidth = 520f;

    private readonly Plugin plugin;
    private Configuration Cfg => plugin.Config;
    private Vector4 Accent => Cfg.AccentColor with { W = 1f };

    private IFontHandle? font;
    private float fontPx;
    private IDisposable? windowStyle;
    private IDisposable? windowColors;

    private float measured; // hauteur du contenu à l'image précédente, sans l'échelle de l'interface
    private float panelBottom; // bas du panneau à l'image précédente, pour dessiner son fond avant son contenu
    private bool resetPosition;

    // Textes qui ne changent qu'avec le nombre de joueurs : refaits seulement quand ce nombre change.
    private int countShown = -1;
    private string countText = "";
    private int moreShown = -1;
    private string moreText = "";

    public HudWindow(Plugin plugin) : base("BigBrother###BigBrotherHud", BaseFlags)
    {
        this.plugin = plugin;
        RespectCloseHotkey = false; // Échap ne doit pas faire disparaître le HUD
        IsOpen = true;
        Size = new Vector2(260, 120);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public void Dispose() => font?.Dispose();

    internal void ResetPosition() => resetPosition = true;

    public override bool DrawConditions()
    {
        if (!Cfg.HudVisible || !Plugin.ClientState.IsLoggedIn || Plugin.HiddenByGame) return false;
        if (Cfg.HideInCombat && Plugin.InCombat) return false;
        if (Cfg.HideInDuty && Plugin.InDuty) return false;
        return !Cfg.HideWhenEmpty || plugin.Scanner.ActiveCount > 0;
    }

    public override void PreDraw()
    {
        // Au premier affichage, à gauche de l'écran, au tiers de la hauteur.
        var viewport = ImGuiHelpers.MainViewport;
        var home = viewport.Pos + new Vector2(40f * S, viewport.Size.Y * 0.33f);
        ImGui.SetNextWindowPos(home, resetPosition ? ImGuiCond.Always : ImGuiCond.FirstUseEver);
        resetPosition = false;

        Flags = BaseFlags;
        if (Cfg.HudLocked)
        {
            Flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize;
            if (Cfg.HudClickThrough) Flags |= ImGuiWindowFlags.NoInputs;
        }

        // La hauteur est imposée par le contenu : seule la largeur reste libre.
        SizeConstraints = measured > 0f
            ? new WindowSizeConstraints { MinimumSize = new Vector2(MinWidth, measured), MaximumSize = new Vector2(MaxWidth, measured) }
            : new WindowSizeConstraints { MinimumSize = new Vector2(MinWidth, 40f), MaximumSize = new Vector2(MaxWidth, 2000f) };

        var opacity = Math.Clamp(Cfg.HudOpacity, 0f, 1f);
        windowStyle = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero)
                            .Push(ImGuiStyleVar.WindowRounding, 12f * S)
                            .Push(ImGuiStyleVar.WindowBorderSize, Cfg.HudBorder ? 1f : 0f)
                            .Push(ImGuiStyleVar.WindowMinSize, new Vector2(40f, 20f) * S)
                            .Push(ImGuiStyleVar.PopupRounding, 8f * S);
        windowColors = ImRaii.PushColor(ImGuiCol.WindowBg, WindowBg with { W = opacity })
                             .Push(ImGuiCol.Border, new Vector4(1f, 1f, 1f, 0.12f))
                             .Push(ImGuiCol.PopupBg, PopupBg)
                             .Push(ImGuiCol.ResizeGrip, new Vector4(1f, 1f, 1f, 0.06f))
                             .Push(ImGuiCol.ResizeGripHovered, Accent with { W = 0.5f })
                             .Push(ImGuiCol.ResizeGripActive, Accent with { W = 0.8f });
    }

    public override void PostDraw()
    {
        windowColors?.Dispose();
        windowColors = null;
        windowStyle?.Dispose();
        windowStyle = null;
    }

    private IFontHandle? Font()
    {
        var px = MathF.Round(Math.Clamp(Cfg.FontSize, 12f, 26f));
        if (font == null || Math.Abs(px - fontPx) > 0.1f)
        {
            font?.Dispose();
            fontPx = px;
            font = Plugin.Pi.UiBuilder.FontAtlas.NewDelegateFontHandle(e => e.OnPreBuild(tk => tk.AddDalamudDefaultFont(px)));
        }
        return font.Available ? font : null;
    }

    /// <summary>Taille des icônes de l'en-tête : 90 % de leur taille native, la même dans tous les plugins.</summary>
    private const float IconScale = 0.9f;

    /// <summary>Intensité du contour du texte, réglée par le joueur comme dans BetterChat.</summary>
    private float Outline => Cfg.TextOutline ? Math.Clamp(Cfg.OutlineStrength, 0f, 1f) : 0f;

    /// <summary>Marge de la fenêtre : en-tête, icônes de droite et bords du panneau.</summary>
    private static float Edge => 10f * S;

    /// <summary>Marge du contenu dans le panneau.</summary>
    private static float Inner => Edge + 8f * S;

    public override void Draw()
    {
        var watchers = plugin.Scanner.List;

        // La fenêtre n'a pas de marges, mais ses infobulles en ont besoin.
        using var popupPadding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(10f, 8f) * S);

        var handle = Font();
        using (handle != null ? handle.Push() : null)
        {
            var y = DrawHeader(plugin.Scanner.ActiveCount);
            if (!Cfg.HudCollapsed)
                y = DrawBody(y);
            else
                panelBottom = 0f;
            measured = MathF.Ceiling(y / S);
        }

        // Dessins placés avec SetCursorPos : un élément final valide la mise en page pour ImGui.
        ImGui.SetCursorPos(Vector2.Zero);
        ImGui.Dummy(Vector2.One);
    }

    // ------------------------------------------------------------ En-tête

    private float DrawHeader(int count)
    {
        var drawList = ImGui.GetWindowDrawList();
        var origin = ImGui.GetWindowPos();
        var width = ImGui.GetWindowSize().X;
        var lineH = ImGui.GetTextLineHeight();
        // Mêmes mesures que DailyToDo, BetterChat et Pomme : boutons d'une ligne plus 8 px, 2 px entre deux boutons,
        // en-tête de 6 px plus haut que les boutons.
        var iconPx = MathF.Round(NativeIconPx() * IconScale);
        var button = MathF.Round(lineH * MathF.Max(1f, IconScale) + 8f * S);
        var buttonGap = 2f * S;
        var headerH = MathF.Round(MathF.Max(lineH + 14f * S, button + 6f * S));

        var textLocal = MathF.Floor((headerH - lineH) / 2f);
        var axis = textLocal + CapMiddle();

        // De droite à gauche : réglages, masquer, verrou, repli.
        var buttonY = MathF.Round(axis - button / 2f);
        var x = MathF.Round(width - Edge - IconInkWidth(FontAwesomeIcon.Cog, iconPx) / 2f - button / 2f);
        ImGui.SetCursorPos(new Vector2(x, buttonY));
        if (IconButton("##reglages", FontAwesomeIcon.Cog, button, Accent, brightIdle: Cfg.TextOutline, px: iconPx))
            plugin.ToggleSettings();
        x -= button + buttonGap;
        ImGui.SetCursorPos(new Vector2(x, buttonY));
        if (IconButton("##masquer", FontAwesomeIcon.EyeSlash, button, Accent, brightIdle: Cfg.TextOutline, px: iconPx))
            plugin.ToggleHud();
        x -= button + buttonGap;
        ImGui.SetCursorPos(new Vector2(x, buttonY));
        if (IconButton("##verrou", FontAwesomeIcon.Thumbtack, button, Accent, Cfg.HudLocked, brightIdle: Cfg.TextOutline, px: iconPx))
        {
            Cfg.HudLocked = !Cfg.HudLocked;
            plugin.Save();
        }
        x -= button + buttonGap;
        ImGui.SetCursorPos(new Vector2(x, buttonY));
        if (IconButton("##repli", Cfg.HudCollapsed ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronUp, button, Accent,
                       brightIdle: Cfg.TextOutline, px: iconPx))
        {
            Cfg.HudCollapsed = !Cfg.HudCollapsed;
            plugin.Save();
        }

        // Replié, l'en-tête donne le nombre de regards, avec un œil teinté quand il y en a.
        // L'espace libre de l'en-tête sert à déplacer le HUD.
        if (Cfg.HudCollapsed)
        {
            var right = origin.X + x - 6f * S;
            var textY = origin.Y + textLocal;
            drawList.PushClipRect(origin, new Vector2(right, origin.Y + headerH), true);
            var eyePx = MathF.Round(ImGui.GetFontSize() * 0.85f);
            var eyeW = IconInkWidth(FontAwesomeIcon.Eye, eyePx);
            DrawIcon(drawList, FontAwesomeIcon.Eye, new Vector2(origin.X + Inner + eyeW / 2f, origin.Y + axis), count > 0 ? Accent : TextDim, eyePx);
            var text = Fit(CountText(count), MathF.Max(20f * S, right - origin.X - Inner - eyeW - 8f * S));
            var textX = origin.X + Inner + eyeW + 8f * S;
            Text(drawList, new Vector2(textX - InkLeft(text), textY), count > 0 ? TextMain : TextDim, text, Outline);
            drawList.PopClipRect();
        }

        return headerH;
    }

    private string CountText(int count)
    {
        if (count != countShown)
        {
            countShown = count;
            countText = count switch { 0 => "Aucun regard", 1 => "1 regard", _ => $"{count} regards" };
        }
        return countText;
    }

    // ------------------------------------------------------------ Panneau

    private float DrawBody(float y)
    {
        var watchers = plugin.Scanner.List;
        var drawList = ImGui.GetWindowDrawList();
        var origin = ImGui.GetWindowPos();
        var width = ImGui.GetWindowSize().X;
        var lineH = ImGui.GetTextLineHeight();
        var outline = Outline;

        // Panneau encadré, dessiné avec la hauteur de l'image précédente avant son contenu.
        if (panelBottom > y)
        {
            var pMin = origin + new Vector2(Edge, y);
            var pMax = origin + new Vector2(width - Edge, panelBottom);
            var opacity = Math.Clamp(Cfg.HudOpacity, 0f, 1f);
            drawList.AddRectFilled(pMin, pMax, Col(new Vector4(1f, 1f, 1f, 0.045f * opacity)), 8f * S);
            if (Cfg.HudBorder)
                drawList.AddRect(pMin, pMax, Col(new Vector4(1f, 1f, 1f, 0.10f)), 8f * S, ImDrawFlags.None, 1f);
        }

        var pad = MathF.Round(5f * S);
        y += pad;

        if (watchers.Count == 0)
        {
            // Personne : une ligne discrète.
            y += MathF.Round(4f * S);
            var iconPx = MathF.Round(ImGui.GetFontSize() * 0.85f);
            var iconW = IconInkWidth(FontAwesomeIcon.Eye, iconPx);
            DrawIcon(drawList, FontAwesomeIcon.Eye, origin + new Vector2(Inner + iconW / 2f, y + CapMiddle()), TextDim, iconPx);
            var messageX = Inner + iconW + 8f * S;
            var message = Fit("Aucun regard pour le moment", width - messageX - Inner);
            Text(drawList, origin + new Vector2(messageX - InkLeft(message), y), TextDim, message, outline);
            y += lineH + MathF.Round(4f * S) + pad;
            panelBottom = y;
            return y + Edge;
        }

        var target = WatcherScanner.CurrentTarget();
        var active = plugin.Scanner.ActiveCount;
        var rowH = MathF.Round(lineH + 8f * S);
        var rowX = Edge + MathF.Round(3f * S);
        var rowW = width - rowX * 2f;
        var max = Math.Clamp(Cfg.MaxRows, 1, 60);
        var shown = Math.Min(watchers.Count, max);
        var clickable = !(Cfg.HudLocked && Cfg.HudClickThrough);
        var gap = 10f * S;

        for (var i = 0; i < shown; i++)
        {
            var w = watchers[i];

            // Un fin trait entre ceux qui regardent et l'historique.
            if (i == active && i > 0)
            {
                var lineY = MathF.Round(origin.Y + y + 2f * S);
                drawList.AddLine(new Vector2(origin.X + Inner, lineY), new Vector2(origin.X + width - Inner, lineY), Col(Line), 1f);
                y += MathF.Round(5f * S);
            }

            var min = origin + new Vector2(rowX, y);
            var rowMax = min + new Vector2(rowW, rowH);
            var hovered = false;
            if (clickable)
            {
                ImGui.SetCursorPos(new Vector2(rowX, y));
                ImGui.PushID(i);
                if (ImGui.InvisibleButton("##ligne", new Vector2(rowW, rowH)))
                    WatcherScanner.TargetPlayer(w.EntityId);
                hovered = ImGui.IsItemHovered();
                ImGui.PopID();
            }

            var targeted = w.EntityId == target;
            if (targeted)
                drawList.AddRectFilled(min, rowMax, Col(Accent with { W = 0.18f }), 6f * S);
            else if (hovered)
                drawList.AddRectFilled(min, rowMax, Col(Hover), 6f * S);

            // Ceux qui regardent en blanc, l'historique grisé.
            var on = w.Active;
            var nameColor = targeted ? Vector4.Lerp(Accent, Vector4.One, 0.35f)
                : on ? (hovered ? Vector4.One : TextMain)
                : hovered ? Vector4.Lerp(TextDim, TextMain, 0.4f) : TextDim;
            var minor = on ? Vector4.Lerp(TextDim, TextMain, 0.45f) : TextDim with { W = 0.75f };

            var textY = y + MathF.Round((rowH - lineH) / 2f);
            var left = Inner;
            var right = width - Inner;

            // Heure du regard à gauche.
            if (Cfg.ShowTime)
            {
                Text(drawList, origin + new Vector2(left - InkLeft(w.Time), textY), minor, w.Time, outline);
                left += ImGui.CalcTextSize(w.Time).X + gap;
            }

            // Nom aligné à droite, à l'opposé de l'heure : pastille, nom, puis monde.
            var r = MathF.Round(3f * S);
            var dotW = w.Friend || w.Party ? r * 2f + 7f * S : 0f;
            var world = Cfg.ShowWorld ? w.World : "";
            var worldW = world.Length > 0 ? ImGui.CalcTextSize(world).X + 6f * S : 0f;
            if (right - left - dotW - worldW < 40f * S) worldW = 0f; // trop étroit : le monde passe dans l'infobulle
            var name = Fit(w.Name, MathF.Max(20f * S, right - left - dotW - worldW));
            var nameW = ImGui.CalcTextSize(name).X;
            var x = MathF.Round(right - worldW - nameW);
            Text(drawList, origin + new Vector2(x, textY), nameColor, name, outline);
            if (worldW > 0f)
                Text(drawList, origin + new Vector2(x + nameW + 6f * S, textY), minor, world, outline);

            // Pastille : verte pour un ami, bleue pour le groupe ou l'alliance.
            if (dotW > 0f)
            {
                var dot = w.Friend ? Success : Accent;
                if (!on) dot = dot with { W = 0.45f };
                drawList.AddCircleFilled(origin + new Vector2(x - 7f * S - r, y + rowH / 2f + Bias), r, Col(dot), 12);
            }

            if (hovered)
            {
                using (Tip.Begin())
                {
                    Tip.Title(w.World.Length > 0 ? $"{w.Name} · {w.World}" : w.Name);
                    Tip.Note(on ? $"Regarde depuis {w.Time}" : $"A regardé à {w.Time}");
                    if (w.Friend) Tip.Note("Ami");
                    else if (w.Party) Tip.Note("Groupe ou alliance");
                    if (targeted) Tip.Note("Ciblé");
                    else if (on || WatcherScanner.IsNearby(w.EntityId)) Tip.Hint("Clic : cibler");
                    else Tip.Note("Hors de portée");
                }
            }
            y += rowH;
        }

        if (watchers.Count > shown)
        {
            var more = watchers.Count - shown;
            if (more != moreShown)
            {
                moreShown = more;
                moreText = more == 1 ? "+ 1 autre" : $"+ {more} autres";
            }
            y += MathF.Round(2f * S);
            Text(drawList, origin + new Vector2(Inner - InkLeft(moreText), y), TextDim, moreText, outline);
            y += lineH;
        }

        y += pad;
        panelBottom = y;
        return y + Edge;
    }
}
