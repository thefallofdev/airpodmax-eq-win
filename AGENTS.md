# airpodmax-eq-win

Windows 11 equalizer for AirPods Max. WPF on .NET 10; Equalizer APO does the audio processing.

## Commands
- Build: `dotnet build src/App/App.csproj`
- Test: `dotnet test tests/Tests.csproj`
- Real engine check: same, with `MAXEQ_ENGINE_TEST=1` (needs Equalizer APO; swaps the live config and restores it)
- Release: push a tag such as `v0.1.0`. GitHub builds a draft; run that exact file before publishing it.

## Rules
- `src/Core` has no UI or Windows code. Anything that affects sound belongs there, with a test.
- Never boost above full scale: `Profile.Preamp` must cover every filter that is added.
- Never overwrite a user's own lines in Equalizer APO's `config.txt`. Go through `EngineConfig.Connect`.
- Engine files can be locked for a moment while the engine reads them. Write through `EngineConfig.Retry`.
- Handle `Checked`/`Unchecked`, not `Click`: screen readers toggle controls without a click.
- The correction data is for the original AirPods Max. Keep that visible in the UI.
- Do not send commands to the headset over USB.

## Done means
Tests pass, the real engine check passes if sound code changed, and a screenshot is shared if the UI changed.
