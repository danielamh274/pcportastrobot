# Using a PS5 fake package (.pkg) or image (.ffpfsc, .ffpfs, .ffpkg, .exfat)

Setup also accepts your own game as a single file, read in place:

| Format | What it is |
|---|---|
| `.pkg` | PS5 fake/debug package, e.g. `EP9000-PPSA21567_00-0000000000000000-A0118-V0118.pkg` |
| `.ffpfsc` | PFS container holding one compressed image (exFAT, UFS2 or PFS inside) |
| `.ffpfs` | PFS image |
| `.ffpkg` | UFS2 image |
| `.exfat` | exFAT image |

- **File left as it is:** nothing is unpacked, copied or changed. The game streams its files straight from it
  while you play.
- **Format detection:** by the file's contents, not only its extension.
- **Windows only:** the reader uses Windows' built-in cryptography.
- **Supported PKG layouts:** PS5 "nwonly" packages (NAPS spans, Kraken-compressed) and packages with a plain or
  PFSC inner image.

## Selecting the file

Use **Browse archive...** in the setup wizard, or `AstroHybrid.exe --setup "<path to the file>"`.

**Quick check:** lists the file and checks:
- `eboot.bin` and its size
- the original `sce_module/*.prx`
- `sce_sys`
- `data`
- the title ID and version from `param.json`

Opening a large package takes a few seconds. No game data is decoded yet.

## What setup does

1. **Extracts the startup files into `Build\ZarSource`:** `eboot.bin`, the original `sce_module/*.prx`,
   `sce_sys`, `param.sfx` and `args.txt`. These are about 260 MB for Astro Bot and take about 15 s from a
   package.
   - A PS5 package usually keeps `param.json` only in its metadata, not in `sce_sys`. Setup copies it into the
     extracted `sce_sys`. Images keep it in `sce_sys` already.
2. **Writes `Build\RunHybrid\app0-image.txt`:** one line with the file's full path.
3. **Passes it to the game:** the launcher (and `Run-AstroHybrid.bat`) sets `APS5_APP0_IMAGE` to that path. The
   runtime mounts the file read-only at `/app0`, below the loose startup files.
   - A package's metadata files (`pkg_metadata/...`) are not part of `/app0`.

**Keep the file where it is.** If its drive is disconnected, the launcher reports that it can't be found.
Moving it means running setup again. **Uninstall** removes only the generated files.

## Runtime

AnyPS5's `/app0` archive layer (the same one `app0.zar` uses) gets a second backend for packages and images:
- **Patch:** `Source/anyps5/0041-feat-libc-read-app0-from-a-PS5-package-or-image.patch`.
- **Finding the file:** `APS5_APP0_IMAGE` if set. Otherwise exactly one of `app0.pkg`, `app0.ffpfsc`,
  `app0.ffpfs`, `app0.ffpkg` or `app0.exfat` beside `app0`; two or more are refused.
- **Both:** a `.zar` together with a package or image is refused.
- **Same rules as ZArchive:**
  - lookups are case-insensitive;
  - loose files take precedence;
  - the `.odx` → `.odxb` fallback applies;
  - libc stdio and the kernel file and APR APIs read these files the same way.

**Reader:** the `3rdparty/ps5pkg` submodule, [far-ps5pkg](https://github.com/danzig666/far-ps5pkg).
- **Licence:** its reading core, built `PS5PKG_GPL2_ONLY`, is GPL-2.0-or-later. That covers:
  - the PFS reader, the NAPS span reader and a newly written Kraken decoder;
  - the exFAT and UFS2 readers.
- **Speed:**
  - **Spans:** decoded on demand, with a cache of decoded spans. Reads from several threads decode in parallel.
  - **Kraken:** about 1 GB/s of output per thread (GCC build, decoding from memory). Reads are usually limited
    by the drive the file is on.
  - **`.ffpfsc`:** zlib-compressed in 64 KiB blocks. Each file decodes one block at a time; its speed hasn't
    been measured on a full game image.
- **Checks:**
  - **Astro Bot package:** every Kraken span decodes byte-identically to the reader it replaced. Files read
    through the runtime's archive API have the same hashes as when extracted with `ps5img`.
  - **Images:** small test images (`.ffpfsc` with exFAT, UFS2 and PFS inside, `.ffpfs`, `.ffpkg`, `.exfat`)
    built with `ps5img c` validate, materialize and read through the runtime byte-identically to their source
    files.

`ps5pkgx.exe`, the extraction tool setup runs, is built from the same submodule and shipped in `tools\`.

## Limits

- **Platform:** the Windows build, on Windows or on Linux through Wine (`Run-AstroHybrid-Linux.sh`):
  - **Setup:** `./Run-AstroHybrid-Linux.sh --setup /path/to/game.pkg`;
  - **Play:** `./Run-AstroHybrid-Linux.sh`. It reads the path setup recorded in `Build/RunHybrid/app0-image.txt`,
    stops with a message if the file has moved, and passes it to the game as `APS5_APP0_IMAGE`;
  - **Status:** the Wine route is untested so far;
  - **Native Linux:** the native Linux runtime (`Tools/linux`) does not read packages or images yet: it
    reports that they need the Windows build.
- **Package types:** fake packages with the usual all-zero passcode only. Packages that need other keys,
  Kraken-compressed PFSC images, and retail packages are not supported.
- **Gameplay:** a package or image source has not yet been through a complete play session. Report any
  file-read error from `hybrid-run.err.log`.
