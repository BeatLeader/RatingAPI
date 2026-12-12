# RatingAPI

Ratings of Beat Saber maps for BeatLeader: pass, tech, predicted acc, acc, curve and stars, without a speed modifier and with each of
them. Runs as a server, and as a library in portaBLe.

| | |
|---|---|
| `Ratings/MapRater.cs` | rates a map: where everything below comes together |
| `Analyzer/` | submodule: the swings, pass and tech ratings ([README](Analyzer/README.md)) |
| `AccAi/` | the predicted acc (`model_sleep_bl.onnx`) and the map type (`tagging_model.onnx`) |
| `Ratings/AccRating.cs` | the acc rating |
| `Ratings/SpeedBlend.cs` | the speed modifiers' ratings on easy maps |
| `Curves/` | each map's acc curve |
| `Pp/` | the pp formula and the stars |
| `Maps/` | downloads and reads maps |
| `Controllers/` | the server's routes |
| `Training/` | trains the map type model |

The models are embedded in the DLL: rebuild after replacing one.

Why the constants have their values: portaBLe's `docs/history/CHANGELOG.md`.
