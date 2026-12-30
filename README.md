# RatingAPI

Rates Beat Saber maps for BeatLeader: pass, tech, predicted acc, acc, acc curve and stars, without modifier and with each speed modifier
(SS, FS, SFS, BFS, BSF). It's a web API, and the library portaBLe rates maps with.

## Setup

```
git submodule update --init --recursive
dotnet run -c Release
```

Needs the .NET 9 SDK or newer. `MapsPath` in `appsettings.json` is the folder maps are kept in, one folder per hash. Maps that aren't
there are downloaded from BeatSaver.

## Routes

| Route | Returns |
|---|---|
| `/ppai2/{hash}/{mode}/{diff}` | The ratings by speed modifier (`none`, `SS`, `FS`...). Empty when the map doesn't have the difficulty. |
| `/ppai2/link/{mode}/{diff}?link=` | The same for a zip's download link, with `none`, `SS`, `FS` and `SFS` only |
| `/ppai2/tag?acc=&pass=&tech=` | The map type of these ratings |
| `/json/{hash}/{mode}/{diff}/full/time-scale/{scale}` | The Acc AI's predicted acc of every note, at a song speed |
| `/json/link/{mode}/{diff}/full/time-scale/{scale}?link=` | The same for a download link |

`mode` is the characteristic (`Standard`, `OneSaber`...) and `diff` the difficulty's rank: 1 Easy, 3 Normal, 5 Hard, 7 Expert, 9 Expert+.
For example: http://localhost:5168/ppai2/0BFAB2B62C6D7EA1C3587C48EFD1A0EEC365D983/Standard/5

BeatLeader's `InvertedStandard` mode is the Standard map with its arrows mirrored.

## As a library

```csharp
LoadedDifficulty? map = MapLoader.FromFolder(folder, "Standard", 9);
Dictionary<string, RatingResult> ratings = MapRater.Rate(map);
Console.WriteLine($"{ratings["none"].Stars} stars, {ratings["FS"].Stars} with FS");
```

`MapRater.Rate(map, new[] { "none" })` only rates those modifiers: each one runs the Analyzer and the Acc AI again.

## How a map is rated

`Ratings/MapRater.cs` runs the steps, once per speed modifier:

| Step | Code |
|---|---|
| Pass, tech and map statistics | `Analyzer/`: submodule ([README](Analyzer/README.md)) |
| Predicted acc | `AccAi/AccPredictor.cs`: a neural network (`model_sleep_bl.onnx`) that predicts the acc of every note |
| Acc rating | `Ratings/AccRating.cs`, from the predicted acc with corrections for what the Acc AI gets wrong |
| Acc curve | `Curves/AccCurve.cs`: how pp follows acc on this map |
| Stars | `Pp/`: what a 96% score pays. The pp formula of the scores is there too. |
| Speed modifiers on easy maps | `Ratings/SpeedBlend.cs` |

## Layout

| | |
|---|---|
| `Maps/` | downloads and reads maps |
| `AccAi/` | runs the two models: the predicted acc and the map type (`tagging_model.onnx`) |
| `Ratings/`, `Curves/`, `Pp/` | the formulas above |
| `Controllers/` | the routes |
| `Training/` | trains the map type model |

## Models

The models are embedded in the DLL: rebuild after replacing one.

- `model_sleep_bl.onnx` is trained in `beatsaber-replays-ai-2`, on top players' replays (model_sleep_bl_os_speed since 2026-12-30:
  with OneSaber maps and speed modifiers in its training).
- `tagging_model.onnx` is trained here, on the maps labeled by hand on BeatLeader:

  ```
  pip install -r RatingAPI/Training/requirements.txt
  python RatingAPI/Training/train_tagging_model.py --features-db wwwroot/Database.db
  ```

  Run it from portaBLe's folder. It writes `Training/tagging_model_new.onnx`: copy it over `tagging_model.onnx` if its report looks right.

  The hand labels are cached in `Training/labeled_maps.csv` (in git). To download them again, with the Extreme votes of BeatLeader
  playlists (3 votes or more: the song's hardest listed difficulty becomes Extreme instead of its other category):

  ```
  python RatingAPI/Training/train_tagging_model.py --cache-only --refresh --extreme-votes <playlist link> <playlist link>
  ```

  To add the votes of portaBLe's Tags page (from 2 votes, the most voted tag replaces the map's label), give it the page's download link
  or the downloaded file. They stay in the cache for the next trainings, until another file replaces them:

  ```
  python RatingAPI/Training/train_tagging_model.py --cache-only --tag-votes tag-votes.csv
  ```

## Changing the ratings

The constants and the reason for them are next to the formulas. To see what a change does to every ranked map and player before using it,
rate a copy of a database with portaBLe (`rerate`, `reacc`, `recurve` or `rescore`, see its README). Why they have these values:
portaBLe's `docs/history/CHANGELOG.md`.
