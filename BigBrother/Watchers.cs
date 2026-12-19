using System;
using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.UI;
using LuminaWorld = Lumina.Excel.Sheets.World;

namespace BigBrother;

/// <summary>
/// Un joueur qui cible ou a ciblé le personnage. Créé une seule fois, la première fois qu'il le cible,
/// puis gardé dans l'historique de la session.
/// </summary>
internal sealed class Watcher
{
    internal uint EntityId;
    internal string Name = "";
    internal ushort HomeWorld;
    /// <summary>Monde d'origine, vide quand c'est le même que celui du personnage.</summary>
    internal string World = "";
    internal bool Party;
    internal bool Friend;
    /// <summary>Cible le personnage en ce moment.</summary>
    internal bool Active;
    internal int Pass;
    /// <summary>Heure du dernier regard, au format 23:24, écrite une fois par regard.</summary>
    internal string Time = "";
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
    private const int HistoryLimit = 60;

    private readonly Plugin plugin;
    private readonly List<Watcher> list = new(16);
    private readonly Dictionary<ushort, string> worlds = new();
    private readonly Dictionary<uint, long> alerted = new();
    private long next;
    private int pass;
    private int active;
    private uint me;

    internal WatcherScanner(Plugin plugin) => this.plugin = plugin;

    /// <summary>
    /// Ceux qui ciblent le personnage en haut, du plus récent au plus ancien, puis ceux qui l'ont ciblé,
    /// du dernier parti au plus ancien.
    /// </summary>
    internal List<Watcher> List => list;

    /// <summary>Nombre de joueurs qui ciblent le personnage en ce moment : les premiers de la liste.</summary>
    internal int ActiveCount => active;

    internal void Clear()
    {
        list.Clear();
        active = 0;
    }

    internal void Update()
    {
        var now = Environment.TickCount64;
        if (now < next) return;
        next = now + Interval;

        var local = (Character*)Control.GetLocalPlayer();
        if (local == null || Plugin.HiddenByGame)
        {
            // Chargement ou cinématique : plus personne ne regarde, l'historique reste.
            pass++;
            Retire();
            return;
        }

        // Un autre personnage : son historique repart de zéro.
        var id = local->GameObject.EntityId;
        if (id != me)
        {
            me = id;
            Clear();
        }

        var cfg = plugin.Config;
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

            var entity = c->GameObject.EntityId;
            var watcher = FindActive(entity);
            if (watcher == null)
            {
                // Nouveau regard : la personne passe en tête, qu'elle soit déjà dans l'historique ou non.
                var name = c->GameObject.NameString;
                var index = FindByName(name, c->HomeWorld);
                if (index >= 0)
                {
                    watcher = list[index];
                    list.RemoveAt(index);
                }
                else
                {
                    watcher = new Watcher
                    {
                        Name = name,
                        HomeWorld = c->HomeWorld,
                        World = c->HomeWorld != myWorld ? WorldName(c->HomeWorld) : "",
                    };
                }
                watcher.EntityId = entity;
                watcher.Active = true;
                watcher.Time = DateTime.Now.ToString("HH:mm");
                list.Insert(0, watcher);
                active++;
                Alert(watcher, now);
            }
            watcher.Party = party;
            watcher.Friend = c->IsFriend;
            watcher.Pass = pass;
        }

        Retire();
    }

    /// <summary>
    /// Ceux qui ne ciblent plus le personnage passent grisés en tête de l'historique, juste sous ceux qui le ciblent.
    /// </summary>
    private void Retire()
    {
        for (var i = active - 1; i >= 0; i--)
        {
            var w = list[i];
            if (w.Pass == pass) continue;
            w.Active = false;
            list.RemoveAt(i);
            active--;
            if (plugin.Config.KeepHistory)
                list.Insert(active, w);
        }

        while (list.Count > HistoryLimit)
            list.RemoveAt(list.Count - 1);
    }

    /// <summary>Retire l'historique et ne garde que ceux qui ciblent le personnage en ce moment.</summary>
    internal void ClearHistory()
    {
        if (list.Count > active)
            list.RemoveRange(active, list.Count - active);
    }

    private Watcher? FindActive(uint id)
    {
        for (var i = 0; i < active; i++)
            if (list[i].EntityId == id)
                return list[i];
        return null;
    }

    private int FindByName(string name, ushort world)
    {
        for (var i = active; i < list.Count; i++)
            if (list[i].HomeWorld == world && list[i].Name == name)
                return i;
        return -1;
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

    /// <summary>Le joueur est-il encore dans les parages ?</summary>
    internal static bool IsNearby(uint entityId)
    {
        var manager = CharacterManager.Instance();
        return manager != null && manager->LookupBattleCharaByEntityId(entityId) != null;
    }

    /// <summary>Identifiant d'entité de la cible actuelle, 0 sans cible.</summary>
    internal static uint CurrentTarget()
    {
        var system = TargetSystem.Instance();
        if (system == null || system->Target == null) return 0;
        return system->Target->EntityId;
    }
}
