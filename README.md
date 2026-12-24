# DockWM

Gestionnaire de fenêtres Windows à ancrage manuel par Maj + glisser. Ouvrir ce dossier comme projet Codex pour reprendre le développement avec AGENTS.md.

## Développement

Depuis C:\src\dargos\dockwm avec le SDK .NET 10, exécuter dans PowerShell :

    dotnet build
    dotnet test

La solution DockWM.slnx contient DockWM.Core, DockWM.App et DockWM.Core.Tests. La première compilation restaure les dépendances xUnit depuis NuGet.

## Essai interactif

    dotnet run --project src/DockWM.App -- --demo

Avec Maj, déposer A à gauche de B, puis C en bas de B et D au centre de C. Relâcher le bouton avant Maj. Choisir C ou D par clic sur les onglets, puis étirer A vers la droite. Pour détacher, déplacer la fenêtre active par sa barre de titre native sans Maj. Pour quitter, fermer les quatre fenêtres ou utiliser Ctrl+C dans la console.

Pour gérer les applications du bureau, quitter la démo puis exécuter :

    dotnet run --project src/DockWM.App

Ctrl+C arrête le gestionnaire. Les fenêtres restent à leur dernière position, y compris les fenêtres superposées. Aucune disposition enregistrée.

DockWM ne propose un ancrage que sur une autre fenêtre. Les onglets affichent le nom court de l’application et le titre complet au survol. Pour les processus inconnus, le nom de l’exécutable sert de libellé.

## Avancement

La démo à quatre fenêtres avec divisions imbriquées et onglets a été validée par l’utilisateur. Le nouveau moteur PanelNode permet les divisions récursives et plusieurs groupes d’onglets. Les fenêtres inactives restent derrière la fenêtre sélectionnée à la même position. La bande de 34 pixels apparaît à partir de deux onglets. Un détachement ou une fermeture redistribue la place.

Compilation sans avertissement. 21 tests xUnit passent en Release. Le test graphique Release vérifie aussi les noms courts, le changement immédiat d’ordre et l’annulation hors de la barre. Ce test supplémentaire ouvre quatre fenêtres WPF dédiées :

    dotnet run --project src/DockWM.App -- --smoke

Test réussi sur les quatre bords, le redimensionnement dans les deux sens, une disposition imbriquée à quatre fenêtres, deux piles indépendantes, les dimensions des barres, la sélection, le détachement et la fermeture. Il appelle les méthodes de sélection et placement ainsi que le traitement de fermeture directement. Il ne reproduit pas les clics et gestes souris.

À valider manuellement : libellés des applications externes, Alt+Tab, changement de DPI, minimisation et maximisation. Barre en pixels physiques, minimum de contenu 160 × 90 pixels, placement annulé si les dimensions sont refusées. Le glisser se fait par la barre de titre native. Pour réorganiser les onglets, glisser sans Maj dans la même barre. L’onglet suit directement la souris et ses voisins changent de place pendant le geste. La molette ne change plus la sélection. Échap ou un lâcher hors de la barre annule. Le transfert direct entre groupes reste à développer.



Après le retrait du ciblage du bureau, le test graphique a révélé un plantage lors du rafraîchissement simultané des onglets. Le rafraîchissement utilise désormais une copie des panneaux et diffère les demandes imbriquées. Le test graphique Release est repassé après cette correction.



## Démarrage avec Windows

Le script .\Install-Startup.ps1 publie une version sans console dans %LOCALAPPDATA%\Programs\DockWM et crée DockWM.lnk dans le dossier Démarrage de la session. Cette copie est indépendante des compilations du dépôt. Pour la mettre à jour, quitter la version installée via son icône de notification, puis relancer le script depuis PowerShell. Pour désactiver le lancement automatique, ouvrir shell:startup via Win+R et retirer DockWM.lnk.

La version de démarrage et la version de développement partagent le même verrou de session. Les tests --smoke utilisent un verrou séparé.
