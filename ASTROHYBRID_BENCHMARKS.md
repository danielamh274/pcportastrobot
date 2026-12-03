# ASTROHYBRID — PERFORMANCE BENCHMARKS

## Hardware & Test Environment
- **CPU**: AMD Ryzen 5 5500 (6 Cores / 12 Threads, 16 MiB L3 Cache, Zen 3 Cezanne)
- **GPU**: NVIDIA GeForce RTX 5060 8 GB (Blackwell `0x2d05`, Driver 621.01, Vulkan 1.4.357, PCIe 3.0 x8, ReBAR Off / 214 MiB host-visible device-local heap)
- **RAM**: 32 GB DDR4
- **Game Version**: Astro Bot `PPSA21567` v01.019.000 (`AstroBot-NonRT-SoftAssert.exe`)
- **Note**: All FPS figures below are **true native rendered game FPS** (excluding DLSS Frame Generation interpolated frames).

---

## Historical Baselines (Existing Valid Measurements)

| Date / Run ID | Scene / Scenario | Configuration | Native Avg FPS | 1% Low FPS / p99 | Frame Time (ms) | CP Commit (ms) | Draws / Frame | Notes |
|---|---|---|---|---|---|---|---|---|
| `2026-11-06` AnyPS5 | Sky Garden (Demanding) | AnyPS5 Vulkan backend (patches 0001-0020) | 1.2 - 1.3 | < 1.0 | ~780 ms | N/A | ~4,800 | VRAM spillover (651 ms GPU/frame) |
| `2026-11-06` Kyty M4 | Sky Garden (Demanding) | Initial `kyty_gpu.dll` transplant | 29.2 | ~20.0 | 34.2 ms | ~22.5 ms | ~4,800 | First working hybrid build |
| `2026-11-07` `042131` | Sky Garden (Pinned Idle) | + `KYTY_HANG_WATCHDOG=0` + DrawPrep Priority/Spin (`1/10/5`) | 31.6 (30.5-32.7) | 21.9 (42.0-45.4 ms p99) | 31.6 ms | ~21.8 ms | ~4,850 | +4.17% mean FPS, +12.37% 1% low |
| `2026-11-08` `013926` | Sky Garden (Pinned Idle) | + `ASTROHYBRID_CACHE_TITLE_ID=PPSA21567` (Warm Cache) | ~32.5 | ~22.5 (50.5 ms worst vs 103.7 ms cold) | 30.8 ms | ~21.5 ms | ~4,850 | Eliminated 100+ ms shader compile hitches |
| `2026-11-12` `015906` | Hoover Beach (Lightweight/Mod) | Standard PGO `kyty_gpu.dll` (`1280x720`, uncapped) | **51.0 - 53.0** | ~42.0 | 19.2 ms | ~11.5 ms | ~2,200 | Start area steady state |
| `2026-11-12` `020113` | Snowy Canyon (Moderate) | Standard PGO `kyty_gpu.dll` (`1280x720`, uncapped) | **43.1 - 44.3** | ~35.0 | 22.8 ms | ~14.5 ms | ~2,900 | Start area steady state |
| `2026-11-12` `020321` | Cymbal Party Land (Mod-Heavy) | Standard PGO `kyty_gpu.dll` (`1280x720`, uncapped) | **37.7 - 38.5** | ~30.0 | 26.2 ms | ~17.5 ms | ~3,500 | Start room steady state |
| `2026-11-16` `134831` | Sky Garden Underwater/Foliage (Very Demanding) | `AstroBot-NonRT-SoftAssert.exe`, `COMMIT_EPOCH_FASTPATH=0`, `BUFFER_RANGE_FIXES=1` | **29.5 - 31.6** | ~22.0 | 31.66 - 33.94 ms | 23.18 - 24.84 ms | 5,093 - 5,659 | Current v1.2.x baseline in heaviest foliage area (GPU time 31.6 ms) |
| `2026-11-16` `025146` | Sky Garden Underwater/Foliage (PerfTest pruned) | `AstroBot-PerfTest.exe` (reduced secondary pass draws: 1,697 draws/f) | **45.5** | ~36.0 | 22.00 ms | **13.01 ms** | 1,697 | Proves CP commit scales linearly with draw count + EOP gap (8.99 ms) |

---

## Optimization Experiments Log

### Run 1 — Clean v1.2.4 Baseline (`Build\RunHybridTest`, 95s Sky Garden)
- **Log**: `Logs\run-20261118-172709\stdout.log`
- **Frame Times CSV**: `Logs\frame_times_baseline_skygarden.csv` (2752 frames)
- **Steady-State Gameplay (frames >600)**:
  - Average frame time: **33.46 ms (29.89 FPS)**
  - 1% low: **9.98 FPS (100.19 ms)**
  - 0.1% low: **2.73 FPS**
- **Steady-State `CpGaps 10s` (last 10s window)**:
  - Wall: **38.12 ms/frame (263 frames / 10s)** | Commit: **28.14 ms (4756 draws/f)** | Gap: **9.98 ms** (`headwait.deep 3.706 ms`, `idle 0.189 ms`)
- **Steady-State `DrawRun 10s`**:
  - `activity by service command=7988`, `submission resume=2645`, `continued=72.9%`

### Run 2 — Batch 1 Engine Optimizations (`Build\RunHybridTest`, 95s Sky Garden)
- **Changes**: Quiet deferred EOP label/interrupt service commands + superseded-label skip (`graphicsRun.cpp`), `ASTROHYBRID_COMMIT_EPOCH_FASTPATH=read` (read-only clean memo fastpath ON, writable OFF), `ASTROHYBRID_OPT_1=1` & `ASTROHYBRID_OPT_2=1` default-on, `MemoryTracker::TakeGpuPagesForCpu` (`memoryTracker.cpp`), `KYTY_LABEL_HANDOFF` (`graphicsRun.cpp`), DLSS/FG per-draw fast-exit guards (`renderDraw.cpp`), Streamline warn suppression (`frameGen.cpp`), `KYTY_DRAW_PREP_WORKERS=6`, `KYTY_SUBMIT_MIN_INTERVAL_US=500`, `KYTY_GFX_SLICE_DRAWS=512`.
- **Log**: `Logs\run-20261118-174335\stdout.log`
- **Frame Times CSV**: `Logs\frame_times_opt1_skygarden.csv` (2816 frames)
- **Steady-State Gameplay (frames >600)**:
  - Average frame time: **33.50 ms (29.85 FPS)** (GPU-bound at ~31 ms; CP now has **5.50 ms/frame idle**)
  - 1% low: **14.98 FPS (66.77 ms)** (**+50.1%**)
  - 0.1% low: **8.57 FPS** (**+213.9%**)
- **Steady-State `CpGaps 10s` (last 10s window)**:
  - Wall: **31.01 ms/frame (323 frames / 10s)** (**+22.8% CP throughput**) | Commit: **19.82 ms (4811 draws/f)** (**-29.6%**) | Gap: **11.19 ms** (`idle 5.497 ms`, `headwait.deep 0.269 ms`)
- **Steady-State `DrawRun 10s`**:
  - `activity by service command=3` (**-99.96%**), `submission resume=1245` (**-52.9%**), `continued=74.4%`

## Proton gameplay on the i9-14900K and RTX 5080

Core i9-14900K, GeForce RTX 5080, NVIDIA 620.73.04, GE-Proton11-12. Both arms used AstroHybrid v1.2.33, the same `AstroBot-NonRT-SoftAssert.exe` and title revision 01.019.000, 3840 × 2160 fullscreen output, Mailbox presentation at the default 60 Hz virtual vblank, DLSS Super Resolution with the Quality model family and game-selected dynamic resolution, faster lighting, Reflex, and 100% game speed. DLSS and FSR frame generation were disabled. Both arms used the normal release presets and a warm pipeline cache. Toolchain builds and fixture tests ran separately from gameplay.

During Sky Garden, the DLSS log sampled 1920 × 1080 input and 2432 × 1368 output on the control. The patched renderer sampled 2432 × 1368 input and 2432 × 1368 or 3840 × 2160 output. Each ten-second log entry records the most recent temporal pass dimensions.

The paired arms used the pinned Kyty renderer built with LLVM 22.1.3, Windows SDK and the release profile, and the pinned AnyPS5 libc built with WinLibs GCC 15.2.0 r7. Each run started from the same save. A renderer acknowledgement recorded a timestamp on the same clock as the native guest-flip CSV at each route boundary.

Values read control → patched. Mean FPS and 1% lows are averaged across boots. The ten-second minimum and the largest per-run p99 report the worst repetition. The last column pools all complete frame intervals.

| Scene | FPS cap | Pairs | Mean native FPS | Slowest 10 s FPS | p99 interval (ms) | 1% low FPS | Intervals >33.3 ms |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Sky Garden fly-in | 60 | 2 | 39.7 → 54.1 | 37.5 → 52.0 | 33.8 → 33.6 | 5.5 → 18.6 | 22.7% → 6.5% |
| Sky Garden on foot | 60 | 2 | 44.8 → 60.0 | 42.2 → 59.9 | 33.8 → 17.0 | 29.5 → 58.3 | 20.1% → 0.0% |
| Opening ship, first minute | 60 | 2 | 37.8 → 53.0 | 5.3 → 18.3 | 200.0 → 66.7 | 4.9 → 12.2 | 12.0% → 5.3% |
| Sky Garden fly-in | Uncapped | 1 | 46.7 → 50.7 | 44.4 → 48.5 | 33.6 → 33.6 | 5.6 → 5.9 | 10.6% → 7.1% |
| Sky Garden on foot | Uncapped | 1 | 56.8 → 60.0 | 56.3 → 59.9 | 33.4 → 17.0 | 29.8 → 58.0 | 3.4% → 0.0% |
| Opening ship, first minute | Uncapped | 1 | 40.4 → 53.3 | 5.3 → 21.0 | 200.0 → 66.7 | 4.9 → 14.1 | 6.9% → 5.4% |

Before the cap fix, three uncapped pairs with the same CP and filesystem changes averaged 46.5 → 52.9 FPS in the Sky Garden fly-in, 55.0 → 59.2 FPS on foot, and 40.0 → 52.9 FPS in the opening ship. The slowest ten-second intro window improved from 5.3 to 17.8 FPS. Turning on the 60 FPS cap with those two changes yielded 40.0 FPS in the fly-in and 53.2 on foot in one run. The table above uses the final renderer, which also includes the cap fix.

The first 30 seconds of the uncapped opening ship averaged 20.7 FPS on the control and 46.6 FPS on the patched build. The level-start acknowledgement arrived 162 and 59 seconds after the renderer clock started, respectively. That loading time is excluded from gameplay FPS.

Both capped on-foot replays held at least 59.9 FPS in every ten-second window. The fly-in and the opening ship still fall below 60 native FPS in sustained windows. One patched capped ship replay included a 717 ms frame in its first second. A separately instrumented fly-in identified roughly 2,900–3,100 draws per frame in the main five-color pass, with buffer rebinding and descriptor work on the renderer CPU. The slow opening starfield still issues frequent missing-file probes under Wine. Detailed profiles ran outside the comparisons above.

### Opening-ship follow-up with AnyPS5 0042

On Wine, `sceKernelStat`, `sceKernelCheckReachability` and ordinary read-only `sceKernelOpen` can now reuse a missing-file result from the same call's path lookup. Each subsequent call checks the filesystem again. Archive entries and DOS devices retain their own lookup behavior. Both arms used the same rebuilt libc and libkernel with the same patched Kyty renderer. The only switch between the fresh boots was `APS5_WINE_REUSE_MISSING_LEAF=0` or `1`.

| Opening ship, first minute | Boots | Mean native FPS | Slowest 10 s FPS | p99 frame (ms) | 1% low FPS |
| --- | ---: | ---: | ---: | ---: | ---: |
| Reuse off | 2 | 53.3 | 20.9 | 66.7 | 14.0 |
| Reuse on | 2 | 55.9 | 36.7 | 50.0 | 18.5 |

The first pair ran off then on. Its slowest ten seconds improved from 21.2 to 37.5 FPS. With the boot order reversed, the same window metric improved from 20.9 to 36.7 FPS.

The rebuilt libraries retain all 2,282 original libc export ordinals and all 1,944 libkernel ordinals. The optional libc bridge occupies the new ordinal 2,283. A Wine fixture verified missing-file reads, metadata and reachability followed by successful access immediately after creating the file from the host. The extended case test also passed with the updated kernel and the older libc. Two broader Wine tests failed on the baseline and all three candidate configurations during random-device/directory tests and a renamed directory handle check, respectively.

#### Opening ship with an indexed asset directory

We also compared two storage layouts with the same 0042 libraries, renderer, private save and warm cache seed. One stage kept all game files loose. The other stored the 12,133 original files from `data/prein/bg/odx` in a sibling `app0.zar` and left the corresponding loose directory empty. All other assets kept their original layout. We verified every archived file by path, size and SHA-256 after extraction. The game read the compressed payload during the scored window. Both replays reached the same saucer encounter.

| Opening ship, first 60 seconds | Mean native FPS | Slowest 10 s FPS | p99 frame (ms) | 1% low FPS |
| --- | ---: | ---: | ---: | ---: |
| All assets loose | 56.2 | 37.9 | 49.99 | 19.8 |
| One asset directory archived | 58.4 | 51.1 | 33.36 | 28.4 |

The first pair ran loose then archived. Both passed the external shader-compilation check. The indexed stage still fell below the 57 FPS ten-second target. The PR's default installation uses the original storage layout. The reverse pair ran archived then loose. The archived stage measured 58.5 mean FPS and a 51.8 FPS ten-second floor. The loose stage measured 56.1 and 37.4 FPS, respectively.

A separate pair extended the archive to seven `odx` directories that the game searched during the opening. They sit under `data/prein/bg`, `characters`, `common`, `effects`, `proto`, `text` and `ui`. The 20,024 verified source files totaled 58,982,627 bytes and produced a 9,178,807-byte archive. All other assets remained loose. Both arms used the same 0042 runtime, controller input and warm cache seed. The game read from the archive during the scored minute. Both endpoint captures show the alien and saucer.

| Opening ship, first 60 seconds | Mean native FPS | Slowest 10 s FPS | p99 frame (ms) | 1% low FPS |
| --- | ---: | ---: | ---: | ---: |
| Fully loose control for seven-directory trial | 55.5 | 34.0 | 50.01 | 14.3 |
| Seven asset directories archived | **59.8** | **59.4** | **16.87** | **45.8** |

The indexed stage delivered 3,597 native flips over 60.106 seconds and passed both near-60 thresholds on this boot. The start acknowledgement occurred 11.13 seconds after the renderer clock started. The loading interval falls outside the first-minute score. The fully loose control and indexed replay both passed the external shader-compilation check.

A second indexed boot averaged **59.1 native FPS**, with **55.6 FPS** in its slowest ten seconds, 16.87 ms p99 and a 24.0 FPS 1% low. Both indexed boots contain a roughly 683 ms interval. On the first boot the next flip arrived 6 ms after the start acknowledgement, so nearly all of that interval fell before the scored window. On the repeat it arrived 716 ms after the acknowledgement, putting the full interval inside the score. The archive improved delivery across the opening, but the ten-second target has held on only one of the two indexed boots. The first DLSS initialization and feature creation log messages also changed sides of the start marker. Their individual costs in this scene are being measured.

### Vulkan driver-cache saves

The driver can serialize an identical cache after creating new pipeline handles. The save path compares the full file size, device signature and stored hash, then checks every serialized byte in 64 KiB chunks. It flushes the sealed known-pipeline list after a successful comparison and retains the existing write and recovery path for other snapshots.

A separate native I/O fixture used the full 147,734,402-byte warm cache as input. Three exact comparisons took 14.2–15.1 ms. Rewriting and flushing the same file, including the atomic rename, took 2.64–2.71 s. These timings exclude Vulkan serialization and gameplay.

The strict 0042 Sky Garden replay used the same landing marker and traversal as the historical synced-cap control at 3840 × 2160 with DLSS, a 60 FPS native cap and frame generation off. The control wrote three complete cache files in 2.24, 2.62 and 2.50 s. Patch 0100 completed two periodic comparisons and one at exit in 30.6, 329.0 and 25.4 ms, with zero driver-cache replacements. This avoided 443,203,206 bytes of driver-cache writes, including headers. The staged cache retained the same SHA-256, inode, length and modification time. Separate Vulkan serialization still took 23.6, 59.2 and 22.7 ms.

Both scored windows qualified with no observed Steam compilation workers. Periodic cache saves run on a background thread. The 18-second traversal averaged 59.66 FPS with the comparison and 59.83 FPS on the historical control. The disk measurements establish the avoided writes.

### Additional level openings at the 60 FPS cap

These runs used the patched renderer and libc from the combined comparison above. Each run booted from the same private save, applied timed controller input after landing, and captured the endpoint. We also captured the starting position on both beach and canyon routes and the second Final Encore boot. The local near-60 target calls for a mean of at least 58 FPS and at least 57 FPS in every complete ten-second window. The frame interval statistics expose shorter hitches.

| Section | Boots | Mean native FPS | Slowest 10 s FPS | p99 frame (ms) | 1% low FPS | Intervals >33.3 ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Final Encore, opening-room floor to the raised gift shelf | 2 | 60.0 | 59.9 | 17.0 | 58.5 | 0 / 2,288 |
| Creamy Canyon, snowy approach to the sprinkle-covered platform | 1 | 60.0 | 59.9 | 17.1 | 58.2 | 0 / 1,144 |
| Turtles in Trash, first turtle shell to the footballs on the beach | 2 | 59.6 | 58.5 | 17.2 | 42.7 | 3 / 2,272 |

The Creamy Canyon route began 26 seconds after the named level start and the Turtles in Trash route began after 28 seconds. The controller replay lasted 18 seconds, followed by one neutral second before the end acknowledgement. Both Final Encore boots ended on the raised shelf beside the unopened gift. Two additional Creamy Canyon attempts stopped producing native flips during the fly-in and never reached the traversal window. These samples cover the opening traversal in each level. The Turtles in Trash boots averaged 59.3 and 60.0 FPS. Its three intervals above 33.3 ms occurred in the first boot.

`Tests/replay_opening_route.py` replays these inputs with Python 3 and the guest controller command-file interface. Choose `creamy-canyon-01`, `turtles-in-trash-01` or `encore-shelf-01`. Point `APS5_PAD_INPUT_FILE`, `KYTY_LIVE_FILE` and `KYTY_FRAME_TIMES_LOG` to `pad.txt`, `live.txt` and `frames.csv` in a dedicated run directory, using Windows-visible paths for the game. Start the script before launching the game with a fresh log. The Creamy Canyon smoke test of this command delivered 1,141 native flips at 59.790 FPS and reached the sprinkle-platform rim.

```sh
python Tests/replay_opening_route.py creamy-canyon-01 benchmark-run --log Logs/hybrid-run.out.log --measure
```

Pass the two acknowledgement IDs printed by the replay tool to `Tests/native_frame_windows.py` as `--window START_SEQ:END_SEQ`. Verify the character reaches the same landmarks in both test arms.

### Sky Garden underwater gameplay

We measured two sections inside `underwater_aerial_garden` using the 60 FPS-cap protocol above. Private spawn fixtures selected the platformer start and placed Astro near the aquarium or pool. The levels used their shipped objects, fish, vegetation, physics and renderer. The kelp route orbited the camera toward the fish school and swam from the coral to the sandy lane. The aquarium-floor route stayed near the original shield and dense sea grass. Each window started after the level had loaded, with image capture outside the timed portion. These are regional gameplay measurements.

| Underwater route | Boots | Mean native FPS | Slowest 10 s FPS | p99 frame (ms) | 1% low FPS | Intervals >33.3 ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Coral and kelp to the fish school | 1 | 59.0 | 58.3 | 33.3 | 30.0 | 8 / 1,257 |
| Aquarium floor beside the shield and sea grass | 1 | 59.8 | 59.4 | 17.1 | 42.7 | 3 / 1,274 |

### Rotating platforms and Mighty Chewy

With the same 60 FPS cap, an approximately 20.3-second Trapped in Time tower route averaged 51.2 native FPS. The slowest ten seconds ran at 50.7 FPS, p99 was 33.5 ms, and the 1% low was 29.7 FPS. Astro boosted repeatedly under the lower moving flipper, then returned to the patterned floor. The command processor was busy for 19.51 ms per flip. This private start fixture activates the final tower geometry. A separate scout started inside the preceding cave and exited through the sand warp. The game log confirmed that the tower, exterior mountain and goal loaded and the cave suspended. In the same 4.65 seconds after the warp, two scouts delivered 53.1 and 60.0 FPS respectively. The second initialized three regions to the suspension states the game sets earlier in the level. Both produced the same logged exit transitions. This short ledge segment ends before the upper flippers. A full climb is still being validated.

A second direct tower fixture reconstructed the post-cave region states from the shipped activation and suspension triggers. Start and end captures show the outdoor mountain, checkpoint and rotating boards. The 20.33-second lower-board route delivered **50.6 native FPS** with the 0042 libraries. Its slowest ten seconds ran at **48.8 FPS**, p99 was 33.89 ms, and 123 of 1,028 frame intervals exceeded 33.3 ms. A separate scout showed the chicken boosts carrying Astro above the lower board near its axle before dropping back to the lower floor. A stationary landing on the checkpoint-side board and traversal of the upper flippers still need confirmation.

A repeat of the same 20.33-second lower-board route on the same PR renderer, guest libraries and starting fixture delivered **59.9 native FPS** and a **59.7 FPS** ten-second floor. Its p99 was 17.25 ms, its 1% low was 50.5 FPS, and two of 1,217 complete intervals exceeded 33.3 ms. The start and finish again show the same patterned floor. A once-per-second host census observed no Steam shader-replay workers during the timed window, and the reserved core and package reported zero new thermal-throttling events in the sampled intervals. We observed Steam shader compilation during a separate gameplay session. The earlier 50.6 FPS run lacked this telemetry, so the cause of the difference remains open.

One replay started inside the cave with the chicken equipped and entered the outdoor section through the sand warp. We anchored the inputs to the log acknowledgement that the cave had suspended. From the cave doorway to the floor below the first rotating board, the 0042 build delivered 677 native flips in 11.30 seconds. Mean FPS was **59.9**, the slowest ten seconds held **59.8 FPS**, p99 was 17.16 ms, and all 676 complete intervals were under 33.3 ms. Astro finished under the board with its safe face visible. A scout on the same approach captured Astro rising above the board. The timed run covers the approach and first boost only.

A second cave-exit input sequence steered farther left during descent and landed Astro on the first board's solid face. On the current PR renderer with the 0042 guest libraries, this took 11.54 seconds at **59.9 mean native FPS** and a **59.8 FPS** ten-second floor, with 17.09 ms p99, a 50.7 FPS 1% low and one interval over 33.3 ms out of 690. A scout sampled Astro standing on the rotating board from 11.15 through 12.20 seconds, then boosting off it toward the higher red ledge. The direct checkpoint-side and upper-board routes start farther along the tower.

A separate private start placed the equipped character on the upper red shelf below the last rotating boards with the post-cave regions active. During a 14.31-second replay of repeated boosts, the PR build delivered 858 native flips at **60.0 mean FPS** and **59.8 FPS** in the slowest ten seconds. P99 was 17.23 ms, the 1% low was 52.4 FPS, and all 857 complete intervals were under 33.3 ms. The end capture shows an impact beside the shelf enemy. The timed sample covers this upper-board area. Landing on the final board still needs separate evidence. A subsequent scout continued from the cave with a private prequeued controller timeline. Astro landed on the first board, jumped to the higher red shelf, then reached the final checkpoint’s patterned floor. The checkpoint turned blue at 17.3 seconds and stayed blue through the following boost toward the last boards. A fresh boot measured the route from the cave exit to the activated checkpoint with the same private analog controller build. Astro finished on the patterned floor beside the blue marker. The renderer delivered 1,055 native flips in 17.58 seconds at **60.0 mean FPS**. The slowest ten seconds held **59.9 FPS**, p99 was 17.04 ms, the 1% low was 58.2 FPS, and the longest complete interval was 17.35 ms. All capture work fell outside the timed section.

A 14.55-second Dashing Dillo replay approached the second spiked disk in reverse, from the safe green triangle beyond the pair of disks. That run delivered 873 native flips at 60.0 FPS. The slowest ten seconds held 59.9 FPS, p99 was 16.8 ms, and all 872 complete intervals were under 33.3 ms. The electrified crossing ahead of the endpoint needs separate coverage.

In Dashing Dillo, the private start placed the original armadillo and Astro on the safe triangle beside the second rotating disk. A mounted jump landed on the solid wedge between the wires. Video and full-window screenshots showed the rider following the platform as it rotated from 5.21 through 6.60 seconds of the replay. That bracket delivered 83 native flips, about 59.7 FPS. A later electrical hit separated Astro from the ball. The recording used 30 frames per second independently of the game's 60 FPS cap. A follow-up on the 0042 libraries showed two mounted landings on the near wedge and a later electrical impact. A different attempt fell below the rim after its first jump input arrived 60 ms later. Neither capture establishes the reported sustained shaking and ejection. See [issue #402](https://github.com/imnotsharingmyname/pcportastrobot/issues/402).

A forward-direction Dillo scout used prequeued inputs with a private controller-library build. Astro and the ball reached the first round spiked disk together. The next jump cleared the foreground wire, then the rider and ball fell below the far wedge. The sampled images and clip show a commanded jump from the first disk. A later forward scout centered the approach and landed Astro on both spiked disks. The spikes flattened under the mounted character on the first disk at 7.70–8.15 seconds and on the second at 9.00–9.45 seconds. Another commanded hop returned to a rotating wedge at 10.60 seconds. A separate attempt cleared the second wire and collected coins before falling beside the exit triangle. The reported sustained shaking and ejection remain unconfirmed. The public frame-window reporter counted 843 and 844 native flips in the two successful forward scouts, respectively. Each averaged 60.0 native FPS with a 59.9 FPS ten-second floor and 16.78 ms p99. The runs took 21 and 12 stills and a five-second clip during their respective scored windows. A host observer sampled no external shader workers in either window, with quiet enforcement disabled. These measurements include capture overhead.

In Mighty Chewy, the 0042 libc and libkernel and the same renderer delivered 662 native flips over 11.03 seconds at 60.0 FPS. The slowest ten seconds held 59.9 FPS, p99 was 16.8 ms, and the 1% low was 59.1 FPS. All 661 complete frame intervals were under 33.3 ms. Astro crossed the collapsing roof with the Bulldog Booster, reached the first enemy rooftop and survived the first girder attack. The boss was visible at both endpoints. Two controller-file writes landed 0.33 and 0.42 seconds later than scheduled in that boot. A later scout landed on the second enemy rooftop, survived the next girder strike, and was still grounded on the cracked roof at 18 seconds. The later main-arena attack cycle still needs a separate run.

### Trying the regional input replays from your own save

Use the same command-file paths and fresh stdout log as for the opening replays. Start the script before the game, enter the named level with your controller, and play to the start landmark. For Dillo and Chewy, release the physical controls and press Enter at the described position and phase. For Trapped in Time, press Enter before the warp and continue the approach described below. Keep the game running while the script requests its starting flip acknowledgement. Use a fresh run directory and log for each attempt.

```sh
python Tests/replay_opening_route.py dashing-dillo-wedge-01 benchmark-run --manual --log Logs/hybrid-run.out.log --measure
python Tests/replay_opening_route.py mighty-chewy-roof-01 benchmark-run --manual --log Logs/hybrid-run.out.log --measure
python Tests/replay_opening_route.py trapped-in-time-first-board-01 benchmark-run --manual --log Logs/hybrid-run.out.log --measure
```

- **Dashing Dillo.** Reach the green triangular rest platform next to the rotating spiked disk. Center the mounted armadillo on the dark triangular inset, facing the near wedge. In the recorded start view, that wedge faced the triangle and the electrical wire crossed above it. The input sequence stages the jump for 12.76 seconds from the handoff and ends with Astro still mounted on the near wedge. The disk keeps rotating during setup, so a different starting angle can change the landing.
- **Mighty Chewy.** Equip the Bulldog Booster and approach until Chewy is active and Astro is near the middle of the cracked purple roof, facing the next roof. Begin during the first collapse sequence while Astro can still run forward. The private run's unscored approach started on the bridge with the Booster already equipped. It held the left stick at X=128 and Y=16 for 850 ms at 700 ms, then sent a neutral 100 ms pulse at 12,150 ms and waited another 350 ms after that pulse ended. Use the equivalent approach and boss phase from your save before pressing Enter. The scored inputs run forward, jump and use R2 to boost. Check that Astro reaches the first cracked blue enemy rooftop and stays alive there after the red girder strikes, with Chewy visible. The launcher prints the replay window even if Astro misses the endpoint within the same level.
- **Trapped in Time.** Equip the chicken and stop inside the final cave, facing the sand exit. Press Enter and wait for the terminal to say it is armed. Walk straight into the sand to use the ordinary warp. Once outside, leave the camera at its warp angle and center the stick. The recorded approach held R2 with centered sticks for about 800 ms, beginning about 3.6 seconds after entering the sand, then released the controls. That boost began about 1.4 seconds after the cave suspension appeared in the log. Aim to hand off while descending in front of the carved stone doorway and its pink sand curtain. The route then climbs toward the shelf and first moving board on the left. The script waits up to three minutes for cave locator `71BC5D5E-4095-C726-93D4-F597AC679027` to log `state changed 7->6` after arming in `rocket_hourglass`. It requests its starting flip acknowledgement 2.95 seconds after seeing that line. The 13 inputs take 11.5 seconds after the starting acknowledgement, and the script requests the ending acknowledgement as soon as it releases the pad. Check for a grounded finish on the safe face of the first moving board. The marker identifies a streaming transition. Camera angle, boost height and board rotation still depend on the approach. A live check using the public command, a private cave start and a scripted approach went through the ordinary warp and finished on the board’s safe face. Alignment and repeatability from a manually played stock save are unverified.

The initial runs used private fixtures. These commands carry over their controller input and end tails of 100 ms for Dillo and 350 ms for Chewy. Chewy's offsets use the recorded host submission times rounded to milliseconds, including the late pulses. Camera direction, position and encounter phase can vary with a manual approach, and the start marker is polled before input begins. Use matching start and end landmarks in both test arms. Stock-save phase alignment and repeatability are unverified.

A live Dillo check using the public command, the same private start fixture and a scripted Enter measured 873 native flips over 14.55 seconds. The start capture shows Astro mounted on the safe triangle and the end capture shows the armadillo on the near spiked wedge. A manually played stock-save handoff still needs independent verification.

The **Trapped in Time final-checkpoint route** uses the same cave handoff and first-board approach, then boosts from the board and crosses the higher red shelf to the final checkpoint. Use a `libScePad.prx` built with AnyPS5 patch 0043 or later and keep the same pad library in both benchmark arms.

```sh
python Tests/replay_opening_route.py trapped-in-time-final-checkpoint-01 benchmark-run --manual --log Logs/hybrid-run.out.log --measure
```

The script queues the entire 17.5-second input sequence in one atomic write after the starting flip acknowledgement. Rows contain the offset in milliseconds, hold time in milliseconds, button mask, and four stick bytes. The guest polls every 100 ms and schedules every row relative to the same pickup time. The script allows another 150 ms for pickup and the final pad sample, releases the pad, and requests an ending flip acknowledgement. At the end, capture Astro on the patterned floor at the final checkpoint with the marker lit blue. The printed flip window measures performance. The capture verifies the position. Use the same environment and frame-window reporter as for the other routes.

The public CLI smoke used an isolated cave fixture and a scripted approach through the ordinary warp. Astro reached the patterned red checkpoint floor and the final marker was lit blue. This smoke used the scout launcher. It sampled zero external shader workers across the run, and it did not produce a comparison-qualified worker report for the public command’s window. The acknowledged window contained 1,068 native flips over 17.82 seconds at 59.94 FPS. The slowest ten seconds held 59.8 FPS and p99 was 17.11 ms. A manually played approach from a stock save still needs a live check.

### Replaying these routes

1. Use a private copy of the launcher settings and save. Enable `KYTY_FRAME_TIMES_LOG` and `KYTY_LIVE_FILE`. Set `ASTROHYBRID_DLSSG=0`, `ASTROHYBRID_FSRFG=0` and `ASTROHYBRID_FPS_LIMIT=unlimited`. Warm the cache, then alternate fresh control and patched boots, reversing their order for the second pair. Repeat with `ASTROHYBRID_FPS_LIMIT=60` to check pacing.
2. For Sky Garden, append `-skipIntro true -lvl underwater_aerial_garden` to the staged title arguments. Start at the named level-start log line. End the fly-in when `sublevel_locator_veg_chibi` transitions from 6 to 7. Wait 20 seconds and score 18 seconds of timed stick movement and four jumps. Repeat the same input on each arm.
3. For the opening ship, use `-skipIntro true -lvl intro_next` and score 60 seconds after the named level-start message. Loading, blank startup frames and level transitions before that message fall outside the scored window. Capture the rendered scene after each route.
4. Write a new `KYTY_LIVE_SEQ` at each boundary and align the acknowledged `t_us` with the native flip CSV. Divide delivered flips by elapsed time for FPS. The slowest ten seconds is the minimum count in any complete rolling ten-second window. The 1% low is the reciprocal of the mean of the slowest 1% of complete frame intervals.

For fly-in markers 101 and 102 and traversal markers 103 and 104, the following command reports both windows.

```sh
python Tests/native_frame_windows.py frames.csv Logs/hybrid-run.out.log --window 101:102 --window 103:104
```

For the movement replay, set `APS5_PAD_INPUT_FILE` to a private file. At the following offsets from the acknowledged traversal start, atomically replace the file with one line containing `sequence buttons hold_ms left_x left_y 128 128`. Increment the sequence for each press. Button 16384 is Cross and 128 is a neutral axis.

| Offset (ms) | Hold (ms) | Buttons | Left X | Left Y |
| ---: | ---: | ---: | ---: | ---: |
| 0 | 2000 | 0 | 128 | 24 |
| 2250 | 1500 | 16384 | 128 | 24 |
| 4500 | 2000 | 0 | 215 | 96 |
| 6750 | 1500 | 16384 | 215 | 96 |
| 9000 | 2000 | 0 | 128 | 232 |
| 11250 | 1500 | 16384 | 128 | 232 |
| 13500 | 2000 | 0 | 40 | 152 |
| 15750 | 1500 | 16384 | 40 | 152 |

For the ship, leave the controller neutral and use the start and end acknowledgements for the first minute.
