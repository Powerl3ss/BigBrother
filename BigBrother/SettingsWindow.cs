using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using static BigBrother.Ui;

namespace BigBrother;

/// <summary>Roue flottante et éditeur de la rubrique sélectionnée, comme dans DailyToDo et Pomme.</summary>
internal sealed class SettingsWindow : Window, IDisposable
{
    private readonly Plugin plugin;
    private Configuration Cfg => plugin.Config;
    private Vector4 Accent => Cfg.AccentColor with { W = 1f };

    private readonly Powerl3ss.Settings.SettingsDial dial = new(Plugin.Pi.UiBuilder.FontAtlas,
        (FontAwesomeIcon.Bell, "Alertes"), (FontAwesomeIcon.Desktop, "Position"),
        (FontAwesomeIcon.Eye, "Visibilité"), (FontAwesomeIcon.Palette, "Apparence"));
    private int section;

    private IDisposable? windowStyle;
    private IDisposable? windowColors;

    public SettingsWindow(Plugin plugin) : base("BigBrother | Réglages###BigBrotherSettings")
    {
        this.plugin = plugin;
        SizeCondition = ImGuiCond.Always;
    }

    // Filet de sécurité : une modification dont la fin n'a pas été vue (sélecteur de couleur) est écrite à la fermeture.
    public override void OnClose() { dial.Reset(); plugin.Save(); }

    public void Dispose() => dial.Dispose();

    public override void PreDraw()
    {
        Size = new Vector2(Powerl3ss.Settings.SettingsDial.Diameter(S));
        Flags = dial.Prepare(S);
        windowStyle = ImRaii.PushStyle(ImGuiStyleVar.WindowRounding, 12f * S)
                            .Push(ImGuiStyleVar.WindowPadding, Vector2.Zero)
                            .Push(ImGuiStyleVar.FrameRounding, 7f * S)
                            .Push(ImGuiStyleVar.GrabRounding, 7f * S)
                            .Push(ImGuiStyleVar.PopupRounding, 8f * S)
                            .Push(ImGuiStyleVar.FramePadding, new Vector2(9f, 5f) * S)
                            .Push(ImGuiStyleVar.ItemSpacing, new Vector2(8f, 8f) * S)
                            .Push(ImGuiStyleVar.ScrollbarSize, 8f * S);
        windowColors = ImRaii.PushColor(ImGuiCol.WindowBg, WindowBg with { W = 0.97f })
                             .Push(ImGuiCol.TitleBg, WindowBg)
                             .Push(ImGuiCol.TitleBgActive, PanelBg)
                             .Push(ImGuiCol.TitleBgCollapsed, WindowBg)
                             .Push(ImGuiCol.Border, Line)
                             .Push(ImGuiCol.Separator, Line)
                             .Push(ImGuiCol.ChildBg, Vector4.Zero)
                             .Push(ImGuiCol.PopupBg, PopupBg)
                             .Push(ImGuiCol.Text, TextMain)
                             .Push(ImGuiCol.TextDisabled, TextDim)
                             .Push(ImGuiCol.FrameBg, InputBg)
                             .Push(ImGuiCol.FrameBgHovered, InputBgHover)
                             .Push(ImGuiCol.FrameBgActive, Accent with { W = 0.30f })
                             .Push(ImGuiCol.Button, InputBg)
                             .Push(ImGuiCol.ButtonHovered, InputBgHover)
                             .Push(ImGuiCol.ButtonActive, Accent with { W = 0.35f })
                             .Push(ImGuiCol.Header, Accent with { W = 0.20f })
                             .Push(ImGuiCol.HeaderHovered, Accent with { W = 0.30f })
                             .Push(ImGuiCol.HeaderActive, Accent with { W = 0.40f })
                             .Push(ImGuiCol.CheckMark, Accent)
                             .Push(ImGuiCol.SliderGrab, Accent)
                             .Push(ImGuiCol.SliderGrabActive, Vector4.Lerp(Accent, Vector4.One, 0.2f))
                             .Push(ImGuiCol.ScrollbarBg, Vector4.Zero)
                             .Push(ImGuiCol.ScrollbarGrab, new Vector4(1f, 1f, 1f, 0.14f))
                             .Push(ImGuiCol.ScrollbarGrabHovered, new Vector4(1f, 1f, 1f, 0.24f))
                             .Push(ImGuiCol.ScrollbarGrabActive, Accent with { W = 0.6f });
    }

    public override void PostDraw()
    {
        windowColors?.Dispose();
        windowColors = null;
        windowStyle?.Dispose();
        windowStyle = null;
    }

    public override void Draw()
    {
        if (!dial.Draw("BigBrother", section, S, Accent, i => section = i, DrawSection))
            IsOpen = false;
    }

    private void DrawSection()
    {
        ImGui.SetCursorPos(new Vector2(14f, 6f) * S);
        using var content = ImRaii.Child($"##section{section}", new Vector2(-14f * S, -6f * S), false);
        if (!content.Success) return;
        switch (section)
        {
            case 0: Alerts(); break;
            case 1: Placement(); break;
            case 2: Visibility(); break;
            case 3: Appearance(); break;
        }
    }

    // ------------------------------------------------------------ Alertes

    private void Alerts()
    {
        var count = plugin.Scanner.ActiveCount;
        Section("En ce moment");
        ImGui.TextColored(count > 0 ? Accent : TextDim, count switch
        {
            0 => "Aucun joueur ne cible le personnage.",
            1 => "1 joueur cible le personnage.",
            _ => $"{count} joueurs ciblent le personnage.",
        });

        Section("Détection");
        Toggle("Ignorer le groupe et l'alliance", "Utile en instance, où les soigneurs ciblent souvent le personnage.",
               Cfg.IgnoreParty, v => Cfg.IgnoreParty = v);

        Section("Alertes");
        Toggle("Jouer un son à chaque nouveau regard", null, Cfg.AlertSound, v => Cfg.AlertSound = v);
        using (ImRaii.Disabled(!Cfg.AlertSound))
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Son");
            ImGui.SameLine(0f, 10f * S);
            ImGui.SetNextItemWidth(150f * S);
            var id = Math.Clamp(Cfg.AlertSoundId, 1, 16);
            if (ImGui.SliderInt("##son", ref id, 1, 16, "<se.%d>"))
                Cfg.AlertSoundId = id;
            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                plugin.Save();
                WatcherScanner.PlaySound(Cfg.AlertSoundId);
            }
            ImGui.SameLine();
            if (Button("##ecouter", "Écouter", Accent))
                WatcherScanner.PlaySound(Cfg.AlertSoundId);
        }
        Toggle("Annoncer chaque nouveau regard dans le chat", "Une ligne « Nom te regarde. » visible de soi seul.",
               Cfg.AlertChat, v => Cfg.AlertChat = v);
        Toggle("Couper les alertes en combat et en instance", null, Cfg.AlertQuietInBattle, v => Cfg.AlertQuietInBattle = v);
        ImGui.PushTextWrapPos(0f);
        ImGui.TextColored(TextDim, "Une même personne ne déclenche pas de nouvelle alerte avant 30 secondes.");
        ImGui.PopTextWrapPos();
    }

    // ------------------------------------------------------------ Position

    private void Placement()
    {
        Section("HUD");
        Toggle("Afficher le HUD", "Aussi avec /bigbrother ou l'œil barré du HUD.", Cfg.HudVisible, v => Cfg.HudVisible = v);
        Toggle("Verrouiller la position", "Le HUD ne se déplace plus et ne change plus de largeur. Aussi avec la punaise du HUD.",
               Cfg.HudLocked, v => Cfg.HudLocked = v);
        using (ImRaii.Disabled(!Cfg.HudLocked))
            Toggle("Laisser passer les clics", "Une fois verrouillé, le HUD ignore la souris : les noms ne sont plus cliquables. Déverrouillage ici ou avec /bigbrother lock.",
                   Cfg.HudClickThrough, v => Cfg.HudClickThrough = v);
        Toggle("Replier le HUD", "Seul l'en-tête reste, avec le nombre de regards. Aussi avec le chevron du HUD.",
               Cfg.HudCollapsed, v => Cfg.HudCollapsed = v);
        if (Button("##replacer", "Replacer le HUD", Accent)) plugin.ResetHudPosition();
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled("S'il a disparu hors de l'écran.");
    }

    // ------------------------------------------------------------ Visibilité

    private void Visibility()
    {
        Section("Contenu");
        Toggle("Afficher le monde d'origine", "Seulement pour les joueurs d'un autre monde.", Cfg.ShowWorld, v => Cfg.ShowWorld = v);
        Toggle("Afficher l'heure", "L'heure du dernier regard, à gauche, à l'opposé du nom.", Cfg.ShowTime, v => Cfg.ShowTime = v);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Lignes affichées au maximum");
        var rows = Math.Clamp(Cfg.MaxRows, 1, 60);
        ImGui.SetNextItemWidth(-1);
        if (ImGui.SliderInt("##lignes", ref rows, 1, 60))
            Cfg.MaxRows = rows;
        if (ImGui.IsItemDeactivatedAfterEdit())
            plugin.Save();

        Section("Historique");
        Toggle("Garder les anciens regards", "Ceux qui ne ciblent plus le personnage restent grisés sous les autres, jusqu'à la déconnexion.",
               Cfg.KeepHistory, v =>
               {
                   Cfg.KeepHistory = v;
                   if (!v) plugin.Scanner.ClearHistory();
               });
        var past = plugin.Scanner.List.Count - plugin.Scanner.ActiveCount;
        using (ImRaii.Disabled(past == 0))
            if (Button("##vider", "Vider l'historique", Accent))
                plugin.Scanner.ClearHistory();
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(past switch { 0 => "Historique vide.", 1 => "1 ancien regard.", _ => $"{past} anciens regards." });

        Section("Masquer le HUD");
        Toggle("Sans regard", "Le HUD n'apparaît que lorsque quelqu'un cible le personnage.", Cfg.HideWhenEmpty, v => Cfg.HideWhenEmpty = v);
        Toggle("En combat", null, Cfg.HideInCombat, v => Cfg.HideInCombat = v);
        Toggle("En instance", "Donjons, raids, défis et autres contenus instanciés.", Cfg.HideInDuty, v => Cfg.HideInDuty = v);
        ImGui.PushTextWrapPos(0f);
        ImGui.TextColored(TextDim, "Le HUD s'efface aussi pendant les cinématiques et les chargements.");
        ImGui.PopTextWrapPos();
    }

    // ------------------------------------------------------------ Apparence

    private void Appearance()
    {
        Section("Apparence");
        Slider("Opacité du fond", "0 = fond complètement retiré.", Cfg.HudOpacity, 0f, 1f, "%.2f", v => Cfg.HudOpacity = v);
        Slider("Taille du texte", null, Cfg.FontSize, 12f, 26f, "%.0f px", v => Cfg.FontSize = MathF.Round(v));
        Toggle("Contour du HUD", "Un fin liseré clair autour du HUD, comme pour le chat de BetterChat.", Cfg.HudBorder, v => Cfg.HudBorder = v);
        Toggle("Contour sombre autour du texte", "Garde le texte lisible sur le décor quand le fond est transparent.",
               Cfg.TextOutline, v => Cfg.TextOutline = v);
        using (ImRaii.Disabled(!Cfg.TextOutline))
            Slider("Intensité du contour", null, Cfg.OutlineStrength, 0.1f, 1f, "%.2f", v => Cfg.OutlineStrength = v);
        var color = Cfg.AccentColor;
        if (ImGui.ColorEdit4("##accent", ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoLabel | ImGuiColorEditFlags.NoAlpha))
            Cfg.AccentColor = color with { W = 1f };
        if (ImGui.IsItemDeactivatedAfterEdit())
            plugin.Save();
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Couleur d'accent");

        ImGui.Spacing();
        if (Button("##defaut", "Rétablir l'affichage par défaut", Accent))
        {
            var d = new Configuration();
            Cfg.HudOpacity = d.HudOpacity;
            Cfg.FontSize = d.FontSize;
            Cfg.TextOutline = d.TextOutline;
            Cfg.OutlineStrength = d.OutlineStrength;
            Cfg.HudBorder = d.HudBorder;
            Cfg.AccentColor = d.AccentColor;
            Cfg.ShowWorld = d.ShowWorld;
            Cfg.ShowTime = d.ShowTime;
            Cfg.MaxRows = d.MaxRows;
            plugin.Save();
        }
    }

    // ------------------------------------------------------------ Petits blocs

    private void Section(string text)
    {
        ImGui.Spacing();
        ImGui.TextColored(Accent, text.ToUpperInvariant());
        ImGui.Separator();
    }

    private void Toggle(string label, string? description, bool value, Action<bool> setter)
    {
        var v = value;
        if (Switch($"##{label}", ref v, Accent))
        {
            setter(v);
            plugin.Save();
        }
        ImGui.SameLine(0f, 10f * S);
        ImGui.BeginGroup();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        if (description != null)
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.TextColored(TextDim, description);
            ImGui.PopTextWrapPos();
        }
        ImGui.EndGroup();
    }

    private void Slider(string label, string? description, float value, float min, float max, string format, Action<float> setter)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        if (description != null)
        {
            ImGui.SameLine();
            ImGui.TextDisabled(description);
        }
        var v = value;
        ImGui.SetNextItemWidth(-1);
        // Le HUD suit le curseur en direct ; le fichier n'est écrit qu'une fois le curseur relâché.
        if (ImGui.SliderFloat($"##{label}", ref v, min, max, format))
            setter(v);
        if (ImGui.IsItemDeactivatedAfterEdit())
            plugin.Save();
    }
}
