# Changelog

All notable changes to this package. The whole repo is versioned and tagged together (`vX.Y.Z`).

## [Unreleased]

### Added
- Network-agnostic interfaces for players, local players, authority, intents, messages, replicated state, spawning, scenes, time and sync (#7).
- The local (couch play) implementation: session, messaging, spawner, scene flow, clock, net variables and lists, motion and animator sync (#9).

### Changed
- Requires Unity 6000.3 (#10).
- **Breaking:** requires `com.couchcat.core`. Add it to your game's `Packages/manifest.json`, and reference `CouchCat.Core` in every asmdef whose code has an `INetSerializable` type or uses `INetWriter`, `INetReader` or `NetReadException` (#11).
- **Breaking:** `INetWriter` and `INetReader` extend core's `IByteWriter` and `IByteReader`, which now hold everything but the id methods and add `Vector4`. If you implement them yourself, add the two `Vector4` methods, and write explicit implementations of the moved methods as `IByteWriter.` and `IByteReader.` (#11).
- `NetReadException` derives from `ByteReadException` and is no longer sealed (#11).
