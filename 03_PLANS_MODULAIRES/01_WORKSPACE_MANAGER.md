# Spécification — Jarvis.Workspace

## Objectif
Fournir à l'Evolution Engine un espace de travail contrôlé pour lire, créer, modifier, comparer et organiser le code C# et Python sans accès en écriture au runtime actif.

## Responsabilités
- Résoudre les chemins à partir d'une racine autorisée et refuser les chemins sortant de cette racine.
- Créer des snapshots identifiés avant chaque changement.
- Produire des diffs lisibles et des ChangeSets traçables.
- Appliquer les patchs de manière atomique dans le workspace.
- Maintenir l'historique des propositions et leur statut.
- Exclure secrets, artefacts temporaires et fichiers non autorisés des snapshots.

## Interfaces conceptuelles
- `IWorkspaceReader` : lecture de fichiers et métadonnées.
- `IWorkspaceWriter` : création et modification dans les zones autorisées.
- `IWorkspaceSnapshotService` : snapshots et restauration de workspace.
- `IChangeSetService` : diff, validation de périmètre et application atomique.

## Garde-fous
- Allowlist de racines et extensions, denylist des fichiers sensibles.
- Normalisation des chemins et protection contre les liens symboliques/junctions sortant du workspace.
- Limites de taille, nombre de fichiers et volume total modifié.
- Contrôle de concurrence et détection des modifications concurrentes.
- Journalisation de l'identité de la proposition et de chaque écriture.
- ACL Windows dédiées ; le runtime actif est en lecture seule pour l'agent.

## Tests d'acceptation
- Une tentative de traversée de chemin est rejetée.
- Une modification hors workspace est rejetée.
- Un snapshot restaure exactement l'état antérieur.
- Un ChangeSet concurrent ou fondé sur une version obsolète est rejeté.
- Les secrets et fichiers exclus ne sont pas copiés dans les snapshots.
