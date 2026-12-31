# Publier une version

Une version est préparée par GitHub, puis publiée par une personne. Rien ne part sans ce dernier clic.

## Préparer

1. Travailler sur une branche `feat/version-0.2.0`.
2. Changer `<Version>` dans `Directory.Build.props`.
3. Écrire les nouveautés dans `docs/versions/v0.2.0.md`. Ce texte s'affiche tel quel sur la page de la version : dire en phrases courtes ce qui change pour l'élève.
4. Refaire les images si des écrans ont changé (voir [CONTRIBUTING.md](../CONTRIBUTING.md#les-images)).
5. Attendre que tous les [tests](https://github.com/JumperBoost/Preau/actions/workflows/tests.yml) passent, puis essayer dans une machine virtuelle ([liste](#avant-de-publier)).
6. Fusionner dans `master`.

## Fabriquer le brouillon

Lancer [Publication](https://github.com/JumperBoost/Preau/actions/workflows/publication.yml) avec « Run workflow », sur `master`. Il compile, signe, vérifie que Préau acceptera la mise à jour, puis dépose un brouillon dans les [versions](https://github.com/JumperBoost/Preau/releases). Le relancer remplace le brouillon.

## Publier

Ouvrir le brouillon avec le crayon, le relire, puis cliquer sur « Publish release » en bas de la page. Garder l'étiquette et les trois fichiers. Les PC le trouvent dans la journée.

Une version publiée ne se modifie pas : en cas de problème, publier la suivante. En attendant, cocher « Set as a pre-release » sur la mauvaise version : les PC qui ne l'ont pas encore trouvent alors celle d'avant.

## Avant de publier

GitHub essaie l'installation, les blocages, la mise à jour et le retrait sous Windows 11 Entreprise. Il ne peut pas tout voir. À faire dans une machine virtuelle sous Windows 11 **Famille**, puis sur un vrai PC si possible :

- [ ] Installer, avec et sans LibreOffice.
- [ ] Un contrôle dans chaque mode, jusqu'à la clé USB.
- [ ] Essayer d'en sortir : Explorateur, Paramètres, programmes de Windows, Internet.
- [ ] Couper la machine pendant un contrôle, puis reprendre.
- [ ] Mettre à jour depuis la version précédente, avec des copies dedans.
- [ ] Retirer Préau : comptes, règles et raccourcis partis, copies gardées.

## La liste des logiciels

Quand Windows ajoute un programme gênant ou change un chemin, il suffit souvent de publier une nouvelle liste.

1. Modifier `src/Preau.Core/Locking/software.json` et **augmenter `version`** : Préau ignore une liste qui n'est pas plus récente.
2. Fusionner dans `master`.
3. Lancer [Liste des logiciels](https://github.com/JumperBoost/Preau/actions/workflows/liste-logiciels.yml). Elle est publiée tout de suite, dans une préversion nommée « logiciels ».

## La clé de signature

`outils/creer-cle.ps1` crée une paire de clés, avec le PowerShell livré avec Windows. La clé publique va dans `TrustedKeys.cs`. La clé privée va dans le secret `PREAU_CLE_SIGNATURE` du dépôt, et dans un gestionnaire de mots de passe.

- **La changer** : publier d'abord une version qui connaît l'ancienne et la nouvelle clé, attendre que les PC l'aient, puis changer le secret.
- **Perdue** : les PC déjà installés n'accepteront plus de mise à jour, il faudra réinstaller à la main.
- **Volée** : la remplacer aussitôt, et le dire sur la page du projet.
