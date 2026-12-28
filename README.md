# Roblox Hub Manager

A Windows app that manages your Roblox accounts and keeps them from being kicked for inactivity. It launches one or several accounts into a game, links each window to its account, and sends a key before Roblox's 20 minute idle limit.

## Download

[Roblox-Hub-Manager.exe](https://github.com/Delta-001/Roblox-Hub-Manager/releases/latest/download/Roblox-Hub-Manager.exe) (Windows 11, 64-bit)

There is nothing to install. The file is not signed, so SmartScreen may block it the first time: click "More info", then "Run anyway".

This is an early version. It has been tested against a simulated Roblox server, and launching has not been confirmed with real accounts yet. The interface is in French.

## Accounts

"Ajouter un compte" opens the Roblox login page in a separate Edge or Chrome window. The app never sees your username or password. It picks up the session once you are logged in, then deletes that browser profile.

"Importer depuis RAM" copies your accounts from Roblox Account Manager without changing its file. Saved passwords are ignored. Files locked with a master password are not supported.

Hold the left mouse button on an account to move it up, down or into another group. Press Esc to cancel.

Accounts are stored in `%APPDATA%\RobloxHubManager\comptes.dat`, encrypted by Windows for the current user. A session gives full access to an account, so never share this file. Malware running under the same Windows user could still decrypt it.

### Frame rate

"Limite de FPS", in the settings, has three choices: keep the Roblox setting, choose a limit from 1 to 2000 with the slider or by typing it, or remove the limit. The app only changes one number, `FramerateCap`, in Roblox's own settings file. Roblox reads it when it starts, so the choice applies to all accounts at their next launch. "Appliquer maintenant" closes and reopens an account in the same game, after confirmation. It returns to the same private server if it was launched there from the app, otherwise it may land in another server. Roblox itself stops around 1000 FPS. Going back to the Roblox setting restores the previous limit. The Roblox menu only offers values from 60 to 240, so anything outside that range is not official.

## Games

The "Jeux" tab holds your games. Type a name to search Roblox, or paste a game ID, a game link or a private server link. Clicking the empty field lists the most played games. Games can be marked as favorites, which stay at the top, and sorted into groups. "Rejoindre avec" selects the account to use.

Join puts the account in a public server. The arrow next to it opens two more options:

- "Serveurs privés" lists the private servers this account can enter for that game: its own, the ones it was invited to, and the ones you added by link. The list can be searched, and servers can be renamed and marked as favorites. For a server added by link, the ⋯ menu can copy its link. Adding a private server link also adds its game.
- "Rejoindre un ami" lists friends who are currently in a game. Friends who hide their activity in their Roblox settings cannot be joined.

"Ouvrir Roblox" opens the Roblox home screen without joining anything.

The launch field in the "Comptes" tab accepts a game ID, a game link, a private server link, a username or a profile link. With a username, the app first checks that the player is in a game and can be joined by the selected account. For a username made only of digits, put `@` in front.

## Friends

The "Amis" tab shows the friends of the selected account as a grid of avatars: favorites first, then friends in a game, then friends online. Offline friends are shown on demand. The search field accepts a username, a display name or the name of a game. The list refreshes every 90 seconds while the tab is open.

Clicking a friend lists the private servers they own that are open to the selected account, across all games. Those servers can be joined, renamed and marked as favorites. Roblox only returns private servers game by game, so the app checks the games where a server is shared with the account, the game the friend is playing, and the games of the "Jeux" tab. A server in any other game may be missing.

Favorite friends have a bell. When it is on, a notification appears within about a minute after they enter a game, with a button to join them. It also works when the window is closed, and never takes the focus. All friend alerts can be turned off in the settings.

## Anti-AFK

Each account has its own timer, 19 minutes by default. When it runs out, the app gives the Roblox window focus for a fraction of a second, sends a key, and returns focus to the window you were using. Performance mode, sound and reminders are also set per account.

Windows blocks this while the PC is locked (Win+L). Turning the screen off is fine.

When you close a Roblox window, Roblox keeps a hidden copy of itself running near the clock. The app stops that copy for accounts it launched, and before each launch. The first part can be turned off in the settings.

Running several Roblox windows at once is optional and off by default. Roblox's anti-cheat may see it as suspicious.

## Network

The app contacts Roblox for accounts, games and launches. It contacts GitHub only when you click the update button.

## Build

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

The script uses the C# compiler included with Windows (.NET Framework 4.8) and writes the executable to `dist`.

## License and credits

GPL-3.0, see `LICENSE`. Account launching, reading the account file and multi-instance support are based on [Roblox Account Manager](https://github.com/ic3w0lf22/Roblox-Account-Manager) by ic3w0lf22, under the same license. The anti-AFK comes from [Roblox Anti-AFK](https://github.com/Delta-001/Roblox-Anti-AFK).

Not affiliated with Roblox Corporation.
