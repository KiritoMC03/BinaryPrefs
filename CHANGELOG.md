# Changelog

All notable changes to this package are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/)
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0/).

## [Unreleased]

### Fixed
- When opening data recovered from `.tmp`, the next save stages the new bytes separately and keeps the recovered data available until publication.
- Reject duplicate set elements and string lengths past the record boundary.
- Verify schema fingerprints based on stable contract IDs, versions and section layouts.

### Added
- Opt-in versioned files through `BinaryStorage.Builder.Build(StorageSchemaHistory, …)`, with stable contract IDs, runtime bindings, and an explicit source revision for legacy files.
- Ordered migrations for values, standard collections and custom containers.

### Changed
- Opening saved data preserves the main, backup and temporary files. Compatibility and migration failures are reported separately from physical corruption.
- Existing builder calls keep the legacy file format. Versioned files are upgraded on the next save.

## [1.2.1] - 2026-10-06

### Added
- `BinaryStorage.Delete(string)` is public: it deletes the storage file, its `.bak` and `.tmp` files and the debug JSON copy. In the Editor it throws while a storage is open on the path.

## [1.2.0] - 2026-10-06
Storage files are now written on a background thread: a change reaches the disk a moment after `Set` returns, and a process killed in that moment loses only the last change. Pass `SaveOnBackgroundThread(false)` to the builder to write the file before every change returns, as before.

### Added
- `SaveOnBackgroundThread(bool)` on the builder.
- `SetCorruptedFileBehaviour(CorruptedFileBehaviour)` on the builder: `ThrowException`, `ResetToEmpty` or `ResetToEmptyWithError` (default).

### Changed
- Storage files are written on a shared background thread by default. `Save()` and `Dispose()` still block until the data is on disk.
- The file is flushed to the disk (fsync) before it replaces the old one.
- The file is published with `File.Replace`, and the previous save stays next to it in a `.bak` file.
- A record that runs past the end of the file now makes the file corrupted. Before, the record was skipped.
- Every read error in the file now counts as a corrupted file. An error on opening the file still reaches the caller.
- By default `Build()` no longer throws when neither the file nor `.bak` can be read: the storage starts empty and logs the exception.
- Saving and loading are faster.

### Removed
- `IsDirty`. Use `Save()` when you need the data on disk.
- The `BinaryStorage` finalizer. A storage that is never disposed keeps its editor path lock until the domain reloads.

### Fixed
- A file that cannot be read no longer fails every load: the storage loads `.bak` instead.
- A save stopped inside `File.Replace` on Windows no longer loses the data: the next load reads the new file, or `.bak` if the new file cannot be read.
- A failed write no longer loses the change: the next change, `Save()` or `Dispose()` writes the data again.

## [1.0.5]
- Baseline of the changelog. See the GitHub Releases page for earlier history.
