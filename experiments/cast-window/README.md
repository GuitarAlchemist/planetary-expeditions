# Diffuser Planetary Expeditions · prototype isolé

Deux objectifs distincts : **Chromecast sur le réseau local** et **visionnage à
distance sur Internet**. Cette expérience ne démarre ni capture sur le réseau,
ni serveur, ni tunnel. Elle ne change pas la scène en cours.

## Entrée dans Planetary (prototype opt-in)

Lancer la scène interactive avec `PLANETARY_CAST=1`. Avec les vrais
caractères Segoe (`PLANETARY_REAL_TEXT=1`), le bouton **CAST TO TV / F10**
(ou **DIFFUSER TV / F10** en français) apparaît sous le globe, hors du
télescope, de la roue et de la confirmation de sortie. F10 fonctionne
aussi sans le HUD, ou depuis une lune. L'app ouvre exclusivement une
nouvelle fenêtre Chrome sur le fichier local `cast/cast-tab.html` livré
avec le binaire. Elle ne lance ni serveur, ni capture, ni diffusion.

1. Dans Chrome, clique **Choisir la fenêtre** et sélectionne précisément la
   fenêtre Planetary Expeditions (pas le bureau).
2. Vérifie visuellement son aperçu. Chrome n'expose pas une identité fiable
   de l'exécutable sélectionné à la page.
3. Menu Chrome **Caster**, puis **Sources / Caster l'onglet**, et sélectionne
   ta TV sur ton réseau local.
4. Pour arrêter, clique **Arrêter l'aperçu** et arrête la diffusion depuis
   le menu Chrome. Fermer la page arrête les pistes locales aussi.

L'anglais est le choix par défaut; la langue suit
`PLANETARY_TEXT_LANG=fr`. La page n'ouvre pas de connexion réseau.
Si Chrome est absent, le journal affiche le chemin local à ouvrir
manuellement; aucune autre application n'est utilisée par défaut.
L'entrée est désactivée en replay caché et par défaut. Enlever le flag
rétablit l'interface précédente. Aucun compte ni profil Delta n'est
réutilisé. Le transfert sur un appareil réel exige le choix de l'utilisateur.

Contrôles CPU : plan exact Chrome + URL fichier, off/replay/quit/roue/focus,
packaging HTML/JS, localisation, budget combiné topographie et HUD.
Aucun résultat de capture Vulkan ou de lecture sur Chromecast encore.

## Chromecast natif : réutiliser Delta, pas réimplémenter Cast

Delta Remote a déjà le transport nécessaire. Dans Brickyard au commit
`197a809` :

- `remote/main.go` accepte `-title` et `-exe` et transmet la même sélection au
  flux WebRTC et à `newTV`.
- `remote/window_windows.go` exige exactement une fenêtre visible : titre
  exact plus basename de son exécutable. Zéro ou plusieurs = aucun flux.
- `remote/tv.go` sélectionne un Chromecast, capture cette fenêtre par HWND
  avec Windows Graphics Capture, génère HLS 720p30, puis remet le lien
  local au Default Media Receiver de Google avec `castv2.go`. Ce chemin ne
  requiert pas d'ID d'application Cast. Il est LAN seulement, avec un délai HLS.
- `remote/guests.go` expose les actions TV **uniquement** sur le contrôleur
  authentifié en boucle locale. Le lecteur HLS, lui, récupère le flux via
  un chemin aléatoire temporaire sur le LAN.

L'adaptateur Planetary lit la fenêtre et produit seulement le plan attendu,
sans lire de jeton et sans envoyer de requête. Depuis cette expérience, dans
`cmd.exe` :

```bat
pwsh -NoProfile -File New-PlanetaryCastPlan.ps1 -Receiver "Nom exact de ta TV"
```

Le plan fournit le titre exact et `PlanetaryExpeditions.exe` pour la
passerelle, le HWND/PID à titre **diagnostic** et le corps de la demande de
démarrage pour la TV nommée. Ne pas réutiliser un HWND mis en cache : Delta
refait la recherche immédiatement avant la capture. Ne jamais caster par
défaut vers le premier appareil découvert. Après découverte, exiger **un
seul** appareil correspondant au nom choisi ; Delta seul ne refuse pas les
noms dupliqués. Pendant le cast, l'utilisateur peut l'arrêter depuis la
commande propriétaire ou la TV. Vérifier à terme la fermeture de fenêtre,
l'arrêt FFmpeg et la suppression des segments temporaires.

**Avant intégration active :** une instance/profil Planetary distinct de Delta,
sur des ports explicitement choisis. Delta actuel utilise un dossier d'état
fixe sous LocalAppData qui contient ses appairages, certificat et lien de
pairage : ne pas démarrer une seconde instance avec cet état partagé, changer
la cible de l'instance active, ou lire/copier ses identifiants. Rendre son
profil explicite dans un petit changement Delta, puis conserver la commande
TV authentifiée sur loopback. Pas de réservation de port ni de règle pare-feu
sans choix du propriétaire. Le script présent ne lance pas Delta et ne prétend
pas avoir diffusé.

## Repli local : uniquement la fenêtre avec Chrome, sans infrastructure

Ouvrir `cast-tab.html` dans Chrome. Choisir **Fenêtre**, puis **Planetary
Expeditions**, vérifier l'aperçu, puis dans le menu Chrome **Caster →
Sources → Caster l'onglet** et choisir sa TV sur le même réseau.
Le bouton **Arrêter l'aperçu** coupe les pistes ; arrêter aussi le cast dans
le menu Chrome. L'onglet ne demande pas d'audio et n'utilise aucun serveur.
Le navigateur n'expose pas une identité d'exécutable fiable : choisir et
vérifier visuellement la fenêtre correcte. Une surface de type écran,
onglet ou inconnue est rejetée avant toute prévisualisation.

Cette page locale requiert que Chrome autorise `getDisplayMedia` depuis un
fichier local. Si le navigateur ou une politique bloque l'API, elle n'ouvre
pas de serveur et ne bascule pas vers le bureau. Le [mode Cast écran de
Chrome](https://support.google.com/chrome/answer/3228332) reste possible
manuellement, mais il expose tout l'écran choisi, pas seulement Planetary.
Voir aussi les [contrôles de capture Chrome](https://developer.chrome.com/docs/web-platform/screen-sharing-controls/)
et la [politique d'origine fichier](https://www.w3.org/TR/secure-contexts/).

Pour une cinématique déjà exportée et sans audio, ouvrir le MP4 dans Chrome
(`Ctrl+O`) puis caster **cet onglet**, sans exécuter la scène et sans envoi
de fichier vers Internet.

## Internet : reprendre le contrôle d'accès Delta, pas le tunnel de l'Observatoire

Dans `demo-cast` au commit `facc1db`, la recette de l'Observatoire est
capture Windows de la fenêtre → H.264/NVENC → HLS fMP4, segments de 2 s →
serveur loopback. Le mode `public` expose un lien Cloudflare temporaire
qui n'est **pas** une authentification. Bon modèle vidéo pour une
démonstration à diffusion explicitement publique, pas pour un partage
privé par défaut.

Pour une vue Internet privée, repartir de la sélection fenêtre **vidéo seule**
de Delta et de `remote/server.go` + `remote/guests.go` : passerelle HTTPS
authentifiée, invitations ciblées/révocables, spectateurs limités et WebRTC
via relais TURN. Ne pas réutiliser le service de voix, le micro, ni les codes
de Delta. N'exposer que l'entrée invités autorisée, jamais les routes TV
locales, le HLS LAN ni un contrôleur du bureau. Un spectateur distant peut
regarder dans son navigateur ; Chromecast chez lui reste un cast **local**
de cet onglet. La variante CAF/WebRTC décrite dans `cast/README.md` de Delta
est un prototype séparé et non validé, pas une exigence pour le chemin ci-dessus.

Restent à valider avant tout déploiement : instance et state Planetary
isolés, TV consentie, invité explicitement autorisé, HTTPS/appairage, refus
hors périmètre, contrôle de l'arrêt et preuve de la lecture sur l'appareil.
Aucun tunnel, publication, partage ou déploiement n'a été effectué.

## Tests CPU

```bat
pwsh -NoProfile -File New-PlanetaryCastPlan.ps1 -SelfTest
node --test cast-tab.test.cjs
```

Ces tests utilisent des fenêtres et pistes simulées. Ils ne prouvent pas la
capture Vulkan ni le comportement d'un Chromecast physique.
