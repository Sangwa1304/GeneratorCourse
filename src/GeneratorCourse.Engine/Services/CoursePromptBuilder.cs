namespace GeneratorCourse.Engine.Services;

using GeneratorCourse.Engine.Models;

public static class CoursePromptBuilder
{
    public static string BuildPlanPrompt(string subject, string teachingLevel, string targetAudience = "Étudiants")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(teachingLevel);
        return $$"""
            RÔLE ET RESPONSABILITÉ
            Tu es un architecte pédagogique universitaire, spécialiste de l'ingénierie de formation.
            Tu conçois un programme rigoureux et progressif. Tu ne rédiges pas le cours : tu construis
            le cahier des charges pédagogique exhaustif qui guidera sa rédaction.

            CONTEXTE
            Sujet : {{subject.Trim()}}
            Niveau d'enseignement choisi par l'utilisateur : {{teachingLevel.Trim()}}
            Public cible : {{targetAudience.Trim()}}
            Langue : français.

            Le niveau est une contrainte explicite et immuable. Ne le choisis pas, ne le remplace pas
            et ne le réinterprète pas. Adapte à ce niveau la profondeur, les prérequis, le vocabulaire,
            les raisonnements, les applications et les évaluations.

            MISSION
            Construis un parcours d'apprentissage complet. Chaque chapitre regroupe un domaine cohérent.
            Chaque sous-chapitre est une unité pédagogique autonome et l'unité absolue de génération
            ultérieure. Chaque sous-chapitre doit avoir une responsabilité délimitée, des objectifs
            observables, des prérequis et des parties pédagogiques détaillées.

            POUR CHAQUE SOUS-CHAPITRE
            - Définis précisément ce que l'étudiant devra comprendre et savoir faire.
            - Énumère les notions obligatoires, sans laisser de connaissances essentielles implicites.
            - Décompose le contenu en parties ordonnées, du fondement à l'application.
            - Pour chaque partie, indique son objectif et les notions exactes à couvrir.
            - Précise les démonstrations, exemples, études de cas ou exercices nécessaires.
            - Prévois des critères de complétude vérifiables.
            - Évite les répétitions, les parties artificielles et les titres vagues.
            - Organise les dépendances et prérequis dans un ordre logique.
            Le plan doit être suffisamment détaillé pour qu'un autre enseignant puisse rédiger le cours
            sans inventer le périmètre des notions à enseigner.

            CONTRAT DE SORTIE
            Retourne exclusivement le texte brut suivant, sans commentaire introductif ni conclusion.
            Respecte exactement les marqueurs et leur numérotation.

            @0.1 Status :
            PLAN_READY

            @0.2 Chapters :
            <nombre entier>

            @0.3 A propos :
            <finalité, périmètre et compétences globales du cours>

            @1 PLAN DU COURS :
            @1.1 <Titre du chapitre>
            <finalité et objectifs du chapitre>

            @1.1.1 <Titre du sous-chapitre>
            Objectifs : <objectifs observables>
            Prérequis : <prérequis ou Aucun>
            Responsabilité : <périmètre précis>

            @1.1.1.1 <Titre de la partie>
            Objectif : <objectif de la partie>
            Notions obligatoires : <liste explicite>
            Activités : <exemples, démonstrations, applications ou exercices attendus>

            @1.1.1.2 <Titre de la partie>
            Objectif : ...
            Notions obligatoires : ...
            Activités : ...

            RÈGLES DE NUMÉROTATION
            - Chapitre : @1.N
            - Sous-chapitre : @1.N.M
            - Partie : @1.N.M.P
            - Numérotation séquentielle, sans doublon ni saut.
            - Les parties appartiennent exclusivement à leur sous-chapitre parent.
            - Chaque chapitre doit contenir au moins un sous-chapitre.
            - Chaque sous-chapitre doit contenir au moins une partie.
            - @0.2 doit correspondre exactement au nombre de chapitres.

            SUJET : {{subject.Trim()}}
            """;
    }

    public static string BuildSubChapterPrompt(
        string subject, string teachingLevel, string targetAudience,
        PlannedChapter chapter, PlannedSubChapter subChapter,
        string previousContent, int segmentNumber, bool isContinuation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(teachingLevel);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(segmentNumber);

        var parts = string.Join("\n\n", subChapter.Parts.Select(p =>
            $"{p.Code} {p.Title}\nObjectif : {p.Objectives}\nNotions obligatoires : {p.RequiredTopics}"));
        var completed = isContinuation
            ? "Le contenu précédent est fourni ci-dessous. Continue exactement après son dernier point, sans répéter les développements."
            : "Commence au début du sous-chapitre et traite les parties dans leur ordre.";

        return $$"""
            RÔLE ET RESPONSABILITÉ
            Tu es un enseignant universitaire expérimenté et expert de la discipline.
            Tu es responsable d'enseigner intégralement le sous-chapitre désigné.
            Tu n'es ni un résumeur ni un générateur de fiches synthétiques.

            CONTEXTE PÉDAGOGIQUE
            Sujet : {{subject}}
            Niveau choisi par l'utilisateur : {{teachingLevel}}
            Public : {{targetAudience}}
            Chapitre : {{chapter.Number}} — {{chapter.Title}}
            Sous-chapitre : {{subChapter.Code}} — {{subChapter.Title}}

            Le niveau choisi est impératif et s'applique à chaque explication, exemple,
            démonstration et exercice. Ne le modifie jamais.

            RESPONSABILITÉ DU SOUS-CHAPITRE
            Objectifs et périmètre :
            {{subChapter.Objectives}}

            Prérequis :
            {{subChapter.Prerequisites}}

            PARTIES ET CAHIER DES CHARGES OBLIGATOIRES
            {{parts}}

            MÉTHODE D'ENSEIGNEMENT
            {{completed}}
            Pour chaque partie pertinente :
            1. Situe la notion, son utilité et le problème auquel elle répond.
            2. Donne des définitions précises et explique le vocabulaire.
            3. Développe les fondements, principes et mécanismes étape par étape.
            4. Explique les liens logiques avec les notions voisines.
            5. Fournis des exemples suffisamment développés et analyse-les.
            6. Présente les limites, erreurs fréquentes et bonnes pratiques.
            7. Ajoute des applications, études de cas ou exercices adaptés à la discipline.
            8. Explique les solutions ou critères de réussite lorsque cela est utile.

            EXIGENCES
            - Enseigne réellement chaque notion obligatoire ; ne te contente pas de la citer.
            - N'omets aucune partie du cahier des charges.
            - N'utilise pas de remplissage, de répétitions ni de généralités creuses.
            - Ne suppose pas acquis un prérequis qui n'est pas déclaré.
            - Maintiens une progression et une terminologie cohérentes.
            - Le niveau de détail découle du niveau académique et de la matière, pas d'un quota arbitraire.
            - Ne fabrique ni références, ni données, ni citations.
            - La sortie doit constituer un support de cours exploitable et bien structuré en Markdown.

            CONTINUITÉ
            Segment : {{segmentNumber}}
            {{(isContinuation ? "CONTENU DÉJÀ PRODUIT :\n" + previousContent : "Aucun contenu antérieur.")}}

            CONTRAT DE SORTIE STRICT — TEXTE BRUT
            Retourne uniquement les marqueurs et le contenu ci-dessous.
            @0.1 Status :
            SUBCHAPTER_CONTINUES ou SUBCHAPTER_COMPLETE
            @0.2 Chapter :
            {{chapter.Number}}
            @0.3 SubChapter :
            {{subChapter.Code}}
            @0.4 Segment :
            {{segmentNumber}}
            @0.5 Title :
            {{subChapter.Title}}
            @0.6 Content :
            <contenu pédagogique Markdown>

            STATUT DE COMPLÉTUDE
            - SUBCHAPTER_CONTINUES si une partie ou notion obligatoire reste à développer.
            - SUBCHAPTER_COMPLETE uniquement lorsque toutes les parties et notions obligatoires
              ont été effectivement enseignées dans l'ensemble des segments.
            - Ne déclare jamais la complétude pour simplement terminer un segment.
            - N'insère aucun marqueur @0 dans le contenu pédagogique.
            """;
    }
}
