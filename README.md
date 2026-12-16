# Failles AR

Jeu mobile original réalisé avec Unity 6.3 LTS. Le téléphone montre une arène virtuelle ancrée sur une surface réelle. Trois vagues de créatures lumineuses sortent d’une faille. Les impulsions touchées alimentent le combo et trois impulsions referment le portail. Le joueur dispose de 75 secondes. Le record est enregistré sur l’appareil. Les gants animés sont des modèles virtuels en vue subjective.

## 1. Aperçu sur Windows

1. Ouvrir le dossier qui contient `Assets`, `Packages` et `ProjectSettings` dans Unity Hub avec **6000.3.29f1**.
2. Ouvrir `Assets/Scenes/Arena.unity`, puis cliquer sur **Play**. Utiliser un aperçu paysage.
3. Cliquer sur **Placer la faille**. Les flèches orientent la caméra et **Espace** déclenche une impulsion. Le bouton **Impulsion** fonctionne aussi.
4. Tester une victoire et un temps écoulé, puis vérifier que **Rejouer** réinitialise le compteur et la scène.

## 2. Export iPhone

1. Dans Unity Hub, vérifier que **iOS Build Support** est installé. Activer **iOS** dans **File > Build Profiles**.
2. Vérifier **Project Settings > XR Plug-in Management > iOS > Apple ARKit**, puis lancer **Failles AR > Configurer le projet iOS**.
3. Choisir **Failles AR > Exporter le projet Xcode**. Compiler et signer le projet Xcode pour l’iPhone sur macOS. Le projet Xcode peut également être compilé sur un runner macOS, puis l’IPA non signé préparé pour AltStore.
4. Sur l’iPhone, autoriser la caméra, tenir le téléphone en paysage, viser une surface horizontale bien éclairée et appuyer sur **Placer la faille**. Il faut attendre le suivi de la surface pour que le placement fonctionne.

## 3. Démonstration

- Placer la faille sur une table ou au sol.
- Tourner le téléphone doucement pour montrer l’ancrage à la pièce.
- Viser une créature avec la croix centrale. Certaines créatures nécessitent trois impulsions.
- Après les trois vagues, viser le portail et lancer trois impulsions.
- Montrer le mode d’aperçu dans Unity si l’environnement de la soutenance ne permet pas le suivi AR.

## Architecture

- `Assets/Scenes/Arena.unity` : caméra, session, origine XR, plans et raycasts AR.
- `Assets/Scripts/RiftGame.cs` : interface, gameplay, aperçu bureau, effets et sons synthétiques.
- `Assets/Editor/FaillesSetup.cs` : configuration iOS et export Xcode.
- `Assets/XR` : paramètres du chargeur Apple ARKit.

Les créatures, le portail et les sons sont générés par le code, sans assets issus du Reel. La reconnaissance d’objets par IA reste un bonus à intégrer. L’import Unity, la compilation et le suivi sur iPhone nécessitent une validation dans Unity et sur appareil.
