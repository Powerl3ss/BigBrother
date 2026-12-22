using System;
using System.Linq;
using BigBrother;

var checks = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    checks++;
}
void Same<T>(T expected, T actual, string name) => Check(Equals(expected, actual), $"{name} : « {actual} » au lieu de « {expected} »");

string Names(WatchList l) => string.Join(" ", l.Items.Select(w => w.Name));

// Un passage : chaque joueur donné cible le personnage, les autres non.
void Pass(WatchList l, bool keep, params (uint Id, string Name, ushort World)[] looking)
{
    l.Begin();
    foreach (var (id, name, world) in looking)
        l.Seen(l.Find(id) ?? l.Enter(id, name, world, "23:24"));
    l.End(keep);
}

(uint, string, ushort) a = (1, "A", 1), b = (2, "B", 1), c = (3, "C", 1);
var list = new WatchList(3);
Pass(list, true, a);
Pass(list, true, a, b);
Same("B A", Names(list), "Le dernier arrivé en tête");
Same(2, list.Active, "Deux regards");
Pass(list, true, a);
Same("A B", Names(list), "Un départ passe dans l'historique");
Check(list.Active == 1 && !list.Items[1].Active, "Grisé");
Pass(list, true, a, (9, "B", 1));
Same("B A", Names(list), "Un retour remonte");
Check(list.Items.Count == 2 && list.Items[0].EntityId == 9 && list.Items[0].Active, "Sans doublon");
Pass(list, true, (4, "B", 2));
Same("B B A", Names(list), "Même nom, autre monde : une autre personne");
Pass(list, true, c);
Same(3, list.Items.Count, "Historique limité");
Same("C", list.Items[0].Name, "Le regard actuel reste");
list.ClearHistory();
Same("C", Names(list), "Historique vidé");
Pass(list, false);
Same(0, list.Items.Count, "Sans historique, un départ disparaît");
Pass(list, true, a, b);
list.Clear();
Check(list.Items.Count == 0 && list.Active == 0, "Changement de personnage");

Console.WriteLine($"{checks} vérifications réussies.");
