# Privacy policy

Last updated: January 1, 2027. Also available [on the website, in English and Turkish](https://piestrap.pages.dev/privacy).

PieStrap has no accounts, ads or analytics. Your settings, history, saved accounts, clips and logs stay on your computer. This page lists every time PieStrap contacts another computer, and how to turn it off.

## On by default

| What | Who receives it | How to turn it off |
| --- | --- | --- |
| Checks for a new PieStrap version at startup and every four hours. The setup checks once when you open it. | GitHub | Settings, "Check for new versions of PieStrap" |
| Downloads the official Roblox client and checks its version. | Roblox | Needed to install and open Roblox |
| Gets game names and pictures using public game numbers, and the profile pictures of accounts you saved, using their usernames. | Roblox. The address of the picture server is looked up through Google or Cloudflare DNS. | Settings, "Show game names, icons and account avatars" |
| Asks how many players are on the server you joined, using the game's public number. | Roblox | Stats, "Enable activity tracking" |

## Only if you turn it on or use it

| What | Who receives it |
| --- | --- |
| User count: one "opened" signal a day. Only daily and monthly totals are kept, with no name, ID or version. Your IP address is used in memory for a moment to slow down fake requests and isn't saved. You can leave in Settings. | PieStrap's counter, hosted on Cloudflare. [Its code](server/usage-count) |
| Discord status: only what you chose to show. Other people can see it on your profile. | The Discord app on your computer, and Discord |
| Server location: the address of the game server, not yours. | ipinfo.io. Flag pictures come from flagcdn.com. |
| Searching a game's servers, and seeing a server's country before you join. The second one uses your saved account's session to ask Roblox. | Roblox, and ipinfo.io for the country |
| Ping: small packets toward the game server while you play. | The game server and the routers on the way |
| Saved accounts: you sign in on Roblox's own page. PieStrap doesn't read your password. | Roblox |
| Connection tools: downloads GoodbyeDPI or Cloudflare WARP when you ask for them. They then handle your internet traffic under their own rules. | GitHub or Cloudflare, and the tool you chose |

Like any website, these services see your IP address when your computer contacts them. Their own privacy policies apply: [GitHub](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement), [Roblox](https://www.roblox.com/info/privacy), [Discord](https://discord.com/privacy), [Cloudflare](https://www.cloudflare.com/privacypolicy/), [Google](https://policies.google.com/privacy), [ipinfo.io](https://ipinfo.io/privacy-policy).

## Stored on your computer

- Settings, history, logs and saved accounts are in `%LOCALAPPDATA%\PieStrap`. Clips are in `Videos\PieStrap`.
- Clips and microphone sound are never uploaded. The last seconds are kept in memory until you press the shortcut.
- A diagnostic ZIP is created only when you ask for it, and PieStrap doesn't send it anywhere.
- Uninstalling asks whether to delete your settings as well.

## The website

[piestrap.pages.dev](https://piestrap.pages.dev) is hosted on Cloudflare and uses no cookies or analytics. Your browser keeps the design and language you picked. The page asks GitHub for the latest version and scan result, and PieStrap's counter for the number of users, so they see your IP address.

## Questions

Open an [issue](https://github.com/pielus0/PieStrap/issues). Changes to this page are visible in its [history](https://github.com/pielus0/PieStrap/commits/main/PRIVACY.md).
