# Visionnement Internet privé — profil Planetary

Chromecast sur le réseau local et visionnement Internet sont des transports
séparés. La passerelle Internet est un mode opt-in de la passerelle existante
Delta/Brickyard (`delta-remote`), avec capture Windows de l'unique fenêtre
Planetary, H.264 720p30 et WebRTC via TURN. Il n'y a pas de capture du bureau,
de micro, de voix, de contrôle à distance, ni d'état/appairage Delta.

**Implémentation locale testée :** Brickyard, branche
`proto/planetary-private-cast`, commit
`dc4b0b631d6afdd46e529e558c1876f4ceac5626` (base `197a809`). Dans cette branche,
voir `remote/README.md` (Planetary Expeditions: private, video-only Internet
profile). Ce commit n'est pas publié et ne fait pas partie de la scène
Planetary. Il doit être intégré côté Brickyard avant une distribution.

## Utilisation, à la demande du propriétaire

1. Compiler le binaire dédié : dans le dossier `remote` de la branche
   Brickyard, exécuter `go build -o planetary-remote.exe .`.
2. Provisionner des identifiants TURN dédiés à Planetary dans
   `%LOCALAPPDATA%\planetary-remote\turn.json`. Pas de copie du fichier Delta :
   le profil refuse tout chemin redirigé, et relit le fichier dédié uniquement
   après une invitation authentifiée. Ces identifiants ne sont jamais mis dans
   cette recette, Git, ni la ligne de commande.
3. Choisir un hôte HTTPS autorisé et un port local explicite libre, différent
   des ports Delta. Le tunnel HTTPS ne doit atteindre que l'entrée invité
   `127.0.0.1:<port>` et préserver Host. Il reste à configurer avec le propriétaire;
   aucune URL publique non authentifiée, aucun tunnel ou règle pare-feu n'est
   créé automatiquement.
4. Ouvrir une seule fenêtre Planetary. Le plan par défaut ne démarre rien et
   refuse zéro ou plusieurs fenêtres portant le titre exact, ou un autre
   exécutable. Exemple, à partir du dossier de cette recette (les chemins et
   le domaine sont des exemples à remplacer par les valeurs vérifiées) :

   ```bat
   pwsh -NoProfile -File New-PlanetaryInternetCastPlan.ps1 -GatewayExecutable C:\path\planetary-remote.exe -GuestHost planetary.example.net -GuestPort 18812
   ```

   Après vérification du plan de diffusion et du hash SHA256 du binaire,
   ajouter `-Launch -GatewaySha256 <le SHA256 vérifié>` pour lancer la passerelle
   au premier plan. Cette commande optionnelle ne démarre que l'origine locale
   du flux invité; elle ne démarre aucun tunnel. La passerelle vérifie de nouveau
   l'existence de la fenêtre et s'arrête de capturer si cette recherche devient
   ambiguë ou invalide.
5. Dans le terminal privé de la passerelle, taper `invite` pour un lien à usage
   unique (expiration une heure), à transmettre uniquement au spectateur voulu.
   Son navigateur ne négocie que la vidéo reçue. Cette invitation à capacité
   est l'authentification du spectateur; ce n'est pas un contrôle d'identité.
   Pour une validation d'identité additionnelle, prévoir la politique d'accès
   autorisée sur l'hôte invité avant l'exposition. Le terminal n'est jamais
   capturé. `end` révoque tout accès et arrête les lecteurs, `quit` arrête aussi
   le processus et son port local. Le spectateur peut caster son propre onglet
   vers son Chromecast local.

## Validation

`pwsh -NoProfile -File New-PlanetaryInternetCastPlan.ps1 -SelfTest` : neuf
contrôles hors réseau (plan, faux HWND/PID, ambiguïté, hôte, port, isolation du
binaire). Le mode privé de Brickyard possède six contrôles Go dédiés, quatre
contrôles navigateur JS (dont un pour ne négocier que la vidéo), et la suite
CPU/loopback existante passe hors tests de déploiement et de capture réelle.
Le binaire est compilé et l'option étrangère `-brain` est refusée avant toute
écoute réseau.

**Reste à valider avec le propriétaire :** identifiants TURN Planetary, hôte
HTTPS/tunnel autorisé, connexion depuis un autre réseau, réception de la vraie
fenêtre Vulkan, fermeture après révocation. Aucune diffusion Internet réelle ni
aucune connexion à un appareil n'a été effectuée à ce stade. Ce prototype ne
prétend pas que la scène est déjà visible sur Internet.

## Variante recommandée pour le téléphone de Stef : Tailnet-only

Si le spectateur est déjà connecté au même tailnet Tailscale autorisé, le
profil direct évite un nouveau compte TURN. Brickyard commit
`21e00e72bb2e632a887fa7f4adeda7bd488037fa` (sur `dc4b0b6`) ajoute ce mode.
L'adresse média doit être explicitement assignée à l'interface Tailscale
active (IPv4 100.64/10 ou IPv6 fd7a:115c:a1e0::/48) ; le profil n'accède à
aucune configuration TURN ou Delta. La signalisation est uniquement sur le
port TCP loopback choisi, derrière une route Serve HTTPS privée distincte.
Le média UDP/ICE-lite est lié à l'adresse et au port Tailscale explicitement
choisis, filtre l'autre famille, le LAN, les adresses publiques et les
candidats relay. Aucun STUN/TURN, aucune ouverture publique, aucun Funnel.
Si l'UDP autorisé sur le tailnet n'est pas accessible, la connexion échoue
plutôt que de basculer vers un autre réseau. Le navigateur peut annoncer un
hôte mDNS opaque : le serveur retire ce nom non résolu et ne peut apprendre
qu'une adresse du tailnet par des vérifications ICE authentifiées de la
connexion entrante. Le test loopback initialise un tel échange sans candidats
utilisables dans l'offre, sur un mux UDP dédié, puis force la révocation.
L'accès à la page via le tailnet ne remplace pas l'invitation à usage unique.
Tailscale peut utiliser son propre transport/DERP normal ; aucun nouveau
relais TURN dédié n'est requis.

Plan seulement (adapter les valeurs au poste, ne rien lancer) :

```powershell
pwsh -NoProfile -File New-PlanetaryInternetCastPlan.ps1 `
  -GatewayExecutable 'C:\path\planetary-remote.exe' `
  -GuestHost 'viewer.example.ts.net:9443' -GuestPort 18812 `
  -Tailnet -TailnetIP 100.64.0.10 -MediaPort 18811
```

La sortie marque `TAILNET_DIRECT`. Le binaire possède aussi un préflight
sans socket : utiliser les arguments du plan et ajouter `-preflight`. La
vérification refusant une adresse hors interface Tailscale et une fenêtre
ambiguë est dans le vrai binaire, pas seulement le plan. `-Launch` exige
toujours le SHA256 de la compilation explicitement vérifiée. L'adaptateur ne
modifie jamais `tailscale serve` ; le port HTTPS doit être ajouté par le
propriétaire, après vérification de l'absence du port 9443 et sans toucher à
443/8443. Voir les commandes exactes d'ajout et de retrait de cette seule
route dans le README de Brickyard. `end` puis `quit` arrêtent les invités et
la passerelle avant la suppression ciblée de la route. Ne pas utiliser
`tailscale serve reset`. La commande `invite` imprime un lien privé sur le
terminal du propriétaire ; ne pas enregistrer ce terminal ou sa sortie.

Contrôles : `-SelfTest` 16/16 ; Brickyard 73 tests CPU/loopback verts,
dont ICE-lite, filtre et révocation. Le vrai CLI `-preflight` a réussi
avec la scène ouverte et l'interface Tailscale active. La réception sur
le téléphone reste une validation distincte à faire, avec Stef.
