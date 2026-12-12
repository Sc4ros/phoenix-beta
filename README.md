# Discord Phoenix – Lanceur

Petit lanceur Windows qui ouvre toujours Discord en mode **Phoenix**, la nouvelle version de Discord réécrite en Rust.

Un double-clic sur `Discord Phoenix.exe` suffit : plus besoin de passer par les paramètres de Discord pour basculer sur Phoenix.

---

## Ce que fait le lanceur

À chaque lancement, il suit ces étapes :

1. **Discord n'est pas installé** sur le PC : il propose d'ouvrir la page de téléchargement officielle (`https://discord.com/download`).
2. **Discord est installé mais pas Phoenix** : il demande s'il doit installer Phoenix. Si tu acceptes, il lance l'installeur officiel de Discord (`updater_bootstrap.exe --distribution phoenix`), qui télécharge Phoenix depuis les serveurs de Discord (environ 500 Mo).
3. **Phoenix est installé** : il règle Discord sur Phoenix, puis lance Discord par le lanceur officiel.

Le lanceur ne modifie aucun fichier de Discord, à part le petit fichier de réglage `launcher_settings.toml`. Il ne contient aucun fichier de Discord : tout passe par l'installation officielle déjà présente sur le PC.

---

## Installation

Aucune installation n'est nécessaire. Place `Discord Phoenix.exe` où tu veux (Bureau, barre des tâches…) et lance-le.

Pour l'épingler à la barre des tâches : clic droit sur l'exe → **Afficher d'autres options** → **Épingler à la barre des tâches**.

---

## Configuration requise

- Windows 10 ou 11
- .NET Framework 4, déjà inclus dans Windows
- Discord **stable**, installé à l'emplacement par défaut : `%LOCALAPPDATA%\Discord`

---

## Limites

- **Discord PTB et Canary ne sont pas pris en charge** : ils s'installent dans d'autres dossiers (`DiscordPTB`, `DiscordCanary`).
- **Phoenix doit être proposé par Discord.** Si Discord ne le propose pas encore pour un PC ou un compte, l'installation échoue. Le lanceur affiche alors un message d'erreur au lieu d'ouvrir l'ancien client sans prévenir.
- Phoenix est encore en phase de test chez Discord : des bugs sont possibles.

---

## Revenir à l'ancien Discord

Dans Discord : **Paramètres → Phoenix → Revenir à la version précédente**.

Tu peux aussi ouvrir Discord par son raccourci habituel (menu Démarrer) après avoir fait ce changement. Le lanceur Phoenix, lui, remettra toujours Phoenix.

---

## Comment ça marche (détails techniques)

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

Le lanceur écrit `phoenix` dans ce fichier, puis démarre `Discord.exe` à la racine du dossier. Comme le dossier `phoenix-...` change de nom à chaque mise à jour, le lanceur ne pointe jamais directement dessus : il passe par le lanceur officiel, ce qui fonctionne même après une mise à jour.

---

## Fichiers du projet

| Fichier | Rôle |
|---|---|
| `DiscordPhoenix.cs` | Code source du lanceur (C#) |
| `phoenix.ico` | Icône de l'exe (16 à 256 px) |
| `phoenix.png` | Icône en grand format (1024 px) |
| `Discord Phoenix.exe` | Le lanceur compilé |

### Recompiler

Dans PowerShell, depuis le dossier du projet :

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize /win32icon:phoenix.ico "/out:Discord Phoenix.exe" /r:System.Windows.Forms.dll /r:System.Core.dll DiscordPhoenix.cs
```

---

## Avertissement

Ce lanceur est un outil personnel non officiel. Il n'est ni affilié à Discord Inc. ni approuvé par Discord Inc. « Discord » et le logo Discord sont des marques de Discord Inc.
