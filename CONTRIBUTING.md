# Contributing

Bug reports should include the Apple Music version, Windows version, monitor layout, scaling values, exact reproduction steps, and a diagnostic snapshot produced by `AppleMusicFullscreenFix.exe --snapshot diagnostic.txt`. Remove any information you do not want to publish before attaching the file.

Code changes should remain narrowly scoped. The utility must not inject into Apple Music, modify its package, hard-code monitor geometry, or alter primary-monitor behavior. Run a Release build, run `dotnet run --project tests/AppleMusicFullscreenFix.Tests.csproj -c Release`, and test entry, exit, repeated entry, tool shutdown, and Apple Music restart before opening a pull request.

By submitting a contribution, you agree that it may be distributed under the MIT License.
