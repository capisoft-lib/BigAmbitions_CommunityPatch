# Big Ambitions Community Patch

[Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3859884170) · [Guide en français](#guide-en-français) · [Buy me a coffee](https://buymeacoffee.com/capitaine) · [Earlier v0.1.0 preview](https://github.com/capisoft-lib/BigAmbitions_CommunityPatch/releases/tag/v0.1.0)

This unofficial Windows x64 mod keeps **Continue**, **Load Game** and **New Game** unavailable until Big Ambitions has finished loading the enabled startup mods. The Mods menu stays accessible. Loading a city has its own later mod phase.

The published **v0.1.0** preview targets build **3682**, Unity 2022.3.62f2 Mono. It passed 39 standalone checks and 31 checks in an isolated Unity Editor project with the game assemblies. In that preview, errors keep the launch controls locked. Use a test profile.

## Installing Community Patch 1.0.1

The signed **1.0.1** patch includes a loading window in all 22 game languages. The first progress bar tracks checks of all Workshop subscriptions, including disabled items. The second counts unique mods required at startup from the Workshop and local folders. A check mark in the first list means the check finished. An item marked **Disabled** stays disabled until you choose to enable it.

The report checks the required items declared on Steam by enabled Workshop mods from any author, including requirements of other requirements. Shared items appear once. Hover over an item for its Steam ID and the mods that require it.

For a missing subscription, choose **View on Steam** (**Steam** on narrow screens) to review the Workshop page. It opens in the Steam overlay or your browser if the overlay is disabled. Choose **Subscribe & enable** to get the mod, or **Download & enable** if you already subscribe but the files are missing. Stay in the report while Steam downloads the files. Progress appears when Steam reports it. Community Patch enables the item once installed and retries the affected mods automatically. Opening the page or subscribing outside these actions does not request automatic activation.

Choose **Enable** on individual rows to select installed dependencies. **Reload mods** appears at the bottom after the first successful activation. When you finish selecting, click it to load those dependencies and retry affected mods together. The button never subscribes to or downloads other items.

**Enable all dependencies** includes your earlier choices and activates the installed, disabled requirements in the report. The number in parentheses counts each one once. The Workshop check starts again immediately. The game loads the libraries and retries affected startup mods while keeping working mods active. If the report still asks for a restart, close the game and start it again through Steam. Subscriptions and downloads still require individual clicks.

When loading succeeds and the game can resume a save, the report shows a green **Continue** button with your character's name. It uses the game's own Continue action and compatibility checks. Switch between **View subscriptions** and **View loaded mods** to compare the lists, or select **Close** to dismiss the report. If loading finishes with errors, review the failed mods before choosing **Continue anyway**. Playing without required mods may damage your save. A timeout never bypasses the check.

Version 1.0.0 passed 135 standalone checks and 100 Unity checks. In Steam tests of release candidate 0.1.7 on build 3682, the report went from 32/36 to 37/37 in the same game session in two tests. With LIB BA Electric Car disabled, **Enable all dependencies** recovered the four affected mods. With the subscription and files removed, **Subscribe & enable** downloaded the library and recovered the same mods in one reload. No save was opened.

For a Workshop test, subscribe, enable Community Patch in the Mods menu and close that menu. For local testing, copy the full `CommunityPatchSetup` directory to `ModsLocal` and launch Big Ambitions through Steam. Select **Install and enable** at the main menu, then **Quit game** and launch it again from Steam. **Later** at the first prompt leaves the game unchanged. The mod options offer the same installation if the dialog is unavailable.

The installer works offline. The build verifies the pinned [UnityDoorstop 4.6.0 distribution](https://github.com/NeighTools/UnityDoorstop/releases/tag/v4.6.0) and includes its unpacked x64 files and LGPL license. The installer verifies the signed mod and checks each file against the hashes built into the setup assembly. It refuses to overwrite an existing installation. The first session remains unprotected. Check for **Load protection is on** in the mod options after restarting.

On each launch with consent, the bridge checks enabled Workshop items in the game's Steam library, including the registered item if stored in another library. It prefers a valid signed Workshop copy, then checks `ModsLocal/CommunityPatchSetup`. Both copies must use the installed bridge's signing identity. Explicitly disabling protection overrides both. If neither source is usable, the bridge skips the patch and switches our own unchanged Doorstop configuration off for subsequent launches. To resume, enable protection in the mod options and restart. The native files stay on disk.

The first private build identifies eligible items by exact enabled ID in the game's manifest and package signature. For a build restricted to an existing Workshop item, pass its numeric ID with `-WorkshopItemId`. See the [English](Workshop/Description-Steam-EN.txt) and [French](Workshop/Description-Steam-FR.txt) installation and removal instructions.

Maintainers can run `./Workshop/Prepare-Descriptions.ps1 -VideoId $videoId -Destination $privateFolder` to generate both Steam descriptions outside this repository. Point the uploader's language entries to those files to keep the unlisted video link out of Git.

## Release files for v0.1.0

- **BigAmbitions-CommunityPatch-0.1.0.zip** contains the native SDK companion mod, the signed patch with its own Harmony build and the managed Doorstop bridge.
- **CommunityPatch.Bridge.dll** is also available individually for clients that already have the mod. It is the same file as in the main archive.
- **doorstop_win_release_4.6.0.zip** is the unchanged [UnityDoorstop Windows release](https://github.com/NeighTools/UnityDoorstop/releases/tag/v4.6.0). Its source archive and LGPL 2.1 license are available alongside it. The bridge requires Doorstop. The SDK companion only records your choice to enable protection.
- **release.json**, **release.json.sig** and **release-public.der** are the signed download catalog, detached signature and public key. **SHA256SUMS** lists the checksums. This preview does not fetch or install updates automatically.

To check the whole release, download its nine assets into one directory and run the [verifier](Verify-Release.ps1) from a trusted copy of this tag with PowerShell 7.2 or newer.

```powershell
./Verify-Release.ps1 -Directory ./downloads
```

The expected SHA-256 fingerprint of the preview signing key (DER SubjectPublicKeyInfo) is `27F27A62B7E04098E301269E8F8DC8F92361D38588776A48116B68344866CFCD`. The catalog covers the five downloads with their sizes, hashes and versioned GitHub URLs. The key must be trusted independently of the files you downloaded.

## Trying the published v0.1.0 preview

1. Use a separate test profile and a compatible installation of UnityDoorstop 4.x. Preserve any existing mod loader and its configuration. If another plugin already owns the Doorstop target, stop here.
2. Select the verified `Doorstop/CommunityPatch.Bridge.dll` as the managed plugin for Doorstop. Keep this trusted component separate from the SDK mod folder.
3. Copy the complete `CommunityPatchSetup` directory under the test profile's Big Ambitions `ModsLocal` folder. Keep the `Signed` subdirectory intact.
4. Open the in-game mod options, enable protection and restart the game through Steam. Check the log for `[CommunityPatch] Signed guard ready in StartupScene` followed by `Ready`. If verification fails or the bridge is missing, the game runs without the guard.
5. To disable protection, use the companion's disable button and restart. To uninstall, remove the components you added and restore your previous configuration. Removing the SDK mod alone leaves the separately installed loader in place.

## Building from source

Build on Windows with a licensed local copy of Big Ambitions 3682, Unity Editor 2022.3.62f2 and PowerShell 7.2+. Run `./Build.ps1 -InitDevKey -Test` once for a fresh local development key. Run `./Build.ps1 -Test` thereafter. Set `BIG_AMBITIONS_DIR` to the game folder or `UNITY_EDITOR` to the editor executable for non-default locations. Outputs go to `dist/CommunityPatch` unless `COMMUNITY_PATCH_OUTPUT` is set.

The build checks the [Harmony 2.4.2.0](https://github.com/pardeike/Harmony/releases/tag/v2.4.2.0) archive before adapting its Mono references. Its [MIT license](Harmony.LICENSE) ships with the binary. Supply `HARMONY_ARCHIVE` for offline builds. No game binaries are distributed. For `./Test-Unity.ps1`, also install Unity CLI, Python 3.10+ and TextMesh Pro 3.0.7. Set `TMP_UNITYPACKAGE` to its TMP Essential Resources package if it is outside the default Unity cache.

The development build accepts `-DoorstopArchive` or `DOORSTOP_ARCHIVE` for offline builds. By default the build retrieves the pinned, unmodified Windows archive from the v0.1.0 release. For packaging, place the pinned upstream binary, source and license files listed in [Package.ps1](Package.ps1) in a separate directory. Run that script with `-DoorstopFiles`, a new `-Version` and the same `-SigningKeyName` as the build. It creates local artifacts only. A local build has its own signing identity.

## Guide en français

Correctif signé et installateur CommunityPatchSetup 1.0.1 pour Windows x64, Unity 2022.3.62f2 et Mono. La préversion publique 0.1.0 ne propose pas l’installation intégrée.

Pendant le chargement, seuls **Continuer**, **Charger** et **Nouvelle partie** sont bloqués. Un clic refusé ne se rejoue jamais tout seul. Le jeu garde ses règles sur la disponibilité des sauvegardes, les copies et les avertissements.

1. La première barre compte les vérifications des abonnements au Workshop. Un mod peut être à la fois **Vérifié** et **Désactivé**.
2. La seconde compte les mods actifs du Workshop et des dossiers locaux attendus au démarrage. Chaque mod compte une fois, même si plusieurs de ses composants doivent se charger.

Une fois le chargement réussi, le bouton vert **Continuer** reprend le nom du personnage et l’action du menu du jeu si une sauvegarde est disponible. Les boutons **Voir les abonnements** et **Voir les mods chargés** permettent de comparer les listes. **Fermer** masque le bilan. En cas d’échec, les erreurs restent visibles. Le bouton **Continuer malgré tout** permet de passer outre après la fin des tâches. Une sauvegarde peut être endommagée si un mod requis manque.

Le bilan regroupe les dépendances déclarées sur Steam par les mods du Workshop activés, tous auteurs confondus. Il vérifie aussi les dépendances des bibliothèques. Survole une ligne pour voir son identifiant Steam et les mods qui en ont besoin. Choisis **Voir sur Steam** pour consulter la fiche, **S’abonner et activer** si l’abonnement manque ou **Télécharger et activer** si les fichiers manquent encore. Garde le bilan ouvert. Une fois les fichiers reçus, le correctif active la dépendance demandée depuis le bilan et retente automatiquement le chargement des mods concernés. Vérifie le résultat avant de charger une partie.

Choisis **Activer** sur les lignes des dépendances installées que tu souhaites utiliser. **Recharger les mods** apparaît en bas du bilan dès la première activation réussie. Clique dessus pour charger ta sélection et retenter le chargement des mods concernés en une seule fois. Cette action ne déclenche aucun abonnement ni téléchargement.

**Activer les dépendances** prend en compte ta sélection et active en un clic les dépendances installées et désactivées du bilan. Le nombre entre parenthèses compte chaque dépendance une seule fois. La vérification du Workshop reprend immédiatement. Le jeu charge les bibliothèques et retente les mods concernés sans interrompre ceux qui fonctionnent déjà. Si le bilan demande encore une relance, ferme le jeu et redémarre-le depuis Steam. Les abonnements et téléchargements restent individuels.

## Composants

- [Doorstop/Entrypoint.cs](Doorstop/Entrypoint.cs) est le point d’entrée C# pour [UnityDoorstop 4.6](https://github.com/NeighTools/UnityDoorstop/releases/tag/v4.6.0). Il s’abonne à la première scène. La vérification et les appels à Unity attendent `StartupScene`, avec repli sur `MainMenu`.
- [Setup/SetupMod.cs](Setup/SetupMod.cs) est un mod du SDK officiel. Il propose l’installation au menu principal et dans les options. [Setup/Installer.cs](Setup/Installer.cs) vérifie le paquet et installe les composants locaux après confirmation. La compilation vérifie et décompresse l’archive officielle. La DLL de configuration signée contient les empreintes des quatre fichiers à installer.
- [Shared/Package.cs](Shared/Package.cs) vérifie l’accord du joueur et choisit en priorité une copie signée du Workshop activée dans `steam_mod_manifest.txt`. En son absence ou si sa vérification échoue, il essaie `ModsLocal/CommunityPatchSetup`. Les deux sources doivent être signées avec la clé reconnue par le module installé. Le journal indique la source sélectionnée. Pour une publication, préciser l’identifiant officiel avec `-WorkshopItemId` à la compilation.
- [Patch/GameGuard.cs](Patch/GameGuard.cs) protège la sélection d’une sauvegarde, sa confirmation différée avant toute copie et la création d’une partie. Seuls les modules du build examiné sont acceptés. Une autre révision demande une nouvelle vérification des méthodes et des champs.
- [Patch/Readiness.cs](Patch/Readiness.cs) vérifie la session de `HGModLoader`, la fin des tâches de découverte et de changement des mods, les erreurs, puis la présence de chaque couple identifiant et classe dans son groupe. Les entrées `City` n’existent qu’après le départ. Les tâches d’arrière-plan lancées par un mod après le retour de son `OnLoadAsync` échappent au contrat du jeu.
- [Patch/LoadProgress.cs](Patch/LoadProgress.cs) distingue les abonnements vérifiés et les mods activés. [Patch/MenuStatus.cs](Patch/MenuStatus.cs) affiche ces deux progressions dans le menu. Après une minute, le texte propose de vérifier Steam. Aucun délai n’autorise le départ.
- [Patch/WindowText.cs](Patch/WindowText.cs) intègre les textes de la fenêtre dans la DLL signée pour les 22 langues du jeu. L’installateur dispose de ses propres traductions française et anglaise.

## Construire et vérifier

Le projet utilise le compilateur Roslyn de Unity, les assemblies de la copie Steam installée et l’archive officielle vérifiée de Harmony 2.4.2. Les livrables vont par défaut dans `dist/CommunityPatch`. Aucune commande ci-dessous ne copie des fichiers dans le jeu.

Depuis la racine du dépôt, sous PowerShell 7 sur Windows, avec Unity 2022.3.62f2, Unity CLI et Python 3.10 ou supérieur, exécuter les commandes suivantes.

```powershell
pwsh -File ./Build.ps1 -Test
pwsh -File ./Test-Unity.ps1
```

Sur un nouveau poste de développement uniquement, ajouter `-InitDevKey` au premier build pour générer une clé locale distincte. La clé de développement reste dans le magasin CNG de l’utilisateur. Le projet de test Unity isolé utilise les ressources standard TMP du cache Unity. Il est supprimé après réussite. L’option `-KeepProject` sert à reprendre un diagnostic.

## Essai volontaire sur un poste de test

1. Utiliser une installation compatible sans autre chargeur et un profil de test. Pour le Workshop, s’abonner, activer le mod dans le jeu et fermer le menu Mods. Pour un essai local, copier le dossier complet `CommunityPatchSetup` dans `ModsLocal`. Garder ensemble les fichiers du même build.
2. Lancer le jeu depuis Steam. Au menu principal, choisir **Installer et activer** ou **Plus tard**. Le second choix laisse le jeu intact. Les options de CommunityPatchSetup permettent de retrouver l’installation.
3. Après confirmation, le mod vérifie la signature et les empreintes des fichiers locaux. Il ajoute `CommunityPatch.Bridge.dll`, `.doorstop_version`, `doorstop_config.ini` et `winhttp.dll` dans le dossier du jeu et enregistre le consentement dans le profil. Si un autre chargeur est détecté, le mod refuse de le remplacer.
4. Choisir **Quitter le jeu** et le relancer depuis Steam. La première session reste sans protection. Vérifier ensuite **Protection du chargement active** dans les options.
5. Contrôler dans `Player.log` la ligne `[CommunityPatch] Signed guard ready in StartupScene`, puis l’état `Ready`. Si le module est absent ou le paquet refusé, la partie protégée est inactive. Le jeu suit alors son fonctionnement d’origine.
6. La désactivation manuelle de la protection retire l’accord pour les deux sources et désactive Doorstop dès la prochaine relance. Si les deux copies deviennent indisponibles, le démarrage suivant ignore le patch et désactive automatiquement la configuration Doorstop de cet essai pour les démarrages ultérieurs. [Le réglage](Shared/DoorstopSettings.cs) préserve toute configuration modifiée. Pour reprendre après réinstallation, réactiver la protection dans les options et relancer.
7. Pour un retrait complet, désactiver la protection, fermer le jeu puis retirer le mod et les quatre fichiers de l’étape 3 après avoir vérifié qu’ils appartiennent toujours à cet essai. Un désabonnement ne retire pas Doorstop.

## Signature et limites

Le fichier `Signed/release.sig` est une signature RSA 3072 / SHA-256 PKCS#1 v1.5 détachée de `Signed/release.txt`. Celui-ci contient, dans un ordre fixe, l’identifiant du format et les empreintes SHA-256 des DLL de configuration, du correctif et de sa copie privée d’Harmony. La clé publique est intégrée au module Doorstop dès la compilation. Le fichier public DER à la racine du lot permet le contrôle hors ligne. La signature est vérifiée avant le chargement des deux DLL du sous-dossier, puis les mêmes octets sont utilisés en mémoire.

Cette signature ne constitue pas un certificat Authenticode. Elle suppose une installation de confiance du module Doorstop. Le SDK reste libre de charger lui-même la DLL de configuration à la racine du mod. Ce contrôle ne sécurise donc ni le chargeur natif, ni le module de confiance remplacé, ni les autres mods. Les textes de traduction restent hors du manifeste. Une ancienne version signée reste valide. La préversion utilise une clé distincte de celle des builds de développement. Une clé CNG locale reste accessible pour signature aux processus autorisés du même compte. Une distribution stable devrait isoler la signature sur un poste dédié.

## Contrôles encore à mener sous Steam

- Refaire le parcours d’installation sur un profil vierge. Le test du Workshop sur le build 3682 a utilisé un profil existant sans copie locale ni chargeur installé. Après installation et relance, le journal confirme 59 abonnements vérifiés et 37 mods prêts.
- Mod lent avant et après le mod de configuration, échec de découverte, absence de mods de menu et validation du délai sans déverrouillage.
- Clics et clavier sur les trois parcours avec une sauvegarde de test et ses avertissements natifs.
- Retour depuis la ville, changement des mods, désactivation et désabonnement à la version Workshop.

Les tests automatisés de ce dossier ne déclenchent aucune de ces actions sur l’installation du joueur.
