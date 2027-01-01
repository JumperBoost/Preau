# Maintenir Préau dans le temps

Préau dépend de Windows et de LibreOffice, qui changent sans lui. Cette page dit comment on s'en aperçoit, et quoi faire.

## La veille

Le workflow [Veille](https://github.com/JumperBoost/Preau/actions/workflows/veille.yml) tourne chaque mercredi, sans rien demander à personne :

| Étape | Ce qu'elle vérifie |
|---|---|
| Téléchargements | Les pages de téléchargement répondent, LibreOffice propose une version, chaque extension a toujours la même empreinte. |
| Tests | Toute la suite, sur le Windows 11 à jour de GitHub et avec le LibreOffice du jour : installation, filtre, Internet, lecture à voix haute, mise à jour, retrait. |

En cas d'échec, il ouvre une demande étiquetée `veille`, avec les étapes en cause. Quand tout repasse, il la ferme.

Dependabot propose à part les mises à jour des bibliothèques et des actions GitHub.

> GitHub arrête les workflows réguliers après 60 jours sans activité sur un dépôt public, et prévient par e-mail. Un clic sur « Enable workflow » suffit pour repartir.

Sur chaque PC, Préau fait sa propre vérification une fois par jour. Un problème y apparaît donc même si la veille n'a rien vu.

**Ce que la veille ne voit pas** : Windows Famille, une vraie clé USB, un écran particulier, l'antivirus d'une école. Les essais dans une machine virtuelle restent utiles avant chaque version.

## Quand quelque chose casse

| Signe | Cause probable | Où corriger |
|---|---|---|
| « L'empreinte a changé » pour une extension | L'éditeur a publié une nouvelle version. | L'essayer, puis mettre la nouvelle empreinte dans `catalog.json`. Elle est dans le résumé de la veille. |
| LibreOffice ne s'installe plus | Le nom du fichier ou les options du MSI ont changé. | `OfficeDownload`, `KitInstaller` |
| La lecture à voix haute échoue | LibreOffice a changé ses scripts Python, ou Windows ses voix. | `src/Preau.Core/LibreOffice/Extension` |
| Un nouveau programme de Windows s'ouvre pendant un contrôle | Une mise à jour de Windows l'a ajouté. | `software.json`, puis [publier la liste](publier.md#la-liste-des-logiciels) |
| Windows affiche un refus à l'ouverture de la session | Un programme lancé par Windows est bloqué. | `software.json`, `openedByWindows` |
| Un logiciel ajouté dans Gestion ne s'ouvre pas, « bloqué par une stratégie de groupe » | Il dessine sa fenêtre avec un composant de Windows, comme WebView2. | `software.json`, `usedByAddedSoftware` |
| Un fichier `.txt` ou une image est refusé, ou Windows demande avec quoi l'ouvrir | Windows a changé sa façon de choisir le logiciel. | `FileTypes`, puis `DesktopTests` |
| Un réglage du compte Examen ne tient plus | Windows a déplacé ou protégé la clé. | `ExamProfile` ; les refus sont dans le journal |

Le journal du service est dans `C:\ProgramData\Preau\Service\journal.txt`. Gestion sait aussi enregistrer un rapport complet, sans nom de personne.

## Ajouter une aide

Une aide est une entrée de `src/Preau.Core/Aids/catalog.json`. Dans la plupart des cas, il n'y a pas de code à écrire.

```json
{
  "id": "mon-aide",
  "name": "Mon aide",
  "description": "Ce qu'elle fait, en quelques mots",
  "kind": "LibreOfficeExtension",
  "extensionNames": ["monaide"],
  "download": { "address": "https://…/monaide.oxt", "sha256": "…" }
}
```

- `kind` vaut `LibreOfficeExtension`, `Program` (avec `paths`) ou `Builtin`, pour un réglage que Préau fait lui-même.
- `site` : la page où trouver un logiciel que Préau n'installe pas lui-même. La trousse y mène s'il manque.
- Un dossier qui porte sa version s'écrit avec une étoile : `%ProgramFiles(x86)%/GeoGebra 5*/GeoGebra.exe`. Le premier chemin trouvé est celui que l'élève ouvre. Les suivants sont les programmes qu'il lance lui-même, comme `javaw.exe` pour GeoGebra : sans eux, sa fenêtre ne s'ouvre pas.
- Les chemins doivent être dans un dossier où l'élève ne peut pas écrire, comme `%ProgramFiles%`. Pour un logiciel ajouté depuis Gestion, `ProgramRights` lit les droits et refuse sinon.
- `canCorrectSpelling` : l'aide corrige l'orthographe, elle est donc refusée dans un mode sans correcteur.
- `calculatorCommands` : les boutons de calculatrice à retirer dans un mode sans calculatrice.
- Vérifier la licence : Préau télécharge chez l'auteur, il ne redistribue rien. Une aide qui ne le permet pas s'ajoute à la main, depuis Gestion.

## Changer les réglages sans perdre ceux des gens

`reglages.json` est lu par des versions plus récentes que celle qui l'a écrit.

- Un champ absent prend sa valeur par défaut, à condition que la propriété soit en `set`, pas en `init`.
- Un champ renommé ou déplacé demande d'augmenter `CurrentSchema` et d'écrire la reprise, avec un essai.
- Un réglage impossible est ignoré et noté dans le journal : un contrôle doit toujours pouvoir s'ouvrir.

## Suivre les versions de Windows

Préau accepte Windows 11 à partir de la 25H2. Quand une nouvelle version sort :

1. L'installer dans une machine virtuelle, avec Préau dedans, et passer la [liste d'avant publication](publier.md#avant-de-publier).
2. Lire la vérification dans Gestion : elle dit tout de suite ce qui n'est plus comme prévu.
3. Regarder les programmes ajoutés dans `C:\Windows\System32`, et compléter `software.json` si l'un d'eux donne accès au reste du PC.
