# Préau

Application Windows 11 pour les contrôles en classe d'élèves qui ont besoin d'aides. C#, .NET 10 AOT, Avalonia 12. Public : un élève non technicien, un parent ou un accompagnant.

À lire avant de changer quelque chose : [CONTRIBUTING.md](CONTRIBUTING.md) (conventions), [docs/architecture.md](docs/architecture.md) (pièces et choix), [docs/maintenir.md](docs/maintenir.md) (aides, réglages, Windows).

## Commandes

```sh
dotnet build                                            # zéro avertissement, ils sont traités comme des erreurs
dotnet test tests/Preau.Core.Tests                      # rapide, sans Windows
dotnet test tests/Preau.App.Tests                       # écrans sans fenêtre
dotnet format --verify-no-changes
PREAU_IMAGES=/tmp/images dotnet test tests/Preau.App.Tests --filter ScreenshotTests   # regarder les écrans
```

`tests/Preau.Windows.Tests` et `outils/essai-*.ps1` modifient Windows : jamais sur le PC de quelqu'un, seulement sur GitHub ou dans une machine jetable.

## Où chercher

| Sujet | Fichiers |
|---|---|
| Déroulé d'un contrôle | `Preau.Core/Sessions/ExamController.cs` |
| Copies et reprise | `Preau.Core/Copies` |
| Aides, logiciels permis (données) | `Preau.Core/Aids/catalog.json`, `Preau.Core/Locking/software.json` |
| Service | `Preau.Windows/Host/PreauHost.cs`, `WindowsExamMachine.cs` |
| Écrans | `Preau.App/Exam` (élève), `Desk` (Gestion), `Setup`, `Removal` |
| Aide (pages HTML) | `Preau.App/Aide`, images refaites par `HelpImages` |
| Mise en forme commune | `Preau.App/App.axaml`, `Drawing` |

## Règles

- Réponses, commentaires, écrans, documents et commits en français ; noms du code en anglais.
- La copie de l'élève passe avant tout : ne rien effacer sans l'avoir retrouvé à l'identique, ne jamais bloquer un contrôle à cause d'une erreur de Windows.
- Les textes à l'écran sont courts, sans jargon ni tiret long, et disent quoi faire.
- Tout réglage de la machine passe par `ChangeJournal`. Un réglage du compte Examen passe par `ExamProfile`.
- JSON : propriétés en `set` si elles ont une valeur par défaut (voir `PreauJsonContext`).
- Pas de nouvelle bibliothèque, de couche ou d'option sans besoin réel.
- Un bug corrigé vient avec son essai. Un écran modifié se regarde en image, avec Luciole, OpenDyslexic, texte espacé et thème sombre.
- Commits : `type(sujet): ce que ça change`. Branches : `feat/`, `fix/`, `refactor/`, `docs/`.
- Aucun nom d'élève, d'école ou de compte dans le dépôt, même dans un essai.
- Le Cartable Fantastique n'est pas libre : ni le fichier, ni son code ne vont dans le dépôt.
- Une personne publie les versions. Ne jamais publier, ni créer d'étiquette, à sa place.
