# Dungeon Craft file format — reference

What the archive format actually is, as established by reading `src/Shared` against real design
files and cross-checking every claim against the C++ oracle. This is the *reference*; the porting
strategy and schedule live in [PLAN.md](PLAN.md).

Every rule here has a citation. Where a rule was learned by getting it wrong first, that is said
so — the mistakes are the useful part, because each one produced plausible-looking output rather
than an error.

---

## 1. The cardinal rule

> **Transcribe from the loading branch, never the storing branch.**

Almost every `Serialize` is `if (ar.IsStoring()) { … } else { … }`, and **the two halves are not
mirror images**. The storing branch is frequently the *newer* of the two: it writes today's layout,
while the loading branch still understands a decade of older ones. `ITEM_DATA::Serialize` even
opens its storing branch with `die("We should not be serializing itemdata with CArchive")`
(`Items.cpp:2348`) — code that cannot run, describing a format that is never produced.

A reader transcribed from the storing branch will read modern files correctly and every older file
wrongly.

**Writing a record inverts this rule** — a writer must transcribe the storing branch, and inherits
the consequence that it can only produce today's layout. See §10a.

---

## 2. Version numbers

Versions are **doubles**, compared with `>=` against 97 named constants in `Externs.h` plus a
number of bare literals. They are waypoints, not an enumeration: real designs carry versions that
match no constant (2.53, 3.55), and some gates exist only as inline numbers (`0.999647`,
`0.930279`, `0.998918`).

**`DesignVersion.All` is therefore not the set of valid versions.** Treating it as such — for
example, to validate a file — rejects real designs.

Two constants worth memorising, because they gate the largest behavioural forks:

| Constant | Value | Gates |
|---|---|---|
| `VersionSpellIDs` | 0.998100 | editor art block in `ITEM_DATA` |
| `VersionSpellNames` | 0.998101 | legacy-conversion branches throughout |

Beware unpadded names: **`_VERSION_524` is 5.24, not 0.524** (`Externs.h:174`). Neighbouring
constants are written `_VERSION_0524_`, so the shape of the name is not a reliable guide.

`DesignVersion.Generated.cs` is transcribed from `Externs.h` and `Globals.cpp` by
`dotnet/tools/gen-design-versions.py`, and CI fails if it drifts.

---

## 3. Four container framings

There is no single header. Which framing applies depends on the file, and two of them are
distinguished only by content.

### 3.1 Plain `game.dat`

No magic. The first 8 bytes **are** the version double, followed immediately by the payload.

### 3.2 Magic `game.dat` — compression starts mid-stream

```
0xFABCDEFABCDEFABF   (8 bytes)
version              (8 bytes, uncompressed)
compressType         (1 byte)
version              (8 bytes, ← now inside the LZW stream)
payload…
```

The version appears **twice**, and the second read comes from the compressed stream. This is not a
container-vs-content distinction — they are the same value, read twice, once either side of the
compression boundary.

> Getting this wrong produced binary noise from an integration probe while every per-type unit test
> continued to pass, because the databases in the same folder are framed differently.

### 3.3 Databases (`items.dat`, `monsters.dat`, `spells.dat`)

Magic, then version, then `compressType`, then the payload — compression enabled from the payload's
first byte.

### 3.4 Tagged databases (`ability`, `baseclass`, `classes`, `races`, `spellgroups`, `traits`)

Unlike anything else (`class.cpp:3489`):

```cpp
car >> version;                  // a STRING tag, e.g. "RaceV1" — no version double at all
if (version > "RaceV0")          // LEXICOGRAPHIC comparison gates compression
    car.Compress(true);
count = car.ReadCount();
for (count) data.Serialize(car, version);   // records receive the STRING
```

Three things are unique: the version is a string, the compression gate is a string comparison, and
`DesignVersion` does not apply at all. Modelling these files with a numeric version is a category
error.

Note also that `CAR::Compress(true)` always *writes* 2, yet every tagged database on disk carries
**1**. That is not cosmetic — see §4.2.

---

## 4. Three archive tiers

| Tier | `compressType` | Encoding |
|---|---|---|
| 1 | — | plain `CArchive` |
| 2 | 0 or 1 | `CAR`, no compression |
| 3 | 2 | `CAR` + 13-bit LZW |

### 4.1 The `CArchive` and `CAR` overloads are different readers

**This is the single most expensive trap in the format.** Most classes define `Serialize(CArchive&)`
*and* `Serialize(CAR&)`, and they are not the same function:

- `ITEM_DATA` reads `preSpellNameKey` under different gates in each.
- `PIC_DATA` reads a `style` field at ≥ 0.900 on the `CAR` path (`PicData.cpp:203`) that the
  `CArchive` path has **commented out** (`PicData.cpp:139`).

Worse, **which overload applies is not the same question as whether the file is compressed**. An
archive with `compressType` 0 or 1 still runs the `CAR` code path — just without LZW. So tier 2
files use `CAR` field order with plain encoding.

> The `PIC_DATA` divergence cost a debugging session. Four bytes, no marker, and every field after
> it still decoded to plausible values: item record 0 read perfectly with `style` missed, and the
> damage only surfaced 12 bytes later as an impossible message count. `PicDataReader` therefore
> takes an explicit `PicArchiveVariant` rather than inferring one.

### 4.2 Compressed `CAR` is a different *encoding*, not LZW bolted on

Beyond compression, `CAR` **interns strings**. Each string is written as a `uint` index; index 0
means "new", followed by a 4-byte length and the bytes. Any other value is a back-reference into a
table built from the start of the stream.

Consequences:

- A compressed structure **cannot be read by seeking to it**. The plain encoding of the same block
  is self-describing; the compressed one is not.
- The string reader gates its embedded-NUL handling on `compressType > 1`, so type-1 streams intern
  NUL-bearing strings that type-2 streams deliberately do not. Getting this wrong shifts every
  later table index.

LZW details: 13-bit codes in 52-byte blocks (416 bits = 32 codes), 8190 resets the table, 8191
ends the stream. The C++ decoder over-reads its input buffer on the final block; zero-padding the
block reproduces its behaviour without the undefined read.

### 4.3 `ReadCount` is not `ReadUInt32`

`CAR::ReadCount` (`class.cpp:11707`) delegates to MFC's `CArchive::ReadCount` — a `WORD` that
escapes to a `DWORD` on `0xFFFF` — **only when `compressType` is 0**. Types 1 and 2 read a flat
`DWORD`.

So the same call site consumes **2 bytes in a tier-2 archive and 4 in a tier-3 one** for identical
small counts. Nothing in the record signals which; it follows from the container. A reader with one
fixed count encoding will work on one tier and silently drift on the other.

Note this is *not* the same as "counts are 4 bytes": collection counts written with `operator<<`
are plain ints everywhere. Only `ReadCount` call sites behave this way — `DICEPLUS` adjustments use
it, while `BASECLASS_LIST` does not.

---

## 5. Strings

### 5.1 Counted, MBCS, Windows-1252

`AfxWriteStringLength` encoding: a length byte; `0xFF` escapes to a `WORD`; `0xFFFF` escapes to a
`DWORD`. This is an MBCS build, so `CString` is single-byte — **Windows-1252, not UTF-8**.

### 5.2 The `DAS` blank convention

```cpp
#define DAS(archive,cstring) { archive >> cstring; \
  if ((cstring==ArchiveBlank)||(cstring=="*")) cstring=""; }
```

An empty string is stored as `"*"` and decoded back to empty. **This is applied selectively.** Some
readers use `DAS`, others read verbatim — `A_CStringPAIR_L` (§7) does not decode, so a `"*"` there
stays `"*"`. Applying it uniformly is wrong in both directions.

### 5.3 Strings that look like integers

Several ID types derive from `CString` and therefore take the *string* path:

| Type | Declared |
|---|---|
| `SPELL_ID` | `Externs.h:1324` |
| `BASECLASS_ID` | `Externs.h:1222` |

> `SPELL_ID` was mis-modelled three times — skipped entirely, then read as an int. **Both wrong
> versions produced readable output.** Only the oracle diff settled it. If a field name reads like
> an identifier, check whether its type derives from `CString` before assuming it is numeric.

---

## 6. ASL — attribute/string lists

Almost every major class ends with `*_asl.Serialize(ar, "…_ATTRIBUTES")`, so **no record can be
read to completion, and no reader can advance to the next record, without this** (`ASL.cpp:1386`):

```cpp
if (version >= 0.505)          // _ASL_LEVEL_; below this NOTHING is read — not even a count
{
    ar >> mapName;             // must equal the expected literal
    ar >> count;               // WORD — 16 bits, not 32
    for (count) { key; flags; value }
}
```

Five properties, each verified against real files:

1. **The map name is a sync marker, not a label.** The reference throws on mismatch
   (`ASL.cpp:1420`). Preserve that: a misaligned reader essentially never reproduces the exact
   expected string, making this the one built-in checkpoint the format offers.
2. **The block carries payload.** `MissileArt` was migrated into the attribute map rather than
   given a version gate (`Items.cpp:2627`), so an ASL cannot be read-and-discarded.
3. **Entries are hash-ordered.** The container is a `CMapStringToPtr` walked with `GetNextAssoc`.
   The same four `GLOBAL_STATS` keys come out as `RunAsVersion, GuidedTourVersion,
   SpecialItemKeyQtyVersion, ItemUseEventVersion` uncompressed, but `GuidedTourVersion,
   ItemUseEventVersion, RunAsVersion, SpecialItemKeyQtyVersion` in every compressed design tested.
   **Look entries up by key, never by index**, and compare round-trips as sets.
4. **The compressed path applies a key fixup the plain path does not.** Characters below 0x20 get
   +0x20 (`ASL.cpp:1236`); the `CArchive` twin at `:1247` reads verbatim. The same key can differ
   between a compressed and an uncompressed design.
5. **Two write paths, one read format.** `Serialize` writes every entry (design files); `Save`
   drops anything flagged `ASLF_READONLY` (savegames, `ASL.cpp:1489`). Since every
   `GLOBAL_STATS_ATTRIBUTES` entry is `0x05` (`READONLY|DESIGN`), a savegame correctly writes a
   count of **zero** there.

Flags (`ASL.h:143`): `READONLY 1`, `MODIFIED 2`, `DESIGN 4`, `SYSTEM 8`; `EDITOR = READONLY|DESIGN`.

### The map names follow no convention

There are **seventeen**, listed in `AslMaps`. Most end in `_ATTRIBUTES`, but four end in `_ATTR`
(`EVENT_DATA_ATTR`, `EVENTCONT_ATTR`, `STEPEVENT_ATTR`, `TIME_EVENT_ATTR`) and two have no suffix
at all (`TALE`, `TAVTALE`).

> This list was first built by grepping for `"[A-Z_]+_ATTRIBUTES"`. That returned twelve names and
> looked complete — every record type ported at the time was covered. The five it missed are all in
> the event classes, so the gap would only have surfaced on the first event read, as a map-name
> mismatch with no obvious cause. **Grep for the call, not for the literal:**
> `_asl.Serialize(…, "…")`.

---

## 7. Special abilities

`Specab.cpp` runs to 2,240 lines, but the serialized shape hangs off one gate (`Specab.cpp:1155`):

```cpp
if (version <= 0.920 && !ar.IsStoring())   // legacy conversion
else  m_specialAbilities.Serialize(ar);    // an A_CStringPAIR_L
```

**The gate is asymmetric.** The legacy branch is conditioned on `!IsStoring()`: old designs are
*read* in the old shape but always *written* in the new one. A port treating this as a symmetric
format fork will write files the reference cannot read.

Both branches are live. DefaultDesign (0.915) takes the legacy path; designs at 2.53, 3.55 and 5.28
take the modern one.

### The modern form — `A_CStringPAIR_L` (`ASL.cpp:1848`)

An `int` count, then key/value string pairs. No map name, no flags byte, no `DAS` decoding.

Two contrasts with its sibling ASL, which lives in the same file and is easy to conflate: it counts
with a 32-bit `int` where ASL uses a `WORD`, and it reads strings verbatim where ASL's legacy
branch applies `DAS`.

**Empty keys occur in real designs and must be tolerated.** `A_ASLENTRY_L::Update` refuses an empty
key (`ASL.cpp:1311`), which makes "keys are never empty" a tempting invariant — but
`A_CStringPAIR_L::Serialize` inserts whatever is on the wire. A reader that validates non-empty
keys rejects designs the reference loads without complaint.

### The legacy form

`int count` (clamped at 0, never rejected), then either bare `WORD` ordinals below 0.850, or one
slot per ability type carrying scripts and up to 14 messages. `NUM_SPECIAL_ABILITIES` is 32, so a
count of 32 is normal. An exact-equality gate — `version == 0.850` — adds one unused `int`; it is
one of the few places the format tests a single version rather than a range.

A message count above 14 is fatal in the reference (`die(0xab537)`). **Mirror that rather than
clamping**: it is what turns a silent byte-level drift into an immediate, locatable failure.

---

## 7a. Dice expressions

`DICEPLUS` (`class.cpp:2494`) is **self-versioning by string tag**, like the tagged databases and
unlike everything else — the surrounding `DesignVersion` does not select the branch:

| Tag | Layout |
|---|---|
| `DP2` | two strings (`m_Text`, `m_Bin`) and nothing else — the modern form |
| `DP1` | `char`, `BYTE`, `char`, `int`, `int`, `char`, then adjustments |
| `DP0` | as `DP1` but the clamps are `BYTE` on the wire, widened into `int` fields |

The three are structurally unrelated, so a reader that assumes the numeric layout desynchronises
badly on any modern design, where every dice expression is `DP2`.

**The numeric fields are one byte.** `m_numDice`, `m_bonus` and `m_sign` are `char`, `m_numSides`
is `BYTE` (`class.h:842`), despite names that read like integers. After reading, a negative dice
count is normalised to a positive count with `sign = -1` (`class.cpp:2546`) — keep the raw value
and you disagree with the reference on every affected record.

Contained structures: `ADJUSTMENT` is `short[3]` then `char[3]` then a `GENERIC_REFERENCE` — six
bytes then three, not twelve then twelve. `GENERIC_REFERENCE` is a name, a one-byte `char` type,
and an `int` key; it decodes `"*"` inline rather than calling `DAS`.

**Only `DP2` can be written.** The storing branch writes the tag and the two strings, and the whole
numeric path beneath it is *commented out* (`class.cpp:2505`) — so `DP0` and `DP1` are shapes the
reference reads and has never been able to produce, and **`ADJUSTMENT` and `GENERIC_REFERENCE` have
no reachable writer at all**. A `DP0` or `DP1` read by a port that has not ported
`EncodeOldDicePlusText` therefore has no text to write, and must be refused rather than emitted as
an empty `DP2` (§10a).

`m_Bin` is cleared on load to force a recompile (`class.cpp:2589`), so a file the reference wrote
carries an empty binary — but the field is on the wire either way and a writer has to put something
back.

---

## 7b. Events

Events live in level files, inside a `GameEventList` (`GameEvent.cpp:3601`):

```cpp
ar >> m_level;
ar >> count;
for (count) {
    ar >> temp;                       // the eventType ordinal
    data = CreateNewEvent(temp);      // null for NoEvent / InnEvent / GPDLEvent
    if (data != NULL) data->Serialize(ar, version);
}
```

Three things a reader has to get right:

- **A null dispatch consumes nothing further.** `NoEvent` and a couple of obsolete ordinals produce
  no object, so the entry is exactly four bytes. Treating every counted entry as a full event
  desynchronises on the first one.
- **The ordinal appears twice.** The list reads it to choose the class; `GameEvent::Serialize` then
  reads it again into the event's own field — but *after* the control block and two `PIC_DATA`, not
  immediately. Both are real bytes.
- **Ordinals are positional.** The C++ enum assigns no explicit values below 1000, so an ordinal
  only means "index into this exact sequence". Inserting a member anywhere but the end renumbers
  everything after it and silently reinterprets every event in every existing level. Several
  ordinals also share one layout — `Stairs`, `Teleporter` and `TransferModule` are all
  `TRANSFER_EVENT_DATA`.

Every event opens with the same base: an `EVENT_CONTROL` (which has its own ASL), two `PIC_DATA`,
the type, id, x, y, two chain ids, three strings, and the event ASL. That the two ASL markers
appear in **equal counts** in a real level file is a cheap structural check on the whole shape.

Recurring shapes across the concrete subclasses, worth expecting rather than discovering:

- **Fixed-size arrays with no count.** `GUIDED_TOUR` writes 24 steps, question events write 5
  options, `TAVERN` writes 5 drinks — always, regardless of how many are used. Unused slots carry
  the blank sentinel.
- **Counted lists whose count is *not* the array size.** `RANDOM_EVENT_DATA` declares 14 slots and
  serializes 13 (`for i = 1; i < 14` indexing `[i-1]`).
- **Trailing structures outside the branch.** `COMBAT_EVENT_DATA` ends with its monster list,
  `SHOP` and `WHO_PAYS` with an item list and two transfer blocks. Always read past the closing
  brace.
- **Shapes that change at a version.** `TAVERN` writes ten bare tales below 0.910 and a counted
  list above it.

### Seventeen of the 44 types appear in no shipped design

The four designs walked by `EventWalkTests` (22 levels) hold 6,234 events and use **27** of the
44 types. The remaining 17 types — 15 with serialized shapes plus `InnEvent` and `GPDLEvent` —
occur zero times in the local corpus; adding the two committed templates and `ci-tier3` brings the
local sweep to 6,240 events without adding a type. The absent readable types include every one of
`Damage`, `EncounterEvent`, `EnterPassword`, `HealParty`, `JournalEvent`, `PlayMovieEvent`,
`SmallTown`, `TakePartyItems`, `TavernTales`, `Vault` and `WhoTries`, so the marker-counting walk
that proves the other readers cannot reach them. `EventTypesAbsentFromCorpusTests` supplies
synthetic walks for the weakest of these.

Where a corpus cannot check a record, **`Export(JWriter&)` can**. Every event type has one, and it
is a second description of the same fields written independently of `Serialize` — so comparing the
two catches a field that was missed or invented. It is how `PASSWORD_DATA::matchCase` was pinned as
exported but *not* serialized: a reader written from the class declaration inserts four bytes that
are not on the wire.

The failure mode these records share is one thing: **a `BYTE` among 4-byte `BOOL`s**, which the
declarations interleave and `Serialize` gives no hint of. `HEAL_PARTY_DATA.chance`,
`TAKE_PARTY_ITEMS_DATA.takeItems`, `VAULT_EVENT_DATA.WhichVault` and
`WHO_TRIES_EVENT_DATA.strBonus` — the last immediately after sixteen consecutive `BOOL`s.

### Member names are not types

This is the single most expensive mistake in the port — it has cost four separate bugs.

Three different classes declare a member called `items`, with three different types.
`SPECIAL_ITEM_KEY_EVENT_DATA::items` is a `SPECIAL_OBJECT_EVENT_LIST` — ten bytes per entry — while
others of that name are `ITEM_LIST`s. Grepping for `items;` and taking the first hit produces a
reader that runs, consumes plausible-looking bytes, and desynchronises a few events later.

Worse, the *types themselves* come in near-identical pairs:

| Member | Looks like | Actually is |
|---|---|---|
| `COMBAT_EVENT_DATA::bgSounds` | `BACKGROUND_SOUNDS` | **`BACKGROUND_SOUND_DATA`** |
| `SPECIAL_ITEM_KEY_EVENT_DATA::items` | `ITEM_LIST` | **`SPECIAL_OBJECT_EVENT_LIST`** |
| `CHARACTER::blockageData` | `BlockageDataType` | **`BLOCKAGE_STATUS`** (a *list* of them) |
| `QUESTION_LIST_DATA::buttons` | same as `QUESTION_BUTTON_DATA::buttons` | `QLIST_DATA` vs `QBUTTON_DATA` |

`CHARACTER::blockageData` is the subtlest of these: `BLOCKAGE_STATUS` is a counted **list** of
`BlockageDataType`, so reading the singular type consumes 14 bytes where the file holds a 4-byte
count. It only bites on designs that actually have characters.

`BACKGROUND_SOUNDS` is one list of names. `BACKGROUND_SOUND_DATA` wraps **two** of them (day and
night) and adds `UseNightMusic`, `EndTime` and `StartTime`. Reading the wrong one costs 16 bytes
per combat event — and because those 16 bytes swallow the monster count that follows, every
encounter appears to have zero monsters and the event list drifts from there on.

> That one took two full sessions to find. The symptoms pointed everywhere except at it: phantom
> event ordinals (600 and 1800 — actually `EndTime` and `StartTime`), phantom `NoEvent` entries,
> and a level that appeared to contain a combat followed by a null dispatch when it actually
> contains two combats.

**Read the member declaration inside the class you are porting**, not the first match in the
header. When two types share a name prefix, check which one.

### Raw `char` arrays are not strings

`GEM_CONFIG::name` and `COIN_TYPE::Name` are declared `char name[MAX + 1]`, and the loop writes
`MAX` *characters* one at a time — ten single bytes, NUL-padded, not ten counted strings and not
one counted string. The `+ 1` is the terminator and is never serialized.

Also note `MONEY_DATA_TYPE::Coins` is an array of `COIN_TYPE` **records** while
`MONEY_SACK::Coins` of the same name is a plain `int[]`.

### Walking an event list is self-checking

Because each event's fields are only reachable through the previous event's, reading the *N*th
event at all means the preceding *N*−1 were each read at exactly the right length. Two cheap
guards make that failure loud instead of silent:

- **Stop on an ordinal outside the enum.** A drifted stream produces values like 65536 or
  1884488752. Skipping them (as "unknown, reads nothing") hides the drift and lets the walk limp
  on for dozens of entries.
- **Distinguish "unported" from "reads nothing".** They look identical to a reader that only asks
  whether it has a handler.

`EVENT_CONTROL` gates on the `version` parameter in some places and on the **global**
`LoadingVersion` in others, sometimes four lines apart (`GameEvent.cpp:1641` vs `:1644`). They
should agree when loading a design, but the inconsistency is real.

### The whole level is one chain

`LEVEL::Serialize` (`Level.cpp:1224`) runs: dimensions (`BYTE` each), the cell grid at **15 bytes
per cell**, the event list, `zoneData`, the level ASL, step events, wall sets, background sets,
then blockage keys. Nothing is length-prefixed at the file level, so every structure sits at
whatever offset the previous one left behind.

That makes **"the file reads to exactly its last byte"** the single strongest assertion available
for a level — it certifies the grid, every event, and every trailing table at once.

Fixed tables, written in full regardless of use: 16 zones, 8 blockage keys, 24 guided-tour steps,
5 question options, 5 tavern drinks. Counted tables whose count arrived later: wall sets (0.600),
background sets (0.660), tavern tales (0.910). Step events are 8 slots below 1.0210 and 255 above.

`STEP_EVENT_DATA` is **not** a `GameEvent` despite the name — no shared base, and its own ASL name
`STEPEVENT_ATTR`.

### Level files are not compressed

`LEVEL::Serialize` (`Level.cpp:1224`) runs: dimensions (`BYTE` each), the cell grid at **15 bytes
per cell**, `eventData`, `zoneData`, the level ASL, step events (8 below 1.0210, otherwise
`MAX_STEP_EVENTS`), wall and background sets, then blockage keys.

`eventData` comes *before* `zoneData`, so the event list is reachable with only the cell grid read.

Note that a `.lvl` file reads as **plain** even in a design whose databases are LZW-compressed —
Case.dsn is 2.53, well past the 0.930 compression gate, and its levels are still uncompressed. The
compression decision is per file kind, not per design; do not infer one from the other.

---

## 8. Type traps

Win32 `BOOL` is a **4-byte int**, not a byte. Beyond that:

| Field | Declared | Trap |
|---|---|---|
| `PIC_DATA.AlphaValue` | `WORD` | 2 bytes among 4-byte neighbours |
| `ITEM_DATA.ROF_Per_Round` | `double` | 8 bytes among `long`s |
| `MONSTER_DATA.Hit_Dice` | `float` | **same width**, wrong value — see below |
| `ITEM.cursed` | `BYTE` | 1 byte between `int`s |
| `MONSTER_DATA.ItemMask` | `BYTE` | retired, but still on the wire below 0.998101 |
| `DICEPLUS.m_numDice`, `m_bonus`, `m_sign` | `char` | 1 byte each, int-sounding names |
| `SPELL_EFFECTS_DATA.changeResult` | `double` | 8 bytes among `DWORD`s |

### The width trap that alignment checks cannot catch

`MONSTER_DATA.Hit_Dice` is a **`float`** among `long`s (`Monster.h:410`). Every other entry above
changes how many bytes are consumed, so getting one wrong desynchronises the stream and something
downstream fails loudly. This one does not: four bytes either way, so the walk still lands on EOF
and every name still matches — the value is simply nonsense.

A kobold has a *quarter* hit die. Read as a float, `Hit_Dice` is `0.25`; read as an int, the same
bytes are `1,048,576,000`. Nothing in a structural check distinguishes these. **Assert on a known
value.**
| `GLOBAL_STATS.startX/Y/Facing` | `BYTE` | three singles among `int`s |
| `GLOBAL_STATS.logfont` | `LOGFONT` | a raw **60-byte** struct blit (`LOGFONTA`; the wide variant would be 92) |
| `TITLE_SCREEN_DATA` count | `DWORD` | where neighbouring lists use `int` |
| `AutoDarkenAmount` | `BOOL` | holds a *magnitude* — do not narrow to `bool` |

### Base-38 packed names

`Location_Readied` is a `DWORD` that does **not** hold the value on disk. Legacy designs wrote
small ordinals (0 = weapon hand, …) which the loading branch rewrites into packed six-character
names (`Items.h:105`):

```
base38(a..f) = ((((a*38+b)*38+c)*38+d)*38+e)*38+f     'A'→12 … 'Z'→37, blank→1
```

So ordinal 10 becomes `QUIVER` = 2,286,454,785 — which is what the oracle reports. A reader keeping
the raw ordinal disagrees with the reference on every old design, with nothing to indicate it.

**There are two of these tables and they are not the same table.** `ITEM_DATA::Location_Readied`
uses the eleven-entry one above (`Items.cpp:2495`), gated on version. A *carried* `ITEM`'s
`readyLocation` uses `itemReadiedLocation::Synonym` (`Items.cpp:727`), which runs to 16, is applied
at **every** version with no gate, and **disagrees at ordinal 3** — `Hands` in the database,
`AmmoQuiver` for a carried item. `Hands` does not appear in the carried table at all. Nine of
eleven entries agree, so crossing the two produces a port that works on almost everything and
silently swaps gauntlets for quivers.

Two constants are worth stating outright, because both are easy to assume wrong:

| Constant | Value | Trap |
| --- | --- | --- |
| `NotReady` | `BASE38("NOTRDY")` = 2,036,836,250 | **not zero** — an item in the pack holds a word |
| ordinal `0` | `WeaponHand` | a stored zero means *worn*, not *unworn* |

The shipped savegames carry both forms — bare ordinals in a 2.81 save, packed words in a 3.65 one —
and every carried item in all of them is worn, so an engine reading zero as "in the pack" strips
the party's weapons on load while every byte round-trips perfectly.

---

## 9. Structures that hide extra bytes

Things read *after* an obvious loop or branch, which a reader can miss while appearing to succeed:

- **Check the lines after the closing brace of every `Serialize`.** Fields placed *outside* the
  `if (IsStoring()) … else …` run on both paths and belong to every record. `SPELL_EFFECTS_DATA`
  ends with `changeData.Serialize(ar)` — a whole `DICEPLUS` — at `Spell.cpp:273`, one line past the
  brace that closes the loading branch. `ITEM_DATA` parks its `specAbs` and ASL the same way.
- **`items.dat` ends with an ammo-type list** — `int count` then that many `DAS` strings, at ≥ 0.690,
  *outside* the record loop (`Items.cpp:3091`). Stopping at the last record leaves 22 bytes
  unconsumed in DefaultDesign.
- **`ITEM_DATA` reads `HitArt` twice** — once in the early art block, again at ≥ 0.690.
- **`MONSTER_DATA` continues past its ASL.** `myItems` (> 0.693) and `money` (≥ 0.906) follow the
  attribute list (`Monster.cpp:851`). It is the only record type where the ASL is not last, so a
  reader modelled on `ITEM_DATA` stops three structures early.
- **`ITEM_LIST` ends with a `READY_ITEMS`** — twelve equipment slots after the item loop.

### Wire order follows source order, not version order

In `SPELL_DATA`'s script block the `>= 2.6` group is written **before** the `>= 1.0303` group
(`Spell.cpp:4232`, `:4241`). A design at 2.53 therefore reads the *second* group and not the first.
Sorting version gates numerically when transcribing gets both the order and the count wrong for
everything in between.

**This is also the one case where a short list must not be modelled as a short list.** A reader
that appends each script as its gate opens produces a five-entry list at 1.0303 whose entries 2 and
3 are the saving-throw pair, and a seven-entry list at 2.6 whose entries 2 and 3 are the initiation
pair — the same index meaning different things depending on the version read. Model the slots as a
fixed-size set with the absent ones blank. Everywhere else the gates are cumulative, so a short
list is a prefix and a writer can pad the tail; here it is not.

### Sentinels that look like corruption

`SPELL_EFFECTS_DATA.changeResult` is a `double` whose "no change" value is
`-1.2345678901234568e18` — the digits `1234567890123456`. It reads like a misaligned field and is
not one.

> This is why **"the stream lands exactly on EOF" is the highest-value cheap assertion available.**
> It is what surfaced the ammo list, and it is hard to satisfy by accident: any wrong field width
> anywhere in any record ends the walk early or runs off the end.

---

## 10. Validating a reader

The two-sided contract, with both halves proven by observation:

```
C++ reference ──dump──> golden JSON ──diff──> C# reader
```

- Extending the dumper made the drift check fire correctly, then clear.
- Deliberately corrupting the golden made exactly the relevant tests fail.

**Fixtures span the format's whole life** — 0.915 (uncompressed, oracle-dumpable), 2.53, 3.55, 5.28
(compressed), and 5.29 generated by CI itself via `-savedesign` so C# and C++ read identical bytes.

These take opposite branches at nearly every fork, which is what makes them worth having:

| | DefaultDesign | The compressed designs |
|---|---|---|
| Archive tier | plain / uncompressed `CAR` | LZW |
| `Specab` | legacy conversion | modern `A_CStringPAIR_L` |
| Usability | `Usable_by_Class` bitmask | `BASECLASS_ID` string list |
| `PIC_DATA` | no `RestartFrame` | `RestartFrame` present |

Assertions worth writing, in descending order of value:

1. **Stream lands exactly on EOF** after a whole-file walk.
2. **Field-by-field diff against the oracle** — catches wrong values that alignment checks miss.
3. **Trailing structures decode** (the ammo list) — proves no record drifted.
4. **Round decimals** (`startTime` = 800, `startExp` = 30,000,000) — a one-byte slip yields
   arbitrary noise, not round numbers.
5. Printability of names — the weakest; use it to *locate* drift, not to prove its absence.

---

## 10a. Writing

Everything above describes reading. Writing is a different discipline, and §1's cardinal rule —
transcribe the *loading* branch — does not carry over: a writer must transcribe the **storing**
branch, and the two are not mirror images.

**The storing branch has no version gates.** Not in `MONSTER_DATA`, `ITEM_DATA`, `CHARACTER`,
`SPELL_EFFECTS_DATA`, `PIC_DATA`, `ITEM`, `ITEM_LIST`, `MONEY_SACK`, `ATTACK_DETAILS`,
`READY_ITEMS`, `BLOCKAGE_STATUS`, `spellBookType` or the three tagged adjustment lists;
`SPECIAL_ABILITIES` has one and it is explicitly `&& !ar.IsStoring()`, and `SPELL_DATA` has one —
`ver >= _VERSION_0840_` around its cast art (`Spell.cpp:3844`) — that is open at every version
anything writes. That is not an oversight. **A design is always saved at
the current version**, so on the way out every gate is open by construction, and the loading gates
exist only to read what older builds left behind. It follows that:

- **Write the modern shape unconditionally.** Mirroring the reader's forks emits an old shape into
  a file stamped new, which is the one combination nothing can read.
- **Name the version whose reader the output matches**, because it is not the version the record
  was read at. Most record writers stamp 5.24 (bound by the embedded `PIC_DATA`'s `RestartFrame`);
  `GlobalStatsWriter` stamps 5.26 and tagged databases emit their current tag literals — see each
  writer's `WrittenVersion`. Check the record body too: `CHARACTER`'s own highest gate is
  0.999702, where its seven ability scores widen from `BYTE` to `int`, 21 bytes appearing in the
  middle of the record.
- **A storing branch can be almost empty.** `spellLimitsType` writes one `int` and has five
  commented-out statements beneath it (`GameRules.cpp:3611`), against a loading branch holding a
  whole pre-0.780 `BYTE` matrix. Reading the loading half gives no hint of how little goes out.
- **Refuse a record still in a legacy shape** rather than writing it hollow. The reference converts
  as it loads, using databases and defaults the port may not have; where the conversion is not
  ported there is no honest modern form, and an empty block reads back cleanly with the content
  silently gone.

**Loading is not always lossless, and where it is not, the writer inherits the loss.** Five cases
found so far. Three are in `MONSTER_DATA`: an undead type below 0.998115 is an *ordinal* the
reference names from `UndeadTypeText` as it loads; a monster that loads with no attacks is given
one; and `readyLocation` ordinals 0‥16 are mapped to their base-38 constants on the way in.
`CHARACTER` adds the same undead-type conversion (`Char.cpp:2727`) and one of its own: a character
whose opener was a legacy *index* rather than a version has its armour class reduced by the
protection its readied items give (`Char.cpp:3015`), because old versions folded that in. A port
that keeps the raw value writes byte-exact and diverges from the reference's in-memory state; a
port that converts matches the reference and no longer round-trips its own input. Neither is wrong
— but the choice has to be made deliberately, per field.

**An absent member means two different things, and only the loading branch distinguishes them.**
A `MONSTER_DATA` below 0.906 has no money sack because the field was not on the wire, so the
reference writes its default-constructed one and an empty sack is *exact*. A `CHARACTER` below
0.661 has no sack because the coins are **loose `int`s the reference folds into one as it loads** —
so writing an empty sack there silently takes the character's money, and the record must be
refused. Same missing member, opposite conclusion.

**The one asymmetry to watch for in a record body**: a field the loading branch reads only in some
version ranges but the storing branch always writes. `MONSTER_DATA::preSpellNameKey` is read when
`ver < VersionSpellNames || ver >= VersionSaveIDs` and written always;
`CHARACTER::preSpellNamesKey` is read only when the opener carried a version *and* the design is at
or past 0.998917, and written always. Harmless in the reference, which only ever saves at the
current version; a trap for a port tempted to write at an arbitrary one — and a reason not to
discard such a field on read, since the writer has to put something there.

**`CHARACTER`'s opener is a discriminator, and the writer always writes the same value.** An `int`
whose high bit set means "this is `CHARACTER_VERSION`, and a `preSpellNamesKey` follows"; clear
means it is a legacy index, which the reference discards. Storing writes the constant
`0x80000001` (`ProjectVersion.h:6`) whatever was read, so the index form can be read and never
produced. Nothing else in the format self-identifies this way.

**Byte-identity with a shipped file needs the `CAR` writer, and decompression is not enough.**
Compressed `CAR` interns strings across the whole archive (§4.2), so the decompressed stream is not
the plain `CArchive` stream. Both halves — the LZW encoder and the interning table — now exist, and
`monsters.dat`, `items.dat` and `spells.dat` from a 5.29 design each come back byte for byte. It
holds under two conditions: the design is at or above the writer's `WrittenVersion`, so no field is
added on the way out, and no record needed repairing as it was read. A design below it is
*upgraded*, which is what the reference does too — the divergence appearing early is the tell,
where a repaired record diverges late.

**Assertions worth writing, in descending order of value:**

1. **Read back everything written**, field by field. The reader is the specification; it has been
   diffed against the oracle.
2. **Write, read, write again — the bytes must match.** Catches a field that never went out at
   all, since a byte the writer omits is one the reader takes from somewhere else.
3. **A marker written straight after a record** must survive the read, which proves the record ends
   where the reader thinks it does.
4. **Round-trip real records, not fixtures**, and **assert the corpus is non-empty** — an earlier
   corpus test passed by finding nothing to check.
5. **Name what the corpus does not reach.** Every money sack in every shipped design is empty, so
   the gem paths are unit-tested only. Say so rather than implying coverage.

---

## 11. `talk.bin` — the GPDL bytecode container

Written by `GPDLcomp` (`src/GPDL/GPDL.cpp:96`), read by `GPDL::Load` (`GPDLexec.cpp:591`). Three
segments through one plain `CArchive` — **no magic, no version, no object schema**, so the only
integrity signal a reader gets is whether the counts are plausible and the stream lands on EOF:

```
uint32  codeLength                     CODE::write          GPDLcomp.cpp:840
uint32 ×codeLength                     the code words
uint32  globalCount                    GLOBALS::write       GPDLcomp.cpp:1905
string ×globalCount                    constants; $VAR slots written as ""
uint32  publicFunctionCount            DICTIONARY::write    GPDLcomp.cpp:1229
{ string name; uint32 address } ×n
```

Strings are ordinary MFC counted strings (§5) with **no NUL terminator**. Because the projects are
MBCS the Unicode tag is never written, so a reader must not honour `0xFF 0xFFFE`.

**Address 0 is reserved.** The compiler plants `SUBOP_NOOP` there (`GPDLcomp.cpp:3543`) because
`INDEX::lookup` returns 0 for "no such function" — an entry point of 0 is indistinguishable from a
failed lookup.

**Global-pool index 0 is never handed out** (`GPDLcomp.cpp:1791`) but is still written, so indices
line up. Constants and global variables share one pool: a `'V'` entry serialises as the empty
string, and the VM fills the slot at run time via `BINOP_ReferenceGLOBAL` with **bit 23 set** —
that bit is the store/fetch flag, so the index is 23 bits, not 24.

**The cell at a function's entry address is not an instruction.** It is a global reference to the
marker `"name(paramCount)"`. `BINOP_CALL` steps over it (`GPDLexec.cpp:2359`) but `BeginExecute`
does not — it starts *at* the marker and lets it execute as a push, then parses the parenthesised
count back out of the string to validate the caller's argument list (`GPDLexec.cpp:1250`). Compiling
an embedded script suppresses the marker text (`GPDLcomp.cpp:3504`), which is why that path cannot
check argument counts.

**`BINOP_RETURN` packs two counts and reads only one.** Locals in bits 12–23, parameters in bits
0–11; the VM consumes `operand & 0xfff` and ignores the locals, because `SP = FP` has already
discarded them. Both fields must still be emitted — they are on the wire.

### Two script container formats, only one of which is this one

`GPDLCOMP::CompileScript` (`GPDLcomp.cpp:3626`) builds a *different* blob for scripts embedded in
design files: an entry-point table, then the code, then the constant pool appended as raw
NUL-terminated text, with every `BINOP_ReferenceGLOBAL` rewritten into a `BINOP_FETCHTEXT` byte
offset into that same buffer. Modelling one with the other mis-parses from the first word.
`UAF.Scripting` implements the `talk.bin` form and raises `NotSupportedException` for
`BINOP_FETCHTEXT`.

### Traps in the language itself, not the container

- **`src/GPDL/language.txt` is stale on the one point it emphasises.** It states `$EQUAL("3","03")`
  is false and that `$nEQUAL` is the numeric form. In the shipped table `$EQUAL` maps to
  `SUBOP_iEQUAL`, which is `LongCompare` — so it is **true** — and `$nEQUAL` does not exist as a
  function at all. The textual comparison the spec describes is the `==` *operator*
  (`SUBOP_ISEQUAL`). Same trap as `ProjectVersion.h`: a documentation file that outlived the code.
- **`src/GPDL/functions.txt` is stale the same way.** It documents `$GETVAR`, `$SETVAR` and
  `$GREPMATCH`; none are in `systemfunctions[]`. The capture-group accessor is now `$WIGGLE`, and
  named variables are `$VAR` plus the ASL functions. Treat both spec files as historical notes and
  the table as authoritative.
- **`src/GPDL/talk.txt` does not compile.** It calls `$GET_CHAR_CHA`, `$SET_CHAR_CHA`, `$Race` and
  `$Class`; none are in `systemfunctions[]` any more, and the reference compiler rejects it at
  `talk.txt:357`. It is a stale sample, not a conformance corpus. `GPDL::m_Race`/`m_Class` still
  exist in `GPDLexec.h:353`, so the implementations outlived their table rows.
- **All arithmetic sanitises instead of validating.** `CleanNumber` (`GPDLexec.cpp:7864`) drops every
  non-digit, so `$PLUS("3.75","0")` is `"375"` and `"N/A"` is zero. There is no error path.
- **`$DIV` by zero yields the string `"999999"`** (`GPDLexec.cpp:8159`); `/#` by zero logs a warning
  and substitutes a divisor of **1** (`GPDLexec.cpp:5032`). The two families disagree.
- **`$MOD` with a divisor longer than the dividend returns the caller's raw string** as the
  remainder, leading zeros intact (`GPDLexec.cpp:8161`). Every other path returns a cleaned value.
- **Ordering compares bytes, not code units.** `CStringA::operator<` is `strcmp`, defined over
  `unsigned char`. Decoding to UTF-16 first reorders everything above 0x7F — cp1252 byte 0x80 is
  U+20AC, which sorts above byte 0xFF. Compare in the codepage.
- **`MakeUpper`/`MakeLower` are ASCII-only.** They are `_strupr` in the "C" locale; the engine never
  calls `setlocale`. `ToUpperInvariant` would additionally fold accented Latin-1 letters and change
  `$UpCase` and the `$GREP` case folding.
- **A `-` immediately before a digit is a different token** from a `-` with a space after it
  (`GPDLcomp.cpp:561`): `a -5` gets `SUBOP_nNEGATE`, `a - 5` gets string subtraction. Whitespace
  changes the generated code.
- **A prototype at global level needs two semicolons.** `compileFunctionDecl` consumes one
  (`GPDLcomp.cpp:3478`) and `CompileProgram` then demands another (`:3562`). And a prototype *with*
  parameters can never be defined: `checkProtoParam` is called on the new definition, whose
  parameter list is still empty (`:3439`).
- **A lone `&` or `^` is not a token.** Both fall out of `m_getRawToken` with no `return`
  (`GPDLcomp.cpp:586`, `:630`) and reach `return TKN_NONE`, i.e. a syntax error. A lone `|` returns
  `TKN_NOT`.
- **`SearchConstant`/`SearchVariable` advance with `result = result++`** (`GPDLcomp.cpp:1873`), which
  as written leaves the pointer unmoved and spins forever once the pool holds two entries. The
  shipped Release build demonstrably compiles, so MSVC's optimiser must have kept the increment and
  dropped the self-assignment — the pool de-duplicates. If a reference `talk.bin` ever shows
  duplicate pool entries, that assumption is what to revisit; every index after the first duplicate
  would shift.
