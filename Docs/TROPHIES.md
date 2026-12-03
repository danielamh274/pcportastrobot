# Trophies

Local PlayStation trophies for Astro Bot. Nothing connects to PSN, needs a PlayStation account, a Trophy Key or
any download.

## Where the data comes from

- **Trophy list, texts and icons**: `sce_sys/trophy2/trophy00.ucp` of your own dump (an unencrypted UCP package:
  `tropconf.json`, `tropmeta_<language>.json`, `tropNNNN.png`). The launcher reads it from `Build/RunHybrid/app0`,
  then from the dump folder, then from the selected `.zar` (only that entry, the game is not extracted). Nothing
  from the package is copied into this repository or a release.
- **Progress**: AnyPS5's trophy store, the only place unlocks are saved:
  `Build/RunHybrid/_trophy/<user id>_<service label>.txt` (`<trophy id> <tick>` lines) and `.stats.txt` (UDS
  statistics). A tick is microseconds since 0001-01-01 UTC. The launcher only reads these files.

The game unlocks trophies through `libSceNpUniversalDataSystem` events; AnyPS5 saves them, unlocks the Platinum
with the last trophy that names it, and notifies `libAstroHybridHost`, which hands each new unlock to
`kyty_gpu.dll` (host ABI 1.6, `fetch_trophy_unlock`). The notification never decides whether a trophy is saved.

## Trophies page

Summary (count, share by count, the PSN-style weighted share, per grade), the list with icons, unlock dates and
progress bars for progressive trophies, filters, search and sorting. A hidden trophy that is still locked shows
as **Hidden Trophy** everywhere, including search. The page reads the progress again when you come back from the
game; **Refresh** forces it.

## Notifications

A card with the trophy's icon, "Trophy earned!", its name and grade appears in the game for each new trophy,
one at a time and in order (the Platinum after the trophy that completed it). It follows real time, never takes
input or focus, and moves below the frame counter when they share a corner. The chime is synthesized (an
original bell arpeggio from Dragon's Crown Pro PC, not a PlayStation sound) and plays on the default output
device next to the game's audio; without a device the card is silent.

| Setting | Variable the game reads | Values | Default |
|---|---|---|---|
| Trophy Notifications | `ASTROHYBRID_TROPHY_NOTIFICATIONS` | 1 / 0 | 1 |
| Notification Position | `ASTROHYBRID_TROPHY_POSITION` | `top_right`, `top_left`, `top_center`, `bottom_right`, `bottom_left`, `bottom_center` | `top_right` |
| Notification Duration | `ASTROHYBRID_TROPHY_DURATION` | 3 to 10 seconds | 5 |
| Notification Size | `ASTROHYBRID_TROPHY_SIZE` | 75, 100, 125, 150 | 100 |
| Notification Sound | `ASTROHYBRID_TROPHY_SOUND` | 1 / 0 | 1 |
| Notification Volume | `ASTROHYBRID_TROPHY_VOLUME` | 0 to 100, steps of 5 | 70 |

**Preview Notification** on the Trophies page shows sample cards (Bronze, Silver, Gold, Platinum, Random or All
Four) over the launcher with the chime. It never unlocks anything or writes progress.

## UDS statistics and their limits

AnyPS5 only keeps statistics whose aggregation is `latest` or `max` and whose type is `uint32`, `uint64` or `int32`.
It skips `count`, `collection`, `eachLatest` and the `enum` and `enumSet` types, and says so in the log
(`[trophy] ... has aggregation "count"; only "latest" and "max" are supported`). That does not stop trophies that
the game earns with a `_UnlockTrophy` event: AnyPS5 saves those directly by trophy id, whatever their statistic is.

In this game's package (`uds00.ucp`, `trophy00.ucp`):

- 54 of the 62 non-Platinum trophies are earned that way; their statistics are `count`, which is skipped and not needed.
- The 8 progressive trophies read `latest` statistics (the bot counters), which are supported and kept in
  `_trophy/<user>_<label>.stats.txt`. They unlock when the counter reaches the target.
- The activity statistics (`eachLatest`, `collection`, `enum`, `enumSet`) belong to no trophy.
- The Platinum unlocks with the last trophy that names it; the 19 expansion trophies name none and never hold it back.

Direct unlocks, a skipped `count` statistic, a progressive unlock through a supported counter and the Platinum order
are covered by a headless test (`GuestNpTrophyUnsupportedStats`). A progressive trophy of the real game has not been
observed unlocking in play yet.

## Credits

The card, its timeline, layout and chime are adapted from Dragon's Crown Pro PC (GPL-2.0). The trophy icon of the
launchers is "Achievements" from SVG Repo (CC0). Package parsing and the trophy store are AnyPS5's; the overlay,
icon decoding and font fallbacks are KytyPS5's.
