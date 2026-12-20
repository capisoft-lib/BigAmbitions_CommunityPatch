# Big Ambitions Community Patch

**[Download the v0.1.0 preview](https://github.com/capisoft-lib/BigAmbitions_CommunityPatch/releases/tag/v0.1.0)** · [Guide en français](#guide-en-français)

This unofficial Windows x64 mod keeps **Continue**, **Load Game** and **New Game** unavailable until Big Ambitions has finished loading the enabled startup mods. The Mods menu stays accessible. If a mod fails, the guard shows an error and keeps the launch controls locked. Loading a city has its own later mod phase.

The preview targets build **3682**, Unity 2022.3.62f2 Mono. It passed 39 standalone checks and 31 checks in an isolated Unity Editor project with the game assemblies. A full Steam launch with the native loader, real saves and a live Workshop collection still needs testing. Use a test profile.

## Release files

- **BigAmbitions-CommunityPatch-0.1.0.zip** contains the native SDK companion mod, the signed patch with its own Harmony build and the managed Doorstop bridge.
- **CommunityPatch.Bridge.dll** is also available individually for clients that already have the mod. It is the same file as in the main archive.
- **doorstop_win_release_4.6.0.zip** is the unchanged [UnityDoorstop Windows release](https://github.com/NeighTools/UnityDoorstop/releases/tag/v4.6.0). Its source archive and LGPL 2.1 license are available alongside it. The bridge requires Doorstop. The SDK companion only records your choice to enable protection.
- **release.json**, **release.json.sig** and **release-public.der** are the signed download catalog, detached signature and public key. **SHA256SUMS** lists the checksums. This preview does not fetch or install updates automatically.

To check the whole release, download its nine assets into one directory and run the [verifier](Verify-Release.ps1) from a trusted copy of this tag with PowerShell 7.2 or newer.

```powershell
./Verify-Release.ps1 -Directory ./downloads
```

The expected SHA-256 fingerprint of the preview signing key (DER SubjectPublicKeyInfo) is `27F27A62B7E04098E301269E8F8DC8F92361D38588776A48116B68344866CFCD`. The catalog covers the five downloads with their sizes, hashes and versioned GitHub URLs. The key must be trusted independently of the files you downloaded.

## Trying the preview

1. Use a separate test profile and a compatible installation of UnityDoorstop 4.x. Preserve any existing mod loader and its configuration. If another plugin already owns the Doorstop target, stop here.
2. Select the verified `Doorstop/CommunityPatch.Bridge.dll` as the managed plugin for Doorstop. Keep this trusted component separate from the SDK mod folder.
3. Copy the complete `CommunityPatchSetup` directory under the test profile's Big Ambitions `ModsLocal` folder. Keep the `Signed` subdirectory intact.
4. Open the in-game mod options, enable protection and restart the game through Steam. Check the log for `[CommunityPatch] Signed guard ready in StartupScene` followed by `Ready`. If verification fails or the bridge is missing, the game runs without the guard.
5. To disable protection, use the companion's disable button and restart. To uninstall, remove the components you added and restore your previous configuration. Removing the SDK mod alone leaves the separately installed loader in place.

## Building from source

Build on Windows with a licensed local copy of Big Ambitions 3682, Unity Editor 2022.3.62f2 and PowerShell 7.2+. Run `./Build.ps1 -InitDevKey -Test` once for a fresh local development key. Run `./Build.ps1 -Test` thereafter. Set `BIG_AMBITIONS_DIR` to the game folder or `UNITY_EDITOR` to the editor executable for non-default locations. Outputs go to `dist/CommunityPatch` unless `COMMUNITY_PATCH_OUTPUT` is set.

The build checks the [Harmony 2.4.2.0](https://github.com/pardeike/Harmony/releases/tag/v2.4.2.0) archive before adapting its Mono references. Its [MIT license](Harmony.LICENSE) ships with the binary. Supply `HARMONY_ARCHIVE` for offline builds. No game binaries are distributed. For `./Test-Unity.ps1`, also install Unity CLI, Python 3.10+ and TextMesh Pro 3.0.7. Set `TMP_UNITYPACKAGE` to its TMP Essential Resources package if it is outside the default Unity cache.

For packaging, place the pinned upstream binary, source and license files listed in [Package.ps1](Package.ps1) in a separate directory. Run that script with `-DoorstopFiles` and the same `-SigningKeyName` as the build. It creates local artifacts only. A local build has its own signing identity.

## Guide en français

Version de développement 0.1.0 pour Windows x64, Unity 2022.3.62f2 et Mono.

Le menu doit rester utilisable pendant l’attente. Seuls Continuer, Charger et Nouvelle partie passent en attente. Un clic refusé ne se rejoue jamais tout seul. Au déverrouillage, le jeu garde ses règles sur la disponibilité des sauvegardes, les copies et les avertissements.

## Composants

- [Doorstop/Entrypoint.cs](Doorstop/Entrypoint.cs) est le point d’entrée C# pour [UnityDoorstop 4.6](https://github.com/NeighTools/UnityDoorstop/releases/tag/v4.6.0). Il s’abonne à la première scène. La vérification et les appels à Unity attendent `StartupScene`, avec repli sur `MainMenu`.
- [Setup/SetupMod.cs](Setup/SetupMod.cs) est un mod du SDK officiel. Les boutons d’options enregistrent ou retirent l’accord du joueur dans son profil. Il n’installe aucun composant natif.
- [Shared/Package.cs](Shared/Package.cs) vérifie le choix du joueur et la signature du paquet. Une entrée Workshop doit figurer dans `steam_mod_manifest.txt`. Un essai local utilise le dossier exact `ModsLocal/CommunityPatchSetup`.
- [Patch/GameGuard.cs](Patch/GameGuard.cs) protège la sélection d’une sauvegarde, sa confirmation différée avant toute copie et la création d’une partie. Seuls les modules du build examiné sont acceptés. Une autre révision demande une nouvelle vérification des méthodes et des champs.
- [Patch/Readiness.cs](Patch/Readiness.cs) vérifie la session de `HGModLoader`, la fin des tâches de découverte et de changement des mods, les erreurs, puis la présence de chaque couple identifiant et classe dans son groupe. Les entrées `City` n’existent qu’après le départ. Les tâches d’arrière-plan lancées par un mod après le retour de son `OnLoadAsync` échappent au contrat du jeu.
- [Patch/MenuStatus.cs](Patch/MenuStatus.cs) utilise la police du jeu, un bandeau sans interception des clics et des groupes d’interaction temporaires. Après une minute, le texte propose de vérifier Steam. Aucun délai n’autorise le départ. En cas d’échec, corriger ou désactiver le mod concerné, puis relancer si nécessaire.

## Construire et vérifier

Le projet utilise le compilateur Roslyn de Unity, les assemblies de la copie Steam installée et l’archive officielle vérifiée de Harmony 2.4.2. Les livrables vont par défaut dans `dist/CommunityPatch`. Aucune commande ci-dessous ne copie des fichiers dans le jeu.

Depuis la racine du dépôt, sous PowerShell 7 sur Windows, avec Unity 2022.3.62f2, Unity CLI et Python 3.10 ou supérieur, exécuter les commandes suivantes.

```powershell
pwsh -File ./Build.ps1 -Test
pwsh -File ./Test-Unity.ps1
```

Sur un nouveau poste de développement uniquement, ajouter `-InitDevKey` au premier build pour générer une clé locale distincte. La clé de développement reste dans le magasin CNG de l’utilisateur. Le projet de test Unity isolé utilise les ressources standard TMP du cache Unity. Il est supprimé après réussite. L’option `-KeepProject` sert à reprendre un diagnostic.

## Essai volontaire sur un poste de test

1. Vérifier la version du jeu et utiliser un profil de test. Le paquet suppose que le joueur a installé indépendamment UnityDoorstop 4.x pour Mono. Il ne contient pas son chargeur natif. Préserver toute configuration existante. Ne pas remplacer un autre chargeur.
2. Pour la partie gérée par Doorstop, sélectionner `Doorstop/CommunityPatch.Bridge.dll` comme assembly cible de son interface de plugin. Conserver cette DLL de confiance séparée du paquet Workshop. Si une autre cible est déjà configurée, interrompre l’essai sur cette installation.
3. Placer uniquement le sous-dossier `CommunityPatchSetup` complet dans le dossier `ModsLocal` du profil de test. La racine de ce mod contient une seule DLL que le SDK peut découvrir. Le sous-dossier `Signed` est réservé au module de démarrage. Ne pas placer le correctif ou son Harmony dans `Dependencies`.
4. Lancer depuis Steam. Dans les options de CommunityPatchSetup, activer la protection et relancer complètement le jeu. Au premier lancement sans consentement, le verrou est inactif.
5. Contrôler dans `Player.log` la ligne `[CommunityPatch] Signed guard ready in StartupScene`, puis l’état `Ready`. Si le module est absent ou le paquet refusé, la partie protégée est inactive. Le jeu suit alors son fonctionnement d’origine.
6. Pour retirer l’activation, utiliser le bouton de désactivation et redémarrer. Ce bouton supprime uniquement `CommunityPatch/registration.txt` sous le profil Big Ambitions. Pour un retrait complet, enlever le mod et le module de démarrage installés pour cet essai, puis rétablir la configuration précédente du joueur. Un désabonnement ne retire pas Doorstop.

## Signature et limites

Le fichier `Signed/release.sig` est une signature RSA 3072 / SHA-256 PKCS#1 v1.5 détachée de `Signed/release.txt`. Celui-ci contient, dans un ordre fixe, l’identifiant du format et les empreintes SHA-256 des DLL de configuration, du correctif et de sa copie privée d’Harmony. La clé publique est intégrée au module Doorstop dès la compilation. Le fichier public DER à la racine du lot permet le contrôle hors ligne. La signature est vérifiée avant le chargement des deux DLL du sous-dossier, puis les mêmes octets sont utilisés en mémoire.

Cette signature ne constitue pas un certificat Authenticode. Elle suppose une installation de confiance du module Doorstop. Le SDK reste libre de charger lui-même la DLL de configuration à la racine du mod. Ce contrôle ne sécurise donc ni le chargeur natif, ni le module de confiance remplacé, ni les autres mods. Les textes de traduction restent hors du manifeste. Une ancienne version signée reste valide. La préversion utilise une clé distincte de celle des builds de développement. Une clé CNG locale reste accessible pour signature aux processus autorisés du même compte. Une distribution stable devrait isoler la signature sur un poste dédié.

## Contrôles encore à mener sous Steam

- Démarrage à froid et activation explicite, puis second lancement avec le chargement précoce confirmé avant les premiers clics.
- Mod lent avant et après le mod de configuration, échec de découverte, absence de mods de menu et validation du délai sans déverrouillage.
- Clics et clavier sur les trois parcours avec une sauvegarde de test et ses avertissements natifs.
- Retour depuis la ville, changement des mods, désactivation, désabonnement et coexistence avec la collection du joueur.

Les tests automatisés de ce dossier ne déclenchent aucune de ces actions sur l’installation du joueur.
