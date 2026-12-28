# Accessible Dex

A Pokédex for blind and sighted people alike.

It lists every Pokémon from Generation 1 to Generation 9, with their Mega, regional and other forms. Each one has a picture, a description of what it looks like, its cry, its types, what it is weak to and strong against, height, weight, abilities, stats, Pokédex entries, evolutions and forms. You can mark which ones you have seen, caught or like best.

**Picture descriptions:** every picture is described in our own words, and each description was compared with its picture a second time. Four special modes of Koraidon and Miraidon have no picture to describe. Pokémon that are added later say "This picture has not been described yet" until a new version of the app describes them.

## Installing

Get it from the [latest release](https://github.com/shaysters/accessible-dex/releases/latest). There are two ways, and both need Windows 10 or 11 and nothing else.

- **Setup:** download and run `AccessibleDex-Setup.exe` and press Install. It needs no administrator password, and the app is in the Start menu afterwards. Running a newer setup updates the app and keeps your collection, settings and downloads.
- **Without installing:** extract `AccessibleDex-Windows-x64-1.0.1.zip`, or a newer one, to a folder of its own and open `AccessibleDex.exe` there.

Windows may say that it does not know the setup, because the app has no paid certificate. Choose "More info", then "Run anyway", and only for a setup from this page.

To remove the app, open Installed apps in the Windows settings. Your collection stays unless you tick "Also delete my collection and settings".

## Updates

Once a day the app checks for a new version. It shows what is new and asks before it installs anything. In the settings you can turn the check off, or have new versions installed without being asked, after you close the window. Check for updates in the Help menu looks right away.

An update is only accepted when it is signed with our key. If anything goes wrong, the earlier version is put back. Your collection, settings and downloads are never touched.

## Starting

The first time you open a Pokémon it needs the internet for the picture, cry and Pokédex entries, which are then kept. Tools, Download everything, gets them all at once, about 200 megabytes.

## Using it

The list shows every Pokémon. Use the arrow keys, or type the start of a name. The page beside the list follows along. Press Enter to read it. Before the list are the choices: search, generation, type, second type, group, colour, body shape, your collection and the order. They work together.

| Key | What it does |
| --- | --- |
| Ctrl+F | Search by name or number |
| Ctrl+L | The list |
| Ctrl+B | About this Pokémon |
| Ctrl+O | Evolutions and forms, Enter opens one |
| Ctrl+P | Play the cry |
| Ctrl+R | Surprise me, picked from what is in the list |
| Ctrl+E | Seen |
| Ctrl+G | Caught, which also means seen |
| Ctrl+D | Favourite |
| Ctrl+T | How many you have seen and caught |
| Ctrl+N | Show everything again |
| Alt+Left | Back to the last one |
| Ctrl+Comma | Settings: colours, text size, cries, updates |
| Ctrl+H | Help |

Cries play only when you ask, unless you turn on "Play the cry when I stop on a Pokémon" in the settings.

## New Pokémon

Once a week the app looks for new Pokémon by itself and says so only when there are some. You can turn that off in the settings. Tools, Look for new Pokémon, does it right away. It fetches the newest facts from PokéAPI. New ones show after you open the app again.

## Your files

Your marks and settings are in the `User` folder next to the app. Downloads are in `Cache`, which can be deleted at any time.

## Donate

The app is free. If you would like to support it, you can [donate with PayPal](https://www.paypal.com/paypalme/shaysters). Donate in the Help menu opens the same page.

## Credits

A free app made by fans. It is not made, approved or supported by Nintendo, Game Freak, Creatures or The Pokémon Company. Pokémon, their names, pictures, cries and Pokédex entries belong to them.

Facts from [PokéAPI](https://pokeapi.co), BSD 3-Clause licence. Cries are read with [NVorbis](https://github.com/NVorbis/NVorbis), MIT licence. Updates use the Onj Signed Updater by Andre Louis, MIT licence. The licences are in the `Licences` folder.
