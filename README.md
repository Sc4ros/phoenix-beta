# Discord Phoenix – Lanceur

Petit lanceur Windows pour **activer ou désactiver Phoenix**, la nouvelle version de Discord réécrite en Rust, et ouvrir Discord dans la bonne version.

![Fenêtre du lanceur](screenshot.png)

---

## La fenêtre

Au lancement de `Discord Phoenix.exe`, une petite fenêtre s'ouvre :

- **L'état actuel** : « Phoenix activé » ou « Version classique », avec le numéro de version installé.
- **Le bouton principal** change selon la situation :
  - **Passer à Phoenix** : active Phoenix et ouvre Discord.
  - **Ouvrir Phoenix** : Phoenix est déjà activé, ouvre simplement Discord.
  - **Redémarrer en Phoenix** : Discord est ouvert dans l'ancienne version et va redémarrer.
  - **Installer Phoenix** : Phoenix n'est pas encore installé sur ce PC.
- **Le lien du dessous** permet de revenir à la version classique ou de l'ouvrir.
- **Un message** sous le bouton prévient avant tout ce qui a un effet visible : téléchargement d'environ 500 Mo, redémarrage de Discord s'il est ouvert, ou erreur.

La fenêtre se ferme toute seule une fois Discord lancé. `Entrée` déclenche le bouton principal, `Échap` ferme la fenêtre, et on la déplace en la faisant glisser n'importe où.

> Pourquoi redémarrer Discord ? Les deux versions peuvent tourner en même temps. Si l'ancienne version est ouverte, changer le réglage ne suffit pas : le lanceur la ferme puis rouvre Discord dans la bonne version.

---

## Options sans fenêtre

Pratiques pour créer des raccourcis qui basculent en un clic :

| Option | Effet |
|---|---|
| `--phoenix` | Passe à Phoenix et ouvre Discord |
| `--classic` | Passe à la version classique et ouvre Discord |

Exemple de raccourci : clic droit sur le Bureau → **Nouveau** → **Raccourci**, puis comme cible :

```
"C:\chemin\vers\Discord Phoenix.exe" --classic
```

Si la version demandée n'est pas installée, une boîte de dialogue demande s'il faut l'installer. L'installeur officiel de Discord s'affiche alors avec sa propre progression.

---

## Ce qui est installé et modifié

- Pour installer une version manquante, le lanceur utilise l'installeur officiel de Discord (`updater_bootstrap.exe --distribution phoenix`, déjà présent sur le PC). Celui-ci télécharge depuis les serveurs de Discord.
- Le seul fichier de Discord modifié est le petit fichier de réglage `launcher_settings.toml`.
- Le lanceur ne contient aucun fichier de Discord.

---

## Configuration requise

- Windows 10 ou 11 (coins arrondis sous Windows 11)
- .NET Framework 4, déjà inclus dans Windows
- Discord **stable**, installé à l'emplacement par défaut : `%LOCALAPPDATA%\Discord`

---

## Limites

- **Discord PTB et Canary ne sont pas pris en charge** : ils s'installent dans d'autres dossiers.
- **Phoenix doit être proposé par Discord.** Si Discord ne le propose pas encore pour un PC ou un compte, l'installation échoue et le lanceur affiche un message.
- **Redémarrer Discord le ferme brutalement** : un appel vocal en cours serait coupé. Le lanceur prévient avant.
- Phoenix est encore en phase de test chez Discord : des bugs sont possibles.

---

## Police d'écriture

Discord utilise sa propre police, **gg sans**, qui est propriétaire et n'est pas fournie sous forme de fichier. Le lanceur utilise donc la plus proche disponible sur le PC :

1. **Inter**, si elle est installée ;
2. **Noto Sans**, la police de secours prévue par Discord ;
3. **Segoe UI**, présente sur tous les Windows.

---

## Comment ça marche

Discord installe les deux clients côte à côte dans `%LOCALAPPDATA%\Discord` :

| Dossier | Contenu |
|---|---|
| `app-1.0.xxxx` | Ancien client (Electron) |
| `phoenix-2.0.xxxxxx` | Phoenix (Rust) |
| `launcher_settings.toml` | Indique quel client lancer |

Le fichier `launcher_settings.toml` contient une seule ligne :

```toml
distribution = "phoenix"   # ou "app" pour l'ancien client
```

Le lanceur écrit la bonne valeur dans ce fichier, ferme Discord s'il tourne dans l'autre version, puis démarre le lanceur officiel `Discord.exe`. Comme le dossier `phoenix-...` change de nom à chaque mise à jour, le lanceur ne pointe jamais directement dessus.

Une fois le réglage fait, le raccourci habituel de Discord ouvre aussi la bonne version.

---

## Fichiers du projet

| Fichier | Rôle |
|---|---|
| `DiscordPhoenix.cs` | Code source du lanceur (C#) |
| `phoenix.ico` | Icône de l'exe (16 à 256 px) |
| `phoenix.png` | Icône en grand format, intégrée à la fenêtre |
| `screenshot.png` | Capture d'écran de la fenêtre |

L'exe compilé est publié dans les [Releases](../../releases).

### Recompiler

Dans PowerShell, depuis le dossier du projet :

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize /win32icon:phoenix.ico /resource:phoenix.png "/out:Discord Phoenix.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll DiscordPhoenix.cs
```

---

## Avertissement

Ce lanceur est un outil personnel non officiel. Il n'est ni affilié à Discord Inc. ni approuvé par Discord Inc. « Discord » et le logo Discord sont des marques de Discord Inc.
