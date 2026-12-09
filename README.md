# GeneratorCourse

Application de génération de contenus pédagogiques en Markdown, avec validation humaine du plan et suivi de la rédaction chapitre par chapitre.

## Fonctionnement

1. Saisir le sujet du cours.
2. Générer et consulter le plan dans `plan.md`.
3. Valider le plan.
4. Générer chaque chapitre en segments supervisés par les statuts `CHAPTER_CONTINUES` et `CHAPTER_COMPLETE`.
5. Sauvegarder les chapitres et assembler le document dans `course.md`.

Le protocole de réponse conserve les marqueurs Markdown `## @0.1` à `## @0.5`. La fin d'un chapitre dépend exclusivement du statut explicite renvoyé par le fournisseur.

## Prérequis

- Windows
- .NET 10 SDK
- Microsoft Edge (pour le fournisseur ToolBaz)

## Lancement

Depuis la racine du dépôt :

```powershell
dotnet run --project src/GeneratorCourse.Engine/GeneratorCourse.Engine.csproj
```

Pour ouvrir l'interface de suivi WPF dans un second terminal :

```powershell
dotnet run --project src/GeneratorCourse.Wpf/GeneratorCourse.Wpf.csproj
```

L'interface affiche les cours présents dans `data/courses`, le plan Markdown et le contenu en cours de génération. Les vues se rafraîchissent automatiquement.

## Données produites

Chaque cours dispose de son propre dossier dans `data/courses` :
- `plan.md` : plan soumis à validation ;
- `chapter-NN.md` : contenu cumulatif du chapitre ;
- `course.md` : assemblage du cours.

La mémoire locale de génération est conservée dans `data/memory/generator-course.db`.

ToolBaz est le fournisseur par défaut. Les fournisseurs compatibles avec l'API Chat Completions se configurent dans `src/GeneratorCourse.Engine/appsettings.example.json` ou via les variables d'environnement.
