# Expanded Library Dev Tools (`exlibdev`)

A mod for modders and playtesters. It records play for a bug report: what you do, the blocks and machines within 16 blocks of you, log
lines, errors, slow ticks and the list of your mods, with a screenshot at each mark you set.

## Install

Put the zip into the `Mods` folder beside Expanded Library (`exlib`) of the same version: each exlib release on GitHub has both. No other mod is needed. In multiplayer both the
server and the player need it for a full recording.

## Record

| command | what it does |
|---|---|
| `/exmod record start` | start recording; add `touched` to keep only the blocks you touch |
| `/exmod record mark <note>` | write a mark with a screenshot and your note |
| `/exmod record stop` | end the recording and write its file |

`.exmod record start`, `mark` and `stop` record your own client alone, also where a server keeps `/exmod record` to its admins.

The file is a zip in `PlayRecordings` in the game's data folder and stays on your computer until you send it to someone. It holds chat lines,
player names and screenshots: look through it before you share it.

## On a server

Every player can record. `/exmod config exlibdev AllowPlayRecorder false` leaves `/exmod record` to players with the `controlserver`
privilege.
