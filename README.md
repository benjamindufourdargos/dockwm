# DockWM

Gestionnaire de fenêtres Windows à ancrage manuel par Maj + glisser. Ouvrir ce dossier comme projet Codex pour reprendre le développement avec AGENTS.md.

## Développement

Depuis C:\src\dargos\dockwm avec le SDK .NET 10, exécuter dans PowerShell :

    dotnet build
    dotnet test

La solution DockWM.slnx contient DockWM.Core, DockWM.App et DockWM.Core.Tests. La première compilation restaure les dépendances xUnit depuis NuGet.

## Essai interactif

    dotnet run --project src/DockWM.App -- --demo

Avec Maj, déposer A vers le bord gauche de l’écran. Déposer ensuite B dans la moitié libre, C dans le bas du panneau droit puis D au centre de C. Si une fenêtre de démo masque une autre, utiliser Alt+Tab. Fermer les quatre fenêtres pour quitter la démo.

Pour activer le gestionnaire sur les applications réelles, quitter la version installée via son icône puis utiliser :

    dotnet run --project src/DockWM.App

## Dock global

Une seule disposition couvre la zone de travail hors barre des tâches. Le premier dépôt avec Maj fixe le moniteur. Au centre, la fenêtre remplit la zone. Sur un bord, elle occupe une moitié et laisse un panneau vide. Un dépôt dans ce panneau le remplit entièrement. Ensuite, viser un bord de panneau pour le diviser ou son centre pour ajouter un onglet. Le calcul ignore les fenêtres flottantes, même au premier plan.

Les séparations internes sont réglables et les bords extérieurs restent fixes. Déplacer une fenêtre par sa barre de titre sans Maj la détache. La fermeture ou le retrait du dernier membre réinitialise le choix du moniteur. Aucune disposition enregistrée.

Pour réorganiser les onglets, les glisser dans leur barre sans Maj. L’ordre évolue en direct. Échap ou un lâcher hors de la barre annule. La molette ne sélectionne aucun onglet. Les noms courts sont affichés, les titres complets accessibles au survol.

## Avancement

28 tests xUnit passent en Debug. Le test graphique sur quatre fenêtres WPF dédiées a vérifié la première moitié libre dans les quatre directions, le remplissage de la zone restante, les divisions, les onglets, le redimensionnement et la fermeture.

    dotnet run --project src/DockWM.App -- --smoke

Ce test appelle directement les traitements de dépôt et de sélection. Restent à valider à la souris les applications réelles, les changements de DPI, la minimisation et la maximisation. La barre mesure 34 pixels physiques. La taille minimale dépend de la fenêtre. DockWM accepte deux pixels de différence par bord et ajuste les séparations selon les tailles constatées. Si les contraintes restent incompatibles, il annule le dépôt. Le test graphique a validé un panneau de 150 × 80 pixels et une fenêtre WPF qui impose une largeur supérieure au rectangle demandé.

## Limite connue

Sur certaines applications, le rectangle bleu apparaît mais le dépôt dans un petit panneau échoue encore, même quand la fenêtre accepte cette taille à la main. Les ajustements de taille ne résolvent pas ce cas. La cause reste à identifier.

## Démarrage avec Windows

Le script .\Install-Startup.ps1 publie une version sans console dans %LOCALAPPDATA%\Programs\DockWM et crée DockWM.lnk dans le dossier Démarrage de la session. Cette copie est indépendante des compilations du dépôt. Pour la mettre à jour, quitter la version installée via son icône de notification, puis relancer le script depuis PowerShell. Pour désactiver le lancement automatique, ouvrir shell:startup via Win+R et retirer DockWM.lnk.

La version de démarrage et la version de développement partagent le même verrou de session. Les tests --smoke utilisent un verrou séparé.
