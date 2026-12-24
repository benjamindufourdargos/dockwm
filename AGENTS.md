# DockWM

## Reprise dans Codex

Travailler en français. Lire ce fichier et le README, puis vérifier git status et les tests avant de modifier le code. Respecter les changements locaux. Mettre à jour la section Avancement du README en fin de session avec les tests réellement exécutés et les limites restantes.

Le dépôt est C:\src\dargos\dockwm. Le projet repart en C# sur .NET 10 pour que son auteur puisse facilement le maintenir et le tester. Le prototype Atelier en WinForms est un essai séparé. Ne pas reprendre son conteneur principal. Discuter avec l’utilisateur avant toute nouvelle installation d’outillage.

## Comportement demandé

- Conserver les fenêtres natives sur le bureau Windows. Ouvrir une application ne doit jamais déplacer les autres.
- Un glissement ordinaire reste natif. Seul Maj + déplacement active le docking. Relâcher Maj avant le bouton annule la prévisualisation et le dépôt.
- Déterminer la zone d’après le curseur dans la fenêtre cible. Les quatre bords divisent le panneau dans la direction choisie. Le centre empile les fenêtres en onglets. Permettre les divisions récursives.
- Afficher uniquement le rectangle translucide de la future position pendant le geste. Aucune croix, aucun libellé de zone. Afficher la barre d’onglets uniquement à partir de deux fenêtres empilées.
- Pendant le redimensionnement natif d’une fenêtre ancrée, ajuster les panneaux voisins en continu. Respecter les dimensions minimales. Éviter les boucles liées aux événements provoqués par DockWM.
- Pas de sauvegarde des dispositions entre les démarrages. Reporter la gestion avancée des fenêtres flottantes.

## Architecture et vérification

- Garder le calcul géométrique et l’arbre de disposition dans DockWM.Core, sans WPF ni Win32. Ajouter des tests xUnit pour chaque règle.
- Prévoir une couche Windows pour Win32, une UI WPF limitée aux rectangles et aux onglets, et une application en arrière-plan. Séparer ces couches au moment de leur implémentation.
- Étudier SetWinEventHook hors processus. MOVESIZESTART et MOVESIZEEND couvrent aussi le redimensionnement. Comparer les rectangles et suivre LOCATIONCHANGE. Prévoir les écrans à DPI différents et coordonnées négatives.
- Depuis la racine, lancer dotnet build puis dotnet test. Les tests de géométrie ne valident pas les interactions réelles entre fenêtres. Faire les essais interactifs avec des fenêtres de test dédiées.
- Geste Maj validé sur la prévisualisation. Un déplacement ordinaire détache la fenêtre et la voisine reprend la place. La démo à quatre fenêtres avec divisions imbriquées et onglets est validée. Conserver les divisions récursives et les piles indépendantes. Vérifier aussi avec dotnet run --project src/DockWM.App -- --smoke sur fenêtres dédiées. Pour le bord extérieur, le comportement local reste à valider avec l’utilisateur.


- Ancrage uniquement entre fenêtres. Le ciblage du bureau a été retiré à la demande de la personne utilisatrice. Conserver les noms courts des onglets et le titre complet au survol.
- Une session réelle peut être active. Compiler et tester en Release si Debug est verrouillé. Un redémarrage perd les groupes en mémoire.

- Réorganisation dans la même barre par glisser sans Maj. Conserver la sélection et la disposition. Lâcher ailleurs annule. Tester avec dotnet test et --smoke.
L’onglet suit la souris en temps réel, sans repère de dépôt. La molette ne change pas la sélection.
La version de démarrage est une copie publiée par Install-Startup.ps1. Les changements du dépôt ne sont pas automatiquement déployés. Préserver les groupes en cours et signaler les redémarrages nécessaires.
