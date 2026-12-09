# Jarvis — moteur système évolutif sous Windows

## Principe du MVP

Jarvis est un hôte C#/.NET qui reçoit les commandes, les transmet à un fournisseur IA externe et contrôle les actions proposées par ce fournisseur.

**Aucun modèle IA local n'est utilisé.** Chaque message utilisateur — conversation ordinaire, question ou commande système — est envoyé au fournisseur externe configuré.

## Architecture minimale

- **Jarvis.Host** : console interactive, orchestration des échanges et contrôle des actions.
- **Jarvis.Contracts** : contrat commun des capacités C#.
- **ILlmProvider** : abstraction indépendante du fournisseur.
- **LlmProviderManager** : Gemini en priorité, OpenAI en secours si explicitement activé, avec possibilité de sélectionner un fournisseur pour la session.
- **OpenAiCompatibleLlmProvider** : client HTTP compatible Chat Completions.
- **JarvisMemoryStore** : historique conversationnel et mémoire opérationnelle SQLite.
- **CapabilityBuilder** : génération et compilation des capacités C# proposées.
- **CapabilityRuntime** : chargement et exécution des capacités après confirmation humaine.

## Commande de session `key`

À tout moment dans la console, saisir `key` pour choisir un fournisseur et fournir sa clé API :

1. `A` — Gemini : saisir une clé API temporaire.
2. `B` — OpenAI : saisir une clé API temporaire.
3. `C` — recharger la configuration depuis les fichiers et variables d'environnement, notamment après une modification manuelle de `appsettings.json`.
4. Pour A/B, saisir la clé API lorsque Jarvis la demande. La saisie est masquée dans la console.

L'option C relit les sources de configuration et remplace toute sélection/clé temporaire par les fournisseurs configurés. Si aucune clé n'est configurée, aucun fournisseur ne sera actif.

Le fournisseur sélectionné devient l'unique fournisseur utilisé pour le reste de la session. Cette sélection remplace le fournisseur configuré et désactive le fallback pendant cette session. La clé est conservée uniquement dans l'objet fournisseur en mémoire vive : elle n'est pas écrite dans SQLite, dans les fichiers de configuration, dans les logs ou dans le dépôt. Elle n'est pas transmise dans les prompts. Elle disparaît lorsque le processus Jarvis se ferme ou redémarre.

Cette commande est prévue pour les tests. À la prochaine exécution, Jarvis revient à la configuration habituelle (fichier de configuration et variables d'environnement). La clé saisie n'est pas vérifiée avant le premier appel API.

## Cycle d'une conversation

1. L'utilisateur saisit un message.
2. Jarvis récupère un extrait borné de l'historique SQLite.
3. Le message et son contexte sont envoyés au fournisseur IA externe.
4. Le fournisseur retourne une réponse JSON contenant une réponse conversationnelle et, si nécessaire, des propositions de capacités/actions.
5. Jarvis conserve la réponse dans SQLite.
6. Les propositions d'évolution et d'exécution restent soumises à confirmation humaine.

Les messages de conversation ordinaire retournent simplement une réponse dans `explanation`, avec des listes `capabilities` et `actions` vides.

## Fournisseurs IA

### Gemini — principal

- Endpoint : `https://generativelanguage.googleapis.com/v1beta/openai`
- Modèle par défaut : `gemini-3.8-flash`
- Variable d'environnement : `GEMINI_API_KEY`

### OpenAI — secours facultatif

- Endpoint : `https://api.openai.com/v1`
- Modèle par défaut : `gpt-4.1-mini`
- Variables : `OPENAI_API_KEY` et `Llm:OpenAI:Enabled=true`

OpenAI est désactivé par défaut pour le fallback automatique. La commande `key` permet néanmoins de le sélectionner explicitement pour la session, sans activer ni modifier la configuration persistante.

## Démarrage (Windows)

1. Installer le SDK .NET 10.
2. Définir la clé Gemini dans PowerShell :

```powershell
$env:GEMINI_API_KEY = "votre-cle-gemini"
dotnet run --project src/Jarvis.Host/Jarvis.Host.csproj
```

Il est également possible de lancer Jarvis sans clé configurée et d'utiliser la commande `key` dans la console.

## Mémoire et confidentialité

SQLite conserve localement jusqu'à 500 messages et les expériences/capacités. Pour garder une continuité conversationnelle, Jarvis transmet au fournisseur externe un extrait borné de l'historique et de la mémoire opérationnelle avec chaque nouveau message.

**Les commandes, le texte de conversation et le contexte sélectionné quittent donc la machine.** Ne place pas de mots de passe, clés API ou autres secrets dans les conversations. Les clés API sont lues depuis les variables d'environnement ou saisies via `key`; elles ne sont pas ajoutées aux prompts.

La base est stockée par défaut dans `data/memory/jarvis.db`. Le dossier `data/` est ignoré par Git.

## Manifeste et test de lancement des capacités

Chaque capacité .NET possède un fichier `capability.manifest.json`. Il décrit son identité, sa version, son assembly d'entrée, le protocole, les dépendances, les permissions, les schémas d'entrée/sortie, les limites déclarées, la compatibilité, les tests attendus et l'empreinte SHA-256 de l'assembly.

Le cycle distingue désormais :
1. `Candidate` : proposition générée.
2. `Compiled` : compilation réussie et manifeste écrit ; la capacité n'est pas encore lançable normalement.
3. `Tested` : le runtime a vérifié l'empreinte, chargé l'assembly, instancié l'unique implémentation de `ICapability` et exécuté `InitializeAsync`.
4. Les états `Staged` et `Active` sont réservés aux étapes ultérieures de déploiement et d'activation.

`ICapability.InitializeAsync(CancellationToken)` est facultatif grâce à une implémentation par défaut sans effet. Une capacité qui nécessite une préparation peut le redéfinir et signaler un échec en levant une exception. Jarvis ne considère pas une simple compilation comme une preuve que la capacité peut démarrer.

À ce stade, les permissions, dépendances, schémas et budgets de ressources sont déclaratifs : leur application effective reste à développer. Le test de lancement se déroule dans le processus Jarvis et ne constitue pas une sandbox.

## Exécution des capacités et sécurité

Le fournisseur IA ne peut pas exécuter directement les actions Windows. Il propose un plan JSON. Jarvis demande une confirmation avant de compiler une nouvelle capacité et avant d'exécuter une action.

Attention : une extension C# compilée et chargée dans le processus hôte possède les droits du compte Windows. La confirmation humaine ne constitue pas une sandbox. Ce MVP reste expérimental ; ne l'utilise pas pour exécuter du code non vérifié sur un poste sensible.

## État

Le code doit être compilé et testé sur Windows avec le SDK .NET 10. La suppression des dépendances d'inférence locale et la refonte du flux conversationnel sont des changements de code ; ils ne constituent pas une preuve de compilation ou de fonctionnement tant que les tests n'ont pas été exécutés.
