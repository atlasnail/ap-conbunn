# changelog

## v0.5.0 — 2026-12-07

major content update. use the matching client and APWorld and generate a new seed.

- YAML switches for costume and CD checks. disabled categories remain ordinary local rewards; physical CDs still satisfy the goal when CD checks are off.
- optional first-visit checks for all 22 regions, including the starting region. up to 318 checks, with existing pickup IDs preserved.
- rare Movement, Teleport, and Sluggish traps, with a master switch and individual switches. traps replace 0–2% of filler, rounded down and capped at 5 total. timed effects last 10 gameplay seconds, show a countdown, pause during menus/dialogue, and queue without stacking.
- movement scrambling works at the shared Rewired keyboard/controller input boundary. sluggish traps halve actual movement speed. teleport traps use reachable, unlocked arrival points and the game's transition pipeline.
- saved trap queue and inventory cursor prevent reconnects from replaying consumed traps.
- filler now alternates between Cardboard Coin, Fans, Junk Vinyl, and Broken Headphones.
- F9 opens a searchable in-memory check browser with available, locked, pending, and confirmed states. it uses the shared rules and current inventory and stays usable while disconnected.
- selectable or randomized main-region starts. generation and local access rules use the resolved starting region; its entry unlock is precollected and return routes are represented in logic. resumed saves keep their checkpoints.
- Bounce Pad placement modes: normal, start, local, early_local, and early_global. the legacy starting toggle remains supported.
- optional random starting costume and costume changes on every transition, without collecting their underlying checks.
- F7 switches between toast cards and a compact, color-coded item feed, including items sent to other players. the display choice is remembered.
- fixed item-notification deduplication for different players whose locations share the same numeric ID.
- optional all-in-one setup ZIP includes the verified official BepInEx 5.4.23.5 x64 archive, third-party notices, and UnityDoorstop 4.5.0 source. the installer adds BepInEx first, then waits for the required initial game launch before installing the mod.
- documented the previously missing BepInEx first-run step in the README and packaged instructions.
- added world-option tests, real seed-generation checks, and an isolated Unity runtime harness. see tests/README.md for coverage and limits.

## v0.4.4 — 2026-12-07

simple blocked-transition box and notification deduplication.

- replaced the themed taped sign with a plain centered text box. the box measures its body text and sizes itself, so long location names cannot clip.
- kept `nuh uh!` and the sentence explaining which transition is blocked.
- duplicated check acknowledgements and repeated items from a location no longer create a second notification.

## v0.4.3 — 2026-12-07

sign, setup, and connection fixes.

- kept the blocked-transition sign straight so its tape strips stay on the top edge and the text cannot drift or clip.
- gave the sign text a consistent inset and a taller body area.
- added fuller comments to the sample YAML and changed its normal goal back to 25 CDs.
- the connect screen now remembers the last address, slot, and password locally between sessions.

## v0.4.2 — 2026-12-07

blocked-transition sign cleanup.

- removed the em dash footer sentence from the sign.
- tidied the remaining sign text into one evenly spaced, left-aligned block and put both tape strips on the sign's top edge.

## v0.4.1 — 2026-12-07

notification card hotfix.

- tape now sits on the top edge of each notification card instead of floating above it.
- `got` and `received` use different colours: blue for `got`, green for `received`.

## v0.4.0 — 2026-12-07

notification cards and readable CD check names.

- toast cards are smaller, no longer tilted, and use a readable UI font. text has proper padding and enough vertical room, so the top-left label and descenders no longer clip.
- long toast titles and check names are ellipsized at two lines instead of clipping or spilling out of the card.
- the cardboard and tape look stays. the colored edge still shows whether a card is a check, an item, or a note.
- when a check and its item pair on a solo card, the item name is the headline and the check name is underneath it.
- checks no longer produce a separate "picked up" card. items sent by other players are marked "received" instead of "got".
- CD checks now use the in-game disc title plus `(CD)` instead of area labels. for example: `Bunbun Rush B(un) (CD)`, `It was on that moment (CD)`, and `Fuya's Dedication EP (CD)`.
- location IDs are unchanged. existing seeds keep the names they were generated with; generate a fresh seed to see the new labels.

## v0.3.1 — 2026-12-07

connection screen cleanup. no gameplay changes.

- title is now **Archipelago Connect** and that's it. no headers, slogans, captions, or footer text.
- fields are labelled Server, Slot, and Password. buttons are Connect / Disconnect / Cancel and Close (F8), with the labels actually centred inside them.
- panel uses a plain high-contrast dark layout with a readable font (Verdana, falling back to Tahoma / Segoe UI / Arial).
- status line is now just the connection state or error. no "ready when you are" chatter.
- notification cards and the locked-transition wall are unchanged.

## v0.3.0 — 2026-12-07

first actual release. here's what's in it.

### the world

- registers as its own game, `Conbunn Cardboard (Snail Version)`, so it can live in the same multiworld as the original `Conbunn Cardboard` without the generator getting confused.
- same 296 checks, same item and location IDs, same CD/ability options. the world package itself is version 0.2.0.
- both worlds generated together in a local 0.6.7 test, and items/checks went both ways on a local server.

### the client

- new cardboard-and-marker look: taped panel, handwritten font, wobbly notification cards.
- notifications now have a timestamp, the check name, and the item you got for it. they fade in and out instead of hanging around forever.
- the old "check queued" toast is gone. checks only show up after the server confirms them.
- in a solo seed, the check and its reward share one card. in a multiplayer seed they stay separate so it doesn't lie about which item came from where.
- locked transitions now pop a brick wall with a taped sign reading **nuh uh!** and tell you what you're missing. the transition was already blocked; this just explains it.
- item handling is unchanged: Dash, Bounce Pads, Cable Car, and the rest behave like before.

### install and packaging

- `package.py` builds the client, verifies the world/client mappings match, and writes both release files.
- `install.py` copies a built client into a game folder and backs up the previous plugin folder first.
- client zip now includes a short `INSTALL.txt`.
- readme rewritten to be a bit more useful and a bit less corporate.

### known rough edges

- not a full start-to-finish playthrough. native UI interaction, vanilla-save isolation, and remote servers are still unproven.
- uncompressed websockets only; Archipelago may drop support eventually.
- the upstream Conbunnipelago v0.1.3 project has no stated license, so the derived world/mapping data isn't licensed for redistribution yet.
