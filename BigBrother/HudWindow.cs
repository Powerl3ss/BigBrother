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
    private static Vector4 Accent => Tip.Mist;

    private IDisposable? windowStyle;
    private IDisposable? windowColors;

    private float measured; // hauteur du contenu à l'image précédente, sans l'échelle de l'interface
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

    public void Dispose() { }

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
        // Angles droits et filet d'un pixel : le HUD est une petite vitrine carbone posée sur le décor.
        windowStyle = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero)
                            .Push(ImGuiStyleVar.WindowRounding, 0f)
                            .Push(ImGuiStyleVar.WindowBorderSize, Cfg.HudBorder ? 1f : 0f)
                            .Push(ImGuiStyleVar.WindowMinSize, new Vector2(40f, 20f) * S)
                            .Push(ImGuiStyleVar.PopupRounding, 0f);
        windowColors = ImRaii.PushColor(ImGuiCol.WindowBg, WindowBg with { W = opacity })
                             .Push(ImGuiCol.Border, Tip.Rule)
                             .Push(ImGuiCol.PopupBg, PopupBg)
                             .Push(ImGuiCol.ResizeGrip, Tip.Mist with { W = 0.06f })
                             .Push(ImGuiCol.ResizeGripHovered, Tip.Mist with { W = 0.4f })
                             .Push(ImGuiCol.ResizeGripActive, Tip.Mist with { W = 0.7f });
    }

    public override void PostDraw()
    {
        windowColors?.Dispose();
        windowColors = null;
        windowStyle?.Dispose();
        windowStyle = null;
    }

    /// <summary>Inter normale à la taille choisie : le texte du HUD et de ses infobulles.</summary>
    private IFontHandle? Font() => Tip.Fonts.Get(true, MathF.Round(Math.Clamp(Cfg.FontSize, 12f, 26f)));

    /// <summary>Taille des icônes de l'en-tête : 90 % de leur taille native, la même dans tous les plugins.</summary>
    private const float IconScale = 0.9f;

    /// <summary>Intensité du contour du texte, réglée par le joueur comme dans BetterChat.</summary>
    private float Outline => Cfg.TextOutline ? Math.Clamp(Cfg.OutlineStrength, 0f, 1f) : 0f;

    /// <summary>Une mesure pensée pour un texte de 13 px, à l'échelle du texte du HUD.</summary>
    private static float U(float value) => Tip.U(value);

    /// <summary>Marge du contenu.</summary>
    private static float Inner => U(12f);

    public override void Draw()
    {
        var watchers = plugin.Scanner.List;

        var handle = Font();
        using (handle != null ? handle.Push() : null)
        {
            var y = DrawHeader(plugin.Scanner.ActiveCount);
            if (!Cfg.HudCollapsed)
                y = DrawBody(y);
            measured = MathF.Ceiling(y / S);
        }

        // Dessins placés avec SetCursorPos : un élément final valide la mise en page pour ImGui.
        ImGui.SetCursorPos(Vector2.Zero);
        ImGui.Dummy(Vector2.One);
    }

    // ------------------------------------------------------------ En-tête

    /// <summary>
    /// En-tête : une rangée de cases carrées collées au bord droit, séparées par des filets verticaux, et un filet sous
    /// toute la largeur. De droite à gauche : réglages, masquer, verrou (inversé quand il est mis), repli. Replié, il
    /// donne le nombre de regards, avec un œil ambre quand il y en a ; l'espace libre sert à déplacer le HUD.
    /// </summary>
    private float DrawHeader(int count)
    {
        var drawList = ImGui.GetWindowDrawList();
        var origin = ImGui.GetWindowPos();
        var width = ImGui.GetWindowSize().X;
        var lineH = ImGui.GetTextLineHeight();
        var cell = MathF.Round(lineH + U(14f));
        var iconPx = MathF.Round(NativeIconPx() * IconScale * ImGui.GetFontSize() / 16f);
        var rule = Col(Tip.Rule);

        // Le contour du HUD occupe la première ligne et la dernière colonne de pixels : les cases commencent juste
        // à l'intérieur, pour que chaque icône soit au centre exact de la case qu'on voit.
        var b = Cfg.HudBorder ? 1f : 0f;
        var x = width - b - cell;
        void Cell(string id, FontAwesomeIcon icon, bool active, Action action)
        {
            ImGui.SetCursorPos(new Vector2(x, b));
            if (IconButton(id, icon, cell, Accent, active, brightIdle: Cfg.TextOutline, px: iconPx))
                action();
            drawList.AddRectFilled(origin + new Vector2(x - 1f, b), origin + new Vector2(x, b + cell), rule);
            x -= cell + 1f;
        }

        Cell("##reglages", FontAwesomeIcon.Cog, false, plugin.ToggleSettings);
        Cell("##masquer", FontAwesomeIcon.EyeSlash, false, plugin.ToggleHud);
        Cell("##verrou", FontAwesomeIcon.Thumbtack, Cfg.HudLocked, () => { Cfg.HudLocked = !Cfg.HudLocked; plugin.Save(); });
        Cell("##repli", Cfg.HudCollapsed ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronUp, false,
             () => { Cfg.HudCollapsed = !Cfg.HudCollapsed; plugin.Save(); });

        if (Cfg.HudCollapsed)
        {
            var right = origin.X + x + cell - U(10f);
            var textY = origin.Y + b + MathF.Floor((cell - lineH) / 2f);
            var axis = textY + CapMiddle();
            drawList.PushClipRect(origin, new Vector2(right, origin.Y + b + cell), true);
            var eyePx = MathF.Round(ImGui.GetFontSize() * 0.85f);
            var eyeW = IconInkWidth(FontAwesomeIcon.Eye, eyePx);
            DrawIcon(drawList, FontAwesomeIcon.Eye, new Vector2(origin.X + Inner + eyeW / 2f, axis), count > 0 ? Tip.Amber : TextDim, eyePx);
            var textX = origin.X + Inner + eyeW + U(8f);
            var text = Fit(CountText(count), MathF.Max(U(20f), right - textX));
            Text(drawList, new Vector2(textX - InkLeft(text), textY), count > 0 ? TextMain : TextDim, text, Outline);
            drawList.PopClipRect();
        }
        else
        {
            drawList.AddRectFilled(origin + new Vector2(0f, b + cell), origin + new Vector2(width, b + cell + 1f), rule);
        }

        return b + cell + 1f;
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

        var pad = U(6f);
        y += pad;

        if (watchers.Count == 0)
        {
            // Personne : une ligne discrète.
            y += U(4f);
            var iconPx = MathF.Round(ImGui.GetFontSize() * 0.85f);
            var iconW = IconInkWidth(FontAwesomeIcon.Eye, iconPx);
            DrawIcon(drawList, FontAwesomeIcon.Eye, origin + new Vector2(Inner + iconW / 2f, y + CapMiddle()), TextDim, iconPx);
            var messageX = Inner + iconW + U(8f);
            var message = Fit("Rien pour le moment", width - messageX - Inner);
            Text(drawList, origin + new Vector2(messageX - InkLeft(message), y), TextDim, message, outline);
            y += lineH + U(4f) + pad;
            return y;
        }

        var target = WatcherScanner.CurrentTarget();
        var active = plugin.Scanner.ActiveCount;
        var rowH = MathF.Round(lineH + U(8f));
        var rowX = 0f;
        var rowW = width;
        var max = Math.Clamp(Cfg.MaxRows, 1, 60);
        var shown = Math.Min(watchers.Count, max);
        var clickable = !(Cfg.HudLocked && Cfg.HudClickThrough);
        var gap = U(10f);

        for (var i = 0; i < shown; i++)
        {
            var w = watchers[i];

            // Un filet sur toute la largeur entre ceux qui regardent et l'historique.
            if (i == active && i > 0)
            {
                var lineY = MathF.Round(origin.Y + y + U(2f));
                drawList.AddRectFilled(new Vector2(origin.X, lineY), new Vector2(origin.X + width, lineY + 1f), Col(Line));
                y += U(5f);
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

            // Le joueur ciblé : ligne inversée (fond clair, texte sombre).
            var targeted = w.EntityId == target;
            if (targeted)
                drawList.AddRectFilled(min, rowMax, Col(Tip.Mist));
            else if (hovered)
                drawList.AddRectFilled(min, rowMax, Col(Hover));

            // Ceux qui regardent en clair, l'historique en gris.
            var on = w.Active;
            var nameColor = targeted ? Tip.Carbon
                : on ? TextMain
                : hovered ? Vector4.Lerp(TextDim, TextMain, 0.4f) : TextDim;
            var minor = targeted ? Tip.Carbon with { W = 0.7f } : on ? Vector4.Lerp(TextDim, TextMain, 0.45f) : TextDim with { W = 0.75f };
            var lineOutline = targeted ? 0f : outline;

            var textY = y + MathF.Round((rowH - lineH) / 2f);
            var left = Inner;
            var right = width - Inner;

            // Heure du regard à droite.
            if (Cfg.ShowTime)
            {
                using (Tip.Fonts.Push(false, ImGui.GetFontSize()))
                {
                    var timeW = ImGui.CalcTextSize(w.Time).X;
                    Text(drawList, origin + new Vector2(right - timeW, textY), minor, w.Time, lineOutline);
                    right -= timeW + gap;
                }
            }

            // Petit carré à gauche : plein pour un ami, cerclé pour le groupe ou l'alliance.
            if (w.Friend || w.Party)
            {
                var side = MathF.Max(4f, U(6f));
                var ink = targeted ? Tip.Carbon : on ? TextMain : TextDim;
                var c = origin + new Vector2(left + side / 2f, y + MathF.Round((rowH - lineH) / 2f) + CapMiddle());
                var sMin = new Vector2(MathF.Round(c.X - side / 2f), MathF.Round(c.Y - side / 2f));
                if (w.Friend)
                    drawList.AddRectFilled(sMin, sMin + new Vector2(side), Col(ink));
                else
                    drawList.AddRect(sMin, sMin + new Vector2(side), Col(ink), 0f, ImDrawFlags.None, 1f);
                left += side + U(7f);
            }

            // Nom aligné à gauche, à l'opposé de l'heure.
            var name = Fit(w.Name, MathF.Max(U(20f), right - left));
            Text(drawList, origin + new Vector2(left - InkLeft(name), textY), nameColor, name, lineOutline);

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
            y += U(2f);
            Text(drawList, origin + new Vector2(Inner - InkLeft(moreText), y), TextDim, moreText, outline);
            y += lineH;
        }

        y += pad;
        return y;
    }
}
