# Unified Hotbars

A [Dalamud](https://github.com/goatcorp/Dalamud) plugin for Final Fantasy XIV that keeps hotbars in
step between your characters.

## Modes

| Mode | What happens |
|------|--------------|
| Full auto | Every change is saved to a shared file. Each character loads that file when it logs in. |
| Semi-auto | As above, but only for characters you choose. The others use push and pull. |
| Push/Pull | Nothing moves until you press a button. |

- **Jobs**: give any job, the shared hotbars or the shared cross hotbars a mode of its own. This overrides
  the mode above, except that semi-auto never automates a character you have not chosen.
- **Hotbars**: pick which bars take part. PvP hotbars are optional and off to begin with.
- **Characters**: any character can have its own job and hotbar rules.
- **Gatherer sync**: keeps a character's Miner and Botanist hotbars the same, swapping in equivalent actions.
- **Crafter sync**: does the same for all crafters, or only the ones you choose.
- **Data**: export and import the shared file, and restore backups.

Commands: `/uhb` opens the window, `/uhb push` saves, `/uhb pull` loads.

## Good to know

- The shared and job versions of a hotbar are separate, and each syncs with its own kind. If characters
  show different ones, the plugin asks whether to match.
- Gearset slots find the first gearset for the same job. If there is none, the slot is left alone.
- Individual macros belong to one character, so their slots are left alone. Shared macros sync.
- Jobs a character has not unlocked are neither saved nor changed. They are filled in when unlocked.
- A backup is made before a character's hotbars are replaced. Restoring one whose gatherers or crafters differ turns
  that sync off, so that it does not undo the restore.

## Building

Needs the .NET 10 SDK and a Dalamud installation (run the game through XIVLauncher once).

```powershell
dotnet build
dotnet test
```

To try it, add the full path of `src\UnifiedHotbars\bin\Debug\UnifiedHotbars.dll` under
`/xlsettings` > Experimental > Dev Plugin Locations, then enable it in `/xlplugins`.

## Releasing

Run **Release** from the repository's Actions tab. It builds, tests and publishes `main`, with the version and the notes
taken from the commits since the last release. Never set the version by hand.

| Commits since the last release | Before 1.0.0 | From 1.0.0 |
|---|---|---|
| Breaking (`feat!:` or `BREAKING CHANGE:`) | minor | major |
| `feat` | minor | minor |
| `fix`, `perf`, `revert` | patch | patch |
| Anything else | no release | no release |

The first release is 0.1.0. The rules are in `cliff.toml`.

## Licence

[MIT](LICENSE).
