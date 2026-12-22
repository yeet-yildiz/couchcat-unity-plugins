# CouchCat Core

Building blocks that every other CouchCat package may use. Core depends on Unity only, never on another package.

Status: events, the re-entrancy guard, content keys and the byte codec. Teardown, logging and snapshots come next ([issue #11](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/11)).

## What's inside (`CouchCat.Core`)

| Type | What it's for |
| --- | --- |
| `SafeEvent`, `SafeEvent<T>` (up to three arguments) | Events where a subscriber that throws is logged and the others still run |
| `ReentrancyGuard` | Stops a method from running again while it is still running |
| `ContentKey` | Identifies content by the 64-bit hash of its string id, the same on every machine and in every build |
| `IContentResolver<T>` | Finds content by its key |
| `IContentCatalogInfo` | Supplies the catalog hash, to compare content between machines or with a save |
| `XxHash64` | The hash behind `ContentKey` |
| `IByteWriter`, `IByteReader` | Write and read values as bytes. Net's `INetWriter` and `INetReader` extend them |
| `PooledByteBuffer` | An in-memory writer and reader that reuses its memory |
| `ByteReadException`, `ByteWriteException` | Bad data, and values that must not be written |

The XML docs on each type are the exact contract.

## Events

Keep the `SafeEvent` private and expose a normal C# event, so only the owner can raise it:

```csharp
private readonly SafeEvent<Player> joined = new SafeEvent<Player>();
public event Action<Player> Joined { add => joined.Add(value); remove => joined.Remove(value); }

joined.Invoke(player);
```

It subscribes and unsubscribes like a C# event. `Invoke` calls the subscribers there were when it started, so one that is removed meanwhile is still called by that `Invoke`.

## Content keys

```csharp
[SerializeField] private string id;   // "item.crowbar": what an asset stores
private ContentKey key;               // never serialized

public ContentKey Key => key.IsValid ? key : key = ContentKey.FromId(id);   // computed once
private void OnValidate() => key = default;                                 // the id was edited
```

- `FromId` throws on an empty id, which every new asset has. So compute the key when it is first used, not in `OnEnable`.
- Ids are compared exactly, so `Item.crowbar` is a different key. Renaming an id after release breaks saves that use it.
- Send and save `ContentKey.Value`. The hash never changes: tests pin it to known values.
- Whoever builds a catalog must report two ids that get the same key.

## Bytes

```csharp
private readonly PooledByteBuffer buffer = new PooledByteBuffer();   // keep one, Dispose it at the end

buffer.Reset();
buffer.WriteString(playerName);
buffer.WriteVector3(position);
Store(buffer.Written);             // valid until the buffer is used again

buffer.Load(data);                 // copies the data
string name = buffer.ReadString(32);
Vector3 at = buffer.ReadVector3();
```

- Read in the order you wrote. Nothing in the data says what type comes next.
- Reads are safe on untrusted data: truncated, oversized or malformed data throws `ByteReadException`, and strings and byte arrays always have a limit.
- NaN and infinity are refused in both directions. For "not set", write a flag.
- The format never changes: a test pins the bytes of every type.
- To throw your own exceptions, derive from `PooledByteBuffer` and override `CreateReadError` or `CreateWriteError`.

## Rules

- **Main thread only:** `SafeEvent` and `ReentrancyGuard`. Neither is a lock. Content keys and hashing work on any thread. A `PooledByteBuffer` works on any thread, but only one at a time.
- **No allocations** in `Invoke`, `TryEnter`, comparing keys, or `FromId` for ids up to 256 UTF-8 bytes, and none in a `PooledByteBuffer` that has already grown to the size you need, except for the results of `ReadString` and `ReadBytes`. Subscribing and unsubscribing allocate.

## Install

Add to your game's `Packages/manifest.json`, with `<tag>` replaced by a release tag from [Releases](https://github.com/yeet-yildiz/couchcat-unity-plugins/releases):

```json
"com.couchcat.core": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/com.couchcat.core#<tag>"
```

There is no release yet. Until the first one, use `#main`.
