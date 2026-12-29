# Préau

Préau prépare un PC Windows 11 pour les contrôles en classe d'un élève qui a besoin d'aides (PAP, PPS, PAI) : l'élève garde son traitement de texte et ses aides, Internet et les logiciels non autorisés sont coupés, et sa copie est toujours gardée.

> **En construction.** Seul le cœur du programme existe. Il n'y a encore rien à installer.

## Ce que fera Préau

- **Trois modes** au départ, modifiables : Contrôle, Sans correcteur, Maths.
- **Un bandeau** toujours visible, pour que le professeur sache quel mode est ouvert.
- **Des copies protégées** : enregistrées chaque minute, gardées après une panne, copiables sur la clé du professeur.
- **Un écran de gestion** pour un parent, un accompagnant ou l'étudiant lui-même.
- **Des mises à jour automatiques et signées**, jamais pendant un contrôle.

## Pour les développeurs

Il faut le [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0).

```sh
dotnet test
```

Un essai ouvre un vrai LibreOffice. Il est ignoré, sauf si `PREAU_SOFFICE` donne le chemin de `soffice` :

```sh
PREAU_SOFFICE=/usr/bin/soffice dotnet test
```

| Dossier | Contenu |
|---|---|
| `src/Preau.Core` | Réglages, modes, copies, LibreOffice, vérification des mises à jour. Sans dépendance à Windows. |
| `src/Preau.Core/Aids/catalog.json` | Les aides connues. En ajouter une ne demande pas de code. |
| `tests/Preau.Core.Tests` | Tests du cœur. |

Les extensions LibreOffice comme Grammalecte, LireCouleur ou le Cartable Fantastique ont chacune leur licence. Préau ne les distribue pas : l'administrateur fournit les fichiers `.oxt`.

## Licence

[GPL-3.0](LICENSE)
