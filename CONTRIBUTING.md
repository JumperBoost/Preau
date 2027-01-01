# Participer à Préau

Merci de vouloir aider. Un problème bien décrit ou un retour de classe compte autant que du code.

- **Un problème ou une idée** : [ouvrir une demande](https://github.com/JumperBoost/Preau/issues/new/choose). Ne jamais y mettre le nom d'un élève, d'une école ou une copie.
- **Une faille** : la signaler en privé, voir [SECURITY.md](SECURITY.md).
- **Du code** : lire la suite, et [docs/architecture.md](docs/architecture.md) pour savoir où regarder.

Le projet est en français : écrans, commentaires, documents et demandes. Le code lui-même (noms de classes, de méthodes, d'essais) est en anglais.

## Se lancer

Il faut le [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0). Linux, macOS ou Windows conviennent pour presque tout.

```sh
git clone https://github.com/JumperBoost/Preau
cd Preau
dotnet build
dotnet test tests/Preau.Core.Tests
dotnet test tests/Preau.App.Tests
```

`Preau.App.Tests` ouvre les vrais écrans sans fenêtre et vérifie qu'aucun texte n'est coupé, dans chaque police et à plusieurs tailles. Pour les regarder :

```sh
PREAU_IMAGES=/tmp/images dotnet test tests/Preau.App.Tests --filter ScreenshotTests
```

Le fichier d'installation se fabrique sous Windows, avec les outils C++ de Visual Studio :

```powershell
./outils/publier.ps1 -Processeur x64
```

> [!CAUTION]
> `Preau.Windows.Tests` et les scripts `outils/essai-*.ps1` modifient vraiment Windows : comptes, réseau, règles de blocage. Ils ne se lancent que sur une machine jetable. GitHub le fait à chaque envoi ; sur un PC, les essais s'ignorent d'eux-mêmes.

## Les essais

| Où | Quoi | Quand en écrire |
|---|---|---|
| `tests/Preau.Core.Tests` | Règles, copies, séance, mises à jour | Pour tout changement du cœur. |
| `tests/Preau.App.Tests` | Écrans et leur enchaînement | Pour un nouvel écran ou un nouveau bouton. |
| `tests/Preau.Windows.Tests` | Appels à Windows, avec les droits du système | Quand le code appelle Windows. |
| `outils/essai-*.ps1` | Le vrai programme, de l'installation au retrait | Quand le comportement ne se voit que sur un PC. |

Un essai porte une phrase qui dit ce que Préau promet : `A_power_cut_that_damaged_the_file_brings_back_the_kept_copy`. Un bug corrigé arrive avec l'essai qui l'aurait montré.

## Écrire du code

- **Simple d'abord.** Pas de couche, d'option ou de paramètre « au cas où ». Une classe, un rôle.
- **Les commentaires disent pourquoi**, en français et en une phrase. Le code dit déjà quoi.
- **Aucun avertissement.** Le projet les traite comme des erreurs. `dotnet format` règle la mise en forme.
- **Compatible AOT** : pas de réflexion. Le JSON passe par `PreauJsonContext`, les appels à Windows par `LibraryImport`.
- **Rien dans le registre de la machine** sans `ChangeJournal`, sinon le retrait ne le remettra pas.
- **Une erreur de Windows n'arrête jamais un contrôle.** Elle est notée dans le journal, et l'élève continue.
- **Peu de bibliothèques.** Préau reste léger parce qu'il en a deux : Avalonia et CommunityToolkit.Mvvm.
- **PowerShell** : ce qu'une personne lance sur son PC marche avec Windows PowerShell 5.1, celui de Windows.

## Écrire pour les écrans

Les lecteurs sont des élèves dyslexiques et des personnes pressées.

- Une idée par phrase, des mots courants, pas de jargon ni d'anglais.
- Un bouton dit ce qu'il fait : « Copier sur la clé », pas « Valider ».
- Un problème s'accompagne de sa cause et de ce qu'il faut faire.
- L'élève ne lit que ce qu'il peut faire lui-même. Ce qui se règle dans Gestion, il le demande à la personne qui s'occupe du PC.
- Ne jamais citer le logiciel ou le cas qui a fait naître une fonction : dire à quoi elle sert.
- Rien ne compte ni ne juge l'élève.
- Chaque écran marche au clavier, dans les deux polices, avec le texte espacé et en thème sombre.

## Écrire l'aide

Le bouton « Aide » ouvre `src/Preau.App/Aide/eleve.html` ou `gestion.html` dans le navigateur, à la page où la personne en est. Ce sont de simples pages : corriger un texte ne demande pas de programmer. Après `dotnet build`, les ouvrir depuis `src/Preau.App/bin/Debug/net10.0/Aide`, où elles ont leurs polices.

- Un écran qui change, ou une nouvelle page : mettre à jour son texte et ses images.
- L'aide de l'élève ne parle pas de ce qui se règle dans Gestion.
- L'aide parle de Préau seulement, pas de LibreOffice ni de ses extensions.

## Proposer un changement

1. Créer une branche : `feat/…`, `fix/…`, `refactor/…` ou `docs/…`.
2. Un commit par idée, écrit `type(sujet): ce que ça change`, en français :

   ```
   feat(copies): choisir la clé quand il y en a plusieurs
   fix(service): se remettre seul d'une erreur
   ```

   Types : `feat`, `fix`, `refactor`, `docs`, `test`, `ci`, `chore`. Sujets habituels : `copies`, `controle`, `gestion`, `installation`, `service`, `blocages`, `aides`, `ecrans`, `maj`.
3. Ouvrir une demande de fusion vers `master`. Dire pourquoi, et ce qui a été essayé pour de vrai.
4. Tous les tests doivent passer. Le job « Fichier d'installation » laisse un installateur à télécharger, pour essayer dans une machine virtuelle.

`master` est toujours prête à être publiée. La préparation d'une version est décrite dans [docs/publier.md](docs/publier.md).

## Les images

Celles du README et de `docs` sont dessinées par les tests, avec des données inventées. Quand un écran change :

```sh
PREAU_DOCUMENTATION="$PWD/docs/images" dotnet test tests/Preau.App.Tests --filter DocumentationImages
```

Celles de l'aide aussi, en clair et en sombre, avec le bouton à trouver entouré ou numéroté :

```sh
PREAU_AIDE="$PWD/src/Preau.App/Aide/images" dotnet test tests/Preau.App.Tests --filter HelpImages
```

Seule `controle.png` est une vraie capture, prise dans une machine virtuelle : elle montre aussi LibreOffice. L'aide en reprend un morceau, `ecrire.png`. Pas de nom de personne, de compte ou d'école dessus.

## Licence

Toute contribution est publiée sous licence [GPL-3.0](LICENSE), comme le reste de Préau. Ne rien copier d'un projet dont la licence ne le permet pas : le Cartable Fantastique, par exemple, ne peut pas être ajouté au dépôt.
