# Préau

Préau prépare un PC Windows 11 pour les contrôles en classe d'un élève qui a besoin d'aides (PAP, PPS, PAI). L'élève garde son traitement de texte et ses aides, Internet et les autres logiciels sont coupés, et sa copie est toujours gardée.

> **Version d'essai.** Préau n'a pas encore servi en classe. L'essayer à la maison, avec l'élève, avant un vrai contrôle.

![Choix du mode par l'élève](docs/images/eleve-1-choix.png)

## Ce que fait Préau

- **Un compte Windows réservé aux contrôles**, remis à neuf à chaque ouverture. Le compte habituel de l'élève ne change pas.
- **Internet coupé jusqu'à la fin**, même en passant sur le compte habituel de l'élève. Seul un compte administrateur le retrouve.
- **Trois modes**, modifiables : Contrôle, Sans correcteur, Maths.
- **Une étiquette toujours visible**, pour que le professeur sache quel mode est ouvert et depuis quand.
- **Des copies protégées** : enregistrées chaque minute, retrouvées après une panne, copiées et relues sur la clé du professeur.
- **Un bouton « Lire »** dans LibreOffice, avec les voix de Windows et sans Internet.
- **Gestion**, pour un parent, un accompagnant ou l'étudiant lui-même : modes, aides, copies, réglages.
- **Des mises à jour signées**, jamais pendant un contrôle.

![Gestion](docs/images/gestion-0-accueil.png)

## Installer

Il faut Windows 11 25H2 ou plus récent, et un compte administrateur.

1. Télécharger `Preau-Installation-x64.exe` dans la [dernière version](https://github.com/JumperBoost/Preau/releases/latest).
2. L'ouvrir. Windows peut afficher « Windows a protégé votre ordinateur », car Préau ne paie pas de certificat : choisir « Informations complémentaires », puis « Exécuter quand même ».
3. Suivre les quatre étapes. Préau propose d'installer LibreOffice et les aides, puis essaie chaque mode.

Si le contrôle intelligent des applications de Windows est activé, il refuse Préau. L'installation le signale et montre où le régler.

## Retirer

Paramètres, Applications, Applications installées, Préau, Désinstaller. Préau remet Windows comme avant et propose de garder les copies. LibreOffice reste installé.

## Ce que Préau ne fait pas

- Il ne surveille personne : ni capture, ni enregistrement de l'écran, ni envoi de données. Il ne se connecte à Internet que pour chercher ses mises à jour et télécharger les aides demandées.
- Il ne remplace pas l'accord de l'établissement. Pour le brevet et le bac, seule la décision d'aménagement compte.
- Il n'empêche pas de tricher avec un autre appareil.
- « Sans calculatrice » ferme les calculatrices, mais LibreOffice sait encore calculer : dans un classeur, ou avec une formule dans un tableau. Le professeur peut le voir à l'écran.

## Pour les développeurs

Il faut le [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0). Les essais qui changent Windows tournent sur GitHub : ne jamais les lancer sur son propre PC.

```sh
dotnet test tests/Preau.Core.Tests
dotnet test tests/Preau.App.Tests
```

| Dossier | Contenu |
|---|---|
| `src/Preau.Core` | Réglages, modes, copies, LibreOffice, mises à jour. Sans dépendance à Windows. |
| `src/Preau.Core/Aids/catalog.json` | Les aides connues. En ajouter une ne demande pas de code. |
| `src/Preau.Core/Locking/software.json` | Les logiciels permis et bloqués dans tous les modes. |
| `src/Preau.Windows` | Compte, blocages, Internet, service. |
| `src/Preau.App` | Tous les écrans. |
| `src/Preau.Setup` | Le fichier d'installation. |
| `outils` | Fabriquer, signer et essayer une version. |

Pour préparer une version, écrire ses nouveautés dans `docs/versions/v0.2.0.md`, puis lancer [Publication](https://github.com/JumperBoost/Preau/actions/workflows/publication.yml) avec « Run workflow ». GitHub crée un brouillon signé dans les [versions](https://github.com/JumperBoost/Preau/releases), qu'une personne relit et publie.

## Licences

Préau est un logiciel libre, sous licence [GPL-3.0](LICENSE).

- Police [Luciole](https://luciole-vision.com), © Laurent Bourcellier et Jonathan Perez, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/deed.fr).
- Police [OpenDyslexic](https://opendyslexic.org), licence SIL OFL.
- LibreOffice, Grammalecte, LireCouleur et le Cartable Fantastique ont chacun leur licence. Préau ne les contient pas : il les télécharge chez leurs auteurs, ou l'administrateur fournit le fichier.
