# Roblox Hub Manager

A Windows app that manages your Roblox accounts and keeps them from being kicked for inactivity. It launches one or several accounts into a game, links each window to its account, and sends a key before Roblox's 20 minute idle limit.

## Download

[Roblox-Hub-Manager.exe](https://github.com/Delta-001/Roblox-Hub-Manager/releases/latest/download/Roblox-Hub-Manager.exe) (Windows 11, 64-bit)

There is nothing to install. The file is not signed, so SmartScreen may block it the first time: click "More info", then "Run anyway".

The interface is available in English and French. A new install follows the language of Windows, and it can be changed in Settings > Appearance.

## Accounts

Accounts that are in a game appear as tiles with a live view of their window. The ring around the avatar shows the time left before the next anti-AFK key. Closed accounts appear below as simple avatars, sorted by group. Click an account to select it, Ctrl+click to select several, double-click a tile to open its window.

The panel at the bottom controls the selected accounts, whether they are open or not. It has three dials (anti-AFK, reminder and FPS), and each one also accepts an exact value. "Play again" lists the last games and private servers of the account. Right-click an account to join a game or a private server, or to put the account in a group or team. The "Play again" history is read from Roblox's local logs, so it covers games played while the app was running.

"Tidy up" resizes every open Roblox window so that they all fit on one screen, or across all screens. "Put back as before" restores their size and position. Tidied windows are not minimized by the sleep mode. The app can also do this each time an account opens or closes. It is also in the menu of the tray icon.

A team saves a set of accounts and a game, and launches them in one click.

"Add an account" opens the Roblox login page in a separate Edge or Chrome window. The app never sees your username or password. It picks up the session once you are logged in, then deletes that browser profile. If the Roblox page returns an error, the window reloads it until it comes back.

When a Roblox window belongs to an account that is not in the list, the app offers to add it. You still log in once: the app does not copy the session of the Roblox client.

Every three days, the app asks Roblox whether each account is still signed in, without opening a game. Once a week it reminds you of accounts that were not used or that need a new login. Both can be turned off in the settings.

"Import from RAM" copies your accounts from Roblox Account Manager without changing its file. Saved passwords are ignored. Files locked with a master password are not supported.

Hold the left mouse button on a closed account to move it, including into another group. Press Esc to cancel.

Accounts are stored in `%APPDATA%\RobloxHubManager\comptes.dat`, encrypted by Windows for the current user. A session gives full access to an account, so never share this file. Malware running under the same Windows user could still decrypt it.

Each Roblox window shows the username of its account in the taskbar. Before a launch, the app compares the free memory with what the open Roblox windows use, and asks first when there is not enough room. Both can be turned off in the settings.

### Statistics

The small chart button at the top opens the play time per account and per game, the disconnections and the anti-AFK keys sent, for the last night, today, 7 days, 30 days or since the beginning. Only the time when the app is running is counted. This data stays on your PC, in `stats.dat`, encrypted like the accounts, and can be cleared from the same window.

### Frame rate

"FPS limit", in the settings, has three choices: keep the Roblox setting, choose a limit from 1 to 2000, or remove the limit. Each account can also have its own limit, set from the panel of the "Accounts" tab. The app only changes one number, `FramerateCap`, in Roblox's own settings file. Roblox reads it when it starts, so the choice applies at the next launch of each account. "Apply now" closes and reopens an account in the same game, after confirmation. It returns to the same private server if it was launched there from the app, otherwise it may land in another server. Roblox itself stops around 1000 FPS. Going back to the Roblox setting restores the previous limit. The Roblox menu only offers values from 60 to 240, so anything outside that range is not official.

## Games

The "Games" tab holds your games. Type a name to search Roblox, or paste a game ID, a game link or a private server link. Clicking the empty field lists the most played games. Games can be marked as favorites, which stay at the top, and sorted into groups. "Join with" selects the account to use.

"Recent games" shows where the selected account played last, private servers included, with the 30 latest sessions per account. One click on a card takes the account back there. If it is already in a game, the app asks before leaving it. The three dots add the game to your list or remove it from the recent ones. The list combines what the app sees while it runs with the recent games shown on the account's Roblox home page, so games played without the app appear too. Roblox does not document that list, and it does not say which server was used. A private server is recognized only when it was joined from the app.

The app checks favorite games every 10 minutes and sends an alert when one of them is updated by its creators. This can be turned off in the settings.

Join puts the account in a public server. The arrow next to it opens two more options:

- "Private servers" lists the private servers this account can enter for that game: its own, the ones it was invited to, and the ones you added by link. The list can be searched, and servers can be renamed and marked as favorites. For a server added by link, the ⋯ menu can copy its link. Adding a private server link also adds its game. If a friend already gives access to that server, it is not listed twice. A server can be pinned for the account: it then appears above the recent games, in the order you choose.
- "Join a friend" lists friends who are currently in a game. Friends who hide their activity in their Roblox settings cannot be joined.

"Open Roblox" opens the Roblox home screen without joining anything.

The launch field in the "Accounts" tab accepts a game ID, a game link, a private server link, a username or a profile link. With a username, the app first checks that the player is in a game and can be joined by the selected account. For a username made only of digits, put `@` in front.

## Friends

The "Friends" tab shows the friends of the selected account as a grid of avatars: favorites first, then friends in a game, then friends online. Offline friends are shown on demand. The search field accepts a username, a display name or the name of a game. The list refreshes every 90 seconds while the tab is open.

Clicking a friend lists the private servers they own that are open to the selected account, across all games. Those servers can be joined, renamed and marked as favorites. Roblox only returns private servers game by game, so the app checks the games where a server is shared with the account, the game the friend is playing, and the games of the "Games" tab. A server in any other game may be missing.

Favorite friends have a bell. When it is on, a notification appears when they enter a game, with a button to join them. Clicking the bell again limits it to certain games. It also works when the window is closed, and never takes the focus.

The app listens to the same live connection as the Roblox website, so the alert usually takes a second or two. Roblox does not document that connection, so the app also checks once a minute in case it stops working. The settings can mute these alerts while you play, change their sound and volume, or turn them off.

## Anti-AFK

Each account has its own timer, 19 minutes by default. When it runs out, the app gives the Roblox window focus for a fraction of a second, sends a key, and returns focus to the window you were using. Performance mode, sound and reminders are also set per account.

Windows blocks this while the PC is locked (Win+L). Turning the screen off is fine.

When you close a Roblox window, Roblox keeps a hidden copy of itself running near the clock. The app stops that copy for accounts it launched, and before each launch. The first part can be turned off in the settings.

"Turn off the screens", at the top of the window and in the menu of the tray icon, switches the displays off while anti-AFK keeps running. Windows turns them back on for a moment with each key, and the app switches them off again. Moving the mouse or pressing a key brings them back.

An option puts every AFK account to sleep while another game is in full screen, and brings the windows back when that game is closed. Browsers and video players are ignored, and a game running in a normal window is not detected.

Running several Roblox windows at once is optional and off by default. Roblox's anti-cheat may see it as suspicious.

## Appearance

"Settings > Appearance" holds everything about the look of the app:

- 10 themes, and an accent color of your choice
- 7 background styles: Classic, Aurora, Spotlight, Dots, Neon, Glass and Crystal. Their strength can be lowered, down to none. They only move while the window is active.
- 6 layouts: Top, Side, Dock, Compact, Console and Islands
- your own background image, with its visibility and blur. It stays on your PC.
- the size of the cards, and the order of the tabs and of the sections of the "Games" tab, which can also be hidden

The floating bubble and its list of open Roblox windows use the same colors.

## Keyboard shortcuts

Seven shortcuts work from any program: pause everything, show your Roblox windows, mute, open the app, turn off the screens, tidy up the windows, and show or hide the bubble. The first three are set to Ctrl+Alt+P, Ctrl+Alt+R and Ctrl+Alt+M. All of them can be changed or removed in the settings.

## Updates

The app looks for a new version on GitHub each time you launch an account and every 20 minutes, and offers it at launch. Nothing is installed without your agreement, and Roblox windows stay open during the update. This can be turned off in the settings.

The "What's new" section of the settings lists what changed in each version. After an update, the app shows its changes once.

## Network

The app contacts Roblox for accounts, games and launches. It contacts GitHub to look for updates, and once after the update to 1.2.0 to fetch a 25 second video of the new features. The video plays a single time, can be skipped, and is deleted from your PC afterwards.

## Build

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

The script uses the C# compiler included with Windows (.NET Framework 4.8) and writes the executable to `dist`.

## License and credits

GPL-3.0, see `LICENSE`. Account launching, reading the account file and multi-instance support are based on [Roblox Account Manager](https://github.com/ic3w0lf22/Roblox-Account-Manager) by ic3w0lf22, under the same license. The anti-AFK comes from [Roblox Anti-AFK](https://github.com/Delta-001/Roblox-Anti-AFK).

Not affiliated with Roblox Corporation.
