using System;
using System.Numerics;
using Dalamud.Configuration;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace BigBrother;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    // --- Détection et alertes ---
    public bool IgnoreParty { get; set; }
    public bool AlertSound { get; set; }
    public int AlertSoundId { get; set; } = 1; // <se.1> à <se.16>
    public bool AlertChat { get; set; }
    public bool AlertQuietInBattle { get; set; } = true;

    // --- HUD ---
    public bool HudVisible { get; set; } = true;
    public bool HudLocked { get; set; }
    public bool HudClickThrough { get; set; }
    public bool HudCollapsed { get; set; }
    public bool HideWhenEmpty { get; set; }
    public bool HideInCombat { get; set; }
    public bool HideInDuty { get; set; }
    public bool ShowTime { get; set; } = true;
    public bool KeepHistory { get; set; } = true;
    public int MaxRows { get; set; } = 10;
    public float HudOpacity { get; set; } = 0.97f;
    public float FontSize { get; set; } = 16f;
    public bool TextOutline { get; set; } = true;
    public float OutlineStrength { get; set; } = 0.90f;
    public bool HudBorder { get; set; } = true;

    // --- Apparence commune aux plugins (voir SharedLook) ---
    public int Theme { get; set; } // 1 : apparence du thème Carbone appliquée
    public bool SharedLook { get; set; }
    public long LookStamp { get; set; } // date du dernier changement, pour que le plus récent gagne

    public Vector4 AccentColor { get; set; } = new(0.30f, 0.65f, 1.00f, 1.00f);
}

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface Pi { get; private set; } = null!;
    [PluginService] internal static ICommandManager Commands { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;

    private const string Command = "/bigbrother";

    private readonly WindowSystem windows = new("BigBrother");
    private readonly HudWindow hud;
    private readonly SettingsWindow settings;
    internal readonly Configuration Config;
    internal readonly SharedLook Look;
    internal readonly WatcherScanner Scanner;
    private readonly bool hasCommand;

    public Plugin()
    {
        Config = Pi.GetPluginConfig() as Configuration ?? new();
        Scanner = new WatcherScanner(this);
        // Infobulles et menus au style commun de BetterChat, teintés de la couleur d'accent.
        Tip.Fonts.Init(Pi.UiBuilder.FontAtlas);
        Look = new SharedLook(Pi, Config, Save);
        hud = new HudWindow(this);
        settings = new SettingsWindow(this);
        windows.AddWindow(hud);
        windows.AddWindow(settings);
        hasCommand = Commands.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "Afficher ou masquer le HUD. « /bigbrother config » ouvre les réglages, « /bigbrother lock » verrouille la position.",
        });
        Pi.UiBuilder.Draw += windows.Draw;
        Pi.UiBuilder.OpenMainUi += ToggleHud;
        Pi.UiBuilder.OpenConfigUi += ToggleSettings;
        Framework.Update += Update;
    }

    internal void Save() => Pi.SavePluginConfig(Config);

    internal void ToggleHud()
    {
        Config.HudVisible = !Config.HudVisible;
        Save();
    }

    internal void ToggleSettings() => settings.Toggle();

    internal void ResetHudPosition() => hud.ResetPosition();

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "config":
            case "reglages":
            case "réglages":
            case "settings":
                ToggleSettings();
                break;
            case "lock":
            case "verrou":
                Config.HudLocked = !Config.HudLocked;
                Save();
                break;
            default:
                ToggleHud();
                break;
        }
    }

    private void Update(IFramework framework) => Scanner.Update();

    /// <summary>Écran de chargement ou cinématique : le HUD s'efface comme le reste de l'interface du jeu.</summary>
    internal static bool HiddenByGame =>
        Condition[ConditionFlag.OccupiedInCutSceneEvent] ||
        Condition[ConditionFlag.WatchingCutscene] ||
        Condition[ConditionFlag.WatchingCutscene78] ||
        Condition[ConditionFlag.BetweenAreas] ||
        Condition[ConditionFlag.BetweenAreas51];

    internal static bool InCombat => Condition[ConditionFlag.InCombat];

    internal static bool InDuty =>
        Condition[ConditionFlag.BoundByDuty] ||
        Condition[ConditionFlag.BoundByDuty56] ||
        Condition[ConditionFlag.BoundByDuty95];

    public void Dispose()
    {
        Tip.Fonts.Dispose();
        Framework.Update -= Update;
        Pi.UiBuilder.Draw -= windows.Draw;
        Pi.UiBuilder.OpenMainUi -= ToggleHud;
        Pi.UiBuilder.OpenConfigUi -= ToggleSettings;
        if (hasCommand) Commands.RemoveHandler(Command);
        windows.RemoveAllWindows();
        settings.Dispose();
        Look.Dispose();
        hud.Dispose();
    }
}
