# Architecture — Jarvis System Engine autonome et auto-évolutif

## 1. Objectif

Jarvis doit pouvoir apprendre à étendre ses capacités et à faire évoluer son propre logiciel. Il peut travailler sur le code C#/.NET du moteur et sur ses fonctionnalités Python. Il ne doit pas être conçu comme un système omniscient : il doit savoir reconnaître ses limites, formuler un besoin, construire une réponse testable et apprendre de son résultat.

## 2. Deux boucles complémentaires

### Boucle opérationnelle

`Perception -> Décision -> Guardrails -> Action -> Vérification -> Mémoire/Trace`

Elle exécute les missions utilisateur et les tâches système. C# reste l'autorité déterministe ; le LLM ne détient ni les handles Windows ni le contrôle direct du cycle de vie.

### Boucle d'évolution

`Observation -> Diagnostic -> Proposition -> Workspace -> Build -> Tests/Audit -> Staging -> Release -> Health check -> Learning`

Elle améliore le moteur et son catalogue de capacités sans interrompre ni modifier directement le runtime actif.

## 3. Domaines de responsabilité

- **Runtime Control (C#)** : permissions, budgets, supervision des processus, arrêt d'urgence, contrôle des déploiements, vérification et état.
- **Evolution Engine** : priorisation des opportunités, création de propositions, orchestration du pipeline et évaluation des résultats.
- **Workspace Manager** : accès au dépôt de travail, snapshots, contrôle des chemins, diff, gestion des branches et prévention des écritures hors périmètre.
- **Code Analysis** : analyse syntaxique, dépendances, appels, contrats et impact potentiel.
- **Code Generation** : génération de patchs explicites, petits et traçables ; aucune exécution implicite.
- **Build System / Test Engine** : compilation .NET, validation Python, tests unitaires/intégration, tests de contrat, sécurité et régression.
- **Capability Manager** : cycle de vie des outils Python et extensions .NET.
- **Release Manager** : publication immuable, manifeste, empreintes, activation contrôlée.
- **Rollback Manager** : retour à la version connue comme saine.
- **Learning Engine** : évaluation des résultats, provenance, confiance, incidents et recommandations.

## 4. Flux opérationnel

```text
SystemDirective
   |
SafetyAndControl (KillSwitch / ExecutionGate / Watchdog / Policy)
   |
AutonomyLoop
   +--> Perception --> BrainGateway --> PlanGuardrails
   |                                  |
   |                                  v
   |                      ActionRouter (C# / Python)
   |                                  |
   |                      PostActionVerifier
   |                                  |
   +--------------------> Memory + FlightRecorder
                                      |
                                      v
                              Learning Engine
```

## 5. Flux d'auto-évolution

```text
Performance signals / user goal / detected limitation
                         |
                         v
               Evolution Trigger
                         |
                         v
               Diagnosis & Impact Analysis
                         |
                         v
                Evolution Proposal
      (goal, scope, files, dependencies, risks,
       permissions, budgets, acceptance criteria)
                         |
                         v
                 Workspace Snapshot
                         |
                         v
               Patch / Code Generation
                         |
                         v
             Isolated Build & Test Sandbox
        (compile, unit, integration, contract,
         security, regression, resource limits)
                         |
                 Validation Decision
                   /           \
                REJECT         PASS
                  |              |
           Diagnose/revise       v
                           Immutable Candidate
                                  |
                                  v
                         Staged Deployment
                                  |
                                  v
                         Health Monitoring
                           /          \
                        Healthy     Degraded
                           |            |
                           v            v
                        Promote      Rollback
                           |
                           v
                     Outcome Evaluation
                           |
                           v
                    Learning & Memory
```

## 6. Modification du moteur C# et des capacités Python

### C#/.NET

Jarvis peut modifier les sources du moteur dans le workspace, ajouter ou retirer des projets/modules, modifier les contrats et refactoriser l'architecture. Toute modification doit produire un diff, un impact analysis, une compilation reproductible, des tests et une release. Les mises à jour profondes du runtime sont activées par un processus de redémarrage/relancement contrôlé, pas par remplacement de DLL chargées en mémoire.

### Python

Une capacité Python est un paquet versionné, décrit par un manifeste. Le Capability Manager prend en charge :
- création et installation ;
- mise à jour vers une nouvelle version ;
- activation/désactivation ;
- retrait logique puis purge contrôlée ;
- vérification des dépendances et compatibilités ;
- retour à une version précédente.

Les workers utilisent un protocole JSON versionné sur stdin/stdout. stdout est réservé aux messages de protocole ; logs et diagnostics passent sur stderr ou vers un canal de journalisation dédié.

## 7. Contrat minimal d'une capacité

Chaque manifeste doit définir :
- `id` stable et `version` sémantique ;
- `kind` (python ou dotnet-extension) et point d'entrée ;
- description et cas d'usage ;
- schéma d'entrée/sortie et version de protocole ;
- dépendances et compatibilité moteur ;
- permissions explicites (fichiers, réseau, processus, UI, secrets) ;
- limites CPU, mémoire, durée, taille d'entrée/sortie ;
- empreinte des artefacts et provenance ;
- commandes et résultats de tests ;
- état du cycle de vie.

## 8. Sécurité : noyau de confiance

Le noyau de confiance comprend au minimum le bootstrapper, KillSwitch, ExecutionGate, Policy Enforcement, vérification d'intégrité, Release Manager et Rollback Manager. Ces mécanismes sont protégés par des permissions distinctes et une validation externe.

Jarvis peut proposer une évolution de ces composants, mais ne peut pas :
- désactiver le KillSwitch ou contourner l'ExecutionGate ;
- s'octroyer des privilèges administrateur ;
- modifier ses politiques de permissions pour élargir ses propres droits ;
- publier un artefact non validé ;
- effacer les traces ou supprimer le dernier point de restauration ;
- modifier silencieusement les critères de validation.

Une évolution du noyau de confiance exige une approbation humaine explicite, un plan de récupération indépendant et des tests dédiés.

## 9. Politiques d'autonomie

- `ObserveOnly` : analyse et propositions uniquement.
- `Assisted` : construction et validation automatisées ; approbation avant activation.
- `AutonomousBounded` : autonomie dans un périmètre, des budgets et des permissions préautorisés ; publication uniquement si toutes les politiques sont satisfaites.

L'autonomie proactive peut générer des propositions à partir des métriques et incidents. Elle ne doit pas produire des modifications sans objectif mesurable, justification, tests et possibilité de retour arrière.

## 10. Déploiement et rollback

Une release contient un identifiant, une version, un manifeste, les empreintes des artefacts, les résultats de tests, les dépendances et les exigences runtime. Le déploiement suit : préparation, vérification, staging, activation, health check, promotion ou rollback.

Le rollback doit être testé périodiquement. Les données d'état et migrations doivent être compatibles avec le retour arrière ; les migrations irréversibles sont interdites sans sauvegarde et procédure de restauration vérifiée.

## 11. Apprentissage

Le Learning Engine distingue :
- observations brutes et temporaires ;
- épisodes d'exécution ;
- faits vérifiés avec provenance ;
- hypothèses et confiance ;
- règles validées par des tests ;
- métriques de performance avant/après.

Une modification n'est considérée comme bénéfique qu'après mesure en conditions contrôlées et observation post-déploiement. Les échecs sont conservés comme données de diagnostic, sans être automatiquement transformés en faits.

## 12. Ordre recommandé d'implantation

1. Contrats et modèles de données versionnés.
2. Workspace Manager et snapshots/diffs.
3. Capability Manager Python (install/update/disable/remove).
4. Build et Test Pipeline isolés.
5. Release Manager et Rollback Manager.
6. Evolution Engine et génération de patchs C#.
7. Learning Engine et déclenchement proactif.
8. Extensions avancées et refactorisation modulaire du runtime.

Les composants listés sont des spécifications de conception. Leur présence dans cette documentation ne signifie pas qu'ils sont déjà implémentés.
