# v0.5.0 validation — 2026-12-07

- .NET release build against the installed Steam game's assemblies: zero warnings/errors.
- 12 world tests in an isolated Archipelago 0.6.7 source environment: 11 passed, original-world coexistence skipped because that isolated environment does not contain the original world. Coexistence was separately exercised successfully in the existing Python 3.12 environment containing both worlds.
- Full restrictive fills for all seven starting-location choices with both CD modes, plus a two-player early local/global Bounce Pad configuration: beatable with no unfilled checks.
- Real AP 0.6.7 generation with optional checks, local CDs, Paper Bay start, costume randomization, traps, and early local Bounce Pads: generated 273 checks successfully.
- Two release-asset tests: passed; DLL and mapping bytes match, setup includes notices/source, and game assemblies are absent.
- Four installer-stage assertions: passed; fresh loader-only setup, first-run wait, client installation, and upgrade backup/notices.
- 27 assertions in the copied Steam Unity player against the real local AP server: passed. These include start position, visit confirmation, optional checks, pad unlocks, local CD progress, shop reward with cosmetic costume, Rewired movement scramble/restore, timer pause, actual half-speed movement, teleport consumption, durable queue, reconnect, and multiplayer notification deduplication.
- Browser, feed, and trap HUD rendered on an invisible Windows desktop; local game screenshots inspected. A clipped filter label was fixed.

Runtime logs, generated seeds, saves, test game files, and screenshots stay under
the ignored `.test-work` folder. No test-only plugin or game assembly is packaged.
The native UI test invokes display modes programmatically; it does not prove OS
mouse/keyboard clicks. Runtime pickup and shop tests invoke game handlers directly.
Physical controller input, production saves, remote servers, every teleport route,
and a full start-to-finish playthrough remain outside this test coverage.
