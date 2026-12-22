# Roblox Hub Manager

Gestionnaire de comptes Roblox et anti-AFK dans une seule application Windows. Elle lance un ou plusieurs comptes dans un jeu, relie chaque fenêtre à son compte et évite la déconnexion après 20 minutes d'inactivité.

Version de test : le lancement n'a pas encore été essayé avec de vrais comptes. Windows 11 64 bits.

## Comptes

« Ajouter un compte » ouvre la page de connexion de Roblox dans une fenêtre Edge ou Chrome séparée. L'application ne voit ni l'identifiant ni le mot de passe : elle récupère la session une fois la connexion faite, puis efface ce profil de navigation.

« Importer depuis RAM » reprend les comptes de Roblox Account Manager sans modifier son fichier. Les mots de passe qu'il contient sont ignorés. Un fichier protégé par un mot de passe principal n'est pas pris en charge.

Les comptes sont dans `%APPDATA%\RobloxHubManager\comptes.dat`, chiffré par Windows pour l'utilisateur courant. Une session donne accès au compte : ce fichier ne doit pas être partagé. Un programme malveillant lancé sur la même session Windows pourrait le déchiffrer.

## Lancement

Le champ « Jeu à rejoindre » accepte le numéro d'un jeu, son lien ou un lien de serveur privé. Laissé vide, il ouvre seulement Roblox. Les jeux lancés sont gardés dans « Mes jeux ».

Ouvrir plusieurs Roblox à la fois est une option, désactivée par défaut. L'anti-triche de Roblox peut considérer cet usage comme suspect.

Le minuteur, le mode, le son et la couleur sont propres à chaque compte.

## Jeux

L'onglet Jeux garde des jeux, ajoutés par leur numéro ou leur lien, et des serveurs privés, ajoutés par leur lien. Un serveur privé prend le pseudo de son propriétaire et peut être renommé. « Rejoindre avec » choisit le compte utilisé.

La flèche à côté de Join propose de rejoindre un ami en jeu. Les amis qui cachent leur partie dans leurs réglages Roblox ne peuvent pas être rejoints.

« Ouvrir Roblox » ouvre seulement l'accueil de Roblox.

## Réseau

L'application contacte les services de Roblox pour les comptes et les lancements, et GitHub pour les mises à jour, uniquement sur clic.

## Compilation

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Le script utilise le compilateur C# fourni avec Windows (.NET Framework 4.8) et place l'exécutable dans `dist`.

## Licence et crédits

GPL-3.0, voir `LICENSE`. Le lancement des comptes, la lecture du fichier de comptes et l'ouverture de plusieurs Roblox s'appuient sur [Roblox Account Manager](https://github.com/ic3w0lf22/Roblox-Account-Manager) d'ic3w0lf22, sous la même licence. L'anti-AFK vient de [Roblox Anti-AFK](https://github.com/Delta-001/Roblox-Anti-AFK).

Projet non affilié à Roblox Corporation.
