using System;
using System.Collections.Generic;
using Dalamud.Interface;

namespace BigBrother;

/// <summary>Les réglages de BigBrother : les regards, le HUD et son apparence.</summary>
internal sealed class SettingsWindow(Plugin plugin) : HudSettings("BigBrother", plugin)
{
    private readonly Plugin plugin = plugin;

    protected override IReadOnlyList<string> Tabs { get; } = new[] { "Regards", "HUD", "Apparence" };

    protected override void DrawTab(int index)
    {
        switch (index)
        {
            case 0: Watchers(); break;
            case 1: Hud(); break;
            default: LookRows(); break;
        }
    }

    private void Watchers()
    {
        var count = plugin.Scanner.ActiveCount;
        Group("Détection", count switch { 0 => "aucun regard", 1 => "1 regard", _ => $"{count} regards" });
        Toggle("Ignorer le groupe et l'alliance", "Utile en instance, où les soigneurs ciblent souvent le personnage.",
               Cfg.IgnoreParty, D.IgnoreParty, v => Cfg.IgnoreParty = v);

        Group("Alertes");
        Toggle("Son à chaque nouveau regard", "Une même personne ne déclenche pas de nouvelle alerte avant 30 secondes.",
               Cfg.AlertSound, D.AlertSound, v => Cfg.AlertSound = v);
        Slider("Son", "Les sons du jeu, de <se.1> à <se.16>. Le son se joue quand le curseur est relâché.",
               Math.Clamp(Cfg.AlertSoundId, 1, 16), D.AlertSoundId, 1f, 16f, 1f, "", v => Cfg.AlertSoundId = (int)MathF.Round(v),
               Cfg.AlertSound, () => WatcherScanner.PlaySound(Cfg.AlertSoundId));
        Command("Essayer le son", "Joue le son choisi.", "Écouter", () => WatcherScanner.PlaySound(Cfg.AlertSoundId), Cfg.AlertSound);
        Toggle("Message dans le chat", "Une ligne « Regard de Nom. » visible de soi seul.", Cfg.AlertChat, D.AlertChat, v => Cfg.AlertChat = v);
        Toggle("Silence en combat et en instance", "Coupe le son et le message pendant les combats et dans les instances.",
               Cfg.AlertQuietInBattle, D.AlertQuietInBattle, v => Cfg.AlertQuietInBattle = v);

        Group("Historique");
        Toggle("Garder les anciens regards", "Ceux qui ne ciblent plus le personnage restent en gris sous les autres, jusqu'à la déconnexion.",
               Cfg.KeepHistory, D.KeepHistory, v =>
               {
                   // Le couper efface aussi les anciens regards : la confirmation n'apparaît que s'il y en a.
                   if (!v && plugin.Scanner.List.Count > plugin.Scanner.ActiveCount)
                       Confirm("Arrêter et vider l'historique", FontAwesomeIcon.TrashAlt, () =>
                       {
                           Cfg.KeepHistory = false;
                           plugin.Scanner.ClearHistory();
                       });
                   else
                       Cfg.KeepHistory = v;
               });
        var past = plugin.Scanner.List.Count - count;
        Command(past switch { 0 => "Aucun ancien regard", 1 => "1 ancien regard", _ => $"{past} anciens regards" },
                "Efface les regards passés de la liste.", "Vider",
                () => Confirm("Vider l'historique", FontAwesomeIcon.TrashAlt, plugin.Scanner.ClearHistory), past > 0, danger: true);
    }

    private void Hud()
    {
        HudWindowRows("/bigbrother");
        Group("Contenu");
        Toggle("Heure du regard", "L'heure du dernier regard, à droite, à l'opposé du nom.", Cfg.ShowTime, D.ShowTime, v => Cfg.ShowTime = v);
        Slider("Lignes au maximum", "Au-delà, une dernière ligne indique combien il en reste.", Math.Clamp(Cfg.MaxRows, 1, 60), D.MaxRows,
               1f, 60f, 1f, "", v => Cfg.MaxRows = (int)MathF.Round(v));
        Group("Visibilité");
        Several("Masquer quand", "Plusieurs choix possibles. Le HUD s'efface aussi pendant les cinématiques et les chargements.",
                ("Sans regard", Cfg.HideWhenEmpty, D.HideWhenEmpty, v => Cfg.HideWhenEmpty = v),
                ("En combat", Cfg.HideInCombat, D.HideInCombat, v => Cfg.HideInCombat = v),
                ("En instance", Cfg.HideInDuty, D.HideInDuty, v => Cfg.HideInDuty = v));
    }
}
