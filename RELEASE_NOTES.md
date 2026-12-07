# v0.5.0 — major content update

Install the matching client and APWorld and **generate a new seed**.

- Optional CD checks, costume checks, and 22 region-visit checks.
- Rare Movement, Teleport, and Sluggish traps, with independent switches and a five-trap cap. Timed effects have a ten-second HUD countdown.
- Four music-themed filler items.
- F9 check browser, F7 toast/text-feed toggle, and color-coded multiplayer send/receive details.
- Random or selected starting region, with matching generation logic.
- Bounce Pad modes: normal, start, local, early local, or early global.
- Random starting costume and costume changes on transitions, without skipping costume rewards.
- Optional BepInEx bundle with notices and UnityDoorstop source.
- Fixed notification deduplication for overlapping multiplayer location IDs.

**First-time setup:** install BepInEx, launch and close the game once, then install the client. The setup package enforces this order across two installer runs. The README and YAML document all options.

Downloads: `ConbunnArchipelago-Snail-setup.zip` for the full installer, `ConbunnArchipelago-Snail-client.zip` for an existing BepInEx setup, `conbunn_cardboard_snail.apworld`, `test.yaml`, and `Conbunn-Cardboard-Snail-v0.5.0.mediawiki` for updating the community wiki.

The normal defaults remain a 25-CD goal with 40 CDs shuffled, CD/costume checks on, and traps/visit checks/random starts off. Existing initialized BepInEx installations can update the client directly. The repository README, packaged readmes, and wiki source include the complete installation and upgrade instructions.

Validation: clean release build, world-option and full-fill tests, archive checks, installer stages, 27 isolated Unity runtime assertions against a real local AP server, and native-rendered UI inspection. This is not a full playthrough or proof of physical controller behavior, remote-server behavior, or production-save isolation. See `tests/README.md`.
