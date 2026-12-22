using System.Collections.Generic;

namespace BigBrother;

/// <summary>
/// Un joueur qui cible ou a ciblé le personnage. Créé une seule fois, la première fois qu'il le cible,
/// puis gardé dans l'historique de la session.
/// </summary>
internal sealed class Watcher
{
    internal uint EntityId;
    internal string Name = "";
    /// <summary>Monde d'origine : sert seulement à reconnaître la personne dans l'historique.</summary>
    internal ushort HomeWorld;
    internal bool Party;
    internal bool Friend;
    /// <summary>Cible le personnage en ce moment.</summary>
    internal bool Active;
    internal int Pass;
    /// <summary>Heure du dernier regard, au format 23:24, écrite une fois par regard.</summary>
    internal string Time = "";
}

/// <summary>
/// Ceux qui ciblent le personnage en haut, du plus récent au plus ancien, puis ceux qui l'ont ciblé, du dernier parti
/// au plus ancien. Sans dépendance au jeu : testée à part.
/// </summary>
internal sealed class WatchList(int limit)
{
    private readonly List<Watcher> items = new(16);
    private int pass;

    internal List<Watcher> Items => items;

    /// <summary>Nombre de joueurs qui ciblent le personnage en ce moment : les premiers de la liste.</summary>
    internal int Active { get; private set; }

    internal void Clear()
    {
        items.Clear();
        Active = 0;
    }

    /// <summary>Commence un passage : ceux qui ne seront pas revus avant <see cref="End"/> passent dans l'historique.</summary>
    internal void Begin() => pass++;

    internal void Seen(Watcher watcher) => watcher.Pass = pass;

    internal Watcher? Find(uint id)
    {
        for (var i = 0; i < Active; i++)
            if (items[i].EntityId == id)
                return items[i];
        return null;
    }

    /// <summary>Un nouveau regard : la personne passe en tête, qu'elle soit déjà dans l'historique ou non.</summary>
    internal Watcher Enter(uint id, string name, ushort world, string time)
    {
        Watcher? watcher = null;
        for (var i = Active; i < items.Count; i++)
        {
            if (items[i].HomeWorld != world || items[i].Name != name) continue;
            watcher = items[i];
            items.RemoveAt(i);
            break;
        }
        watcher ??= new Watcher { Name = name, HomeWorld = world };
        watcher.EntityId = id;
        watcher.Active = true;
        watcher.Time = time;
        items.Insert(0, watcher);
        Active++;
        return watcher;
    }

    /// <summary>
    /// Ceux qui ne ciblent plus le personnage passent grisés en tête de l'historique, juste sous ceux qui le ciblent.
    /// </summary>
    internal void End(bool keepHistory)
    {
        for (var i = Active - 1; i >= 0; i--)
        {
            var w = items[i];
            if (w.Pass == pass) continue;
            w.Active = false;
            items.RemoveAt(i);
            Active--;
            if (keepHistory)
                items.Insert(Active, w);
        }

        while (items.Count > limit)
            items.RemoveAt(items.Count - 1);
    }

    /// <summary>Retire l'historique et ne garde que ceux qui ciblent le personnage en ce moment.</summary>
    internal void ClearHistory()
    {
        if (items.Count > Active)
            items.RemoveRange(Active, items.Count - Active);
    }
}
