# Comment Préau fonctionne

Ce document explique les pièces de Préau, le déroulé d'un contrôle et les choix qui le rendent solide. Il parle du pourquoi : le détail est dans le code, commenté en français.

- [Les pièces](#les-pièces)
- [Un contrôle, du début à la fin](#un-contrôle-du-début-à-la-fin)
- [Plusieurs élèves](#plusieurs-élèves)
- [Ce qui protège la copie](#ce-qui-protège-la-copie)
- [Ce qui garde le PC fermé](#ce-qui-garde-le-pc-fermé)
- [Rester en état](#rester-en-état)
- [Changer Windows, puis le remettre comme avant](#changer-windows-puis-le-remettre-comme-avant)
- [Où sont les fichiers](#où-sont-les-fichiers)
- [Les choix, et ce qui a été écarté](#les-choix-et-ce-qui-a-été-écarté)

## Les pièces

```mermaid
flowchart LR
    subgraph eleve [Session de l'élève ou de l'administrateur]
        gestion["Preau.exe<br>Gestion, copies"]
    end
    subgraph examen [Session Examen]
        controle["Preau.exe --controle<br>choix, étiquette, fin"]
        office[LibreOffice et les aides]
    end
    subgraph service [Service Windows, droits du système]
        host["PreauService.exe<br>séance, copies, blocages,<br>vérifications, mises à jour"]
    end
    donnees[("ProgramData\Preau<br>copies, réglages")]
    windows["Windows<br>AppLocker, réseau, comptes"]

    gestion -- canal nommé --> host
    controle -- canal nommé --> host
    controle --> office
    host --> donnees
    host --> windows
```

| Projet | Rôle | Dépend de |
|---|---|---|
| `Preau.Core` | Les règles : modes, séance, copies, profils LibreOffice, mises à jour. Aucun appel à Windows, donc tout s'essaie aussi sous Linux. | rien |
| `Preau.Windows` | Ce qui touche à Windows : comptes, AppLocker, réseau, service, installation. | Core |
| `Preau.Service` | Le service Windows. Une coquille autour de `PreauHost`. | Windows |
| `Preau.App` | Tous les écrans, avec [Avalonia](https://avaloniaui.net). | Core, Windows |
| `Preau.Setup` | Le fichier d'installation, qui contient tout le reste. | App |

Trois idées tiennent l'ensemble :

- **Le service décide, les écrans montrent.** Un écran fermé, planté ou relancé ne change rien à la séance. L'écran demande où en est le contrôle toutes les deux secondes, et le service rouvre l'écran s'il a disparu.
- **Le cœur ne connaît pas Windows.** `ExamController` parle à une interface, `IExamMachine`. En vrai, c'est `WindowsExamMachine`. Dans les essais, c'est un faux PC, avec lequel une coupure de courant prend une milliseconde.
- **Un seul endroit par information.** Les modes, les aides et les logiciels sont des données (`reglages.json`, `catalog.json`, `software.json`), pas du code.

### Le canal

Les écrans et le service échangent des messages JSON sur un canal nommé de Windows (`Preau.Core/Link`). Windows dit au service quel compte appelle : personne ne peut se faire passer pour un autre.

| Demande | Qui peut |
|---|---|
| Où en est la séance, montrer le compte Examen | tous les comptes |
| Commencer, enregistrer, terminer, remettre le chronomètre à zéro | le compte Examen seulement |
| Choisir ses préférences, mettre une copie à la corbeille ou l'en sortir | l'élève, pour ses propres affaires, et un administrateur |
| Supprimer définitivement une copie de la corbeille, créer le compte, installer, vérifier, ouvrir une page, retirer | un administrateur seulement |

Gestion peut être ouverte dans la session de l'élève, avec le mot de passe d'un administrateur. Le navigateur de cet administrateur n'y montrerait qu'une page blanche : c'est donc le service qui ouvre l'aide et les sites, avec le compte de la session.

Un programme qui se connecte sans rien dire, ou sans lire la réponse, est lâché au bout de cinq secondes.

## Un contrôle, du début à la fin

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Choosing: la session Examen s'ouvre
    Choosing --> Working: l'élève choisit son mode
    Working --> Closing: « Terminer », copie vérifiée
    Closing --> Idle: Windows ferme la session
    Working --> Idle: coupure de courant
    note right of Choosing
        copie rendue depuis peu : proposer de la reprendre
        séance interrompue : continuer
    end note
```

1. **Ouverture.** Le service voit la session s'ouvrir, coupe Internet, remet le Bureau à neuf et montre l'écran du choix.
2. **Choix du mode.** S'il y a plusieurs élèves, l'écran demande d'abord qui passe le contrôle. Le service pose le filtre du mode. L'écran copie le profil LibreOffice préparé d'avance pour ce mode, avec ses extensions : l'élève n'attend pas.
3. **Écriture.** LibreOffice enregistre chaque minute. Le service met la copie à l'abri toutes les dix secondes.
4. **Fin.** Une petite extension de LibreOffice enregistre les documents ouverts et fait leur PDF. La copie gardée est comparée, octet par octet, à celle de l'élève. Sur la clé du professeur, le fichier est relu après l'écriture.
5. **Nettoyage.** Rien n'est effacé du compte Examen avant d'avoir été retrouvé à l'identique dans les copies gardées.

## Plusieurs élèves

Un élève est une entrée de `reglages.json` : un nom, et le compte Windows où il retrouve ses copies. Le compte Examen reste commun, parce qu'il est remis à neuf à chaque fois.

- **Chacun chez soi.** Les copies de chaque élève ont leur dossier. Windows ne laisse y entrer que cet élève et les administrateurs, et le service vérifie quel compte demande quoi.
- **Jamais mélangé.** Tant que le travail d'un autre élève est encore dans le compte Examen, le contrôle suivant ne commence pas : l'écran propose de réessayer. C'est le seul cas où Préau fait attendre.
- **Chacun ses préférences.** Une préférence non choisie suit les réglages de Gestion. Un fichier de préférences illisible aussi.
- **La corbeille.** Supprimer une copie la déplace dans `Corbeille`, rangée par élève comme `Copies`. Chacun y récupère les siennes ; seul un administrateur les supprime définitivement. Le service les efface après 30 jours.
- **Le chronomètre** compte depuis un instant noté par le service, donc une panne ou un redémarrage ne l'arrête pas. Il n'est gardé ni avec la copie, ni dans Gestion.
- **Un PC qui avait la 0.1.0** est repris au premier démarrage (`DataUpgrade`) : les réglages d'abord, puis chaque copie séparément. Une copie retenue est reprise au démarrage suivant.

## Ce qui protège la copie

La copie de l'élève compte plus que tout le reste. En cas de doute, Préau la garde et laisse écrire.

- **Écriture en une fois.** Chaque fichier est écrit à côté, forcé sur le disque, puis échangé (`AtomicFile`). Une coupure laisse l'ancien ou le nouveau, jamais un mélange.
- **Deux exemplaires pendant le contrôle** : celui du Bureau et celui du service, que le compte Examen ne peut pas ouvrir.
- **Tous les dossiers comptent.** Un fichier enregistré dans Documents ou Téléchargements est gardé aussi (`WorkFolder`).
- **Une coupure abîme parfois un fichier.** Un document est relu en entier avant d'être jugé bon ; sinon, l'exemplaire gardé revient.
- **Un fichier retenu n'arrête pas les autres.** Il est repris au passage suivant.
- **Aucune erreur de Windows n'arrête une séance.** Elle va dans le journal, et l'élève continue.
- **Les fichiers inconnus sont gardés aussi**, sous le nom « Fichiers retrouvés ».

## Ce qui garde le PC fermé

Plusieurs protections se recouvrent, parce qu'aucune ne suffit seule. Leurs limites sont dans [SECURITY.md](../SECURITY.md).

| Protection | Où | Ce qu'elle fait |
|---|---|---|
| Filtre des logiciels | `SoftwareFilter`, `FilterPolicy` | Des règles AppLocker, pour le seul compte Examen. Seuls les logiciels prévus s'ouvrent. |
| Filet | `ProgramRules`, `TitledWindows` | Ferme un programme interdit que Windows aurait laissé passer, et le dit à l'élève. |
| Internet | `NetworkAdapters`, `UserTrafficBlock` | Coupe les cartes réseau, et interdit tout trafic au compte Examen. |
| Dossiers | `ExplorerWindows`, `ExplorerPlaces` | Ferme la fenêtre de l'Explorateur qui va dans le disque du PC, ou dans les réglages et les outils de Windows. |
| Fichiers préparés | `ClosedPlaces` | Ferme au compte Examen ce qu'un élève a pu ranger ailleurs : « Public », la racine du disque, les autres disques du PC, et les documents glissés dans ProgramData. |
| Bureau et barre des tâches | `WindowsExamMachine.SetShortcuts`, `ClosedPlaces`, `barre-des-taches.xml` | Le Bureau commun est fermé au compte. Préau pose un raccourci par logiciel permis, et ne laisse que l'Explorateur dans la barre. |
| Réglages de Windows | `ExamProfile` | Ne laisse que l'affichage, le son, la souris et la taille du texte. Le panneau de configuration est vide. |
| Mot de passe administrateur | `ElevationBlock` | Windows refuse la demande au lieu de l'afficher. |

L'élève garde un vrai bureau Windows. Un mode « kiosque » aurait été plus fermé, mais une fenêtre bloquée ou une clé illisible y devient un problème sans solution le jour d'un contrôle.

Internet revient tout seul : les filtres disparaissent si le service s'arrête, et Windows rallume les cartes au redémarrage. Une panne de Préau ne laisse jamais un PC sans Internet.

## Rester en état

- **Vérification.** Une fois par jour, et après chaque mise à jour de Windows, le service demande à Windows ce que le compte Examen a le droit d'ouvrir, avec les droits de ce compte (`HealthChecker`, `FilterProbe`). Il essaie aussi Internet, et le trajet complet d'une copie. Rien ne s'affiche à l'écran.
- **Un problème ne bloque pas.** Il est annoncé dans la session habituelle, au choix du mode et dans Gestion, avec un bouton pour le régler. Le contrôle s'ouvre quand même.
- **Mises à jour.** Le service lit `mise-a-jour.json` dans la dernière version publiée sur GitHub, vérifie sa signature, télécharge l'installateur, vérifie son empreinte, puis l'installe quand personne ne se sert de Préau. Si la nouvelle version ne démarre pas, l'ancienne revient.
- **Liste des logiciels.** Elle a sa propre publication signée : quand Windows change, une nouvelle liste suffit, sans nouvelle version.
- **Compte supprimé.** Si quelqu'un supprime le compte Examen dans Windows, Préau le refait.
- **Service arrêté.** Windows le relance, et il retrouve la séance en cours sur le disque.

## Changer Windows, puis le remettre comme avant

Chaque réglage de Windows que Préau modifie passe par `RegistryEditor`, qui note d'abord l'ancienne valeur dans `ChangeJournal`. Le retrait relit ce journal à l'envers. Une coupure au milieu n'est pas grave : tout peut être redemandé.

Les réglages du compte Examen sont écrits dans le registre de ce compte. Ils disparaissent avec lui.

**Règle pour le code** : ne jamais écrire dans le registre de la machine sans passer par ce journal.

## Où sont les fichiers

| Dossier | Contenu | Qui lit | Qui écrit |
|---|---|---|---|
| `Program Files\Preau` | Le programme et l'aide | tous | administrateurs |
| `ProgramData\Preau` | Réglages, vérification, feuille vierge | tous | service, administrateurs |
| `…\Copies` | Un dossier par élève, une copie par séance | l'élève, administrateurs | service, administrateurs |
| `…\Corbeille` | Les copies supprimées depuis moins de 30 jours, par élève | l'élève, administrateurs | service, administrateurs |
| `…\Preferences` | La police, le thème et le chronomètre de chaque élève | tous | service, administrateurs |
| `…\Modeles` | Un profil LibreOffice par mode | tous | service, administrateurs |
| `…\Aides` | Extensions de LibreOffice | tous | service, administrateurs |
| `…\Service` | Journal, séance, installateur téléchargé | service, administrateurs | service, administrateurs |

Si `ProgramData\Preau` existait déjà, créé par un compte ordinaire, il est mis de côté : son contenu n'est jamais lu.

## Les choix, et ce qui a été écarté

| Choix | Pourquoi | Écarté |
|---|---|---|
| .NET 10 compilé d'avance (AOT) | Un installateur d'environ 30 Mo, rien d'autre à installer, un démarrage immédiat. | Un site web local, plus lourd et moins fiable. |
| Avalonia | Des écrans dessinés, identiques partout, qui s'essaient sans Windows. | WinUI et WPF, impossibles à essayer sous Linux. |
| AppLocker par le registre | Marche sur Windows Famille, sans outil d'entreprise. | WDAC, qui vise tout le PC et pas un seul compte. |
| Un compte Windows à part | Le compte de l'élève ne change pas, et l'école voit un vrai changement d'écran. | Verrouiller la session habituelle. |
| Une aide en pages HTML | Elle s'ouvre sans Internet, se lit à voix haute et se corrige sans programmer. | Un PDF, qui ne suit ni la police, ni le thème choisis. |
| Un seul service | Un seul endroit décide, même sans personne devant l'écran. | Des tâches planifiées. |
| Pas de certificat payant | Préau est gratuit. Ses mises à jour sont signées par sa propre clé. | |
