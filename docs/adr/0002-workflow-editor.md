# ADR 0002 — The editor is workflow-based, not an MFC clone

**Status:** Accepted (2026-11-23)

## Decision

The generated Avalonia templates under `dotnet/src/UAFedit/Views/Generated` are layout reference,
not a specification. The shipping editor is built around design home, levels/maps, events,
databases, characters, art/sound, scripts, import, playtest and preferences.

## Why

The reference has 131 dialog templates and an MFC workflow built around modal dialogs. Copying
that structure would spend the remaining schedule reproducing a UI nobody asked to preserve, and
would still not answer the author's questions—what chains here, what is missing, what will save.

## Consequence

Every template is triaged as covered, merged, rebuilt or retired. ED-01 tracks that classification;
as of 2026-12-30 the 131 generated templates remain unwired and no committed triage exists yet.
