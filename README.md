# GeneratorCourse

GeneratorCourse adapte le moteur existant de Jarvis à la génération de cours structurés. Il réutilise son fournisseur ToolBaz piloté par Playwright, le gestionnaire de fournisseurs et la mémoire SQLite. Le navigateur et les services d'infrastructure ne sont pas recréés.

## Cycle de génération

1. Saisir le sujet du cours.
2. Le moteur demande un plan détaillé et le sauvegarde dans `data/courses/<sujet>/plan.md`.
3. L'utilisateur valide le plan avant la rédaction.
4. Les chapitres sont générés séquentiellement. Chaque réponse contient un statut explicite :
   - `CHAPTER_CONTINUES` : sauvegarder le segment et demander uniquement la suite ;
   - `CHAPTER_COMPLETE` : fermer le chapitre et passer au suivant.
5. Chaque segment est sauvegardé immédiatement dans `chapter-NN.md` et ajouté à `course.md`.

Le protocole Markdown conserve les marqueurs Jarvis `## @0.1`, `## @0.2`, etc. Le parseur vérifie les statuts, les numéros de chapitre et de segment. Il ne déduit jamais la fin d'un chapitre à partir d'une phrase libre.

## Démarrage (Windows)

Prérequis : SDK .NET 10 et Microsoft Edge.

Depuis la racine du dépôt :

```powershell
dotnet run --project src/Jarvis.Host/Jarvis.Host.csproj
```

Le fournisseur par défaut est ToolBaz. La configuration est dans `src/Jarvis.Host/appsettings.example.json`; les valeurs locales peuvent être surchargées dans `appsettings.json` ou par variables d'environnement.

## Interface WPF de suivi

L'interface WPF affiche les fichiers Markdown du cours sélectionné et actualise les vues lorsqu'ils changent :

```powershell
dotnet run --project src/GeneratorCourse.Wpf/GeneratorCourse.Wpf.csproj
```

Elle surveille `data/courses`, affiche le plan et le contenu en cours de rédaction. Elle peut fonctionner en parallèle du moteur console.

## Fichiers produits

- `plan.md` : plan soumis à validation.
- `chapter-NN.md` : contenu cumulatif de chaque chapitre.
- `course.md` : assemblage du plan validé et des chapitres.
- `data/memory/generator-course.db` : mémoire SQLite réutilisée depuis Jarvis.

## Limite actuelle

Le dépôt source Jarvis ne contient pas d'exporteur PDF existant. Cette adaptation ne prétend donc pas produire un PDF ni introduire un nouvel exporteur en remplacement d'un composant inexistant. Le livrable assemblé à ce stade est `course.md`.
