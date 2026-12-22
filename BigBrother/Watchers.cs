using System;
using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace BigBrother;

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
    private readonly WatchList watchers = new(HistoryLimit);
    private readonly Dictionary<uint, long> alerted = new();
    private long next;
    private uint me;

    internal WatcherScanner(Plugin plugin) => this.plugin = plugin;

    /// <summary>Ceux qui regardent, puis ceux qui ont regardé : voir <see cref="WatchList"/>.</summary>
    internal List<Watcher> List => watchers.Items;

    /// <summary>Nombre de joueurs qui ciblent le personnage en ce moment.</summary>
    internal int ActiveCount => watchers.Active;

    internal void ClearHistory() => watchers.ClearHistory();

    internal void Update()
    {
        var now = Environment.TickCount64;
        if (now < next) return;
        next = now + Interval;

        var local = (Character*)Control.GetLocalPlayer();
        if (local == null || Plugin.HiddenByGame)
        {
            // Chargement ou cinématique : plus personne ne regarde, l'historique reste.
            watchers.Begin();
            watchers.End(plugin.Config.KeepHistory);
            return;
        }

        // Un autre personnage : son historique repart de zéro.
        var id = local->GameObject.EntityId;
        if (id != me)
        {
            me = id;
            watchers.Clear();
        }

        var cfg = plugin.Config;
        var manager = CharacterManager.Instance();
        if (manager == null) return;

        watchers.Begin();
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
            var watcher = watchers.Find(entity);
            if (watcher == null)
            {
                watcher = watchers.Enter(entity, c->GameObject.NameString, c->HomeWorld, DateTime.Now.ToString("HH:mm"));
                Alert(watcher, now);
            }
            watcher.Party = party;
            watcher.Friend = c->IsFriend;
            watchers.Seen(watcher);
        }

        watchers.End(cfg.KeepHistory);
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
            Common.Reply(Plugin.Chat, "BigBrother", $"Regard de {watcher.Name}.");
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
