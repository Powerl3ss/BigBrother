# BigBrother

Les joueurs qui ciblent ton personnage, affichés dans Final Fantasy XIV avec Dalamud 15, dans un HUD déplaçable au même style que DailyToDo et Pomme. Un clic sur un nom cible ce joueur à ton tour.

L'idée est celle de PeepingTom, en plus simple et en plus léger.

| Commande | Effet |
| --- | --- |
| `/bigbrother` | Afficher ou masquer le HUD |
| `/bigbrother config` | Ouvrir les réglages |
| `/bigbrother lock` | Verrouiller ou déverrouiller la position |

## Installation dans Dalamud

1. Si tu utilises déjà Powerl3ssPlugins, passe à l'étape 2. Sinon, dans `/xlsettings` → **Experimental** → **Custom Plugin Repositories**, ajoute et active cette adresse, puis enregistre.

   ```
   https://raw.githubusercontent.com/Powerl3ss/Powerl3ssPlugins/main/repo.json
   ```

2. Ouvre `/xlplugins`, actualise la liste, cherche **BigBrother** et clique sur **Installer**.

## Le HUD

- **Une ligne par joueur.** Celui qui vient de te cibler passe tout en haut, en blanc. Quand il ne te cible plus, il reste dans la liste, grisé, sous ceux qui te ciblent encore : l'historique est gardé jusqu'à la déconnexion.
- **Heure du regard** à droite, à l'opposé du nom, aligné à gauche.
- **Clic sur une ligne** : le joueur devient ta cible, s'il est encore dans les parages. La ligne de ta cible actuelle est teintée de la couleur d'accent.
- **Pastille** verte pour un ami, bleue pour un membre du groupe ou de l'alliance.
- **Boutons** : ils apparaissent au survol, au-dessus du HUD. Flèches pour déplacer, chevron pour replier sur une ligne, punaise pour verrouiller, œil barré pour masquer, roue pour les réglages.

Options : son (`<se.1>` à `<se.16>`) ou message dans le chat à chaque nouveau regard, sans alerte en combat ou en instance, groupe et alliance ignorés, historique activable et à vider, masquage sans regard, en combat ou en instance, nombre de lignes, taille du texte, opacité, contours et couleur d'accent.

## Performances

- Lecture directe de la table des personnages du jeu : les 100 emplacements réservés aux joueurs, sans créer d'objets Dalamud et sans LINQ.
- Un passage toutes les 100 ms, ce qui paraît instantané ; rien n'est fait entre deux passages.
- Aucune allocation tant que la liste ne change pas : le nom d'un joueur est lu une seule fois, à son premier regard ; l'heure est écrite une fois par regard.
- Le HUD ne dessine rien quand il est masqué, replié n'affiche qu'une ligne, et la liste est bornée à un nombre de lignes réglable.

## Développement

Avec le SDK .NET 10 et les bibliothèques de Dalamud 15 dans le dossier de développement de XIVLauncher :

```powershell
dotnet build BigBrother/BigBrother.csproj -c Release
```

Chaque push sur `main` compile le plugin. Quand la `<Version>` du `.csproj` change, GitHub Actions crée la release, met à jour `repo.json` et prévient le dépôt commun Powerl3ssPlugins.
