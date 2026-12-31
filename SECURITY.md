# Sécurité

## Signaler une faille

Passer par [un signalement privé](https://github.com/JumperBoost/Preau/security/advisories/new) sur GitHub, plutôt que par une demande publique. Dire la version de Préau, celle de Windows, et les étapes pour reproduire. Aucun nom d'élève ni de compte n'est utile.

Préau est tenu par des bénévoles : une réponse peut prendre quelques jours. Seule la dernière version reçoit des corrections, et elle s'installe toute seule.

## Contre quoi Préau protège

Préau vise un élève ordinaire, dans une classe, avec un professeur. Son but est qu'un contrôle sur ordinateur soit aussi juste qu'un contrôle sur papier.

| Situation | Protection |
|---|---|
| Ouvrir un navigateur, un jeu, un dictionnaire, une calculatrice | Seuls les logiciels du mode s'ouvrent. |
| Chercher sur Internet, partager un téléphone en USB ou en Wi-Fi | Les cartes réseau sont coupées, et le compte Examen n'a droit à aucun trafic. |
| Passer sur son compte habituel pendant le contrôle | Internet y reste coupé. |
| Préparer des fichiers d'avance | Le compte Examen est vide à chaque ouverture, et n'ouvre ni les anciennes copies, ni les dossiers partagés du PC, même en tapant leur chemin. |
| Connaître le mot de passe d'un administrateur | Windows refuse les demandes d'administrateur dans le compte Examen. |
| Éteindre le PC pour effacer ou recommencer | La copie est retrouvée, la séance aussi. |

## Ce que Préau ne peut pas empêcher

- **Un administrateur du PC.** Il peut arrêter le service, et c'est voulu : le PC appartient à la famille ou à l'école.
- **Un PC démarré sur une clé, ou ouvert.** Préau ne chiffre rien. BitLocker, ou le chiffrement de l'appareil, répond à ce besoin.
- **Un autre appareil**, un papier, un voisin.
- **Ce qui est sur la clé USB.** Elle est entièrement visible, pour que le professeur puisse donner un sujet. À lui de dire quelle clé est permise.
- **Calculer dans LibreOffice.** Même « sans calculatrice », un tableau sait faire une somme.
- **Un fichier caché loin dans Windows.** Un élève qui connaît bien Windows peut changer les droits d'un dossier, ou se servir d'un dossier technique, puis taper le chemin exact.
- **Les premiers instants.** Une protection qui réagit à une fenêtre ouverte met jusqu'à deux secondes.

Si un élève contourne une protection, l'étiquette et le professeur restent la meilleure réponse. Préau préfère toujours laisser écrire plutôt que bloquer un élève honnête.

## Ce que Préau change dans Windows

Un compte « Examen », un service, des règles AppLocker pour ce seul compte, quelques réglages d'accueil, et un refus d'accès aux dossiers partagés du PC. Tout est noté, et remis comme avant au retrait. Voir [docs/architecture.md](docs/architecture.md#changer-windows-puis-le-remettre-comme-avant).

## Mises à jour

- L'adresse et la clé publique sont dans le programme. Un fichier sans signature valable n'est jamais gardé, même s'il vient de GitHub.
- La clé privée n'existe que dans les secrets de GitHub et dans le coffre de la personne qui publie. Aucun workflow lancé par une demande de fusion n'y a accès.
- L'installateur téléchargé attend dans un dossier que seul un administrateur peut modifier.
- LibreOffice n'est installé que s'il est signé par la Document Foundation. Les extensions proposées sont vérifiées par leur empreinte.

## Données personnelles

Rien ne quitte le PC. Le rapport de panne se lit avant d'être envoyé, et les noms de comptes, d'élèves et de fichiers y sont cachés. Le journal ne contient jamais ce que l'élève écrit.
