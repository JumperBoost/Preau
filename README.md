<p align="center"><img src="docs/images/logo.svg" width="96" alt=""></p>

<h1 align="center">Préau</h1>

<p align="center"><strong>Place aux idées.</strong></p>

Pour certains élèves, écrire à la main demande tellement d'efforts qu'il n'en reste plus pour réfléchir. L'ordinateur les aide beaucoup, mais le jour d'un contrôle, il pose question : et Internet ? et si la copie se perd ?

Préau s'occupe de tout ça. L'élève retrouve les aides dont il a besoin, et rien de ce qui pourrait le distraire. Son travail est gardé au fur et à mesure, et le professeur repart avec la copie.

**En pratique** : Préau fonctionne sur Windows 11, avec LibreOffice. Il est gratuit et son code est ouvert.

![L'élève choisit son contrôle : Contrôle, Sans correcteur ou Maths](docs/images/choix.png)

## Un contrôle avec Préau

1. **L'élève ouvre le compte Examen** de son PC et choisit le type de contrôle, avec le professeur si besoin. Si plusieurs élèves se partagent le PC, il commence par choisir son nom.
2. **Une feuille blanche l'attend.** Il écrit dans LibreOffice, avec ses aides : correcteur, syllabes en couleur, lecture à voix haute. En haut de l'écran, une étiquette dit quel contrôle est ouvert, à quelle heure la copie a été enregistrée, et depuis combien de temps il travaille.

   ![Une copie dans LibreOffice, les syllabes en couleur, et l'étiquette de Préau en haut de l'écran](docs/images/controle.png)

3. **Il clique sur « Terminer ».** Préau garde la copie sur le PC. Si le professeur a donné une clé USB, il y dépose aussi la copie et son PDF, puis vérifie qu'ils se relisent.

![La copie est enregistrée, et la clé du professeur est prête](docs/images/fin.png)

Pendant ce temps, Internet est coupé et seuls les logiciels prévus s'ouvrent. Si le PC s'éteint, l'élève retrouve sa copie en le rallumant. Le compte Examen est remis à neuf à chaque fois, et le compte habituel de l'élève ne change pas.

![Préau dans le compte habituel : commencer un contrôle, ou relire ses copies](docs/images/eleve.png)

Dans ce compte habituel, l'élève retrouve ses copies et choisit ce qui l'arrange : la police, l'espacement, le thème, et un chronomètre en minutes, avec les secondes, ou masqué.

## Pour la personne qui prépare le PC

![Gestion : les modes, les copies et la trousse d'aides](docs/images/gestion.png)

**Gestion** réunit tout ce qui se règle : les élèves, les types de contrôle, les aides de chacun, les logiciels permis, les copies. Une copie supprimée reste 30 jours dans la corbeille. Préau essaie lui-même chaque type de contrôle, une fois par jour et après chaque mise à jour de Windows, et dit clairement ce qui manque.

Un bouton « Aide » ouvre le mode d'emploi, dans Gestion comme dans le compte de l'élève. Chacun a le sien. Il s'ouvre sans Internet, garde la police choisie, et se lit à voix haute.

<table>
  <tr>
    <td width="50%"><img src="docs/images/modes.png" alt="Un tableau : une ligne par aide, une colonne par type de contrôle"></td>
    <td width="50%"><img src="docs/images/trousse.png" alt="Toutes les aides, avec un bouton pour installer celles qui manquent"></td>
  </tr>
  <tr>
    <td>Cocher ce que chaque contrôle permet.</td>
    <td>Installer une aide en un clic, ou ajouter la sienne.</td>
  </tr>
</table>

Préau a été pensé pour des élèves dyslexiques et dysorthographiques qui ont un PAP, un PPS ou un PAI. Rien n'empêche de s'en servir pour un autre besoin.

## Installer

Il faut Windows 11, version 25H2 ou plus récente, et un compte administrateur.

1. Télécharger `Preau-Installation-x64.exe` dans la [dernière version](https://github.com/JumperBoost/Preau/releases/latest), puis l'ouvrir.
2. Windows peut afficher « Windows a protégé votre ordinateur » : Préau ne paie pas de certificat. Choisir « Informations complémentaires », puis « Exécuter quand même ».
3. Faire ses choix, relire le récapitulatif, puis cliquer sur « Installer ». Rien ne change sur le PC avant ce bouton.

Si le contrôle intelligent des applications de Windows est activé, il refuse Préau. L'installation le dit et montre où le régler.

**Mises à jour.** Préau cherche ses nouvelles versions tout seul et les installe quand personne ne s'en sert, jamais pendant un contrôle.

**Retirer.** Paramètres de Windows, Applications, Applications installées, Préau, Désinstaller. Windows redevient comme avant, et les copies peuvent être gardées. LibreOffice reste installé.

## Bon à savoir

- **Préau ne surveille personne.** Il ne filme pas, n'enregistre pas l'écran et n'envoie rien. Il ne va sur Internet que pour ses mises à jour et les aides demandées.
- **Il ne remplace pas l'accord de l'établissement.** Pour le brevet et le bac, seule la décision d'aménagement compte.
- **Il n'empêche pas de tricher avec un autre appareil.** Il rend l'ordinateur de l'élève aussi simple qu'une feuille, pas plus.
- **« Sans calculatrice » a une limite.** Les calculatrices sont fermées, mais LibreOffice sait encore calculer dans un tableau. Le professeur peut le voir à l'écran.

Ce que Préau bloque, et ce qu'il ne bloque pas, est détaillé dans [SECURITY.md](SECURITY.md).

## Participer

[![Tests](https://github.com/JumperBoost/Preau/actions/workflows/tests.yml/badge.svg?branch=master)](https://github.com/JumperBoost/Preau/actions/workflows/tests.yml) [![Veille](https://github.com/JumperBoost/Preau/actions/workflows/veille.yml/badge.svg)](https://github.com/JumperBoost/Preau/actions/workflows/veille.yml) [![Licence GPL-3.0](https://img.shields.io/badge/licence-GPL--3.0-2a4bc4)](LICENSE)

Un problème, une idée, une aide qui manque ? [Ouvrir une demande](https://github.com/JumperBoost/Preau/issues/new/choose). Pas besoin de savoir programmer.

Pour le code :

| À lire | Pour |
|---|---|
| [CONTRIBUTING.md](CONTRIBUTING.md) | Compiler, essayer, proposer un changement. |
| [docs/architecture.md](docs/architecture.md) | Comprendre comment Préau fonctionne, et pourquoi il tient bon. |
| [docs/maintenir.md](docs/maintenir.md) | Suivre Windows et LibreOffice, ajouter une aide ou un logiciel. |
| [docs/publier.md](docs/publier.md) | Préparer et publier une version signée. |

## Licences

Préau est un logiciel libre, sous licence [GPL-3.0](LICENSE).

- Police [Luciole](https://luciole-vision.com), © Laurent Bourcellier et Jonathan Perez, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/deed.fr).
- Police [OpenDyslexic](https://opendyslexic.org), licence SIL OFL.
- LibreOffice, Grammalecte, LireCouleur et le Cartable Fantastique ont chacun leur licence. Préau ne les contient pas : il les télécharge chez leurs auteurs, ou la personne qui prépare le PC fournit le fichier.
