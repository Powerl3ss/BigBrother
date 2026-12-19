using System;
using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.UI;
using LuminaWorld = Lumina.Excel.Sheets.World;

namespace BigBrother;

/// <summary>Un joueur qui cible le personnage. Créé une seule fois, à son arrivée dans la liste.</summary>
internal sealed class Watcher
{
    internal uint EntityId;
    internal string Name = "";
    /// <summary>Monde d'origine, vide quand c'est le même que celui du personnage.</summary>
    internal string World = "";
    internal long Since;
    internal bool Party;
    internal bool Friend;
    internal int Pass;

    // Durée affichée : la chaîne n'est refaite que lorsque le chiffre change.
    private long shownStep = -1;
    private string shown = "";

    internal string Duration(long now)
    {
        var seconds = Math.Max(0L, (now - Since) / 1000L);
        var step = seconds < 60 ? seconds : 1000 + seconds / 60;
        if (step != shownStep)
        {
            shownStep = step;
            shown = seconds < 60 ? $"{seconds} s" : seconds < 3600 ? $"{seconds / 60} min" : $"{seconds / 3600} h";
        }
        return shown;
    }
}

/// <summary>
/// Lit directement la table des personnages du jeu : les 100 emplacements de joueurs, sans passer par les objets
/// de Dalamud, sans LINQ et sans allocation tant que la liste ne change pas. Un passage toutes les 100 ms suffit
/// pour paraître instantané ; entre deux passages, rien n'est fait.
/// </summary>
internal sealed unsafe class WatcherScanner
{
    private const long Interval = 100;
    private const long AlertCooldown = 30_000; // pas de nouvelle alerte pour la même personne avant 30 s

    private readonly Plugin plugin;
    private readonly List<Watcher> list = new(8);
    private readonly Dictionary<ushort, string> worlds = new();
    private readonly Dictionary<uint, long> alerted = new();
    private long next;
    private int pass;

    internal WatcherScanner(Plugin plugin) => this.plugin = plugin;

    /// <summary>Les joueurs qui ciblent le personnage, dans l'ordre d'arrivée : une ligne ne bouge pas sous la souris.</summary>
    internal List<Watcher> List => list;

    internal void Update()
    {
        var now = Environment.TickCount64;
        if (now < next) return;
        next = now + Interval;

        var local = (Character*)Control.GetLocalPlayer();
        if (local == null || Plugin.HiddenByGame)
        {
            list.Clear();
            return;
        }

        var cfg = plugin.Config;
        var me = local->GameObject.EntityId;
        var myWorld = local->HomeWorld;
        var manager = CharacterManager.Instance();
        if (manager == null) return;

        pass++;
        var charas = manager->BattleCharas;
        // L'emplacement 0 est le personnage lui-même.
        for (var i = 1; i < charas.Length; i++)
        {
            var c = (Character*)charas[i].Value;
            if (c == null || c->GameObject.ObjectKind != ObjectKind.Pc) continue;
            // Un joueur cible un autre joueur avec l'identifiant d'entité de ce dernier, sans type.
            var target = c->TargetId;
            if (target.ObjectId != me || target.Type != 0) continue;
            var party = c->IsPartyMember || c->IsAllianceMember;
            if (party && cfg.IgnoreParty) continue;

            var id = c->GameObject.EntityId;
            var watcher = Find(id);
            if (watcher == null)
            {
                watcher = new Watcher
                {
                    EntityId = id,
                    Name = c->GameObject.NameString,
                    World = c->HomeWorld != myWorld ? WorldName(c->HomeWorld) : "",
                    Since = now,
                };
                list.Add(watcher);
                Alert(watcher, now);
            }
            watcher.Party = party;
            watcher.Friend = c->IsFriend;
            watcher.Pass = pass;
        }

        // Ceux qui ne ciblent plus le personnage, ou qui sont partis, quittent la liste.
        for (var i = list.Count - 1; i >= 0; i--)
            if (list[i].Pass != pass)
                list.RemoveAt(i);
    }

    private Watcher? Find(uint id)
    {
        for (var i = 0; i < list.Count; i++)
            if (list[i].EntityId == id)
                return list[i];
        return null;
    }

    private string WorldName(ushort id)
    {
        if (worlds.TryGetValue(id, out var name)) return name;
        name = Plugin.Data.GetExcelSheet<LuminaWorld>().GetRowOrDefault(id)?.Name.ExtractText() ?? "";
        worlds[id] = name;
        return name;
    }

    private void Alert(Watcher watcher, long now)
    {
        var cfg = plugin.Config;
        if (!cfg.AlertSound && !cfg.AlertChat) return;
        if (cfg.AlertQuietInBattle && (Plugin.InCombat || Plugin.InDuty)) return;
        if (alerted.TryGetValue(watcher.EntityId, out var last) && now - last < AlertCooldown) return;
        if (alerted.Count > 256) alerted.Clear();
        alerted[watcher.EntityId] = now;

        if (cfg.AlertSound)
            PlaySound(cfg.AlertSoundId);
        if (cfg.AlertChat)
            Plugin.Chat.Print(watcher.World.Length > 0 ? $"{watcher.Name} ({watcher.World}) te regarde." : $"{watcher.Name} te regarde.", "BigBrother");
    }

    /// <summary>Un des 16 sons du chat, ceux des macros &lt;se.1&gt; à &lt;se.16&gt;.</summary>
    internal static void PlaySound(int id) => UIGlobals.PlayChatSoundEffect((uint)Math.Clamp(id, 1, 16));

    /// <summary>Cible le joueur, s'il est toujours là. Renvoie faux sinon.</summary>
    internal static bool TargetPlayer(uint entityId)
    {
        var manager = CharacterManager.Instance();
        var system = TargetSystem.Instance();
        if (manager == null || system == null) return false;
        var chara = manager->LookupBattleCharaByEntityId(entityId);
        if (chara == null) return false;
        system->SetHardTarget((GameObject*)chara);
        return true;
    }

    /// <summary>Identifiant d'entité de la cible actuelle, 0 sans cible.</summary>
    internal static uint CurrentTarget()
    {
        var system = TargetSystem.Instance();
        if (system == null || system->Target == null) return 0;
        return system->Target->EntityId;
    }
}
