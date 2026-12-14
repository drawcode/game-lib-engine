<img src="images/area-data.svg" alt="Data and profiles" width="100%">

# Data and profiles

The data model a game's content and saves are built from: typed data objects loaded from JSON, a
player profile and game state, localization, and content loading.

Folders: `Engine/Game`, `Engine/Data`, `Engine/Content`, `Engine/Utility/MiniJSON`.

## Key types

| Type | What it does |
|---|---|
| `BaseDataObject`, `DataObject`, `GameDataObjects` | Dictionary-backed data objects with typed accessors, the base of every content row |
| `BaseGameProfile`, `Profile`, `ProfileRPG` | The player profile: settings, progress and RPG-style stats, saved between runs |
| `BaseGameState`, `BaseGameConfigs` | Game state and config singletons |
| `Engine/Game/App/BaseApp/*` | Base classes for each content domain (characters, items, levels, worlds, products, achievements and more). A game subclasses them in its own `App*` files |
| `GameLocalizationService` | Current language, `Tr(key)` lookups, and a `LanguageChanged` event |
| `GameProfileTracking` | Records what a player did into the profile |
| `JsonMapper`, `JsonData` | LitJSON (`Engine.Data.Json`) |
| `MiniJSON` | A small JSON parser to `Dictionary<string, object>` and `List<object>` |
| `Persist` | Read and write files under the documents folder |
| `Contents`, `ContentLoader`, `SceneLoader` | Asset bundles, downloadable content and scene loading |

## Example

```csharp
using Engine.Data.Json;
using Engine.Game.App.BaseApp;

// Localization
GameLocalizationService.Init();
GameLocalizationService.SetLanguage("es");
string title = GameLocalizationService.Tr("title-play");
GameLocalizationService.LanguageChanged += code => RefreshLabels();

// LitJSON
JsonData row = JsonMapper.ToObject("{\"code\":\"hero\",\"xp\":1250}");
string json = JsonMapper.ToJson(new { code = "hero", xp = 1250 });
```

## Notes

- Content is data first. Rows ship as JSON, and the `BaseApp` classes read them, so a new item or
  level usually needs no code change.
- The `ENABLE_DATA_GAME_*` switches in [`DEFINES.md`](../DEFINES.md) pick which content domains a game
  turns on.
- `GameLocalizationTests` and `GameProfileTrackingTests` cover this area.
