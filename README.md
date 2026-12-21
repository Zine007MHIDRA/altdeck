# AltDeck

Run several Roblox accounts side by side on Windows, each signed in as a different saved account.

AltDeck includes software by 626 Labs LLC, modified and used under its MIT license. It is not made, checked or supported by 626 Labs. If something goes wrong, open an issue here.

## Features

- **Window grid**: arrange every Roblox window side by side, in a grid, or one big with small ones, and put them back.
- **Low-memory mode**: one switch caps the alts' frame rate, lowers their priority in the background, and can restart an alt that grows too big.
- **Better auto rejoin**: pick a home server per account (a private server works), and AltDeck sends a disconnected account back there. It never rejoins after "joined from another device".
- **Keep active** (off by default): before Roblox's 20-minute idle kick, AltDeck shows a 3-second countdown (F8 skips), brings that window forward, presses Space once and switches back. You pick the idle time per account (5, 10, 15 or 17 minutes), accounts are done 45 seconds apart, and each account shows when it was last kept active.

Plus saved accounts, one-click launching, FPS caps, private servers and nine languages.

## Install

1. Download `AltDeck-win-x64.zip` from [Releases](https://github.com/Zine007MHIDRA/altdeck/releases).
2. Unzip it anywhere, for example `Documents\AltDeck`.
3. Run `AltDeck.exe`. Windows SmartScreen may say "Windows protected your PC" because the app isn't signed: click **More info**, then **Run anyway**.
4. Add your accounts. You sign in on Roblox's own page; your sign-ins are encrypted with Windows (DPAPI) and stay on your PC, in `%LOCALAPPDATA%\AltDeck`.

Nothing else to install: .NET is included. There are no automatic updates; download a new release to update.

## Read this before you use it

- **Ban risk is real.** Running several clients, and Keep active pressing Space, may break Roblox's rules. Use alts you could afford to lose, not your main account.
- Keep active presses only Space, only in a window it has checked is the right Roblox window, and only when you turn it on for that account. AltDeck does not click, farm, hatch or roll for you, and it never injects anything into Roblox.
- Roblox may block multiple windows in a future update. AltDeck can't promise to keep working.

## Build it yourself

Needs the .NET 10 SDK on Windows.

```powershell
dotnet build ROROROblox.slnx -c Release
dotnet test ROROROblox.slnx -c Release --no-build
dotnet publish src/ROROROblox.App -c Release -r win-x64 --self-contained -o publish
```

## License

[MIT license](LICENSE) (Copyright 626 Labs LLC) and, for the Keep active code adapted from Ur AFK, the [Apache 2.0 license](LICENSE-APACHE-2.0.txt). See [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). AltDeck is not affiliated with 626 Labs or Roblox Corporation.
