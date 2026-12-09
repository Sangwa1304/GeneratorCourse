# Arborescence cible — Jarvis System Engine auto-évolutif

Cette arborescence est une cible d'architecture et un plan d'implantation. Elle ne prétend pas que tous les projets/fichiers existent déjà.

```text
JarvisSystemEngine/
├── JarvisSystemEngine.sln
├── src/
│   ├── Jarvis.Contracts/
│   │   ├── Models/                 # directives, plans, résultats, verdicts
│   │   ├── Capabilities/           # manifests, permissions, lifecycle
│   │   ├── Evolution/              # proposals, change sets, validation reports
│   │   ├── Releases/               # release manifests, health reports
│   │   ├── Protocol/               # envelopes JSON versionnées
│   │   └── Events/
│   ├── Jarvis.Core/
│   │   ├── Loop/
│   │   ├── Cognition/
│   │   ├── Dispatch/
│   │   ├── State/
│   │   ├── SafetyAndControl/       # KillSwitch, ExecutionGate, Watchdog
│   │   └── Observability/          # logs, FlightRecorder, metrics
│   ├── Jarvis.Win32/               # interop Windows, fenêtres, input, DPI
│   ├── Jarvis.PythonBridge/        # workers isolés, framing JSONL, health
│   ├── Jarvis.Workspace/           # accès contrôlé au workspace et snapshots
│   ├── Jarvis.CodeAnalysis/        # analyse syntaxique, dépendances, impact
│   ├── Jarvis.CodeGeneration/      # propositions et patchs C#/Python
│   ├── Jarvis.Evolution/           # objectifs, diagnostics, orchestration
│   ├── Jarvis.BuildSystem/         # builds reproductibles et artefacts
│   ├── Jarvis.TestEngine/          # tests, audits et critères d'acceptation
│   ├── Jarvis.CapabilityManager/   # install/update/disable/remove
│   ├── Jarvis.ReleaseManager/      # staging, publication, activation
│   ├── Jarvis.RollbackManager/     # restauration et recovery
│   ├── Jarvis.LearningEngine/      # évaluation et mémoire des résultats
│   └── Jarvis.ConsoleHost/
│
├── config/
│   ├── jarvis.engine.json
│   ├── evolution.policy.json       # budgets, autonomie, approbations
│   ├── capabilities.manifest.json
│   ├── trusted-core.manifest.json  # composants protégés et empreintes
│   └── prompts/
│
├── workspace/                     # modifiable par l'agent sous contrôle
│   ├── source/csharp/
│   ├── source/python/
│   ├── specifications/
│   ├── proposals/
│   ├── experiments/
│   ├── generated/
│   └── tests/
│
├── staging/                       # candidats non actifs
│   ├── builds/
│   ├── test-results/
│   └── security-reports/
│
├── releases/                      # versions immuables publiées
│   └── <release-id>/
│       ├── release.manifest.json
│       ├── artifacts/
│       └── validation/
│
├── runtime/
│   ├── active/                     # pointeur/version activée
│   ├── capabilities/
│   │   ├── python/
│   │   └── dotnet/
│   ├── state/
│   └── flights/                    # traces JSONL
│
├── rollback/
│   ├── known-good.json
│   └── recovery/
│
├── logs/
├── backups/
└── tests/
    ├── Jarvis.Core.Tests/
    ├── Jarvis.Win32.Tests/
    ├── Jarvis.PythonBridge.Tests/
    ├── Jarvis.Evolution.Tests/
    ├── Jarvis.Workspace.Tests/
    ├── Jarvis.Release.Tests/
    └── Jarvis.Security.Tests/
```

## Règles de séparation

1. Le processus runtime n'écrit pas dans son propre répertoire de binaires actifs.
2. L'agent peut modifier `workspace/`, jamais remplacer directement `runtime/active/`.
3. Un candidat passe par `staging/` et obtient un rapport de validation avant publication.
4. Une release publiée est immuable ; une mise à jour crée une nouvelle release.
5. `rollback/known-good.json` pointe vers la dernière version saine vérifiée.
6. Les secrets ne sont jamais copiés dans le workspace, les prompts, les logs ou les manifests.
7. Les dossiers de travail, staging et workers utilisent des ACL Windows et des quotas adaptés.
