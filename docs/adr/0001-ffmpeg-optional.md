# ADR 0001 — FFmpeg is an optional assembly

**Status:** Accepted (2026-11-23)

## Decision

FFmpeg is loaded through an optional adapter. A build without it starts and plays every design;
`PLAY_MOVIE_DATA` skips with the same chain the reference takes when `PlayMovie` fails.

## Why

The movies are 1990s AVIs and no managed decoder covers their codecs. Bundling FFmpeg into every
build would make the whole product depend on a native library and, depending on its build, add GPL
v3 obligations to a GPL v2 project.

## Consequence

Movie playback is a capability, not a startup requirement. The release must carry notices for
whichever FFmpeg build is shipped and must test the no-FFmpeg fallback.
