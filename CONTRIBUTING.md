# Contributing

Contributions are welcome. Please keep changes focused and preserve the separation between CAD/domain logic, persistence, and Avalonia UI code.

For Avalonia changes, follow the [DatumForge UI design guide](docs/ui-design.md). Reuse shared control styles and theme brushes. Report the [UI review checks](docs/ui-design.md#review-a-ui-change) you performed.

## Development workflow

1. Work and commit directly on `main` by default. Create a new branch from `main` only when the user explicitly requests one.
2. Add or update tests for behavior changes.
3. Run `dotnet format DatumForge.slnx --verify-no-changes`, `dotnet build DatumForge.slnx -c Release`, and `dotnet test DatumForge.slnx -c Release --no-build`.
4. Document public file-format changes and increment the relevant format version when compatibility changes.
5. Summarize the user-visible result and the validation performed. If you open a pull request, include that summary in its description.

For changes to geometry or number formatting, run the focused regression suite with `dotnet test DatumForge.slnx -c Release --filter FullyQualifiedName~PrecisionTests`. It covers path closure, unit conversions, rounding, readouts, repeated transforms and file round trips. Assert exact coordinates for lossless operations and state an error bound for approximate geometry.

Never commit real user projects, drawing history, credentials, or generated build output. New dependencies should have a clear purpose and a license compatible with MIT distribution.

## Commit style

Use short imperative subjects, for example `Add project history snapshots`. Prefer a small sequence of reviewable commits over one mixed commit.
