
# Testing

## Layers
- Unit tests for all public methods.
- Property-based tests for mapping invariants (FsCheck).
- Integration tests: audio → pitch events → mapping → TAB.
- E2E: CLI against fixture with snapshot compare.

## Running
```bash
dotnet test --collect:"XPlat Code Coverage"
```
