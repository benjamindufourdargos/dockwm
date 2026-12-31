# DockWM

## Reprise dans Codex

Travailler en français. Lire ce fichier et le README, puis vérifier git status et les tests avant de modifier le code. Respecter les changements locaux. Tenir le README public à jour quand les usages ou les limites changent. Réserver les notes de session à la conversation.

Travailler depuis la racine du dépôt avec le SDK .NET 10. Discuter avec l’utilisateur avant toute nouvelle installation d’outillage.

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
- Geste Maj validé sur la prévisualisation. Un déplacement ordinaire détache la fenêtre et la voisine reprend la place. La démo à quatre fenêtres avec divisions imbriquées et onglets est validée. Conserver les divisions récursives et les piles indépendantes. Vérifier aussi avec dotnet test tests/DockWM.Win.Tests --filter Category=Integration sur fenêtres dédiées.


- Un seul dock global sur la zone de travail du premier moniteur choisi. Cibler les panneaux par géométrie, ignorer les fenêtres flottantes. Les bords externes restent fixes. Aucune seconde racine. Conserver les noms courts et les titres au survol.
- Une session réelle peut être active. Compiler et tester en Release si Debug est verrouillé. Un redémarrage perd les groupes en mémoire.

- Réorganisation dans la même barre par glisser sans Maj. Conserver la sélection et la disposition. Lâcher ailleurs annule. Tester avec dotnet test et le scénario WindowsDesktopTests.Docking.
L’onglet suit la souris en temps réel, sans repère de dépôt. La molette ne change pas la sélection.
- Démarrage Windows désinstallé sur demande. Après chaque modification de DockWM, relancer la version locale testée avant de rendre la main avec dotnet run -c Release --no-build --project src/DockWM.Win dans une console visible, puis vérifier le chemin du processus actif. Arrêt par Ctrl+C. Ne réinstaller que sur demande.
La présentation suit un panneau par identifiant stable. Capter uniquement son onglet actif, jamais le bureau en secours. Vérifier avec dotnet test tests/DockWM.Win.Tests --filter FullyQualifiedName~WindowsDesktopTests.Sharing sur les fenêtres dédiées. Le test de double capture reste local. Vérifier séparément le rendu dans Teams.
Présentation : intercepter Réduire pour placer la sortie en arrière-plan à la résolution de la source. Ne pas minimiser la sortie. Vérifier la double capture en occultation totale et le redimensionnement avec WindowsDesktopTests.Sharing.
