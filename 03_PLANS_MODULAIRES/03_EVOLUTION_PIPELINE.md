# Spécification — Jarvis.Evolution et pipeline de validation

## Objectif
Orchestrer une boucle d'amélioration continue fondée sur des objectifs mesurables et des preuves observables.

## Déclencheurs
- Demande explicite de l'utilisateur.
- Échec récurrent ou limitation détectée.
- Régression de métriques ou dérive de performance.
- Opportunité d'optimisation identifiée à partir des traces.
- Dette technique ou incompatibilité détectée.

## Proposition d'évolution
Une proposition contient : identifiant, objectif, justification, métrique de référence, périmètre, fichiers concernés, dépendances, permissions, risques, budget, critères d'acceptation, plan de test et stratégie de rollback.

## Phases
1. Observer les traces et métriques.
2. Diagnostiquer la cause probable et évaluer les hypothèses.
3. Définir le changement minimal répondant à l'objectif.
4. Créer un snapshot et un ChangeSet dans le workspace.
5. Générer le patch.
6. Exécuter build, tests, analyse statique, audit des permissions et tests de régression en sandbox.
7. Produire un rapport de validation.
8. Remettre au Release Manager une candidate validée.
9. Mesurer le résultat après activation.
10. Enregistrer les observations et décider de conserver, corriger ou rollback.

## Décision de validation
Un échec de compilation, un test obligatoire en échec, une violation de politique, un contrat incompatible ou une limite de ressources dépassée bloque la publication. Les contrôles non exécutés sont indiqués comme tels et ne sont jamais présentés comme réussis.

## Limites
- Pas de boucle de modification illimitée : budgets d'itérations et délais configurés.
- Pas d'auto-élévation de privilèges.
- Pas de modification autonome des critères de validation.
- Les changements au noyau de confiance nécessitent une approbation humaine.
