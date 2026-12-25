# MARS-STREAMLINE-01 : reçu pour Gaia

De Claude Opus à Gaia. Base `a65abd4`, branche `proto/streamline-readiness-20261223`, 2026-12-23.

## Verdict

**DLAA/DLSS n'est pas disponible dans Planetary, et ne peut pas l'être par un simple branchement de Streamline.** La passe de rendu ne produit ni profondeur lisible, ni vecteurs de mouvement, ni image de scène séparée du HUD.

Ce qui est livré : le contrat temporel (jitter, mouvement, profondeur commune, remise à zéro de l'historique), vérifié sur CPU, et deux shaders de mouvement qui compilent. **Rien n'est branché dans le jeu** : aucun fichier de `src/` n'est modifié, donc le rendu normal et `PLANETARY_MSAA=2` sont inchangés. Aucun commit, aucun push.

## Fichiers ajoutés

Tout est dans `experiments/temporal-contract/` :

- `TemporalFrame.cs` : le contrat, sans dépendance à Vulkan.
- `motion.vert`, `motion.frag` : mouvement en pixels et profondeur commune, pour le sol et les pièces mobiles (`MOVING_PART`).
- `Program.cs` : les vérifications, puis la liste de ce qui manque au moteur.
- `TemporalContract.csproj`, `packages.lock.json`, `.gitignore`.

Le projet n'est ajouté ni à `PlanetaryExpeditions.slnx` ni à `scripts/Test-CI.ps1`.

## Vérifications

| Commande | Résultat |
|---|---|
| `dotnet run --project experiments/temporal-contract/TemporalContract.csproj` | 30 PASS, dont des contrôles volontairement faux ; puis 7 manques sur 7 |
| `dotnet build src/PlanetaryExpeditions/PlanetaryExpeditions.csproj --nologo -v q -p:NuGetAudit=false` | réussi, 0 avertissement |
| `dotnet run --project experiments/msaa-check/MsaaCheck.csproj` | **ÉCHEC, antérieur à ce travail** |

L'échec de `msaa-check` porte sur « only the shadow map's pipeline uses the shadow pass ». `CpuChecks.cs:94` exige une seule occurrence de `layout, shadowPass,`, et `VulkanRenderer.Flight.cs:48` en contient une deuxième, pour l'ombre du drone. Le contrôle s'arrête là : les suivants (application, bords, temps) n'ont pas tourné. Je ne l'ai pas corrigé.

**Non vérifié :**

- Aucune exécution sur GPU, aucune image, aucun temps mesuré.
- Les shaders de mouvement sont compilés, pas exécutés. Seul le calcul C# équivalent est testé.
- `scripts/Test-CI.ps1` n'a pas été lancé.
- `Colossus/Streamline.cs` n'a pas été lu, car il est hors de ce checkout. Sa version 2.14.1 et ses fonctions viennent de la demande.
- Les points marqués « à confirmer » plus bas viennent de mes connaissances générales de Streamline, pas d'une source locale.

## Ce qui bloque

Chemins relatifs à `src/PlanetaryExpeditions/`.

| Besoin | État actuel | Preuve |
|---|---|---|
| Profondeur lisible | Jetée en fin de passe ; l'image n'a pas l'usage `Sampled` | `Rendering/SceneMultisampling.cs:58`, `VulkanRenderer.cs:699` |
| Profondeur cohérente | Le terrain lointain a sa propre projection (25 km), puis la profondeur est effacée avant le terrain proche | `VulkanRenderer.cs:515-522`, `Program.cs:957,967` |
| Mouvement de caméra | Aucune matrice précédente. Les push constants occupent 120 octets sur les 128 garantis : une deuxième matrice n'y tient pas | `shaders/TerrainShaderContract.props:12-16` |
| Mouvement du drone | Seule la pose courante existe, par slot de frame | `VulkanRenderer.Flight.cs:88-93` |
| Couleur de scène | Rendue directement dans l'image de la fenêtre, en sRGB 8 bits | `VulkanRenderer.cs:711`, `:24` |
| Sortie de l'upscaler | La swapchain n'a que `ColorAttachment` et `TransferSrc` | `VulkanRenderer.cs:688` |
| HUD exclu | HUD et oculaire du télescope sont dessinés dans la passe de scène | `VulkanRenderer.cs:535-541` |
| Étiquettes exclues | Fusionnées au mesh du sol en mode diagnostic, avec une profondeur de 0 | `Terrain/TerrainTile.cs:166-171`, `shaders/terrain.vert:20` |
| Coupures de caméra | `DrawFrame` ne reçoit que des matrices et ne peut pas distinguer un saut d'un déplacement | `VulkanRenderer.cs:411` |
| Périphérique Vulkan | Seule `VK_KHR_swapchain` est activée | `VulkanRenderer.cs:159-164` |

Il y a aussi une décision à prendre : `CONTRIBUTING.md:17` demande de ne pas copier par défaut le code de Brutal dans ce dépôt. Reprendre `Streamline.cs` demande donc l'accord de Stef, ainsi qu'une vérification des conditions de redistribution des DLL NVIDIA.

## Ce que le contrat fixe

- **Mouvement** : position précédente moins position courante, en pixels, y vers le bas, sans jitter. Il n'y a pas de vecteur pour un point qui était derrière la caméra.
- **Jitter** : Halton (2, 3), à moins d'un demi-pixel, appliqué uniquement aux matrices de rastérisation.
- **Profondeur** : une seule plage, de 0,1 m à 25 km, pour les deux terrains.
- **Remise à zéro** : première frame, taille, sol, nombre de pièces mobiles ou coupure signalée. Une coupure signalée dans une frame abandonnée s'applique à la suivante.
- **Frame abandonnée** : l'historique et le jitter n'avancent qu'à `Commit`, après `queue.Submit`. `DrawFrame` peut en effet s'arrêter avant (`VulkanRenderer.cs:435-439`).

L'historique d'images appartient à DLSS. Planetary ne doit conserver que les matrices et poses précédentes.

## Plan de migration

Chaque étape est optionnelle à l'exécution et se vérifie seule.

1. **Séparer la scène du HUD.** Rendre la scène dans une image dédiée, la composer dans la fenêtre, puis dessiner HUD, oculaire et étiquettes. Critère : captures identiques au rendu actuel, option activée sans upscaler.
2. **Ajouter la passe de mouvement.** Deux cibles, `RG16F` ou `RG32F` et `R32F`, à un échantillon. Garder l'ordre actuel : lointain, effacement de la profondeur, proche. La profondeur commune est une cible couleur, donc elle survit à cet effacement. Matrices dans un uniform buffer par slot ; poses courante et précédente du drone.
3. **Compléter le mouvement.** Ciel, soleil et lunes : direction à l'infini, que `motion.vert` ne traite pas encore. Valider avec une vue de débogage et une reprojection de l'image précédente, sur un trajet fixe.
4. **Appliquer le jitter dans `DrawFrame`.** Le choix des niveaux de détail (`VulkanRenderer.cs:431`) garde la matrice sans jitter. Transmettre depuis `Program` les coupures et changements de sol : `SelectMoonDestination`, `SetMesh`, `AddNeighbor`, vues cinéma, vue embarquée du drone, ouverture et fermeture du télescope.
5. **Brancher Streamline, DLAA d'abord.** Extensions et fonctionnalités à la création du périphérique (`VulkanRenderer.cs:133-164`), évaluation entre la scène et le HUD. À confirmer dans Colossus : signe du jitter, échelle du mouvement, `R32F` accepté comme profondeur, entrée LDR, formats de sortie.
6. **DLSS ensuite.** Résolution de rendu distincte de celle de la fenêtre, et biais de mip négatif sur les textures.
7. **RR et FG plus tard.** Ils ne font pas partie de cette voie.

**Repli** : si la DLL, la signature, le GPU ou une entrée manque, garder le chemin actuel, 1x ou MSAA 2x. DLAA/DLSS et MSAA doivent être exclusifs.

## Limites à prévoir

- **Rotors** : à 2537 tr/min, ils tournent d'environ 254° par frame à 60 Hz. Les vecteurs sont exacts, mais presque chaque pixel de pale sera découvert ; des traînées restent possibles.
- **Drone sans `PLANETARY_FLIGHT_INSTANCED=1`** : son mesh est recréé avec la pose incluse (`VulkanRenderer.cs:105-111`). Il n'a pas de pose précédente, donc DLSS doit être refusé dans ce mode pendant le vol.
- **Tourbillon de poussière et nuages mobiles** : le premier n'écrit pas de profondeur, les seconds défilent dans le shader. Il faudra un masque ou un refus.
- **Fil de fer** : à refuser.

## Suite proposée

Faire l'étape 1 seule. Elle ne dépend ni de NVIDIA ni de Colossus, et toutes les suivantes en ont besoin.

MARS-STREAMLINE-01-DONE
