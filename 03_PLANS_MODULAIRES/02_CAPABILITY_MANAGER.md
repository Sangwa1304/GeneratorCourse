# Spécification — Jarvis.CapabilityManager

## Objectif
Gérer le cycle de vie des capacités .NET : génération, compilation, test de lancement, activation, désactivation, mise à jour et retrait. Les workers Python restent prévus par le contrat, mais ne sont pas implémentés par ce jalon.

## Contrat du manifeste (version 1)
Chaque capacité déclare :
- `id`, `version`, `kind`, `entryPoint`, `description` ;
- `protocolVersion`, `inputSchema`, `outputSchema` ;
- `dependencies`, `permissions` ;
- `resourceLimits` : délai maximal et budget mémoire déclaratif ;
- `compatibility` : version minimale de l'hôte et protocole ;
- `tests` : identifiants et descriptions des contrôles attendus ;
- `artifactHash` : empreinte SHA-256 de l'assembly ;
- `lifecycleState` : état courant.

## États du cycle de vie
- `Candidate` : proposition générée, non compilée.
- `Compiled` : assembly produit et empreinte inscrite dans le manifeste ; lancement normal interdit.
- `Tested` : chargement, instanciation et initialisation réussis.
- `Staged` : version préparée pour activation.
- `Active` : capacité autorisée pour l'usage normal.
- `Disabled`, `Deprecated`, `Removed` : états de gestion ultérieure.

Une compilation réussie ne vaut jamais validation fonctionnelle. Le passage `Compiled -> Tested` est effectué uniquement après le test de lancement du runtime.

## Contrat d'initialisation
`ICapability.InitializeAsync(CancellationToken)` est le point d'entrée d'initialisation. Son implémentation par défaut est sans effet afin de préserver la compatibilité des capacités existantes. Une capacité peut y vérifier sa configuration, ses dépendances et ses ressources, puis lever une exception si elle ne peut pas démarrer.

Le test de lancement vérifie :
1. la présence du binaire et du manifeste ;
2. la cohérence de l'identifiant, du point d'entrée et de l'état ;
3. l'intégrité SHA-256 de l'assembly ;
4. l'existence d'une seule implémentation concrète de `ICapability` ;
5. la création de l'instance et la cohérence de son nom/description ;
6. l'exécution réussie de `InitializeAsync` ;
7. la transition atomique du manifeste vers `Tested`.

## Opérations prévues
- `CreateCandidate` : enregistre une capacité non exécutable.
- `Build` : compile et produit un manifeste en état `Compiled`.
- `TestLaunch` : réalise les contrôles ci-dessus et passe à `Tested`.
- `Install` / `Stage` : installe une version validée dans un répertoire versionné.
- `Enable` / `Disable` : modifie l'état après vérification des dépendances et tâches en cours.
- `Update` : installe une nouvelle version côte à côte, puis prépare un basculement atomique.
- `Rollback` : réactive la dernière version connue comme saine.
- `Remove` : vérifie les dépendances, conserve l'historique puis purge selon la politique.

## Limites actuelles à ne pas confondre avec des garanties
- Les permissions, schémas d'entrée/sortie, dépendances et limites CPU/mémoire sont décrits dans le manifeste mais leur enforcement complet reste à implémenter.
- `InitializeAsync` et le chargement d'une extension .NET s'exécutent dans le processus Jarvis. Ce test ne constitue pas une sandbox.
- Le timeout et le budget mémoire déclarés ne sont pas encore appliqués au runtime.
- Les tests listés dans `tests` sont des métadonnées à ce stade ; seul le test de lancement standard est exécuté automatiquement.

## Règles
- Ne jamais écraser une version en cours d'utilisation.
- Vérifier manifeste et empreinte avant chaque chargement.
- Refuser une activation si la validation ou les tests requis échouent.
- Les extensions .NET s'exécutent avec les droits du compte Windows ; la confirmation humaine ne remplace pas l'isolation.

## Tests d'acceptation
- Une capacité en état `Compiled` ne peut pas être chargée pour une action normale.
- Une empreinte SHA-256 incorrecte bloque le chargement.
- Zéro ou plusieurs implémentations concrètes de `ICapability` font échouer le test.
- Une initialisation qui lève une exception empêche le passage à `Tested`.
- Une capacité correctement initialisée passe à `Tested` et peut ensuite être chargée pour exécution.
- Une mise à jour ne détruit pas la version précédente.
- Une dépendance incompatible bloque l'activation (à implémenter avec le gestionnaire de dépendances).
