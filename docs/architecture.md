# Architecture

```mermaid
flowchart LR
    UI[Ui] --> Engine[SyncEngine]
    Engine --> Gateway[IHotbarGateway]
    Gateway -. implemented by .-> Game[GameHotbars]
    Engine --> Store[SharedStateStore]
    Engine --> Backups[BackupStore]
```

- `UnifiedHotbars.Core` holds every sync rule and has no game references, so it can be tested.
- `UnifiedHotbars` holds the game access (`Game`), the windows (`Ui`) and the Dalamud wiring (`Plugin`).
- `Ui` only uses `IUiHost`, so it can be drawn outside the game.

## How syncing works

- `SyncEngine.Tick` runs twice a second. It compares the game's saved hotbars with the last known ones,
  and acts once two reads agree.
- Edits are only shared for bars that are *reconciled*: known to match the shared state. Bars become
  reconciled by a pull at login, a push, or the player choosing a side. This is what stops an old
  character overwriting the shared state when automatic sync is switched on.
- Nothing is shared when several jobs lose all their hotbars at once, or while the game fills in defaults
  for a newly unlocked job.
- Gatherers and crafters use the same matching. `CharacterSettings.MatchingJobs` says which jobs go together, and
  `GathererActions` and `CrafterActions` translate between them. An edit to one is written to the rest.
- Several game clients may share the file. Each change re-reads it and replaces it whole, under a lock.

## Game details

Confirmed by reading the game's code in December 2026. Check them again if a patch breaks something.

- `SavedHotbars` has 70 sets of 18 bars of 16 slots. Set 0 is shared, sets 1 to 45 are jobs by ID, and
  sets from 46 are PvP.
- `WriteSavedSlot` redirects to the shared set when a bar is flagged as shared, unless
  `ignoreSharedHotbars` is true. It also marks the file for saving.
- With `isPvpSlot`, `WriteSavedSlot` writes to the PvE set of a job that has no PvP set. `GameHotbars`
  never asks it to.
- Slot type 0 means empty. ID 0 does not: it is the first gearset, or the first individual macro.
- Crafting skills are split over two sheets: most are slot type 9 (CraftAction), and buffs such as Great Strides are
  type 1 (Action). Each crafter has its own IDs, not always in job order. New skills must be added to `CrafterActions`.
- Macro IDs are `set * 256 + number`, where set 1 is the shared macros.
