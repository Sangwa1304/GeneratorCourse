# Spécification — Jarvis.ReleaseManager et Jarvis.RollbackManager

## Objectif
Publier les changements validés sans écraser les versions existantes et restaurer rapidement une version saine en cas de régression.

## Manifeste de release
Une release contient : identifiant unique, version moteur, versions des capacités, commit/source snapshot, empreintes des artefacts, dépendances, versions de contrats, rapports de build/tests/audit, date de création et état de publication.

## Déploiement
1. Vérifier l'intégrité des artefacts et la provenance.
2. Vérifier les prérequis et compatibilités.
3. Installer la release dans un dossier immuable.
4. Préparer les données et migrations réversibles.
5. Activer par basculement contrôlé du pointeur de release.
6. Redémarrer le host si nécessaire via un launcher indépendant.
7. Exécuter les health checks et tests de fumée.
8. Promouvoir la release comme version saine ou déclencher le rollback.

## Rollback
- Le dernier pointeur known-good est conservé hors du workspace modifiable par l'agent.
- Le rollback restaure code, manifeste et configuration compatible.
- Les migrations de données doivent être réversibles ou accompagnées d'une sauvegarde restaurable.
- La procédure de rollback est testée régulièrement.
- Une release défaillante et ses traces restent disponibles pour diagnostic.

## Critères d'acceptation
- Aucun artefact non validé n'est activable.
- Un déploiement interrompu ne laisse pas un pointeur actif incohérent.
- Le rollback restaure la version précédente et passe les health checks.
- L'agent ne peut pas supprimer le dernier artefact connu comme sain.
