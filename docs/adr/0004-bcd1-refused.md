# ADR 0004 — Bcd1 remains refused; migration is guided

**Status:** Accepted (2026-11-23)

## Decision

`baseclass.dat` records below `Bcd5` are refused by the reader and writer. A design carrying them
uses a modern template or an explicit migration, never an invented byte-level conversion.

## Why

The reference engine itself refuses records below `Bcd2` and asks for a newer `baseclass.dat`; the
older editor-only path reconstructs hard-coded AD&D tables. Inventing a conversion would produce a
file that no reference build wrote and could not be verified against the oracle.

## Consequence

The refusal names the tag and the reason. A migration must either use a modern template or import
`baseclass.txt`; the original design is left untouched on disk, but the port's reader rejects those
legacy shapes until it is migrated.
